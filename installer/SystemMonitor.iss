; Установщик System Monitor (Inno Setup 6).
;
; Пришёл на смену MSI/WiX. Причина: нужны были галки «ярлык на рабочем столе /
; в меню Пуск» и «запустить после установки», а в WiX это делается через свою
; тему интерфейса и проброс свойств — здесь всё три строчки ([Tasks] и [Run]).
;
; Ставится per-user в %LOCALAPPDATA%\Programs\SystemMonitor, права администратора
; для УСТАНОВКИ не нужны (само приложение при запуске поднимает права само, чтобы
; читать температуры и SMART).
;
; Сборка: installer\build-installer.ps1 — он публикует приложение и зовёт ISCC,
; подставляя версию и путь к publish. Вручную:
;   ISCC.exe /DAppVersion=2.2.0 /DSourceDir=..\publish installer\SystemMonitor.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif

#define AppName "System Monitor"
#define AppExe "SystemMonitor.exe"
; UpgradeCode прежних MSI-пакетов (1.0.0 … 1.3.4): по нему установленная версия
; находится и удаляется, иначе в «Приложениях и возможностях» останется две записи
#define MsiUpgradeCode "{6F2C1A54-9B3D-4E77-B0A1-5C8E2D9F3A11}"

[Setup]
; AppId менять нельзя никогда: по нему Windows опознаёт «ту же программу»
; и установка поверх заменяет её, а не ставит вторую копию
AppId={{A3D8C5F1-7E24-4B69-9C0E-2F5B8D41A7C6}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=nxerdi
AppSupportURL=https://github.com/nxerdi
DefaultDirName={autopf}\SystemMonitor
DefaultGroupName={#AppName}
; страница выбора папки в «Пуске» не нужна — вместо неё галка в [Tasks]
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=SystemMonitor-{#AppVersion}-x64
SetupIconFile=..\src\SystemMonitor\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=license.rtf
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; монитор обычно висит в трее, и его exe занят: без этого файл молча не заменится
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AppVersion}
VersionInfoCompany=nxerdi
VersionInfoDescription=Локальный монитор железа

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "startmenuicon"; Description: "Ярлык в меню «Пуск»"; GroupDescription: "Ярлыки:"
Name: "desktopicon"; Description: "Ярлык на рабочем столе"; GroupDescription: "Ярлыки:"

[Files]
Source: "{#SourceDir}\cli\*"; DestDir: "{app}\cli"; Flags: ignoreversion recursesubdirs createallsubdirs
#if FileExists(SourceDir + "\LICENSE")
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSES\*"; DestDir: "{app}\LICENSES"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif

; кладём только exe и фронтенд: config.json и logs\ создаются приложением
; в рантайме, класть их из publish — значит затирать настройки пользователя
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\wwwroot\*"; DestDir: "{app}\wwwroot"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Локальный монитор железа: CPU, GPU, RAM, диски, сеть"; Tasks: startmenuicon
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Запустить {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; автозапуск приложение делает само (задача планировщика либо HKCU\...\Run);
; при удалении подчищаем оба следа, ошибки игнорируем — их может просто не быть
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN SystemMonitor /F"; Flags: runhidden; RunOnceId: "DropAutoStartTask"

[UninstallDelete]
Type: files; Name: "{app}\config.json"
Type: filesandordirs; Name: "{app}\logs"

[Code]
function MsiEnumRelatedProducts(lpUpgradeCode: String; dwReserved: Cardinal;
  iProductIndex: Cardinal; lpProductBuf: String): Cardinal;
  external 'MsiEnumRelatedProductsW@msi.dll stdcall';

var
  ConfigBackup: String;
  TaskBackup: String;
  HadTask: Boolean;

/// ProductCode установленного MSI-пакета по нашему UpgradeCode ('' — не установлен)
function InstalledMsiProduct(): String;
var
  Buf: String;
begin
  Result := '';
  SetLength(Buf, 39);
  if MsiEnumRelatedProducts('{#MsiUpgradeCode}', 0, 0, Buf) = 0 then
    Result := Copy(Buf, 1, 38);
end;

/// Настройки и автозапуск переживают снос MSI: его деинсталляция уносит с собой
/// config.json (окна, правила тревог, список удалённых машин) и задачу планировщика
procedure BackupUserState();
var
  RC: Integer;
begin
  ConfigBackup := ExpandConstant('{tmp}\config.json.bak');
  if FileExists(ExpandConstant('{app}\config.json')) then
  begin
    if not FileCopy(ExpandConstant('{app}\config.json'), ConfigBackup, False) then
      ConfigBackup := '';
  end
  else
    ConfigBackup := '';

  TaskBackup := ExpandConstant('{tmp}\autostart.xml');
  HadTask := Exec(ExpandConstant('{cmd}'),
    '/C schtasks /Query /TN SystemMonitor /XML ONE > "' + TaskBackup + '"',
    '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC = 0) and FileExists(TaskBackup);
end;

procedure RestoreUserState();
var
  RC: Integer;
  TaskAlive: Boolean;
begin
  if (ConfigBackup <> '') and not FileExists(ExpandConstant('{app}\config.json')) then
    FileCopy(ConfigBackup, ExpandConstant('{app}\config.json'), False);

  if not HadTask then Exit;

  TaskAlive := Exec(ExpandConstant('{sys}\schtasks.exe'), '/Query /TN SystemMonitor',
    '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC = 0);
  if TaskAlive then Exit;

  // задача была создана с /RL HIGHEST из-под администратора — вернуть её без
  // прав не выйдет; тогда пишем HKCU\...\Run, ровно как делает само приложение
  if Exec(ExpandConstant('{sys}\schtasks.exe'),
       '/Create /TN SystemMonitor /XML "' + TaskBackup + '" /F',
       '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC = 0) then Exit;

  RegWriteStringValue(HKEY_CURRENT_USER,
    'Software\Microsoft\Windows\CurrentVersion\Run', 'SystemMonitor',
    '"' + ExpandConstant('{app}\{#AppExe}') + '"');
end;

procedure RemoveOldMsi();
var
  ProductCode: String;
  RC: Integer;
begin
  ProductCode := InstalledMsiProduct();
  if ProductCode = '' then Exit;

  Log('found MSI product ' + ProductCode + ' — removing before install');
  Exec(ExpandConstant('{sys}\msiexec.exe'), '/x ' + ProductCode + ' /qn /norestart',
    '', SW_HIDE, ewWaitUntilTerminated, RC);
  Log('msiexec exit code: ' + IntToStr(RC));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    BackupUserState();
    RemoveOldMsi();
  end
  else if CurStep = ssPostInstall then
    RestoreUserState();
end;
