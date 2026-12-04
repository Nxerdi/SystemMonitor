"""Проверки SM-server на искусственной файловой системе и loopback."""

import contextlib
import importlib.util
import io
import json
import math
import os
from pathlib import Path
import socket
import stat
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest import mock
import urllib.error
import urllib.request

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SPEC = importlib.util.spec_from_file_location("sm_server", HERE / "sm-server.py")
sm = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(sm)
TOKEN = "test-token"


def fixture(root):
    files = {
        "proc/stat": "cpu  200 0 100 700 0 0 0 0\ncpu0 100 0 50 350 0 0 0 0\n",
        "proc/cpuinfo": "vendor_id : GenuineIntel\nmodel name : Test CPU\ncpu MHz : 2400.0\n",
        "proc/meminfo": "MemTotal: 1048576 kB\nMemAvailable: 524288 kB\n",
        "proc/diskstats": "8 0 sda 1 0 100 0 1 0 200 0 0 300 0\n8 16 sdb 1 0 80 0 1 0 90 0 0 100 0\n259 0 nvme0n1 1 0 50 0 1 0 60 0 0 100 0\n",
        "proc/net/dev": "Inter-| Receive | Transmit\n face |bytes packets errs drop fifo frame compressed multicast|bytes packets errs drop fifo colls carrier compressed\n  lo: 1 0 0 0 0 0 0 0 1 0 0 0 0 0 0 0\neth0: 1000 0 0 0 0 0 0 0 2000 0 0 0 0 0 0 0\n",
        "proc/loadavg": "0.20 0.30 0.40 1/100 123\n",
        "proc/sys/kernel/osrelease": "5.15.0-test\n",
        "etc/os-release": 'PRETTY_NAME="Fixture Linux"\n',
        "sys/block/sda/device/model": "Test HDD\n",
        "sys/block/sda/queue/rotational": "1\n",
        "sys/block/sdb/device/model": "Test SSD\n",
        "sys/block/sdb/queue/rotational": "0\n",
        "sys/block/nvme0n1/device/model": "Test NVMe\n",
        "sys/block/nvme0n1/queue/rotational": "0\n",
        "sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq": "2500000\n",
        "sys/class/net/eth0/speed": "1000\n",
        "sys/class/hwmon/hwmon0/name": "coretemp\n",
        "sys/class/hwmon/hwmon0/temp1_input": "42000\n",
        "sys/class/hwmon/hwmon0/temp1_label": "Package id 0\n",
        "sys/class/hwmon/hwmon1/name": "nct6775\n",
        "sys/class/hwmon/hwmon1/fan1_input": "1200\n",
        "sys/class/hwmon/hwmon1/fan1_label": "Chassis\n",
        "sys/class/hwmon/hwmon2/name": "nvme\n",
        "sys/class/hwmon/hwmon2/temp1_input": "39000\n",
    }
    for name, value in files.items():
        path = Path(root) / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(value, encoding="utf-8")
    (Path(root) / "sys/class/hwmon/hwmon2/device/block/nvme0n1").mkdir(parents=True)


def advance(root):
    (Path(root) / "proc/stat").write_text(
        "cpu  230 0 110 760 0 0 0 0\ncpu0 115 0 55 380 0 0 0 0\n", encoding="utf-8")
    (Path(root) / "proc/diskstats").write_text(
        "8 0 sda 1 0 110 0 1 0 220 0 0 350 0\n8 16 sdb 1 0 90 0 1 0 100 0 0 120 0\n259 0 nvme0n1 1 0 60 0 1 0 70 0 0 120 0\n", encoding="utf-8")
    (Path(root) / "proc/net/dev").write_text(
        "Inter-| Receive | Transmit\n face |bytes packets errs drop fifo frame compressed multicast|bytes packets errs drop fifo colls carrier compressed\n"
        "  lo: 1 0 0 0 0 0 0 0 1 0 0 0 0 0 0 0\n"
        "eth0: 2000 0 0 0 0 0 0 0 4000 0 0 0 0 0 0 0\n", encoding="utf-8")


