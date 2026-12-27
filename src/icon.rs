//! Icono "Lazo". `assets/a30.ico` lo genera `WriteIcon` en `powershell/A30Rosa.cs`.
const ICO: &[u8] = include_bytes!("../assets/a30.ico");

fn u32_at(i: usize) -> usize {
    u32::from_le_bytes([ICO[i], ICO[i + 1], ICO[i + 2], ICO[i + 3]]) as usize
}

/// Píxeles BGRA, de arriba abajo. `n`: uno de los tamaños sin comprimir (16, 20, 24, 32, 48 o 64).
pub fn bgra(n: usize) -> Vec<u8> {
    for e in (6..6 + 16 * ICO[4] as usize).step_by(16) {
        if ICO[e] as usize == n {
            let start = u32_at(e + 12) + 40;
            let px = &ICO[start..start + n * n * 4];
            return px.chunks(n * 4).rev().flatten().copied().collect();
        }
    }
    vec![0; n * n * 4]
}

/// Archivo .ico con varios tamaños.
pub fn ico() -> Vec<u8> {
    ICO.to_vec()
}
