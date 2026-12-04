#!/usr/bin/env python3
"""Сервер датчиков Linux по протоколу SM v1. Нужна только Python 3.8+."""

import argparse
from collections import OrderedDict, deque
import hashlib
import hmac
from http.server import BaseHTTPRequestHandler, HTTPServer
import ipaddress
import json
import math
import os
import socket
import socketserver
import sys
import threading
import time

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(errors="backslashreplace")
    sys.stderr.reconfigure(errors="backslashreplace")

VERSION = "1.1.0"
DEFAULT_NETWORKS = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16",
                    "169.254.0.0/16", "100.64.0.0/10", "fc00::/7", "fe80::/10"]
SERVER_ID = "sm-server-linux"
DISCOVER_PATH = "/api/v1/discover"
OPEN_PATHS = ("/health", DISCOVER_PATH)
GB = 1024.0 ** 3
CPU_CHIPS = ("coretemp", "k10temp", "zenpower", "cpu_thermal", "acpitz")


def encoded(value):
    return json.dumps(value, ensure_ascii=False, allow_nan=False,
                      separators=(",", ":")).encode("utf-8")


def number(value):
    try:
        result = float(value)
        return result if math.isfinite(result) else None
    except (TypeError, ValueError, OverflowError):
        return None


def defaults():
    return {"listen": "0.0.0.0", "port": 8086, "requireToken": False, "token": "",
            "allowedNetworks": list(DEFAULT_NETWORKS), "refreshIntervalMs": 1000,
            "name": "", "debug": False, "includeVirtualInterfaces": True}


def validate_config(raw):
    if not isinstance(raw, dict):
        raise ValueError("настройки должны быть объектом JSON")
    cfg = defaults()
    cfg.update(raw)
    if not isinstance(cfg["listen"], str):
        raise ValueError("listen должен быть IP-адресом")
    try:
        ipaddress.ip_address(cfg["listen"])
    except ValueError:
        raise ValueError("неверный адрес listen: %s" % cfg["listen"])
    if type(cfg["port"]) is not int or not 1 <= cfg["port"] <= 65535:
        raise ValueError("port должен быть от 1 до 65535")
    if type(cfg["requireToken"]) is not bool:
        raise ValueError("requireToken должен быть логическим")
    if not isinstance(cfg["token"], str):
        raise ValueError("token должен быть строкой")
    # пробелы по краям при ручной правке файла иначе навсегда рассинхронизировали бы токен с клиентом,
    # который свой токен тоже обрезает
    cfg["token"] = cfg["token"].strip()
    # токен проверяется, только если ключ включён: без requireToken он не используется (в файле может остаться старый)
    if cfg["requireToken"]:
        if not cfg["token"]:
            raise ValueError("requireToken включён, а token пуст: задайте токен в server.json")
        # в заголовок HTTP попадают только печатные ASCII-символы: токен с пробелом внутри или кириллицей клиент не отправит
        if not all(0x21 <= ord(ch) <= 0x7E for ch in cfg["token"]):
            raise ValueError("token должен состоять из печатных ASCII-символов без пробелов")
    if not isinstance(cfg["allowedNetworks"], list):
        raise ValueError("allowedNetworks должен быть списком сетей")
    networks = []
    for item in cfg["allowedNetworks"]:
        try:
            if not isinstance(item, str):
                raise ValueError()
            networks.append(ipaddress.ip_network(item, strict=False))
        except ValueError:
            raise ValueError("неверная сеть в allowedNetworks: %r" % item)
    cfg["networks"] = networks
    if type(cfg["refreshIntervalMs"]) is not int:
        raise ValueError("refreshIntervalMs должен быть целым числом")
    cfg["refreshIntervalMs"] = max(250, min(10000, cfg["refreshIntervalMs"]))
    if not isinstance(cfg["name"], str):
        raise ValueError("name должен быть строкой")
    if type(cfg["debug"]) is not bool or type(cfg["includeVirtualInterfaces"]) is not bool:
        raise ValueError("debug и includeVirtualInterfaces должны быть логическими")
    cfg["name"] = cfg["name"].strip() or socket.gethostname()
    return cfg


def load_config(path):
    try:
        with open(path, "r", encoding="utf-8") as stream:
            return validate_config(json.load(stream))
    except (OSError, ValueError, json.JSONDecodeError) as exc:
        raise ValueError("не удалось прочитать настройки %s: %s" % (path, exc))


