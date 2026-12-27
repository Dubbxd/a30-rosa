//! Acceso a Core Audio: endpoints, volumen, sesiones y salida predeterminada.
use serde::Serialize;
use std::ffi::c_void;
use windows::core::{interface, Interface, IUnknown, IUnknown_Vtbl, GUID, HRESULT, PCWSTR, PWSTR};
use windows::Win32::Devices::FunctionDiscovery::PKEY_Device_FriendlyName;
use windows::Win32::Foundation::CloseHandle;
use windows::Win32::Media::Audio::Endpoints::IAudioEndpointVolume;
use windows::Win32::Media::Audio::*;
use windows::Win32::System::Com::*;
use windows::Win32::System::Threading::*;

pub type Res<T> = windows::core::Result<T>;

/// Mantiene COM activo en el hilo que lo creó; al soltarse lo libera.
/// Debe declararse antes que cualquier objeto COM para soltarse el último.
#[must_use]
pub struct Com {
    ok: bool,
    // CoUninitialize debe llamarse en el mismo hilo: impide mover el guardián.
    _same_thread: std::marker::PhantomData<*const ()>,
}

impl Drop for Com {
    fn drop(&mut self) {
        if self.ok {
            unsafe { CoUninitialize() }
        }
    }
}

/// Inicializa COM en el hilo actual.
pub fn com_init() -> Com {
    let ok = unsafe { CoInitializeEx(None, COINIT_MULTITHREADED) }.is_ok();
    Com { ok, _same_thread: std::marker::PhantomData }
}

pub fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(std::iter::once(0)).collect()
}

fn take(p: PWSTR) -> String {
    unsafe {
        let s = p.to_string().unwrap_or_default();
        CoTaskMemFree(Some(p.0 as *const c_void));
        s
    }
}

#[derive(Serialize, Clone)]
pub struct Endpoint {
    pub id: String,
    pub name: String,
    pub default: bool,
}

fn enumerator() -> Res<IMMDeviceEnumerator> {
    unsafe { CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL) }
}

pub fn endpoints(flow: EDataFlow) -> Res<Vec<Endpoint>> {
    unsafe {
        let en = enumerator()?;
        let def = en
            .GetDefaultAudioEndpoint(flow, eMultimedia)
            .and_then(|d| d.GetId())
            .map(take)
            .unwrap_or_default();
        let col = en.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE)?;
        let mut out = vec![];
        for i in 0..col.GetCount()? {
            let d = col.Item(i)?;
            let id = take(d.GetId()?);
            let name = d
                .OpenPropertyStore(STGM_READ)
                .and_then(|s| s.GetValue(&PKEY_Device_FriendlyName))
                .map(|v| v.to_string())
                .unwrap_or_default();
            out.push(Endpoint { default: id == def, id, name });
        }
        Ok(out)
    }
}

pub fn is_a30(name: &str) -> bool {
    let n = name.to_uppercase();
    n.contains("ASTRO A30") && !n.contains("VOICE")
}

/// Endpoint activo de los A30 (salida o micrófono).
pub fn find_a30(flow: EDataFlow) -> Option<Endpoint> {
    endpoints(flow).ok()?.into_iter().find(|e| is_a30(&e.name))
}

fn device(id: &str) -> Res<IMMDevice> {
    unsafe { enumerator()?.GetDevice(PCWSTR(wide(id).as_ptr())) }
}

pub struct Vol(IAudioEndpointVolume);

impl Vol {
    pub fn open(id: &str) -> Res<Vol> {
        unsafe { Ok(Vol(device(id)?.Activate(CLSCTX_ALL, None)?)) }
    }
    pub fn get(&self) -> Res<f32> {
        unsafe { self.0.GetMasterVolumeLevelScalar() }
    }
    pub fn set(&self, v: f32) -> Res<()> {
        unsafe { self.0.SetMasterVolumeLevelScalar(v.clamp(0.0, 1.0), std::ptr::null()) }
    }
    pub fn muted(&self) -> Res<bool> {
        unsafe { self.0.GetMute().map(|b| b.as_bool()) }
    }
    pub fn mute(&self, m: bool) -> Res<()> {
        unsafe { self.0.SetMute(m, std::ptr::null()) }
    }
    /// Obliga a reenviar el volumen al hardware: baja un poco y vuelve a `target`.
    /// Nunca pasa por un valor más alto que `target`.
    pub fn resync(&self, target: f32) -> Res<()> {
        let target = target.clamp(0.0, 1.0);
        self.set(target - 0.04)?;
        let low = self.get()?;
        std::thread::sleep(std::time::Duration::from_millis(60));
        // Si alguien movió el volumen entretanto, se respeta su cambio.
        if (self.get()? - low).abs() < 0.005 {
            self.set(target)?;
        }
        Ok(())
    }
}

