"""Draws the template art of the roguelike mode: one sheet of icons and the fused bombs.

Run: python Tools/Roguelike/make_art.py [preview.png]
The artists may paint over the results. The sizes and the order of the cells are what the game reads
(RogueArt.cs and RogueBombs.cs), and `icon` of every relic and curse in content.json is written from RELICS and CURSES."""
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


# ----- Items of this mode, painted like the ones of the game: dark outline, three tones with light from the top left, flat ground.

INK = (32, 32, 36, 255)
RAMPS = {  # Light, middle, dark.
    'r': ((248, 136, 112), (224, 48, 48), (144, 20, 44)), 'o': ((255, 204, 96), (248, 136, 32), (192, 72, 16)), 'y': ((255, 250, 176), (252, 208, 48), (208, 136, 16)),
    'n': ((200, 144, 88), (144, 88, 44), (88, 48, 28)), 't': ((255, 232, 184), (228, 180, 120), (172, 116, 72)), 'l': ((208, 255, 128), (120, 212, 56), (56, 144, 48)),
    'e': ((104, 208, 120), (40, 144, 72), (16, 88, 56)), 'b': ((144, 208, 255), (64, 128, 232), (32, 64, 160)), 'a': ((232, 255, 255), (136, 224, 248), (72, 152, 216)),
    'u': ((112, 152, 232), (56, 72, 152), (24, 32, 88)), 'p': ((232, 168, 255), (168, 80, 224), (96, 36, 152)), 'g': ((240, 244, 252), (168, 176, 196), (104, 108, 136)),
    'd': ((136, 144, 168), (76, 80, 100), (44, 44, 60)), 'w': ((255, 255, 255), (232, 236, 248), (176, 184, 212)), 'i': ((255, 224, 232), (255, 152, 184), (208, 80, 128)),
    'k': ((60, 60, 72), (32, 32, 36), (32, 32, 36)),
}


class Item:
    """14x14 pixels of ground with a thing on it. Every piece gets its own dark line where it covers another one."""

    def __init__(self):
        self.px = {}

    def _lay(self, cells, ramp, flat=False):
        light, middle, dark = RAMPS[ramp]
        if not flat:
            for x, y in cells:
                for at in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
                    if at not in cells and self.px.get(at) not in (None, INK[:3]): self.px[at] = INK[:3]
        for x, y in cells:
            up, down = (x - 1, y) not in cells or (x, y - 1) not in cells, (x + 1, y) not in cells or (x, y + 1) not in cells
            self.px[x, y] = middle if flat else dark if down and not (up and (x + 1, y) in cells) else light if up else middle
        return self

    @staticmethod
    def _mask(kind, points, width=1):
        im = Image.new('1', (16, 16)); d = ImageDraw.Draw(im)
        if kind == 'line': d.line(points, fill=1, width=width)
        elif kind == 'ring': d.ellipse(points, outline=1, width=width)
        else: getattr(d, kind)(points, fill=1)
        return {(x, y) for x in range(16) for y in range(16) if im.getpixel((x, y))}

    def el(self, x0, y0, x1, y1, c): return self._lay(self._mask('ellipse', (x0, y0, x1, y1)), c)
    def bx(self, x0, y0, x1, y1, c): return self._lay(self._mask('rectangle', (x0, y0, x1, y1)), c)
    def po(self, c, *p): return self._lay(self._mask('polygon', p), c)
    def ring(self, x0, y0, x1, y1, c, w=2): return self._lay(self._mask('ring', (x0, y0, x1, y1), w), c)
    def bar(self, c, *p, w=2): return self._lay(self._mask('line', p, w), c)
    def ln(self, c, *p): return self._lay(self._mask('line', p), c, True)     # A drawn line, without a shade of its own.
    def flat(self, x0, y0, x1, y1, c): return self._lay(self._mask('rectangle', (x0, y0, x1, y1)), c, True)
    def hi(self, *p): return self._dots((255, 255, 255), p)
    def ink(self, *p): return self._dots(INK[:3], p)
    def dot(self, c, *p): return self._dots(RAMPS[c][1], p)
    def lit(self, c, *p): return self._dots(RAMPS[c][0], p)

    def _dots(self, colour, places):
        for place in places: self.px[place] = colour
        return self

    def cut(self, *places):
        for place in places: self.px.pop(place, None)
        return self

    def bomb(self, x0, y0, x1, y1, c='u', fuse=True):
        self.el(x0, y0, x1, y1, c); r = (x1 - x0) // 2
        self.hi((x0 + max(1, r - 2), y0 + max(1, r - 2)))
        if r > 2: self.lit('a', (x0 + r - 1, y0 + r - 2), (x0 + r - 2, y0 + r - 1))
        if fuse: self.ink((x1 - 1, y0)).dot('y', (x1, y0 - 1)).hi((x1 + 1, y0 - 2))
        return self

    def heart(self, x, y, c='r', s=3):
        """Two humps and a point, 2*s+1 wide."""
        cells = {(x + a, y + b) for a in range(2 * s + 1) for b in range(2 * s + 1)
                 if (b >= 1 or a not in (0, s, 2 * s)) and (b < s or abs(a - s) <= 2 * s - b)}
        self._lay(cells, c); return self.hi((x + 1, y + 1))

    def flame(self, x, y, s=1, c='o'):
        self.po(c, (x, y - 2 * s - 1), (x + s + 1, y), (x + s, y + s), (x - s, y + s), (x - s - 1, y))
        return self.lit('y', (x, y), (x, y + s - 1 if s > 1 else y))

    def done(self, ground=None):
        """The outline, and the ground under it. Without a ground it is only the thing itself."""
        im = Image.new('RGBA', (16, 16))
        if ground: ImageDraw.Draw(im).rectangle((1, 1, 14, 14), fill=ground)
        edge = 1 if ground else 0
        for x, y in self.px:
            for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                at = (x + a, y + b)
                if at not in self.px and edge <= at[0] <= 15 - edge and edge <= at[1] <= 15 - edge: im.putpixel(at, INK)
        for (x, y), colour in self.px.items():
            if edge <= x <= 15 - edge and edge <= y <= 15 - edge: im.putpixel((x, y), colour + (255,))
        return im


# The ground says how rare a relic is, and which side of a deal a curse stands on.
GROUNDS = {1: (168, 236, 64, 255), 2: (96, 168, 240, 255), 3: (255, 168, 56, 255), 'boon': (120, 80, 184, 255), 'bane': (240, 96, 40, 255)}

