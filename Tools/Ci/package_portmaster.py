"""Package only the private channel built alongside the server."""
import json
import sys
from zipfile import ZipFile

import release

sys.path.insert(0, str(release.ROOT / 'Tools/PortMaster'))
from package_release import package


def main():
    channel = release.hml_channel()
    manifest = release.REPORTS / 'client-update.json'
    update = json.loads(manifest.read_text(encoding='utf-8'))
    deploy = json.loads((release.REPORTS / 'deployment.json').read_text(encoding='utf-8'))
    commit = deploy['sourceCommit']
    if not channel or not update.get('privateHml') or update['sourceCommit'] != commit:
        raise RuntimeError('PortMaster requires matching HML artifacts')
    output = release.REPORTS / ('SB6-PortMaster-' + commit + '.zip')
    apk = release.ROOT / 'Build/OnlineClient/PortMaster/SB6-PortMaster.apk'
    package(apk, output, commit, deploy['protocol'], channel, deploy['unity'])
    with ZipFile(output) as archive:
        if archive.testzip():
            raise RuntimeError('Corrupt PortMaster package')
    update.update(portMasterPackage=output.name, portMasterSha256=release.sha(output))
    manifest.write_text(json.dumps(update, indent=2), encoding='utf-8')


if __name__ == '__main__':
    main()
