# Run by the Inno Setup uninstaller: removes the package and the trusted certificate.
param(
    [string]$Cert
)

$ErrorActionPreference = 'SilentlyContinue'

Get-AppxPackage -Name 'ManiCommandPalette' | Remove-AppxPackage

if ($Cert -and (Test-Path $Cert)) {
    $thumbprint = (New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $Cert).Thumbprint
    Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Thumbprint -eq $thumbprint | Remove-Item
}
