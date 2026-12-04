# smctl — CLI для людей и программ

Python 3.10+, только стандартная библиотека. Из корня исходников: `python cli/smctl.py --help`. В Windows также доступен `cli\smctl.cmd`; в Linux/macOS — `cli/smctl`.

## Подключение

Задайте `SM_URL` и `SM_API_KEY` либо создайте приватный `~/.config/systemmonitor/cli.json`:

```json
{"url":"http://127.0.0.1:8080","read_key":"<READ_KEY>","control_key":"<CONTROL_KEY>"}
```

Файл хранится у владельца установки и не входит в исходники. В Linux задайте права 0600. На Windows ограничьте ACL своей учётной записью. Другой путь: `--config FILE` или `SM_CLI_CONFIG`. Для одного ключа доступен `--key-file FILE`. Ключи не передаются аргументом командной строки и не включаются в URL.

Ключ чтения и ключ управления выдаются в настройках центральной панели. При использовании конфигурационного файла CLI сам выбирает нужную область доступа. `SM_API_KEY` и `--key-file` переопределяют выбор: ключ должен иметь права выбранной операции. Рабочий ключ Telegram запрещён для управления; ключ управления не открывает конфигурацию транспорта с токеном бота.

Общие параметры (`--url`, `--config`, `--json`, `--timeout`, `--key-file`) ставятся **перед** командой.

## Чтение

```bash
python cli/smctl.py status
python cli/smctl.py --json hosts
python cli/smctl.py host remote-1
python cli/smctl.py incidents --history --limit 100
python cli/smctl.py network
python cli/smctl.py mining
python cli/smctl.py proxmox
python cli/smctl.py schema
python cli/smctl.py settings show
python cli/smctl.py telegram show
python cli/smctl.py sources list
python cli/smctl.py gpu state remote-1
```

`host` использует ID из `hosts`, а `gpu --gpu` — ID устройства из `gpu state`. Последние четыре команды читают административные данные и требуют ключ управления, даже если не меняют состояние.

## Изменение настроек

```bash
python cli/smctl.py settings set --set cpu_temperature=80 --dry-run
python cli/smctl.py settings set --set cpu_temperature=80 --yes
python cli/smctl.py settings set --set vpn_host=vpn.example.net --set vpn_port=443 --set vpn_enabled=true --yes
python cli/smctl.py telegram set --file telegram-settings.json --yes
```

Настройки: `cpu_temperature`, `gpu_temperature`, `cpu_load`, `network_load`, `vpn_host`, `vpn_port`, `vpn_enabled`, `duplicate_ip_enabled`. Telegram: `enabled`, `chat_id`, `problem_template`, `recovery_template`, `reminder_template`, `token`. Обновляются только переданные поля. Неизвестные поля и `null` отклоняются.

Файлы с токенами должны быть приватными. CLI не печатает токены в ответах и планах. Пустое поле токена Telegram сохраняет прежний токен.

## Источники

```bash
python cli/smctl.py sources add --file source.json --yes
python cli/smctl.py sources connection remote-1 --file connection.json --yes
python cli/smctl.py sources rename remote-1 --file name.json --yes
python cli/smctl.py sources remove remote-1 --yes
```

`source.json`: `{"name":"Example PC","url":"http://192.168.50.10:8086","kind":"sm","token":""}`.
`connection.json`: `{"url":"http://192.168.50.11:8086","token":""}`.
`name.json`: `{"name":"Renamed PC"}`.

Источник действительно проверяется сервером при добавлении/переподключении. Удаление снимает источник с мониторинга; это отдельная изменяющая операция.

## GPU

```bash
python cli/smctl.py gpu state remote-1
python cli/smctl.py gpu apply remote-1 --gpu GPU-ID --power-watts 120 --dry-run
python cli/smctl.py gpu apply remote-1 --gpu GPU-ID --power-watts 120 --yes
python cli/smctl.py gpu restore remote-1 --gpu GPU-ID --yes
python cli/smctl.py gpu save-profile remote-1 --gpu GPU-ID --name quiet --yes
python cli/smctl.py gpu delete-profile remote-1 --gpu GPU-ID --profile PROFILE-ID --yes
python cli/smctl.py gpu pair remote-1 --yes
```

Сопряжение берёт секрет из `SM_GPU_PAIR_KEY`, либо из переменной с именем, указанным в `--pair-key-env`. Применение поддерживает `--power-watts`, `--core-offset-mhz`, `--memory-offset-mhz`, `--temperature-limit` и JSON-файл `--file` с полями настроек драйвера. Сначала читается текущее состояние; непереданные параметры сохраняются. Успешная пробная операция подтверждается сразу с тем trial ID, который вернул агент. Ошибки драйвера не маскируются успехом.

`--dry-run` для GPU читает состояние и строит полный запрос, но не вызывает apply/confirm. Отсутствие прав, диапазоны, температурные ограничения и конфликты проверяются самим сервером/агентом. При потере соединения после запроса прочитайте состояние перед повтором: автоматического повтора изменения CLI не делает.

## Proxmox

```bash
python cli/smctl.py power qemu/100 start --dry-run
python cli/smctl.py power qemu/100 shutdown --yes
```

Операции: `start`, `shutdown`, `reboot`, `stop`. `stop` — принудительная остановка; `--yes` передаёт отдельное подтверждение этой операции. У центрального приложения должен быть собственный токен Proxmox с соответствующими правами.

## Использование нейросетью и автоматизацией

- `--json` выдаёт один JSON-документ в stdout: `{"ok":true,"data":...}` или `{"ok":false,"error":{"code":...,"message":...}}`.
- Без `--json` используется тот же JSON с отступами для человека.
- Коды выхода: 0 — успех, 2 — неверные аргументы/нет `--yes`, 3 — проблема ключа/доступа, 4 — HTTP/сеть/ответ, 5 — операция отклонена приложением, 130 — прерывание.
- Парсер `--help` использует стандартное поведение argparse: справка и ошибки аргументов не являются JSON-ответами API.
- Никаких интерактивных подтверждений или диалогов входа нет. Нейросеть сначала читает данные и показывает `--dry-run`; `--yes` используется только для разрешённого пользователем изменения.
- Не передавайте ключи нейросети в тексте задания: конфигурационный файл или переменные окружения задаются владельцем среды.

## Контракт административного API

Все пути ниже требуют **ключ управления**, базовый путь `/api/v1/control`.

| Метод | Путь | Тело |
| --- | --- | --- |
| GET/PATCH | `/settings` | Частичные настройки порогов/сети |
| GET/PATCH | `/telegram` | Частичные настройки Telegram; GET без токена |
| GET/POST | `/sources` | Список или `{name,url,kind,token}` |
| POST | `/sources/{id}/connection` | `{url,token}` |
| POST | `/sources/{id}/rename` | `{name}` |
| DELETE | `/sources/{id}` | Нет |
| GET | `/gpu/{host}` | Нет, только состояние |
| POST | `/gpu/{host}/pair` | `{key}` |
| POST | `/gpu/{host}/command` | `{operation,gpu_id,settings,...}` |
| POST | `/proxmox/action` | `{id,action,force_confirmed}` |

Добавление ключа управления сохраняет существующие ключи чтения и Telegram. Публичная конфигурация новой установки не содержит чужих адресов, подключений, токенов или личных пресетов.
