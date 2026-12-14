; One Setup.exe. Files land in Program Files\Focus. Joel only double-clicks Setup.

#define MyAppName "Focus"
#ifndef MyAppVersion
#define MyAppVersion "0.5.3"
#endif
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
CloseApplications=force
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
function VersionPart(const Text: String; Index: Integer): Integer;
var
  Rest, Part: String;
  Dot, I: Integer;
begin
  Rest := Text;
  Result := 0;
  for I := 0 to Index do
  begin
    Dot := Pos('.', Rest);
    if Dot = 0 then
    begin
      Part := Rest;
      Rest := '';
    end
    else
    begin
      Part := Copy(Rest, 1, Dot - 1);
      Rest := Copy(Rest, Dot + 1, MaxInt);
    end;
    if I = Index then
      Result := StrToIntDef(Part, 0);
    if Rest = '' then
      Exit;
  end;
end;

function CompareVersions(const Left, Right: String): Integer;
var
  I, A, B: Integer;
begin
  Result := 0;
  for I := 0 to 3 do
  begin
    A := VersionPart(Left, I);
    B := VersionPart(Right, I);
    if A > B then
    begin
      Result := 1;
      Exit;
    end;
    if A < B then
    begin
      Result := -1;
      Exit;
    end;
  end;
end;

procedure StopFocus;
var
  ResultCode: Integer;
begin
  { Stop the service first so it cannot start Focus.exe again, then close any copy still open.
    This does not delete settings or a 24-hour wait. There is still no Quit in the window. }
  Exec('sc.exe', 'stop Focus', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(1500);
  Exec('taskkill.exe', '/F /IM Focus.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function InitializeSetup(): Boolean;
var
  Installed: String;
begin
  { Setup only replaces Focus with a newer copy. It does not uninstall, and it does not clear the 24-hour lock. }
  Result := True;
  if RegQueryStringValue(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F4E2A91-6C3D-4B7E-9A15-2D8F0C6B4E71}_is1', 'DisplayVersion', Installed) then
  begin
    if CompareVersions(Installed, '{#MyAppVersion}') >= 0 then
    begin
      if not WizardSilent then
        MsgBox('Focus ' + Installed + ' is already installed. Setup will not replace it with this copy.', mbInformation, MB_OK);
      Result := False;
      Exit;
    end;
  end;
  StopFocus;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopFocus;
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
