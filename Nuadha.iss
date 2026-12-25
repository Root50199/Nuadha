[Setup]
AppId=Nuadha
AppName=Nuadha
AppVersion=1.0.3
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
Source: "bin\installer-app\Nuadha.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\installer-app\Update-GameDump.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\installer-app\Update-GameData.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Nuadha"; Filename: "{app}\Nuadha.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Nuadha"; Filename: "{app}\Nuadha.exe"; WorkingDir: "{app}"; Tasks: desktop

[Registry]
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: string; ValueName: "Directory"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "UpdateChoice"; ValueData: "{code:Selected|updates}"
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "Updates"; ValueData: "{code:Selected|updates}"
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "Reports"; ValueData: "{code:Selected|reports}"
Root: HKCU; Subkey: "Software\Nuadha\Install"; ValueType: dword; ValueName: "Admin"; ValueData: "{code:Selected|admin}"

[Run]
Filename: "{app}\Nuadha.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent; Tasks: launch

[Code]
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
