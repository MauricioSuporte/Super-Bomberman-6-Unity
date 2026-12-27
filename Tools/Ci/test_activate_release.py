import io
import json
import os
from pathlib import Path
import tarfile
import tempfile
import time
import unittest
from unittest.mock import patch

import activate_release


class ActivationTests(unittest.TestCase):
    def setUp(self):
        # The runner's temp volume is unrelated to free space on the deployment host.
        usage = patch.object(activate_release.shutil, "disk_usage")
        self.disk_usage = usage.start()
        self.addCleanup(usage.stop)
        self.disk_usage.return_value.free = 2 * 1024**3
        self.temp = tempfile.TemporaryDirectory()
        self.home = Path(self.temp.name)
        self.base = self.home / "sb6"
        self.base.mkdir()
        (self.base / "server").mkdir()
        (self.base / "server/current.txt").write_text("current release", encoding="utf-8")
        self.archive = self.base / "ci-test.tar.gz"
        self.make_archive("SB6.x86_64")

    def tearDown(self):
        self.temp.cleanup()

    def make_archive(self, name):
        with tarfile.open(self.archive, "w:gz") as archive:
            item = tarfile.TarInfo(name)
            item.size = 4
            archive.addfile(item, io.BytesIO(b"test"))

    def test_low_space_keeps_the_current_release_and_no_leftovers(self):
        self.disk_usage.return_value.free -= 1
        with patch.object(activate_release.Path, "home", return_value=self.home), patch.object(activate_release.subprocess, "run") as run:
            with self.assertRaisesRegex(RuntimeError, "less than 2 GiB"):
                activate_release.activate("ci-test", "server-ci-test", "backup-ci-test")
            run.assert_not_called()
        self.assertFalse(self.archive.exists())
        self.assertTrue((self.base / "server/current.txt").exists())

    def test_activation_proceeds_without_polling_or_waiting_for_rooms(self):
        with patch.object(activate_release.Path, "home", return_value=self.home), patch.object(activate_release.subprocess, "run") as run:
            activate_release.activate("ci-test", "server-ci-test", "backup-ci-test")
            run.assert_called_once()
            self.assertEqual(360, run.call_args.kwargs["timeout"])
        self.assertFalse(self.archive.exists())

    def test_archive_cannot_escape_stage(self):
        self.make_archive("../escape")
        with patch.object(activate_release.Path, "home", return_value=self.home):
            with self.assertRaisesRegex(ValueError, "unsafe archive"):
                activate_release.activate("ci-test", "server-ci-test", "backup-ci-test")
        self.assertFalse((self.base / "escape").exists())

    def test_success_only_prunes_ci_backups_and_keeps_three(self):
        for i in range(5):
            backup = self.base / f"backup-ci-old-{i}"
            backup.mkdir()
            (backup / "deployment.json").write_text(json.dumps({"protocol": 7}), encoding="utf-8")
        manual = self.base / "server-before-manual"
        manual.mkdir()
        with patch.object(activate_release.Path, "home", return_value=self.home), \
             patch.object(activate_release.subprocess, "run") as run:
            activate_release.activate("ci-test", "server-ci-test", "backup-ci-test")
            run.assert_called_once()
        self.assertEqual(3, len(list(self.base.glob("backup-ci-*"))))
        self.assertTrue(manual.is_dir())
        self.assertFalse(self.archive.exists())

    def test_leftovers_go_and_everything_else_stays(self):
        old, new = "36b42a21c41d-51995921935-1", "87d0c698d4a0-52008973393-1"
        folders = [f"server-ci-{old}", "community", "logs", "server-before-manual", "benchmarks", f"backup-ci-{new}"]
        folders += [f"server-ci-{i:012x}-{i}-1-smoke" for i in range(5)]
        for i, folder in enumerate(folders):
            (self.base / folder).mkdir()
            (self.base / folder / "deployment.json").write_text("{}", encoding="utf-8")
            os.utime(self.base / folder, (1000 + i, 1000 + i))
        files = [f"ci-{old}.tar.gz", f"backup-ci-{old}-supervisor.py", f"backup-ci-{new}-supervisor.py", "supervisor.py", "release-manual.tar.gz"]
        for file in files:
            (self.base / file).write_text("x", encoding="utf-8")
        motion = self.home / ".config/unity3d/MauricioSuporte/Super Bomberman 6/Diagnostics/Movement"
        motion.mkdir(parents=True)
        for file, age in (("motion-old.jsonl", 20), ("motion-new.jsonl", 1), ("other.txt", 20)):
            (motion / file).write_text("x", encoding="utf-8")
            os.utime(motion / file, (time.time() - age * 86400,) * 2)
        failure = activate_release.subprocess.CalledProcessError(1, "deploy")
        for result in (failure, None):  # A failed release cleans up too.
            self.make_archive("SB6.x86_64")
            with patch.object(activate_release.Path, "home", return_value=self.home), \
                 patch.object(activate_release.subprocess, "run", side_effect=result):
                if result:
                    with self.assertRaises(activate_release.subprocess.CalledProcessError):
                        activate_release.activate("ci-test", "server-ci-test", "backup-ci-test")
                else:
                    activate_release.activate("ci-test", "server-ci-test", "backup-ci-test")
            self.assertEqual({"server", "community", "logs", "server-before-manual", "benchmarks", f"backup-ci-{new}",
                              f"backup-ci-{new}-supervisor.py", "supervisor.py", "release-manual.tar.gz",
                              *(f"server-ci-{i:012x}-{i}-1-smoke" for i in (2, 3, 4))}, {p.name for p in self.base.iterdir()})
        self.assertEqual({"motion-new.jsonl", "other.txt"}, {p.name for p in motion.iterdir()})

    def test_invalid_release_names_are_rejected_before_mutation(self):
        with self.assertRaises(ValueError):
            activate_release.activate("../server", "server-ci-test", "backup-ci-test")


if __name__ == "__main__":
    unittest.main()