def init_config(path):
    directory = os.path.dirname(os.path.abspath(path))
    os.makedirs(directory, mode=0o750, exist_ok=True)
    if not os.path.exists(path):
        # ключ по умолчанию не нужен: данные видны адресам из allowedNetworks; включить его можно вручную (requireToken + token)
        cfg = defaults()
        fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o640)
        if os.name == "posix":
            os.fchmod(fd, 0o640)
        with os.fdopen(fd, "w", encoding="utf-8") as stream:
            json.dump(cfg, stream, ensure_ascii=False, indent=2)
            stream.write("\n")
    print("Настройки: %s" % os.path.abspath(path))
    print("Ключ для подключения не нужен. Чтобы потребовать его: requireToken=true и token в этом файле.")


def needs_key(route, cfg):
    """Нужен ли ключ для этого пути: только при requireToken и только вне открытых путей (/health, /api/v1/discover)."""
    return bool(cfg["requireToken"]) and route not in OPEN_PATHS


def client_ip(address):
    ip = ipaddress.ip_address(address.split("%")[0])
    if getattr(ip, "ipv4_mapped", None):
        ip = ip.ipv4_mapped
    return ip


def throttle_key(address):
    """Ключ троттлинга: IPv4 как есть, IPv6 — сеть /64 (хост со своим префиксом иначе менял бы адрес на каждые 9 попыток)."""
    ip = client_ip(address)
    if ip.version == 6:
        return str(ipaddress.IPv6Network((int(ip) >> 64 << 64, 64)))
    return str(ip)


def allowed(address, networks):
    ip = client_ip(address)
    return ip.is_loopback or any(ip in net for net in networks)


class Throttle:
    """Окно неудач; старейшие адреса вытесняются при заполнении памяти."""

    def __init__(self, clock=time.monotonic, limit=10000):
        self.clock, self.limit = clock, limit
        self.entries = OrderedDict()
        self.lock = threading.Lock()

    def blocked(self, key):
        with self.lock:
            times = self.entries.get(key)
            if times is None:
                return False
            self._trim(times)
            if not times:
                del self.entries[key]
                return False
            return len(times) >= 10

    def failure(self, key):
        with self.lock:
            times = self.entries.setdefault(key, deque())
            self._trim(times)
            times.append(self.clock())
            if len(self.entries) > self.limit:
                self.entries.popitem(last=False)

    def try_begin(self, key):
        """False — адрес заблокирован. True — попытка зарезервирована как неудача (так параллельный перебор не выходит за лимит)."""
        with self.lock:
            times = self.entries.get(key)
            if times is None:
                times = self.entries[key] = deque()
            self._trim(times)
            if len(times) >= 10:
                return False
            times.append(self.clock())
            if len(self.entries) > self.limit:
                self.entries.popitem(last=False)
            return True

    def success(self, key):
        """Токен верный: снимается только резерв этой попытки, накопленные чужие неудачи (сосед по NAT) остаются до конца окна."""
        with self.lock:
            times = self.entries.get(key)
            if times:
                times.pop()
            if times is not None and not times:
                del self.entries[key]

    def _trim(self, times):
        cutoff = self.clock() - 60
        while times and times[0] < cutoff:
            times.popleft()


