#ifndef AppVersion
  #error Build using scripts/build-installer.ps1 to supply VERSION.
#endif
[Setup]
AppId={{0EF751C6-1CAE-49F9-91D6-047D1571655E}
AppName=校园网自动连接
AppVersion={#AppVersion}
AppPublisher=CampusAutoLogin
DefaultDirName={autopf}\CampusAutoLogin
DisableDirPage=no
UsePreviousAppDir=yes
DefaultGroupName=校园网自动连接
DisableProgramGroupPage=yes
OutputDir=..\artifacts\{#AppVersion}
OutputBaseFilename=CampusAutoLogin-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
UninstallDisplayName=校园网自动连接
UninstallDisplayIcon={app}\CampusAutoLogin.exe
AppMutex=Local\CampusAutoLogin.Settings
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=校园网自动连接安装程序
SetupIconFile=..\assets\app.ico

[Messages]
SetupWindowTitle=校园网自动连接 安装向导
WelcomeLabel1=欢迎安装校园网自动连接
WelcomeLabel2=此向导将安装校园网自动连接。%n%n安装完成后，请打开配置界面，填写 Wi-Fi 和认证账号。后台服务会在开机后自动检测。%n%n升级将保留已有账号配置；卸载会删除服务和保存的认证凭据。升级前请从旧程序托盘菜单选择“彻底退出”。
ButtonNext=下一步(&N) >
ButtonBack=< 上一步(&B)
ButtonInstall=安装(&I)
ButtonCancel=取消
ButtonFinish=完成(&F)
ButtonOK=确定
ButtonYes=是(&Y)
ButtonNo=否(&N)
ConfirmTitle=确认
ClickNext=点击“下一步”继续，或点击“取消”退出。
WizardSelectTasks=选择附加任务
SelectTasksDesc=需要创建哪些快捷方式？
WizardReady=准备安装
ReadyLabel1=现在可以开始安装校园网自动连接。
ReadyLabel2a=点击“安装”继续，或点击“上一步”修改设置。
ReadyLabel2b=点击“安装”开始安装。
ReadyMemoDir=安装目录：
WizardSelectDir=选择安装位置
SelectDirDesc=要将校园网自动连接安装到哪里？
SelectDirLabel3=请选择独立的程序文件夹。升级时自动填入上次的安装目录。
SelectDirBrowseLabel=点击“下一步”继续，或点击“浏览”选择其他目录。
ButtonBrowse=浏览(&B)…
ButtonWizardBrowse=浏览(&R)…
ReadyMemoGroup=开始菜单目录：
ReadyMemoTasks=附加任务：
WizardPreparing=准备安装
PreparingDesc=正在检查现有程序并准备停止后台服务。
WizardInstalling=正在安装
ClickFinish=点击“完成”关闭安装向导。
StatusClosingApplications=正在关闭旧程序…
StatusCreateDirs=正在创建目录…
StatusExtractFiles=正在安装程序文件…
StatusCreateIcons=正在创建快捷方式…
StatusCreateRegistryEntries=正在添加系统卸载入口…
StatusSavingUninstall=正在保存卸载信息…
StatusRunProgram=正在完成安装并恢复服务…
StatusRollback=正在回滚安装…
SetupAppRunningError=校园网自动连接仍在托盘运行。%n%n请右键托盘图标，选择“彻底退出（停止检测）”，再点击“确定”继续。
UninstallAppRunningError=校园网自动连接仍在托盘运行。%n%n请右键托盘图标，选择“彻底退出（停止检测）”，再点击“确定”继续卸载。
FinishedHeadingLabel=安装完成
FinishedLabel=校园网自动连接已安装到电脑。可从开始菜单打开，在 Windows“已安装的应用”中卸载。
ConfirmUninstall=确定要卸载校园网自动连接，并删除保存的账号密码和日志吗？
UninstallAppFullTitle=卸载校园网自动连接
UninstallStatusLabel=正在停止服务并删除程序文件，请稍候…
UninstalledAll=校园网自动连接已成功卸载。
SelectTasksLabel2=选择需要添加的快捷方式，然后点击“下一步”。

[Tasks]
Name: desktopicon; Description: "创建桌面快捷方式"; Flags: unchecked

[Files]
Source: "..\artifacts\{#AppVersion}\CampusAutoLogin.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\src\portal.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\{#AppVersion}\CampusAutoLogin.exe"; DestName: "CampusAutoLogin-maintenance.exe"; Flags: dontcopy

[Icons]
Name: "{group}\校园网自动连接"; Filename: "{app}\CampusAutoLogin.exe"
Name: "{group}\卸载校园网自动连接"; Filename: "{uninstallexe}"
Name: "{autodesktop}\校园网自动连接"; Filename: "{app}\CampusAutoLogin.exe"; Tasks: desktopicon

[Registry]
Root: HKLM; Subkey: "SOFTWARE\CampusAutoLogin"; ValueType: string; ValueName: "InstallDir"; ValueData: "{app}"; Flags: uninsdeletekey

[Run]
Filename: "{app}\CampusAutoLogin.exe"; Description: "打开配置界面"; Flags: postinstall nowait skipifsilent runascurrentuser

[UninstallDelete]
Type: files; Name: "{commonappdata}\CampusAutoLogin\config.json"
Type: files; Name: "{commonappdata}\CampusAutoLogin\config.json.new"
Type: files; Name: "{commonappdata}\CampusAutoLogin\paused"
Type: files; Name: "{commonappdata}\CampusAutoLogin\status.txt"
Type: files; Name: "{commonappdata}\CampusAutoLogin\monitor.log"
Type: files; Name: "{commonappdata}\CampusAutoLogin\monitor.log.old"
Type: dirifempty; Name: "{commonappdata}\CampusAutoLogin"

[Code]
function ValidateAppDirectory: String;
var
  Directory: String;
  Entry: TFindRec;
begin
  Result := '';
  Directory := ExpandConstant('{app}');
  if (Length(AddBackslash(Directory)) <= 3) or (Copy(Directory, 1, 2) = '\\') then begin
    Result := '请选择本机磁盘上的独立程序文件夹，不能选择磁盘根目录或网络共享。';
    exit;
  end;
  if DirExists(Directory) and not FileExists(AddBackslash(Directory) + 'CampusAutoLogin.exe') then begin
    if FindFirst(AddBackslash(Directory) + '*', Entry) then begin
      try
        repeat
          if (Entry.Name <> '.') and (Entry.Name <> '..') then begin
            Result := '所选目录含有其他文件。请新建一个程序专用文件夹，例如 D:\Apps\CampusAutoLogin。';
            exit;
          end;
        until not FindNext(Entry);
      finally
        FindClose(Entry);
      end;
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  ErrorText: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    ErrorText := ValidateAppDirectory;
    if ErrorText <> '' then begin
      MsgBox(ErrorText, mbError, MB_OK);
      Result := False;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := ValidateAppDirectory;
  if Result <> '' then exit;
  ExtractTemporaryFile('CampusAutoLogin-maintenance.exe');
  if not Exec(ExpandConstant('{tmp}\CampusAutoLogin-maintenance.exe'), '--stop-service', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
    Result := '无法启动服务维护程序，请重新运行安装程序。'
  else if ExitCode <> 0 then
    Result := '无法停止现有后台服务，请重启电脑后再安装。';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ExitCode: Integer;
begin
  if CurStep = ssPostInstall then begin
    if not Exec(ExpandConstant('{app}\CampusAutoLogin.exe'), '--secure-install', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      RaiseException('无法初始化安装目录权限，请重新安装。')
    else if ExitCode <> 0 then
      RaiseException('无法设置安装目录权限，请选择可写的程序专用目录并重新安装。');
    if not Exec(ExpandConstant('{app}\CampusAutoLogin.exe'), '--upgrade-service', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      MsgBox('程序已安装，但无法恢复旧服务。请打开配置界面，点击“保存并启用服务”。', mbInformation, MB_OK)
    else if ExitCode <> 0 then
      MsgBox('程序已安装，但旧配置的服务未恢复。请打开配置界面检查配置并重新启用。', mbInformation, MB_OK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ExitCode: Integer;
begin
  if CurUninstallStep = usUninstall then begin
    if not Exec(ExpandConstant('{app}\CampusAutoLogin.exe'), '--uninstall-service', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      RaiseException('无法运行服务卸载程序，已停止卸载。请先修复安装。')
    else if ExitCode <> 0 then
      RaiseException('无法停止或移除后台服务，已停止卸载。请重启后重试。');
  end;
end;
