#!/usr/bin/env python3
"""
Агент System Monitor для Linux.

Отдаёт данные о железе по HTTP в том же формате, что Remote Web Server
LibreHardwareMonitor (`GET /data.json`). Благодаря этому Windows-приложение
подхватывает Linux-машину обычной удалённой вкладкой — в нём не нужно менять
ни строчки: разбор дерева, история, графики и тревоги уже умеют этот формат.

Только стандартная библиотека Python 3: на сервер ничего ставить не нужно.
Всё читается из /proc и /sys, права root не требуются (кроме SMART, которого
здесь нет). Значения берутся из дельт между замерами, поэтому агент сам
опрашивает систему раз в секунду в фоне, а HTTP-запрос отдаёт готовый снимок.

Формат, который ждёт парсер (SystemMonitor/Hardware/RemoteLhmSource.cs):
  - узел железа:  {"Text": имя, "HardwareId": "/intelcpu/0", "Children": [...]}
  - узел датчика: {"Text": имя, "SensorId": "...", "Type": "Load", "RawValue": "12.5"}
  - берётся RawValue (Value — только запасной вариант), поэтому число пишем
    в базовых единицах: Throughput — байты/с, Data — ГБ, Load — проценты.

Запуск: python3 sm-agent.py [--port 8085] [--host 0.0.0.0]
"""

import argparse
import json
import os
import socket
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

SECTOR_BYTES = 512
KB = 1024.0
GB = 1024.0 ** 3
POLL_SECONDS = 1.0


def read_text(path, default=""):
    try:
        with open(path, "r") as f:
            return f.read().strip()
    except OSError:
        return default


def read_int(path, default=None):
    raw = read_text(path)
    try:
        return int(raw)
    except ValueError:
        return default


# ---------------------------------------------------------------- CPU

def cpu_info():
    """Модель, производитель и число процессоров из /proc/cpuinfo."""
    model, vendor, mhz = "CPU", "", {}
    index = 0
    for line in read_text("/proc/cpuinfo").splitlines():
        if ":" not in line:
            continue
        key, _, value = line.partition(":")
        key, value = key.strip(), value.strip()
        if key == "model name" and model == "CPU":
            model = value
        elif key == "vendor_id" and not vendor:
            vendor = value
        elif key == "cpu MHz":
            mhz[index] = float(value)
            index += 1
    return model, vendor, mhz


def cpu_hardware_id(vendor):
    # парсер относит к CPU всё, где в идентификаторе есть "cpu"
    if "AMD" in vendor:
        return "/amdcpu/0"
    if "Intel" in vendor:
        return "/intelcpu/0"
    return "/cpu/0"


def read_stat():
    """{'cpu': (busy, total), 'cpu0': (...)} из /proc/stat."""
    out = {}
    for line in read_text("/proc/stat").splitlines():
        if not line.startswith("cpu"):
            continue
        parts = line.split()
        name, values = parts[0], [int(v) for v in parts[1:]]
        if len(values) < 4:
            continue
        idle = values[3] + (values[4] if len(values) > 4 else 0)
        total = sum(values)
        out[name] = (total - idle, total)
    return out


def core_mhz(index, fallback):
    """Частота ядра: cpufreq точнее, чем /proc/cpuinfo на серверных ядрах."""
    khz = read_int("/sys/devices/system/cpu/cpu%d/cpufreq/scaling_cur_freq" % index)
    if khz:
        return khz / 1000.0
    return fallback.get(index)


# ------------------------------------------------------------- hwmon

def hwmon_chips():
    """[(имя чипа, путь)] из /sys/class/hwmon."""
    base = "/sys/class/hwmon"
    if not os.path.isdir(base):
        return []
    chips = []
    for entry in sorted(os.listdir(base)):
        path = os.path.join(base, entry)
        chips.append((read_text(os.path.join(path, "name"), entry), path))
    return chips


def hwmon_readings(path, prefix, divisor):
    """[(подпись, значение)] для temp*/fan*_input одного чипа."""
    out = []
    try:
        files = sorted(f for f in os.listdir(path)
                       if f.startswith(prefix) and f.endswith("_input"))
    except OSError:
        return out
    for name in files:
        raw = read_int(os.path.join(path, name))
        if raw is None:
            continue
        label = read_text(os.path.join(path, name.replace("_input", "_label")))
        out.append((label or name.replace("_input", ""), raw / divisor))
    return out


CPU_CHIPS = ("coretemp", "k10temp", "zenpower", "cpu_thermal", "acpitz")


