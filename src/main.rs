#![windows_subsystem = "windows"]
mod audio;
mod icon;
mod server;
mod setup;
mod state;
mod tray;

use windows::core::w;
use windows::Win32::Foundation::{GetLastError, ERROR_ALREADY_EXISTS};
use windows::Win32::System::Threading::CreateMutexW;

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let has = |a: &str| args.iter().any(|x| x == a);
    let quiet = has("--quiet");
    // El mismo .exe es el instalador cuando su nombre contiene "setup".
    let is_setup = std::env::current_exe()
        .ok()
        .and_then(|p| p.file_stem().map(|s| s.to_string_lossy().to_lowercase().contains("setup")))
        .unwrap_or(false);
    if has("--uninstall") {
        std::process::exit(setup::uninstall(quiet));
    }
    if has("--install") || (is_setup && !has("--bg")) {
        std::process::exit(setup::install(quiet));
    }

    let port_file = state::data_dir().join("puerto");
    // Una sola instancia: la segunda solo abre el panel de la primera.
    let _mutex = unsafe { CreateMutexW(None, false, w!("Local\\A30RosaInstancia")) };
    if unsafe { GetLastError() } == ERROR_ALREADY_EXISTS {
        if let Some(p) = std::fs::read_to_string(&port_file).ok().and_then(|s| s.trim().parse().ok()) {
            tray::open_panel(p);
        }
        return;
    }
    state::start();
    let Some(port) = server::start() else {
        state::log("No hay ningún puerto local libre");
        return;
    };
    let _ = std::fs::write(&port_file, port.to_string());
    if !has("--bg") {
        tray::open_panel(port);
    }
    tray::run(port);
}
