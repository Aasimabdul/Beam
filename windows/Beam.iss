#define AppName "Beam"
#define AppVersion "0.3.0"
#define AppPublisher "Aasimabdul"
#define AppExeName "Beam.exe"

[Setup]
AppId={{6F39A92D-8B3D-4B71-8B8A-BCB6E4D22A70}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={localappdata}\Programs\Beam
DefaultGroupName=Beam
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=Beam-Setup
SetupIconFile=Beam\beam.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\out\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Beam"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\Beam"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
; Beam switches "Start with Windows" on itself; remove that entry on uninstall.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Beam"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch Beam"; Flags: nowait postinstall skipifsilent
