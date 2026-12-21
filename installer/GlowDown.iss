; Per-user installer for GlowDown (no administrator prompt). Built by release.ps1.
; The version comes from the built exe (Program.Version in src\Program.cs).
#define AppVersion GetStringFileInfo(SourcePath + "..\GlowDown.exe", "ProductVersion")
#if AppVersion == ""
  #error Build GlowDown.exe first with build.ps1.
#endif
#ifdef InstallerTest
  ; A separate product with a lock nothing holds, so the test never touches a running GlowDown.
  #define ProductId "GlowDown-Installer-Validation"
  #define ProductName "GlowDown Installer Validation"
  #define AppLock "Local\GlowDown.Installer-Validation"
  #define OutputName "GlowDown-Setup-Test"
#else
  #define ProductId "GlowDown-6E1F0C2A-4B7D-4E59-9A13-2C8D5F7B3E41"
  #define ProductName "GlowDown"
  #define AppLock "Local\GlowDown.SingleInstance"
  #define OutputName "GlowDown-Setup-" + AppVersion
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#AppVersion}
AppPublisher=GlowDown
; No AppMutex: setup and uninstall ask a running GlowDown to exit (GlowDown.exe --exit, the
; same as Exit in its menu, which fades the colour filter off) and refuse only if it stays.
DefaultDirName={localappdata}\Programs\GlowDown
DefaultGroupName={#ProductName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
WizardStyle=modern
SetupIconFile=..\GlowDown.ico
UninstallDisplayIcon={app}\GlowDown.exe
OutputDir=..\dist
OutputBaseFilename={#OutputName}
Compression=lzma2
SolidCompression=yes
CloseApplications=no
RestartApplications=no
UninstallDisplayName={#ProductName}
SetupLogging=yes

[Tasks]
Name: "autostart"; Description: "Start GlowDown when I sign in to Windows"
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\GlowDown.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#ProductName}"; Filename: "{app}\GlowDown.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\GlowDown.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\GlowDown.exe"; Description: "Start GlowDown now"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StillRunning = 'GlowDown is still running. Choose Exit from its tray menu, then try again.';

var
  WasRunning: Boolean;

function IsRunning: Boolean;
begin
  Result := CheckForMutexes('{#AppLock}');
end;

// Asks the running copy to exit as its menu's Exit does, and waits until it has gone.
function CloseRunningCopy(const Exe: String): Boolean;
var
  Code, I: Integer;
begin
  if IsRunning and FileExists(Exe) then
    Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  // Exit fades the filter off first; give it a few seconds.
  for I := 1 to 50 do begin
    if not IsRunning then Break;
    Sleep(100);
  end;
  Result := not IsRunning;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  WasRunning := IsRunning;
  if WasRunning then begin
    ExtractTemporaryFile('GlowDown.exe');
    if not CloseRunningCopy(ExpandConstant('{tmp}\GlowDown.exe')) then
      Result := StillRunning;
  end;
end;

function InitializeUninstall: Boolean;
begin
  Result := CloseRunningCopy(ExpandConstant('{app}\GlowDown.exe'));
  if not Result then
    SuppressibleMsgBox(StillRunning, mbError, MB_OK, IDOK);
end;

function TasksSpecified: Boolean;
var
  I: Integer;
  Argument: String;
begin
  Result := False;
  for I := 1 to ParamCount do begin
    Argument := Uppercase(ParamStr(I));
    if (Pos('/TASKS=', Argument) = 1) or (Pos('/MERGETASKS=', Argument) = 1) then
      Result := True;
  end;
end;

// On an update, keep the user's own choice (GlowDown's Settings can change it later).
procedure InitializeWizard;
var
  Command: String;
begin
  if (not TasksSpecified) and (GetPreviousData('Installed', '') = '1') then begin
    if RegQueryStringValue(HKCU, RunKey, 'GlowDown', Command) and (Trim(Command) <> '') then
      WizardSelectTasks('autostart')
    else
      WizardSelectTasks('!autostart');
  end;
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  SetPreviousData(PreviousDataKey, 'Installed', '1');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssPostInstall then begin
    // The same entry GlowDown's "Start with Windows" writes.
    if WizardIsTaskSelected('autostart') then begin
      if not RegWriteStringValue(HKCU, RunKey, 'GlowDown', '"' + ExpandConstant('{app}\GlowDown.exe') + '"') then
        RaiseException('Could not save the Start with Windows setting.');
    end else
      RegDeleteValue(HKCU, RunKey, 'GlowDown');
    // A silent update closed a running copy: start the new one in its place.
    if WasRunning and WizardSilent then
      Exec(ExpandConstant('{app}\GlowDown.exe'), '', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

// Removes the start-up entry only if it starts this copy; settings in the registry are kept
// for a later reinstall (README explains how to remove them).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep = usUninstall then begin
    if RegQueryStringValue(HKCU, RunKey, 'GlowDown', Command) then begin
      if CompareText(Trim(Command), '"' + ExpandConstant('{app}\GlowDown.exe') + '"') = 0 then
        RegDeleteValue(HKCU, RunKey, 'GlowDown');
    end;
  end;
end;