class Sensors:
    """Читает те же источники и имена, что старый sm-agent.py."""

    def __init__(self, sysroot="/", include_virtual=True):
        self.root = os.path.abspath(sysroot)
        self.include_virtual = include_virtual
        self.prev_stat = self.read_stat()
        self.disks = self.block_devices()
        self.prev_disk = self.read_diskstats(self.disks)
        self.prev_net = self.read_netdev()
        self.prev_time = time.monotonic()

    def path(self, path):
        return os.path.join(self.root, path.lstrip("/"))

    def read(self, path, default=""):
        try:
            with open(self.path(path), "r", encoding="utf-8") as stream:
                return stream.read().strip()
        except OSError:
            return default

    def integer(self, path, default=None):
        try:
            return int(self.read(path))
        except ValueError:
            return default

    def cpu_info(self):
        model, vendor, mhz, index = "CPU", "", {}, 0
        for line in self.read("/proc/cpuinfo").splitlines():
            key, sep, value = line.partition(":")
            if not sep:
                continue
            key, value = key.strip(), value.strip()
            if key == "model name" and model == "CPU":
                model = value
            elif key == "vendor_id" and not vendor:
                vendor = value
            elif key == "cpu MHz":
                frequency = number(value)
                if frequency is not None:
                    mhz[index] = frequency
                index += 1
        return model, vendor, mhz

    def read_stat(self):
        out = {}
        for line in self.read("/proc/stat").splitlines():
            if not line.startswith("cpu"):
                continue
            parts = line.split()
            try:
                values = [int(v) for v in parts[1:]]
            except ValueError:
                continue
            if len(values) < 4:
                continue
            idle = values[3] + (values[4] if len(values) > 4 else 0)
            total = sum(values)
            out[parts[0]] = (total - idle, total)
        return out

    def hwmon_chips(self):
        base = self.path("/sys/class/hwmon")
        if not os.path.isdir(base):
            return []
        return [(self.read("/sys/class/hwmon/%s/name" % entry, entry),
                 "/sys/class/hwmon/%s" % entry) for entry in sorted(os.listdir(base))]

    def hwmon_readings(self, path, prefix, divisor):
        try:
            files = sorted(f for f in os.listdir(self.path(path))
                           if f.startswith(prefix) and f.endswith("_input"))
        except OSError:
            return []
        out = []
        for name in files:
            raw = self.integer(path + "/" + name)
            if raw is not None:
                label = self.read(path + "/" + name.replace("_input", "_label"))
                out.append((label or name.replace("_input", ""), raw / divisor))
        return out

    def cpu_temperatures(self):
        out = []
        for chip, path in self.hwmon_chips():
            if chip not in CPU_CHIPS:
                continue
            for label, value in self.hwmon_readings(path, "temp", 1000.0):
                low = label.lower()
                if "package" in low or chip == "acpitz":
                    name = "CPU Package"
                elif low.startswith("core ") and low.split()[1].isdigit():
                    name = "CPU Core #%d" % (int(low.split()[1]) + 1)
                else:
                    name = label
                out.append((name, value))
        return out

    def fans(self):
        out = []
        for chip, path in self.hwmon_chips():
            for label, value in self.hwmon_readings(path, "fan", 1.0):
                out.append((chip, label, value))
        return out

    def block_devices(self):
        base = self.path("/sys/block")
        if not os.path.isdir(base):
            return {}
        devices = {}
        for name in sorted(os.listdir(base)):
            if name.startswith(("loop", "ram", "zram", "dm-", "sr")):
                continue
            path = "/sys/block/" + name
            model = self.read(path + "/device/model") or name
            rotational = self.integer(path + "/queue/rotational", 1)
            kind = "nvme" if name.startswith("nvme") else ("ssd" if rotational == 0 else "hdd")
            devices[name] = {"model": model.strip(), "id": "/%s/%d" % (kind, len(devices))}
        return devices

    def read_diskstats(self, names):
        out = {}
        for line in self.read("/proc/diskstats").splitlines():
            parts = line.split()
            if len(parts) >= 13 and parts[2] in names:
                try:
                    out[parts[2]] = (int(parts[5]) * 512, int(parts[9]) * 512, int(parts[12]))
                except ValueError:
                    continue
        return out

    def disk_temperatures(self, names):
        out = {}
        for chip, path in self.hwmon_chips():
            if chip != "nvme":
                continue
            readings = self.hwmon_readings(path, "temp", 1000.0)
            if not readings:
                continue
            device = self.path(path + "/device")
            try:
                entries = os.listdir(device) + os.listdir(os.path.join(device, "block"))
            except OSError:
                try:
                    entries = os.listdir(device)
                except OSError:
                    continue
            for entry in entries:
                if entry in names:
                    out[entry] = readings[0][1]
                    break
        return out

    def mount_usage(self, names):
        out = {}
        for line in self.read("/proc/mounts").splitlines():
            parts = line.split()
            if len(parts) < 2 or not parts[0].startswith("/dev/"):
                continue
            device = os.path.basename(parts[0])
            try:
                mount = parts[1] if self.root == "/" else self.path(parts[1])
                st = os.statvfs(mount)
            except OSError:
                continue
            if st.f_blocks:
                used = (st.f_blocks - st.f_bfree) / st.f_blocks * 100.0
                for name in names:
                    if device.startswith(name):
                        out[name] = max(out.get(name, 0.0), used)
        return out

    def read_netdev(self):
        out = {}
        for line in self.read("/proc/net/dev").splitlines()[2:]:
            name, sep, rest = line.partition(":")
            name = name.strip()
            if not sep or name == "lo":
                continue
            if not self.include_virtual and name.startswith(("docker", "veth", "br-")):
                continue
            parts = rest.split()
            if len(parts) >= 9:
                try:
                    out[name] = (int(parts[0]), int(parts[8]))
                except ValueError:
                    continue
        return out

    def speed(self, name):
        mbits = self.integer("/sys/class/net/%s/speed" % name)
        return mbits * 1000000 if mbits and mbits > 0 else None

    def collect(self, elapsed=None):
        now = time.monotonic()
        elapsed = max(elapsed if elapsed is not None else now - self.prev_time, 0.001)
        stat = self.read_stat()
        loads = {}
        for name, (busy, total) in stat.items():
            prev = self.prev_stat.get(name)
            if prev and total > prev[1]:
                loads[name] = max(0.0, min(100.0, (busy - prev[0]) / (total - prev[1]) * 100.0))
        disk_stats = self.read_diskstats(self.disks)
        disk_rates = {}
        for name, (read_bytes, written, io_ms) in disk_stats.items():
            prev = self.prev_disk.get(name)
            if prev:
                disk_rates[name] = (max(0.0, (read_bytes - prev[0]) / elapsed),
                                    max(0.0, (written - prev[1]) / elapsed),
                                    min(100.0, max(0.0, (io_ms - prev[2]) / (elapsed * 1000.0) * 100.0)))
        net = self.read_netdev()
        net_rates = {}
        for name, (rx, tx) in net.items():
            prev = self.prev_net.get(name)
            if prev:
                net_rates[name] = (max(0.0, (rx - prev[0]) / elapsed),
                                   max(0.0, (tx - prev[1]) / elapsed), rx, tx)
        self.prev_stat, self.prev_disk, self.prev_net, self.prev_time = stat, disk_stats, net, now
        return self.build_tree(loads, disk_rates, net_rates)

    def build_tree(self, loads, disk_rates, net_rates):
        hardware = []
        modules = []

        def sensor(hw_id, kind, index, name, value):
            return {"identifier": "%s/%s/%d" % (hw_id, kind.lower(), index),
                    "parent": hw_id, "name": name, "type": kind, "value": number(value)}

        def node(hw_id, name, kind, sensors):
            return {"identifier": hw_id, "parent": "", "name": name, "type": kind,
                    "sensors": sensors, "sub_hardware": [], "meta": None}

        def module(key, count, detail=""):
            modules.append({"id": key, "status": "active" if count else "not_applicable",
                            "detail": detail if detail else ("" if count else "данных нет"), "sensors": count})

        model, vendor, mhz = self.cpu_info()
        cpu_id = "/amdcpu/0" if "AMD" in vendor else ("/intelcpu/0" if "Intel" in vendor else "/cpu/0")
        sensors, li, ci, ti = [], 0, 0, 0
        if "cpu" in loads:
            sensors.append(sensor(cpu_id, "Load", li, "CPU Total", loads["cpu"])); li += 1
        core = 0
        while "cpu%d" % core in loads:
            sensors.append(sensor(cpu_id, "Load", li, "CPU Core #%d" % (core + 1), loads["cpu%d" % core])); li += 1
            khz = self.integer("/sys/devices/system/cpu/cpu%d/cpufreq/scaling_cur_freq" % core)
            freq = khz / 1000.0 if khz else mhz.get(core)
            if freq:
                sensors.append(sensor(cpu_id, "Clock", ci, "CPU Core #%d" % (core + 1), freq)); ci += 1
            core += 1
        for name, value in self.cpu_temperatures():
            sensors.append(sensor(cpu_id, "Temperature", ti, name, value)); ti += 1
        if sensors:
            hardware.append(node(cpu_id, model, "cpu", sensors))
        module("cpu", len(sensors))

        meminfo = {}
        for line in self.read("/proc/meminfo").splitlines():
            key, _, value = line.partition(":")
            meminfo[key.strip()] = value.strip()
        def kb(key):
            try:
                return float(meminfo.get(key, "0").split()[0])
            except (ValueError, IndexError):
                return 0.0
        total_kb, available_kb = kb("MemTotal"), kb("MemAvailable")
        count = 0
        if total_kb > 0:
            used = total_kb - available_kb
            sensors = [sensor("/ram", "Load", 0, "Memory", used / total_kb * 100.0),
                       sensor("/ram", "Data", 0, "Memory Used", used / (1024.0 ** 2)),
                       sensor("/ram", "Data", 1, "Memory Available", available_kb / (1024.0 ** 2))]
            hardware.append(node("/ram", "Total Memory", "memory", sensors))
            count = len(sensors)
        module("memory", count)

        names = set(self.disks)
        temps, usage = self.disk_temperatures(names), self.mount_usage(names)
        count = 0
        for name, info in self.disks.items():
            hw_id = info["id"]
            sensors, li, ti, thi = [], 0, 0, 0
            if name in temps:
                sensors.append(sensor(hw_id, "Temperature", ti, "Temperature", temps[name])); ti += 1
            if name in usage:
                sensors.append(sensor(hw_id, "Load", li, "Used Space", usage[name])); li += 1
            read_rate, write_rate, busy = disk_rates.get(name, (None, None, None))
            if busy is not None:
                sensors.append(sensor(hw_id, "Load", li, "Total Activity", busy)); li += 1
            if read_rate is not None:
                sensors.append(sensor(hw_id, "Throughput", thi, "Read Rate", read_rate)); thi += 1
                sensors.append(sensor(hw_id, "Throughput", thi, "Write Rate", write_rate)); thi += 1
            if sensors:
                hardware.append(node(hw_id, info["model"], "storage", sensors))
                count += len(sensors)
        module("storage", count)

        count = 0
        for name, (down, up, rx_total, tx_total) in sorted(net_rates.items()):
            hw_id = "/nic/%s" % name
            sensors = [sensor(hw_id, "Throughput", 0, "Download Speed", down),
                       sensor(hw_id, "Throughput", 1, "Upload Speed", up),
                       sensor(hw_id, "Data", 0, "Data Downloaded", rx_total / GB),
                       sensor(hw_id, "Data", 1, "Data Uploaded", tx_total / GB)]
            speed = self.speed(name)
            if speed:
                sensors.append(sensor(hw_id, "Load", 0, "Network Utilization",
                                      min(100.0, max(down, up) * 8.0 / speed * 100.0)))
            hardware.append(node(hw_id, name, "network", sensors))
            count += len(sensors)
        module("network", count)

        by_chip = {}
        for chip, label, value in self.fans():
            by_chip.setdefault(chip, []).append((label, value))
        count = 0
        for position, (chip, readings) in enumerate(sorted(by_chip.items())):
            hw_id = "/lpc/%s/%d" % (chip, position)
            sensors = [sensor(hw_id, "Fan", i, label, value)
                       for i, (label, value) in enumerate(readings)]
            hardware.append(node(hw_id, chip, "superio", sensors))
            count += len(sensors)
        module("fans", count)
        return hardware, modules


