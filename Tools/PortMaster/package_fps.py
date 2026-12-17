"""Package the dedicated FPS player separately from the installed game."""
import argparse
from pathlib import Path
import re
import shutil
import tempfile
from zipfile import ZipFile, ZIP_DEFLATED

from package_release import ROOT, package


def build(project, output):
    def read(name):
        return (project / name).read_text(encoding="utf-8-sig")

    editor = read("ProjectSettings/ProjectVersion.txt").splitlines()[0].split()[-1]
    identity = read("Assets/Resources/OnlineBuildIdentity.txt").strip()
    protocol = int(re.search(r"^PROTOCOL = (\d+)", (ROOT / "Tools/RoomDirectory/supervisor.py")
                             .read_text(encoding="utf-8-sig"), re.M)[1])
    apk = project / "Build/PortMasterFps/SB6-Fps.apk"
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as temp:
        base = Path(temp) / "base.zip"
        package(apk, base, identity, protocol, None, editor)
        with ZipFile(base) as source, ZipFile(output, "x", ZIP_DEFLATED, compresslevel=1) as target:
            for name in source.namelist():
                if name == "Super Bomberman 6.sh":
                    launcher = source.read(name).decode("utf-8").replace("superbomberman6", "sb6fps")
                    launcher = launcher.replace("Super Bomberman 6.sh", "SB6 FPS.sh")
                    prefix, marker, _ = launcher.partition("while true; do")
                    if not marker:
                        raise ValueError("Unexpected release launcher")
                    launcher = prefix + Path(__file__).with_name("fps-run.sh").read_text(encoding="utf-8-sig")
                    target.writestr("SB6 FPS.sh", launcher)
                else:
                    with source.open(name) as src, target.open(name.replace("superbomberman6/", "sb6fps/"), "w") as dst:
                        shutil.copyfileobj(src, dst, 1024 * 1024)
            target.writestr("sb6fps/game/data/external/fps-scenes.txt", "quick")
        with ZipFile(output) as result:
            if result.testzip():
                raise ValueError("Corrupt FPS archive")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    build(args.project.resolve(), args.output.resolve())
