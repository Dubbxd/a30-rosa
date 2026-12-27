# Runbook: salto de volumen de los A30

Objetivo: descubrir, con uso normal, qué provoca que el audio de la PC se solape o suba de golpe, y ajustar la app.

## Reglas
- Solo observar. No cambiar volumen, salida predeterminada, dispositivos ni servicios, y no reproducir sonidos.
- No escribir en los canales HID de los A30.
- No cerrar ni reiniciar aplicaciones. No abrir ventanas.
- Los registros son privados: viven en `registros/`, que Git ignora. Nunca se publican.
- Las reparaciones son cambios en el código de la app, en la rama local `uso-real`. No se suben ni se unen a `main` sin permiso.

## Grabador
`herramientas/grabador.ps1` guarda `registros/a30-AAAA-MM-DD.log` y termina solo a medianoche.
Solo puede haber uno en marcha; un segundo se cierra solo. Límite: 20 MB por día.

| Marca | Significado |
|---|---|
| `APARECE` / `DESAPARECE` | Windows creó, activó o quitó una salida de los A30 |
| `VOL` | Cambió el volumen de Windows |
| `SALTO` | Subió 15 puntos o más en medio segundo (puede ser la persona) |
| `SUENA` | Aplicaciones que reproducen audio; solo el nombre |
| `PREDETERMINADA` | Cambió la salida predeterminada |
| `HID` | Señal del receptor |
| `LATIDO` | Cada 10 minutos: el grabador sigue vivo |

El registro no mide lo que se oye en los audífonos. Si suena fuerte y no hay `VOL`, el cambio ocurrió dentro de los A30.

## Revisión periódica
1. Comprobar que hay líneas o `LATIDO` de los últimos 15 minutos. Si no, reiniciar el grabador.
2. Leer solo lo nuevo desde la última revisión.
3. Buscar `SALTO`, `APARECE` y salidas `Voice`, y qué `HID` o `SUENA` hay alrededor.
4. Anotar en `registros/hallazgos.md`: hora, hecho, hipótesis y confianza. Separar hechos de suposiciones.
5. Corregir la app solo si hay evidencia. Un cambio pequeño por hallazgo, con commit en `uso-real`.
6. Lo que no se ha compilado se anota como «sin compilar»: esta PC no puede compilar con el Control inteligente de aplicaciones activo.

## App en uso: version PowerShell
Se instala en `%USERPROFILE%\A30Rosa` (código en `powershell/`).
- Su registro es `%USERPROFILE%\A30Rosa\datos\diagnostico.log`. Leerlo junto al del grabador.
- Desde que se instala, la app también cambia el volumen: «Tope aplicado», «Volumen restaurado» y «Volumen reenviado» son suyos, no del fallo. Al reenviar baja 4 puntos y vuelve.
- Trata cualquier señal nueva de COL02, COL03 o COL04 como posible reconexión. Si reenvía demasiado durante el uso normal, hay que afinarlo.
- Las correcciones se prueban aparte, con `-Datos` en otra carpeta y las correcciones de volumen apagadas. No reinstalar ni reiniciar la app abierta sin permiso.
- Quitarla: `instalar.ps1 -Desinstalar`.
## Si ocurre el fallo
Anotar la hora aproximada, qué se hizo justo antes (app móvil, consola, apagado) y si mover un punto el volumen lo corrigió.

## Hechos e hipótesis
Están en `registros/hallazgos.md`, que es privado. Leerlo antes de cada revisión.
