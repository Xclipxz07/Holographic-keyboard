; Inno Setup 6 script for DHAR // Holographic Touch Keyboard
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{8D4F6A12-3B9C-4E7A-91D5-7C2F8E4A1047}
AppName=DHAR Holographic Touch Keyboard
AppVersion={#AppVersion}
AppPublisher=DHAR
DefaultDirName={localappdata}\Programs\DharKeyboard
DefaultGroupName=DHAR Keyboard
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=DharKeyboard-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\DharKeyboard(Use this).bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\DharKeyboard.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\DharKeyboard.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\build.bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\host\*"; DestDir: "{app}\host"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\ui\*"; DestDir: "{app}\ui"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\receivers\*"; DestDir: "{app}\receivers"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\hardware\*"; DestDir: "{app}\hardware"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\DHAR Keyboard"; Filename: "{app}\DharKeyboard(Use this).bat"; WorkingDir: "{app}"
Name: "{group}\Uninstall DHAR Keyboard"; Filename: "{uninstallexe}"
Name: "{autodesktop}\DHAR Keyboard"; Filename: "{app}\DharKeyboard(Use this).bat"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\DharKeyboard(Use this).bat"; Description: "Launch DHAR Holographic Touch Keyboard (Works best on touchscreen)"; Flags: nowait postinstall skipifsilent shellexec

