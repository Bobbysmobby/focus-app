; One Setup.exe. Files land in Program Files\Focus. Joel only double-clicks Setup.

#define MyAppName "Focus"
#define MyAppVersion "0.4.0"
#define MyAppExeName "Focus.exe"

[Setup]
AppId={{8F4E2A91-6C3D-4B7E-9A15-2D8F0C6B4E71}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Focus
DefaultDirName={autopf}\Focus
DefaultGroupName=Focus
DisableProgramGroupPage=yes
OutputDir=..\publish
OutputBaseFilename=Focus-Setup
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=..\assets\focus.ico
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
AppMutex=Local\Focus.Agent

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Add a desktop icon"; GroupDescription: "Extra:"; Flags: unchecked

[Files]
Source: "..\publish\Focus\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{group}\Focus"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Focus"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

; Replaces the old sign-in entry from the unzipped test folder.
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Focus"; ValueData: """{app}\{#MyAppExeName}"" --autostart"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--install-service"; StatusMsg: "Starting Focus..."; Flags: runhidden waituntilterminated

[UninstallRun]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--uninstall-service"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveFocusService"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  { The previous build's service may still have Focus.exe open. }
  Exec('sc.exe', 'stop Focus', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

function InitializeUninstall(): Boolean;
var
  ResultCode: Integer;
begin
  Result := False;
  if not Exec(ExpandConstant('{app}\{#MyAppExeName}'), '--uninstall-check', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    MsgBox('Focus could not check the uninstall lock, so uninstall stays off.', mbError, MB_OK);
    exit;
  end;
  if ResultCode <> 0 then
  begin
    MsgBox('Uninstall is locked. Open Focus, choose Uninstall Focus, and wait 24 hours. You can cancel the wait. After it finishes you have about an hour to remove Focus.', mbError, MB_OK);
    exit;
  end;
  Result := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    RegWriteDWordValue(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F4E2A91-6C3D-4B7E-9A15-2D8F0C6B4E71}_is1', 'NoRemove', 1);
end;
