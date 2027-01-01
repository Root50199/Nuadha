[Setup]
AppId=Nuadha
AppName=Nuadha
AppVersion=1.0.33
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
CloseApplications=yes
CloseApplicationsFilter=Nuadha.exe,Nuadha.dll,Sentry.dll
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
#ifdef BundleAirgetlam
Source: "..\Airgetlam\build\distribution\airgetlam"; DestDir: "{app}\distribution"; Flags: ignoreversion
Source: "..\Airgetlam\build\distribution\airgetlam.exe"; DestDir: "{app}\distribution"; Flags: ignoreversion
Source: "..\Airgetlam\build\distribution\SHA256SUMS"; DestDir: "{app}\distribution"; Flags: ignoreversion
#endif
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
function ExpandEnvironmentStrings(Source, Dest: String; Count: Cardinal): Cardinal;
  external 'ExpandEnvironmentStringsW@kernel32.dll stdcall';

function ExpandDestination(Value: String): String;
var
  Buffer: String;
  Size: Cardinal;
begin
  Result := Value;
  if Pos('%', Value) = 0 then exit;
  SetLength(Buffer, 32768);
  Size := ExpandEnvironmentStrings(Value, Buffer, 32768);
  if (Size > 1) and (Size <= 32768) then
    Result := Copy(Buffer, 1, Size - 1);
end;

procedure DestinationChanged(Sender: TObject);
var
  Expanded: String;
begin
  Expanded := ExpandDestination(WizardForm.DirEdit.Text);
  if Expanded <> WizardForm.DirEdit.Text then begin
    WizardForm.DirEdit.Text := Expanded;
    WizardForm.DirEdit.SelStart := Length(Expanded);
  end;
end;

