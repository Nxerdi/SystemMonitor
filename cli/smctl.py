#!/usr/bin/env python3
"""System Monitor CLI. Python 3.10+, no third-party packages."""
import argparse
import copy
import json
import os
from pathlib import Path
import sys
import urllib.error
import urllib.parse
import urllib.request

SECRET_FIELDS = {"token", "api_key", "read_key", "worker_key", "control_key", "pair_key"}
SETTINGS_FIELDS = {"cpu_temperature", "gpu_temperature", "cpu_load", "network_load", "vpn_host", "vpn_port", "vpn_enabled", "duplicate_ip_enabled"}
TELEGRAM_FIELDS = {"enabled", "chat_id", "problem_template", "recovery_template", "reminder_template", "token"}


class CliError(Exception):
    def __init__(self, message, code=4):
        super().__init__(message)
        self.code = code


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        raise CliError("API redirect refused; use the final application URL")


def sanitized(value, secrets=()):
    if isinstance(value, dict):
        return {k: "[redacted]" if k.lower() in SECRET_FIELDS else sanitized(v, secrets) for k, v in value.items()}
    if isinstance(value, list):
        return [sanitized(v, secrets) for v in value]
    if isinstance(value, str):
        for secret in secrets:
            if secret:
                value = value.replace(secret, "[redacted]")
    return value


def read_object(path):
    try:
        data = Path(path).read_bytes()
        if len(data) > 1_048_576:
            raise CliError("Input file exceeds 1 MiB", 2)
        value = json.loads(data.decode("utf-8-sig"))
        if not isinstance(value, dict):
            raise CliError("Input must be a JSON object", 2)
        return value
    except (OSError, ValueError) as error:
        raise CliError("Cannot read JSON input: " + type(error).__name__, 2) from None


class Client:
    def __init__(self, url, key, timeout=30):
        parsed = urllib.parse.urlsplit(url)
        if parsed.scheme not in ("http", "https") or not parsed.hostname or parsed.username or parsed.password or parsed.query or parsed.fragment or parsed.path not in ("", "/"):
            raise CliError("Use a base HTTP(S) URL without credentials, path, query or fragment", 2)
        self.url, self.key, self.timeout = url.rstrip("/"), key, timeout

    def request(self, method, path, body=None):
        if not self.key:
            raise CliError("Set SM_API_KEY or configure read_key/control_key; mutations require the control key", 3)
        req = urllib.request.Request(self.url + "/api/v1/" + path, None if body is None else json.dumps(body).encode(), {"Authorization": "Bearer " + self.key, "Content-Type": "application/json"}, method=method)
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
        try:
            with opener.open(req, timeout=self.timeout) as response:
                if response.status == 204:
                    return None
                data = response.read(4_194_305)
                if len(data) > 4_194_304:
                    raise CliError("API response exceeds 4 MiB")
                result = json.loads(data)
        except urllib.error.HTTPError as error:
            try:
                detail = json.loads(error.read(8192)).get("error", "request_failed")
            except (ValueError, AttributeError):
                detail = "request_failed"
            raise CliError("HTTP " + str(error.code) + ": " + str(detail), 3 if error.code in (401, 403) else 4) from None
        except (OSError, ValueError) as error:
            raise CliError("API connection/response failed: " + type(error).__name__) from None
        if isinstance(result, dict) and result.get("ok") is False:
            raise CliError(str(result.get("error") or result.get("message") or "Operation rejected"), 5)
        return result


