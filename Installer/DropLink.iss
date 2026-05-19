#define AppName "DropLink"
#ifndef AppVersion
#define AppVersion "0.1.0"
#endif
#ifndef SourceDir
#define SourceDir "..\artifacts\publish\DropLink-win-x64"
#endif
#ifndef OutputDir
#define OutputDir "..\artifacts\installer"
#endif

[Setup]
AppId={{F7BA55C2-9E49-4DCE-BF7A-5489C06A04A3}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=DropLink
AppPublisherURL=https://github.com/gptvibe/DropLink
AppSupportURL=https://github.com/gptvibe/DropLink/issues
AppUpdatesURL=https://github.com/gptvibe/DropLink/releases
DefaultDirName={localappdata}\Programs\DropLink
DefaultGroupName=DropLink
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=DropLink-{#AppVersion}-win-x64-Setup
SetupIconFile={#SourceDir}\Assets\AppIcon.ico
UninstallDisplayIcon={app}\DropLink.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\DropLink"; Filename: "{app}\DropLink.exe"
Name: "{autodesktop}\DropLink"; Filename: "{app}\DropLink.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\DropLink.exe"; Description: "Launch DropLink"; Flags: nowait postinstall skipifsilent