class SnapshotStore:
    def __init__(self, cfg, sensors, clock=time.time):
        self.cfg, self.sensors, self.clock = cfg, sensors, clock
        self.tree_bytes = None
        self.modules = []
        self.collected_at = 0
        self.seq = 0
        self.last_error = ""
        self.lock = threading.Lock()
        self.stop = threading.Event()

    def poll(self):
        hardware, modules = self.sensors.collect()
        collected_at = int(self.clock())
        with self.lock:
            seq = self.seq + 1
        body = encoded({"protocol": 1, "machine": self.cfg["name"],
                        "collected_at": collected_at, "seq": seq, "hardware": hardware})
        with self.lock:
            self.tree_bytes, self.modules = body, modules
            self.collected_at, self.seq = collected_at, seq
            self.last_error = ""

    def run(self):
        # Загрузка CPU и скорости считаются по дельтам: первый опрос сразу после чтения «нулевых» счётчиков
        # дал бы дерево без CPU. Пока ждём, /api/v1/tree честно отвечает 503.
        self.stop.wait(min(1.0, self.cfg["refreshIntervalMs"] / 1000.0))
        while not self.stop.is_set():
            try:
                self.poll()
            except Exception as exc:
                with self.lock:
                    self.last_error = str(exc)
                print("Ошибка опроса датчиков: %s" % exc, file=sys.stderr, flush=True)
            self.stop.wait(self.cfg["refreshIntervalMs"] / 1000.0)