def parser():
    p = argparse.ArgumentParser(description="System Monitor CLI: JSON data and explicit, authenticated controls")
    p.add_argument("--url", help="Application URL; default SM_URL or config url, then localhost:8080")
    p.add_argument("--config", default=os.environ.get("SM_CLI_CONFIG", str(Path.home() / ".config/systemmonitor/cli.json")))
    p.add_argument("--key-file", help="UTF-8 file containing the API key; never put keys in command arguments")
    p.add_argument("--json", action="store_true", help="Compact JSON on stdout; errors also use JSON")
    p.add_argument("--timeout", type=int, default=30)
    sub = p.add_subparsers(dest="command", required=True)
    for name in ("status", "hosts", "network", "mining", "proxmox", "schema"):
        sub.add_parser(name)
    host = sub.add_parser("host"); host.add_argument("id")
    incidents = sub.add_parser("incidents"); incidents.add_argument("--history", action="store_true"); incidents.add_argument("--ip"); incidents.add_argument("--limit", type=int, default=200)
    for name in ("settings", "telegram"):
        actions = sub.add_parser(name).add_subparsers(dest="action", required=True)
        actions.add_parser("show")
        set_parser = actions.add_parser("set"); set_parser.add_argument("--file"); set_parser.add_argument("--set", action="append", default=[], metavar="FIELD=JSON_VALUE"); mutation_args(set_parser)
    sources = sub.add_parser("sources").add_subparsers(dest="action", required=True)
    sources.add_parser("list")
    for name in ("add", "connection", "rename", "remove"):
        action = sources.add_parser(name)
        if name != "add": action.add_argument("id")
        if name != "remove": action.add_argument("--file", required=True)
        mutation_args(action)
    power = sub.add_parser("power", help="Proxmox guest power operation")
    power.add_argument("id"); power.add_argument("operation", choices=("start", "shutdown", "reboot", "stop")); mutation_args(power)
    gpu = sub.add_parser("gpu").add_subparsers(dest="action", required=True)
    for name in ("state", "apply", "restore", "pair", "save-profile", "delete-profile"):
        action = gpu.add_parser(name); action.add_argument("host")
        if name not in ("state", "pair"): action.add_argument("--gpu", required=True)
        if name == "apply":
            action.add_argument("--file")
            for flag in ("power-watts", "core-offset-mhz", "memory-offset-mhz", "temperature-limit"):
                action.add_argument("--" + flag, type=int)
        if name == "pair": action.add_argument("--pair-key-env", default="SM_GPU_PAIR_KEY")
        if name == "save-profile": action.add_argument("--name", required=True)
        if name == "delete-profile": action.add_argument("--profile", required=True)
        if name != "state": mutation_args(action)
    return p


def mutation_args(p):
    p.add_argument("--yes", action="store_true", help="Authorize this state-changing request without an interactive prompt")
    p.add_argument("--dry-run", action="store_true", help="Show the request without changing state; GPU apply reads current state")


def segment(value):
    return urllib.parse.quote(value, safe="")


def patch_input(args, allowed):
    body = read_object(args.file) if args.file else {}
    for item in args.set:
        key, separator, value = item.partition("=")
        if not separator:
            raise CliError("Use --set field=JSON_VALUE", 2)
        try:
            body[key] = json.loads(value)
        except ValueError:
            body[key] = value
    if not body or set(body) - allowed or any(value is None for value in body.values()):
        raise CliError("Provide non-null fields from: " + ", ".join(sorted(allowed)), 2)
    return body


def mutate(client, args, method, path, body=None):
    if args.dry_run:
        clean = sanitized(body)
        if path.endswith("/pair") and isinstance(clean, dict): clean["key"] = "[redacted]"
        return {"dry_run": True, "method": method, "path": "/api/v1/" + path, "body": clean}
    if not args.yes:
        raise CliError("State-changing operations require --yes; inspect with --dry-run first", 2)
    return client.request(method, path, body)