def config(require_token=True):
    # по умолчанию режим «с ключом»: прежние тесты проверяют 401/429; открытый режим (по умолчанию в самом сервере) — отдельными тестами
    cfg = sm.validate_config({"listen": "127.0.0.1", "port": 8086, "requireToken": require_token,
                              "token": TOKEN, "name": "fixture"})
    return cfg


class TestServer(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        fixture(self.tmp.name)
        self.cfg = config()
        self.sensors = sm.Sensors(self.tmp.name)
        self.store = sm.SnapshotStore(self.cfg, self.sensors, clock=lambda: 1700000000)

    def poll(self):
        advance(self.tmp.name)
        collect = self.sensors.collect
        self.sensors.collect = lambda: collect(elapsed=1.0)
        self.store.poll()

    def serve(self):
        server = sm.LimitedHTTPServer(("127.0.0.1", 0), sm.Handler, self.cfg, self.store)
        server.started = time.monotonic()
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        self.addCleanup(thread.join, 2)
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        return server

    def request(self, server, path, method="GET", token=None):
        req = urllib.request.Request("http://127.0.0.1:%d%s" % (server.server_port, path), method=method)
        if token is not None:
            req.add_header("Authorization", "Bearer " + token)
        try:
            with urllib.request.urlopen(req, timeout=3) as response:
                return response.status, dict(response.headers), response.read()
        except urllib.error.HTTPError as exc:
            return exc.code, dict(exc.headers), exc.read()

    def test_golden_tree_and_values(self):
        self.poll()
        tree = json.loads(self.store.tree_bytes)
        golden = json.loads((HERE / "testdata/golden_tree.json").read_text(encoding="utf-8"))
        self.assertEqual(golden, tree)
        ids = {s["identifier"] for h in tree["hardware"] for s in h["sensors"]}
        self.assertIn("/intelcpu/0/load/0", ids)
        self.assertIn("/ram/data/1", ids)
        self.assertIn("/nvme/0/temperature/0", ids)
        self.assertIn("/ssd/2/load/0", ids)
        self.assertIn("/hdd/1/load/0", ids)
        self.assertIn("/nic/eth0/throughput/0", ids)
        self.assertIn("/lpc/nct6775/0/fan/0", ids)
        for hw in tree["hardware"]:
            self.assertEqual("", hw["parent"])
            self.assertIsNone(hw["meta"])
            for sensor in hw["sensors"]:
                self.assertEqual(hw["identifier"], sensor["parent"])
                self.assertIsInstance(sensor["value"], (int, float, type(None)))

    def test_agent_identifier_parity(self):
        agent_spec = importlib.util.spec_from_file_location("sm_agent", ROOT / "agent/linux/sm-agent.py")
        agent = importlib.util.module_from_spec(agent_spec)
        agent_spec.loader.exec_module(agent)
        self.poll()
        new_tree = json.loads(self.store.tree_bytes)
        expected = {s["identifier"] for hw in new_tree["hardware"] for s in hw["sensors"]}

        class AgentSampler:
            disks = self.sensors.disks

            def snapshot(self):
                return {"cpu": {"cpu": 40.0, "cpu0": 40.0},
                        "disks": {name: (5120.0, 10240.0, 5.0) for name in self.disks},
                        "net": {"eth0": (1000.0, 2000.0, 2000, 4000)}}

        replacements = {"read_text": self.sensors.read, "cpu_info": self.sensors.cpu_info,
                        "core_mhz": lambda i, fallback: self.sensors.integer(
                            "/sys/devices/system/cpu/cpu%d/cpufreq/scaling_cur_freq" % i) / 1000.0,
                        "cpu_temperatures": self.sensors.cpu_temperatures,
                        "disk_temperatures": self.sensors.disk_temperatures,
                        "mount_usage": self.sensors.mount_usage, "link_speed_bits": self.sensors.speed,
                        "fans": self.sensors.fans}
        with contextlib.ExitStack() as stack:
            for name, value in replacements.items():
                stack.enter_context(mock.patch.object(agent, name, value))
            old_tree = agent.build_tree(AgentSampler())
        actual = {s["SensorId"] for hw in old_tree["Children"][0]["Children"]
                  for s in hw["Children"] if "SensorId" in s}
        self.assertEqual(expected, actual)

    def test_nan_becomes_null(self):
        hardware, _ = self.sensors.build_tree({}, {}, {})
        self.assertIsNone(sm.number(math.nan))
        self.assertIsNone(sm.number(math.inf))
        self.assertIsNone(sm.number("bad"))
        self.assertIn(b'"value":null', sm.encoded({"value": sm.number(math.nan)}))
        self.assertTrue(hardware)

    def test_info_and_sysroot(self):
        self.poll()
        server = self.serve()
        status, _, body = self.request(server, "/api/v1/info", token=TOKEN)
        info = json.loads(body)
        self.assertEqual(200, status)
        self.assertEqual("Fixture Linux 5.15.0-test", info["os"])
        self.assertEqual("sm-server-linux", info["server"])
        self.assertEqual(1700000000, info["collected_at"])
        self.assertEqual(["cpu", "memory", "storage", "network", "fans"],
                         [m["id"] for m in info["modules"]])
        self.assertTrue(all(m["status"] == "active" for m in info["modules"]))

    def test_http_codes_and_headers(self):
        server = self.serve()
        self.assertEqual(503, self.request(server, "/api/v1/tree", token=TOKEN)[0])
        self.assertEqual(200, self.request(server, "/health")[0])
        self.assertEqual(b"ok", self.request(server, "/health")[2])
        self.assertEqual(405, self.request(server, "/api/v1/tree", method="POST")[0])
        self.assertEqual(401, self.request(server, "/api/v1/tree")[0])
        self.assertEqual(401, self.request(server, "/api/v1/tree?token=" + TOKEN)[0])
        self.assertEqual(404, self.request(server, "/unknown", token=TOKEN)[0])
        self.poll()
        status, headers, body = self.request(server, "/api/v1/tree", token=TOKEN)
        self.assertEqual(200, status)
        self.assertEqual(1, json.loads(body)["seq"])
        self.assertEqual("no-store", headers["Cache-Control"])
        self.assertEqual("nosniff", headers["X-Content-Type-Options"])
        self.assertEqual("close", headers["Connection"])
        self.assertNotIn("BaseHTTP", headers.get("Server", ""))
        self.assertNotIn("Python", headers.get("Server", ""))
        self.assertEqual(b"", self.request(server, "/api/v1/tree", method="HEAD", token=TOKEN)[2])
        self.assertEqual(b"", self.request(server, "/health", method="HEAD")[2])

    def test_network_filter_and_403(self):
        self.assertTrue(sm.allowed("::ffff:192.168.1.2", self.cfg["networks"]))
        self.assertTrue(sm.allowed("::ffff:127.0.0.1", []))
        self.assertFalse(sm.allowed("8.8.8.8", self.cfg["networks"]))
        server = self.serve()
        handler = sm.Handler.__new__(sm.Handler)
        handler.server, handler.client_address = server, ("8.8.8.8", 1234)
        handler.command, handler.path, handler.headers = "GET", "/api/v1/tree", {"Authorization": "Bearer " + TOKEN}
        handler.wfile = io.BytesIO()
        result = []
        handler.send_response = lambda status: result.append(status)
        handler.send_header = lambda *args: None
        handler.end_headers = lambda: None
        handler.respond()
        self.assertEqual([403], result)

    def test_throttle(self):
        server = self.serve()
        for _ in range(10):
            self.assertEqual(401, self.request(server, "/api/v1/tree", token="wrong")[0])
        status, headers, _ = self.request(server, "/api/v1/tree", token=TOKEN)
        self.assertEqual(429, status)
        self.assertEqual("60", headers["Retry-After"])
        self.assertEqual(200, self.request(server, "/health")[0])
        server.throttle.entries.clear()            # окно прошло
        self.assertEqual(503, self.request(server, "/api/v1/tree", token=TOKEN)[0])

    def test_throttle_limit_and_success(self):
        clock = [0.0]
        throttle = sm.Throttle(clock=lambda: clock[0], limit=4096)
        for i in range(4097):
            throttle.failure(str(i))
        self.assertEqual(4096, len(throttle.entries))
        self.assertNotIn("0", throttle.entries)
        for _ in range(9):
            throttle.failure("same")
        self.assertFalse(throttle.blocked("same"))
        throttle.failure("same")
        self.assertTrue(throttle.blocked("same"))
        clock[0] = 61
        self.assertFalse(throttle.blocked("4096"))

    def test_attempt_is_reserved_before_the_token_is_checked(self):
        throttle = sm.Throttle()
        results = [throttle.try_begin("a") for _ in range(11)]
        self.assertEqual([True] * 10 + [False], results)       # одиннадцатый «параллельный» запрос уже не проходит
        self.assertTrue(throttle.blocked("a"))

    def test_success_releases_only_its_own_attempt(self):
        throttle = sm.Throttle()
        for _ in range(9):
            throttle.failure("nat")                              # сосед по NAT подбирает токен
        self.assertTrue(throttle.try_begin("nat"))             # клиент с верным токеном резервирует попытку…
        throttle.success("nat")                                  # …и снимает её, но девять чужих неудач остались
        self.assertFalse(throttle.blocked("nat"))
        self.assertTrue(throttle.try_begin("nat"))             # десятая неудача — и адрес заблокирован
        self.assertTrue(throttle.blocked("nat"))

    def test_valid_client_never_accumulates_failures(self):
        throttle = sm.Throttle()
        for _ in range(100):
            self.assertTrue(throttle.try_begin("ok"))
            throttle.success("ok")
        self.assertEqual({}, dict(throttle.entries))

    def test_ipv6_addresses_share_a_limit_per_64_prefix(self):
        self.assertEqual(sm.throttle_key("fd00:1:2:3::1"), sm.throttle_key("fd00:1:2:3:ffff::99"))
        self.assertNotEqual(sm.throttle_key("fd00:1:2:3::1"), sm.throttle_key("fd00:1:2:4::1"))
        self.assertEqual("203.0.113.7", sm.throttle_key("203.0.113.7"))
        self.assertEqual("203.0.113.7", sm.throttle_key("::ffff:203.0.113.7"))

    def test_token_with_spaces_or_non_ascii_is_refused(self):
        for token in ("abc def 0123456789", "тоокен-кириллица-1234", "abc\n0123456789"):
            with self.assertRaises(ValueError):
                sm.validate_config({"requireToken": True, "token": token})

    def serve_open(self):
        self.cfg = config(require_token=False)
        self.store = sm.SnapshotStore(self.cfg, self.sensors, clock=lambda: 1700000000)
        return self.serve()

    def test_open_mode_serves_data_without_any_key(self):
        server = self.serve_open()
        self.assertEqual(503, self.request(server, "/api/v1/tree")[0])      # первого опроса ещё не было, но это не 401
        self.poll()
        status, _, body = self.request(server, "/api/v1/tree")
        self.assertEqual(200, status)
        self.assertEqual(1, json.loads(body)["seq"])
        self.assertEqual(200, self.request(server, "/api/v1/info")[0])
        self.assertEqual(404, self.request(server, "/unknown")[0])
        self.assertEqual(405, self.request(server, "/api/v1/tree", method="POST")[0])

    def test_open_mode_ignores_a_wrong_key_and_never_throttles(self):
        server = self.serve_open()
        self.poll()
        for _ in range(30):                                                  # втрое больше лимита неверных ключей
            self.assertEqual(200, self.request(server, "/api/v1/tree", token="wrong")[0])
        self.assertEqual(0, len(server.throttle.entries))

    def test_discover_is_open_in_both_modes_and_reports_the_mode(self):
        for require, expected in ((True, True), (False, False)):
            with self.subTest(require_token=require):
                self.cfg = config(require_token=require)
                self.store = sm.SnapshotStore(self.cfg, self.sensors, clock=lambda: 1700000000)
                server = self.serve()
                status, headers, body = self.request(server, "/api/v1/discover")
                self.assertEqual(200, status)
                self.assertEqual("no-store", headers["Cache-Control"])
                self.assertTrue(headers["Content-Type"].startswith("application/json"))
                self.assertEqual({"protocol": 1, "server": "sm-server-linux", "version": sm.VERSION,
                                  "machine": "fixture", "auth_required": expected}, json.loads(body))
                self.assertEqual(b"", self.request(server, "/api/v1/discover", method="HEAD")[2])
                self.assertEqual(405, self.request(server, "/api/v1/discover", method="POST")[0])
                if require:
                    self.assertEqual(401, self.request(server, "/api/v1/tree")[0])   # данные по-прежнему закрыты

    def test_discover_does_not_leak_data_and_is_not_throttled(self):
        server = self.serve()
        for _ in range(20):
            self.assertEqual(200, self.request(server, "/api/v1/discover", token="wrong")[0])
        self.assertEqual(0, len(server.throttle.entries))

    def test_discover_is_refused_for_addresses_outside_the_networks(self):
        server = self.serve()
        handler = sm.Handler.__new__(sm.Handler)
        handler.server, handler.client_address = server, ("8.8.8.8", 1234)
        handler.command, handler.path, handler.headers = "GET", "/api/v1/discover", {}
        handler.wfile = io.BytesIO()
        result = []
        handler.send_response = lambda status: result.append(status)
        handler.send_header = lambda *args: None
        handler.end_headers = lambda: None
        handler.respond()
        self.assertEqual([403], result)

    def test_needs_key_only_when_switched_on_and_never_for_open_paths(self):
        on, off = {"requireToken": True}, {"requireToken": False}
        for route in ("/api/v1/tree", "/api/v1/info", "/", "/unknown", "/api/v1/discover/"):
            self.assertTrue(sm.needs_key(route, on), route)
            self.assertFalse(sm.needs_key(route, off), route)
        for route in ("/health", "/api/v1/discover"):
            self.assertFalse(sm.needs_key(route, on), route)
            self.assertFalse(sm.needs_key(route, off), route)

    def test_require_token_validation(self):
        self.assertFalse(sm.validate_config({})["requireToken"])               # по умолчанию ключ не нужен
        self.assertEqual("", sm.validate_config({})["token"])
        self.assertFalse(sm.validate_config({"token": "тоокен кириллица"})["requireToken"])   # неиспользуемый токен не проверяется
        for payload in ({"requireToken": True}, {"requireToken": True, "token": "  "},
                        {"requireToken": "yes"}, {"requireToken": 1}, {"token": 5}):
            with self.assertRaises(ValueError, msg=str(payload)):
                sm.validate_config(payload)
        self.assertTrue(sm.validate_config({"requireToken": True, "token": " abc-0123456789 "})["requireToken"])

    def test_show_token_prints_the_key_only_when_it_is_required(self):
        for require, token_visible in ((True, True), (False, False)):
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                sm.show_token(config(require_token=require))
            text = out.getvalue()
            self.assertEqual(token_visible, TOKEN in text, text)
            self.assertEqual(not require, "не требуется" in text, text)

    def test_failed_poll_keeps_cache(self):
        self.poll()
        original = self.store.tree_bytes
        self.store.sensors.collect = lambda: (_ for _ in ()).throw(RuntimeError("сбой"))
        with self.assertRaises(RuntimeError):
            self.store.poll()
        self.assertEqual(original, self.store.tree_bytes)
        self.assertEqual(1, self.store.seq)

    def test_connection_limit(self):
        server = self.serve()
        sockets = []
        try:
            for _ in range(64):
                sock = socket.create_connection(("127.0.0.1", server.server_port), timeout=2)
                sock.sendall(b"GET /health HTTP/1.1\r\nHost: localhost\r\n")
                sockets.append(sock)
            deadline = time.time() + 3
            while server.slots._value and time.time() < deadline:
                time.sleep(0.01)
            self.assertEqual(0, server.slots._value)
            extra = socket.create_connection(("127.0.0.1", server.server_port), timeout=2)
            extra.settimeout(2)
            self.assertEqual(b"", extra.recv(1))
            extra.close()
        finally:
            for sock in sockets:
                sock.close()

    def test_slow_client_is_cut_off_and_slot_returned(self):
        server = self.serve()
        server.CONNECTION_DEADLINE = 0.5
        sock = socket.create_connection(("127.0.0.1", server.server_port), timeout=3)
        sock.sendall(b"GET /health HTTP/1.1\r\n")      # неполный запрос, дальше клиент молчит
        sock.settimeout(4)
        started = time.time()
        self.assertEqual(b"", sock.recv(1))             # сервер закрыл соединение по сроку жизни, а не по таймауту сокета (10 с)
        self.assertLess(time.time() - started, 3)
        sock.close()
        deadline = time.time() + 3
        while server.slots._value < 64 and time.time() < deadline:
            time.sleep(0.01)
        self.assertEqual(64, server.slots._value)
        self.assertEqual({}, server.deadlines)

    def test_normal_request_cancels_deadline_timer(self):
        server = self.serve()
        self.poll()
        self.assertEqual(200, self.request(server, "/health")[0])
        deadline = time.time() + 3
        while server.deadlines and time.time() < deadline:
            time.sleep(0.01)
        self.assertEqual({}, server.deadlines)

    def test_token_whitespace_is_trimmed(self):
        self.assertEqual("abc", sm.validate_config({"token": "  abc \n"})["token"])

    def test_first_poll_waits_for_deltas(self):
        cfg = sm.validate_config({"token": "x", "refreshIntervalMs": 250})
        store = sm.SnapshotStore(cfg, self.sensors, clock=lambda: 1700000000)
        thread = threading.Thread(target=store.run, daemon=True)
        thread.start()
        self.addCleanup(thread.join, 2)
        self.addCleanup(store.stop.set)
        time.sleep(0.05)
        self.assertIsNone(store.tree_bytes)             # до первого опроса tree честно отвечает 503
        deadline = time.time() + 3
        while store.tree_bytes is None and time.time() < deadline:
            time.sleep(0.01)
        self.assertIsNotNone(store.tree_bytes)

    def test_bad_config_exit_2(self):
        path = Path(self.tmp.name) / "server.json"
        for payload in ("{", '{"token":"x","port":0}',
                        '{"token":"x","allowedNetworks":["bad"]}', '{"requireToken":true,"token":""}'):
            path.write_text(payload, encoding="utf-8")
            run = subprocess.run([sys.executable, str(HERE / "sm-server.py"), "--config", str(path), "--show-token"],
                                 capture_output=True, text=True, timeout=5)
            self.assertEqual(2, run.returncode)
            self.assertTrue(run.stderr)

    def test_init(self):
        path = Path(self.tmp.name) / "new/server.json"
        run = subprocess.run([sys.executable, str(HERE / "sm-server.py"), "--config", str(path), "--init"],
                             capture_output=True, text=True, timeout=5)
        self.assertEqual(0, run.returncode)
        first = path.read_bytes()
        created = json.loads(first)
        self.assertIs(False, created["requireToken"])         # ключ по умолчанию не нужен
        self.assertEqual("", created["token"])                # и токен не создаётся
        subprocess.run([sys.executable, str(HERE / "sm-server.py"), "--config", str(path), "--init"],
                       capture_output=True, timeout=5, check=True)
        self.assertEqual(first, path.read_bytes())

    @unittest.skipUnless(os.name == "posix", "права POSIX")
    def test_init_permissions(self):
        path = Path(self.tmp.name) / "new/server.json"
        sm.init_config(str(path))
        self.assertEqual(0o640, stat.S_IMODE(path.stat().st_mode))
        self.assertEqual(0o750, stat.S_IMODE(path.parent.stat().st_mode))


if __name__ == "__main__":
    unittest.main()
