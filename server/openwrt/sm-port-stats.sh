#!/bin/sh
# Read-only DSA/MIB sampling; invoked by a forced SSH command.
set -eu
printf '{"uptime":%s,"ports":[' "$(cut -d ' ' -f 1 /proc/uptime)"
sep=''
for port in lan2 lan3 lan4 wan; do
    stats=$(ethtool -S "$port")
    rx=$(printf '%s\n' "$stats" | awk '$1=="rx_bytes:" {print $2; exit}')
    tx=$(printf '%s\n' "$stats" | awk '$1=="tx_bytes:" {print $2; exit}')
    case "$rx:$tx" in *[!0-9:]*|:|:*) exit 1;; esac
    link=$(cat "/sys/class/net/$port/carrier")
    speed=$(cat "/sys/class/net/$port/speed" 2>/dev/null || printf 0)
    case "$speed" in ''|*[!0-9]*) speed=0;; esac
    printf '%s{"name":"%s","rx":%s,"tx":%s,"link":%s,"speed_mbps":%s}' "$sep" "$port" "$rx" "$tx" "$link" "$speed"
    sep=','
done
printf ']}\n'