def execute(args, client):
    simple = {"status": "status", "hosts": "hosts", "network": "network", "mining": "mining", "proxmox": "proxmox", "schema": "openapi.json"}
    if args.command in simple:
        return client.request("GET", simple[args.command])
    if args.command == "host":
        return client.request("GET", "hosts/" + segment(args.id))
    if args.command == "incidents":
        if not 1 <= args.limit <= 2000: raise CliError("limit must be 1..2000", 2)
        query = {"active": str(not args.history).lower(), "limit": args.limit}
        if args.ip: query["ip"] = args.ip
        return client.request("GET", "incidents?" + urllib.parse.urlencode(query))
    if args.command in ("settings", "telegram"):
        path = "control/" + args.command
        return client.request("GET", path) if args.action == "show" else mutate(client, args, "PATCH", path, patch_input(args, SETTINGS_FIELDS if args.command == "settings" else TELEGRAM_FIELDS))
    if args.command == "sources":
        path = "control/sources"
        if args.action == "list": return client.request("GET", path)
        if args.action != "add": path += "/" + segment(args.id)
        if args.action == "remove": return mutate(client, args, "DELETE", path)
        if args.action != "add": path += "/" + args.action
        return mutate(client, args, "POST", path, read_object(args.file))
    if args.command == "power":
        return mutate(client, args, "POST", "control/proxmox/action", {"id": args.id, "action": args.operation, "force_confirmed": args.operation == "stop" and args.yes})
    if args.command == "gpu":
        path = "control/gpu/" + segment(args.host)
        if args.action == "state": return client.request("GET", path)
        if not args.yes and not args.dry_run: raise CliError("GPU mutations require --yes", 2)
        if args.action == "pair":
            key = os.environ.get(args.pair_key_env, "")
            if not key: raise CliError("Set the pairing key environment variable", 2)
            return mutate(client, args, "POST", path + "/pair", {"key": key})
        operation = {"save-profile": "save_profile", "delete-profile": "delete_profile"}.get(args.action, args.action)
        body = {"operation": operation, "gpu_id": args.gpu}
        if args.action == "save-profile": body["name"] = args.name
        if args.action == "delete-profile": body["profile_id"] = args.profile
        if args.action == "apply":
            patch = read_object(args.file) if args.file else {}
            for field in ("power_watts", "core_offset_mhz", "memory_offset_mhz", "temperature_limit"):
                if getattr(args, field) is not None: patch[field] = getattr(args, field)
            allowed = {"power_watts", "core_offset_mhz", "memory_offset_mhz", "temperature_limit", "fan_mode", "fan_percent", "fan_curve", "vf_curve"}
            if not patch or set(patch) - allowed: raise CliError("Supply supported GPU fields or --power-watts", 2)
            state = client.request("GET", path)
            device = next((d for d in state["devices"] if d["id"] == args.gpu), None)
            if device is None: raise CliError("GPU ID not found; use gpu state", 2)
            settings = copy.deepcopy(state.get("active", {}).get(args.gpu) or device["current"])
            for setting, capability in (("power_watts", "power_range"), ("core_offset_mhz", "core_range"), ("memory_offset_mhz", "memory_range")):
                if not device.get(capability): settings[setting] = None
            if not device.get("fan_range"): settings["fan_mode"] = "unavailable"
            settings.update(patch); body["settings"] = settings
        result = mutate(client, args, "POST", path + "/command", body)
        if args.action == "apply" and not args.dry_run and result.get("trial_id"):
            result = client.request("POST", path + "/command", {"operation": "confirm", "gpu_id": args.gpu, "trial_id": result["trial_id"]})
        return result
    raise CliError("Unsupported command", 2)


def main(argv=None):
    args = parser().parse_args(argv)
    secrets = []
    try:
        config = read_object(args.config) if Path(args.config).exists() else {}
        if set(config) - {"url", "read_key", "control_key"} or any(not isinstance(v, str) for v in config.values()): raise CliError("CLI config fields: url, read_key, control_key (strings)", 2)
        control = args.command in ("settings", "telegram", "sources", "power", "gpu")
        key = os.environ.get("SM_API_KEY") or config.get("control_key" if control else "read_key", "")
        if args.key_file:
            try: key = Path(args.key_file).read_text(encoding="utf-8-sig").strip()
            except OSError: raise CliError("Cannot read API key file", 3) from None
        secrets = [str(config.get(k, "")) for k in SECRET_FIELDS] + [key, os.environ.get(getattr(args, "pair_key_env", "SM_GPU_PAIR_KEY"), "")]
        if not 1 <= args.timeout <= 120: raise CliError("timeout must be 1..120 seconds", 2)
        client = Client(args.url or os.environ.get("SM_URL") or config.get("url") or "http://127.0.0.1:8080", key, args.timeout)
        result = {"ok": True, "data": execute(args, client)}
        code = 0
    except CliError as error:
        result, code = {"ok": False, "error": {"code": error.code, "message": str(error)}}, error.code
    except KeyboardInterrupt:
        result, code = {"ok": False, "error": {"code": 130, "message": "Interrupted; check current state before retrying a mutation"}}, 130
    print(json.dumps(sanitized(result, secrets), ensure_ascii=False, indent=None if args.json else 2))
    return code


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"): sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
