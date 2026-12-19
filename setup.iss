[Setup]
AppId={{7B1F0B64-2C0E-4E0A-9B53-6C1D2A4F8E21}
AppName=Khub
AppVersion=1.0.0
AppPublisher=Khub
DefaultDirName={autopf}\Khub
DefaultGroupName=Khub
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
AppMutex=KhubSingleInstance
OutputDir=dist
OutputBaseFilename=Khub-Setup
SetupIconFile=build\khub.ico
UninstallDisplayIcon={app}\Khub.exe
UninstallDisplayName=Khub
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "dist\Khub.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Khub"; Filename: "{app}\Khub.exe"
Name: "{autodesktop}\Khub"; Filename: "{app}\Khub.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Khub.exe"; Description: "{cm:LaunchProgram,Khub}"; Flags: nowait postinstall skipifsilent
