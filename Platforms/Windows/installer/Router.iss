; Per-user installer: no administrator rights, nothing outside the user's profile.
; Built by scripts/package-windows.py with /DSourceDir and /DAppVersion.

#ifndef SourceDir
  #error SourceDir is required
#endif
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{6C1E2D5A-7B39-4D53-9C55-0E2F3B9A7E41}
AppName=Corporate VPN Router
AppVersion={#AppVersion}
AppPublisher=Corporate VPN Router
DefaultDirName={localappdata}\Programs\Corporate VPN Router
DefaultGroupName=Corporate VPN Router
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputBaseFilename=CorporateVPNRouter-{#AppVersion}-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\Router.exe
LicenseFile={#SourceDir}\Licenses\GPL-3.txt

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "autostart"; Description: "Запускать Router при входе в Windows"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Corporate VPN Router"; Filename: "{app}\Router.exe"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Corporate VPN Router"; ValueData: """{app}\Router.exe"" --login"; Flags: uninsdeletevalue; Tasks: autostart

[InstallDelete]
; A previous version's engine files must not mix with the new ones.
Type: filesandordirs; Name: "{app}\Engine"
Type: filesandordirs; Name: "{app}\Runtime"

[Run]
Filename: "{app}\Router.exe"; Description: "Запустить Router"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Puts the user's own browser proxy setting back if Router was stopped while connected.
Filename: "{app}\Router.exe"; Parameters: "--restore-proxy"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreProxy"

[UninstallDelete]
Type: filesandordirs; Name: "{app}\Engine"
Type: filesandordirs; Name: "{app}\Runtime"