RELICS = {
    'rude_welcome': lambda i: i.po('r', (4, 5), (13, 5), (11, 11), (2, 11)).po('o', (6, 7), (10, 7), (9, 9), (5, 9)).dot('y', (2, 12), (4, 12), (6, 12), (8, 12), (10, 12)).ink((3, 12), (5, 12), (7, 12), (9, 12)).bar('g', 9, 2, 12, 4, w=2),
    'bear_hug': lambda i: i.el(2, 2, 5, 5, 'n').el(10, 2, 13, 5, 'n').el(2, 3, 13, 13, 'n').el(5, 8, 10, 12, 't').ink((5, 6), (10, 6), (7, 8), (8, 8), (6, 11), (7, 11), (8, 11), (9, 11)).hi((5, 5), (10, 5)),
    'steel_toe': lambda i: i.po('n', (3, 2), (8, 2), (8, 7), (11, 9), (11, 12), (3, 12)).el(8, 7, 13, 12, 'g').bx(2, 12, 13, 13, 'd').dot('y', (7, 4), (7, 6)).lit('t', (6, 4), (6, 6)).hi((10, 8)),
    'one_bomb_vow': lambda i: i.ring(2, 5, 13, 13, 'y').bomb(4, 4, 11, 11).dot('r', (7, 13), (8, 13)),
    'domino_fuse': lambda i: i.po('w', (3, 4), (9, 3), (11, 12), (5, 13)).ln('g', 4, 8, 9, 7).ink((5, 5), (7, 6), (6, 10), (8, 9), (8, 11)).flame(12, 5),
    'short_temper': lambda i: i.el(2, 4, 13, 13, 'r').ink((4, 6), (5, 7), (11, 6), (10, 7), (6, 11), (7, 10), (8, 10), (9, 11), (5, 8), (10, 8)).hi((4, 8), (9, 8)).flame(8, 4),
    'can_opener': lambda i: i.el(2, 7, 10, 13, 'g').flat(4, 9, 8, 10, 'o').bar('r', 7, 5, 12, 11, w=3).el(4, 2, 9, 7, 'd').ink((6, 4), (7, 5)).hi((5, 3)),
    'spring_fist': lambda i: i.bar('g', 2, 12, 5, 10, w=2).ln('d', 3, 9, 5, 12).el(6, 2, 13, 9, 'r').bx(5, 8, 8, 10, 'w').hi((8, 4), (9, 3)).ink((10, 6), (11, 6)),
    'saddle_bells': lambda i: i.po('n', (2, 4), (4, 2), (6, 5), (10, 5), (12, 2), (13, 4), (12, 8), (3, 8)).el(2, 8, 6, 12, 'y').el(9, 8, 13, 12, 'y').ink((4, 12), (11, 12), (4, 11), (11, 11)),
    'golden_slug': lambda i: i.po('y', (2, 13), (3, 10), (10, 10), (11, 6), (13, 6), (13, 11), (11, 13)).el(3, 4, 10, 11, 'o').ring(5, 6, 8, 9, 'y', 1).ink((12, 8)).dot('y', (11, 4), (13, 4)).ink((11, 5), (13, 5)),
    'four_leaf_fuse': lambda i: i.bar('e', 8, 8, 10, 13, w=2).el(2, 2, 7, 7, 'l').el(8, 2, 13, 7, 'l').el(2, 7, 7, 12, 'l').el(8, 7, 12, 11, 'l').dot('e', (7, 7), (8, 7), (7, 6), (8, 8)).flame(12, 12),
    'last_candle': lambda i: i.bx(5, 8, 10, 13, 'w').dot('w', (4, 12), (11, 11)).flat(3, 13, 12, 13, 'd').lit('w', (7, 9)).flame(7, 6, 2, 'r'),
    'soap_bubble': lambda i: i.el(2, 2, 13, 13, 'a').heart(5, 5, 'i').hi((4, 5), (5, 4), (4, 4), (11, 10)),
    'cactus_cape': lambda i: i.po('e', (6, 3), (9, 3), (13, 12), (11, 13), (8, 12), (4, 13), (2, 12)).bx(5, 2, 10, 3, 'y').ln('l', 7, 5, 7, 11).hi((5, 7), (10, 6), (4, 10), (10, 10), (8, 8), (12, 11)),
    'long_goodbye': lambda i: i.bar('y', 3, 12, 6, 9, w=3).bar('o', 6, 9, 9, 6, w=4).el(9, 2, 13, 6, 'a').hi((10, 3)).ink((5, 11)),
    'crown_biter': lambda i: i.po('y', (2, 4), (5, 7), (7, 2), (10, 7), (13, 4), (12, 12), (3, 12)).flat(4, 10, 11, 11, 'o').dot('r', (5, 10), (8, 10)).dot('b', (10, 10)).cut((12, 5), (13, 4), (12, 6), (13, 5), (13, 6), (12, 4), (11, 6), (11, 5), (12, 7), (13, 7)),
    'throne_termite': lambda i: i.bx(4, 2, 11, 9, 'r').bx(3, 9, 12, 11, 'y').bx(3, 12, 4, 13, 'y').bx(11, 12, 12, 13, 'y').flat(6, 4, 9, 7, 'o').el(6, 5, 11, 9, 't').el(10, 7, 13, 10, 't').ink((12, 8), (13, 11), (7, 10), (9, 10)),
    'ember_jar': lambda i: i.el(2, 4, 13, 13, 'a').bx(4, 2, 11, 3, 'n').el(4, 8, 11, 12, 'r').dot('o', (6, 9), (8, 10), (9, 9), (7, 11)).lit('y', (7, 9), (6, 10), (9, 10)).hi((4, 6), (5, 5)).lit('o', (8, 6), (10, 7)),
    'snow_globe': lambda i: i.el(2, 2, 13, 12, 'a').bx(3, 11, 12, 13, 'n').po('e', (7, 4), (10, 9), (4, 9)).flat(3, 9, 12, 10, 'w').hi((4, 5), (10, 4), (11, 7), (5, 3), (7, 5)),
    'butterfly_mitts': lambda i: i.el(2, 2, 7, 8, 'b').el(8, 2, 13, 8, 'b').el(3, 7, 7, 12, 'p').el(8, 7, 12, 12, 'p').bx(7, 4, 8, 12, 'd').hi((4, 4), (10, 4)).lit('i', (5, 9), (10, 9)),
    'powder_line': lambda i: i.bomb(2, 8, 6, 12, fuse=False).bomb(6, 5, 10, 9, fuse=False).bomb(10, 2, 13, 5, fuse=False).dot('o', (3, 6), (4, 5), (5, 4), (10, 11), (11, 10), (12, 9), (8, 12)).lit('y', (3, 5), (12, 10)),
    'ghost_slippers': lambda i: i.po('w', (2, 7), (4, 4), (7, 6), (7, 12), (5, 11), (3, 12)).po('w', (8, 5), (10, 2), (13, 4), (13, 10), (11, 9), (9, 10)).ink((4, 7), (6, 7), (10, 5), (12, 5), (5, 9), (11, 7)).lit('a', (3, 13), (6, 13), (10, 11), (12, 12)),
    'loaded_die': lambda i: i.po('r', (7, 2), (13, 5), (13, 10), (8, 13), (2, 10), (2, 5)).po('r', (7, 2), (13, 5), (8, 8), (2, 5)).hi((7, 5), (4, 8), (5, 10), (10, 10), (11, 8), (12, 7)),
    'twin_clutch': lambda i: i.bomb(2, 3, 7, 8).bomb(8, 3, 12, 8, 'r').po('w', (2, 8), (4, 10), (6, 8), (8, 10), (10, 8), (13, 10), (11, 13), (4, 13)).dot('l', (5, 12), (9, 11)),
    'siege_candle': lambda i: i.bx(6, 5, 9, 10, 'w').bar('n', 2, 10, 13, 10, w=2).el(2, 9, 6, 13, 't').el(9, 9, 13, 13, 't').ink((4, 11), (11, 11)).flame(8, 4),
    'picnic_basket': lambda i: i.ring(3, 2, 12, 12, 'n').heart(5, 4, 'r', 3).bx(2, 8, 13, 13, 't').ln('n', 2, 10, 13, 10).ln('n', 5, 8, 5, 13).ln('n', 9, 8, 9, 13),
    'cracked_mirror': lambda i: i.bar('n', 7, 10, 7, 13, w=3).el(2, 2, 12, 11, 'y').el(4, 4, 10, 9, 'a').ink((6, 4), (7, 5), (6, 6), (7, 7), (8, 6), (9, 6), (6, 8), (6, 9)).hi((5, 5)),
    'bottomless_bag': lambda i: i.el(2, 5, 13, 13, 'n').po('n', (4, 2), (11, 2), (9, 5), (6, 5)).ln('y', 5, 5, 10, 5).el(5, 7, 10, 12, 'k').hi((6, 9), (9, 8)).dot('y', (8, 10)).lit('p', (7, 11)),
    'spare_halo': lambda i: i.ring(2, 2, 13, 7, 'y').po('w', (4, 8), (8, 10), (12, 8), (11, 12), (8, 13), (5, 12)).dot('y', (8, 11)).hi((5, 3)).lit('a', (6, 11), (10, 11)),
    'mole_map': lambda i: i.po('t', (2, 3), (6, 2), (9, 3), (13, 2), (13, 11), (9, 12), (6, 11), (2, 12)).ln('n', 6, 3, 6, 10).ln('n', 9, 4, 9, 11).ln('r', 3, 10, 5, 8, 7, 9, 10, 6).dot('r', (11, 4), (12, 5), (12, 3), (10, 3), (10, 5)).dot('e', (4, 5), (3, 5)),
    'dragon_canister': lambda i: i.bx(3, 5, 10, 13, 'r').bar('d', 4, 3, 8, 3, w=2).ln('y', 5, 7, 8, 11).ln('y', 8, 7, 5, 11).po('e', (9, 3), (13, 5), (12, 8), (9, 8)).hi((11, 5)).flame(13, 11),
    'needle_pin': lambda i: i.el(2, 4, 11, 13, 'w').el(4, 6, 9, 11, 'r').dot('w', (6, 8), (7, 8), (6, 9), (7, 9)).ln('g', 7, 8, 11, 4).el(10, 2, 13, 5, 'b').hi((11, 3)),
    'steam_core': lambda i: _half(i.el(2, 3, 13, 13, 'r')),
    'loyalty_card': lambda i: i.po('b', (2, 5), (12, 3), (13, 10), (3, 12)).ln('w', 3, 7, 12, 5).ln('y', 5, 10, 8, 9).heart(9, 7, 'r', 1).hi((4, 9)),
    'piggy_bank': lambda i: i.el(2, 4, 12, 12, 'i').bx(4, 11, 5, 13, 'i').bx(9, 11, 10, 13, 'i').el(10, 6, 13, 9, 'i').po('i', (8, 3), (10, 2), (10, 5)).ink((9, 6), (12, 8), (5, 5), (6, 5), (7, 5)).el(4, 2, 7, 4, 'y'),
    'popcorn_bag': lambda i: i.po('r', (3, 7), (12, 7), (11, 13), (4, 13)).po('w', (6, 7), (7, 7), (7, 13), (6, 13)).po('w', (9, 7), (10, 7), (9, 13), (9, 13)).el(2, 4, 6, 7, 'y').el(5, 2, 9, 6, 'w').el(9, 4, 13, 7, 'y').dot('o', (4, 6), (11, 6), (7, 4)),
    'greedy_gem': lambda i: i.po('p', (4, 3), (11, 3), (13, 6), (8, 13), (7, 13), (2, 6)).ln('v3', 2, 6, 13, 6).ln('v3', 5, 6, 7, 12).ln('v3', 10, 6, 8, 12).hi((5, 4), (6, 4), (4, 7)).ink((6, 8), (9, 8)).el(10, 9, 13, 12, 'y'),
    'alarm_clock': lambda i: i.el(2, 2, 6, 5, 'y').el(9, 2, 13, 5, 'y').el(3, 4, 12, 13, 'r').el(5, 6, 10, 11, 'w').ln('k', 7, 7, 7, 9).ln('k', 7, 9, 9, 9).hi((4, 7)).ink((3, 13), (12, 13)),
    'drum_roll': lambda i: i.bx(3, 7, 12, 12, 'b').el(3, 5, 12, 8, 'w').ln('y', 4, 9, 6, 12).ln('y', 8, 9, 6, 12).ln('y', 8, 9, 10, 12).ln('y', 12, 9, 10, 12).bar('n', 3, 2, 7, 6, w=1).bar('n', 12, 2, 8, 6, w=1).el(2, 2, 3, 3, 't').el(12, 2, 13, 3, 't'),
    'hungry_ghost': lambda i: i.po('w', (3, 13), (3, 5), (6, 2), (9, 2), (12, 5), (12, 13), (10, 11), (8, 13), (6, 11)).ink((5, 5), (10, 5), (5, 6), (10, 6)).el(5, 7, 10, 11, 'm2').heart(6, 8, 'r', 1),
    'coin_magnet': lambda i: i.el(2, 2, 13, 13, 'r').bx(2, 2, 5, 4, 'w').bx(10, 2, 13, 4, 'w').cut(*[(x, y) for x in range(6, 10) for y in range(2, 9)], *[(x, 2) for x in (2, 13)]).el(6, 3, 9, 6, 'y').hi((3, 6), (4, 10)),
    'guillotine': lambda i: i.bx(3, 2, 4, 13, 'n').bx(11, 2, 12, 13, 'n').bx(3, 2, 12, 3, 'n').po('g', (5, 5), (10, 5), (10, 8), (5, 10)).hi((6, 6), (7, 6)).bx(2, 12, 13, 13, 'n').dot('r', (6, 11), (9, 11)),
    'demolition_hat': lambda i: i.el(3, 3, 12, 14, 'y').cut(*[(x, y) for x in range(2, 14) for y in (11, 12, 13, 14)]).bx(7, 2, 8, 9, 'o').bx(2, 10, 13, 11, 'y').hi((5, 5), (4, 7)).el(6, 5, 9, 8, 'a'),
    'ice_pick': lambda i: i.bar('n', 9, 9, 12, 12, w=3).po('g', (8, 10), (10, 8), (2, 2)).hi((4, 4), (5, 5)).el(9, 2, 13, 6, 'a').lit('a', (3, 11), (5, 12), (2, 9)).dot('b', (11, 4)),
    'air_horn': lambda i: i.po('r', (2, 6), (8, 5), (12, 2), (12, 10), (8, 8), (2, 8)).bx(3, 9, 6, 13, 'b').hi((9, 5), (4, 10)).ln('y', 13, 4, 13, 8),
    'trophy_shelf': lambda i: i.po('y', (4, 2), (11, 2), (10, 7), (8, 9), (7, 9), (5, 7)).ln('y', 2, 3, 3, 6).ln('y', 13, 3, 12, 6).bx(7, 9, 8, 10, 'o').bx(2, 11, 13, 13, 'n').hi((6, 3), (6, 4)).dot('r', (8, 5), (7, 5), (7, 4), (8, 4)),
    'scrap_armor': lambda i: i.po('g', (3, 2), (6, 4), (9, 4), (12, 2), (12, 9), (8, 13), (7, 13), (3, 9)).bx(3, 6, 7, 9, 'o').ln('k', 9, 5, 10, 8).ink((4, 7), (6, 7), (10, 10)).hi((4, 4), (11, 4)),
    'voodoo_doll': lambda i: i.bx(4, 9, 6, 13, 'n').bx(9, 9, 11, 13, 'n').bx(2, 8, 13, 9, 'n').bx(5, 7, 10, 11, 'n').el(4, 1, 11, 8, 't').ln('k', 5, 3, 6, 4).ln('k', 5, 5, 5, 5).dot('k', (6, 3), (5, 4), (9, 4), (10, 4)).ln('r', 6, 6, 9, 6).dot('r', (7, 9), (8, 9)).ln('g', 9, 8, 13, 4).el(12, 2, 14, 4, 'b'),
}

