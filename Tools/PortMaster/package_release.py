"""Build an installable ARM64 PortMaster ZIP from the dedicated direct-display player."""
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tempfile
from zipfile import ZipFile, ZIP_DEFLATED

from runtime.update import FILES, LIBS, PREFIX

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
HOST_HASH = '3f5230f5a9ef9c1e5dddd5cb6082305908d196c931df374f319f91e5757d6c41'
# Unity 6000.7 players load libunity directly; ua_host64 still starts through the 6000.6 libmain loader.
LOADER_HASH = '336cc7e3de4d17607bd478c314be9eaa86dc5dd5a044c44c186bcca51faac2c3'


def package(apk, output, commit, protocol, channel, editor):
    from prepare_runtime_apk import prepare
    host = HERE / 'runtime/ua_host64'
    if hashlib.sha256(host.read_bytes()).hexdigest() != HOST_HASH:
        raise ValueError('PortMaster runtime checksum mismatch')
    sdk = Path('C:/Program Files/Unity/Hub/Editor') / editor / 'Editor/Data/PlaybackEngines/AndroidPlayer/SDK/build-tools'
    tools = sorted(sdk.glob('*/zipalign.exe'))[-1].parent
    def dump(*args):
        return subprocess.check_output([str(tools / 'aapt.exe'), 'dump', *args], encoding='utf-8')
    info = dump('badging', str(apk))
    metadata = dump('xmltree', str(apk), 'AndroidManifest.xml')
    config = json.loads((HERE / 'android-template.json').read_text(encoding='utf-8'))
    pkg, code, version = re.search(r"package: name='([^']+)' versionCode='(\d+)' versionName='([^']+)'", info).groups()
    if not all(k in metadata for k in config['meta_data']) or not all(
        f"{key}:'{config[value]}'" in info for key, value in [('sdkVersion', 'min_sdk'), ('targetSdkVersion', 'target_sdk')]):
        raise ValueError('Android manifest changed')
    config.update(package=pkg, version_code=int(code), version_name=version, unity_version=editor)
    with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
        base = Path(tmp)
        game = base / 'superbomberman6/game'
        game.mkdir(parents=True)
        with ZipFile(apk) as source:
            if source.testzip():
                raise ValueError('Corrupted APK')
            guid = re.search(r'^guid: (\w+)', (ROOT / 'Assets/Resources/OnlineBuildIdentity.txt.meta').read_text(encoding='utf-8-sig'), re.M)[1]
            if commit.encode() not in source.read('assets/bin/Data/' + guid):
                raise ValueError('PortMaster player identity mismatch')
            if channel and not any(channel.encode() in source.read(f) for f in source.infolist()
                                   if f.filename.startswith('assets/bin/Data/') and f.file_size < 65536):
                raise ValueError('PortMaster update channel missing from player')
            libs = {f.split('/')[-1]: f for f in source.namelist() if f.startswith('lib/arm64-v8a/') and f.endswith('.so')}
            libs.setdefault('libmain.so', None)
            if {'lib/' + name for name in libs} != LIBS:
                raise ValueError('Unexpected ARM64 plugins')
            for name, entry in libs.items():
                target = game / 'lib' / name
                target.parent.mkdir(exist_ok=True)
                data = source.read(entry) if entry else (HERE / 'runtime/libmain.so').read_bytes()
                if not entry and hashlib.sha256(data).hexdigest() != LOADER_HASH:
                    raise ValueError('PortMaster loader checksum mismatch')
                target.write_bytes(data)
            for name in ('Metadata/global-metadata.dat', 'Resources/mscorlib.dll-resources.dat'):
                target = game / 'data/external/il2cpp' / name
                target.parent.mkdir(parents=True, exist_ok=True)
                data = source.read('assets/bin/Data/Managed/' + name)
                target.write_bytes(data)
                if name.startswith('Metadata'):
                    config['il2cpp_metadata'] = int.from_bytes(data[4:8], 'little')
        (game / 'android_package.json').write_text(json.dumps(config), encoding='utf-8')
        (game / 'build-info.json').write_text(json.dumps(dict(sourceCommit=commit, protocol=protocol, format=1)), encoding='utf-8')
        raw = base / 'raw.apk'
        prepare(apk, raw)
        aligned = game / 'base.apk'
        for mode in ['-f', '-c']:
            subprocess.run([str(tools / 'zipalign.exe'), mode, '-P', '16', '4'] +
                           ([str(raw)] if mode == '-f' else []) + [str(aligned)], check=True)
        with ZipFile(aligned) as player:
            if player.testzip():
                raise ValueError('Corrupted runtime APK')
        with ZipFile(output, 'w', ZIP_DEFLATED, compresslevel=1) as archive:
            launcher = 'Super Bomberman 6.sh'
            archive.writestr(launcher, (HERE / launcher).read_text(encoding='utf-8'))
            for name in ['LICENSE', 'ua_host64', 'exit.gptk', 'update.py']:
                archive.write(HERE / 'runtime' / name, 'superbomberman6/' + name)
            for name in sorted(FILES | LIBS):
                archive.write(game / name, PREFIX + name)
