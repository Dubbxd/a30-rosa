//! Icono dibujado por código: unos audífonos blancos sobre un círculo rosa.
fn over(dst: &mut [f32; 4], c: [f32; 3], a: f32) {
    for i in 0..3 {
        dst[i] = c[i] * a + dst[i] * (1.0 - a);
    }
    dst[3] = a + dst[3] * (1.0 - a);
}

/// Píxeles BGRA, de arriba abajo.
pub fn bgra(n: usize) -> Vec<u8> {
    let mut out = Vec::with_capacity(n * n * 4);
    let px = 1.0 / n as f32;
    let cover = |d: f32| (0.5 - d / px).clamp(0.0, 1.0); // d: distancia con signo
    for y in 0..n {
        for x in 0..n {
            let (u, v) = ((x as f32 + 0.5) * px - 0.5, (y as f32 + 0.5) * px - 0.5);
            let mut p = [1.0, 0.7, 0.82, 0.0];
            let t = v + 0.5;
            let bg = [0.98 - 0.05 * t, 0.66 - 0.16 * t, 0.80 - 0.08 * t];
            over(&mut p, bg, cover((u * u + v * v).sqrt() - 0.49));
            let white = [1.0, 0.98, 0.99];
            // Diadema: semicírculo superior.
            if v < 0.06 {
                let r = (u * u + (v - 0.04) * (v - 0.04)).sqrt();
                over(&mut p, white, cover((r - 0.25).abs() - 0.035));
            }
            // Almohadillas: rectángulos redondeados.
            for cx in [-0.24f32, 0.24] {
                let (dx, dy) = ((u - cx).abs() - 0.03, (v - 0.12).abs() - 0.07);
                let d = (dx.max(0.0).powi(2) + dy.max(0.0).powi(2)).sqrt() + dx.max(dy).min(0.0) - 0.045;
                over(&mut p, white, cover(d));
            }
            let b = |f: f32| (f.clamp(0.0, 1.0) * 255.0) as u8;
            out.extend([b(p[2]), b(p[1]), b(p[0]), b(p[3])]);
        }
    }
    out
}

/// Archivo .ico con varios tamaños.
pub fn ico() -> Vec<u8> {
    let sizes = [16usize, 32, 48, 64];
    let imgs: Vec<Vec<u8>> = sizes
        .iter()
        .map(|&n| {
            let mut d = vec![];
            d.extend(40u32.to_le_bytes());
            d.extend((n as i32).to_le_bytes());
            d.extend((2 * n as i32).to_le_bytes());
            d.extend(1u16.to_le_bytes());
            d.extend(32u16.to_le_bytes());
            d.extend([0u8; 24]);
            let px = bgra(n);
            for row in px.chunks(n * 4).rev() {
                d.extend(row);
            }
            d.extend(vec![0u8; n.div_ceil(32) * 4 * n]); // máscara AND vacía
            d
        })
        .collect();
    let mut f = vec![0, 0, 1, 0, sizes.len() as u8, 0];
    let mut off = 6 + 16 * sizes.len();
    for (n, d) in sizes.iter().zip(&imgs) {
        f.extend([*n as u8, *n as u8, 0, 0, 1, 0, 32, 0]);
        f.extend((d.len() as u32).to_le_bytes());
        f.extend((off as u32).to_le_bytes());
        off += d.len();
    }
    for d in imgs {
        f.extend(d);
    }
    f
}
