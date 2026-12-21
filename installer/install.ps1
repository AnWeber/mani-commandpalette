# Run elevated by the Inno Setup installer: trusts the signing certificate and installs the MSIX.
param(
    [Parameter(Mandatory)][string]$Msix,
    [Parameter(Mandatory)][string]$Cert,
    [string]$Log
)

$ErrorActionPreference = 'Stop'
if ($Log) { Start-Transcript -Path $Log -Force | Out-Null }

try {
    # Self-signed package: the certificate must be trusted machine-wide before Add-AppxPackage accepts it.
    Import-Certificate -FilePath $Cert -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null

    # Replace an older version if present (keeps user settings, they live outside the package files).
    Add-AppxPackage -Path $Msix -ForceApplicationShutdown
    Write-Host 'Mani Command Palette installed.'
}
catch {
    Write-Error $_
    exit 1
}
finally {
    if ($Log) { Stop-Transcript | Out-Null }
}
