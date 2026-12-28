# A30 Rosa para PowerShell 5.1. -Fondo: sin abrir el panel. -Datos: carpeta de ajustes.
param([switch]$Fondo, [string]$Datos)
$ErrorActionPreference = 'Stop'
if (-not $Datos) {
    # Instalada para todos los usuarios: cada persona guarda lo suyo en su propia carpeta.
    if (Test-Path (Join-Path $PSScriptRoot 'todos')) { $Datos = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'A30RosaPS' }
    else { $Datos = Join-Path $PSScriptRoot 'datos' }
}
try {
    Add-Type -Path (Join-Path $PSScriptRoot 'A30Rosa.cs') -ReferencedAssemblies System.Core, System.Drawing, System.Windows.Forms, System.Web.Extensions
    [A30RosaPS.App]::Run($PSScriptRoot, $Datos, [bool]$Fondo)
}
catch {
    $null = New-Item -ItemType Directory -Force $Datos
    "$(Get-Date -Format s) $($_ | Out-String)" | Out-File (Join-Path $Datos 'error.log') -Append -Encoding utf8
    throw
}
