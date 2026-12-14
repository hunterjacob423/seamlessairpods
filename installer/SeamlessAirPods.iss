; Inno Setup script. Built by .github/workflows/build.yml:
;   iscc /DAppVersion=0.1.0 installer\SeamlessAirPods.iss
; Expects the published app in .\publish and writes .\dist\SeamlessAirPods-Setup.exe

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#define AppName "Seamless AirPods"
#define AppExe "AirPodsTray.exe"
#define AppGuid "6B0C4B0E-3C0B-4C55-9E0A-5D1B6E0F7A42"
#define AppUrl "https://github.com/hunterjacob423/seamlessairpods"

[Setup]
; Never change AppGuid: it is how updates and uninstall find the existing install.
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=hunterjacob423
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
; Per-user install: no administrator prompt.
PrivilegesRequired=lowest
DefaultDirName={autopf}\SeamlessAirPods
DisableProgramGroupPage=yes
DisableDirPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
UsePreviousTasks=no
; The running app is closed in [Code] below.
CloseApplications=no
SetupIconFile=..\AirPodsTray\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\dist
OutputBaseFilename=SeamlessAirPods-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Tasks]
; Only offered on the first install, so an update never undoes what the user changed since.
Name: "desktopicon"; Description: "Add a desktop icon"; Check: IsFirstInstall
Name: "autostart"; Description: "Start with Windows"; Check: IsFirstInstall

[InstallDelete]
; Remove files of the previous version that the new one may no longer ship.
Type: filesandordirs; Name: "{app}\*"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "AirPods battery and connection"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "AirPods battery and connection"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "--autostart on"; Tasks: autostart; Flags: runhidden
Filename: "{app}\{#AppExe}"; Description: "Open {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--autostart off"; Flags: runhidden; RunOnceId: "AutoStartOff"

[Code]
var
  FirstInstall: Boolean;

function InitializeSetup(): Boolean;
begin
  FirstInstall := not RegKeyExists(HKCU,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' + '{#AppGuid}' + '}_is1');
  Result := True;
end;

function IsFirstInstall(): Boolean;
begin
  Result := FirstInstall;
end;

procedure StopApp();
var
  ResultCode: Integer;
begin
  { Tray-only app with nothing to save, so ending it is safe. Fails harmlessly if not running. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopApp();
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    StopApp();
end;