class LimitedHTTPServer(socketserver.ThreadingMixIn, HTTPServer):
    daemon_threads = True
    allow_reuse_address = True
    # Таймаут сокета (10 с) действует на каждое чтение отдельно: клиент, присылающий по байту раз в 9 секунд,
    # держал бы соединение вечно и за минуты занял бы все 64 места. Поэтому у соединения ещё общий срок жизни.
    CONNECTION_DEADLINE = 30.0

    def __init__(self, address, handler, cfg, store):
        self.cfg, self.store = cfg, store
        self.throttle = Throttle()
        self.slots = threading.BoundedSemaphore(64)
        self.deadlines = {}
        self.deadlines_lock = threading.Lock()
        super().__init__(address, handler)

    def get_request(self):
        sock, address = super().get_request()
        if not self.slots.acquire(False):
            sock.close()
            return None, address
        sock.settimeout(10)
        timer = threading.Timer(self.CONNECTION_DEADLINE, self._expire, (sock,))
        timer.daemon = True
        with self.deadlines_lock:
            self.deadlines[sock] = timer
        timer.start()
        return sock, address

    @staticmethod
    def _expire(sock):
        # shutdown из другого потока выводит обработчик из блокирующего чтения
        try:
            sock.shutdown(socket.SHUT_RDWR)
        except OSError:
            pass
        try:
            sock.close()
        except OSError:
            pass

    def process_request(self, request, client_address):
        if request is not None:
            super().process_request(request, client_address)

    def process_request_thread(self, request, client_address):
        try:
            super().process_request_thread(request, client_address)
        finally:
            with self.deadlines_lock:
                timer = self.deadlines.pop(request, None)
            if timer is not None:
                timer.cancel()
            self.slots.release()

    def handle_error(self, request, client_address):
        # Клиент закрыл неполный запрос: для ограничителя соединений это штатно.
        error = sys.exc_info()[1]
        if isinstance(error, (ConnectionError, TimeoutError, OSError)):
            return
        super().handle_error(request, client_address)


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    server_version = ""
    sys_version = ""

    def version_string(self):
        return "sm-server-linux"

    def __getattr__(self, name):
        if name.startswith("do_"):
            return self.respond
        raise AttributeError(name)

    def log_message(self, *args):
        if self.server.cfg["debug"]:
            print("HTTP: %s" % (args[0] % args[1:]), file=sys.stderr)

    def parse_request(self):
        if not super().parse_request():
            return False
        # Тело не требуется; соединение закрываем, не читая его.
        length = self.headers.get("Content-Length")
        if self.headers.get("Transfer-Encoding") or (length is not None and length != "0"):
            self.close_connection = True
            return False
        if len(str(self.headers)) > 8192:
            self.close_connection = True
            return False
        return True

    def do_GET(self):
        self.respond()

    def do_HEAD(self):
        self.respond()

    def do_POST(self):
        self.respond()

    def do_PUT(self):
        self.respond()

    def do_DELETE(self):
        self.respond()

    def do_OPTIONS(self):
        self.respond()

    def do_PATCH(self):
        self.respond()

    def authorize(self, key, headers):
        """None — ключ верный (можно отвечать); иначе код отказа (429 или 401), нужные заголовки дописываются в headers."""
        # попытка резервируется до проверки токена: параллельный перебор не выходит за лимит
        if not self.server.throttle.try_begin(key):
            headers["Retry-After"] = "60"
            return 429
        auth = self.headers.get("Authorization", "")
        candidate = auth[7:].strip() if auth[:7].lower() == "bearer " else ""
        expected = self.server.cfg["token"]
        valid = bool(candidate) and hmac.compare_digest(
            hashlib.sha256(candidate.encode("utf-8")).digest(),
            hashlib.sha256(expected.encode("utf-8")).digest())
        if not valid:
            headers["WWW-Authenticate"] = 'Bearer realm="sm-server"'
            return 401                      # зарезервированная попытка остаётся неудачей
        self.server.throttle.success(key)
        return None

    def respond(self):
        headers = {}
        body = b""
        content_type = "application/json; charset=utf-8"
        key = throttle_key(self.client_address[0])
        route = self.path.split("?", 1)[0]
        if self.command not in ("GET", "HEAD"):
            status = 405
            headers["Allow"] = "GET, HEAD"
        elif not allowed(self.client_address[0], self.server.cfg["networks"]):
            status = 403
        elif route == "/health":
            status, body, content_type = 200, b"ok", "text/plain; charset=utf-8"
        elif route == DISCOVER_PATH:
            # кто это и нужен ли ключ: клиент находит серверы в сети по этому ответу; ни датчиков, ни сведений об ОС здесь нет
            status = 200
            body = encoded({"protocol": 1, "server": SERVER_ID, "version": VERSION,
                            "machine": self.server.cfg["name"], "auth_required": self.server.cfg["requireToken"]})
        else:
            status = self.authorize(key, headers) if needs_key(route, self.server.cfg) else None
            if status is None:
                if route == "/api/v1/tree":
                    with self.server.store.lock:
                        body = self.server.store.tree_bytes
                    if body is None:
                        status = 503
                        body = encoded({"error": "первый опрос датчиков ещё не завершён"})
                    else:
                        status = 200
                elif route == "/api/v1/info":
                    with self.server.store.lock:
                        collected = self.server.store.collected_at
                        modules = list(self.server.store.modules)
                        error = self.server.store.last_error
                    if error:
                        modules = [{"id": key, "status": "failed", "detail": error, "sensors": 0}
                                   for key in ("cpu", "memory", "storage", "network", "fans")]
                    pretty = self.server.store.sensors.read("/etc/os-release")
                    os_name = next((line.split("=", 1)[1].strip().strip('"') for line in pretty.splitlines()
                                    if line.startswith("PRETTY_NAME=")), "Linux")
                    kernel = self.server.store.sensors.read("/proc/sys/kernel/osrelease")
                    if not kernel and self.server.store.sensors.root == "/" and hasattr(os, "uname"):
                        kernel = os.uname().release
                    info = {"protocol": 1, "server": SERVER_ID, "version": VERSION,
                            "machine": self.server.cfg["name"], "os": (os_name + " " + kernel).strip(),
                            "elevated": bool(hasattr(os, "geteuid") and os.geteuid() == 0),
                            "source": "linux", "interval_ms": self.server.cfg["refreshIntervalMs"],
                            "pawnio_driver": False, "uptime_s": int(time.monotonic() - self.server.started),
                            "collected_at": collected, "modules": modules}
                    status, body = 200, encoded(info)
                else:
                    status = 404
        self.send_response(status)
        self.send_header("Cache-Control", "no-store")
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Connection", "close")
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        for key, value in headers.items():
            self.send_header(key, value)
        self.end_headers()
        self.close_connection = True
        if self.command != "HEAD" and body:
            self.wfile.write(body)