function IsExtractionDir(Dir: String): Boolean;
begin
  StringChangeEx(Dir, '/', '\', True);
  Result := Pos('\.net\nuadha\', Lowercase(AddBackslash(Dir))) > 0;
end;

var
  UpdateInstall: Boolean;

function ExistingInstall(Dir: String): Boolean;
begin
  Result := (Dir <> '') and not IsExtractionDir(Dir) and
    FileExists(AddBackslash(Dir) + 'Nuadha.exe');
end;

procedure DetectInstall;
var
  I: Integer;
  ExplicitDir: Boolean;
  Dir, Registered: String;
begin
  ExplicitDir := False;
  UpdateInstall := False;
  for I := 1 to ParamCount do begin
    if CompareText(ParamStr(I), '/UPDATE') = 0 then UpdateInstall := True;
    if CompareText(Copy(ParamStr(I), 1, 5), '/DIR=') = 0 then ExplicitDir := True;
  end;

  Dir := WizardForm.DirEdit.Text;
  if not ExplicitDir then begin
    if RegQueryStringValue(HKCU, 'Software\Nuadha\Install', 'Directory', Registered) and
       ExistingInstall(ExpandDestination(Registered)) then
      Dir := ExpandDestination(Registered)
    else if not ExistingInstall(Dir) then
      Dir := ExpandConstant('{localappdata}\Programs\Nuadha');
  end;
  WizardForm.DirEdit.Text := Dir;
  UpdateInstall := UpdateInstall or ExistingInstall(Dir);
end;

function Updating: Boolean;
begin
  Result := UpdateInstall;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := Updating;
end;

function NextNuadha(Parent, After: HWND; ClassName: LongWord; Caption: String): HWND;
  external 'FindWindowExW@user32.dll stdcall';
function WindowProcess(Window: HWND; var ProcessId: Cardinal): Cardinal;
  external 'GetWindowThreadProcessId@user32.dll stdcall';
function OpenNuadha(Access: Cardinal; Inherit: Boolean; Id: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function ImagePath(Process: THandle; Flags: Cardinal; Path: String; var Size: Cardinal): Boolean;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function WaitProcess(Process: THandle; Milliseconds: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function ReleaseProcess(Process: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function EndManager(Process: THandle; ExitCode: Cardinal): Boolean;
  external 'TerminateProcess@kernel32.dll stdcall';
function ManagerEnabled(Window: HWND): Boolean;
  external 'IsWindowEnabled@user32.dll stdcall';

function CloseInstalledNuadha(Dir: String): Boolean;
var
  Window: HWND;
  Process, StopHandle: THandle;
  Id, Size, CurrentId: Cardinal;
  ExitCode: Integer;
  Path: String;
begin
  Result := True;
  { Minimized Nuadha hides its main window in the tray. Include hidden windows. }
  Window := NextNuadha(0, 0, 0, 'Nuadha');
  while Window <> 0 do begin
    if WindowProcess(Window, Id) <> 0 then begin
      { SYNCHRONIZE and PROCESS_QUERY_LIMITED_INFORMATION only. }
      Process := OpenNuadha($101000, False, Id);
      if Process <> 0 then begin
        try
          Size := 32768;
          SetLength(Path, Size);
          if ImagePath(Process, 0, Path, Size) and
             (CompareText(Copy(Path, 1, Size), AddBackslash(Dir) + 'Nuadha.exe') = 0) and
             (WindowProcess(Window, CurrentId) <> 0) and (CurrentId = Id) then begin
            Log('Closing installed Nuadha before replacing files.');
            Result := False;
            if not ManagerEnabled(Window) then exit;
            if PostMessage(Window, $0010, 0, 0) then begin
              Result := WaitProcess(Process, 10000) = 0;
              if Result then exit;
            end;
            { Keep the original handle open and check it again after opening
              the stop handle so a recycled process ID cannot be targeted. }
            if (WindowProcess(Window, CurrentId) <> 0) and (CurrentId = Id) and
               not ManagerEnabled(Window) then exit;
            StopHandle := OpenNuadha($0001, False, Id);
            if StopHandle <> 0 then begin
              try
                if WaitProcess(Process, 0) = 258 then begin
                  Log('Nuadha did not close normally. Stopping the verified manager process.');
                  EndManager(StopHandle, 0);
                end;
              finally
                ReleaseProcess(StopHandle);
              end;
            end else if not IsAdmin and (ExpandConstant('{param:CloseNuadhaOnly|}') = '') and
                        (WaitProcess(Process, 250) = 258) then begin
              Log('Requesting permission to close elevated Nuadha.');
              ShellExec('runas', ExpandConstant('{srcexe}'),
                '/VERYSILENT /SUPPRESSMSGBOXES /CloseNuadhaOnly="' + Dir + '"',
                '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
            end;
            Result := WaitProcess(Process, 5000) = 0;
            exit;
          end;
        finally
          ReleaseProcess(Process);
        end;
      end;
    end;
    Window := NextNuadha(0, Window, 0, 'Nuadha');
  end;
end;

function InitializeSetup: Boolean;
var
  Target: String;
begin
  Target := ExpandConstant('{param:CloseNuadhaOnly|}');
  Result := Target = '';
  if not Result and IsAdmin then CloseInstalledNuadha(Target);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  { Remember the decision before Setup copies Nuadha.exe. }
  UpdateInstall := UpdateInstall or ExistingInstall(WizardDirValue);
  if IsExtractionDir(WizardDirValue) then begin
    Result := 'Choose a permanent installation folder outside the .NET cache.';
    exit;
  end;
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
    exit;
  end;
  if Updating then begin
    while not CloseInstalledNuadha(WizardDirValue) do begin
      Result := 'Nuadha did not exit. Close any open dialog in Nuadha or exit it from the tray, then retry.';
      if WizardSilent then exit;
      if MsgBox(Result, mbInformation, MB_RETRYCANCEL) <> IDRETRY then exit;
    end;
    Result := '';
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
  WizardForm.DirEdit.OnChange := @DestinationChanged;
  DestinationChanged(WizardForm.DirEdit);
  DetectInstall;
  RestoreChoice('Reports', 'reports');
  RestoreChoice('Admin', 'admin');
  RestoreChoice('UpdateChoice', 'updates');
  WizardForm.SelectTasksLabel.Caption := 'Choose your preferences. Reports include error types and code locations. Sentry receives your network address. Administrator access also applies to apps launched by Nuadha.';
end;
