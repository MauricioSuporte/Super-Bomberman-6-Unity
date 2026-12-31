"""Assembles the PS5 app folder. Needs Pillow. The output folder must not exist.

python assemble.py --kit playden-kit-0.51.zip --title OUT/title --game "Windows build folder" --art ART --out app/FAKE66006
  --art   folder with background.png (the icon goes in at build_title.sh)
  --kcp   replacement kcp2k.dll, only for game builds without the socket buffer fix
"""
import argparse, os, shutil, struct, zipfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
KIT = "playden-kit-0.51/playden-kit/"
PARTS = [(KIT + "runtime/wine-wow64/2692c7d-kit-0.51/", "win/wine/"),
         (KIT + "titles/any-title-2692c7d/win/", "win/"),
         (KIT + "template/bottle/", "seed/prefix/"),
         ("playden-kit-0.51/LICENSES/", "LICENSES/"),
         ("playden-kit-0.51/SOURCES.md", "SOURCES/RUNTIME.md")]
LEAVE_OUT = ["GameUpdater.exe", "Start-Online-Diagnostics.cmd", "update-channel.txt",
             "Super Bomberman 6_BackUpThisFolder_ButDontShipItWithYourGame"]


def unpack(kit, out):
    with zipfile.ZipFile(kit) as archive:
        for item in archive.infolist():
            for source, target in PARTS:
                if not item.filename.startswith(source):
                    continue
                relative = target + item.filename[len(source):]
                if ".." in relative.split("/"):
                    raise SystemExit("unsafe path in the kit: " + item.filename)
                path = os.path.join(out, *relative.split("/"))
                if item.is_dir():
                    os.makedirs(path, exist_ok=True)
                else:
                    os.makedirs(os.path.dirname(path), exist_ok=True)
                    with archive.open(item) as stream, open(path, "wb") as copy:
                        shutil.copyfileobj(stream, copy)
                break


def list_prefix(prefix, target):
    """Parents first: the title creates the entries in this order."""
    marker = os.path.join(prefix, ".seeded")
    if os.path.exists(marker):
        os.remove(marker)
    entries = []
    for folder, folders, files in os.walk(prefix):
        folders.sort()
        for kind, names in (("D ", folders), ("F ", sorted(files))):
            for name in names:
                entries.append(kind + os.path.relpath(os.path.join(folder, name), prefix).replace("\\", "/"))
    with open(target, "w", encoding="utf-8", newline="\n") as stream:
        stream.write("\n".join(entries) + "\n")


def background(source, folder):
    """3840x2160 DXT1 with the header the PS5 home screen takes; Pillow's own header differs."""
    path = os.path.join(folder, "pic0.dds")
    Image.open(source).convert("RGBA").resize((3840, 2160), Image.NEAREST).save(path, pixel_format="DXT1")
    header = bytearray(128)
    header[:4] = b"DDS "
    for offset, value in ((4, 124), (8, 0x81007), (12, 2160), (16, 3840), (20, 960 * 540 * 8),
                          (28, 1), (76, 32), (80, 4), (108, 0x1000)):
        struct.pack_into("<I", header, offset, value)
    header[84:88] = b"DXT1"
    with open(path, "r+b") as stream:
        stream.write(header)
    shutil.copy(path, os.path.join(folder, "pic1.dds"))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for name in ("kit", "title", "game", "art", "out"):
        parser.add_argument("--" + name, required=True)
    parser.add_argument("--kcp")
    args = parser.parse_args()
    if not os.path.isfile(os.path.join(args.game, "Super Bomberman 6.exe")):
        raise SystemExit("--game has no Super Bomberman 6.exe")
    shutil.copytree(args.title, args.out)
    unpack(args.kit, args.out)
    seed = os.path.join(args.out, "seed")
    list_prefix(os.path.join(seed, "prefix"), os.path.join(seed, "prefix.lst"))
    shutil.copy(os.path.join(HERE, "sb6.profile"), seed)
    with open(os.path.join(seed, "version"), "w", newline="\n") as stream:
        stream.write("kit-0.51\n")
    background(os.path.join(args.art, "background.png"), os.path.join(args.out, "sce_sys"))
    shutil.copy(os.path.join(HERE, "prospero-win-sb6.patch"), os.path.join(args.out, "SOURCES"))
    shutil.copy(os.path.join(HERE, "README.md"), os.path.join(args.out, "SOURCES"))
    shutil.copytree(args.game, os.path.join(args.out, "game"), ignore=lambda _, names: [n for n in names if n in LEAVE_OUT])
    if args.kcp:
        shutil.copy(args.kcp, os.path.join(args.out, "game", "Super Bomberman 6_Data", "Managed", "kcp2k.dll"))
    print("ready:", args.out)


main()
