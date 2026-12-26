"""Import a playable character sheet for Super Bomberman 6 (needs Pillow).

  inspect <sheet>            report the grid, palette and portrait checks; --preview writes a labelled contact sheet
  import  <sheet> <Folder>   copy sheet + palette into Assets/Resources and write the sliced .meta files

Run from the repository root. Unity then derives palettes, portraits and the catalog.
"""
import argparse
import re
import shutil
import sys
import uuid
from pathlib import Path

from PIL import Image, ImageDraw

BOMBERS = Path("Assets/Resources/Sprites/Bombers")
TEMPLATE = BOMBERS / "Bomberman/Bomberman.png.meta"
CELL, COLUMNS, ROWS = 64, 24, 8
SHEET_SIZE = (CELL * COLUMNS, CELL * ROWS)
FIRST_EXTRA = 128
RED_ROWS = 6 * 33 + 1


def standard_cells():
    """(row, column) -> frame index of the shared Bomberman template."""
    spans = [(0, 0, 0, 23), (1, 0, 23, 23), (2, 0, 46, 24), (3, 0, 70, 24),
             (4, 0, 94, 9), (4, 15, 103, 9), (5, 0, 112, 16)]
    return {(row, column + i): index + i for row, column, index, count in spans for i in range(count)}


def load(path):
    return Image.open(path).convert("RGBA")


def map_frames(sheet):
    """Occupied cells: template indices first, then 128+ in reading order."""
    alpha = sheet.getchannel("A")
    occupied = [(r, c) for r in range(ROWS) for c in range(COLUMNS)
                if alpha.crop((c * CELL, r * CELL, (c + 1) * CELL, (r + 1) * CELL)).getbbox()]
    standard = standard_cells()
    frames, extra = {}, FIRST_EXTRA
    for cell in occupied:
        if cell in standard:
            frames[cell] = standard[cell]
        else:
            frames[cell] = extra
            extra += 1
    missing = sorted(index for cell, index in standard.items() if cell not in frames)
    return frames, missing


def find_portraits(sheet):
    """Top-left of the red 34x199 frame around six 32x32 portraits, or None."""
    pixels = sheet.load()

    def red(x, y):
        r, g, b, a = pixels[x, y]
        return a > 0 and r >= 200 and g <= 60 and b <= 60

    for y in range(sheet.height - RED_ROWS + 1):
        for x in range(sheet.width - 33):
            if red(x, y) and all(red(x + i, y + 33 * line) for line in range(7) for i in range(34)) and \
                    all(red(x, y + i) and red(x + 33, y + i) for i in range(RED_ROWS)):
                return x, y
    return None


def report(sheet, palette):
    errors = []
    if sheet.size != SHEET_SIZE:
        errors.append(f"sheet is {sheet.size[0]}x{sheet.size[1]}, expected {SHEET_SIZE[0]}x{SHEET_SIZE[1]}")
        return {}, errors
    frames, missing = map_frames(sheet)
    print(f"frames: {len(frames)}, last index {max(frames.values())}")
    print("template frames that are EMPTY here (never reference them):", missing or "none")
    print("extra frames:", ", ".join(f"{i}=r{r}c{c}" for (r, c), i in frames.items() if i >= FIRST_EXTRA))

    portraits = find_portraits(sheet)
    print("HUD portraits:", f"frame at {portraits}" if portraits else "NOT FOUND")
    if not portraits:
        errors.append("no column of six red-bordered 32x32 portraits")

    reference = {palette.getpixel((0, y)) for y in range(palette.height)}
    used = {color: count for count, color in sheet.getcolors(1 << 24) if color[3] > 0}
    kept = sorted(((n, c) for c, n in used.items() if c not in reference), reverse=True)
    print(f"palette: {palette.width - 1} variants; {len(reference & set(used))} of {len(reference)} reference colours used")
    print("colours that stay the same in every palette:", ", ".join("#%02x%02x%02x x%d" % (*c[:3], n) for n, c in kept) or "none")
    if not reference & set(used):
        errors.append("no sheet colour matches palette column 0: every variant would look the same")
    if any(0 < color[3] < 255 for color in used):
        print("warning: sheet has semi-transparent pixels")
    return frames, errors


