; Inno Setup script for the Mani Command Palette extension.
; Compiled by build.ps1, which passes /DAppVersion=... /DStageDir=... /DOutDir=...
; The installer ships a signed MSIX: Command Palette only discovers extensions that have package identity.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef StageDir
  #define StageDir "..\out\stage"
#endif
#ifndef OutDir
  #define OutDir "..\out"
#endif

[Setup]
AppId={{5A1B7C0E-3D42-4F57-9C57-6B1F0E2A8D13}
AppName=Mani Command Palette
AppVersion={#AppVersion}
AppPublisher=ManiCommandPalette
DefaultDirName={autopf}\ManiCommandPalette
DisableProgramGroupPage=yes
DisableDirPage=yes
OutputDir={#OutDir}
OutputBaseFilename=ManiCommandPalette-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
MinVersion=10.0.19041
; Trusting the self-signed certificate (LocalMachine\TrustedPeople) requires elevation.
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayName=Mani Command Palette

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#StageDir}\ManiCommandPalette.msix"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\ManiCommandPalette.cer"; DestDir: "{app}"; Flags: ignoreversion
Source: "install.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "uninstall.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Code]
function PowerShellExe(): String;
begin
  Result := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
end;

function IsCommandPaletteInstalled(): Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(PowerShellExe(), '-NoProfile -NonInteractive -Command "if (Get-AppxPackage -Name Microsoft.CommandPalette) { exit 0 } else { exit 1 }"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not IsCommandPaletteInstalled() then
  begin
    if MsgBox('PowerToys Command Palette was not found on this machine.' + #13#10 +
              'The extension can be installed anyway, but it only shows up once PowerToys (with Command Palette) is installed.' + #13#10#13#10 +
              'Continue?', mbConfirmation, MB_YESNO) = IDNO then
      Result := False;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  Params: String;
begin
  if CurStep = ssPostInstall then
  begin
    WizardForm.StatusLabel.Caption := 'Registering the Command Palette extension...';
    Params := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\install.ps1') + '"' +
              ' -Msix "' + ExpandConstant('{app}\ManiCommandPalette.msix') + '"' +
              ' -Cert "' + ExpandConstant('{app}\ManiCommandPalette.cer') + '"' +
              ' -Log "' + ExpandConstant('{tmp}\mani-install.log') + '"';
    if (not Exec(PowerShellExe(), Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
    begin
      SuppressibleMsgBox('The extension package could not be registered (exit code ' + IntToStr(ResultCode) + ').' + #13#10 +
        'Log: ' + ExpandConstant('{tmp}\mani-install.log'), mbError, MB_OK, IDOK);
      Abort;
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    Exec(PowerShellExe(), '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\uninstall.ps1') + '"' +
         ' -Cert "' + ExpandConstant('{app}\ManiCommandPalette.cer') + '"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;
