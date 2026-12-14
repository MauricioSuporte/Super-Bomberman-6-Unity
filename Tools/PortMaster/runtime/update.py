"""Install verified SB6 game data between ua_host64 sessions. Python 3.9+."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
from zipfile import ZipFile, BadZipFile

PREFIX = 'superbomberman6/game/'
FILES = {'base.apk', 'android_package.json', 'build-info.json',
         'data/external/il2cpp/Metadata/global-metadata.dat',
         'data/external/il2cpp/Resources/mscorlib.dll-resources.dat'}
LIBS = {'lib/' + name + '.so' for name in (
    'libunity', 'libil2cpp', 'libmain', 'lib_burst_generated', 'libc++_shared', 'libswappywrapper')}


def sha(path):
    digest = hashlib.sha256()
    with path.open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            digest.update(block)
    return digest.hexdigest()


def unpack(archive, stage, commit):
    with ZipFile(archive) as package:
        entries = [e for e in package.infolist() if e.filename.startswith(PREFIX)]
        if len(entries) != len(FILES | LIBS) or {e.filename[len(PREFIX):] for e in entries} != FILES | LIBS:
            raise ValueError('Unexpected package layout')
        if sum(e.file_size for e in entries) > min(1024**3, shutil.disk_usage(stage).free - 64 * 1024**2):
            raise ValueError('Insufficient space or oversized package')
        info = json.loads(package.read(PREFIX + 'build-info.json'))
        if info['sourceCommit'] != commit or info['format'] != 1:
            raise ValueError('Wrong release or launcher format')
        for entry in entries:
            target = stage / entry.filename[len(PREFIX):]
            target.parent.mkdir(parents=True, exist_ok=True)
            with package.open(entry) as src, target.open('xb') as dst:
                shutil.copyfileobj(src, dst, 1024 * 1024)


def install(root):
    game = root / 'game'
    previous = root / 'game.previous'
    stage = root / '.sb6-staging'
    external = game / 'data/external'
    marker = external / 'sb6-update.ready'
    archive = external / 'sb6-update.zip'
    commit, digest = marker.read_text(encoding='ascii').split()
    if not re.fullmatch('[0-9a-f]{40}', commit) or sha(archive) != digest:
        raise ValueError('Invalid update checksum')
    if stage.exists():
        shutil.rmtree(stage)
    stage.mkdir()
    unpack(archive, stage, commit)
    for name in ('files', 'shared_prefs', 'external'):
        source = game / 'data' / name
        if source.is_dir():
            ignore = shutil.ignore_patterns('il2cpp', 'sb6-update.*', 'sb6-pending') if name == 'external' else None
            shutil.copytree(source, stage / 'data' / name, dirs_exist_ok=True, ignore=ignore, copy_function=shutil.copyfile)
    (stage / 'data/external/sb6-first-boot').write_text(commit, encoding='ascii')
    if previous.exists():
        shutil.rmtree(previous)
    marker.unlink()
    archive.unlink()
    if hasattr(os, 'sync'):
        os.sync()
    game.rename(previous)
    try:
        stage.rename(game)
    except OSError:
        previous.rename(game)
        raise


def recover(root):
    game = root / 'game'
    previous = root / 'game.previous'
    if not game.exists() and previous.is_dir():
        previous.rename(game)
    if (game / 'data/external/sb6-pending').exists():
        if not previous.is_dir():
            raise ValueError('No rollback available')
        failed = root / '.sb6-failed'
        if failed.exists():
            shutil.rmtree(failed)
        game.rename(failed)
        previous.rename(game)
        print('Restored previous SB6 after incomplete startup')
    first = game / 'data/external/sb6-first-boot'
    if first.exists():
        first.rename(first.with_name('sb6-pending'))


def main(root, action):
    if action == 'recover':
        recover(root)
    elif action == 'install':
        try:
            install(root)
        except (OSError, BadZipFile, ValueError, KeyError, RuntimeError) as error:
            print('Update failed:', error)
            marker = root / 'game/data/external/sb6-update.ready'
            if marker.exists():
                marker.replace(marker.with_suffix('.failed'))
            raise
    else:
        raise ValueError('Unknown action')


if __name__ == '__main__':
    main(Path(__file__).resolve().parent, sys.argv[1])
