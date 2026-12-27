# Instala A30 Rosa para el usuario actual, sin permisos de administrador.
#   instalar.ps1               instala o actualiza y abre el panel
#   instalar.ps1 -Desinstalar  quita la app, sus ajustes y sus accesos directos
param([switch]$Desinstalar, [string]$Destino = (Join-Path $env:USERPROFILE 'A30Rosa'))
$ErrorActionPreference = 'Stop'
$propios = 'A30Rosa.ps1', 'A30Rosa.cs', 'panel.html', 'lazo2.ico', 'lazo.ico', 'a30.ico', 'instalar.ps1', 'instalado'
$enlaces = @(
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'A30 Rosa.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'A30 Rosa.lnk'))
$inicio = Join-Path ([Environment]::GetFolderPath('Startup')) 'A30 Rosa.lnk'

# Cierra solo la copia instalada en $Destino.
$script = Join-Path $Destino 'A30Rosa.ps1'
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
    Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.Contains("-File `"$script`"") } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -Confirm:$false }

if ($Desinstalar) {
    foreach ($l in $enlaces + $inicio) { if (Test-Path $l) { Remove-Item $l -Confirm:$false } }
    $datos = Join-Path $Destino 'datos'
    if ((Test-Path (Join-Path $Destino 'instalado')) -and (Test-Path $datos)) { Remove-Item $datos -Recurse -Force -Confirm:$false }
    foreach ($f in $propios) { $p = Join-Path $Destino $f; if (Test-Path $p) { Remove-Item $p -Confirm:$false } }
    if ((Test-Path $Destino) -and -not (Get-ChildItem $Destino -Force)) { Remove-Item $Destino -Confirm:$false }
    'A30 Rosa se desinstalo.'
    return
}

$null = New-Item -ItemType Directory -Force $Destino
$panel = Join-Path $PSScriptRoot 'panel.html'
if (-not (Test-Path $panel)) { $panel = Join-Path (Split-Path $PSScriptRoot) 'src\panel.html' }
foreach ($f in (Join-Path $PSScriptRoot 'A30Rosa.ps1'), (Join-Path $PSScriptRoot 'A30Rosa.cs'), $PSCommandPath, $panel) {
    $d = Join-Path $Destino (Split-Path $f -Leaf)
    if ($f -ne $d) { Copy-Item $f $d -Force }
}
Add-Type -Path (Join-Path $Destino 'A30Rosa.cs') -ReferencedAssemblies System.Core, System.Drawing, System.Windows.Forms, System.Web.Extensions
[A30RosaPS.App]::WriteIcon((Join-Path $Destino 'lazo2.ico'))
foreach ($v in 'a30.ico', 'lazo.ico') { $v = Join-Path $Destino $v; if (Test-Path $v) { Remove-Item $v -Confirm:$false } }
foreach ($l in $enlaces) { [A30RosaPS.App]::Shortcut($l, $Destino, $false) }
Set-Content (Join-Path $Destino 'instalado') (Get-Date -Format s)
Start-Process $enlaces[0]
"A30 Rosa instalado en $Destino"
