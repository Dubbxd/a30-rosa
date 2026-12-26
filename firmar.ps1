# Firma A30Rosa.exe con tu certificado y genera A30Rosa-Setup.exe.
# El certificado debe estar visible en Windows (token USB o app de la nube del proveedor).
# El PIN o código lo pide el proveedor; este script nunca lo ve ni lo guarda.
param(
    [Parameter(Mandatory)][string]$Exe,
    [string]$Thumbprint,
    [string]$TimestampServer = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path

$certs = @(Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) })
if ($Thumbprint) { $certs = @($certs | Where-Object Thumbprint -eq $Thumbprint) }
if ($certs.Count -eq 0) { throw 'No hay un certificado de firma disponible. Abre primero la app de tu proveedor e inicia sesion.' }
if ($certs.Count -gt 1) {
    $certs | Format-Table Thumbprint, Subject, NotAfter | Out-Host
    throw 'Hay varios certificados. Repite indicando -Thumbprint.'
}
$cert = $certs[0]
# Las versiones de Windows sin actualizar pueden rechazar firmas ECC.
if ($cert.PublicKey.Oid.Value -ne '1.2.840.113549.1.1.1') { Write-Warning 'El certificado no es RSA; un Windows sin actualizar podria rechazarlo.' }
if ($cert.Subject -eq $cert.Issuer) { throw 'El certificado es autofirmado y Windows no lo aceptaria.' }

$null = Set-AuthenticodeSignature -FilePath $Exe -Certificate $cert -HashAlgorithm SHA256 -IncludeChain NotRoot -TimestampServer $TimestampServer
$sig = Get-AuthenticodeSignature $Exe
if ($sig.Status -ne 'Valid') { throw "Firma no valida: $($sig.StatusMessage)" }
if (-not $sig.TimeStamperCertificate) { throw 'Falta el sello de tiempo: la firma caducaria con el certificado.' }

$setup = Join-Path (Split-Path $Exe) 'A30Rosa-Setup.exe'
Copy-Item $Exe $setup -Force
"Listo: $setup"
"Firmado por: $($cert.Subject)"