def show_token(cfg):
    print("Адрес: %s:%d" % (cfg["listen"], cfg["port"]))
    if cfg["requireToken"]:
        print("Ключ: %s" % cfg["token"])
    else:
        print("Ключ: не требуется (включить: requireToken=true и token в server.json)")


def main(argv=None):
    parser = argparse.ArgumentParser(description="Сервер датчиков Linux по SM v1")
    parser.add_argument("--config", default="/etc/sm-server/server.json")
    parser.add_argument("--init", action="store_true")
    parser.add_argument("--show-token", action="store_true")
    parser.add_argument("--host")
    parser.add_argument("--port", type=int)
    parser.add_argument("--sysroot", default="/")
    parser.add_argument("--version", action="version", version=VERSION)
    args = parser.parse_args(argv)
    try:
        if args.init:
            init_config(args.config)
            return 0
        cfg = load_config(args.config)
        if args.host is not None:
            cfg["listen"] = args.host
        if args.port is not None:
            cfg["port"] = args.port
        cfg = validate_config(cfg)
        if args.show_token:
            show_token(cfg)
            return 0
        sensors = Sensors(args.sysroot, cfg["includeVirtualInterfaces"])
        store = SnapshotStore(cfg, sensors)
        family = socket.AF_INET6 if ":" in cfg["listen"] else socket.AF_INET
        class Server(LimitedHTTPServer):
            address_family = family
        server = Server((cfg["listen"], cfg["port"]), Handler, cfg, store)
        server.started = time.monotonic()
        threading.Thread(target=store.run, daemon=True).start()
        print("SM-server слушает %s:%d" % (cfg["listen"], server.server_address[1]), flush=True)
        try:
            server.serve_forever()
        finally:
            store.stop.set()
            server.server_close()
    except (OSError, ValueError) as exc:
        print("Ошибка настроек или запуска: %s" % exc, file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
