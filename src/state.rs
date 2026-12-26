//! Configuración persistente, bitácora y vigilante de reconexiones.
use crate::audio::{self, Vol};
use serde::{Deserialize, Serialize};
use std::collections::{HashMap, VecDeque};
use std::io::Write;
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{Mutex, MutexGuard, OnceLock};
use std::time::{Duration, Instant};
use windows::Win32::Media::Audio::{eCapture, eRender};
use windows::Win32::System::SystemInformation::GetLocalTime;

#[derive(Serialize, Deserialize, Clone)]
pub struct Profile {
    pub name: String,
    pub icon: String,
    pub vol: f32,
    pub mic: f32,
}

#[derive(Serialize, Deserialize, Clone)]
#[serde(default)]
pub struct Config {
    /// Restaurar el último volumen cuando los A30 reaparecen.
    pub restore: bool,
    /// Impedir que el volumen supere `cap`.
    pub limit: bool,
    pub cap: f32,
    /// Reenviar el volumen cuando el receptor avisa de un cambio.
    pub auto_resync: bool,
    pub last_vol: Option<f32>,
    pub profiles: Vec<Profile>,
}

impl Default for Config {
    fn default() -> Self {
        let p = |name: &str, icon: &str, vol, mic| Profile { name: name.into(), icon: icon.into(), vol, mic };
        Config {
            restore: true,
            limit: true,
            cap: 0.8,
            auto_resync: true,
            last_vol: None,
            profiles: vec![
                p("Juego", "🎮", 0.6, 1.0),
                p("Música", "🎀", 0.5, 0.8),
                p("Llamada", "💬", 0.45, 1.0),
                p("Noche", "🌙", 0.25, 0.8),
            ],
        }
    }
}

pub fn data_dir() -> PathBuf {
    let d = PathBuf::from(std::env::var_os("LOCALAPPDATA").unwrap_or_default()).join("A30Rosa");
    let _ = std::fs::create_dir_all(&d);
    d
}

static CFG: OnceLock<Mutex<Config>> = OnceLock::new();
static LOG: Mutex<VecDeque<String>> = Mutex::new(VecDeque::new());
static SIGNAL: AtomicBool = AtomicBool::new(false);
static LOG_BYTES: AtomicU64 = AtomicU64::new(0);
const LOG_MAX: u64 = 2_000_000;

fn lock<T>(m: &'static Mutex<T>) -> MutexGuard<'static, T> {
    m.lock().unwrap_or_else(|e| e.into_inner())
}

pub fn cfg() -> MutexGuard<'static, Config> {
    lock(CFG.get_or_init(|| {
        let c = std::fs::read(data_dir().join("config.json"))
            .ok()
            .and_then(|b| serde_json::from_slice(&b).ok())
            .unwrap_or_default();
        Mutex::new(c)
    }))
}

pub fn save(c: &Config) {
    let d = data_dir();
    let tmp = d.join("config.tmp");
    if let Ok(b) = serde_json::to_vec_pretty(c) {
        if std::fs::write(&tmp, b).is_ok() {
            let _ = std::fs::rename(&tmp, d.join("config.json"));
        }
    }
}

pub fn log(msg: impl AsRef<str>) {
    let t = unsafe { GetLocalTime() };
    let line = format!("{:02}:{:02}:{:02}.{:03}  {}", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds, msg.as_ref());
    let mut l = lock(&LOG);
    // La bitácora en disco se corta en 2 MB por ejecución.
    if LOG_BYTES.fetch_add(line.len() as u64 + 2, Ordering::Relaxed) < LOG_MAX {
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(data_dir().join("diagnostico.log")) {
            let _ = writeln!(f, "{line}");
        }
    }
    l.push_back(line);
    while l.len() > 200 {
        l.pop_front();
    }
}

pub fn log_lines() -> Vec<String> {
    lock(&LOG).iter().rev().take(80).cloned().collect()
}

pub fn start() {
    let f = data_dir().join("diagnostico.log");
    if std::fs::metadata(&f).map(|m| m.len() > LOG_MAX).unwrap_or(false) {
        let _ = std::fs::remove_file(&f);
    }
    log("A30 Rosa iniciado");
    std::thread::spawn(watch_volume);
    std::thread::spawn(watch_hid);
}

/// Volumen permitido según el tope configurado.
pub fn capped(c: &Config, v: f32) -> f32 {
    if c.limit { v.min(c.cap) } else { v }
}