def write_preview(sheet, frames, output, scale=2):
    tile = CELL * scale
    out = Image.new("RGBA", (tile * 12, (tile + 14) * ((len(frames) + 11) // 12)), (70, 90, 110, 255))
    draw = ImageDraw.Draw(out)
    for n, ((row, column), index) in enumerate(sorted(frames.items(), key=lambda item: item[1])):
        x, y = n % 12 * tile, n // 12 * (tile + 14)
        art = sheet.crop((column * CELL, row * CELL, (column + 1) * CELL, (row + 1) * CELL)).resize((tile, tile), Image.NEAREST)
        out.paste(art, (x, y + 14), art)
        draw.text((x + 3, y + 1), f"{index}  r{row}c{column}", fill="white")
    out.save(output)
    print("preview:", output)


def sheet_meta(name, frames):
    """Bomberman's importer settings with this sheet's own slices, ids and GUID."""
    lines = TEMPLATE.read_text(encoding="utf-8").replace("\r\n", "\n")
    start = lines.index("    sprites:\n") + len("    sprites:\n")
    end = lines.index("    outline: []\n    customData:", start)
    block = lines[start:lines.index("    - serializedVersion: 2\n", start + 10)]
    ordered = sorted(frames.items(), key=lambda item: item[1])
    ids = {index: uuid.uuid5(uuid.NAMESPACE_URL, f"sb6/{name}/{index}").int & (2 ** 63 - 1) for _, index in ordered}

    slices = []
    for (row, column), index in ordered:
        text = re.sub(r"name: .*", f"name: {name}_{index}", block, count=1)
        text = re.sub(r"x: \d+\n", f"x: {column * CELL}\n", text, count=1)
        text = re.sub(r"y: \d+\n", f"y: {(ROWS - 1 - row) * CELL}\n", text, count=1)
        text = re.sub(r"spriteID: .*", f"spriteID: {uuid.uuid5(uuid.NAMESPACE_URL, f'sb6-sprite/{name}/{index}').hex}", text)
        slices.append(re.sub(r"internalID: .*", f"internalID: {ids[index]}", text))
    meta = lines[:start] + "".join(slices) + lines[end:]

    table = "".join(f"  - first:\n      213: {ids[i]}\n    second: {name}_{i}\n" for _, i in ordered)
    meta = re.sub(r"  internalIDToNameTable:\n(?:  - first:\n.*\n.*\n)*", lambda _: "  internalIDToNameTable:\n" + table, meta)
    names = "".join(f"      {name}_{i}: {ids[i]}\n" for _, i in ordered)
    meta = re.sub(r"    nameFileIdTable:\n(?:      .*\n)*", lambda _: "    nameFileIdTable:\n" + names, meta)
    return re.sub(r"^guid: \w+", "guid: " + uuid.uuid4().hex, meta, flags=re.M)


def install(sheet_path, name, palette_path, frames):
    if not re.fullmatch(r"[A-Z][A-Za-z]+", name):
        raise SystemExit("Folder must be PascalCase letters only: a trailing digit reads as a generated palette sheet")
    folder = BOMBERS / name
    if folder.exists():
        raise SystemExit(f"{folder} already exists; a new sheet for an existing character is a manual change")
    folder.mkdir()
    shutil.copyfile(sheet_path, folder / f"{name}.png")
    shutil.copyfile(palette_path, folder / f"{name}Palette.png")
    write = lambda path, text: path.write_text(text, encoding="utf-8", newline="\n")
    write(folder / f"{name}.png.meta", sheet_meta(name, frames))
    palette_meta = Path(str(palette_path) + ".meta").read_text(encoding="utf-8")
    write(folder / f"{name}Palette.png.meta", re.sub(r"^guid: \w+", "guid: " + uuid.uuid4().hex, palette_meta, flags=re.M))
    print("created", folder)

    value = 2166136261
    for letter in name.upper():
        value = ((value ^ ord(letter)) * 16777619) & 0xFFFFFFFF
    print("stable character id:", 1000 + (value & 0x3FFFFFFF))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("action", choices=("inspect", "import"))
    parser.add_argument("sheet", type=Path)
    parser.add_argument("folder", nargs="?")
    parser.add_argument("--palette", type=Path, default=BOMBERS / "Bomberman/BombermanPalette.png",
                        help="palette PNG inside Assets (default: the shared Bomberman palette)")
    parser.add_argument("--preview", type=Path)
    args = parser.parse_args()
    sheet = load(args.sheet)
    frames, errors = report(sheet, load(args.palette))
    if args.preview and frames:
        write_preview(sheet, frames, args.preview)
    for error in errors:
        print("ERROR:", error, file=sys.stderr)
    if errors:
        return 1
    if args.action == "import":
        if not args.folder:
            parser.error("import needs the character folder name")
        install(args.sheet, args.folder, args.palette, frames)
    return 0


if __name__ == "__main__":
    sys.exit(main())
