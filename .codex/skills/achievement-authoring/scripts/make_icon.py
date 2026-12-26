"""Achievement icons of characters: the gold frame plus frame 2 (standing, facing the player) of the sheet.

make_icon.py check                      rebuilds every published character icon and compares the pixels
make_icon.py make <Folder> [preview]    writes Resources/UI/Unlocks/Icons/<Folder>.png and its .meta
Run from the root of the repository. Needs Pillow.
"""
import re
import sys
import uuid
from pathlib import Path

from PIL import Image

ICONS = Path("Assets/Resources/UI/Unlocks/Icons")
SHEETS = Path("Assets/Resources/Sprites/Bombers")
# File name of the icon, when it is not the folder of the character (see UnlockToastCatalog.Get).
ALIASES = {"Bookworm": "BookwormBomber"}
PUBLISHED = ("TinyBomber", "MechaBomber", "MinerBomber", "KamikazeBomber", "BigBomber", "Bookworm", "CossackBomber",
             "GrampaBomber")
SIDE, BORDER, STANDING = 32, 4, 2


def standing(folder):
    sheet = SHEETS / folder / "Generated" / folder / f"{folder}1.png"
    meta = Path(str(sheet) + ".meta").read_text(encoding="utf-8")
    found = re.search(rf"name: {folder}1_{STANDING}\n\s+rect:\n\s+serializedVersion: 2\n"
                      r"\s+x: (\S+)\n\s+y: (\S+)\n\s+width: (\S+)\n\s+height: (\S+)", meta)
    if not found:
        raise SystemExit(f"{sheet} has no frame {STANDING}. Generate the sheets of the character first.")
    x, y, width, height = (round(float(value)) for value in found.groups())
    image = Image.open(sheet).convert("RGBA")
    return image.crop((x, image.height - y - height, x + width, image.height - y))


def build(folder):
    # The smallest character never touches the frame, so its icon is the source of the empty one.
    frame = Image.open(ICONS / "TinyBomber.png").convert("RGBA")
    frame.paste((0, 0, 0, 0), (BORDER, BORDER, SIDE - BORDER, SIDE - BORDER))
    sprite = standing(folder)
    corner = (sprite.width - SIDE) // 2
    # Tall characters go one pixel down, so the hat stays off the frame. What still reaches it goes behind.
    drop = 1 if sprite.getbbox()[1] - corner < BORDER else 0
    icon = sprite.crop((corner, corner - drop, corner + SIDE, corner - drop + SIDE))
    icon.alpha_composite(frame)
    return icon


def difference(one, other):
    # The color of a fully transparent pixel does not matter.
    one, other = (image.convert("RGBA").load() for image in (one, other))
    return sum(one[x, y] != other[x, y] and (one[x, y][3] or other[x, y][3]) > 0 for y in range(SIDE) for x in range(SIDE))


def check():
    wrong = 0
    for folder in PUBLISHED:
        path = ICONS / f"{ALIASES.get(folder, folder)}.png"
        count = difference(build(folder), Image.open(path))
        wrong += count > 0
        print(f"{folder}: {'same pixels' if count == 0 else f'{count} pixels differ'}")
    return wrong


def make(folder, preview=None):
    name = ALIASES.get(folder, folder)
    path = ICONS / f"{name}.png"
    icon = build(folder)
    icon.save(path)
    meta = Path(str(path) + ".meta")
    if not meta.exists():
        text = (ICONS / "MinerBomber.png.meta").read_text(encoding="utf-8")
        text = re.sub(r"^guid: \w+", "guid: " + uuid.uuid4().hex, text, flags=re.M)
        meta.write_text(text.replace("MinerBomber", name), encoding="utf-8", newline="\n")
    if preview:
        icon.resize((SIDE * 8, SIDE * 8), Image.NEAREST).save(preview)
    print(path)


if __name__ == "__main__":
    if sys.argv[1:] == ["check"]:
        raise SystemExit(check())
    if len(sys.argv) in (3, 4) and sys.argv[1] == "make":
        make(*sys.argv[2:])
    else:
        raise SystemExit(__doc__)
