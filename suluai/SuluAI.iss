#ifndef StageDir
  #error StageDir required
#endif
#ifndef OutputDir
  #error OutputDir required
#endif
[Setup]
AppId={{E3AD555D-84B7-4F24-9F47-3DAA5A5CF0D2}
AppName=SULUAI
AppVersion=1.0.0
AppPublisher=HXPPY
AppPublisherURL=https://github.com/kanwarjotsahota01-a11y/SuluAI
AppSupportURL=https://github.com/kanwarjotsahota01-a11y/SuluAI/issues
DefaultDirName={localappdata}\Programs\SuluAI
DefaultGroupName=SULUAI
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=SuluAI-Setup-v1.0.0-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\SuluAI.exe
LicenseFile={#StageDir}\LICENSE.txt
[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
[Icons]
Name: "{group}\SULUAI"; Filename: "{app}\SuluAI.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\SULUAI"; Filename: "{app}\SuluAI.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\SuluAI.exe"; Description: "Launch SULUAI"; Flags: nowait postinstall skipifsilent
