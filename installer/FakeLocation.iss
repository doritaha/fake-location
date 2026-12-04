; Inno Setup script — FakeLocation for Windows (per-user install, no admin needed)
#define AppName "FakeLocation"
#define AppVersion "1.2.4"

[Setup]
AppId={{6D2B6F1E-6C55-4D8E-9C1B-FA4E10C47A01}
AppName={#AppName}
AppVerName={#AppName} {#AppVersion}
AppVersion={#AppVersion}
AppPublisher=lovedones
DefaultDirName={localappdata}\Programs\FakeLocation
DefaultGroupName=FakeLocation
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\release\{#AppVersion}
OutputBaseFilename=FakeLocation-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
UninstallDisplayIcon={app}\FakeLocation.exe
CloseApplications=force
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Desktop shortcut"; Flags: unchecked

[Files]
Source: "..\dist-sc\FakeLocation.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\extension\*"; DestDir: "{app}\extension"; Flags: ignoreversion recursesubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\تغییر لوکیشن (FakeLocation)"; Filename: "{app}\FakeLocation.exe"
Name: "{group}\افزونه مرورگر (پوشه)"; Filename: "{app}\extension"
Name: "{group}\Uninstall FakeLocation"; Filename: "{uninstallexe}"
Name: "{userdesktop}\تغییر لوکیشن"; Filename: "{app}\FakeLocation.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\FakeLocation.exe"; Parameters: "register"; Flags: runhidden waituntilterminated
Filename: "{app}\FakeLocation.exe"; Description: "Run FakeLocation now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/c taskkill /f /im FakeLocation.exe"; Flags: runhidden; RunOnceId: "KillApp"
Filename: "{app}\FakeLocation.exe"; Parameters: "unregister"; Flags: runhidden waituntilterminated; RunOnceId: "UnregHost"

[Registry]
; remove the "start with Windows" entry the app may have created
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "FakeLocation"; Flags: uninsdeletevalue dontcreatekey