def cpu_temperatures():
    """Температуры CPU: [(имя датчика, °C)] с именами в стиле LHM."""
    out = []
    for chip, path in hwmon_chips():
        if chip not in CPU_CHIPS:
            continue
        for label, value in hwmon_readings(path, "temp", 1000.0):
            low = label.lower()
            if "package" in low or chip == "acpitz":
                name = "CPU Package"
            elif low.startswith("core "):
                # "Core 0" -> "CPU Core #1": наш разбор ждёт номер после слова Core
                name = "CPU Core #%s" % (int(low.split()[1]) + 1)
            else:
                name = label
            out.append((name, value))
    return out


def fans():
    """Вентиляторы материнской платы: [(чип, подпись, об/мин)]."""
    out = []
    for chip, path in hwmon_chips():
        for label, value in hwmon_readings(path, "fan", 1.0):
            out.append((chip, label, value))
    return out


# ------------------------------------------------------------ diskstats

def block_devices():
    """Реальные диски (без разделов и loop) с их моделью и типом носителя."""
    base = "/sys/block"
    devices = {}
    if not os.path.isdir(base):
        return devices
    for name in sorted(os.listdir(base)):
        if name.startswith(("loop", "ram", "zram", "dm-", "sr")):
            continue
        path = os.path.join(base, name)
        model = read_text(os.path.join(path, "device/model")) or name
        rotational = read_int(os.path.join(path, "queue/rotational"), 1)
        size = read_int(os.path.join(path, "size"), 0) * SECTOR_BYTES
        if name.startswith("nvme"):
            media, hw_id = "NVMe", "/nvme/%s" % len(devices)
        elif rotational == 0:
            media, hw_id = "SSD", "/ssd/%s" % len(devices)
        else:
            media, hw_id = "HDD", "/hdd/%s" % len(devices)
        devices[name] = {"model": model.strip(), "media": media,
                         "id": hw_id, "size": size}
    return devices


def read_diskstats(names):
    """{имя: (прочитано байт, записано байт, мс занятости)} из /proc/diskstats."""
    out = {}
    for line in read_text("/proc/diskstats").splitlines():
        parts = line.split()
        if len(parts) < 13 or parts[2] not in names:
            continue
        # поля: 3 имя, 6 секторов прочитано, 10 секторов записано, 13 мс занятости
        out[parts[2]] = (int(parts[5]) * SECTOR_BYTES,
                         int(parts[9]) * SECTOR_BYTES,
                         int(parts[12]))
    return out


def disk_temperatures(names):
    """{имя блочного устройства: °C} — nvme отдаёт температуру через hwmon."""
    out = {}
    for chip, path in hwmon_chips():
        if chip != "nvme":
            continue
        readings = hwmon_readings(path, "temp", 1000.0)
        if not readings:
            continue
        # у hwmon nvme ссылка device ведёт на контроллер, а внутри лежат
        # пространства имён (nvme0n1) — ищем то, что мы знаем как диск
        device = os.path.join(path, "device")
        try:
            entries = os.listdir(device) + os.listdir(os.path.join(device, "block"))
        except OSError:
            try:
                entries = os.listdir(device)
            except OSError:
                continue
        for entry in entries:
            if entry in names:
                # первый датчик (Composite) — то, что показывают как температуру
                out[entry] = readings[0][1]
                break
    return out


def mount_usage(names):
    """{имя блочного устройства: занято %} по /proc/mounts."""
    out = {}
    for line in read_text("/proc/mounts").splitlines():
        parts = line.split()
        if len(parts) < 2 or not parts[0].startswith("/dev/"):
            continue
        device = os.path.basename(parts[0])
        try:
            st = os.statvfs(parts[1])
        except OSError:
            continue
        if st.f_blocks == 0:
            continue
        used = (st.f_blocks - st.f_bfree) / st.f_blocks * 100.0
        # раздел (sda1, nvme0n1p2) относим к своему диску
        for name in names:
            if device.startswith(name):
                out[name] = max(out.get(name, 0.0), used)
    return out


# -------------------------------------------------------------- network

def read_netdev():
    """{интерфейс: (принято байт, отправлено байт)} из /proc/net/dev."""
    out = {}
    for line in read_text("/proc/net/dev").splitlines()[2:]:
        name, _, rest = line.partition(":")
        name = name.strip()
        if name == "lo" or not rest:
            continue
        parts = rest.split()
        if len(parts) < 9:
            continue
        out[name] = (int(parts[0]), int(parts[8]))
    return out


def link_speed_bits(name):
    mbits = read_int("/sys/class/net/%s/speed" % name)
    if mbits and mbits > 0:
        return mbits * 1_000_000
    return None


# --------------------------------------------------------------- sampler

