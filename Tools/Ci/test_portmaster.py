import json
import re
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'PortMaster'))
from runtime import update


class PortMasterTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.game = self.root / 'game'
        self.ext = self.game / 'data/external'
        (self.ext / 'SaveData').mkdir(parents=True)
        (self.ext / 'SaveData/save.dat').write_bytes(b'progress')
        (self.game / 'base.apk').write_bytes(b'old')
        self.archive = self.ext / 'sb6-update.zip'
        self.marker = self.ext / 'sb6-update.ready'
        self.commit = 'a' * 40
        self.bundle()

    def bundle(self, extra=None, commit=None):
        with ZipFile(self.archive, 'w') as z:
            for name in update.FILES | update.LIBS:
                data = json.dumps(dict(sourceCommit=commit or self.commit, format=1)) if name == 'build-info.json' else b'new'
                z.writestr(update.PREFIX + name, data)
            if extra:
                z.writestr(update.PREFIX + extra, b'hostile')
        self.marker.write_text(self.commit + ' ' + update.sha(self.archive), encoding='ascii')

    def test_success_and_failure_to_boot(self):
        update.install(self.root)
        update.recover(self.root)
        self.assertEqual((self.game / 'base.apk').read_bytes(), b'new')
        self.assertEqual((self.ext / 'SaveData/save.dat').read_bytes(), b'progress')
        self.assertEqual((self.ext / 'sb6-pending').read_text(encoding='ascii'), self.commit)
        update.recover(self.root)
        self.assertEqual((self.game / 'base.apk').read_bytes(), b'old')
        self.assertEqual((self.ext / 'SaveData/save.dat').read_bytes(), b'progress')

    def test_confirmed_boot_survives_relaunch(self):
        update.install(self.root)
        update.recover(self.root)
        (self.ext / 'sb6-pending').unlink()
        update.recover(self.root)
        self.assertEqual((self.game / 'base.apk').read_bytes(), b'new')
        self.assertFalse(self.marker.exists())

    def test_rejects_damage_wrong_identity_path_escape_and_full_disk(self):
        self.archive.write_bytes(b'damaged')
        with self.assertRaises(ValueError):
            update.install(self.root)
        self.bundle(commit='b' * 40)
        with self.assertRaises(ValueError):
            update.install(self.root)
        self.bundle(extra='../escape')
        with self.assertRaises(ValueError):
            update.install(self.root)
        self.bundle()
        with patch.object(update.shutil, 'disk_usage') as disk:
            disk.return_value.free = 0
            with self.assertRaises(ValueError):
                update.install(self.root)
        self.assertFalse((self.root / 'escape').exists())
        self.assertEqual((self.game / 'base.apk').read_bytes(), b'old')

    def test_power_loss_between_renames(self):
        self.game.rename(self.root / 'game.previous')
        update.recover(self.root)
        self.assertEqual((self.ext / 'SaveData/save.dat').read_bytes(), b'progress')

    def test_launcher_runs_recover_whenever_it_has_work(self):
        # The launcher skips Python when recover() would do nothing; its guard must name every state
        # recover() reacts to: a missing game folder, an unconfirmed boot and a first boot to confirm.
        launcher = (Path(update.__file__).resolve().parents[1] / 'Super Bomberman 6.sh').read_text(encoding='utf-8')
        guard = next(line for line in launcher.splitlines() if 'sb6-pending' in line)
        for state in ('! -d "$GAMEDIR/game"', '$external/sb6-pending', '$external/sb6-first-boot'):
            self.assertIn(state, guard)
        self.assertIn('python3 -I ./update.py recover', launcher.split(guard, 1)[1].splitlines()[1])
        source = Path(update.__file__).read_text(encoding='utf-8')
        recover = source[source.index('def recover('):source.index('def main(')]
        self.assertEqual(set(re.findall(r"'data/external/(sb6-[a-z-]+)'", recover)) | {'sb6-pending'},
                         {'sb6-pending', 'sb6-first-boot'})
