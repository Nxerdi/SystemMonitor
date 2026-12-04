# System Monitor

**AI-assisted hardware and infrastructure monitoring for Windows and Linux.**

Это приложение создано с помощью нейросетей под руководством человека с практическим опытом мониторинга компьютеров, серверов и домашней инфраструктуры. Человек определял задачи, проверял показания и поведение на реальном оборудовании; нейросети помогали писать, разбирать и тестировать код. Разработка выросла из реальных задач мониторинга, а не из демонстрационного макета.

Public source and installers: [GitHub Releases](https://github.com/Nxerdi/SystemMonitor/releases).

## Возможности

- CPU, GPU, RAM, диски/SMART, сеть, вентиляторы, история и графики.
- Windows-приложение с собственным окном, треем, оверлеем, FPS и игровым режимом.
- Linux-приложение и центральная панель, Windows/Linux агенты SM-server.
- Удалённые компьютеры, поиск агентов, страницы и раскладки дашборда, темы.
- Центральные инциденты, история SQLite, VPN/IP и порты OpenWrt.
- Proxmox, API майнеров, хешрейт и оценка доходности.
- Управление поддерживаемыми NVIDIA GPU: мощность, частоты, охлаждение, V/F, профили и восстановление.
- Telegram-бот, который получает данные, готовые уведомления и ответы через API приложения.
- API v1 с ключами чтения, управления и отдельным ключом транспорта Telegram.
- CLI `smctl` для людей, скриптов и нейросетей: JSON, коды выхода, dry-run и явное применение.

Чистая установка не содержит авторских подключений, личных пресетов, адресов домашней инфраструктуры и токенов. Настройки создаются локально владельцем установки. Стандартные типы плиток, темы и стартовая раскладка являются частью приложения.

## Установка

Скачайте подходящий файл в Releases:

- `SystemMonitor-2.9.0-x64.exe` — Windows-приложение.
- `SystemMonitor.Server-1.2.3-x64.exe` — агент Windows на наблюдаемой машине.
- `systemmonitor_2.9.0_amd64.deb` или `systemmonitor-2.9.0-linux-x64.tar.gz` — приложение Linux.
- `sm-server-linux-1.1.0.tar.gz` — отдельный агент Linux.
- `SystemMonitor-CLI-2.9.0.zip` — CLI без сторонних Python-зависимостей.
- `SHA256SUMS.txt` — контрольные суммы файлов.

Установщики Windows не подписаны личным коммерческим сертификатом. Для температур/мощностей части Windows-датчиков нужен PawnIO; для окна — WebView2. Linux-приложение самодостаточно по .NET, но использует системные интерфейсы датчиков, а для SMART — smartctl. Возможности зависят от ОС, драйвера и оборудования.

## CLI и API

```bash
python cli/smctl.py --help
python cli/smctl.py --url http://127.0.0.1:8080 --json status
python cli/smctl.py --json hosts
python cli/smctl.py gpu state remote-1
python cli/smctl.py gpu apply remote-1 --gpu GPU-ID --power-watts 120 --dry-run
```

Ключ берётся из `SM_API_KEY`, `--key-file` или приватного файла `~/.config/systemmonitor/cli.json`; секрет не передаётся аргументом. Для изменений нужен отдельный ключ управления и `--yes`.

API центральной панели: `/api/v1/status`, `/hosts`, `/hosts/{id}`, `/incidents`, `/network`, `/mining`, `/proxmox`. Административные методы находятся под `/api/v1/control`. Спецификация — `/api/v1/openapi.json`, с тем же Bearer-ключом. Обычные ключи чтения и Telegram не получают права менять GPU или питание машин.

- [Полное руководство CLI и управляющих методов](docs/CLI.md).
- [API чтения и Telegram-протокол](docs/API.md).
- [Сборка и структура проекта](docs/DEVELOPMENT.md).

## Весь код: карта репозитория

| Каталог | Назначение |
| --- | --- |
| `src/SystemMonitor` | Windows-приложение и общий код: конфигурация, сборщики, датчики, метрики, SMART, удалённые вкладки, история, алерты, API, GPU control, окно/трей/оверлей/FPS |
| `src/SystemMonitor/Hardware/Native/Pawn` | Модули чтения Intel/AMD CPU, GPU, Super I/O и накопителей через PawnIO и native API; производные файлы сохраняют MPL-заголовки |
| `src/SystemMonitor/Hardware/Native/Tuning` | Драйверный слой GPU, проверка диапазонов, V/F, профили, подтверждение и восстановление |
| `src/SystemMonitor.Linux` | Linux-host приложения, платформенные сборщики и центральный сервер |
| `src/SystemMonitor.Linux/Central` | Инциденты/SQLite, Proxmox, OpenWrt, VPN/IP, майнинг, Telegram-конфигурация, авторизация, API v1 и административные методы |
| `src/SystemMonitor.Server` | SM-server для Windows: служба, чтение датчиков и авторизованное управление GPU |
| `src/*.Tests` | .NET unit/API-тесты с подменами; тесты не должны менять настоящее оборудование |
| `web/src` | Общий React/TypeScript интерфейс: графики, плитки, настройки, источники, Proxmox, майнинг, алерты и GPU |
| `web/tests` | Браузерные сценарии; запускать в тестовой среде с подменой опасных действий |
| `cli` | Переносимый CLI `smctl` и его офлайн-тесты |
| `server/central` | Telegram-клиент API, systemd/nginx шаблоны, бэкап и ARP-сборщик |
| `server/linux` | Python SM-server для удалённого Linux-компьютера, установщик и тесты |
| `server/openwrt` | Сбор статистики OpenWrt |
| `agent` | Старый Linux-агент для совместимости со сторонним LHM-протоколом |
| `installer` | Inno Setup для Windows и Python-сборщик deb/tar.gz для Linux |
| `tools` | Подготовка upstream-модулей PawnIO и экспорт чистых исходников |
| `docs` | Контракты API/CLI, разработка и лицензии компонентов |

## Сборка

Нужны .NET SDK 8+, Node.js/npm, Python 3.10+; для EXE-установщиков — Inno Setup 6.

```powershell
pwsh -File tools/prepare-pawn.ps1
npm ci --prefix web
npm test --prefix web
npm run build --prefix web
dotnet test src/SystemMonitor.Linux.Tests
dotnet test src/SystemMonitor.Server.Tests
dotnet test src/SystemMonitor.Tests
python -m unittest discover -s cli
python -m unittest discover -s server/central
dotnet publish src/SystemMonitor -c Release -r win-x64 -o publish
dotnet publish src/SystemMonitor.Linux -c Release -r linux-x64 -o publish-linux
```

Web build должен закончиться до .NET publish: оба используют `wwwroot`. Подготовка PawnIO извлекает модули из точной NuGet-версии 0.9.6; в Git эти сторонние бинарные модули не включены. Чистые исходники и установщики собираются без личного config.json.

## Лицензия

Оригинальный код — [MIT](LICENSE). Производные от LibreHardwareMonitor файлы остаются MPL-2.0; PawnIO-модули и другие зависимости имеют собственные лицензии. См. [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) и сохранённые заголовки. MIT не заменяет лицензии сторонних компонентов.
