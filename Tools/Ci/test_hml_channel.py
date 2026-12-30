import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import publish_hml
import release


class HmlChannelTests(unittest.TestCase):
    def test_release_title_starts_with_local_build_time(self):
        with patch.dict(release.os.environ, {"SB6_ARTIFACT_TIMESTAMP": "2026-12-17_09-05-03"}):
            self.assertEqual("2026-12-17 09:05:03 (UTC-4) - HML", publish_hml.release_title())

    def test_release_tags_sort_newest_first_and_reruns_reuse_the_tag(self):
        commit = "86e9690618e7325c926ae9808a1ed4ec2fe0f2c6"
        with patch.dict(release.os.environ, {"SB6_ARTIFACT_TIMESTAMP": "2026-12-18_20-45-04"}):
            tag = publish_hml.release_tag(commit)
            self.assertEqual("hml-20261218-204504-86e9690618e7", tag)
            self.assertEqual("hml-20261218-120000-86e9690618e7",
                             publish_hml.release_tag(commit, ["hml-20261218-120000-86e9690618e7"]))
        with patch.dict(release.os.environ, {"SB6_ARTIFACT_TIMESTAMP": "2026-12-19_08-00-00"}):
            newer = publish_hml.release_tag("0b411ffe93a5" + "0" * 28)
        self.assertGreater(newer, tag)

    def test_channel_is_read_from_local_file_and_restricted_to_vps(self):
        with TemporaryDirectory() as directory:
            config = Path(directory) / "channel.txt"
            with patch.dict(release.os.environ, {"SB6_HML_CHANNEL_FILE": str(config)}):
                correct = "https://sb6.kyvora.dev/updates/" + "a" * 64 + "/"
                config.write_text(correct + "\n", encoding="utf-8")
                self.assertEqual(correct, release.hml_channel())
                for incorrect in (
                    correct.replace("https:", "http:"),
                    correct.replace("sb6.kyvora.dev", "sb6.kyvora.dev.invalid"),
                    correct + "../",
                ):
                    config.write_text(incorrect, encoding="utf-8")
                    with self.assertRaisesRegex(RuntimeError, "invalid HML channel"):
                        release.hml_channel()

    def test_public_publisher_refuses_private_packages_before_making_requests(self):
        with TemporaryDirectory() as directory:
            reports = Path(directory)
            (reports / "client-update.json").write_text(json.dumps({"privateHml": True}), encoding="utf-8")
            with patch.object(release, "REPORTS", reports), patch.dict(release.os.environ, {"GITHUB_TOKEN": "test"}), patch.object(release.urllib.request, "urlopen") as network:
                with self.assertRaisesRegex(RuntimeError, "private publication"):
                    release.publish_client()
                network.assert_not_called()

    def test_download_links_have_fixed_names(self):
        commit = "a" * 40
        names = ["SB6-Windows-2026-12-29_09-06-17.zip", f"SB6-Android-{commit}.apk", f"SB6-PortMaster-{commit}.zip"]
        with patch.object(release, "retry_ssh") as ssh:
            publish_hml.publish_download_links(["ssh"], commit, names)
            line = ssh.call_args.args[0][-1]
            for name, alias in zip(names, ("SB6-Windows.zip", "SB6-Android.apk", "SB6-PortMaster.zip")):
                self.assertIn(f"ln -sfn {commit}/{name} .{alias} && mv -Tf .{alias} {alias}", line)
            ssh.side_effect = release.subprocess.CalledProcessError(1, "ssh")
            publish_hml.publish_download_links(["ssh"], commit, names)
            ssh.reset_mock()
            with self.assertRaises(ValueError):
                publish_hml.publish_download_links(["ssh"], commit, ["SB6-Windows-1.zip; rm x.zip"])
            ssh.assert_not_called()

    def test_only_the_published_version_stays_on_the_server(self):
        commit = "a" * 40
        with patch.object(release, "retry_ssh") as ssh:
            publish_hml.remove_old_packages(["ssh"], commit)
            line = ssh.call_args.args[0][-1]
            self.assertIn(f'[ "$(readlink release.json)" = {commit}/release.json ] &&', line)
            self.assertIn(f"! -name {commit} ", line)
            ssh.side_effect = release.subprocess.CalledProcessError(1, "ssh")
            publish_hml.remove_old_packages(["ssh"], commit)
            ssh.reset_mock()
            with self.assertRaises(ValueError):
                publish_hml.remove_old_packages(["ssh"], "../" + commit)
            ssh.assert_not_called()


if __name__ == "__main__":
    unittest.main()