#[derive(Serialize)]
pub struct App {
    pub name: String,
    pub vol: f32,
    pub muted: bool,
    pub active: bool,
}

fn process_name(pid: u32) -> String {
    if pid == 0 {
        return "Sonidos del sistema".into();
    }
    unsafe {
        let Ok(h) = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid) else {
            return format!("Proceso {pid}");
        };
        let mut buf = [0u16; 1024];
        let mut n = buf.len() as u32;
        let ok = QueryFullProcessImageNameW(h, PROCESS_NAME_WIN32, PWSTR(buf.as_mut_ptr()), &mut n);
        let _ = CloseHandle(h);
        if ok.is_err() {
            return format!("Proceso {pid}");
        }
        let path = String::from_utf16_lossy(&buf[..n as usize]);
        let file = path.rsplit('\\').next().unwrap_or(&path);
        file.strip_suffix(".exe").unwrap_or(file).to_string()
    }
}

fn each_session(id: &str, mut f: impl FnMut(String, bool, &ISimpleAudioVolume)) -> Res<()> {
    unsafe {
        let m: IAudioSessionManager2 = device(id)?.Activate(CLSCTX_ALL, None)?;
        let list = m.GetSessionEnumerator()?;
        for i in 0..list.GetCount()? {
            let c: IAudioSessionControl2 = list.GetSession(i)?.cast()?;
            let state = c.GetState()?;
            if state == AudioSessionStateExpired {
                continue;
            }
            // Los sonidos del sistema devuelven S_OK aquí; el resto S_FALSE.
            let pid = if c.IsSystemSoundsSession() == HRESULT(0) { 0 } else { c.GetProcessId().unwrap_or(0) };
            f(process_name(pid), state == AudioSessionStateActive, &c.cast()?);
        }
        Ok(())
    }
}

pub fn apps(id: &str) -> Res<Vec<App>> {
    let mut out: Vec<App> = vec![];
    each_session(id, |name, active, v| unsafe {
        let vol = v.GetMasterVolume().unwrap_or(1.0);
        let muted = v.GetMute().map(|b| b.as_bool()).unwrap_or(false);
        match out.iter_mut().find(|a| a.name == name) {
            Some(a) => a.active |= active,
            None => out.push(App { name, vol, muted, active }),
        }
    })?;
    out.sort_by_key(|a| a.name.to_lowercase()); // orden fijo: la lista no salta al empezar o parar un sonido
    Ok(out)
}

pub fn set_app(id: &str, app: &str, vol: Option<f32>, mute: Option<bool>) -> Res<()> {
    each_session(id, |name, _, v| unsafe {
        if name == app {
            if let Some(x) = vol {
                let _ = v.SetMasterVolume(x.clamp(0.0, 1.0), std::ptr::null());
            }
            if let Some(m) = mute {
                let _ = v.SetMute(m, std::ptr::null());
            }
        }
    })
}

// Interfaz no documentada (pero estable desde Windows 7) para elegir la salida
// predeterminada. Los diez primeros métodos solo ocupan su lugar en la vtable.
#[interface("f8679f50-850a-41cf-9c72-430f290290c8")]
unsafe trait IPolicyConfig: IUnknown {
    unsafe fn m1(&self) -> HRESULT;
    unsafe fn m2(&self) -> HRESULT;
    unsafe fn m3(&self) -> HRESULT;
    unsafe fn m4(&self) -> HRESULT;
    unsafe fn m5(&self) -> HRESULT;
    unsafe fn m6(&self) -> HRESULT;
    unsafe fn m7(&self) -> HRESULT;
    unsafe fn m8(&self) -> HRESULT;
    unsafe fn m9(&self) -> HRESULT;
    unsafe fn m10(&self) -> HRESULT;
    unsafe fn set_default_endpoint(&self, id: PCWSTR, role: ERole) -> HRESULT;
}
const POLICY_CONFIG: GUID = GUID::from_u128(0x870af99c_171d_4f9e_af0d_e63df40c2bc9);

pub fn set_default(id: &str) -> Res<()> {
    unsafe {
        let p: IPolicyConfig = CoCreateInstance(&POLICY_CONFIG, None, CLSCTX_ALL)?;
        let w = wide(id);
        for role in [eConsole, eMultimedia, eCommunications] {
            p.set_default_endpoint(PCWSTR(w.as_ptr()), role).ok()?;
        }
        Ok(())
    }
}
