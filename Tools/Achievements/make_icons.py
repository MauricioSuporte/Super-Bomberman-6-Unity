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
# The bosses of the Boss Rush, in the style of the first game on this console: round, shaded and with a thick outline.
# Only the left half. The right one is its mirror, and the light comes from the left.
BIG = {
    'BossRush': dict(tones=dict(k=(24, 16, 40), d=(24, 72, 128), m=(48, 120, 184), l=(104, 184, 232), w=(248, 248, 248), y=(248, 216, 40),
                                r=(216, 40, 32), o=(248, 144, 72), s=(96, 96, 120), g=(168, 168, 192), n=(56, 56, 80)), back=((40, 24, 72), (56, 40, 96)), half=[
        '..........kk', '.........kro', '.........krr', '..........kk', '......kkkkkg', '....kkllllll', '...klwwlllmm', '..klwwlllmmm',
        '..klwllmmmmm', '.kllllmmmmmm', '.kllmkkkkkkk', 'kklmknnnnnnn', 'sklmknyyynnn', 'gklmknywynnn', 'gklmknyyynnn', 'sklmkknnnnnk',
        'kkdmmkkkkkkk', '.kdmmmmmmmmm', '.kddmkkkkkkk', '..kddkwgkwgk', '...kdkggkggk', '....kkkkkkkk', '.....knsssss', '......kkkkkk']),
    'BossRushHard': dict(tones=dict(k=(32, 8, 16), d=(128, 16, 24), m=(200, 40, 32), l=(248, 112, 64), w=(248, 248, 232), y=(248, 224, 56),
                                    r=(248, 248, 248), o=(248, 176, 48), s=(144, 96, 24), g=(248, 208, 88), n=(56, 16, 32)), back=((72, 24, 16), (96, 40, 24)), half=[
        '...........k', '..k.......kg', '.kgk.....kgg', '.kgk....kkgs', '.kggk..kggkk', '..kgskkklmmm', '..ksskllllmm', '...kkllwllmm',
        '...klwwllmmm', '..kllwllmmmm', '..kllkmmmmmm', '..klmkkkmmmk', 'kkklmknykkkn', 'gsklmknyyykn', 'gskdmkknyyyn', 'kkkdmmkkkkkk',
        '..kddmmmmkdd', '..kgkkmmkmmm', '..kwgkkkkkkk', '...kwkwkwkwk', '...kkkkkkkkk', '....kdkwkwkw', '.....kdkkkkk', '......kkkkkk']),
    'NightmareDifficulty': dict(tones=dict(k=(16, 8, 40), d=(72, 40, 136), m=(152, 120, 208), l=(216, 200, 248), w=(255, 255, 255), y=(64, 248, 248),
                                           r=(24, 128, 200), o=(96, 72, 232), s=(56, 48, 184), g=(136, 176, 255), n=(16, 8, 40)), back=((24, 8, 56), (40, 16, 80)), half=[
        '...s.......s', '...so.....so', '.s..oo...sog', '.so.ogo..ogg', '..oosggosogw', '..ogokkkkkgw', '.soogkllllkk', '..ogklwwllll',
        '..okllwwllll', '...kllwlllll', '...klllllllm', '..kllkkkkllm', '..klknnnnkkm', '..klknyynnkm', '..klknyyynkm', '..kmmknnnkmm',
        '...kmmkkkmmk', '...kkdmmmmkk', '....kkdmmmmm', '.....kkmmmmm', '.....kkwkwkw', '......klklkl', '......kkkkkk', '............']),
}
LITTLE = {
    'BossRush': ['......kk', '.....kro', '......kk', '...kkkll', '..klwllm', '.klwllmm', '.kllmmmm', 'kklkkkkk', 'gklknyyn', 'gklknywn', 'kklkkkkk', '.kdmmmmm', '.kdkkkkk', '..kkwgkw', '...kkkkk', '........'],
    'BossRushHard': ['.k.....k', 'kgk...kg', 'kgk..kgg', 'kggkkkkk', '.kskllmm', '..klwllm', '..kllmmm', '.kkkkkmk', 'gkmknykk', 'gkdkknyn', '.kdmkkkk', '..kkmmkm', '..kwkkkk', '..kkwkwk', '...kkkkk', '........'],
    'NightmareDifficulty': ['.s....s.', '.so..sog', '..ogsogw', '.sokkkkg', '.ogklwll', '..klwwll', '..kllllm', '.klkkklm', '.klknykk', '.kmknyyk', '..kmkkmm', '..kkdmmk', '...kkmmm', '...kkwkw', '....kkkk', '........'],
}
FRAME = 4
# What belongs to the floor around the block of each arena, seen from the corners.
FLOOR = {12: lambda r, g, b: g > r + 12 and g > b + 8, 14: lambda r, g, b: g > r + 8 and g > b + 24, 15: lambda r, g, b: b > g + 30}


def framed(name): return Image.open(ICONS / f'{name}.png').convert('RGBA')


def boss(name, rows):
    side, tones = len(rows), BIG[name]['tones']
    im = Image.new('RGBA', (side, side))
    for y, line in enumerate(rows):
        for x, c in enumerate(line + line[::-1]):
            if c == '.': continue
            # The mirrored half stands in the shade.
            if x >= len(line) and x > side * 0.62: c = {'l': 'm', 'm': 'd', 'w': 'l'}.get(c, c) if name != 'NightmareDifficulty' or y < side * 0.8 else c
            im.putpixel((x, y), tones[c] + (255,))
    return im


