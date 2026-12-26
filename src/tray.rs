//! Icono de bandeja, menú y apertura de la ventana del panel.
use crate::{icon, state};
use std::sync::atomic::{AtomicU16, AtomicU32, Ordering};
use windows::core::{w, HSTRING, PCWSTR};
use windows::Win32::Foundation::*;
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::UI::Shell::*;
use windows::Win32::UI::WindowsAndMessaging::*;

const CLASS: PCWSTR = w!("A30RosaBandeja");
const WM_TRAY: u32 = WM_APP + 1;
static PORT: AtomicU16 = AtomicU16::new(0);
static TASKBAR: AtomicU32 = AtomicU32::new(0);

pub fn open_panel(port: u16) {
    let url = format!("http://127.0.0.1:{port}/");
    let args = format!(
        "--app={url} --user-data-dir=\"{}\" --window-size=430,800 --no-first-run --no-default-browser-check --disable-background-mode",
        state::data_dir().join("ventana").display()
    );
    unsafe {
        // Ventana propia con Edge (viene con Windows); si falta, el navegador habitual.
        let r = ShellExecuteW(HWND::default(), w!("open"), w!("msedge.exe"), &HSTRING::from(args), PCWSTR::null(), SW_SHOWNORMAL);
        if r.0 as isize <= 32 {
            ShellExecuteW(HWND::default(), w!("open"), &HSTRING::from(url), PCWSTR::null(), PCWSTR::null(), SW_SHOWNORMAL);
        }
    }
}

/// Cierra la instancia en ejecución, si existe, y espera a que termine.
pub fn close_running() {
    unsafe {
        for _ in 0..30 {
            let Ok(h) = FindWindowW(CLASS, PCWSTR::null()) else { return };
            let _ = PostMessageW(h, WM_CLOSE, WPARAM(0), LPARAM(0));
            std::thread::sleep(std::time::Duration::from_millis(100));
        }
    }
}

fn nid(h: HWND) -> NOTIFYICONDATAW {
    NOTIFYICONDATAW { cbSize: std::mem::size_of::<NOTIFYICONDATAW>() as u32, hWnd: h, uID: 1, ..Default::default() }
}

fn add_icon(h: HWND) {
    unsafe {
        let px = icon::bgra(32);
        let mask = [0u8; 128];
        let mut d = nid(h);
        d.uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP;
        d.uCallbackMessage = WM_TRAY;
        d.hIcon = CreateIcon(HINSTANCE::default(), 32, 32, 1, 32, mask.as_ptr(), px.as_ptr()).unwrap_or_default();
        for (a, b) in d.szTip.iter_mut().zip("A30 Rosa".encode_utf16()) {
            *a = b;
        }
        let _ = Shell_NotifyIconW(NIM_ADD, &d);
        let _ = DestroyIcon(d.hIcon);
    }
}

unsafe extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    match m {
        WM_TRAY => match lp.0 as u32 {
            WM_LBUTTONUP => open_panel(PORT.load(Ordering::Relaxed)),
            WM_RBUTTONUP => {
                if let Ok(menu) = CreatePopupMenu() {
                    let _ = AppendMenuW(menu, MF_STRING, 1, w!("Abrir panel"));
                    let _ = AppendMenuW(menu, MF_STRING, 2, w!("Resincronizar volumen"));
                    let _ = AppendMenuW(menu, MF_SEPARATOR, 0, PCWSTR::null());
                    let _ = AppendMenuW(menu, MF_STRING, 3, w!("Salir"));
                    let mut p = POINT::default();
                    let _ = GetCursorPos(&mut p);
                    let _ = SetForegroundWindow(h);
                    let c = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_NONOTIFY, p.x, p.y, 0, h, None);
                    let _ = DestroyMenu(menu);
                    match c.0 {
                        1 => open_panel(PORT.load(Ordering::Relaxed)),
                        2 => {
                            std::thread::spawn(|| {
                                let _com = crate::audio::com_init();
                                state::resync_now()
                            });
                        }
                        3 => {
                            let _ = DestroyWindow(h);
                        }
                        _ => {}
                    }
                }
            }
            _ => {}
        },
        WM_DESTROY => {
            let _ = Shell_NotifyIconW(NIM_DELETE, &nid(h));
            PostQuitMessage(0);
        }
        // Explorer se reinició: hay que volver a poner el icono.
        _ if m != 0 && m == TASKBAR.load(Ordering::Relaxed) => add_icon(h),
        _ => return DefWindowProcW(h, m, wp, lp),
    }
    LRESULT(0)
}

pub fn run(port: u16) {
    PORT.store(port, Ordering::Relaxed);
    unsafe {
        let inst = GetModuleHandleW(PCWSTR::null()).unwrap_or_default();
        let wc = WNDCLASSW { lpfnWndProc: Some(proc), hInstance: inst.into(), lpszClassName: CLASS, ..Default::default() };
        RegisterClassW(&wc);
        TASKBAR.store(RegisterWindowMessageW(w!("TaskbarCreated")), Ordering::Relaxed);
        let Ok(h) = CreateWindowExW(WINDOW_EX_STYLE(0), CLASS, w!("A30 Rosa"), WINDOW_STYLE(0), 0, 0, 0, 0, HWND::default(), HMENU::default(), inst, None) else {
            return;
        };
        add_icon(h);
        let mut m = MSG::default();
        while GetMessageW(&mut m, HWND::default(), 0, 0).0 > 0 {
            let _ = TranslateMessage(&m);
            DispatchMessageW(&m);
        }
    }
}