CURSES = {
    'blood_ink': lambda i: i.bx(3, 7, 10, 13, 'r').bx(5, 5, 8, 6, 'g').po('w', (13, 2), (12, 7), (8, 11), (9, 6)).ink((8, 12), (10, 8), (11, 6)).lit('r', (4, 9)),
    'second_heart': lambda i: i.heart(2, 2, 'p', 3).heart(6, 6, 'r', 3),
    'overstuffed': lambda i: i.bomb(3, 2, 7, 6, fuse=False).bomb(8, 2, 12, 6).po('n', (2, 6), (13, 6), (12, 13), (3, 13)).ln('t', 4, 8, 11, 8).ln('t', 5, 10, 5, 12),
    'dragon_breath': lambda i: i.po('e', (2, 4), (6, 2), (9, 5), (8, 8), (4, 9), (2, 8)).hi((5, 4)).ink((6, 5), (5, 7), (6, 7)).po('o', (8, 8), (13, 7), (12, 10), (13, 12), (9, 12), (6, 10)).lit('y', (9, 9), (10, 10), (11, 9), (9, 10)),
    'devils_coin': lambda i: i.po('r', (3, 2), (6, 5), (3, 6)).po('r', (12, 2), (9, 5), (12, 6)).el(3, 4, 12, 13, 'y').ink((5, 7), (6, 8), (10, 7), (9, 8), (6, 11), (7, 10), (8, 10), (9, 11)).hi((5, 6)),
    'borrowed_life': lambda i: i.bx(3, 2, 12, 3, 'n').bx(3, 12, 12, 13, 'n').po('a', (4, 4), (11, 4), (8, 8), (11, 11), (4, 11), (7, 8)).dot('r', (6, 5), (7, 5), (8, 5), (9, 5), (7, 6), (8, 6), (7, 10), (8, 10), (6, 11), (9, 11)),
    'greedy_eye': lambda i: i.po('w', (2, 7), (6, 4), (9, 4), (13, 7), (9, 11), (6, 11)).el(5, 4, 10, 11, 'y').ln('k', 7, 6, 7, 9).ln('k', 8, 6, 8, 9).hi((6, 6)).dot('o', (7, 2), (4, 3), (11, 3)),
    'glass_shell': lambda i: i.el(2, 3, 13, 13, 'a').ln('b', 7, 4, 3, 12).ln('b', 8, 4, 12, 12).ln('b', 7, 4, 7, 13).bx(6, 11, 9, 13, 'i').hi((5, 5), (4, 7), (10, 5)),
    'mad_choir': lambda i: i.el(2, 4, 7, 9, 'p').el(8, 2, 13, 7, 'r').el(6, 8, 11, 13, 'b').ink((3, 6), (5, 6), (4, 8), (10, 4), (12, 4), (11, 6), (8, 10), (10, 10), (9, 12), (5, 8), (10, 6), (8, 12)),
    'death_waltz': lambda i: i.el(4, 2, 11, 8, 'w').bx(6, 8, 9, 9, 'w').ink((5, 5), (6, 5), (9, 5), (10, 5), (7, 7), (8, 7), (7, 9)).bar('g', 2, 13, 13, 11, w=2).bar('n', 2, 11, 5, 13, w=1).dot('r', (3, 3), (12, 10)),
    'poltergeist': lambda i: i.po('w', (3, 13), (3, 5), (6, 2), (9, 2), (12, 5), (12, 13), (10, 11), (8, 13), (6, 11)).ink((5, 6), (6, 6), (9, 6), (10, 6), (5, 7), (10, 7), (7, 9), (8, 9)).lit('p', (4, 11), (11, 11)),
    'midas_hand': lambda i: i.po('y', (3, 7), (4, 3), (5, 7), (6, 2), (7, 6), (8, 2), (9, 6), (10, 3), (11, 7), (13, 6), (12, 10), (10, 13), (5, 13)).hi((6, 4), (8, 4)).lit('w', (3, 3), (12, 3)),
    'thick_skin': lambda i: i.po('d', (2, 4), (5, 2), (10, 2), (13, 4), (12, 10), (8, 13), (7, 13), (3, 10)).po('g', (5, 4), (10, 4), (9, 9), (6, 9)).ink((6, 6), (9, 6)).hi((4, 4)),
    'restless_dead': lambda i: i.po('l', (5, 13), (5, 7), (3, 4), (5, 5), (6, 2), (7, 5), (8, 2), (9, 5), (11, 3), (11, 8), (9, 13)).flat(2, 13, 13, 13, 'n').ink((6, 9), (8, 10)),
    'uninvited': lambda i: i.bx(4, 2, 11, 13, 'n').po('k', (6, 4), (10, 4), (10, 13), (6, 13)).dot('r', (7, 6), (9, 6)).dot('y', (7, 10), (9, 10)).dot('y', (5, 8)),
    'rust_parade': lambda i: i.el(3, 2, 12, 10, 'o').bx(3, 7, 12, 9, 'g').flat(5, 5, 10, 5, 'k').ink((7, 6), (8, 6)).bx(5, 10, 10, 13, 'n').hi((5, 3)).dot('n', (9, 3), (4, 5)),
    'blind_doors': lambda i: i.bx(4, 2, 11, 13, 'v2').flat(2, 6, 13, 8, 'w').ln('g', 2, 8, 13, 8).po('w', (12, 7), (13, 11), (11, 10)).dot('y', (10, 11)),
    'empty_chest': lambda i: i.heart(3, 3, 'd', 4).ink((7, 4), (8, 5), (7, 6), (8, 7), (7, 8), (6, 9)).hi((4, 5)),
    'snuffed_sun': lambda i: i.po('o', (8, 1), (10, 4), (13, 3), (12, 6), (14, 8), (12, 10), (13, 13), (10, 12), (8, 14), (5, 12), (2, 13), (3, 10), (1, 8), (3, 6), (2, 3), (5, 4)).el(4, 4, 11, 11, 'k').lit('d', (6, 5), (5, 6)),
    'wet_fuse': lambda i: i.el(2, 6, 9, 13, 'd').bar('t', 8, 6, 11, 4, w=2).po('a', (12, 5), (13, 9), (12, 10), (11, 9)).hi((4, 8)).lit('a', (5, 3), (7, 2), (3, 4), (10, 12)).dot('g', (12, 2), (13, 3)),
    'lead_shoes': lambda i: i.po('d', (3, 2), (7, 2), (7, 7), (11, 8), (13, 12), (3, 12)).flat(2, 12, 13, 13, 'g').hi((4, 3)).ink((5, 5), (6, 5), (5, 7), (6, 7)).lit('g', (9, 10), (10, 10)),
    'spark_tax': lambda i: i.el(2, 5, 8, 11, 'y').el(7, 7, 13, 13, 'y').bar('g', 4, 2, 11, 9, w=2).bar('g', 11, 2, 5, 9, w=2).el(8, 2, 9, 3, 'r').hi((3, 7)),
    'wild_hunt': lambda i: i.po('p', (2, 2), (5, 5), (10, 5), (13, 2), (13, 9), (8, 13), (7, 13), (2, 9)).dot('y', (4, 7), (5, 8), (11, 7), (10, 8)).hi((5, 11), (7, 11), (8, 11), (10, 11)).ink((6, 10), (9, 10), (7, 10), (8, 10)),
    'inflation': lambda i: i.bx(2, 9, 6, 13, 'y').bx(6, 6, 9, 13, 'y').bx(10, 9, 13, 13, 'y').po('r', (8, 1), (12, 5), (9, 5), (9, 8), (7, 8), (7, 5), (4, 5)).ink((4, 11), (8, 11), (12, 11)),
    'blood_debt': lambda i: i.po('t', (3, 2), (11, 2), (12, 4), (12, 13), (3, 13)).ln('n', 5, 4, 10, 4).ln('n', 5, 6, 10, 6).ln('n', 5, 8, 7, 8).po('r', (10, 7), (12, 10), (11, 12), (9, 12), (8, 10)).hi((9, 10)),
    'soul_jar': lambda i: i.el(3, 4, 12, 13, 'a').bx(5, 2, 10, 4, 'n').po('l', (7, 6), (10, 9), (9, 12), (6, 12), (5, 9)).ink((7, 9), (9, 9), (8, 11)).hi((4, 7), (4, 8)),
    'saint_mask': lambda i: i.ring(3, 1, 12, 5, 'y').po('w', (3, 5), (12, 5), (12, 9), (9, 13), (6, 13), (3, 9)).ln('k', 5, 8, 6, 8).ln('k', 9, 8, 10, 8).ln('r', 7, 11, 8, 11).dot('b', (5, 9), (5, 10)),
    'wildfire': lambda i: i.flame(5, 9, 2, 'r').flame(10, 7, 2, 'o').flat(2, 12, 13, 13, 'n').lit('y', (3, 3), (7, 3), (12, 2)),
    'powder_souls': lambda i: i.po('o', (8, 1), (10, 5), (14, 5), (11, 8), (13, 13), (8, 11), (3, 13), (5, 8), (2, 5), (6, 5)).el(5, 5, 10, 10, 'w').ink((6, 7), (9, 7), (7, 9), (8, 9)),
    'last_gift': lambda i: i.bx(2, 7, 12, 13, 'p').bx(6, 7, 8, 13, 'y').bomb(4, 2, 9, 7, 'd').flame(12, 4),
    'torn_pocket': lambda i: i.po('b', (3, 2), (12, 2), (12, 9), (9, 8), (7, 10), (3, 8)).ln('w', 4, 4, 11, 4).ink((6, 7), (8, 6)).el(3, 10, 6, 13, 'y').el(9, 10, 12, 13, 'y'),
    'angry_sky': lambda i: i.el(2, 3, 7, 8, 'd').el(5, 2, 11, 8, 'd').el(8, 4, 13, 8, 'd').ink((5, 5), (6, 6), (10, 5), (9, 6)).po('y', (5, 9), (7, 9), (5, 13)).po('r', (10, 9), (12, 9), (11, 13)).hi((7, 3)),
    'blood_feud': lambda i: i.bar('g', 3, 3, 11, 11, w=2).bar('g', 12, 3, 4, 11, w=2).bar('n', 10, 12, 12, 10, w=1).bar('n', 3, 10, 5, 12, w=1).dot('r', (3, 3), (12, 3), (4, 4), (11, 4)).el(12, 12, 13, 13, 'y').el(2, 12, 3, 13, 'y'),
    'nine_lives': lambda i: i.po('d', (3, 2), (6, 5), (9, 5), (12, 2), (13, 9), (9, 13), (6, 13), (2, 9)).dot('l', (5, 8), (4, 8), (10, 8), (11, 8)).ink((5, 7), (10, 7), (7, 11), (8, 11)).dot('i', (7, 10), (8, 10)).hi((4, 5)),
    'reaper_scythe': lambda i: i.bar('n', 11, 13, 7, 3, w=2).po('g', (9, 2), (5, 2), (2, 5), (2, 9), (5, 6), (9, 5)).hi((4, 4), (5, 3), (3, 6)).dot('r', (3, 11), (2, 12), (4, 12), (3, 12)),
    'frost_widow': lambda i: i.ln('b', 2, 4, 5, 7).ln('b', 2, 8, 5, 9).ln('b', 3, 13, 5, 11).ln('b', 13, 4, 10, 7).ln('b', 13, 8, 10, 9).ln('b', 12, 13, 10, 11).el(4, 6, 11, 13, 'a').el(5, 3, 10, 7, 'b').ink((6, 5), (9, 5)).dot('b', (7, 9), (8, 9), (7, 10), (8, 10), (6, 11), (9, 11)).hi((6, 8)),
    'vampire_fang': lambda i: i.po('r', (2, 5), (5, 3), (7, 4), (8, 4), (10, 3), (13, 5), (11, 8), (4, 8)).po('w', (4, 6), (6, 6), (5, 11)).po('w', (9, 6), (11, 6), (10, 11)).bx(7, 6, 8, 7, 'w').dot('r', (5, 13), (10, 12), (10, 13)),
    'phantom_cloak': lambda i: i.po('p', (8, 2), (12, 5), (13, 13), (10, 11), (8, 13), (5, 11), (2, 13), (3, 5), (7, 2)).el(5, 4, 10, 9, 'k').dot('l', (6, 6), (9, 6)).lit('l', (6, 7), (9, 7)).lit('p', (4, 7), (4, 9)),
    'blood_frenzy': lambda i: i.po('o', (3, 6), (3, 1), (6, 4), (8, 1), (10, 4), (13, 1), (12, 6)).el(2, 4, 13, 13, 'r').ln('k', 4, 6, 6, 8).ln('k', 11, 6, 9, 8).dot('y', (5, 8), (10, 8)).flat(5, 10, 10, 11, 'k').hi((5, 10), (7, 10), (9, 10), (6, 11), (8, 11), (10, 11)),
    'cold_start': lambda i: i.el(2, 3, 13, 14, 'a').el(4, 5, 11, 12, 'w').ln('k', 7, 6, 7, 9).ln('k', 7, 9, 10, 9).bx(6, 1, 9, 2, 'b').hi((4, 5)).dot('b', (3, 12), (12, 12), (12, 4)),
    'damp_powder': lambda i: i.bx(3, 4, 11, 13, 'n').flat(3, 6, 11, 6, 'g').flat(3, 11, 11, 11, 'g').po('a', (11, 2), (13, 6), (12, 8), (10, 8), (9, 6)).hi((10, 5)).lit('a', (2, 2), (5, 2), (7, 3)).ink((6, 8), (7, 8), (6, 9), (7, 9)),
    'proud_foes': lambda i: i.po('y', (3, 6), (2, 2), (5, 4), (7, 1), (8, 1), (10, 4), (13, 2), (12, 6)).el(3, 5, 12, 13, 'o').ln('k', 4, 7, 6, 8).ln('k', 11, 7, 9, 8).ink((6, 9), (9, 9), (6, 11), (7, 11), (8, 11), (9, 11)).dot('r', (7, 3), (8, 3)),
    'royal_guard': lambda i: i.bar('n', 12, 2, 12, 13, w=1).po('g', (12, 1), (13, 4), (11, 4)).po('b', (2, 4), (9, 4), (9, 9), (6, 13), (5, 13), (2, 9)).po('y', (3, 9), (3, 6), (5, 7), (5, 5), (6, 5), (6, 7), (8, 6), (8, 9)).hi((3, 5)),
    'iron_swarm': lambda i: i.el(2, 2, 7, 7, 'g').el(8, 3, 13, 8, 'g').el(4, 7, 11, 13, 'g').flat(3, 4, 6, 4, 'k').flat(9, 5, 12, 5, 'k').flat(5, 10, 10, 10, 'k').dot('r', (4, 4), (6, 4), (10, 5), (12, 5), (6, 10), (9, 10)).hi((4, 3), (10, 4), (6, 8)),
}
RAMPS['v2'] = ((200, 112, 88), (152, 56, 56), (96, 28, 44))
RAMPS['v3'] = ((120, 40, 184), (96, 24, 152), (72, 16, 120))
RAMPS['m2'] = ((96, 24, 48), (72, 16, 40), (48, 8, 32))


