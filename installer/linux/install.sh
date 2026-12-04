#!/bin/sh
# Установка System Monitor из архива.
#   ./install.sh               — для текущего пользователя (~/.local), права root не нужны
#   sudo ./install.sh --system — для всех пользователей (/opt/systemmonitor)
#   ./install.sh --uninstall   — удалить (добавьте --system, если ставили так); настройки остаются, пока не указан --purge
set -eu

MODE=user
ACTION=install
PURGE=0
for arg in "$@"; do
    case "$arg" in
        --system) MODE=system ;;
        --uninstall) ACTION=uninstall ;;
        --purge) PURGE=1 ;;
        -h|--help) sed -n '2,6p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "неизвестный параметр: $arg (см. --help)" >&2; exit 2 ;;
    esac
done

HERE=$(cd "$(dirname "$0")" && pwd)

if [ "$MODE" = system ]; then
    [ "$(id -u)" -eq 0 ] || { echo "для --system нужны права root: sudo $0 --system" >&2; exit 1; }
    PREFIX=/opt/systemmonitor
    BIN=/usr/local/bin
    APPS=/usr/local/share/applications
    ICONS=/usr/local/share/icons/hicolor/256x256/apps
    UNITS=/usr/local/lib/systemd/user
else
    [ "$(id -u)" -ne 0 ] || echo "внимание: установка от root без --system кладёт файлы в профиль root" >&2
    PREFIX="$HOME/.local/opt/systemmonitor"
    BIN="$HOME/.local/bin"
    APPS="$HOME/.local/share/applications"
    ICONS="$HOME/.local/share/icons/hicolor/256x256/apps"
    UNITS="$HOME/.config/systemd/user"
fi

stop_running() {
    if [ -x "$PREFIX/systemmonitor" ]; then
        "$PREFIX/systemmonitor" --stop >/dev/null 2>&1 || true
    fi
}

refresh_caches() {
    command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$APPS" >/dev/null 2>&1 || true
    command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t "$(dirname "$(dirname "$(dirname "$ICONS")")")" >/dev/null 2>&1 || true
}

if [ "$ACTION" = uninstall ]; then
    stop_running
    if [ "$MODE" = user ] && command -v systemctl >/dev/null 2>&1; then
        systemctl --user disable --now systemmonitor >/dev/null 2>&1 || true
    fi
    rm -rf "$PREFIX"
    rm -f "$BIN/systemmonitor" "$APPS/systemmonitor.desktop" "$ICONS/systemmonitor.png" "$UNITS/systemmonitor.service"
    rm -f "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/systemmonitor.desktop"
    if [ "$PURGE" -eq 1 ]; then
        rm -rf "${XDG_CONFIG_HOME:-$HOME/.config}/systemmonitor" "${XDG_STATE_HOME:-$HOME/.local/state}/systemmonitor" "$HOME/.local/share/systemmonitor"
        echo "настройки и журнал удалены"
    else
        echo "настройки сохранены в ${XDG_CONFIG_HOME:-$HOME/.config}/systemmonitor (удалить: --uninstall --purge)"
    fi
    refresh_caches
    echo "System Monitor удалён"
    exit 0
fi

[ -f "$HERE/systemmonitor" ] || { echo "рядом со скриптом нет файла systemmonitor — запускайте install.sh из распакованного архива" >&2; exit 1; }

stop_running
mkdir -p "$PREFIX" "$BIN" "$APPS" "$ICONS" "$UNITS"
rm -rf "$PREFIX/wwwroot"
cp -r "$HERE/wwwroot" "$PREFIX/wwwroot"
install -m 0755 "$HERE/systemmonitor" "$PREFIX/systemmonitor"
[ -f "$HERE/README.txt" ] && install -m 0644 "$HERE/README.txt" "$PREFIX/README.txt"
ln -sf "$PREFIX/systemmonitor" "$BIN/systemmonitor"
install -m 0644 "$HERE/systemmonitor.png" "$ICONS/systemmonitor.png"
sed "s|^Exec=.*|Exec=$PREFIX/systemmonitor|" "$HERE/systemmonitor.desktop" > "$APPS/systemmonitor.desktop"
chmod 0644 "$APPS/systemmonitor.desktop"
sed "s|^ExecStart=.*|ExecStart=$PREFIX/systemmonitor --no-browser|" "$HERE/systemmonitor.service" > "$UNITS/systemmonitor.service"
chmod 0644 "$UNITS/systemmonitor.service"
command -v systemctl >/dev/null 2>&1 && [ "$MODE" = user ] && systemctl --user daemon-reload >/dev/null 2>&1 || true
refresh_caches

VERSION=$("$PREFIX/systemmonitor" --version 2>/dev/null || echo "?")
echo "Установлено: $VERSION → $PREFIX"
echo
echo "Запуск:        значок «System Monitor» в меню приложений или команда: systemmonitor"
echo "Автозапуск:    systemctl --user enable --now systemmonitor   (или галка в Настройки → Запуск)"
echo "Остановка:     systemmonitor --stop"
case ":$PATH:" in *":$BIN:"*) ;; *) echo "Подсказка:     добавьте $BIN в PATH, чтобы команда systemmonitor находилась" ;; esac