class Sampler:
    """Считает скорости по дельтам между замерами и держит последний снимок."""

    def __init__(self):
        self._lock = threading.Lock()
        self._snapshot = {"cpu": {}, "disks": {}, "net": {}}
        self._prev_stat = read_stat()
        self._disks = block_devices()
        self._prev_disk = read_diskstats(self._disks)
        self._prev_net = read_netdev()
        self._prev_time = time.monotonic()

    def poll(self):
        now = time.monotonic()
        elapsed = max(now - self._prev_time, 0.001)

        stat = read_stat()
        loads = {}
        for name, (busy, total) in stat.items():
            prev = self._prev_stat.get(name)
            if not prev:
                continue
            d_total = total - prev[1]
            if d_total > 0:
                loads[name] = max(0.0, min(100.0, (busy - prev[0]) / d_total * 100.0))

        disk_stats = read_diskstats(self._disks)
        disk_rates = {}
        for name, (read_bytes, written, io_ms) in disk_stats.items():
            prev = self._prev_disk.get(name)
            if not prev:
                continue
            # io_ticks — миллисекунды, когда очередь была непуста: это и есть
            # «активность диска» в процентах, тот же смысл, что у счётчика Windows
            busy = min(100.0, max(0.0, (io_ms - prev[2]) / (elapsed * 1000.0) * 100.0))
            disk_rates[name] = (max(0.0, (read_bytes - prev[0]) / elapsed),
                                max(0.0, (written - prev[1]) / elapsed),
                                busy)

        net = read_netdev()
        net_rates = {}
        for name, (rx, tx) in net.items():
            prev = self._prev_net.get(name)
            if not prev:
                continue
            net_rates[name] = (max(0.0, (rx - prev[0]) / elapsed),
                               max(0.0, (tx - prev[1]) / elapsed),
                               rx, tx)

        with self._lock:
            self._snapshot = {"cpu": loads, "disks": disk_rates, "net": net_rates}
        self._prev_stat, self._prev_disk, self._prev_net = stat, disk_stats, net
        self._prev_time = now

    def snapshot(self):
        with self._lock:
            return dict(self._snapshot)

    @property
    def disks(self):
        return self._disks

    def run_forever(self):
        while True:
            try:
                self.poll()
            except Exception as ex:                      # агент важнее точности
                print("poll failed: %s" % ex, flush=True)
            time.sleep(POLL_SECONDS)


# ----------------------------------------------------------- JSON-дерево

class Tree:
    """Собирает дерево в формате LHM: id сквозной, узлы двух видов."""

    def __init__(self):
        self._id = 0

    def next_id(self):
        self._id += 1
        return self._id

    def sensor(self, hardware_id, kind, index, name, value, unit):
        return {
            "id": self.next_id(),
            "Text": name,
            "Min": "", "Max": "",
            "Value": "%.1f %s" % (value, unit) if value is not None else "",
            "RawValue": "" if value is None else repr(round(float(value), 3)),
            "SensorId": "%s/%s/%d" % (hardware_id, kind.lower(), index),
            "Type": kind,
            "Children": [],
        }

    def hardware(self, hardware_id, name, sensors):
        return {
            "id": self.next_id(),
            "Text": name,
            "Min": "", "Value": "", "Max": "",
            "HardwareId": hardware_id,
            "Children": sensors,
        }