fn watch_volume() {
    let _com = audio::com_init();
    let mut cur: Option<(String, Vol)> = None;
    let mut first = true;
    let mut settle = Instant::now();
    let mut shown = -1.0f32;
    let mut dirty: Option<Instant> = None;
    let mut last_sync = Instant::now();
    let mut signal_at: Option<Instant> = None;
    let mut tick = 0u32;
    loop {
        if tick % 4 == 0 {
            let found = audio::find_a30(eRender).map(|e| e.id);
            if found.as_deref() != cur.as_ref().map(|c| c.0.as_str()) {
                match found {
                    None => {
                        log("Salida de los A30 desconectada");
                        cur = None;
                    }
                    Some(id) => {
                        if let Ok(v) = Vol::open(&id) {
                            let now = v.get().unwrap_or(0.0);
                            log(format!("Salida de los A30 conectada ({:.0} %) {id}", now * 100.0));
                            let c = cfg().clone();
                            // Al arrancar no se toca el volumen (el tope se aplica abajo).
                            if !first && c.restore {
                                let t = capped(&c, c.last_vol.unwrap_or(now));
                                let r = v.resync(t);
                                log(format!("Volumen restaurado a {:.0} %{}", t * 100.0, if r.is_err() { " (falló)" } else { "" }));
                            }
                            settle = Instant::now() + Duration::from_secs(3);
                            cur = Some((id, v));
                        }
                    }
                }
                shown = -1.0;
            }
            first = false;
        }
        tick = tick.wrapping_add(1);

        if SIGNAL.swap(false, Ordering::Relaxed) {
            signal_at = Some(Instant::now());
        }
        let mut lost = false;
        if let Some((_, v)) = &cur {
            match v.get() {
                Err(_) => lost = true,
                Ok(now) => {
                    let c = cfg().clone();
                    let want = capped(&c, now);
                    if now > want + 0.005 {
                        let _ = v.set(want);
                        log(format!("Tope aplicado: {:.0} % → {:.0} %", now * 100.0, want * 100.0));
                    }
                    if (want - shown).abs() > 0.004 {
                        if shown >= 0.0 {
                            log(format!("Volumen: {:.0} %", want * 100.0));
                        }
                        shown = want;
                        dirty = Some(Instant::now());
                    }
                    // Se espera a que la señal se calme antes de reenviar.
                    if signal_at.map_or(false, |t| t.elapsed() > Duration::from_millis(600)) {
                        signal_at = None;
                        if c.auto_resync && last_sync.elapsed() > Duration::from_secs(3) {
                            let _ = v.resync(want);
                            last_sync = Instant::now();
                            log(format!("Volumen reenviado al hardware ({:.0} %)", want * 100.0));
                        }
                    }
                    if dirty.map_or(false, |t| t.elapsed() > Duration::from_secs(2)) && Instant::now() > settle {
                        dirty = None;
                        let mut c = cfg();
                        c.last_vol = Some(want);
                        save(&c);
                    }
                }
            }
        }
        if lost {
            log("Se perdió el acceso al volumen de los A30");
            cur = None;
        }
        std::thread::sleep(Duration::from_millis(250));
    }
}

/// Escucha pasiva de los reportes del receptor y del cable. Nunca escribe en ellos.
fn watch_hid() {
    static OPEN: Mutex<Vec<String>> = Mutex::new(Vec::new());
    let Ok(mut api) = hidapi::HidApi::new() else {
        log("No se pudo abrir el acceso HID");
        return;
    };
    loop {
        let _ = api.refresh_devices();
        for d in api.device_list().filter(|d| d.vendor_id() == 0x9886 && d.usage_page() >= 0xFF00) {
            let path = d.path().to_string_lossy().to_string();
            if lock(&OPEN).contains(&path) {
                continue;
            }
            let Ok(dev) = d.open_device(&api) else { continue };
            let (pid, page, usage) = (d.product_id(), d.usage_page(), d.usage());
            lock(&OPEN).push(path.clone());
            log(format!("Escuchando {pid:04X} canal {page:04X}:{usage:04X}"));
            std::thread::spawn(move || {
                let mut prev: HashMap<u8, Vec<u8>> = HashMap::new();
                let mut buf = [0u8; 512];
                loop {
                    match dev.read_timeout(&mut buf, 2000) {
                        Ok(0) => {}
                        Ok(n) => {
                            let data = buf[..n].to_vec();
                            let id = data[0];
                            if prev.get(&id) != Some(&data) {
                                let hex: Vec<String> = data.iter().take(48).map(|b| format!("{b:02X}")).collect();
                                log(format!("Señal {pid:04X} {}", hex.join(" ")));
                                prev.insert(id, data);
                                if pid == 0x0050 && (id == 0x64 || id == 0x65) {
                                    SIGNAL.store(true, Ordering::Relaxed);
                                }
                            }
                        }
                        Err(_) => break,
                    }
                }
                log(format!("Canal {pid:04X} {page:04X}:{usage:04X} cerrado"));
                lock(&OPEN).retain(|p| p != &path);
            });
        }
        std::thread::sleep(Duration::from_secs(5));
    }
}

pub fn resync_now() -> bool {
    let Some(e) = audio::find_a30(eRender) else { return false };
    let c = cfg().clone();
    let ok = Vol::open(&e.id).and_then(|v| v.get().and_then(|x| v.resync(capped(&c, x)))).is_ok();
    log(if ok { "Volumen reenviado a petición" } else { "No se pudo reenviar el volumen" });
    ok
}

pub fn apply_profile(i: usize) -> bool {
    let c = cfg().clone();
    let Some(p) = c.profiles.get(i) else { return false };
    let a = audio::find_a30(eRender).and_then(|e| Vol::open(&e.id).ok()).map(|v| v.set(capped(&c, p.vol)).is_ok());
    let b = audio::find_a30(eCapture).and_then(|e| Vol::open(&e.id).ok()).map(|v| v.set(p.mic).is_ok());
    log(format!("Perfil {}", p.name));
    a == Some(true) || b == Some(true)
}
