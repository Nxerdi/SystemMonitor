#!/bin/sh
# Установка агента System Monitor на Linux-машину.
# Запускать от root на самой машине:
#   sh install.sh
# Файлы sm-agent.py и sm-agent.service должны лежать рядом со скриптом.

set -eu

DEST=/opt/sm-agent
PORT="${PORT:-8085}"

if ! command -v python3 >/dev/null 2>&1; then
    echo "нужен python3 — поставьте его пакетным менеджером и повторите" >&2
    exit 1
fi

src_dir=$(cd "$(dirname "$0")" && pwd)

mkdir -p "$DEST"
install -m 0755 "$src_dir/sm-agent.py" "$DEST/sm-agent.py"

if [ -d /run/systemd/system ]; then
    sed "s/--port 8085/--port $PORT/" "$src_dir/sm-agent.service" \
        > /etc/systemd/system/sm-agent.service
    systemctl daemon-reload
    systemctl enable --now sm-agent.service
    sleep 2
    systemctl --no-pager --lines=5 status sm-agent.service || true
else
    echo "systemd не найден: запускайте вручную —" >&2
    echo "  python3 $DEST/sm-agent.py --port $PORT" >&2
    exit 0
fi

echo
echo "проверка:"
if command -v curl >/dev/null 2>&1; then
    curl -s "http://127.0.0.1:$PORT/data.json" | head -c 200
    echo
else
    python3 - "$PORT" <<'PY'
import sys, urllib.request
print(urllib.request.urlopen("http://127.0.0.1:%s/data.json" % sys.argv[1]).read(200).decode())
PY
fi

echo
echo "Готово. В System Monitor на Windows: кнопка «+» у вкладок,"
echo "адрес http://<ip этой машины>:$PORT"
