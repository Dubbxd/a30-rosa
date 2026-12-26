//! Servidor HTTP mínimo, accesible solo desde 127.0.0.1.
use crate::audio::{self, Vol};
use crate::{setup, state};
use serde_json::{json, Value};
use std::io::{Read, Write};
use std::net::{TcpListener, TcpStream};
use std::time::Duration;
use windows::Win32::Media::Audio::{eCapture, eRender, EDataFlow};

const PAGE: &str = include_str!("panel.html");

pub fn start() -> Option<u16> {
    let l = (47830..47850).find_map(|p| TcpListener::bind(("127.0.0.1", p)).ok())?;
    let port = l.local_addr().ok()?.port();
    let token = windows::core::GUID::new().map(|g| format!("{:032x}", g.to_u128())).ok()?;
    std::thread::spawn(move || {
        for s in l.incoming().flatten() {
            let token = token.clone();
            std::thread::spawn(move || {
                let _com = audio::com_init();
                let _ = handle(s, port, &token);
            });
        }
    });
    Some(port)
}

fn handle(mut s: TcpStream, port: u16, token: &str) -> std::io::Result<()> {
    s.set_read_timeout(Some(Duration::from_secs(5)))?;
    let mut buf = vec![];
    let mut tmp = [0u8; 4096];
    let head_end = loop {
        let n = s.read(&mut tmp)?;
        if n == 0 {
            return Ok(());
        }
        buf.extend_from_slice(&tmp[..n]);
        if let Some(i) = buf.windows(4).position(|w| w == b"\r\n\r\n") {
            break i + 4;
        }
        if buf.len() > 32_768 {
            return Ok(());
        }
    };
    let head = String::from_utf8_lossy(&buf[..head_end]).to_string();
    let header = |k: &str| {
        head.lines().skip(1).find_map(|l| {
            let (a, b) = l.split_once(':')?;
            a.eq_ignore_ascii_case(k).then(|| b.trim().to_string())
        })
    };
    // Comprobar Host evita que otra web llegue aquí mediante DNS rebinding.
    if header("host").as_deref() != Some(&format!("127.0.0.1:{port}")) {
        return reply(&mut s, "403 Forbidden", "text/plain", b"");
    }
    let mut first = head.split_whitespace();
    let method = first.next().unwrap_or("");
    let path = first.next().unwrap_or("");
    if method == "GET" && path == "/" {
        return reply(&mut s, "200 OK", "text/html; charset=utf-8", PAGE.replace("__TOKEN__", token).as_bytes());
    }
    if header("x-a30").as_deref() != Some(token) {
        return reply(&mut s, "403 Forbidden", "text/plain", b"");
    }
    let len: usize = header("content-length").and_then(|v| v.parse().ok()).unwrap_or(0);
    if len > 32_768 {
        return reply(&mut s, "413 Payload Too Large", "text/plain", b"");
    }
    while buf.len() < head_end + len {
        let n = s.read(&mut tmp)?;
        if n == 0 {
            return Ok(());
        }
        buf.extend_from_slice(&tmp[..n]);
    }
    let out = match (method, path) {
        ("GET", "/api/state") => snapshot(),
        ("POST", "/api/do") => {
            let v: Value = serde_json::from_slice(&buf[head_end..head_end + len]).unwrap_or(Value::Null);
            json!({ "ok": action(&v).is_some() })
        }
        _ => return reply(&mut s, "404 Not Found", "text/plain", b""),
    };
    reply(&mut s, "200 OK", "application/json", out.to_string().as_bytes())
}

fn reply(s: &mut TcpStream, code: &str, ctype: &str, body: &[u8]) -> std::io::Result<()> {
    write!(
        s,
        "HTTP/1.1 {code}\r\nContent-Type: {ctype}\r\nContent-Length: {}\r\nCache-Control: no-store\r\n\
         X-Frame-Options: DENY\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n",
        body.len()
    )?;
    s.write_all(body)
}

fn level(flow: EDataFlow) -> Value {
    let Some(e) = audio::find_a30(flow) else { return Value::Null };
    match Vol::open(&e.id).and_then(|v| Ok((v.get()?, v.muted()?))) {
        Ok((vol, muted)) => json!({ "vol": vol, "muted": muted }),
        Err(_) => Value::Null,
    }
}

/// Las apps se listan en los A30 o, si no están, en la salida predeterminada.
fn mix_target() -> Option<String> {
    let list = audio::endpoints(eRender).ok()?;
    list.iter().find(|e| audio::is_a30(&e.name)).or_else(|| list.iter().find(|e| e.default)).map(|e| e.id.clone())
}

fn snapshot() -> Value {
    let c = state::cfg().clone();
    json!({
        "out": level(eRender),
        "mic": level(eCapture),
        "outputs": audio::endpoints(eRender).unwrap_or_default(),
        "apps": mix_target().and_then(|id| audio::apps(&id).ok()).unwrap_or_default(),
        "cfg": c,
        "installed": setup::is_installed(),
        "autostart": setup::autostart(),
        "log": state::log_lines(),
    })
}

fn action(v: &Value) -> Option<()> {
    let num = |k: &str| v[k].as_f64().filter(|x| (0.0..=1.0).contains(x)).map(|x| x as f32);
    let flag = |k: &str| v[k].as_bool();
    match v["do"].as_str()? {
        kind @ ("out" | "mic") => {
            let e = audio::find_a30(if kind == "out" { eRender } else { eCapture })?;
            let vol = Vol::open(&e.id).ok()?;
            if let Some(x) = num("vol") {
                let x = if kind == "out" { state::capped(&state::cfg(), x) } else { x };
                vol.set(x).ok()?;
            }
            if let Some(m) = flag("muted") {
                vol.mute(m).ok()?;
            }
        }
        "app" => audio::set_app(&mix_target()?, v["name"].as_str()?, num("vol"), flag("muted")).ok()?,
        "default" => {
            // Solo se aceptan ids que existan en la lista actual.
            let id = v["id"].as_str()?;
            audio::endpoints(eRender).ok()?.iter().find(|e| e.id == id)?;
            audio::set_default(id).ok()?;
            state::log("Salida predeterminada cambiada");
        }
        "cfg" => {
            let mut c = state::cfg();
            if let Some(b) = flag("restore") {
                c.restore = b;
            }
            if let Some(b) = flag("limit") {
                c.limit = b;
            }
            if let Some(b) = flag("auto_resync") {
                c.auto_resync = b;
            }
            if let Some(x) = num("cap") {
                c.cap = x.max(0.1);
            }
            state::save(&c);
        }
        "resync" => return state::resync_now().then_some(()),
        "profile" => return state::apply_profile(v["i"].as_u64()? as usize).then_some(()),
        "profile_save" => {
            let vol = Vol::open(&audio::find_a30(eRender)?.id).ok()?.get().ok()?;
            let mic = audio::find_a30(eCapture).and_then(|e| Vol::open(&e.id).ok()?.get().ok());
            let mut c = state::cfg();
            let p = c.profiles.get_mut(v["i"].as_u64()? as usize)?;
            p.vol = vol;
            p.mic = mic.unwrap_or(p.mic);
            state::save(&c);
        }
        "mark" => state::log("★ MARCA: aquí pasó el fallo"),
        "autostart" => return setup::set_autostart(flag("on")?).then_some(()),
        _ => return None,
    }
    Some(())
}
