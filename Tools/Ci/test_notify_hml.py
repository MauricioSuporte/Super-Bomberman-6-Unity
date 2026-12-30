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
        api.return_value = json.dumps({"files": [{"filename": f} for f in api.return_value.splitlines()]})
        with patch("builtins.print") as logged:
            content = notify_hml.message("owner/project", "b" * 40, "a" * 40)
            logged.assert_called_once_with(content.partition("\n")[2], flush=True)
        self.assertIn("compare/" + "a" * 40 + "..." + "b" * 40, content)
        self.assertEqual(content.splitlines()[1:], [
            "- Updated how CPU players make decisions in Battle Mode.",
            "- Updated touch controls on mobile devices.",
            "- Updated online multiplayer functionality.",
            "- Updated how game builds are prepared and verified.",
        ])
        self.assertNotIn("@", content)
        self.assertLess(len(content), 2000)

    def test_legacy_portuguese_notes_fall_back_to_english(self):
        commit = {"commit": {"message": "Ajusta chat\n\nHML: Ampliado o histórico ao apertar T."},
                  "files": [{"filename": "Assets/Scripts/Netcode/OnlineChatOverlay.cs"}]}
        for previous in (False, True):
            data = dict(commit, commits=[commit]) if previous else commit
            self.assertEqual(notify_hml.topics(data, previous), "- Updated the in-game chat interface.")

    def test_reviewed_notes_for_existing_commit_and_comparison(self):
        commit = {"sha": "44fa679a9f1663b08d54d9a64d239a172dd2bf99",
                  "commit": {"message": "Private subject"}, "files": [{"filename": "Assets/Scripts/Abilities/A.cs"}]}
        notes = notify_hml.topics(commit, False)
        self.assertEqual(len(notes.splitlines()), 6)
        self.assertIn("reuse safe routes", notes)
        self.assertNotIn("Private", notes)
        self.assertEqual(notes, notify_hml.topics({"commits": [commit]}, True))
        self.assertEqual(notify_hml.reviewed_notes({"sha": "../private"}), [])

    @patch("notify_hml.reviewed_notes", return_value=["HML-EN: @everyone", "HML-EN: https://private",
                                                     "HML-EN: Fixed scrolling.", "HML-EN: Fixed scrolling."])
    def test_reviewed_notes_use_the_same_filters(self, reviewed):
        self.assertEqual(notify_hml.topics({}, False), "- Fixed scrolling.")

    def test_only_explicit_english_notes_are_published(self):
        data = {"commits": [{"commit": {"message": "Ajusta áudio\nHML: Volume geral\nHML-EN: Added master volume."}},
                            {"commit": {"message": "Chat maior\nPrivate\nHML-EN: Expanded chat history.\n"
                                        "HML-EN: https://private\nHML-EN: @everyone\nHML-EN: Expanded chat history."}}]}
        self.assertEqual(notify_hml.topics(data, True), "- Expanded chat history.\n- Added master volume.")
        self.assertEqual(notify_hml.topics(data["commits"][-1], False), "- Expanded chat history.")

    @patch("notify_hml.subprocess.check_output", side_effect=subprocess.TimeoutExpired("gh", 15))
    def test_unavailable_comparison_keeps_the_build_link(self, api):
        self.assertIn("/commit/" + "a" * 40, notify_hml.message("owner/project", "a" * 40, ""))

    @patch("notify_hml.subprocess.check_output")
    @patch("notify_hml.urlopen")
    def test_direct_downloads_fit_and_stay_out_of_the_log(self, urlopen, api):
        channel = "https://sb6.kyvora.dev/updates/" + "c" * 64 + "/"
        note = "HML-EN: {} " + "word " * 60
        api.return_value = json.dumps({"commits": [{"commit": {"message": "A\n" + "\n".join(note.format(i) for i in range(8))}}]})
        urlopen.return_value.__enter__.return_value.headers = {"Content-Length": str(235 * 1024**2)}
        with patch("builtins.print") as logged:
            lines = notify_hml.message("owner/project", "b" * 40, "a" * 40, channel).splitlines()
            self.assertNotIn(channel, str(logged.call_args_list))
        for name in ("SB6-Windows.zip", "SB6-Android.apk", "SB6-PortMaster.zip"):
            self.assertIn(f"(<{channel}{name}>) (235 MB)", lines[1])
        self.assertLessEqual(len("\n".join(lines)), 2000)
        self.assertGreater(len(lines), 6)

        def only_windows(request, timeout):
            if "Windows" not in request.full_url: raise OSError()
            return urlopen.return_value
        urlopen.side_effect = only_windows
        self.assertEqual(notify_hml.downloads(channel).count("](<"), 1)
        urlopen.side_effect = OSError()
        self.assertEqual(notify_hml.downloads(channel), "")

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
