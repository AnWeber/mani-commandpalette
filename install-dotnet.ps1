# Installs the .NET 9 SDK per-user (no admin) into %LOCALAPPDATA%\Microsoft\dotnet, as expected by build.ps1.
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$script = Join-Path $env:TEMP 'dotnet-install.ps1'
Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile $script
$dir = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
& $script -Channel 9.0 -InstallDir $dir -NoPath
& (Join-Path $dir 'dotnet.exe') --list-sdks
