[Setup]
AppId=Nuadha
AppName=Nuadha
AppVersion=1.0.5
DisableReadyPage=yes
DisableFinishedPage=yes
DefaultDirName={localappdata}\Programs\Nuadha
DisableDirPage=no
UsePreviousAppDir=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=Nuadha.ico
UninstallDisplayIcon={app}\Nuadha.exe
OutputDir=bin
OutputBaseFilename=Nuadha-Setup-win-x64
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no

[Tasks]
Name: "updates"; Description: "Enable automatic updates (running apps ask before restarting)"
Name: "reports"; Description: "Send anonymous Nuadha error reports to Sentry"
Name: "admin"; Description: "Always run Nuadha as administrator (Windows will ask for permission)"
Name: "launch"; Description: "Start Nuadha after installation"
Name: "desktop"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "scripts\Clean-OldRuntime.ps1"; Flags: dontcopy
Source: "scripts\Ensure-Runtimes.ps1"; Flags: dontcopy
Source: "bin\installer-thin\Nuadha.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\installer-thin\Sentry.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\installer-thin\Nuadha.*json"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\installer-thin\Nuadha.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\installer-thin\Update-GameDump.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\installer-thin\Update-GameData.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Nuadha"; Filename: "{app}\Nuadha.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Nuadha"; Filename: "{app}\Nuadha.exe"; WorkingDir: "{app}"; Tasks: desktop

[Registry]
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: string; ValueName: "Directory"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "UpdateChoice"; ValueData: "{code:Selected|updates}"; Check: not Updating
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "Updates"; ValueData: "{code:Selected|updates}"; Check: not Updating
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "Reports"; ValueData: "{code:Selected|reports}"; Check: not Updating
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "Admin"; ValueData: "{code:Selected|admin}"; Check: not Updating

[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File ""{tmp}\Clean-OldRuntime.ps1"" -InstallDir ""{app}"""; Flags: runhidden waituntilterminated
Filename: "{app}\Nuadha.exe"; WorkingDir: "{app}"; Flags: nowait; Check: Updating or WizardIsTaskSelected('launch')

[Code]
function Updating: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if (CompareText(ParamStr(I), '/UPDATE') = 0) or
       ((CompareText(Copy(ParamStr(I), 1, 5), '/DIR=') = 0) and
        FileExists(AddBackslash(Copy(ParamStr(I), 6, MaxInt)) + 'Nuadha.exe')) then
      Result := True;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := Updating;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if Updating then Sleep(1000);
  ExtractTemporaryFile('Clean-OldRuntime.ps1');
  if FileExists(ExpandConstant('{app}\Nuadha.exe')) and FileExists(ExpandConstant('{app}\Nuadha.deps.json')) then
    FileCopy(ExpandConstant('{app}\Nuadha.deps.json'), ExpandConstant('{tmp}\previous.json'), False);
  ExtractTemporaryFile('Ensure-Runtimes.ps1');
  if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      ExpandConstant('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{tmp}\Ensure-Runtimes.ps1"'),
      '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then begin
    if Code = 3010 then Result := 'Restart Windows and run Nuadha Setup again.'
    else Result := 'Could not prepare .NET 11 Desktop and ASP.NET Core x64. Check your connection and approve the Microsoft installers, then try again.';
    if WizardSilent then MsgBox(Result, mbError, MB_OK);
  end;
end;

function Selected(Task: String): String;
begin
  if WizardIsTaskSelected(Task) then Result := '1' else Result := '0';
end;

procedure RestoreChoice(Name, Task: String);
var
  Enabled: Cardinal;
begin
  if RegQueryDWordValue(HKCU, 'Software\Nuadha\Install', Name, Enabled) then
  begin
    if Enabled = 0 then WizardSelectTasks('!' + Task)
    else WizardSelectTasks(Task);
  end;
end;

procedure InitializeWizard;
begin
  RestoreChoice('Reports', 'reports');
  RestoreChoice('Admin', 'admin');
  RestoreChoice('UpdateChoice', 'updates');
  WizardForm.SelectTasksLabel.Caption := 'Choose your preferences. Reports include error types and code locations. Sentry receives your network address. Administrator access also applies to apps launched by Nuadha.';
end;
