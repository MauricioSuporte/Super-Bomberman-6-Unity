"""Draws the template art of the roguelike mode: one sheet of icons and the fifteen fused bombs.

Run: python Tools/Roguelike/make_art.py [preview.png]
The artists may paint over the results. The sizes and the order of the cells are what the game reads
(RogueArt.cs and RogueBombs.cs), and `icon` of every relic in content.json is written from RELICS."""
import json, sys
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'Assets/Resources/Roguelike'
ITEMS = Image.open(ROOT / 'Assets/Resources/Sprites/BombItems/Itens.png').convert('RGBA')
DARK = (24, 16, 32, 255)
C = dict(k=(24, 16, 32), w=(250, 250, 244), g=(150, 156, 172), d=(84, 88, 108), r=(224, 48, 48), m=(140, 24, 44), o=(248, 136, 32),
         y=(255, 220, 64), n=(120, 72, 40), t=(214, 160, 100), l=(112, 208, 64), e=(40, 136, 64), b=(64, 144, 248), a=(136, 216, 255),
         u=(40, 64, 168), p=(168, 80, 224), v=(92, 40, 140), i=(255, 160, 184))


def cell(column, row):
    return ITEMS.crop((column * 16, row * 16, column * 16 + 16, row * 16 + 16))


class Icon:
    """A 16x16 picture made of simple shapes. The dark line around it comes in the end."""

    def __init__(self):
        self.im = Image.new('RGBA', (16, 16))
        self.d = ImageDraw.Draw(self.im)

    def el(self, x0, y0, x1, y1, c): self.d.ellipse((x0, y0, x1, y1), fill=C[c]); return self
    def box(self, x0, y0, x1, y1, c): self.d.rectangle((x0, y0, x1, y1), fill=C[c]); return self
    def line(self, *p, c='w', w=1): self.d.line(p, fill=C[c], width=w); return self
    def poly(self, *p, c='w'): self.d.polygon(p, fill=C[c]); return self
    def dot(self, c, *p):
        for x, y in p: self.im.putpixel((x, y), C[c] + (255,))
        return self
    def ring(self, x0, y0, x1, y1, c, w=1): self.d.ellipse((x0, y0, x1, y1), outline=C[c], width=w); return self
    def paste(self, picture, x=0, y=0): self.im.alpha_composite(picture, (x, y)); return self

    def done(self, line=True):
        if not line: return self.im
        source, result = self.im.load(), self.im.copy()
        for y in range(16):
            for x in range(16):
                if source[x, y][3]: continue
                if any(0 <= x + a < 16 and 0 <= y + b < 16 and source[x + a, y + b][3] for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    result.putpixel((x, y), DARK)
        return result


def flame(i, x, y, hot='y', cold='o'):
    return i.poly((x, y - 4), (x + 2, y), (x + 1, y + 2), (x - 1, y + 2), (x - 2, y), c=cold).dot(hot, (x, y), (x, y + 1))


def bomb(i, x0, y0, x1, y1, c='d'):
    return i.el(x0, y0, x1, y1, c).dot('w', (x0 + 2, y0 + 2)).dot('g', (x0 + 3, y0 + 2), (x0 + 2, y0 + 3))


def heart(i, x, y, c='r'):
    return i.el(x, y, x + 4, y + 4, c).el(x + 4, y, x + 8, y + 4, c).poly((x, y + 3), (x + 8, y + 3), (x + 4, y + 8), c=c).dot('w', (x + 2, y + 1))


RELICS = {
    'rude_welcome': lambda i: i.box(1, 5, 14, 12, 'r').box(2, 6, 13, 11, 'm').el(5, 6, 10, 11, 'k').line(1, 13, 1, 13, c='y').dot('y', (3, 13), (5, 13), (7, 13), (9, 13), (11, 13), (13, 13)),
    'bear_hug': lambda i: i.el(3, 6, 12, 14, 'n').el(5, 8, 10, 13, 't').el(1, 3, 4, 7, 'n').el(5, 1, 7, 5, 'n').el(9, 1, 11, 5, 'n').el(12, 3, 14, 7, 'n'),
    'steel_toe': lambda i: i.box(4, 2, 8, 10, 'n').box(4, 8, 13, 12, 'n').el(9, 7, 14, 12, 'g').dot('w', (11, 8), (12, 8)).box(3, 13, 14, 13, 'k').dot('y', (7, 4), (7, 6), (7, 8)),
    'one_bomb_vow': lambda i: bomb(i.ring(1, 4, 14, 14, 'n', 2), 4, 3, 11, 10).dot('y', (12, 2)).line(10, 4, 12, 3, c='o').dot('y', (8, 14), (4, 13), (12, 13)),
    'domino_fuse': lambda i: flame(i.box(3, 5, 11, 14, 'w').line(3, 9, 11, 9, c='g').dot('k', (5, 7), (9, 7), (5, 12), (7, 11), (9, 12)), 12, 4),
    'short_temper': lambda i: flame(bomb(i, 2, 4, 13, 14, 'r'), 9, 4).line(4, 7, 6, 8).line(11, 7, 9, 8).line(5, 12, 10, 12, c='k').dot('k', (6, 9), (9, 9)),
    'can_opener': lambda i: i.el(2, 7, 11, 14, 'g').box(2, 11, 11, 13, 'd').line(6, 3, 13, 9, c='r', w=2).el(9, 6, 13, 10, 'w').dot('k', (11, 8)),
    'spring_fist': lambda i: i.el(6, 1, 14, 9, 'r').box(6, 6, 9, 10, 'm').dot('w', (9, 3), (10, 3)).line(6, 10, 2, 11, 6, 12, 2, 13, 6, 14, c='g'),
    'saddle_bells': lambda i: i.el(1, 2, 14, 10, 'n').el(4, 0, 11, 5, 't').el(2, 9, 6, 13, 'y').el(9, 9, 13, 13, 'y').dot('k', (4, 13), (11, 13)),
    'golden_slug': lambda i: i.el(1, 9, 14, 13, 'y').el(3, 3, 10, 11, 'o').ring(5, 5, 8, 9, 'y').line(12, 10, 12, 5, c='y').line(14, 10, 14, 6, c='y').dot('k', (12, 5), (14, 6)),
    'four_leaf_fuse': lambda i: flame(i.el(2, 2, 7, 7, 'l').el(7, 2, 12, 7, 'l').el(2, 6, 7, 11, 'l').el(7, 6, 12, 11, 'l').line(7, 7, 9, 14, c='e'), 12, 12).dot('e', (7, 6), (6, 7), (8, 7), (7, 8)),
    'last_candle': lambda i: flame(i.box(4, 9, 11, 14, 'w').box(4, 9, 5, 11, 'g').dot('w', (3, 13), (12, 12), (12, 13)), 8, 6, 'w', 'r'),
    'soap_bubble': lambda i: heart(i.el(1, 1, 14, 14, 'a').ring(1, 1, 14, 14, 'p').ring(2, 2, 13, 13, 'w'), 4, 5),
    'cactus_cape': lambda i: i.poly((5, 2), (10, 2), (14, 14), (1, 14), c='e').line(8, 3, 8, 13, c='l').dot('w', (4, 7), (11, 7), (3, 11), (12, 11), (6, 5), (9, 9), (6, 12)).box(6, 1, 9, 2, 'y'),
    'long_goodbye': lambda i: i.line(2, 13, 9, 6, c='y', w=3).el(8, 3, 11, 6, 'o').poly((10, 1), (15, 2), (13, 5), (15, 8), (11, 6), c='w'),
    'crown_biter': lambda i: i.poly((2, 4), (5, 8), (8, 2), (11, 8), (14, 4), (13, 13), (3, 13), c='y').box(3, 11, 13, 13, 'o').dot('r', (5, 12), (8, 12), (11, 12)).el(11, 5, 15, 9, 'y').im and _bite(i),
    'throne_termite': lambda i: i.box(3, 1, 12, 10, 'r').box(5, 3, 10, 8, 'm').box(2, 10, 13, 12, 'y').box(3, 13, 4, 14, 'y').box(11, 13, 12, 14, 'y').el(8, 8, 14, 12, 't').dot('k', (13, 9)),
    'ember_jar': lambda i: i.box(4, 2, 11, 3, 'n').el(2, 4, 13, 14, 'a').el(4, 8, 11, 13, 'r').el(5, 9, 10, 12, 'o').dot('y', (7, 10), (8, 11), (6, 7), (10, 6)),
    'snow_globe': lambda i: i.el(2, 1, 13, 11, 'a').box(3, 11, 12, 14, 'n').el(6, 5, 10, 9, 'u').dot('w', (4, 5), (8, 3), (11, 5), (5, 8), (11, 8), (7, 6)),
    'butterfly_mitts': lambda i: i.el(1, 2, 7, 8, 'b').el(8, 2, 14, 8, 'b').el(2, 7, 7, 13, 'a').el(8, 7, 13, 13, 'a').box(7, 4, 8, 12, 'u').dot('w', (3, 4), (12, 4)),
    'powder_line': lambda i: bomb(bomb(bomb(i.line(1, 13, 14, 2, c='y'), 0, 9, 5, 14), 5, 5, 10, 10), 10, 1, 15, 6),
    'ghost_slippers': lambda i: i.el(1, 5, 7, 13, 'w').el(8, 3, 14, 11, 'w').dot('p', (3, 8), (5, 8), (10, 6), (12, 6), (4, 10), (11, 8)).dot('a', (1, 14), (3, 14), (9, 12), (11, 12), (13, 12)),
    'loaded_die': lambda i: i.poly((7, 1), (14, 6), (9, 14), (2, 9), c='r').dot('k', (7, 4), (11, 7), (8, 11), (5, 8), (8, 7)).dot('i', (6, 3), (5, 4)),
    'twin_clutch': lambda i: bomb(bomb(i.el(2, 5, 13, 14, 'w'), 1, 2, 7, 8), 8, 2, 14, 8).line(2, 9, 4, 10, 6, 9, 8, 10, 10, 9, 13, 10, c='g'),
    'siege_candle': lambda i: flame(i.box(6, 5, 9, 11, 'w').box(1, 10, 14, 11, 'n').el(1, 10, 5, 14, 't').el(10, 10, 14, 14, 't').dot('k', (3, 12), (12, 12)), 8, 4),
    'picnic_basket': lambda i: heart(i.ring(3, 2, 12, 12, 'n').box(1, 8, 14, 14, 't').line(1, 10, 14, 10, c='n').line(1, 12, 14, 12, c='n'), 4, 3),
    'cracked_mirror': lambda i: i.box(7, 10, 8, 14, 'n').el(2, 0, 13, 11, 'y').el(4, 2, 11, 9, 'p').line(6, 2, 8, 5, 6, 7, 9, 9, c='w'),
    'bottomless_bag': lambda i: i.el(1, 5, 14, 14, 'n').box(5, 2, 10, 6, 't').el(4, 6, 11, 12, 'k').dot('y', (6, 8), (9, 10)).dot('w', (8, 7), (6, 11), (10, 8)).line(4, 5, 11, 5, c='y'),
    'spare_halo': lambda i: i.ring(1, 2, 13, 8, 'y', 2).line(11, 7, 11, 9, c='g').box(9, 10, 14, 14, 'w').dot('r', (11, 11), (11, 13), (12, 12)),
    'mole_map': lambda i: i.poly((1, 3), (6, 1), (10, 3), (14, 1), (14, 12), (10, 14), (6, 12), (1, 14), c='t').line(3, 11, 6, 8, 8, 9, 10, 5, c='r').line(10, 3, 12, 5, c='m').line(12, 3, 10, 5, c='m'),
    'dragon_canister': lambda i: i.box(2, 4, 11, 14, 'r').box(4, 2, 8, 3, 'm').line(3, 6, 9, 12, c='m').el(9, 4, 14, 9, 'e').dot('w', (11, 8), (13, 8)).dot('y', (12, 5), (15, 7)).dot('o', (15, 8)),
    'needle_pin': lambda i: i.el(1, 4, 11, 14, 'w').el(2, 5, 10, 13, 'r').el(4, 7, 8, 11, 'w').dot('r', (6, 9)).line(6, 9, 13, 2, c='g').el(12, 1, 14, 3, 'y'),
    'steam_core': lambda i: i.el(2, 3, 13, 14, 'r').im and _half(i),
}


def _bite(i):
    for x, y in ((14, 5), (15, 6), (14, 7), (13, 6), (15, 5), (15, 7), (14, 6), (13, 7), (15, 8), (14, 8)): i.im.putpixel((x, y), (0, 0, 0, 0))
    return i


def _half(i):
    for y in range(16):
        for x in range(8, 16):
            if i.im.getpixel((x, y))[3]: i.im.putpixel((x, y), C['b'] + (255,))
    return i.dot('y', (5, 7), (4, 9), (6, 11)).dot('w', (10, 6), (11, 9), (9, 11), (5, 1), (10, 0), (7, 1))


def portal(frame):
    i = Icon()
    # A stone ring with light that turns inside.
    i.el(0, 1, 15, 15, 'd').el(1, 1, 14, 14, 'g').el(2, 3, 13, 14, 'v')
    tones = 'poyw'
    for n in range(4):
        r = 5 - n
        i.el(8 - r, 8 - r, 7 + r, 8 + r, tones[(n + frame) % 4] if n else 'p')
    return i.done()


def marks():
    result = {70 + f: portal(f) for f in range(4)}
    I = Icon
    # The rival at the end of a world: a bomber head under a golden crown.
    result[74] = (I().poly((2, 0), (5, 4), (8, 0), (10, 4), (13, 0), (13, 6), (2, 6), c='y').box(2, 5, 13, 6, 'o').dot('r', (4, 5), (7, 5), (8, 5), (11, 5))
                  .el(1, 6, 14, 14, 'r').box(3, 9, 12, 12, 't').box(5, 9, 6, 11, 'k').box(9, 9, 10, 11, 'k').dot('w', (5, 9), (9, 9))
                  .dot('k', (3, 8), (4, 8), (11, 8), (12, 8)).done())
    result[75] = I().ring(4, 1, 11, 9, 'g', 2).box(3, 7, 12, 14, 'y').box(3, 12, 12, 14, 'o').dot('k', (7, 9), (8, 9), (7, 10), (8, 10), (7, 11)).done()
    result[76] = I().poly((8, 0), (10, 6), (15, 8), (10, 9), (8, 15), (6, 9), (1, 8), (6, 6), c='y').poly((8, 4), (9, 7), (11, 8), (9, 8), (8, 11), (7, 8), (5, 8), (7, 7), c='w').done()
    # Bigger blasts: a bomb inside a burst.
    burst = I().poly((8, 0), (10, 3), (14, 1), (13, 5), (15, 8), (13, 10), (14, 14), (10, 13), (8, 15), (5, 13), (1, 14), (3, 10), (0, 8), (3, 5), (1, 1), (5, 3), c='r')
    burst.poly((8, 2), (12, 4), (13, 8), (12, 12), (8, 13), (4, 12), (2, 8), (4, 4), c='o')
    result[77] = bomb(burst, 4, 4, 11, 11, 'u').line(9, 6, 9, 10, c='y').line(7, 8, 11, 8, c='y').done()
    result[78] = cell(32 + 6, 6)
    result[79] = I().box(1, 6, 14, 13, 'n').el(1, 2, 14, 9, 't').box(1, 7, 14, 7, 'y').box(6, 6, 9, 10, 'y').dot('k', (7, 8), (8, 8), (7, 9)).box(1, 13, 14, 13, 'm').done()
    result[80] = Image.new('RGBA', (16, 16), (255, 255, 255, 255))
    frame = Image.new('RGBA', (16, 16)); ImageDraw.Draw(frame).rectangle((0, 0, 15, 15), outline=(255, 255, 255, 255)); result[81] = frame
    for f in range(2):
        warn = I(); warn.ring(1 + f, 1 + f, 14 - f, 14 - f, 'r', 2).line(8, 3 + f, 8, 12 - f, c='y').line(3 + f, 8, 12 - f, 8, c='y').dot('w', (8, 8)); result[82 + f] = warn.done(False)
    frost = I()
    for p in ((8, 1, 8, 14), (2, 4, 14, 11), (2, 11, 14, 4)): frost.line(*p, c='a', w=2)
    result[84] = frost.dot('w', (8, 7), (7, 8), (8, 8), (7, 7)).done()
    shield = I().ring(0, 0, 15, 15, 'a').ring(1, 1, 14, 14, 'b'); shield.dot('w', (4, 3), (3, 4), (5, 3), (3, 5)); result[85] = shield.done(False)
    result[86] = I().poly((8, 14), (2, 7), (5, 7), (5, 1), (11, 1), (11, 7), (14, 7), c='y').done()
    result[87] = I().el(1, 3, 14, 13, 'v').el(3, 5, 12, 11, 'w').el(5, 5, 10, 11, 'p').box(7, 5, 8, 11, 'k').dot('w', (6, 6)).done()
    result[88] = I().el(0, 8, 15, 15, 'd').el(1, 8, 14, 13, 'g').el(3, 9, 12, 12, 'w').done()
    result[89] = I().poly((8, 0), (10, 5), (15, 6), (11, 9), (13, 15), (8, 11), (3, 15), (5, 9), (1, 6), (6, 5), c='y').dot('w', (8, 4), (7, 6)).done()
    for n, place in enumerate(((20, 2), (20, 1), (22, 2), (24, 0), (26, 4), (22, 1))): result[90 + n] = cell(*place)
    # An elite: a horned mask with teeth.
    result[96] = (I().poly((0, 1), (3, 3), (5, 7), (2, 7), c='w').poly((15, 1), (12, 3), (10, 7), (13, 7), c='w').el(2, 4, 13, 14, 'p').el(4, 5, 11, 10, 'v')
                  .poly((3, 7), (7, 9), (4, 10), c='y').poly((12, 7), (8, 9), (11, 10), c='y').dot('k', (5, 8), (10, 8), (5, 9), (10, 9))
                  .box(5, 12, 10, 13, 'k').dot('w', (5, 12), (7, 12), (8, 12), (10, 12)).done())
    result[97] = I().line(2, 8, 6, 12, 13, 3, c='l', w=3).done()
    result[98] = I().box(2, 2, 13, 13, 'm').box(4, 2, 13, 11, 'r').box(3, 12, 12, 13, 'w').el(6, 4, 11, 9, 'y').done()
    result[99] = I().line(4, 14, 9, 7, c='n', w=2).poly((5, 3), (9, 1), (14, 6), (12, 9), c='g').dot('w', (8, 3), (9, 4)).done()
    return result


# Colors of each kind, from dark to light, and the mark it leaves on a fused bomb.
KINDS = ['Power', 'Pierce', 'Control', 'Rubber', 'Magnet', 'Search']
TONES = {
    'Power': [(60, 24, 16), (176, 48, 24), (248, 128, 40), (255, 216, 120)],
    'Pierce': [(16, 24, 88), (32, 72, 200), (64, 136, 248), (176, 224, 255)],
    'Control': [(24, 40, 64), (40, 96, 120), (72, 176, 176), (192, 248, 232)],
    'Rubber': [(72, 72, 88), (136, 140, 156), (208, 212, 220), (255, 255, 255)],
    'Magnet': [(88, 16, 32), (184, 32, 56), (240, 72, 88), (255, 184, 184)],
    'Search': [(24, 24, 32), (52, 52, 68), (96, 96, 120), (176, 176, 200)],
}


def mark(d, kind, cx, cy, r):
    if kind == 'Power':      # The letter P.
        d.line((cx - 1, cy - 2, cx - 1, cy + 3), fill=(255, 232, 80)); d.rectangle((cx - 1, cy - 2, cx + 2, cy + 1), outline=(255, 232, 80))
    elif kind == 'Pierce':   # Gold spikes out of the sides.
        for a, b in ((-1, 0), (1, 0), (0, 1)):
            x, y = cx + a * r, cy + b * r
            d.polygon([(x + b * 2, y + a * 2), (x - b * 2, y - a * 2), (x + a * 2, y + b * 2)], fill=(255, 208, 48))
    elif kind == 'Control':  # An aerial with a lamp.
        d.line((cx - 3, cy - r + 1, cx - 3, cy - r - 2), fill=(230, 236, 240)); d.point((cx - 3, cy - r - 2), fill=(255, 64, 64))
        d.rectangle((cx - 2, cy + 1, cx + 2, cy + 2), fill=(255, 224, 96)); d.point((cx, cy + 1), fill=(200, 40, 40))
    elif kind == 'Rubber':   # Two pale bands.
        d.arc((cx - r + 1, cy - 1, cx + r - 1, cy + 4), 10, 170, fill=(255, 255, 255)); d.arc((cx - r + 1, cy + 1, cx + r - 1, cy + 6), 10, 170, fill=(200, 208, 220))
    elif kind == 'Magnet':   # Poles.
        d.rectangle((cx - r, cy + 1, cx - r + 1, cy + 3), fill=(240, 244, 255)); d.rectangle((cx + r - 1, cy + 1, cx + r, cy + 3), fill=(240, 244, 255))
        d.arc((cx - 3, cy - 3, cx + 3, cy + 3), 180, 360, fill=(240, 244, 255))
    else:                    # One eye that looks for somebody.
        d.ellipse((cx - 2, cy - 1, cx + 2, cy + 2), fill=(255, 255, 255)); d.rectangle((cx, cy, cx + 1, cy + 1), fill=(216, 24, 40))


def fused(one, two, size):
    """One half of each kind, split by a slanted seam that glows, with both marks."""
    im = Image.new('RGBA', (16, 16)); r = [7, 6, 5][size]; cx, cy = 7, 9
    for y in range(16):
        for x in range(16):
            dx, dy = x - cx, y - cy
            if dx * dx + dy * dy > r * r + 1: continue
            tones = TONES[one] if dx + dy * 0.35 < 0 else TONES[two]
            light = -(dx + dy) / r
            im.putpixel((x, y), tones[3 if light > 1.05 else 2 if light > 0.1 else 1 if light > -0.95 else 0] + (255,))
    d = ImageDraw.Draw(im)
    d.line((cx + 2, cy - r + 1, cx - 2, cy + r - 1), fill=(255, 244, 184))
    for kind in (one, two):  # Marks on the body stay on their own half when both need it.
        body = kind in ('Power', 'Control', 'Search')
        both = one in ('Power', 'Control', 'Search') and two in ('Power', 'Control', 'Search')
        mark(d, kind, cx + ((-3 if kind == one else 3) if body and both else 0), cy, r)
    d.line((cx + 3, cy - r, cx + 5, cy - r - 1), fill=(120, 80, 48))
    spark = [(255, 255, 255), (255, 224, 64), (255, 128, 32)][size]
    for x, y in ((cx + 6, cy - r - 2), (cx + 6, cy - r - 1), (cx + 7, cy - r - 1)):
        if 0 <= x < 16 and 0 <= y < 16: im.putpixel((x, y), spark + (255,))
    i = Icon(); i.im = im
    return i.done()




def bare(column, row, through_all=False):
    """An item without its square: what stands over the doors. The colour of the corner goes away, or all up to the dark outline."""
    im = cell(column, row).convert('RGBA'); px = im.load()
    solid = [(x, y) for x in range(16) for y in range(16) if px[x, y][3]]
    x0, y0, x1, y1 = min(x for x, _ in solid), min(y for _, y in solid), max(x for x, _ in solid), max(y for _, y in solid)
    ground = {px[x, y][:3] for x in (x0, x1) for y in (y0, y1) if px[x, y][3] and sum(px[x, y][:3]) > 200}
    if not through_all:
        for x, y in solid:
            if px[x, y][:3] in ground: px[x, y] = (0, 0, 0, 0)
        return im
    seen, queue = set(), [(x, y) for y in range(y0, y1 + 1) for x in range(x0, x1 + 1) if x in (x0, x1) or y in (y0, y1)]
    while queue:
        x, y = queue.pop()
        if not (x0 <= x <= x1 and y0 <= y <= y1) or (x, y) in seen or px[x, y][3] and sum(px[x, y][:3]) < 200: continue
        seen.add((x, y)); px[x, y] = (0, 0, 0, 0); queue += [(x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)]
    return im


def skull():
    """The Skull of the Battle Mode without its square, for the doors that lead to danger."""
    im = Image.open(ROOT / 'Assets/Sprites/Itens/SkullItem.png').convert('RGBA').crop((0, 0, 16, 16)); px = im.load()
    square = {px[0, 0], px[1, 1]}  # The border and the ground. The eyes are of another red.
    for y in range(16):
        for x in range(16):
            if px[x, y] in square: px[x, y] = (0, 0, 0, 0)
    return im


def main():
    sheet = Image.new('RGBA', (160, 224))
    def put(index, picture): sheet.alpha_composite(picture, (index % 10 * 16, index // 10 * 16))
    for row in range(7):
        for column in range(10): put(row * 10 + column, cell(32 + column, row))
    for index, picture in marks().items(): put(index, picture)
    content = json.loads((OUT / 'content.json').read_text(encoding='utf8'))
    names = [item['id'] for item in content['relics']]
    missing = [name for name in names if name not in RELICS]
    if missing: print('No drawing for', missing)
    for n, item in enumerate(content['relics']):
        if n >= 33: raise SystemExit('The sheet has room for 33 relics, the last seven cells are the signs of the doors')
        draw = RELICS.get(item['id'])
        if draw: put(100 + n, draw(Icon()).done())
        item['icon'] = f'{(100 + n) % 10},{(100 + n) // 10}' if draw else ''
    (OUT / 'content.json').write_text(json.dumps(content, ensure_ascii=False, indent=1) + '\n', encoding='utf8', newline='\n')
    for n, (column, row) in enumerate(((32, 0), (33, 0), (34, 0), (33, 1))): put(133 + n, bare(column, row, row == 1))
    put(137, marks()[77]); put(138, bare(38, 6, True)); put(139, skull())
    sheet.save(OUT / 'RogueSheet.png')
    bombs = Image.new('RGBA', (48, 240)); row = 0
    for a in range(6):
        for b in range(a + 1, 6):
            for size in range(3): bombs.alpha_composite(fused(KINDS[a], KINDS[b], size), (size * 16, row * 16))
            row += 1
    bombs.save(OUT / 'FusedBombs.png')
    if len(sys.argv) > 1:
        view = Image.new('RGBA', (160 + 8 + 48, 240), (72, 128, 80, 255))
        view.alpha_composite(sheet, (0, 0)); view.alpha_composite(bombs, (168, 0))
        view.resize((view.width * 4, view.height * 4), 0).save(sys.argv[1])


if __name__ == '__main__': main()