def _half(i):
    for (x, y), colour in list(i.px.items()):
        if x >= 8 and colour != INK[:3]: i.px[x, y] = RAMPS['b'][[c == colour for c in RAMPS['r']].index(True)]
    return i.lit('y', (5, 7), (6, 10), (4, 9)).hi((10, 6), (11, 9), (9, 11)).ink((7, 4), (8, 6), (7, 8), (8, 10), (7, 12))


def coin(frame):
    """A coin that turns: wide, narrow, edge, narrow."""
    half = (5, 3, 1, 3)[frame]
    i = Item().el(8 - half, 3, 7 + half, 12, 'y')
    if half > 2: i.ln('o', 7, 5, 7, 10).ln('o', 8, 5, 8, 10)
    return i.hi((8 - half + (half > 1), 6)).done()


DIGITS = ['111101101101111', '010110010010111', '111001111100111', '111001011001111', '101101111001001', '111100111001111', '111100111101111', '111001010010010', '111101111101111', '111101111001111']


def digit(n):
    """Three by five, with a dark line so it reads on any floor."""
    im = Image.new('RGBA', (16, 16)); cells = {(7 + k % 3, 6 + k // 3) for k, on in enumerate(DIGITS[n]) if on == '1'}
    for x, y in cells:
        for a in (-1, 0, 1):
            for b in (-1, 0, 1):
                if (x + a, y + b) not in cells: im.putpixel((x + a, y + b), INK)
    for place in cells: im.putpixel(place, (255, 248, 208, 255))
    return im


def stars(rarity):
    """One to three small stars in the colour of the rarity, to compare artefacts from afar."""
    im = Image.new('RGBA', (16, 16)); star = [(1, 0), (0, 1), (1, 1), (2, 1), (1, 2)]
    left = 8 - (rarity * 4 + 1) // 2 + 1
    cells = {(left + n * 4 + x, 7 + y) for n in range(rarity) for x, y in star}
    for x, y in cells:
        for a in (-1, 0, 1):
            for b in (-1, 0, 1):
                if (x + a, y + b) not in cells: im.putpixel((x + a, y + b), INK)
    for place in cells: im.putpixel(place, GROUNDS[rarity])
    for n in range(rarity): im.putpixel((left + n * 4 + 1, 8), (255, 255, 255, 255))
    return im


def signs():
    """Coins, prices and what stands over the doors."""
    result = {100 + f: coin(f) for f in range(4)}
    result[104] = Item().el(2, 9, 9, 13, 'y').el(6, 7, 13, 11, 'y').el(3, 5, 10, 9, 'y').el(4, 2, 11, 6, 'y').hi((6, 3)).done()
    result[105] = Item().el(2, 5, 13, 14, 'n').po('n', (5, 1), (10, 1), (9, 5), (6, 5)).ln('y', 5, 5, 10, 5).el(5, 7, 10, 12, 'y').ln('o', 7, 8, 7, 11).hi((4, 7)).done()
    result[106] = Item().po('y', (2, 6), (8, 6), (8, 3), (13, 8), (8, 13), (8, 10), (2, 10)).done()
    result[107] = result[106].transpose(Image.FLIP_LEFT_RIGHT)
    # A cart for the shop. It has no coin and nothing brown, because the purse has both.
    cart = Item().bx(6, 1, 9, 4, 'r').bx(10, 2, 13, 4, 'l').po('a', (3, 4), (14, 4), (12, 9), (5, 9))
    for x in (6, 8, 10, 12): cart.ln('u', x, 5, x, 8)
    result[108] = cart.ln('g', 1, 2, 2, 2).ln('g', 3, 3, 5, 11).ln('g', 5, 11, 13, 11).el(4, 12, 6, 14, 'o').el(11, 12, 13, 14, 'o').done()
    tiny = Image.new('RGBA', (16, 16)); d = ImageDraw.Draw(tiny); d.ellipse((5, 5, 11, 11), fill=INK); d.ellipse((6, 6, 10, 10), fill=RAMPS['y'][1]); d.line((8, 7, 8, 9), fill=RAMPS['o'][2]); tiny.putpixel((7, 7), (255, 255, 255, 255))
    result[109] = tiny
    for n in range(10): result[110 + n] = digit(n)
    for n in range(3): result[130 + n] = stars(n + 1)
    # The skills and the prizes without their square: kick, line, punch, glove, blocks, bombs, special, egg, full fire.
    for n, (column, row) in enumerate(((38, 3), (39, 3), (40, 3), (41, 3), (32, 1), (41, 0), (33, 2), (36, 3), (36, 0))): result[120 + n] = cell(column, row) if row == 1 else bare(column, row)
    result[126], result[127], result[128], result[129] = special_bomb(), egg(), any_item(), small_powder()
    return result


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
    result[179] = cell(20, 3)  # The cherry bomb came later, when the places beside the others were taken.
    # An elite: a horned mask with teeth.
    result[96] = (I().poly((0, 1), (3, 3), (5, 7), (2, 7), c='w').poly((15, 1), (12, 3), (10, 7), (13, 7), c='w').el(2, 4, 13, 14, 'p').el(4, 5, 11, 10, 'v')
                  .poly((3, 7), (7, 9), (4, 10), c='y').poly((12, 7), (8, 9), (11, 10), c='y').dot('k', (5, 8), (10, 8), (5, 9), (10, 9))
                  .box(5, 12, 10, 13, 'k').dot('w', (5, 12), (7, 12), (8, 12), (10, 12)).done())
    result[97] = I().line(2, 8, 6, 12, 13, 3, c='l', w=3).done()
    result[98] = I().box(2, 2, 13, 13, 'm').box(4, 2, 13, 11, 'r').box(3, 12, 12, 13, 'w').el(6, 4, 11, 9, 'y').done()
    result[99] = I().line(4, 14, 9, 7, c='n', w=2).poly((5, 3), (9, 1), (14, 6), (12, 9), c='g').dot('w', (8, 3), (9, 4)).done()
    return result


# The fused bombs are the bomb of the game in its three sizes, one half in the colours of each kind, with the sign of both.
KINDS = ['Power', 'Pierce', 'Control', 'Rubber', 'Magnet', 'Search', 'Cherry']
TONES = {  # Five steps from dark to light, as in the bombs of the sheet.
    'Power': [(88, 8, 16), (136, 16, 16), (184, 32, 16), (232, 88, 32), (255, 176, 120)],
    'Pierce': [(16, 8, 96), (0, 32, 160), (8, 80, 224), (56, 152, 255), (176, 232, 255)],
    'Control': [(0, 64, 56), (0, 104, 80), (16, 152, 104), (72, 208, 136), (192, 255, 208)],
    'Rubber': [(96, 96, 120), (144, 144, 168), (192, 192, 212), (228, 228, 240), (255, 255, 255)],
    'Magnet': [(48, 0, 80), (80, 8, 128), (128, 32, 184), (184, 88, 240), (232, 184, 255)],
    'Search': [(24, 24, 32), (40, 40, 52), (64, 64, 80), (104, 104, 124), (176, 176, 200)],
    'Cherry': [(72, 0, 32), (120, 0, 48), (176, 8, 72), (232, 64, 112), (255, 176, 200)],
}
INKS = {'y': (255, 224, 40), 'o': (216, 120, 0), 'w': (255, 255, 255), 'r': (232, 24, 32), 'g': (152, 160, 184), 'b': (40, 104, 240), 'c': (72, 200, 255)}
SIGNS = {  # For the large and the medium bomb, and for the small one.
    'Power': (['yyy.', 'y..y', 'yyy.', 'y...', 'y...'], ['yyy', 'yyy', 'y..']),
    'Pierce': (['..w..', '..y..', '.yyy.', '.yyo.', 'yyyoo'], ['.w.', '.y.', 'yyo']),
    'Control': (['.www.', 'wrrrw', 'wrwrw', 'wrrrw', '.www.'], ['www', 'wrw', 'www']),
    'Rubber': (['.bbb.', 'b...b', '.....', '.bbb.', 'b...b'], ['.b.', 'b.b', '...']),
    'Magnet': (['ww.ww', 'rr.rr', 'rr.rr', 'rrrrr', '.rrr.'], ['w.w', 'r.r', 'rrr']),
    'Search': (['.www.', 'wwrrw', 'wwrrw', '.www.'], ['www', 'wrw', 'www']),
    'Cherry': (['..c..', '.cc..', '.cwc.', 'cwwwc', '.cwc.'], ['.c.', 'cwc', 'cwc']),  # Its blue fire.
}


def fused(one, two, size):
    im = ITEMS.crop(((19 + size) * 16, 0, (20 + size) * 16, 16)); px = im.load(); base = im.copy().load()
    body = [(x, y) for y in range(16) for x in range(16) if base[x, y][3] and base[x, y][2] > base[x, y][0] + 24]
    left, right = min(x for x, _ in body), max(x for x, _ in body); top, low = min(y for _, y in body), max(y for _, y in body)
    middle, height = (left + right) / 2, (top + low) / 2
    for x, y in body:
        k = sum(base[x, y][:3]) / 3; side = x - middle + (y - height) * 0.35
        px[x, y] = TONES[one if side <= 0 else two][0 if k < 48 else 1 if k < 84 else 2 if k < 130 else 3 if k < 190 else 4] + (255,)
    small = size == 2
    for n, kind in enumerate((one, two)):
        sign = SIGNS[kind][small]; wide, high = len(sign[0]), len(sign)
        x0 = int(middle) - wide if n == 0 else int(middle) + 2
        y0 = int(height) - high // 2 + 2 - small
        spots = {(x0 + x, y0 + y): INKS[ink] for y, line in enumerate(sign) for x, ink in enumerate(line) if ink != '.' and (x0 + x, y0 + y) in body}
        # A dark edge below and beside it, so it reads on any colour.
        for x, y in spots:
            for place in ((x + 1, y), (x, y + 1), (x + 1, y + 1)) if not small else ((x, y + 1),):
                if place in body and place not in spots: px[place] = TONES[kind][0] + (255,)
        for place, ink in spots.items(): px[place] = ink + (255,)
    return im


def renew():
    """Two arrows that chase each other clockwise: other doors. The second one is the first one turned around."""
    half = ['................', '....wwwww.......', '..wwwwwwwww.....', '..www...www.....', '.ww......ww.....', '.ww....wwwwww...', '........wwww....', '.........ww.....']
    spots = {place for y, line in enumerate(half) for x, c in enumerate(line) if c == 'w' for place in ((x, y), (15 - x, 15 - y))}
    im = Image.new('RGBA', (16, 16))
    for x, y in spots:
        for a, b in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            if 0 <= x + a < 16 and 0 <= y + b < 16: im.putpixel((x + a, y + b), DARK)
    for x, y in spots: im.putpixel((x, y), (255, 255, 255, 255) if (x, y - 1) not in spots else (24, 136, 216, 255) if (x, y + 1) not in spots else (120, 216, 255, 255))
    return im


def small_powder():
    """Gunpowder in the seven pixels of a place in the bar on top, as dark as its neighbours because a number stands on it."""
    im = Image.new('RGBA', (16, 16)); tone = {'r': (224, 32, 16), 'o': (255, 136, 0), 'd': (136, 24, 8), 'm': (152, 64, 0), 'b': (24, 40, 128), 'k': (8, 8, 16)}
    for y, line in enumerate(['rkkrkkr', 'krooork', 'kdmkmdk', 'dmbkbmd', 'kdmkmdk', 'kddkddk', 'dkkkkkd']):
        for x, c in enumerate(line): im.putpixel((x, 9 + y), tone[c] + (255,))
    return im


def any_item():
    """Any special item: a shining item of the game with a star, where a door leads to a skill nobody knows yet."""
    im = Image.new('RGBA', (16, 16)); d = ImageDraw.Draw(im)
    d.rectangle((1, 0, 14, 15), fill=INK); d.rectangle((0, 1, 15, 14), fill=INK)
    d.rectangle((1, 1, 14, 14), fill=(255, 232, 120, 255)); d.line((2, 14, 14, 14), fill=(216, 112, 0, 255)); d.line((14, 2, 14, 14), fill=(216, 112, 0, 255))
    for y in range(2, 14):
        for x in range(2, 14):
            k = (x + y - 4) / 22
            im.putpixel((x, y), (96, 216, 255, 255) if k < .25 else (40, 152, 248, 255) if k < .55 else (24, 96, 224, 255) if k < .8 else (32, 56, 168, 255))
    star = ['.....ww.....', '.....wy.....', '....wyyy....', '....wyyo....', 'wwwwyyyyoooo', '.wyyyyyyyyo.', '..wyyyyyyo..', '...yyyyyy...', '..wyyyyyyo..', '..wyyooyyo..', '.wyoo..ooyo.', '.oo......oo.']
    tone = {'w': (255, 255, 224, 255), 'y': (255, 224, 48, 255), 'o': (232, 136, 0, 255)}
    cells = {(2 + x, 2 + y): tone[c] for y, line in enumerate(star) for x, c in enumerate(line) if c != '.'}
    for x, y in cells:
        for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if (x + a, y + b) not in cells and 2 <= x + a <= 13 and 2 <= y + b <= 13: im.putpixel((x + a, y + b), (16, 24, 96, 255))
    for place, c in cells.items(): im.putpixel(place, c)
    return im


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


def special_bomb():
    """Any special bomb: the orange bomb of the revenge bomber with a star on it."""
    im = cell(27, 11); px = im.load()
    star = [(7, 6), (7, 7), (5, 8), (6, 8), (7, 8), (8, 8), (9, 8), (6, 9), (7, 9), (8, 9), (6, 10), (8, 10), (5, 11), (9, 11)]
    for x, y in star:
        for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if (x + a, y + b) not in star: px[x + a, y + b] = (96, 40, 0, 255)
    for x, y in star: px[x, y] = (255, 248, 200, 255)
    return im


def egg():
    """The egg of the arena. It is two columns wider than an icon, so two plain ones go."""
    sheet = Image.open(ROOT / 'Assets/Sprites/Eggs/EggClassic.png').convert('RGBA')
    source = sheet.crop((1, sheet.height - 90 - 24, 19, sheet.height - 90)).crop((0, 10, 18, 24))
    im = Image.new('RGBA', (16, 16))
    for n, x in enumerate(x for x in range(18) if x not in (6, 11)): im.paste(source.crop((x, 0, x + 1, 14)), (n, 1))
    return im


def skull():
    """The Skull of the Battle Mode without its square, for the doors that lead to danger."""
    im = Image.open(ROOT / 'Assets/Sprites/Itens/SkullItem.png').convert('RGBA').crop((0, 0, 16, 16)); px = im.load()
    square = {px[0, 0], px[1, 1]}  # The border and the ground. The eyes are of another red.
    for y in range(16):
        for x in range(16):
            if px[x, y] in square: px[x, y] = (0, 0, 0, 0)
    return im


def stall():
    """The shop, three tiles wide and three high, with its keeper. Two frames: he looks up now and then."""
    bomber = Image.open(ROOT / 'Assets/Resources/Sprites/Bombers/GrampaBomber/Generated/GrampaBomber/GrampaBomber1.png').convert('RGBA')  # White and pink. The sheet beside it only holds the colours that get replaced.
    result = Image.new('RGBA', (96, 48))
    for frame in range(2):
        im = Image.new('RGBA', (48, 48)); d = ImageDraw.Draw(im)
        d.rectangle((1, 6, 46, 47), fill=INK); d.rectangle((2, 7, 45, 46), fill=(72, 40, 44))
        for x in range(2, 46, 6): d.line((x, 14, x, 33), fill=(56, 30, 36))
        # Two shelves with things to sell.
        for y in (21, 31): d.rectangle((2, y, 45, y + 1), fill=(152, 92, 48)); d.line((2, y + 2, 45, y + 2), fill=(40, 22, 28))
        def ware(x, y, shape):
            im.alpha_composite(shape.done().crop((0, 0, 16, 16)), (x, y))
        ware(1, 7, Item().bomb(5, 8, 10, 13)); ware(31, 7, Item().el(4, 9, 10, 13, 'l').bx(6, 6, 8, 8, 'n'))
        ware(1, 17, Item().el(4, 9, 10, 13, 'p').bx(6, 6, 8, 8, 't')); ware(31, 17, Item().heart(4, 7, 'r', 3))
        keeper = bomber.crop((80, 20, 112, 45))
        im.alpha_composite(keeper, (8, 15 + frame))
        # The counter in front of him, with a plate and a coin on it.
        d.rectangle((1, 34, 46, 47), fill=INK); d.rectangle((2, 35, 45, 37), fill=(232, 176, 104)); d.rectangle((2, 38, 45, 46), fill=(160, 96, 48))
        for x in range(2, 46, 11): d.line((x, 38, x, 46), fill=(112, 60, 36)); d.line((x + 1, 38, x + 1, 46), fill=(200, 132, 72))
        im.alpha_composite(coin(0), (16, 34))
        # The awning over everything.
        for k in range(6):
            tone = RAMPS['rw'[k % 2]]; x = k * 8
            d.rectangle((x, 0, x + 7, 8), fill=tone[1]); d.rectangle((x, 0, x + 7, 1), fill=tone[0]); d.rectangle((x + 1, 9, x + 6, 10), fill=tone[2]); d.line((x + 2, 11, x + 5, 11), fill=INK)
            d.point([(x, 9), (x + 7, 9), (x, 10), (x + 7, 10), (x + 1, 11), (x + 6, 11)], fill=INK)
        d.line((0, 0, 47, 0), fill=INK); d.line((0, 0, 0, 10), fill=INK); d.line((47, 0, 47, 10), fill=INK)
        result.alpha_composite(im, (frame * 48, 0))
    result.save(OUT / 'RogueShop.png')
    return result


# The cells of the relics and of the curses. The first ones have neighbours that came later, so the rest goes on below.
ROWS = 24
PLACES = {'relics': [*range(140, 179), *range(210, 220)], 'curses': [*range(180, 210), *range(220, 234)]}


def main():
    sheet = Image.new('RGBA', (160, 16 * ROWS))
    def put(index, picture): sheet.alpha_composite(picture, (index % 10 * 16, index // 10 * 16))
    for row in range(7):
        for column in range(10):
            if row * 10 + column != 69: put(row * 10 + column, cell(32 + column, row))  # Its place belongs to the arrows of another draw.
    for index, picture in marks().items(): put(index, picture)
    for index, picture in signs().items(): put(index, picture)
    content = json.loads((OUT / 'content.json').read_text(encoding='utf8'))
    # Every relic and every curse has a drawing of its own. A new one has to be drawn before it can be used.
    for group, drawings, ground in (('relics', RELICS, lambda item: item['rarity']), ('curses', CURSES, lambda item: item['kind'])):
        places = PLACES[group]
        missing = [item['id'] for item in content[group] if item['id'] not in drawings]
        if missing or len(content[group]) > len(places): raise SystemExit(f'{group}: no drawing for {missing}, {len(content[group])} of {len(places)} places')
        for place, item in zip(places, content[group]):
            put(place, drawings[item['id']](Item()).done(GROUNDS[ground(item)]))
            item['icon'] = f'{place % 10},{place // 10}'
    (OUT / 'content.json').write_text(json.dumps(content, ensure_ascii=False, indent=1) + '\n', encoding='utf8', newline='\n')
    for n, (column, row) in enumerate(((32, 0), (33, 0), (34, 0), (33, 1))): put(133 + n, bare(column, row, row == 1))
    put(69, renew())
    put(137, marks()[77]); put(138, bare(38, 6, True)); put(139, skull())
    shop = stall()
    sheet.save(OUT / 'RogueSheet.png')
    # A fusion that somebody found is kept by its row, so the ones of a new kind go below.
    pairs = [(a, b) for a in range(6) for b in range(a + 1, 6)] + [(a, 6) for a in range(6)]
    bombs = Image.new('RGBA', (48, 16 * len(pairs)))
    for row, (a, b) in enumerate(pairs):
        for size in range(3): bombs.alpha_composite(fused(KINDS[a], KINDS[b], size), (size * 16, row * 16))
    bombs.save(OUT / 'FusedBombs.png')
    if len(sys.argv) > 1:
        view = Image.new('RGBA', (160 + 8 + 96, sheet.height), (72, 128, 80, 255))
        view.alpha_composite(sheet, (0, 0)); view.alpha_composite(bombs, (168, 0)); view.alpha_composite(shop, (168, 250))
        view.resize((view.width * 4, view.height * 4), 0).save(sys.argv[1])


if __name__ == '__main__': main()
