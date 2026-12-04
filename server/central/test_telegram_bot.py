import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location("telegram_bot", Path(__file__).with_name("telegram-bot.py"))
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class BotTests(unittest.TestCase):
    def bot(self):
        return module.Bot("http://127.0.0.1:8080", "application-key")

    def test_delivery_uses_only_api_text_and_acknowledges_exact_lease(self):
        bot, calls, sent = self.bot(), [], []

        def api(path, body=None):
            calls.append((path, body))
            if path == "config":
                return {"enabled": True, "token": "test-token", "bot_id": "1"}
            if path == "next":
                return {"id": 7, "lease": "lease-7", "chat_id": 123, "text": "API rendered message"}
            return {"ok": True}

        bot.api = api
        bot.telegram = lambda token, method, body: sent.append((token, method, body)) or {"message_id": 42}
        self.assertTrue(bot.deliver_once())
        self.assertEqual("API rendered message", sent[0][2]["text"])
        self.assertEqual(("deliveries/7/result", {"lease": "lease-7", "message_id": 42}), calls[-1])

    def test_rate_limit_is_reported_to_application_without_losing_queue_item(self):
        bot, outcomes = self.bot(), []
        bot.api = lambda path, body=None: {"enabled": True, "token": "test-token", "bot_id": "1"} if path == "config" else {"id": 7, "lease": "l", "chat_id": 123, "text": "text"} if path == "next" else outcomes.append(body)

        def limited(*_):
            raise module.TelegramError(429, 75)

        bot.telegram = limited
        bot.deliver_once()
        self.assertEqual(75, outcomes[0]["retry_seconds"])
        self.assertIsNone(outcomes[0]["message_id"])
        self.assertEqual("Telegram HTTP 429", outcomes[0]["error"])

    def test_unknown_chat_gets_no_reply_and_cursor_is_saved_through_api(self):
        bot, calls, sent = self.bot(), [], []

        def api(path, body=None):
            calls.append((path, body))
            if path == "config":
                return {"enabled": True, "token": "test-token", "offset": 10, "bot_id": "1"}
            return None

        def telegram(token, method, body):
            sent.append(method)
            return [{"update_id": 10, "message": {"chat": {"id": 999}, "text": "/status"}}]

        bot.api, bot.telegram = api, telegram
        bot.poll_once()
        self.assertEqual(["getUpdates"], sent)
        self.assertEqual(("updates", {"bot_id": "1", "offset": 11}), calls[-1])
        self.assertIn(("command", {"chat_id": 999, "text": "/status", "bot_id": "1"}), calls)

    def test_command_reply_is_application_response_and_disable_stops_both_loops(self):
        bot, sent = self.bot(), []
        config = {"enabled": True, "token": "test-token", "offset": 0, "bot_id": "1"}
        bot.api = lambda path, body=None: config if path == "config" else {"chat_id": 123, "text": "answer from application"} if path == "command" else None

        def telegram(token, method, body):
            sent.append((method, body))
            return [{"update_id": 3, "message": {"chat": {"id": 123}, "text": "/hosts"}}] if method == "getUpdates" else {"message_id": 1}

        bot.telegram = telegram
        bot.poll_once()
        self.assertEqual("answer from application", sent[-1][1]["text"])
        config["enabled"] = False
        sent.clear()
        self.assertFalse(bot.poll_once())
        self.assertFalse(bot.deliver_once())
        self.assertEqual([], sent)

    def test_remote_cleartext_api_is_rejected(self):
        with self.assertRaises(ValueError):
            module.Bot("http://example.org", "key")


if __name__ == "__main__":
    unittest.main()
