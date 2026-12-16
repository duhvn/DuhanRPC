#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif

[Setup]
AppId={{B1E7C6A2-6B1C-4F0E-9C7B-5D1F2A9E4C10}
AppName=DuhanRPC
AppVersion={#AppVersion}
AppPublisher=Duhan
DefaultDirName={autopf}\DuhanRPC
DefaultGroupName=DuhanRPC
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=DuhanRPC-{#AppVersion}-Setup-{#Arch}
SetupIconFile=..\src\DuhanRPC\Assets\DuhanRPC.ico
UninstallDisplayIcon={app}\DuhanRPC.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
#if Arch == "ARM64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstü kısayolu oluştur"; Flags: unchecked
Name: "startup"; Description: "Windows ile birlikte başlat (tepsiye küçülmüş olarak)"; Flags: unchecked

[Files]
Source: "..\publish\{#Arch}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\DuhanRPC"; Filename: "{app}\DuhanRPC.exe"
Name: "{autodesktop}\DuhanRPC"; Filename: "{app}\DuhanRPC.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DuhanRPC"; ValueData: """{app}\DuhanRPC.exe"" --background"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\DuhanRPC.exe"; Description: "DuhanRPC'yi şimdi başlat"; Flags: nowait postinstall skipifsilent
