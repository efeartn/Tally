#ifndef MyAppVersion
  #define MyAppVersion "0.4.0"
#endif

#ifndef SourceDir
  #define SourceDir "..\dist\setup-payload"
#endif

#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
AppId={{B48C3C82-47F8-4469-9E71-9E2D4C52E10A}
AppName=Tally
AppVersion={#MyAppVersion}
AppVerName=Tally {#MyAppVersion}
AppPublisher=Tally Contributors
AppPublisherURL=https://github.com/efeartn/Tally
AppSupportURL=https://github.com/efeartn/Tally/issues
AppUpdatesURL=https://github.com/efeartn/Tally/releases
DefaultDirName={autopf}\Tally
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=Tally-Setup-win-x64
SetupIconFile=..\assets\tally.ico
UninstallDisplayIcon={app}\Tally.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=yes
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany=Tally Contributors
VersionInfoDescription=Tally Setup Installer (Pure-Local Steam Achievement Manager & Multi-Game Idler)
VersionInfoProductName=Tally
VersionInfoProductVersion={#MyAppVersion}
VersionInfoCopyright=Copyright (c) 2026 Tally Contributors (GNU GPLv3)

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\.installed"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Tally"; Filename: "{app}\Tally.exe"
Name: "{autodesktop}\Tally"; Filename: "{app}\Tally.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Tally.exe"; Description: "{cm:LaunchProgram,Tally}"; Flags: nowait postinstall skipifsilent
