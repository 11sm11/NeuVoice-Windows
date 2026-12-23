#define MyAppName "NeuVoice"
#define MyAppVersion "1.0"
#define MyAppExeName "NeuVoice.exe"

[Setup]
AppId={{8E3F6B41-9A2C-4D58-B7E1-3C4A5F6D7E89}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=NeuVoice
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=..\dist\installer
OutputBaseFilename=NeuVoice-Windows-v{#MyAppVersion}-setup
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\THIRD_PARTY_NOTICES.txt

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\dist\stage\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{sys}\regsvr32.exe"; Parameters: "/s ""{app}\NeuVoiceSapi.dll"""; StatusMsg: "Registering NeuVoice Windows SAPI 5 TTS Engine..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\regsvr32.exe"; Parameters: "/u /s ""{app}\NeuVoiceSapi.dll"""; RunOnceId: "UnregisterNeuVoiceSapi"; Flags: runhidden waituntilterminated
