#ifndef PayloadDir
  #error PayloadDir must point to the verified portable package staging directory.
#endif
#ifndef AppVersion
  #error AppVersion must be supplied by tools/build-installer.ps1.
#endif
#ifndef FileVersion
  #error FileVersion must be supplied by tools/build-installer.ps1.
#endif
#ifndef InstallerOutputDir
  #error InstallerOutputDir must be supplied by tools/build-installer.ps1.
#endif
#ifndef InstallerIconPath
  #error InstallerIconPath must be supplied by tools/build-installer.ps1.
#endif

#define AppName "FPV Chase & Tag"
#define AppExeName "FPVChaseAndTag.exe"
#define InstallerBaseName "FPVChaseAndTag-Setup"

[Setup]
AppId={{E58D7E31-0246-4B25-90F6-0AD7CF79A9A2}
AppName={#AppName}
AppVersion={#AppVersion}
VersionInfoVersion={#FileVersion}
AppPublisher=FPV Chase & Tag Community
AppCopyright=Copyright © 2026 FPV Chase & Tag contributors
LicenseFile={#PayloadDir}\Documentation\LICENSE
DefaultDirName={localappdata}\Programs\FPV Chase & Tag
DefaultGroupName=FPV Chase & Tag
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#InstallerOutputDir}
OutputBaseFilename={#InstallerBaseName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile={#InstallerIconPath}
UninstallDisplayIcon={app}\FPVChaseAndTag.exe
UsePreviousAppDir=yes
CloseApplications=yes
RestartApplications=no
CloseApplicationsFilter=FPVChaseAndTag.exe
ChangesAssociations=no
ChangesEnvironment=no
DisableWelcomePage=no
AllowNoIcons=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\FPV Chase & Tag"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\FPV Chase & Tag"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

; Deliberately no [Run], [Registry] or [UninstallDelete] section. Installation
; never launches the game, opens a port, registers a URI, or removes the user's
; settings under %LOCALAPPDATA%\FPVChaseAndTag.
