#!/usr/bin/env python3
"""Собирает Linux-пакеты System Monitor: архив .tar.gz (с install.sh) и .deb — только стандартной библиотекой Python,
поэтому работает и на Windows-машине разработчика (без WSL/dpkg).

  python installer/linux/build_packages.py --publish publish-linux --web src/SystemMonitor/wwwroot --version 2.2.0 --out dist

Права и владельцы в пакетах задаются здесь явно (root:root, 0755 у исполняемых, 0644 у остальных), а не берутся из
файловой системы Windows. Все текстовые файлы приводятся к LF.
"""
import argparse
import gzip
import hashlib
import io
import os
import struct
import sys
import tarfile
import time

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")

HERE = os.path.dirname(os.path.abspath(__file__))
ICON_ICO = os.path.join(HERE, "..", "..", "src", "SystemMonitor", "app.ico")
TEXT_EXT = {".sh", ".desktop", ".service", ".txt", ".md", ".html", ".js", ".css", ".json", ".svg", ".map"}


def read_text_lf(path):
    with open(path, "rb") as f:
        data = f.read()
    return data.replace(b"\r\n", b"\n")


def icon_png():
    """Самый большой кадр app.ico (256×256 PNG)."""
    with open(ICON_ICO, "rb") as f:
        d = f.read()
    count = struct.unpack("<H", d[4:6])[0]
    best = None
    for i in range(count):
        w, h, _, _, _, _, size, off = struct.unpack("<BBBBHHII", d[6 + 16 * i:22 + 16 * i])
        if d[off:off + 4] == b"\x89PNG" and (best is None or (w or 256) > best[0]):
            best = (w or 256, d[off:off + size])
    if best is None:
        raise SystemExit("в app.ico нет PNG-кадра")
    return best[1]


def walk_files(root):
    for base, _, files in os.walk(root):
        for name in sorted(files):
            full = os.path.join(base, name)
            yield full, os.path.relpath(full, root).replace(os.sep, "/")


def tarinfo(name, mode, size=0, kind=tarfile.REGTYPE, linkname="", mtime=None):
    ti = tarfile.TarInfo(name)
    ti.mode, ti.size, ti.type, ti.linkname = mode, size, kind, linkname
    ti.uid = ti.gid = 0
    ti.uname = ti.gname = "root"
    ti.mtime = mtime if mtime is not None else int(time.time())
    return ti


class Payload:
    """Набор файлов пакета: путь внутри → (байты, режим) либо символическая ссылка."""

    def __init__(self):
        self.files = {}     # path -> (bytes, mode)
        self.links = {}     # path -> target

    def add(self, path, data, mode=0o644):
        self.files[path] = (data, mode)

    def add_tree(self, src_root, dest_prefix):
        for full, rel in walk_files(src_root):
            ext = os.path.splitext(rel)[1].lower()
            data = read_text_lf(full) if ext in TEXT_EXT else open(full, "rb").read()
            self.add(f"{dest_prefix}/{rel}", data, 0o644)

    def dirs(self, prefix=""):
        out = set()
        for path in list(self.files) + list(self.links):
            parts = path.split("/")[:-1]
            for i in range(1, len(parts) + 1):
                out.add("/".join(parts[:i]))
        return sorted(out)

    def write_tar(self, fileobj, top="", gz=True, mtime=None):
        mtime = mtime if mtime is not None else int(time.time())
        raw = gzip.GzipFile(fileobj=fileobj, mode="wb", mtime=mtime) if gz else fileobj
        with tarfile.open(fileobj=raw, mode="w", format=tarfile.GNU_FORMAT) as tar:
            prefix = (top + "/") if top else ""
            if top:
                tar.addfile(tarinfo(top, 0o755, kind=tarfile.DIRTYPE, mtime=mtime))
            for d in self.dirs():
                tar.addfile(tarinfo(prefix + d, 0o755, kind=tarfile.DIRTYPE, mtime=mtime))
            for path, (data, mode) in sorted(self.files.items()):
                tar.addfile(tarinfo(prefix + path, mode, len(data), mtime=mtime), io.BytesIO(data))
            for path, target in sorted(self.links.items()):
                tar.addfile(tarinfo(prefix + path, 0o777, kind=tarfile.SYMTYPE, linkname=target, mtime=mtime))
        if gz:
            raw.close()


