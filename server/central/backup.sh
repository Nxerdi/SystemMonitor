#!/bin/sh
# Consistent SQLite snapshot plus private configuration; run as root.
set -eu
umask 077
install -d -m 700 /var/backups/systemmonitor
stage=$(mktemp -d /var/backups/systemmonitor/staging.XXXXXX)
trap 'rm -rf -- "$stage"' EXIT HUP INT TERM
sqlite3 /var/lib/systemmonitor/incidents.db ".backup '$stage/incidents.db'"
test "$(sqlite3 "$stage/incidents.db" 'PRAGMA integrity_check;')" = ok
set --
if [ -f /etc/systemd/system/systemmonitor-telegram.service ]; then set -- "$@" etc/systemd/system/systemmonitor-telegram.service; fi
tar -czf /var/backups/systemmonitor/latest.tar.gz.tmp -C / "$@" etc/systemmonitor etc/nginx/sm.htpasswd etc/nginx/conf.d/systemmonitor.conf etc/systemd/system/systemmonitor.service etc/systemd/system/systemmonitor-arp.service etc/systemd/system/systemmonitor-arp.timer var/lib/systemmonitor/router_ed25519 var/lib/systemmonitor/auth-keys usr/local/lib/systemmonitor/arp-snapshot.py -C "$stage" incidents.db
mv /var/backups/systemmonitor/latest.tar.gz.tmp /var/backups/systemmonitor/latest.tar.gz
