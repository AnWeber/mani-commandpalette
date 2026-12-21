<#
.SYNOPSIS
  Builds the Mani Command Palette extension and its installer (Windows, x64).

.DESCRIPTION
  1. dotnet publish (self-contained, single file)
  2. assembles + signs an MSIX (self-signed certificate "CN=ManiCommandPalette", created on first run)
  3. compiles the Inno Setup installer that trusts the certificate and installs the MSIX

  The sources are mirrored to a local folder first, because MSBuild is unreliable on \\wsl.localhost paths.
  Results are copied back to <repo>\out.

.PARAMETER Version
  Semantic version (x.y.z). The MSIX version becomes x.y.z.0.
#>
param(
    [string]$Version = '0.1.0',
    [string]$DotnetDir = "$env:LOCALAPPDATA\Microsoft\dotnet"
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Step($msg) { Write-Host "`n=== $msg" -ForegroundColor Cyan }

$repo = $PSScriptRoot
$work = Join-Path $env:LOCALAPPDATA 'ManiCommandPalette-build'
$tools = Join-Path $work '_tools'
$out = Join-Path $work 'out'
$stage = Join-Path $out 'stage'
$publish = Join-Path $out 'publish'
$layout = Join-Path $out 'layout'

$dotnet = Join-Path $DotnetDir 'dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = (Get-Command dotnet -ErrorAction Stop).Source }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

# --- 0. mirror sources --------------------------------------------------------------------------
Step "Mirroring sources to $work"
New-Item -ItemType Directory -Force -Path $work, $tools | Out-Null
robocopy $repo $work /MIR /XD out bin obj .git _tools /XF *.user /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE)" }
# /MIR purges extras (incl. nothing we need: _tools/out are excluded from purge via /XD)

# --- 1. publish ---------------------------------------------------------------------------------
Step 'dotnet publish'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
& $dotnet publish (Join-Path $work 'src\ManiCommandPalette.csproj') -c Release -r win-x64 `
    -p:Version=$Version -o $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# --- 2. MSIX ------------------------------------------------------------------------------------
Step 'Locating makeappx / signtool'
$sdkBin = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1 | ForEach-Object { $_.DirectoryName }
if (-not $sdkBin) {
    $buildToolsVersion = '10.0.26100.4188'
    $pkgDir = Join-Path $tools "Microsoft.Windows.SDK.BuildTools.$buildToolsVersion"
    if (-not (Test-Path $pkgDir)) {
        Write-Host "Downloading Microsoft.Windows.SDK.BuildTools $buildToolsVersion from nuget.org"
        $nupkg = Join-Path $tools 'buildtools.zip'
        Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.buildtools/$buildToolsVersion/microsoft.windows.sdk.buildtools.$buildToolsVersion.nupkg" -OutFile $nupkg
        Expand-Archive $nupkg -DestinationPath $pkgDir -Force
        Remove-Item $nupkg
    }
    $sdkBin = Get-ChildItem "$pkgDir\bin\10.*\x64\makeappx.exe" | Sort-Object FullName -Descending |
        Select-Object -First 1 | ForEach-Object { $_.DirectoryName }
}
$makeappx = Join-Path $sdkBin 'makeappx.exe'
$signtool = Join-Path $sdkBin 'signtool.exe'
Write-Host "Using $sdkBin"

Step 'Preparing MSIX layout'
New-Item -ItemType Directory -Force -Path $layout, $stage | Out-Null
Copy-Item "$publish\*" $layout -Recurse -Force
# The SDK targets skip SplashScreen*.png in the publish output, but the manifest references it.
New-Item -ItemType Directory -Force -Path (Join-Path $layout 'Assets') | Out-Null
Copy-Item (Join-Path $work 'src\Assets\*') (Join-Path $layout 'Assets') -Force
$manifest = (Get-Content (Join-Path $work 'src\Package.appxmanifest') -Raw).Replace('@VERSION@', "$Version.0")
Set-Content -Path (Join-Path $layout 'AppxManifest.xml') -Value $manifest -Encoding UTF8
Get-ChildItem $layout -Include *.pdb -Recurse | Remove-Item -Force

Step 'Packing MSIX'
$msix = Join-Path $stage 'ManiCommandPalette.msix'
& $makeappx pack /d $layout /p $msix /o
if ($LASTEXITCODE -ne 0) { throw 'makeappx failed' }

Step 'Signing MSIX'
$subject = 'CN=ManiCommandPalette'
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $subject -and $_.NotAfter -gt (Get-Date).AddDays(30) } |
    Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) {
    Write-Host 'Creating self-signed code-signing certificate (valid 5 years)'
    $cert = New-SelfSignedCertificate -Type Custom -Subject $subject -KeyUsage DigitalSignature `
        -FriendlyName 'Mani Command Palette' -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(5) `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
}
Export-Certificate -Cert $cert -FilePath (Join-Path $stage 'ManiCommandPalette.cer') | Out-Null
& $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $msix
if ($LASTEXITCODE -ne 0) { throw 'signtool failed' }

# --- 3. installer -------------------------------------------------------------------------------
Step 'Compiling installer (Inno Setup)'
$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found. Install it: winget install JRSoftware.InnoSetup --scope user' }

Push-Location (Join-Path $work 'installer')
try {
    & $iscc "/DAppVersion=$Version" "/DStageDir=$stage" "/DOutDir=$out" setup.iss
    if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' }
}
finally { Pop-Location }

# --- 4. copy results back -----------------------------------------------------------------------
Step 'Copying artifacts'
$dest = Join-Path $repo 'out'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item (Join-Path $out "ManiCommandPalette-Setup-$Version.exe") $dest -Force
Copy-Item $msix $dest -Force
Copy-Item (Join-Path $stage 'ManiCommandPalette.cer') $dest -Force

Write-Host "`nDone:" -ForegroundColor Green
Get-ChildItem $dest | ForEach-Object { '{0,-45} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
