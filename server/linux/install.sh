#!/bin/sh
# Установка и обновление SM-server. Запускать от root.
set -eu

if [ "$(id -u)" -ne 0 ]; then
    echo "Нужны права root" >&2
    exit 1
fi

if [ "${1:-}" = "--uninstall" ]; then
    if [ "${2:-}" != "" ] && [ "${2:-}" != "--purge" ]; then
        echo "Допустимо: --uninstall [--purge]" >&2
        exit 1
    fi
    systemctl disable --now sm-server.service 2>/dev/null || true
    rm -f /etc/systemd/system/sm-server.service
    systemctl daemon-reload
    rm -rf /opt/sm-server
    if [ "${2:-}" = "--purge" ]; then
        rm -rf /etc/sm-server
        if command -v userdel >/dev/null 2>&1; then userdel sm-server 2>/dev/null || true; fi
    fi
    echo "Сервис удалён; настройки и пользователь сохранены, если не указан --purge."
    exit 0
fi
if [ "$#" -ne 0 ]; then
    echo "Допустимо: install.sh [--uninstall [--purge]]" >&2
    exit 1
fi

if ! command -v python3 >/dev/null 2>&1; then
    echo "Нужен Python 3.8 или новее" >&2
    exit 1
fi
if ! python3 -c 'import sys; sys.exit(0 if sys.version_info >= (3, 8) else 1)'; then
    echo "Нужен Python 3.8 или новее" >&2
    exit 1
fi

if ! id sm-server >/dev/null 2>&1; then
    if command -v useradd >/dev/null 2>&1; then
        useradd --system --no-create-home --shell /usr/sbin/nologin sm-server
    elif command -v adduser >/dev/null 2>&1; then
        adduser --system --no-create-home --shell /usr/sbin/nologin sm-server
    else
        echo "Нужен useradd или adduser" >&2
        exit 1
    fi
fi

src_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
install -d -o root -g root -m 0755 /opt/sm-server
install -o root -g root -m 0755 "$src_dir/sm-server.py" /opt/sm-server/sm-server.py
install -d -o root -g sm-server -m 0750 /etc/sm-server
first_install=0
if [ ! -e /etc/sm-server/server.json ]; then first_install=1; fi
python3 /opt/sm-server/sm-server.py --config /etc/sm-server/server.json --init
if [ "$first_install" -eq 1 ] && [ -n "${PORT:-}" ]; then
    python3 - "$PORT" <<'PY'
import json
import os
import sys
path = "/etc/sm-server/server.json"
try:
    port = int(sys.argv[1])
    if not 1 <= port <= 65535:
        raise ValueError()
except ValueError:
    print("PORT должен быть от 1 до 65535", file=sys.stderr)
    sys.exit(2)
with open(path, encoding="utf-8") as stream:
    cfg = json.load(stream)
cfg["port"] = port
with open(path, "w", encoding="utf-8") as stream:
    json.dump(cfg, stream, ensure_ascii=False, indent=2)
    stream.write("\n")
os.chmod(path, 0o640)
PY
fi
chown root:sm-server /etc/sm-server/server.json
chmod 0640 /etc/sm-server/server.json
install -o root -g root -m 0644 "$src_dir/sm-server.service" /etc/systemd/system/sm-server.service
systemctl daemon-reload
if [ "${NO_START:-0}" != "1" ]; then
    systemctl enable --now sm-server.service
    systemctl restart sm-server.service
else
    systemctl enable sm-server.service
fi

echo "Адреса машины:"
if command -v hostname >/dev/null 2>&1; then hostname -I 2>/dev/null || hostname; fi
python3 /opt/sm-server/sm-server.py --config /etc/sm-server/server.json --show-token
actual_port=$(python3 -c 'import json; print(json.load(open("/etc/sm-server/server.json"))["port"])')
echo "В приложении: + → «Найти в сети» (или SM-server → адрес машины и порт). Ключ не нужен."
echo "Потребовать ключ: requireToken=true и token в /etc/sm-server/server.json, затем systemctl restart sm-server."
echo "Брандмауэр настройте вручную, например:"
echo "  ufw allow from 192.168.0.0/16 to any port $actual_port proto tcp"
echo "  firewall-cmd --permanent --add-port=$actual_port/tcp && firewall-cmd --reload"
