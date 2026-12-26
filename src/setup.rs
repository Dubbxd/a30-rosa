//! Instalación por usuario (sin permisos de administrador) y desinstalación.
use crate::audio::{com_init, wide};
use crate::{icon, state, tray};
use std::os::windows::process::CommandExt;
use std::path::{Path, PathBuf};
use windows::core::{w, Interface, HSTRING, PCWSTR};
use windows::Win32::Foundation::{HANDLE, HWND};
use windows::Win32::System::Com::{CoCreateInstance, IPersistFile, CLSCTX_ALL};
use windows::Win32::System::Registry::*;
use windows::Win32::UI::Shell::{IShellLinkW, SHGetFolderPathW, ShellLink, CSIDL_DESKTOPDIRECTORY, CSIDL_PROGRAMS};
use windows::Win32::UI::WindowsAndMessaging::*;

const RUN: PCWSTR = w!("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
const UNINST: PCWSTR = w!("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\A30Rosa");
const NO_WINDOW: u32 = 0x0800_0000;

fn dir() -> PathBuf {
    PathBuf::from(std::env::var_os("LOCALAPPDATA").unwrap_or_default()).join("Programs").join("A30 Rosa")
}
fn exe() -> PathBuf {
    dir().join("A30Rosa.exe")
}
pub fn is_installed() -> bool {
    exe().is_file()
}

fn msg(text: &str, flags: MESSAGEBOX_STYLE) -> MESSAGEBOX_RESULT {
    unsafe { MessageBoxW(HWND::default(), &HSTRING::from(text), w!("A30 Rosa"), flags | MB_SETFOREGROUND) }
}

fn set_str(key: PCWSTR, name: PCWSTR, val: &str) -> bool {
    let v = wide(val);
    unsafe { RegSetKeyValueW(HKEY_CURRENT_USER, key, name, REG_SZ.0, Some(v.as_ptr().cast()), (v.len() * 2) as u32).is_ok() }
}
fn set_num(key: PCWSTR, name: PCWSTR, val: u32) -> bool {
    unsafe { RegSetKeyValueW(HKEY_CURRENT_USER, key, name, REG_DWORD.0, Some((&val as *const u32).cast()), 4).is_ok() }
}

pub fn autostart() -> bool {
    unsafe { RegGetValueW(HKEY_CURRENT_USER, RUN, w!("A30Rosa"), RRF_RT_REG_SZ, None, None, None).is_ok() }
}
pub fn set_autostart(on: bool) -> bool {
    if on {
        is_installed() && set_str(RUN, w!("A30Rosa"), &format!("\"{}\" --bg", exe().display()))
    } else {
        unsafe {
            let _ = RegDeleteKeyValueW(HKEY_CURRENT_USER, RUN, w!("A30Rosa"));
        }
        !autostart()
    }
}

fn links() -> Vec<PathBuf> {
    [CSIDL_PROGRAMS, CSIDL_DESKTOPDIRECTORY]
        .iter()
        .filter_map(|c| unsafe {
            let mut b = [0u16; 260];
            SHGetFolderPathW(HWND::default(), *c as i32, HANDLE::default(), 0, &mut b).ok()?;
            let n = b.iter().position(|x| *x == 0)?;
            Some(PathBuf::from(String::from_utf16_lossy(&b[..n])).join("A30 Rosa.lnk"))
        })
        .collect()
}

fn shortcut(at: &Path) -> windows::core::Result<()> {
    unsafe {
        let l: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_ALL)?;
        l.SetPath(&HSTRING::from(exe().as_os_str()))?;
        l.SetWorkingDirectory(&HSTRING::from(dir().as_os_str()))?;
        l.SetIconLocation(&HSTRING::from(dir().join("a30.ico").as_os_str()), 0)?;
        l.SetDescription(w!("Panel de los Astro A30"))?;
        l.cast::<IPersistFile>()?.Save(&HSTRING::from(at.as_os_str()), true)
    }
}

