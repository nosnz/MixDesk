; MixDesk installer (Inno Setup 6). Build: tools\build.ps1
#define AppName "MixDesk"
#define AppVersion "1.0.0"
#define AppExe "MixDesk.exe"
#define PublishDir "..\publish"

[Setup]
AppId={{6E1B7C2A-3F4D-4B8E-9C1A-5D2E7F8A9B10}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=MixDesk
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=MixDesk-Setup-{#AppVersion}
SetupIconFile=..\src\MixDesk\Assets\mixdesk.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
CloseApplications=yes

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Mit Windows starten (im Tray)"; GroupDescription: "Start:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; two programs for the user, one process: the full console and the compact half-screen console
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; Parameters: "--large"; AppUserModelID: "MixDesk.Console"
Name: "{group}\{#AppName} Compact"; Filename: "{app}\{#AppExe}"; Parameters: "--compact"; IconFilename: "{app}\mixdesk-compact.ico"; AppUserModelID: "MixDesk.Compact"; Comment: "MixDesk für den halben Bildschirm (960×1080)"
Name: "{group}\{#AppName} deinstallieren"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Parameters: "--large"; AppUserModelID: "MixDesk.Console"; Tasks: desktopicon
Name: "{autodesktop}\{#AppName} Compact"; Filename: "{app}\{#AppExe}"; Parameters: "--compact"; IconFilename: "{app}\mixdesk-compact.ico"; AppUserModelID: "MixDesk.Compact"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MixDesk"; ValueData: """{app}\{#AppExe}"" --tray"; Tasks: autostart; Flags: uninsdeletevalue
; remove the autostart entry the app itself may have written
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "MixDesk"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "KillMixDesk"
