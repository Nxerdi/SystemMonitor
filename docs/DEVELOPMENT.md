# Development and clean builds

This is a fresh public source export. Private Git history, deployment notes,
credentials, user presets, source connections and operational databases are not
included. Hardware fixtures and RFC1918 test addresses are test data, not a
configured installation.

## Prerequisites

- .NET SDK 8 or newer, with .NET 8 runtimes for test execution.
- Node.js 22+ and npm.
- Python 3.10+ for CLI, Linux agents, Telegram transport and package builder.
- PowerShell 7 for build helpers; Inno Setup 6 for Windows installers.

## Build order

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
dotnet publish src/SystemMonitor.Server -c Release -r win-x64 -o publish-server
dotnet publish src/SystemMonitor.Linux -c Release -r linux-x64 -o publish-linux
pwsh -File installer/build-installer.ps1 -SkipBuild -PublishDir publish
python installer/linux/build_packages.py --publish publish-linux --web src/SystemMonitor/wwwroot --version 2.9.0 --out dist
```

Do not build the web app concurrently with .NET publication: Vite replaces hashed
assets consumed by the shared wwwroot. PawnIO blobs are downloaded as part of the
exact NuGet dependency and prepared locally; they are ignored by Git. Derived
source files retain their MPL headers. See THIRD-PARTY-NOTICES.md.

## Central API deployment on Linux

The ordinary Linux app can run without central configuration. API v1 is enabled
when the file selected by `SM_CENTRAL_CONFIG` exists. For a dedicated central
installation, copy the published Linux files to `/opt/systemmonitor`, create the
`systemmonitor` system user, and create `/etc/systemmonitor` and
`/var/lib/systemmonitor` owned by that user with private permissions.

Use your own configuration, never someone else's deployment files. Minimal
`/etc/systemmonitor/config.json`:

```json
{"server":{"host":"127.0.0.1","port":8080,"open_browser":false},"remotes":[],"presets":[]}
```

Minimal `/etc/systemmonitor/central.json`:

```json
{"enabled":true,"telegram_enabled":false,"chat_id":0,"router_host":"","vpn_enabled":false,"duplicate_ip_enabled":false}
```

Configure authentication before exposing the service. `SM_CENTRAL_AUTH_REQUIRED=1`
requires `/etc/systemmonitor/web-auth.json`. Its fields are `username`, `salt`
(base64, at least 16 random bytes), `hash` (base64, PBKDF2-HMAC-SHA256, 32 bytes),
and `iterations` (100000..2000000). Generate these locally from your own password;
do not publish the resulting file. The browser login uses a separate cookie.

`server/central/systemmonitor.service` is a template for the service. Keep the
application loopback-bound and use a trusted reverse proxy or SSH tunnel for
remote access. Supply your own router, Proxmox and mining settings only if needed.

The first API request creates private `api-access.json` with independent read,
worker and control keys. The authenticated UI can reveal read/control keys on an
explicit button click. See docs/CLI.md for programmatic access.

For Telegram, configure your bot and recipient in the UI, copy
`server/central/telegram-bot.py` to `/opt/systemmonitor`, and create a private
`telegram-bot-client.json` with your own loopback URL and worker key. Then install
the systemmonitor-telegram.service template. The worker reads monitoring and
queue data only through API v1. It does not access databases directly.

## Hardware testing

Unit tests use mocks and fixtures. They do not authorize changing clocks, power,
fan policies, Proxmox guest power, firewall rules or live source configuration.
CLI mutations require a control key and explicit `--yes`; `--dry-run` is the
review path. Live operations should be separately requested and checked by the
machine owner.

For Linux-only development, build the web app and SystemMonitor.Linux directly; Windows/PawnIO preparation and Windows test projects are not required. ARP sampling is opt-in: set SM_LAN_CIDR and SM_LAN_INTERFACE in /etc/default/systemmonitor-arp for your own network.
