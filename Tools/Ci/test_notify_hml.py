import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import notify_hml
import publish_hml


class HmlNotifications(unittest.TestCase):
    def test_only_new_verified_builds_set_output(self):
        sha = "a" * 40
        with tempfile.TemporaryDirectory() as tmp:
            output = Path(tmp) / "output"
            publish_hml.announce_build(output, sha, sha)
            self.assertFalse(output.exists())
            publish_hml.announce_build(output, sha, "b" * 40)
            self.assertEqual(output.read_text(encoding="utf-8-sig"), f"previous_sha={sha}\nnew_build=true\n")

    def test_previous_manifest_allows_only_commit_hashes(self):
        with patch.object(publish_hml, "fetch_json") as fetch:
            for value in ("a" * 40, "bad\nnew_build=true", None):
                fetch.return_value = {"body": "<!-- sb6-update:" + json.dumps({"sourceCommit": value}) + " -->"}
                self.assertEqual(publish_hml.previous_build("dummy/"), value if value == "a" * 40 else "")

    @patch("notify_hml.subprocess.check_output")
    def test_short_english_comparison(self, api):
        api.return_value = ("Assets/Scripts/BattleMode/COM/Brain.cs\nAssets/Scripts/BattleMode/Rules.cs\n"
                            "Assets/Scripts/Mobile/Pad.cs\nAssets/Scripts/Netcode/Sync.cs\n"
                            "Tools/Ci/@everyone.py\nDocs/private.txt\n")
        content = notify_hml.message("owner/project", "b" * 40, "a" * 40)
        self.assertIn("compare/" + "a" * 40 + "..." + "b" * 40, content)
        self.assertEqual(content.splitlines()[1], "Changes in Battle Mode AI, Mobile controls, Online multiplayer + more")
        self.assertNotIn("@", content)
        self.assertLess(len(content), 250)

    @patch("notify_hml.subprocess.check_output", side_effect=subprocess.TimeoutExpired("gh", 15))
    def test_unavailable_comparison_keeps_the_build_link(self, api):
        self.assertIn("/commit/" + "a" * 40, notify_hml.message("owner/project", "a" * 40, ""))

    @patch("notify_hml.http.client.HTTPSConnection")
    def test_webhook_is_bounded_and_does_not_follow_redirects_or_ping(self, connect):
        client = connect.return_value
        client.getresponse.return_value.status = 200
        url = "https://discord.com/api/webhooks/123/example"
        notify_hml.send(url, "test")
        payload = json.loads(client.request.call_args.args[2])
        self.assertEqual(payload["allowed_mentions"], {"parse": []})
        self.assertNotIn(url, str(payload))
        client.getresponse.return_value.status = 302
        with self.assertRaises(RuntimeError):
            notify_hml.send(url, "test")
        with self.assertRaises(ValueError):
            notify_hml.send(url.replace("discord.com", "example.org"), "test")
        self.assertEqual(client.request.call_count, 2)