fn do_install() -> Result<(), String> {
    let _com = com_init();
    tray::close_running();
    let me = std::env::current_exe().map_err(|e| e.to_string())?;
    std::fs::create_dir_all(dir()).map_err(|e| e.to_string())?;
    // El proceso anterior puede tardar un instante en soltar el archivo.
    let mut r = std::fs::copy(&me, exe());
    for _ in 0..20 {
        if r.is_ok() {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(150));
        r = std::fs::copy(&me, exe());
    }
    r.map_err(|e| format!("No se pudo copiar: {e}"))?;
    std::fs::write(dir().join("a30.ico"), icon::ico()).map_err(|e| e.to_string())?;
    for l in links() {
        shortcut(&l).map_err(|e| format!("Acceso directo: {e}"))?;
    }
    let ok = set_str(UNINST, w!("DisplayName"), "A30 Rosa")
        && set_str(UNINST, w!("DisplayVersion"), env!("CARGO_PKG_VERSION"))
        && set_str(UNINST, w!("Publisher"), "Hecho en casa")
        && set_str(UNINST, w!("DisplayIcon"), &dir().join("a30.ico").display().to_string())
        && set_str(UNINST, w!("InstallLocation"), &dir().display().to_string())
        && set_str(UNINST, w!("UninstallString"), &format!("\"{}\" --uninstall", exe().display()))
        && set_num(UNINST, w!("EstimatedSize"), std::fs::metadata(exe()).map(|m| m.len() / 1024).unwrap_or(0) as u32)
        && set_num(UNINST, w!("NoModify"), 1)
        && set_num(UNINST, w!("NoRepair"), 1)
        && set_autostart(true);
    ok.then_some(()).ok_or_else(|| "No se pudo escribir en el registro".into())
}

pub fn install(quiet: bool) -> i32 {
    if !quiet
        && msg(
            "¿Instalar A30 Rosa? 🎀\n\nSe instala solo para tu usuario, crea accesos directos y se inicia con Windows para cuidar el volumen. \
             Puedes desactivar el inicio desde el panel.",
            MB_OKCANCEL | MB_ICONQUESTION,
        ) != IDOK
    {
        return 1;
    }
    match do_install() {
        Ok(()) => {
            if !quiet {
                let _ = std::process::Command::new(exe()).spawn();
            }
            0
        }
        Err(e) => {
            if !quiet {
                msg(&format!("No se pudo instalar.\n\n{e}"), MB_OK | MB_ICONERROR);
            }
            2
        }
    }
}

pub fn uninstall(quiet: bool) -> i32 {
    if !quiet && msg("¿Desinstalar A30 Rosa y borrar sus ajustes?", MB_OKCANCEL | MB_ICONQUESTION) != IDOK {
        return 1;
    }
    let _com = com_init();
    tray::close_running();
    set_autostart(false);
    unsafe {
        let _ = RegDeleteTreeW(HKEY_CURRENT_USER, UNINST);
    }
    for l in links() {
        let _ = std::fs::remove_file(l);
    }
    // Solo se borran archivos creados por esta app.
    let data = state::data_dir();
    for f in ["config.json", "config.tmp", "diagnostico.log", "puerto"] {
        let _ = std::fs::remove_file(data.join(f));
    }
    let _ = std::fs::remove_dir_all(data.join("ventana"));
    let _ = std::fs::remove_dir(&data);
    let _ = std::fs::remove_file(dir().join("a30.ico"));
    if !quiet {
        msg("A30 Rosa se desinstaló.", MB_OK | MB_ICONINFORMATION);
    }
    // Un .exe no puede borrarse a sí mismo: lo hace cmd al terminar este proceso.
    let _ = std::process::Command::new("cmd")
        .raw_arg(format!("/c ping -n 3 127.0.0.1 >nul & del \"{}\" & rmdir \"{}\"", exe().display(), dir().display()))
        .current_dir(std::env::temp_dir())
        .creation_flags(NO_WINDOW)
        .spawn();
    0
}