def build_tree(sampler):
    t = Tree()
    snap = sampler.snapshot()
    hardware = []

    # --- CPU ---
    model, vendor, mhz = cpu_info()
    cpu_id = cpu_hardware_id(vendor)
    sensors, li, ci, ti = [], 0, 0, 0
    total = snap["cpu"].get("cpu")
    if total is not None:
        sensors.append(t.sensor(cpu_id, "Load", li, "CPU Total", total, "%")); li += 1
    core = 0
    while "cpu%d" % core in snap["cpu"]:
        value = snap["cpu"]["cpu%d" % core]
        sensors.append(t.sensor(cpu_id, "Load", li, "CPU Core #%d" % (core + 1), value, "%")); li += 1
        freq = core_mhz(core, mhz)
        if freq:
            sensors.append(t.sensor(cpu_id, "Clock", ci, "CPU Core #%d" % (core + 1), freq, "MHz")); ci += 1
        core += 1
    for name, value in cpu_temperatures():
        sensors.append(t.sensor(cpu_id, "Temperature", ti, name, value, "°C")); ti += 1
    if sensors:
        hardware.append(t.hardware(cpu_id, model, sensors))

    # --- память ---
    meminfo = {}
    for line in read_text("/proc/meminfo").splitlines():
        key, _, value = line.partition(":")
        meminfo[key.strip()] = value.strip()

    def kb(key):
        try:
            return float(meminfo.get(key, "0").split()[0])
        except (ValueError, IndexError):
            return 0.0

    total_kb, available_kb = kb("MemTotal"), kb("MemAvailable")
    if total_kb > 0:
        used_gb = (total_kb - available_kb) / (1024.0 * 1024.0)
        hardware.append(t.hardware("/ram", "Total Memory", [
            t.sensor("/ram", "Load", 0, "Memory", (total_kb - available_kb) / total_kb * 100.0, "%"),
            t.sensor("/ram", "Data", 0, "Memory Used", used_gb, "GB"),
            t.sensor("/ram", "Data", 1, "Memory Available", available_kb / (1024.0 * 1024.0), "GB"),
        ]))

    # --- диски ---
    names = set(sampler.disks)
    temps, usage = disk_temperatures(names), mount_usage(names)
    for name, info in sampler.disks.items():
        hw_id = info["id"]
        sensors, li, ti, thi = [], 0, 0, 0
        if name in temps:
            sensors.append(t.sensor(hw_id, "Temperature", ti, "Temperature", temps[name], "°C")); ti += 1
        if name in usage:
            sensors.append(t.sensor(hw_id, "Load", li, "Used Space", usage[name], "%")); li += 1
        read_rate, write_rate, busy = snap["disks"].get(name, (None, None, None))
        if busy is not None:
            # «Total Activity» — имя, которое ищет наш SnapshotBuilder
            sensors.append(t.sensor(hw_id, "Load", li, "Total Activity", busy, "%")); li += 1
        if read_rate is not None:
            # Throughput бэкенд принимает как байты/с без пересчёта
            sensors.append(t.sensor(hw_id, "Throughput", thi, "Read Rate", read_rate, "B/s")); thi += 1
            sensors.append(t.sensor(hw_id, "Throughput", thi, "Write Rate", write_rate, "B/s")); thi += 1
        if sensors:
            hardware.append(t.hardware(hw_id, info["model"], sensors))

    # --- сеть ---
    for name, (down, up, rx_total, tx_total) in sorted(snap["net"].items()):
        hw_id = "/nic/%s" % name
        sensors = [
            t.sensor(hw_id, "Throughput", 0, "Download Speed", down, "B/s"),
            t.sensor(hw_id, "Throughput", 1, "Upload Speed", up, "B/s"),
            t.sensor(hw_id, "Data", 0, "Data Downloaded", rx_total / GB, "GB"),
            t.sensor(hw_id, "Data", 1, "Data Uploaded", tx_total / GB, "GB"),
        ]
        speed = link_speed_bits(name)
        if speed:
            busiest = max(down, up) * 8.0
            sensors.append(t.sensor(hw_id, "Load", 0, "Network Utilization",
                                    min(100.0, busiest / speed * 100.0), "%"))
        hardware.append(t.hardware(hw_id, name, sensors))

    # --- вентиляторы ---
    by_chip = {}
    for chip, label, value in fans():
        by_chip.setdefault(chip, []).append((label, value))
    for position, (chip, readings) in enumerate(sorted(by_chip.items())):
        hw_id = "/lpc/%s/%d" % (chip, position)
        hardware.append(t.hardware(hw_id, chip, [
            t.sensor(hw_id, "Fan", i, label, value, "RPM")
            for i, (label, value) in enumerate(readings)
        ]))

    machine = {
        "id": t.next_id(),
        "Text": socket.gethostname(),
        "Min": "", "Value": "", "Max": "",
        "ImageURL": "",
        "Children": hardware,
    }
    return {
        "id": 0,
        "Text": "Sensor",
        "Min": "Min", "Value": "Value", "Max": "Max",
        "ImageURL": "",
        "Children": [machine],
    }


# ------------------------------------------------------------------ HTTP

class Handler(BaseHTTPRequestHandler):
    sampler = None

    def do_GET(self):
        if self.path.split("?")[0] not in ("/data.json", "/"):
            self.send_error(404)
            return
        try:
            body = json.dumps(build_tree(self.sampler), ensure_ascii=False).encode("utf-8")
        except Exception as ex:
            self.send_error(500, str(ex))
            return
        self.send_response(200)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass                                   # без шума в journal на каждый опрос


def main():
    parser = argparse.ArgumentParser(description="System Monitor agent for Linux")
    parser.add_argument("--host", default="0.0.0.0")
    parser.add_argument("--port", type=int, default=8085)
    args = parser.parse_args()

    sampler = Sampler()
    threading.Thread(target=sampler.run_forever, daemon=True).start()
    time.sleep(POLL_SECONDS)                   # первый снимок: дельт ещё нет

    Handler.sampler = sampler
    server = ThreadingHTTPServer((args.host, args.port), Handler)
    print("sm-agent on http://%s:%d/data.json" % (args.host, args.port), flush=True)
    server.serve_forever()


if __name__ == "__main__":
    main()