def ar_member(name, data, mtime):
    header = f"{name:<16}{mtime:<12}{0:<6}{0:<6}{'100644':<8}{len(data):<10}`\n".encode()
    assert len(header) == 60, header
    return header + data + (b"\n" if len(data) % 2 else b"")


def build(args):
    version = args.version
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    binary = os.path.join(args.publish, "systemmonitor")
    if not os.path.isfile(binary):
        raise SystemExit(f"нет {binary}: сначала dotnet publish -r linux-x64")
    if not os.path.isfile(os.path.join(args.web, "index.html")):
        raise SystemExit(f"нет {args.web}/index.html: сначала сборка фронтенда")
    mtime = int(time.time())
    exe = open(binary, "rb").read()
    png = icon_png()
    readme = read_text_lf(os.path.join(HERE, "README.txt"))
    desktop = read_text_lf(os.path.join(HERE, "systemmonitor.desktop"))
    unit = read_text_lf(os.path.join(HERE, "systemmonitor.service"))
    installer = read_text_lf(os.path.join(HERE, "install.sh"))

    # ---------- архив ----------
    tar_name = f"systemmonitor-{version}-linux-x64"
    arc = Payload()
    arc.add("systemmonitor", exe, 0o755)
    arc.add_tree(args.web, "wwwroot")
    arc.add("install.sh", installer, 0o755)
    arc.add("systemmonitor.desktop", desktop)
    arc.add("systemmonitor.service", unit)
    arc.add("systemmonitor.png", png)
    arc.add("README.txt", readme)
    root = os.path.abspath(os.path.join(HERE, "..", ".."))
    for name in ("LICENSE", "THIRD-PARTY-NOTICES.md"):
        arc.add(name, read_text_lf(os.path.join(root, name)))
    arc.add_tree(os.path.join(root, "LICENSES"), "LICENSES")
    arc.add("cli/smctl.py", read_text_lf(os.path.join(root, "cli", "smctl.py")), 0o755)
    arc.add("cli/README.md", read_text_lf(os.path.join(root, "docs", "CLI.md")))
    tar_path = os.path.join(out, tar_name + ".tar.gz")
    with open(tar_path, "wb") as f:
        arc.write_tar(f, top=tar_name, mtime=mtime)

    # ---------- .deb ----------
    data = Payload()
    data.add("opt/systemmonitor/systemmonitor", exe, 0o755)
    data.add_tree(args.web, "opt/systemmonitor/wwwroot")
    data.add("opt/systemmonitor/README.txt", readme)
    for name in ("LICENSE", "THIRD-PARTY-NOTICES.md"):
        data.add("opt/systemmonitor/" + name, read_text_lf(os.path.join(root, name)))
    data.add_tree(os.path.join(root, "LICENSES"), "opt/systemmonitor/LICENSES")
    data.add("opt/systemmonitor/cli/smctl.py", read_text_lf(os.path.join(root, "cli", "smctl.py")), 0o755)
    data.links["usr/bin/smctl"] = "/opt/systemmonitor/cli/smctl.py"
    data.links["usr/bin/systemmonitor"] = "/opt/systemmonitor/systemmonitor"
    data.add("usr/share/applications/systemmonitor.desktop", desktop)
    data.add("usr/share/icons/hicolor/256x256/apps/systemmonitor.png", png)
    data.add("usr/lib/systemd/user/systemmonitor.service", unit)

    installed_kb = sum(len(b) for b, _ in data.files.values()) // 1024 + 1
    md5 = "".join(f"{hashlib.md5(b).hexdigest()}  {p}\n" for p, (b, _) in sorted(data.files.items())).encode()
    control = (
        "Package: systemmonitor\n"
        f"Version: {version}\n"
        "Section: utils\n"
        "Priority: optional\n"
        "Architecture: amd64\n"
        f"Installed-Size: {installed_kb}\n"
        "Maintainer: nxerdi <nxerdi@gmail.com>\n"
        "Depends: libc6 (>= 2.31), libgcc-s1, libstdc++6, zlib1g, python3\n"
        "Recommends: smartmontools, xdg-utils, chromium | chromium-browser | google-chrome-stable | firefox\n"
        "Suggests: lm-sensors, pulseaudio-utils | pipewire-bin\n"
        "Homepage: https://github.com/nxerdi\n"
        "Description: System Monitor - sensors and system load monitor\n"
        " Processor, GPU (NVIDIA, AMD, Intel), memory, disks, network, fans and temperatures with history graphs,\n"
        " alerts and tabs for remote computers. Self-contained: .NET is not required. The window opens in the\n"
        " browser (application mode); the app keeps running in the background after the window is closed.\n"
    ).encode()
    postinst = (
        b"#!/bin/sh\nset -e\n"
        b"if command -v update-desktop-database >/dev/null 2>&1; then update-desktop-database -q /usr/share/applications || true; fi\n"
        b"if command -v gtk-update-icon-cache >/dev/null 2>&1; then gtk-update-icon-cache -q -t /usr/share/icons/hicolor || true; fi\n"
        b"exit 0\n"
    )
    prerm = (
        b"#!/bin/sh\nset -e\n"
        b"# a running copy holds the files: ask it to stop (if there is one)\n"
        b"if [ -x /opt/systemmonitor/systemmonitor ]; then /opt/systemmonitor/systemmonitor --stop >/dev/null 2>&1 || true; fi\n"
        b"exit 0\n"
    )
    postrm = postinst
    ctl = Payload()
    ctl.add("control", control)
    ctl.add("md5sums", md5)
    ctl.add("postinst", postinst, 0o755)
    ctl.add("prerm", prerm, 0o755)
    ctl.add("postrm", postrm, 0o755)

    def tar_bytes(payload, top_dot=True):
        buf = io.BytesIO()
        # в .deb пути принято писать с «./» в начале
        wrapped = Payload()
        for p, v in payload.files.items():
            wrapped.files["./" + p] = v
        for p, t in payload.links.items():
            wrapped.links["./" + p] = t
        with tarfile.open(fileobj=buf, mode="w", format=tarfile.GNU_FORMAT) as tar:
            tar.addfile(tarinfo("./", 0o755, kind=tarfile.DIRTYPE, mtime=mtime))
            dirs = set()
            for p in list(wrapped.files) + list(wrapped.links):
                parts = p.split("/")[1:-1]
                for i in range(1, len(parts) + 1):
                    dirs.add("./" + "/".join(parts[:i]))
            for d in sorted(dirs):
                tar.addfile(tarinfo(d + "/", 0o755, kind=tarfile.DIRTYPE, mtime=mtime))
            for p, (b, m) in sorted(wrapped.files.items()):
                tar.addfile(tarinfo(p, m, len(b), mtime=mtime), io.BytesIO(b))
            for p, t in sorted(wrapped.links.items()):
                tar.addfile(tarinfo(p, 0o777, kind=tarfile.SYMTYPE, linkname=t, mtime=mtime))
        return gzip.compress(buf.getvalue(), mtime=mtime)

    deb_path = os.path.join(out, f"systemmonitor_{version}_amd64.deb")
    with open(deb_path, "wb") as f:
        f.write(b"!<arch>\n")
        f.write(ar_member("debian-binary", b"2.0\n", mtime))
        f.write(ar_member("control.tar.gz", tar_bytes(ctl), mtime))
        f.write(ar_member("data.tar.gz", tar_bytes(data), mtime))

    sums = []
    for path in (tar_path, deb_path):
        h = hashlib.sha256(open(path, "rb").read()).hexdigest()
        sums.append(f"{h}  {os.path.basename(path)}")
        print(f"{os.path.basename(path)}  {os.path.getsize(path):,} байт  sha256 {h}")
    with open(os.path.join(out, f"systemmonitor-{version}-linux.sha256"), "w", encoding="utf-8") as f:
        f.write("\n".join(sums) + "\n")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--publish", required=True, help="каталог с опубликованным бинарником systemmonitor")
    ap.add_argument("--web", required=True, help="каталог собранного фронтенда (wwwroot)")
    ap.add_argument("--version", required=True)
    ap.add_argument("--out", default="dist")
    build(ap.parse_args())
