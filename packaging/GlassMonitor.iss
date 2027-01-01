#define Version GetVersionNumbersString(Bundle + "\GlassMonitor.exe")
#define DisplayVersion GetFileProductVersionString(Bundle + "\GlassMonitor.exe")
#define HostVersion GetVersionNumbersString(Bundle + "\EnhancedSetup.exe")
#ifdef Acceptance
  #define Key "GlassMonitor.Acceptance"
  #define Caption "Glass Monitor (test)"
#else
  #define Key "GlassMonitor"
  #define Caption "Glass Monitor"
#endif

[Setup]
AppId={#Key}
AppName={#Caption}
AppVersion={#DisplayVersion}
AppPublisher=whitetea713
AppPublisherURL=https://github.com/whitetea713/GlassMonitor
#if Pos("-preview.", DisplayVersion) > 0
AppUpdatesURL=https://github.com/whitetea713/GlassMonitor/blob/preview/docs/Preview.md
#else
AppUpdatesURL=https://github.com/whitetea713/GlassMonitor/releases/latest
#endif
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\{#Key}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
UsePreviousLanguage=no
ShowLanguageDialog=no
UninstallDisplayIcon={app}\GlassMonitor.exe
OutputBaseFilename=Install
Compression=lzma2
SolidCompression=yes
CloseApplications=no
RestartApplications=no
WizardStyle=modern

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[CustomMessages]
en.Quit=Quit Glass Monitor from the widget menu, then try again.
zh.Quit=请从卡片右键菜单退出 Glass Monitor 后重试。
en.CloseWidget=Close the running widget to update Glass Monitor? Setup will keep your settings and reopen the widget when finished.
zh.CloseWidget=关闭正在运行的卡片并更新 Glass Monitor 吗？安装程序会保留设置，完成后自动重新打开卡片。
en.OpenManually=Open Glass Monitor from the Start menu to continue.
zh.OpenManually=请从开始菜单重新打开 Glass Monitor。
en.HostSkipped=The optional sensor host updater could not start. You can continue using the widget. Shift+right-click it to export diagnostics.
zh.HostSkipped=未能启动可选的增强组件更新程序。卡片仍可使用。按住 Shift 右键点击卡片可导出诊断报告。
en.RemovePrefs=Also delete the installed copy's position, language, GPU and sensor preferences? No keeps them. Portable folders and drivers stay untouched.
zh.RemovePrefs=同时删除安装版的位置、语言、显卡和采集偏好？选择“否”保留设置。便携目录和驱动不受影响。
en.Invalid=The installation path or version is not suitable. Use the latest official installer.
zh.Invalid=安装路径或版本不匹配。请使用官方最新安装包。
en.HostError=Sensor host removal did not finish. The app has been kept. Quit all copies and try again.
zh.HostError=增强组件未移除，已保留程序。请退出所有副本后重试。
en.Migrate=Import settings from the portable copy beside this installer and move its login entry if enabled? Existing settings are kept.
zh.Migrate=导入安装包同目录的便携设置，并迁移其已开启的登录启动项？不会覆盖安装版已有设置。

[Files]
Source: "{#Bundle}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\{#Caption}"; Filename: "{app}\GlassMonitor.exe"; WorkingDir: "{app}"

[Run]
#ifndef Acceptance
Filename: "{app}\GlassMonitor.exe"; Description: "{cm:LaunchProgram,Glass Monitor}"; Flags: nowait postinstall skipifsilent; Check: OfferLaunch
#endif

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
#ifdef Acceptance
  RunName = 'GlassMonitor.Acceptance';
#else
  RunName = 'GlassMonitor.Basic';
#endif
  AppMutex = 'Local\GlassMonitor.Basic.v1';

function NotFromWidget(): Boolean;
begin
  Result := ExpandConstant('{param:FROMWIDGET|0}') <> '1';
end;

function Idle(): Boolean;
begin
#ifdef Acceptance
  Result := True;
#else
  Result := not CheckForMutexes(AppMutex);
  if not Result then SuppressibleMsgBox(CustomMessage('Quit'), mbInformation, MB_OK, IDOK);
#endif
end;

function Profile(): String;
begin
  Result := ExpandConstant('{localappdata}\{#Key}\Glass.ini');
end;

function OwnStartup(Path: String): Boolean;
var Value: String;
begin
  Result := RegQueryStringValue(HKCU, RunKey, RunName, Value) and
    ((CompareText(Value, '"' + Path + '"') = 0) or (CompareText(Value, '"' + Path + '" --enhanced') = 0));
end;

#ifndef Acceptance
var
  RestartWidget, Installed: Boolean;
  PreviousHash, AccountSid: String;

function GetWindowThreadProcessId(Wnd: HWND; var Pid: Cardinal): Cardinal;
  external 'GetWindowThreadProcessId@user32.dll stdcall';
function GetClassName(Wnd: HWND; Buffer: String; Size: Integer): Integer;
  external 'GetClassNameW@user32.dll stdcall';
function IsWindowEnabled(Wnd: HWND): Integer;
  external 'IsWindowEnabled@user32.dll stdcall';
function GetCurrentProcessId(): Cardinal;
  external 'GetCurrentProcessId@kernel32.dll stdcall';
function OpenProcess(Access: Cardinal; Inherit: BOOL; Pid: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Milliseconds: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';

function OfferLaunch(): Boolean;
begin
  Result := NotFromWidget and not RestartWidget;
end;

function OwnerSid(Process: Variant): String;
var Reply: Variant;
begin
  Reply := Process.ExecMethod_('GetOwnerSid');
  Result := Reply.Properties_.Item('Sid').Value;
  if Pos('S-1-', Result) <> 1 then RaiseException('Invalid account');
end;

function Wmi(): Variant;
var Locator: Variant;
begin
  Locator := CreateOleObject('WbemScripting.SWbemLocator');
  Result := Locator.ConnectServer('.', 'root\cimv2');
end;

function CurrentProcess(Services: Variant): Variant;
begin
  Result := Services.Get('Win32_Process.Handle="' + IntToStr(GetCurrentProcessId()) + '"');
end;

// The mutex alone does not distinguish the portable copy. Verify the window's
// process before asking, then repeat the PID check before a normal WM_CLOSE.
function CloseInstalledWidget(): Boolean;
var Wnd: HWND;
    Pid, CheckPid: Cardinal;
    Handle: THandle;
    Services, Widget, Setup: Variant;
    Path, ClassName: String;
begin
  Result := False;
  if WizardSilent then Exit;
  Path := ExpandConstant('{app}\GlassMonitor.exe');
  if not FileExists(Path) or FileExists(ExpandConstant('{app}\portable.flag')) then Exit;
  Wnd := FindWindowByWindowName('Glass Monitor');
  if (Wnd = 0) or (GetWindowThreadProcessId(Wnd, Pid) = 0) then Exit;
  SetLength(ClassName, 512);
  if (GetClassName(Wnd, ClassName, Length(ClassName)) = 0) or
     (Pos('HwndWrapper[', ClassName) <> 1) or (IsWindowEnabled(Wnd) = 0) then Exit;
  Handle := OpenProcess($00100000, False, Pid); // SYNCHRONIZE
  if Handle = 0 then Exit;
  try
    try
      Services := Wmi();
      Widget := Services.Get('Win32_Process.Handle="' + IntToStr(Pid) + '"');
      Setup := CurrentProcess(Services);
      AccountSid := OwnerSid(Setup);
      if (CompareText(Widget.Properties_.Item('ExecutablePath').Value, Path) <> 0) or
         (Widget.Properties_.Item('SessionId').Value <> Setup.Properties_.Item('SessionId').Value) or
         (OwnerSid(Widget) <> AccountSid) then Exit;
      PreviousHash := GetSHA256OfFile(Path);
    except
      Exit; // Cannot establish ownership. Ask for manual exit.
    end;
    if SuppressibleMsgBox(CustomMessage('CloseWidget'), mbConfirmation, MB_YESNO, IDNO) <> IDYES then Exit;
    if (IsWindowEnabled(Wnd) = 0) or (GetWindowThreadProcessId(Wnd, CheckPid) = 0) or (CheckPid <> Pid) or
       (WaitForSingleObject(Handle, 0) <> 258) then Exit;
    if not PostMessage(Wnd, $0010, 0, 0) then Exit;
    RestartWidget := WaitForSingleObject(Handle, 6000) = 0;
    Result := RestartWidget and not CheckForMutexes(AppMutex);
  finally
    CloseHandle(Handle);
  end;
end;

procedure ReopenWidget();
var Path: String;
    Code: Integer;
begin
  if not RestartWidget or CheckForMutexes(AppMutex) then Exit;
  Path := ExpandConstant('{app}\GlassMonitor.exe');
  try
    // On failed setup, only reopen the exact previous binary after rollback.
    if not Installed and (not FileExists(Path) or (GetSHA256OfFile(Path) <> PreviousHash)) then Exit;
    if ExecAsOriginalUser(Path, '', ExtractFileDir(Path), SW_SHOWNORMAL, ewNoWait, Code) then Exit;
  except
    Log('Could not reopen the widget.');
  end;
  MsgBox(CustomMessage('OpenManually'), mbInformation, MB_OK);
end;

procedure DeinitializeSetup();
begin
  if not Installed then ReopenWidget();
end;

procedure OfferHostUpdate();
var Found: TFindRec;
    Host, Current: String;
    OldVersion, NewVersion: Int64;
    Code: Integer;
begin
  if WizardSilent or not NotFromWidget then Exit;
  // No helper or WMI on a clean install. The helper rechecks the account and version.
  if not FindFirst(ExpandConstant('{commonpf64}\GlassMonitor.SensorHost.v1.S-1-*'), Found) then Exit;
  FindClose(Found);
  try
    if AccountSid = '' then AccountSid := OwnerSid(CurrentProcess(Wmi()));
    Host := ExpandConstant('{commonpf64}\GlassMonitor.SensorHost.v1.') + AccountSid + '\SensorHost.exe';
    if not GetVersionNumbersString(Host, Current) or not StrToVersion(Current, OldVersion) or
       not StrToVersion('{#HostVersion}', NewVersion) or (ComparePackedVersion(OldVersion, NewVersion) >= 0) then Exit;
  except
    Log('Version check deferred to the sensor host updater.');
  end;
  try
    if ExecAsOriginalUser(ExpandConstant('{app}\EnhancedSetup.exe'), '--offer-update',
       ExpandConstant('{app}'), SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then Exit;
  except
    Log('Could not launch the sensor host updater.');
  end;
  MsgBox(CustomMessage('HostSkipped'), mbInformation, MB_OK);
end;
#endif

function PrepareToInstall(var NeedsRestart: Boolean): String;
var OldVersion, NewVersion: Int64;
    Previous: String;
begin
  Result := '';
  if (CompareText(ExpandConstant('{app}'), ExpandConstant('{localappdata}\Programs\{#Key}')) <> 0) or
     (GetVersionNumbersString(ExpandConstant('{app}\GlassMonitor.exe'), Previous) and StrToVersion(Previous, OldVersion) and
      StrToVersion('{#Version}', NewVersion) and (ComparePackedVersion(OldVersion, NewVersion) > 0)) then
    Result := CustomMessage('Invalid');
#ifndef Acceptance
  if (Result <> '') or not NotFromWidget or not CheckForMutexes(AppMutex) then Exit;
  if not CloseInstalledWidget() then Result := CustomMessage('Quit');
#endif
end;

procedure CopyPreference(Suffix: String);
var Src, Dest: String;
begin
  Src := ExpandConstant('{src}\Glass.ini') + Suffix;
  Dest := Profile() + Suffix;
  if FileExists(Src) and not FileExists(Dest) then FileCopy(Src, Dest, True);
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step <> ssPostInstall then Exit;
  if (CompareText(ExtractFileName(ExpandConstant('{srcexe}')), 'Install.exe') = 0) and
     FileExists(ExpandConstant('{src}\GlassMonitor.exe')) and
     FileExists(ExpandConstant('{src}\portable.flag')) and
     FileExists(ExpandConstant('{src}\Glass.ini')) and
     (SuppressibleMsgBox(CustomMessage('Migrate'), mbConfirmation, MB_YESNO, IDNO) = IDYES) then begin
    ForceDirectories(ExtractFileDir(Profile()));
    CopyPreference('');
    CopyPreference('.language');
    CopyPreference('.mode');
    CopyPreference('.gpu');
    if OwnStartup(ExpandConstant('{src}\GlassMonitor.exe')) then
      RegWriteStringValue(HKCU, RunKey, RunName, ExpandConstant('"{app}\GlassMonitor.exe"'));
  end;
#ifndef Acceptance
  Installed := True;
  OfferHostUpdate();
  ReopenWidget();
#endif
end;

function InitializeUninstall(): Boolean;
begin
  Result := Idle();
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Code: Integer;
begin
  if Step <> usUninstall then Exit;
#ifndef Acceptance
  if not Exec(ExpandConstant('{app}\EnhancedSetup.exe'), '--uninstall-host', ExpandConstant('{app}'), SW_SHOWNORMAL,
              ewWaitUntilTerminated, Code) or (Code <> 0) then begin
    SuppressibleMsgBox(CustomMessage('HostError'), mbError, MB_OK, IDOK);
    Abort;
  end;
#endif
  if OwnStartup(ExpandConstant('{app}\GlassMonitor.exe')) then RegDeleteValue(HKCU, RunKey, RunName);
  if DirExists(ExtractFileDir(Profile())) and
     (SuppressibleMsgBox(CustomMessage('RemovePrefs'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then begin
    DeleteFile(Profile());
    DeleteFile(Profile() + '.gpu');
    DeleteFile(Profile() + '.mode');
    DeleteFile(Profile() + '.language');
    RemoveDir(ExtractFileDir(Profile()));
  end;
end;