def inside(back, thing=None):
    """A picture of 24x24 between the gold borders of the others."""
    frame, im = framed('Stage15'), Image.new('RGBA', (32, 32))
    for y in range(24):
        for x in range(24): im.putpixel((x + FRAME, y + FRAME), back(x, y))
    if thing: im.alpha_composite(thing, (16 - thing.width // 2, 16 - thing.height // 2))
    for y in range(32):
        for x in range(32):
            if min(x, y) < FRAME or max(x, y) > 31 - FRAME: im.putpixel((x, y), frame.getpixel((x, y)))
    return im


def boss_card(name):
    one, other = BIG[name]['back']
    return inside(lambda x, y: (other if (x + y) // 4 % 2 else one) + (255,), boss(name, BIG[name]['half']))


SHEET = 'Assets/Tiles/StageEditor/StageEditorTiles.png'
def cut(path, left, top, width=16, height=16): return Image.open(ROOT / path).convert('RGBA').crop((left, top, left + width, top + height))
def tiled(tile): return lambda x, y: tile.getpixel(((x + 4) % 16, (y + 4) % 16))
def half(im): return im.resize((im.width // 2, im.height // 2), Image.BOX)


def solid(im):
    """Shrinking leaves soft borders, which pixel art does not have."""
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = im.getpixel((x, y)); im.putpixel((x, y), (r, g, b, 255) if a > 127 else (0, 0, 0, 0))
    return im


def stages():
    """What each arena is known for, over its own floor: the framed picture and the small one."""
    balloon = cut('Assets/Sprites/Enemies/Baloom.png', 0, 0, 22, 28)
    balloon = balloon.crop(balloon.getbbox())
    ball = solid(cut('Assets/Sprites/StageAssets/World 3/3-5/SnowBall.png', 0, 0, 32, 32).resize((20, 20), Image.BOX))
    mushroom, pole = cut(SHEET, 64, 336), cut(SHEET, 432, 224)
    coral = cut(SHEET, 112, 288, 48, 16)
    farmer = cut('Assets/Tiles/BattleMode/17/Tractor.png', 0, 0, 22, 27)
    boiler, volcano = cut('Assets/Tiles/BattleMode/BM18.png', 32, 32, 48, 48), cut('Assets/Tiles/BattleMode/BM19.png', 32, 32, 48, 48)
    worm = cut('Assets/Tiles/BattleMode/BM21.png', 44, 72, 24, 24)
    green, ice, metal = cut('Assets/Tiles/StageEditor/CastleTiles.png', 32, 16), cut(SHEET, 0, 224), cut(SHEET, 160, 224)
    def picture(im): return lambda x, y: im.getpixel((x, y))
    big = {16: inside(tiled(cut(SHEET, 32, 336)), mushroom), 17: inside(tiled(cut(SHEET, 144, 336)), farmer.crop((0, 3, 22, 27))),
           18: inside(picture(solid(half(boiler)))), 19: inside(picture(solid(half(volcano)))), 20: inside(tiled(cut('Assets/Tiles/BattleMode/BM20.png', 40, 40)), coral.crop((24, 0, 48, 16))),
           21: inside(picture(worm)), 22: inside(tiled(ice), ball), 23: inside(tiled(metal), pole), 24: inside(tiled(green), balloon)}
    small = {16: mushroom, 17: farmer.crop((3, 2, 19, 18)), 18: solid(half(boiler.crop((8, 6, 40, 38)))), 19: solid(half(volcano.crop((8, 6, 40, 38)))), 20: coral.crop((27, 0, 43, 16)),
             21: worm.crop((4, 1, 20, 17)), 22: ball.resize((16, 16), 0), 23: pole, 24: balloon.crop((0, 0, 16, 16))}
    return big, small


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
    arenas, tokens = stages()
    big = {name: boss_card(name) for name in BIG} | {f'Stage{stage}': im for stage, im in arenas.items()}
    small = {name: boss(name, rows) for name, rows in LITTLE.items()} | {f'Stage{stage}': im for stage, im in tokens.items()} | {'Hardcore': heart()} | {f'Stage{stage}': block(stage) for stage in range(11, 16)} | {name: portrait(name) for name in CHARACTERS}
    bonsaber = character('BonsaberBomber')
    if len(sys.argv) > 1:
        view = Image.new('RGBA', (1600, 620), (72, 128, 80, 255))
        for n, im in enumerate(big.values()): view.alpha_composite(im.resize((192, 192), 0), (n % 8 * 198 + 5, n // 8 * 198 + 5))
        for n, im in enumerate(small.values()): view.alpha_composite(im.resize((64, 64), 0), (n % 22 * 70 + 5, 410 + n // 22 * 70))
        view.save(sys.argv[1])
        if len(sys.argv) > 2: return
    OUT.mkdir(exist_ok=True)
    for name, im in small.items(): im.save(OUT / f'{name}.png')
    for name, im in big.items(): im.save(ICONS / f'{name}.png')
    bonsaber.save(ICONS / 'BonsaberBomber.png')


if __name__ == '__main__': main()
