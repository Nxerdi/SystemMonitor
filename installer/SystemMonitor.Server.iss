; Установщик SystemMonitor.Server (Inno Setup 6): служба Windows, отдающая данные датчиков машины в локальную сеть.
;
; В отличие от основного приложения, ставится в Program Files и требует прав администратора: служба
; (LocalSystem) и правило брандмауэра без них не создаются, а драйверу PawnIO нужны права SYSTEM.
; Всю работу со службой делает сам SystemMonitor.Server.exe (--install / --uninstall), установщик только
; кладёт файл и вызывает его — так одна и та же логика работает и из установщика, и вручную.
;
; Драйвер PawnIO (температуры, мощность процессора, датчики платы) скачивается и ставится автоматически, если его нет:
; установщик зовёт SystemMonitor.Server.exe --install-driver (закреплённая версия с github.com, проверка SHA-256).
; Ошибка установки драйвера не останавливает установку сервера: сервер работает и без него (загрузка, память, диски, сеть).
;
; Параметры командной строки установщика (для тихой установки и автоматизации):
;   /Port=8086          порт службы (по умолчанию 8086; при обновлении без параметра сохраняется прежний)
;   /ServiceName=Имя    имя службы (по умолчанию SystemMonitorServer; запоминается для обновления и удаления)
;   /NoFirewall=1       не создавать правило брандмауэра
;   /NoPawnIO=1         не скачивать и не ставить драйвер PawnIO
;   /PawnIOFile=путь    взять PawnIO_setup.exe из файла (машина без интернета; контрольная сумма всё равно проверяется)
; Неверные /Port, /ServiceName и /PawnIOFile останавливают установку, а не молча заменяются значением по умолчанию.
; Результат установки службы пишется в %TEMP%\SystemMonitor.Server-install.log, драйвера — в %TEMP%\SystemMonitor.Server-pawnio.log;
; при ошибке установщик сообщает об этом.
; Пример: SystemMonitor.Server-1.1.0-x64.exe /VERYSILENT /Port=9100
;
; Сборка: installer\build-server-installer.ps1 (публикует сервер и зовёт ISCC). Вручную:
;   ISCC.exe /DAppVersion=1.0.0 /DSourceDir=..\publish-server installer\SystemMonitor.Server.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish-server"
#endif

#define AppName "System Monitor Server"
#define AppExe "SystemMonitor.Server.exe"
#define DefaultServiceName "SystemMonitorServer"

