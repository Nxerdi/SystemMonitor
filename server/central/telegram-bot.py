#!/usr/bin/env python3
"""Telegram transport. Monitoring data, replies, queue and cursor come only from API v1."""
import json
import os
import signal
import threading
import urllib.error
import urllib.parse
import urllib.request


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        raise RuntimeError("Redirect refused")


class TelegramError(Exception):
    def __init__(self, code, retry=30):
        super().__init__("Telegram HTTP " + str(code))
        self.code, self.retry = code, max(5, min(3600, retry))


def request_json(url, body=None, headers=None, timeout=12):
    payload = None if body is None else json.dumps(body).encode("utf-8")
    request = urllib.request.Request(url, payload, {"Content-Type": "application/json", **(headers or {})})
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    with opener.open(request, timeout=timeout) as response:
        if response.status == 204:
            return None
        data = response.read(2_000_001)
        if len(data) > 2_000_000:
            raise RuntimeError("Response too large")
        return json.loads(data)


class Bot:
    def __init__(self, url, key):
        parsed = urllib.parse.urlsplit(url)
        if parsed.scheme != "https" and not (parsed.scheme == "http" and parsed.hostname in ("127.0.0.1", "localhost", "::1")):
            raise ValueError("Use HTTPS or loopback HTTP for the application API")
        if parsed.username or parsed.password or parsed.query or parsed.fragment:
            raise ValueError("Invalid API URL")
        self.url, self.key = url.rstrip("/"), key

    def api(self, path, body=None):
        try:
            return request_json(self.url + "/api/v1/telegram/" + path, body, {"Authorization": "Bearer " + self.key})
        except urllib.error.HTTPError as error:
            raise RuntimeError("Application API HTTP " + str(error.code)) from None

    def telegram(self, token, method, body):
        try:
            result = request_json("https://api.telegram.org/bot" + token + "/" + method, body, timeout=35)
        except urllib.error.HTTPError as error:
            try:
                result = json.loads(error.read(8192))
            except (ValueError, OSError):
                result = {}
            raise TelegramError(error.code, result.get("parameters", {}).get("retry_after", 30)) from None
        if not result.get("ok"):
            raise TelegramError(result.get("error_code", 502), result.get("parameters", {}).get("retry_after", 30))
        return result["result"]

    def deliver_once(self):
        config = self.api("config")
        if not config["enabled"] or not config["token"]:
            return False
        delivery = self.api("next", {"bot_id": config["bot_id"]})
        if delivery is None:
            return False
        outcome = {"lease": delivery["lease"], "message_id": None}
        try:
            sent = self.telegram(config["token"], "sendMessage", {"chat_id": delivery["chat_id"], "text": delivery["text"], "disable_web_page_preview": True})
            outcome["message_id"] = sent["message_id"]
        except TelegramError as error:
            outcome.update(error=str(error), retry_seconds=error.retry)
        except (OSError, ValueError, RuntimeError):
            outcome.update(error="Telegram transport error", retry_seconds=min(900, 15 * (1 << min(6, delivery.get("attempts", 0)))))
        self.api("deliveries/" + str(delivery["id"]) + "/result", outcome)
        return True

    def poll_once(self):
        config = self.api("config")
        if not config["enabled"] or not config["token"]:
            return False
        updates = self.telegram(config["token"], "getUpdates", {"offset": config["offset"], "timeout": 20, "limit": 20, "allowed_updates": ["message"]})
        for update in updates:
            message = update.get("message", {})
            chat_id = message.get("chat", {}).get("id")
            text = message.get("text")
            if isinstance(chat_id, int) and isinstance(text, str) and len(text) <= 512:
                reply = self.api("command", {"chat_id": chat_id, "text": text, "bot_id": config["bot_id"]})
                if reply is not None:
                    self.telegram(config["token"], "sendMessage", {**reply, "disable_web_page_preview": True})
            self.api("updates", {"bot_id": config["bot_id"], "offset": update["update_id"] + 1})
        return True


def main():
    path = os.environ.get("SM_TELEGRAM_CLIENT", "/etc/systemmonitor/telegram-bot-client.json")
    with open(path, encoding="utf-8") as stream:
        config = json.load(stream)
    bot = Bot(config["application_url"], config["api_key"])
    stop = threading.Event()
    for sig in (signal.SIGTERM, signal.SIGINT):
        signal.signal(sig, lambda *_: stop.set())

    def run(action, interval):
        while not stop.is_set():
            delay = interval
            try:
                action()
            except TelegramError as error:
                delay = error.retry
                print(str(error), flush=True)
            except Exception:
                # Exception messages can contain Telegram token URLs or HTTP credentials.
                print("Telegram worker: request failed; retrying", flush=True)
                delay = 5
            stop.wait(delay)

    sender = threading.Thread(target=run, args=(bot.deliver_once, 2), daemon=True)
    sender.start()
    run(bot.poll_once, 1)
    sender.join(timeout=40)


if __name__ == "__main__":
    main()
