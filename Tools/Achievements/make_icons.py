"""Draws the small icons of the achievements list, and the framed icon of Bonsaber Bomber.

Run: python Tools/Achievements/make_icons.py [preview.png]
The list shows 16x16 pictures: the portrait of a character, the block of an arena, or only the symbol.
The framed 32x32 icons stay in the bar below the list and in the toasts."""
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
ICONS = ROOT / 'Assets/Resources/UI/Unlocks/Icons'
OUT = ROOT / 'Assets/Resources/UI/Unlocks/Small'
HELMET = ['..kk........kk..', '.krk........krk.', 'krrk........krrk', 'krhk........khrk', 'krrkkkkkkkkkkrrk', 'kmrrkrrhhrrkrrmk', '.kmrrrhhhhrrrmk.', '.kkrrrhhhhrrrkk.',
          '..krrrrhhrrrrk..', '..kmkkmrrmkkmk..', '..krekkmmkkerk..', '..krrkkkkkkrrk..', '..khrrkkkkrrhk..', '..krrrkkkkrrrk..', '...krrkkkkrrk...', '....kkk..kkk....']
TONES = {'BossRush': dict(k=(28, 4, 28), m=(96, 20, 44), r=(160, 32, 64), h=(216, 52, 92), e=(255, 128, 0)),
         'NightmareDifficulty': dict(k=(8, 12, 40), m=(36, 20, 88), r=(56, 32, 160), h=(84, 52, 216), e=(255, 0, 255))}
# What belongs to the floor around the block of each arena, seen from the corners.
FLOOR = {12: lambda r, g, b: g > r + 12 and g > b + 8, 14: lambda r, g, b: g > r + 8 and g > b + 24, 15: lambda r, g, b: b > g + 30}


def framed(name): return Image.open(ICONS / f'{name}.png').convert('RGBA')


def helmet(name):
    im = Image.new('RGBA', (16, 16))
    for y, line in enumerate(HELMET):
        for x, c in enumerate(line):
            if c != '.': im.putpixel((x, y), TONES[name][c] + (255,))
    return im


def heart():
    """Two rows and two columns less than the framed one."""
    big, im = framed('Hardcore').crop((7, 7, 25, 25)), Image.new('RGBA', (16, 16))
    for j, y in enumerate(y for y in range(18) if y not in (4, 12)):
        for i, x in enumerate(x for x in range(18) if x not in (4, 13)): im.putpixel((i, j), big.getpixel((x, y)))
    return im


def block(stage):
    top = 9 if stage == 11 else 8
    im = framed(f'Stage{stage}').crop((8, top, 24, top + 16)); px = im.load()
    queue, seen = [(0, 0), (15, 0), (0, 15), (15, 15)], set()
    if stage == 14: queue += [(15, y) for y in range(16)]
    while queue and stage in FLOOR:
        x, y = queue.pop()
        if not (0 <= x < 16 and 0 <= y < 16) or (x, y) in seen: continue
        seen.add((x, y))
        if not FLOOR[stage](*px[x, y][:3]): continue
        px[x, y] = (0, 0, 0, 0); queue += [(x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)]
    return im


def character(name):
    """The first standing picture of the sheet inside the frame of the others."""
    frame, im = framed('TinyBomber'), Image.new('RGBA', (32, 32))
    sheet = Image.open(ROOT / f'Assets/Resources/Sprites/Bombers/{name}/Generated/{name}/{name}1.png').convert('RGBA').crop((128, 0, 192, 64))
    im.alpha_composite(sheet.crop(sheet.getbbox()), ((32 - sheet.getbbox()[2] + sheet.getbbox()[0]) // 2, 28 - sheet.getbbox()[3] + sheet.getbbox()[1]))
    for y in range(32):
        for x in range(32):
            if x < 4 or y < 4 or x > 27 or y > 27: im.putpixel((x, y), frame.getpixel((x, y)))
    return im


def portrait(name):
    """The face of the bar on top of the game. Hats and horns matter more than the shoulders, and the pickaxe stays outside."""
    im = Image.open(ROOT / f'Assets/Resources/Sprites/Portraits/{name}/{name}1/{name}1_Portrait_0.png').convert('RGBA')
    top = min(16, im.getbbox()[1])
    return im.crop((8, top, 24, top + 16))


CHARACTERS = ['TinyBomber', 'MechaBomber', 'MinerBomber', 'KamikazeBomber', 'BigBomber', 'Bookworm', 'CossackBomber', 'GrampaBomber', 'BonsaberBomber']


def main():
    small = {name: helmet(name) for name in TONES} | {'Hardcore': heart()} | {f'Stage{stage}': block(stage) for stage in range(11, 16)} | {name: portrait(name) for name in CHARACTERS}
    bonsaber = character('BonsaberBomber')
    if len(sys.argv) > 1:
        view = Image.new('RGBA', (len(small) * 170 + 330, 330), (72, 128, 80, 255))
        for n, im in enumerate(small.values()): view.alpha_composite(im.resize((160, 160), 0), (n * 170 + 5, 5)); view.alpha_composite(im.resize((48, 48), 0), (n * 170 + 5, 200))
        view.alpha_composite(bonsaber.resize((320, 320), 0), (len(small) * 170 + 5, 5)); view.save(sys.argv[1])
        if len(sys.argv) > 2: return
    OUT.mkdir(exist_ok=True)
    for name, im in small.items(): im.save(OUT / f'{name}.png')
    bonsaber.save(ICONS / 'BonsaberBomber.png')


if __name__ == '__main__': main()
