[Setup]
SetupIconFile=assets\HomeDesk.ico
AppId=RenanEspinar.HomeDesk
AppName=HomeDesk
AppVersion=0.7.0
VersionInfoVersion=0.7.0.0
AppPublisher=Renan Espinar
DefaultDirName={localappdata}\Programs\HomeDesk
DefaultGroupName=HomeDesk
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
OutputDir=out
OutputBaseFilename=HomeDesk-Setup
Compression=none
UninstallDisplayIcon={app}\HomeDesk.exe
WizardStyle=modern
CloseApplications=no
RestartApplications=no
AppMutex=Local\RenanEspinar.HomeDesk

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Files]
Source: "out\HomeDesk.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "out\HomeDesk.exe.sha256"; DestDir: "{app}"; Flags: ignoreversion
Source: "Metrics.ps1"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\HomeDesk"; Filename: "{app}\HomeDesk.exe"; AppUserModelID: "RenanEspinar.HomeDesk"
Name: "{group}\Desinstalar HomeDesk"; Filename: "{uninstallexe}"
[Run]
Filename: "{app}\HomeDesk.exe"; Description: "Abrir HomeDesk"; Flags: postinstall nowait skipifsilent
[UninstallDelete]
Type: files; Name: "{app}\HomeDesk.exe.sha256"
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "HomeDesk"; Flags: dontcreatekey uninsdeletevalue
