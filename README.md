# A30 Rosa 🎀

Panel lateral ligero para usar los audífonos Astro A30 en Windows, en tonos rosa pastel.

> En desarrollo: todavía no hay una versión publicada.

- Volumen, micrófono y mezcla por aplicación
- Tope de volumen y restauración al reconectar
- Cuatro perfiles
- Selección de la salida de audio
- Registro de diagnóstico para entender los saltos de volumen al reconectar

El panel solo es accesible desde tu PC (`127.0.0.1`) y la app no envía datos a internet.
Los reportes USB propietarios de los audífonos solo se leen; nunca se les escribe.

EQ interno, sidetone, noise gate y batería no están disponibles: su protocolo no está documentado.

## Versión PowerShell

No necesita compilarse ni permisos de administrador. Se abre como barra lateral a la derecha de la pantalla.

```powershell
powershell -ExecutionPolicy Bypass -File .\powershell\instalar.ps1
```

Para quitarla, añade `-Desinstalar`. Está en pruebas: aún no se ha confirmado que corrija el salto de volumen.

### Para todos los usuarios de la PC

```powershell
powershell -ExecutionPolicy Bypass -File .\powershell\instalar-todos.ps1
```

Pide permiso de administrador una vez e instala en `Archivos de programa`. Cada persona tiene sus propios ajustes
en `%LOCALAPPDATA%\A30RosaPS` y activa el inicio con Windows desde su panel. Con varias sesiones abiertas, solo vigila
el volumen la que está en pantalla. Se quita con `-Desinstalar` o desde la configuración de Windows; los ajustes se conservan.
Si una cuenta ya tenía la instalación individual, conviene quitarla antes con `instalar.ps1 -Desinstalar`, que borra sus ajustes.

## Compilar la versión en Rust

```
cargo build --release
```

`A30Rosa.exe --install` instala para el usuario actual y `--uninstall` lo quita.

Proyecto independiente, sin relación con Logitech ni ASTRO Gaming. Licencia MIT.
