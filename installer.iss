#ifndef AppVersion
  #define AppVersion "0.8.0"
#endif
[Setup]
AppId=WorkStation-lan
AppName=WorkStation-lan
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\WorkStation-lan
DefaultGroupName=WorkStation-lan
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=WorkStation-lan-{#AppVersion}-Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\WorkStation.exe
WizardStyle=modern
SetupIconFile=assets\workstation.ico
[Files]
Source: "dist\WorkStation.exe"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\WorkStation-lan"; Filename: "{app}\WorkStation.exe"
Name: "{autodesktop}\WorkStation-lan"; Filename: "{app}\WorkStation.exe"; Tasks: desktopicon
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
[Run]
Filename: "{app}\WorkStation.exe"; Description: "Launch WorkStation-lan"; Flags: nowait postinstall skipifsilent
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "WorkStation-lan"; Flags: uninsdeletevalue
[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var Existing: String;
begin
  if CurStep = ssPostInstall then
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'WorkStation-lan', Existing) then
      RegWriteStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'WorkStation-lan', '"' + ExpandConstant('{app}\WorkStation.exe') + '"');
end;
