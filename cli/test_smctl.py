import contextlib
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import smctl


class FakeClient:
    def __init__(self): self.calls = []
    def request(self, method, path, body=None):
        self.calls.append((method, path, body))
        if method == "GET" and path.startswith("control/gpu/"):
            return {"devices": [{"id": "GPU-A", "power_range": {"min": 100, "max": 200}, "core_range": None, "memory_range": None, "fan_range": None, "current": {"power_watts": 150, "core_offset_mhz": 0, "memory_offset_mhz": 0, "fan_mode": "auto", "temperature_limit": 79}}], "active": {}}
        if body and body.get("operation") == "apply": return {"ok": True, "trial_id": "trial-a"}
        return {"ok": True, "trial_id": None}


class CliTests(unittest.TestCase):
    def args(self, *argv): return smctl.parser().parse_args(argv)

    def test_read_routes_and_quoted_identifiers(self):
        client = FakeClient()
        smctl.execute(self.args("host", "a/b ?"), client)
        self.assertEqual(("GET", "hosts/a%2Fb%20%3F", None), client.calls[-1])
        smctl.execute(self.args("incidents", "--history", "--limit", "2", "--ip", "10.0.0.1"), client)
        self.assertIn("active=false", client.calls[-1][1])

    def test_mutations_require_explicit_yes_before_request(self):
        client = FakeClient()
        for argv in (("settings", "set", "--set", "cpu_temperature=80"), ("power", "qemu/100", "stop"), ("gpu", "restore", "remote-1", "--gpu", "GPU-A")):
            with self.assertRaises(smctl.CliError): smctl.execute(self.args(*argv), client)
        self.assertEqual([], client.calls)

    def test_dry_run_never_writes_and_unknown_settings_are_rejected(self):
        client = FakeClient()
        plan = smctl.execute(self.args("settings", "set", "--set", "cpu_temperature=81", "--dry-run"), client)
        self.assertEqual({"cpu_temperature": 81}, plan["body"])
        self.assertEqual([], client.calls)
        with self.assertRaises(smctl.CliError): smctl.execute(self.args("settings", "set", "--set", "typo=1", "--yes"), client)
        self.assertEqual([], client.calls)

    def test_gpu_power_patch_preserves_current_values_and_confirms_exact_trial(self):
        client = FakeClient()
        smctl.execute(self.args("gpu", "apply", "remote-1", "--gpu", "GPU-A", "--power-watts", "120", "--yes"), client)
        apply = client.calls[1][2]
        self.assertEqual(120, apply["settings"]["power_watts"])
        self.assertIsNone(apply["settings"]["core_offset_mhz"])
        self.assertEqual("unavailable", apply["settings"]["fan_mode"])
        self.assertEqual("trial-a", client.calls[2][2]["trial_id"])

    def test_gpu_dry_run_reads_only_and_redacts_pair_key(self):
        client = FakeClient()
        plan = smctl.execute(self.args("gpu", "apply", "remote-1", "--gpu", "GPU-A", "--power-watts", "120", "--dry-run"), client)
        self.assertTrue(plan["dry_run"])
        self.assertEqual(["GET"], [c[0] for c in client.calls])
        with patch.dict(os.environ, {"SM_GPU_PAIR_KEY": "private-pair-key"}):
            plan = smctl.execute(self.args("gpu", "pair", "remote-1", "--dry-run"), client)
        self.assertEqual("[redacted]", plan["body"]["key"])

    def test_no_credentials_in_urls_and_output(self):
        for url in ("http://user:password@localhost", "file:///tmp/data", "http://localhost?key=secret"):
            with self.assertRaises(smctl.CliError): smctl.Client(url, "secret")
        self.assertEqual({"token": "[redacted]", "error": "[redacted]"}, smctl.sanitized({"token": "secret", "error": "secret"}, ["secret"]))

    def test_config_selects_scoped_key_and_json_stdout(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)/"cli.json"
            path.write_text(json.dumps({"url": "http://localhost:8080", "read_key": "read-secret", "control_key": "control-secret"}))
            for argv, expected in ((["status"], "read-secret"), (["settings", "show"], "control-secret")):
                stream = io.StringIO()
                with patch.dict(os.environ, {"SM_API_KEY": ""}), patch.object(smctl.Client, "request", return_value={"value": 1}) as request, contextlib.redirect_stdout(stream), patch.object(smctl.Client, "__init__", return_value=None) as init:
                    self.assertEqual(0, smctl.main(["--config", str(path), "--json", *argv]))
                    self.assertEqual(expected, init.call_args.args[1])
                self.assertTrue(json.loads(stream.getvalue())["ok"])

    def test_error_is_machine_readable_and_nonzero(self):
        stream = io.StringIO()
        with contextlib.redirect_stdout(stream), patch.object(smctl.Client, "request", side_effect=smctl.CliError("denied", 3)):
            code = smctl.main(["--json", "status"])
        self.assertEqual(3, code)
        self.assertEqual("denied", json.loads(stream.getvalue())["error"]["message"])


if __name__ == "__main__": unittest.main()
