#define Version GetVersionNumbersString(Bundle + "\GlassMonitor.exe")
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
AppVersion={#Copy(Version, 1, Len(Version) - 2)}
AppPublisher=whitetea713
AppPublisherURL=https://github.com/whitetea713/GlassMonitor
AppUpdatesURL=https://github.com/whitetea713/GlassMonitor/releases/latest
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
Filename: "{app}\EnhancedSetup.exe"; Parameters: "--offer-update"; Flags: skipifsilent waituntilterminated; Check: NotFromWidget
Filename: "{app}\GlassMonitor.exe"; Description: "{cm:LaunchProgram,Glass Monitor}"; Flags: nowait postinstall skipifsilent; Check: NotFromWidget
#endif

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
#ifdef Acceptance
  RunName = 'GlassMonitor.Acceptance';
#else
  RunName = 'GlassMonitor.Basic';
#endif

function NotFromWidget(): Boolean;
begin
  Result := ExpandConstant('{param:FROMWIDGET|0}') <> '1';
end;

function Idle(): Boolean;
begin
#ifdef Acceptance
  Result := True;
#else
  Result := not CheckForMutexes('Local\GlassMonitor.Basic.v1');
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

function PrepareToInstall(var NeedsRestart: Boolean): String;
var OldVersion, NewVersion: Int64;
    Previous: String;
begin
  Result := '';
  if (CompareText(ExpandConstant('{app}'), ExpandConstant('{localappdata}\Programs\{#Key}')) <> 0) or
     (GetVersionNumbersString(ExpandConstant('{app}\GlassMonitor.exe'), Previous) and StrToVersion(Previous, OldVersion) and
      StrToVersion('{#Version}', NewVersion) and (ComparePackedVersion(OldVersion, NewVersion) > 0)) then
    Result := CustomMessage('Invalid')
  else if NotFromWidget and not Idle() then Result := CustomMessage('Quit');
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
  if (Step = ssPostInstall) and FileExists(ExpandConstant('{src}\portable.flag')) and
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
