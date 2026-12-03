#define ProjectRoot AddBackslash(SourcePath) + ".."
#define AppExecutable ProjectRoot + "\dist\HeadsetAutoSwitch.exe"
#define AppVersion GetVersionNumbersString(AppExecutable)

[Setup]
AppId={{D8CE37A5-9815-4A9A-87DD-A1C173F2BA10}
AppName=Headset AutoSwitch
AppVersion={#AppVersion}
AppPublisher=Headset AutoSwitch
DefaultDirName={localappdata}\Programs\Headset AutoSwitch
DefaultGroupName=Headset AutoSwitch
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#ProjectRoot}\dist
OutputBaseFilename=HeadsetAutoSwitch-Setup-x64
SetupIconFile={#ProjectRoot}\assets\HeadsetAutoSwitch.ico
UninstallDisplayIcon={app}\HeadsetAutoSwitch.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
CloseApplicationsFilter=HeadsetAutoSwitch.exe
DisableProgramGroupPage=auto

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Files]
Source: "{#AppExecutable}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#ProjectRoot}\dist\HeadsetAutoSwitch.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#ProjectRoot}\dist\config\learned-profiles.json"; DestDir: "{app}\config"; Flags: onlyifdoesntexist
Source: "{#ProjectRoot}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#ProjectRoot}\docs\PUBLISHING.md"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "{#ProjectRoot}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{group}\Headset AutoSwitch"; Filename: "{app}\HeadsetAutoSwitch.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Headset AutoSwitch"; Filename: "{app}\HeadsetAutoSwitch.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "HeadsetAutoSwitch"; ValueData: """{app}\HeadsetAutoSwitch.exe"" --tray"; Check: ShouldMigrateStartup

[Run]
Filename: "{app}\HeadsetAutoSwitch.exe"; Description: "Open Headset AutoSwitch"; Flags: postinstall nowait skipifsilent unchecked

[Code]
const
  StartupKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupName = 'HeadsetAutoSwitch';

function InitializeSetup(): Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('Headset AutoSwitch requires Microsoft .NET Framework 4.8. Install it, then run Setup again.', mbError, MB_OK, IDOK);
end;

function ShouldMigrateStartup(): Boolean;
var
  Command, Executable: String;
  Suffix: String;
begin
  Result := False;
  if not RegQueryStringValue(HKCU, StartupKey, StartupName, Command) then
    Exit;
  Command := Trim(Command);
  Suffix := ' --tray';
  if Length(Command) <= Length(Suffix) then
    Exit;
  if CompareText(Copy(Command, Length(Command) - Length(Suffix) + 1, Length(Suffix)), Suffix) <> 0 then
    Exit;
  Executable := RemoveQuotes(Trim(Copy(Command, 1, Length(Command) - Length(Suffix))));
  Result := CompareText(ExtractFileName(Executable), 'HeadsetAutoSwitch.exe') = 0;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  if RegQueryStringValue(HKCU, StartupKey, StartupName, Command) and
    (CompareText(Trim(Command), '"' + ExpandConstant('{app}\HeadsetAutoSwitch.exe') + '" --tray') = 0) then
    if not RegDeleteValue(HKCU, StartupKey, StartupName) then
      RaiseException('Could not remove the Windows login startup entry. Remove HeadsetAutoSwitch from the current user Run registry key.');
end;