[Setup]
; AppId менять нельзя никогда: по нему установка поверх обновляет, а не ставит вторую копию
AppId={{7B1E4C92-3A58-4D0F-9E26-C5A8F10D6B34}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=nxerdi
AppSupportURL=https://github.com/nxerdi
DefaultDirName={autopf}\SystemMonitor Server
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=SystemMonitor.Server-{#AppVersion}-x64
SetupIconFile=..\src\SystemMonitor\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; служба держит exe открытым: без остановки файл не заменится при обновлении
CloseApplications=no
VersionInfoVersion={#AppVersion}
VersionInfoCompany=nxerdi
VersionInfoDescription=Сервер датчиков для System Monitor

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
; Предлагается, только пока драйвера нет; в тихой установке выбран по умолчанию (отключается /NoPawnIO=1)
Name: "pawnio"; Description: "Скачать и установить драйвер PawnIO (нужен для температур и мощности процессора; около 3,4 МБ с github.com)"; \
    Check: PawnIoMissing

Name: "gpucontrol"; Description: "Включить удалённое управление NVIDIA GPU (отдельный ключ сопряжения)"; Flags: unchecked

[Files]
#if FileExists(SourceDir + "\LICENSE")
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSES\*"; DestDir: "{app}\LICENSES"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif

Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Registry]
; Имя службы запоминается: обновление и удаление без параметра /ServiceName иначе искали бы службу по умолчанию,
; а кастомная осталась бы держать удаляемый exe.
Root: HKLM; Subkey: "SOFTWARE\SystemMonitor.Server"; ValueType: string; ValueName: "ServiceName"; ValueData: "{code:GetServiceName}"; Flags: uninsdeletekey

[Run]
; Установку драйвера и службы (настройки, служба, правило брандмауэра, запуск) выполняет [Code] — там виден
; код возврата. Здесь только показ адреса после успешной установки (ключ для подключения не нужен).
Filename: "{app}\{#AppExe}"; Parameters: "--show-token --pause"; Description: "Показать адрес для подключения"; \
    Flags: postinstall nowait skipifsilent; Check: InstallSucceeded

Filename: "{app}\{#AppExe}"; Parameters: "--show-gpu-control --pause"; Description: "Показать ключ сопряжения для управления GPU"; Tasks: gpucontrol; Flags: postinstall nowait skipifsilent; Check: InstallSucceeded

[UninstallRun]
; Служба и правило брандмауэра убираются; настройки с токеном остаются в %ProgramData%\SystemMonitor.Server,
; чтобы при переустановке не пришлось заново вводить токен на всех клиентах
Filename: "{app}\{#AppExe}"; Parameters: "--uninstall --service-name {code:GetServiceName}"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveService"

[Code]
var
  InstallOk: Boolean;
  InstallLog: String;

// Что передали в /Port и /ServiceName (пустая строка — параметра нет)
function ParamPort: String;
begin
  Result := ExpandConstant('{param:Port|}');
end;

function ParamServiceName: String;
begin
  Result := ExpandConstant('{param:ServiceName|}');
end;

// Имя службы: параметр установщика, иначе запомненное прошлой установкой, иначе по умолчанию.
function GetServiceName(Param: String): String;
var
  Stored: String;
begin
  Result := ParamServiceName;
  if Result = '' then
    if RegQueryStringValue(HKLM64, 'SOFTWARE\SystemMonitor.Server', 'ServiceName', Stored) and (Stored <> '') then
      Result := Stored;
  if Result = '' then
    Result := '{#DefaultServiceName}';
end;

// --port передаётся только если порт задан явно: обновление двойным щелчком не должно сбрасывать порт на 8086
function PortArg: String;
begin
  if ParamPort = '' then
    Result := ''
  else
    Result := ' --port ' + ParamPort;
end;

function NoFirewallArg: String;
begin
  if ExpandConstant('{param:NoFirewall|0}') = '1' then
    Result := ' --no-firewall'
  else
    Result := '';
end;

function InstallSucceeded: Boolean;
begin
  Result := InstallOk;
end;

function ValidPort(S: String): Boolean;
var
  N: Integer;
begin
  N := StrToIntDef(S, -1);
  Result := (N >= 1) and (N <= 65535) and (IntToStr(N) = S);
end;

// Имя службы попадает в командную строку sc.exe и в имя правила брандмауэра: только безопасные символы
function ValidServiceName(S: String): Boolean;
var
  I: Integer;
  C: Char;
begin
  Result := (Length(S) >= 1) and (Length(S) <= 80);
  for I := 1 to Length(S) do
  begin
    C := S[I];
    if not (((C >= 'A') and (C <= 'Z')) or ((C >= 'a') and (C <= 'z')) or ((C >= '0') and (C <= '9')) or (C = '_') or (C = '-') or (C = '.')) then
      Result := False;
  end;
end;

procedure Refuse(Msg: String);
begin
  Log('Установка остановлена: ' + Msg);
  if not WizardSilent then
    MsgBox(Msg, mbError, MB_OK);
end;

// Драйвер PawnIO (pawnio.eu) нужен для температур, мощностей процессора и датчиков платы. Если его нет, установщик
// сам скачивает и ставит его через SystemMonitor.Server.exe --install-driver (см. InstallDriver).
function PawnIoInstalled: Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO')
         or RegKeyExists(HKLM32, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO');
end;

function PawnIoMissing: Boolean;
begin
  Result := not PawnIoInstalled;
end;

function ParamPawnIoFile: String;
begin
  Result := ExpandConstant('{param:PawnIOFile|}');
end;

// Нужно ли ставить драйвер: его нет, не отключено /NoPawnIO=1 и (в обычной установке) галочка не снята.
// В тихой установке задачи, отмеченные по умолчанию, считаются выбранными.
function WantPawnIo: Boolean;
begin
  Result := False;
  // по порядку, а не одним выражением: задача «pawnio» существует только пока драйвера нет
  if ExpandConstant('{param:NoPawnIO|0}') = '1' then Exit;
  if PawnIoInstalled then Exit;
  Result := WizardIsTaskSelected('pawnio');
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if (ParamPort <> '') and (not ValidPort(ParamPort)) then
  begin
    Refuse('Некорректный параметр /Port=' + ParamPort + ': нужно целое число от 1 до 65535.');
    Result := False;
    Exit;
  end;
  if (ParamServiceName <> '') and (not ValidServiceName(ParamServiceName)) then
  begin
    Refuse('Некорректный параметр /ServiceName=' + ParamServiceName + ': допустимы латинские буквы, цифры, «_», «-», «.» (до 80 символов).');
    Result := False;
    Exit;
  end;
  // Путь попадает в командную строку --driver-file: кавычка в нём сломала бы её, а несуществующий файл вскрылся бы только после копирования
  if ParamPawnIoFile <> '' then
  begin
    if Pos('"', ParamPawnIoFile) > 0 then
    begin
      Refuse('Некорректный параметр /PawnIOFile=' + ParamPawnIoFile + ': путь не должен содержать кавычек.');
      Result := False;
      Exit;
    end;
    if not FileExists(ParamPawnIoFile) then
    begin
      Refuse('Файл из параметра /PawnIOFile не найден: ' + ParamPawnIoFile);
      Result := False;
      Exit;
    end;
  end;
end;

// Скачивание и установка драйвера PawnIO через сам SystemMonitor.Server.exe (закреплённая версия, проверка SHA-256).
// Ошибка не фатальна: сервер без драйвера отдаёт загрузку, память, диски и сеть; об остальном сообщаем явно.
procedure InstallDriver;
var
  Exe, Params, DriverLog: String;
  ResultCode: Integer;
  Started: Boolean;
begin
  if not WantPawnIo then
  begin
    Log('Драйвер PawnIO: шаг пропущен (уже установлен, отключён параметром или снята галочка)');
    Exit;
  end;
  Exe := ExpandConstant('{app}\{#AppExe}');
  DriverLog := ExpandConstant('{tmp}\..\SystemMonitor.Server-pawnio.log');
  Params := '--install-driver';
  if ParamPawnIoFile <> '' then
    Params := Params + ' --driver-file "' + ParamPawnIoFile + '"';
  if not WizardSilent then
    WizardForm.StatusLabel.Caption := 'Установка драйвера PawnIO…';
  Started := Exec(ExpandConstant('{cmd}'), '/C ""' + Exe + '" ' + Params + ' > "' + DriverLog + '" 2>&1"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  if Started and (ResultCode = 0) then
    Log('Драйвер PawnIO установлен (или уже был): ' + Params)
  else if Started and (ResultCode = 3010) then
  begin
    Log('Драйвер PawnIO установлен, нужна перезагрузка Windows');
    SuppressibleMsgBox('Драйвер PawnIO установлен, но для его работы нужна перезагрузка Windows. ' +
      'До неё температуры и мощность процессора будут недоступны.', mbInformation, MB_OK, IDOK);
  end
  else
  begin
    Log('Драйвер PawnIO не установлен (код ' + IntToStr(ResultCode) + '): ' + Params);
    SuppressibleMsgBox('Драйвер PawnIO не удалось скачать или установить (код ' + IntToStr(ResultCode) + ').' + #13#10 +
      'Сервер установится и будет отдавать загрузку, память, диски и сеть; температур и мощности процессора не будет.' + #13#10 +
      'Подробности: ' + DriverLog + #13#10 +
      'Повторить позже (от администратора): "' + Exe + '" --install-driver' + #13#10 +
      'Без интернета: скачайте PawnIO_setup.exe 2.2.0 и добавьте --driver-file <путь к файлу>.', mbError, MB_OK, IDOK);
  end;
end;

// Установка службы через сам SystemMonitor.Server.exe с проверкой результата: раньше любой код возврата считался успехом,
// и установщик сообщал «готово», когда службы не было.
procedure InstallService;
var
  Exe, Params, ResultText: String;
  ResultCode: Integer;
begin
  Exe := ExpandConstant('{app}\{#AppExe}');
  InstallLog := ExpandConstant('{tmp}\..\SystemMonitor.Server-install.log');
  Params := '--install' + PortArg + ' --service-name ' + GetServiceName('') + NoFirewallArg;
  // вывод --install сохраняется в файл: по нему видно, какой шаг не прошёл
  if Exec(ExpandConstant('{cmd}'), '/C ""' + Exe + '" ' + Params + ' > "' + InstallLog + '" 2>&1"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)
     and (ResultCode = 0) then
  begin
    InstallOk := True;
    Log('Служба установлена: ' + Params);
  end
  else
  begin
    InstallOk := False;
    ResultText := 'Служба System Monitor Server не установилась (код ' + IntToStr(ResultCode) + ').' + #13#10 +
                  'Подробности: ' + InstallLog + #13#10 +
                  'Установить службу вручную (от администратора): "' + Exe + '" ' + Params;
    Log(ResultText);
    SuppressibleMsgBox(ResultText, mbError, MB_OK, IDOK);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  Stored: String;
begin
  // При обновлении служба занимает exe — останавливаем её до копирования файлов. Останавливаются и запомненная прошлой
  // установкой служба, и та, что названа в /ServiceName (имя могли сменить): любая из них держит файл открытым.
  if CurStep = ssInstall then
  begin
    if RegQueryStringValue(HKLM64, 'SOFTWARE\SystemMonitor.Server', 'ServiceName', Stored) and (Stored <> '') then
      Exec(ExpandConstant('{sys}\sc.exe'), 'stop ' + Stored, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    if (GetServiceName('') <> Stored) then
      Exec(ExpandConstant('{sys}\sc.exe'), 'stop ' + GetServiceName(''), '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(2500);
  end;
  if CurStep = ssPostInstall then
  begin
    // сначала драйвер: служба при старте уже находит его и сразу отдаёт температуры
    InstallDriver;
    if WizardIsTaskSelected('gpucontrol') then
    begin
      if not Exec(ExpandConstant('{cmd}'), '/C ""' + ExpandConstant('{app}\{#AppExe}') + '" --enable-gpu-control >NUL 2>&1"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)
         or (ResultCode <> 0) then
        SuppressibleMsgBox('Не удалось включить управление GPU. Повторите команду --enable-gpu-control от администратора.', mbError, MB_OK, IDOK);
    end;
    InstallService;
  end;
end;
