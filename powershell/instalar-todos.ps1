# Instala A30 Rosa para todos los usuarios de la PC. Pide permiso de administrador una vez.
#   instalar-todos.ps1               instala o actualiza
#   instalar-todos.ps1 -Desinstalar  quita la app; cada cuenta conserva sus ajustes
# La app va en Archivos de programa y los ajustes de cada persona en %LOCALAPPDATA%\A30RosaPS.
param([switch]$Desinstalar, [switch]$Elevado)
$ErrorActionPreference = 'Stop'

function Test-Admin {
    $yo = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    $yo.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Admin)) {
    if ($Elevado) { throw 'No se obtuvo el permiso de administrador.' }
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Elevado"
    if ($Desinstalar) { $a += ' -Desinstalar' }
    $p = Start-Process powershell.exe -Verb RunAs -ArgumentList $a -Wait -PassThru
    exit $p.ExitCode
}

# Ruta fija: solo un administrador puede escribir ahi, asi ninguna cuenta cambia lo que ejecutan las demas.
$programas = $env:ProgramW6432
if (-not $programas) { $programas = $env:ProgramFiles }
$destino = Join-Path $programas 'A30 Rosa'
$propios = 'A30Rosa.ps1', 'A30Rosa.cs', 'panel.html', 'lazo2.ico', 'instalar-todos.ps1', 'instalado', 'todos'
$enlaces = @(
    (Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'A30 Rosa.lnk'),
    (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'A30 Rosa.lnk'))
$registro = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\A30RosaPS'
$script = Join-Path $destino 'A30Rosa.ps1'

# Carpetas de las personas con cuenta en esta PC.
function Get-Perfiles {
    Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\*' |
        Where-Object { $_.PSChildName -like 'S-1-5-21-*' -or $_.PSChildName -like 'S-1-12-1-*' } |
        ForEach-Object { $_.ProfileImagePath } | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
}

# Cierra esta instalacion en todas las sesiones; las instalaciones de un solo usuario no se tocan.
function Stop-App {
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
        Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.Contains("-File `"$script`"") } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -Confirm:$false -ErrorAction SilentlyContinue }
}

function Uninstall-App {
    Stop-App
    foreach ($l in $enlaces) { if (Test-Path -LiteralPath $l) { Remove-Item -LiteralPath $l -Confirm:$false } }
    # Inicio con Windows de cada cuenta: solo si apunta a esta instalacion.
    $sh = New-Object -ComObject WScript.Shell
    foreach ($p in Get-Perfiles) {
        $l = Join-Path $p 'AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\A30 Rosa.lnk'
        try {
            if ((Test-Path -LiteralPath $l) -and $sh.CreateShortcut($l).Arguments.Contains("`"$script`"")) { Remove-Item -LiteralPath $l -Confirm:$false }
        }
        catch { Write-Warning "No se pudo quitar $l" }
    }
    foreach ($f in $propios) { $f = Join-Path $destino $f; if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Confirm:$false } }
    if ((Test-Path -LiteralPath $destino) -and -not (Get-ChildItem -LiteralPath $destino -Force)) { Remove-Item -LiteralPath $destino -Confirm:$false }
    if (Test-Path $registro) { Remove-Item $registro -Confirm:$false }
    'A30 Rosa se desinstalo para todos los usuarios.'
    'Los ajustes de cada persona siguen en %LOCALAPPDATA%\A30RosaPS; se puede borrar esa carpeta.'
}

function Install-App {
    # Se compila antes de tocar nada: si falla, lo ya instalado sigue igual.
    Add-Type -Path (Join-Path $PSScriptRoot 'A30Rosa.cs') -ReferencedAssemblies System.Core, System.Drawing, System.Windows.Forms, System.Web.Extensions
    $panel = Join-Path $PSScriptRoot 'panel.html'
    if (-not (Test-Path -LiteralPath $panel)) { $panel = Join-Path (Split-Path $PSScriptRoot) 'src\panel.html' }
    if (-not (Test-Path -LiteralPath $panel)) { throw 'Falta panel.html. Copia la carpeta completa del proyecto.' }

    Stop-App
    $null = New-Item -ItemType Directory -Force $destino
    foreach ($f in (Join-Path $PSScriptRoot 'A30Rosa.ps1'), (Join-Path $PSScriptRoot 'A30Rosa.cs'), $PSCommandPath, $panel) {
        $d = Join-Path $destino (Split-Path $f -Leaf)
        if ($f -ne $d) { Copy-Item -LiteralPath $f $d -Force }
    }
    [A30RosaPS.App]::WriteIcon((Join-Path $destino 'lazo2.ico'))
    # 'todos' le dice a A30Rosa.ps1 que guarde los ajustes en la carpeta de cada persona.
    foreach ($f in 'todos', 'instalado') { Set-Content (Join-Path $destino $f) (Get-Date -Format s) }
    foreach ($l in $enlaces) { [A30RosaPS.App]::Shortcut($l, $destino, $false) }

    $null = New-Item $registro -Force
    $ps = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
    $datos = @{
        DisplayName = 'A30 Rosa (todos los usuarios)'; DisplayIcon = (Join-Path $destino 'lazo2.ico'); InstallLocation = $destino
        UninstallString = "`"$ps`" -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $destino 'instalar-todos.ps1')`" -Desinstalar"
    }
    foreach ($k in $datos.Keys) { $null = New-ItemProperty $registro -Name $k -Value $datos[$k] -PropertyType String -Force }
    foreach ($k in 'NoModify', 'NoRepair') { $null = New-ItemProperty $registro -Name $k -Value 1 -PropertyType DWord -Force }

    "A30 Rosa instalado para todos los usuarios en $destino"
    'Abrelo desde el acceso directo A30 Rosa. Cada persona activa el inicio con Windows en su panel.'
    foreach ($p in Get-Perfiles) {
        if (Test-Path -LiteralPath (Join-Path $p 'A30Rosa\instalado')) {
            Write-Warning "$p ya tenia una instalacion propia. Desde esa cuenta quitala con: instalar.ps1 -Desinstalar (borra sus ajustes)."
        }
    }
    # No se abre desde aqui: heredaria los permisos de administrador.
}

$codigo = 0
try { if ($Desinstalar) { Uninstall-App } else { Install-App } }
catch { $codigo = 1; Write-Host "ERROR: $($_ | Out-String)" }
if ($Elevado) { $null = Read-Host 'Pulsa Intro para cerrar' }
exit $codigo
