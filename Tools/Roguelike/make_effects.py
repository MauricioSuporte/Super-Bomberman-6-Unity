"""Draws the effects of the roguelike mode as pixel art frames: Assets/Resources/Roguelike/RogueEffects.png.

Run: python Tools/Roguelike/make_effects.py [preview.png]
One effect for each row, in the order of RogueArt.Effect, six frames of 96x96 at 16 pixels per tile. Every pixel is full or empty and
comes from a short ramp, so nothing is ever scaled, faded or tinted in the game. A change here needs no other change, a new row does."""
import math, sys
from pathlib import Path
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[2] / 'Assets/Resources/Roguelike/RogueEffects.png'
SHEET = OUT.with_name('RogueSheet.png')
SIZE, FRAMES, MID = 96, 6, 48
INK = (32, 24, 40)
# White, light, middle, dark.
FIRE = ((255, 252, 216), (255, 220, 72), (248, 136, 32), (184, 48, 24))
SMOKE = ((248, 240, 224), (216, 196, 176), (160, 136, 128), (96, 80, 88))
ICE = ((255, 255, 255), (192, 240, 255), (104, 184, 248), (48, 96, 200))
GHOST = ((240, 255, 208), (168, 248, 104), (64, 192, 80), (16, 104, 72))
GOLD = ((255, 255, 240), (255, 240, 128), (248, 192, 48), (184, 112, 16))
CRIT = ((255, 255, 255), (255, 240, 112), (240, 72, 160), (112, 32, 168))


class Frame:
    def __init__(self):
        self.im = Image.new('RGBA', (SIZE, SIZE))
        self.d = ImageDraw.Draw(self.im)

    def dot(self, x, y, c, w=1, h=1):
        x, y = round(MID + x), round(MID + y)
        self.d.rectangle((x, y, x + w - 1, y + h - 1), fill=c)

    def disc(self, x, y, r, c):
        """A round shape on whole pixels, the same on every side."""
        for py in range(-math.ceil(r), math.ceil(r)):
            half = round(math.sqrt(max(0, r * r - (py + 0.5) ** 2)))
            if half: self.dot(round(x) - half, round(y) + py, c, half * 2)

    def puff(self, x, y, r, ramp):
        """A ball of smoke or fire: dark line, shade below on the right, light above on the left."""
        self.disc(x, y, r + 1, INK)
        self.disc(x, y, r, ramp[3])
        if r > 1.5: self.disc(x - 0.6, y - 0.6, r - 1, ramp[2])
        if r > 3: self.disc(x - 1.2, y - 1.2, r - 2.4, ramp[1])
        if r > 5: self.disc(x - 2, y - 2, r - 4.4, ramp[0])

    def shape(self, points, c):
        self.d.polygon([(round(MID + x), round(MID + y)) for x, y in points], fill=c)

    def spikes(self, count, inner, outer, c, turn=0.0, short=1.0):
        points = []
        for i in range(count * 2):
            r = inner if i % 2 else outer * (short if i % 4 else 1)
            a = math.pi * i / count + turn
            points.append((math.cos(a) * r, math.sin(a) * r))
        self.shape(points, c)

    def twinkle(self, x, y, size, ramp):
        """A four-pointed star of the consoles. Sizes 0 to 3."""
        for n in range(size, 0, -1):
            c = ramp[1] if n == size and size > 1 else ramp[0]
            self.dot(x - n, y, c); self.dot(x + n, y, c); self.dot(x, y - n, c); self.dot(x, y + n, c)
        if size > 2:
            for a in (-1, 1):
                for b in (-1, 1): self.dot(x + a, y + b, ramp[2])
        self.dot(x, y, ramp[0])

    def flame(self, x, y, h, ramp, lean=0):
        """A tongue of fire that stands on x, y."""
        rows = {4: (1, 2, 2, 1), 6: (1, 1, 2, 3, 3, 2), 9: (1, 1, 2, 2, 3, 4, 4, 4, 3), 12: (1, 1, 2, 2, 3, 3, 4, 5, 5, 5, 4, 3)}[h]
        for tone, cut in ((INK, -1), (ramp[3], 0), (ramp[2], 1), (ramp[1], 2), (ramp[0], 3)):
            for n, half in enumerate(rows):
                wide = half - cut
                if wide <= 0 or cut > 0 and n < cut * 2: continue
                self.dot(x - wide + (lean if n < len(rows) // 2 else 0), y - len(rows) + n + 1, tone, wide * 2)

    def shard(self, x, y, angle, length, ramp):
        """A splinter of ice that flies away from the middle."""
        c, s = math.cos(angle), math.sin(angle)
        def put(forth, aside): return x + c * forth - s * aside, y + s * forth + c * aside
        self.shape([put(length + 1.5, 0), put(0, 3.4), put(-length * 0.6 - 1.5, 0), put(0, -3.4)], INK)
        self.shape([put(length, 0), put(0, 2.2), put(-length * 0.6, 0), put(0, -2.2)], ramp[2])
        self.shape([put(length - 1, 0), put(0, -2.2), put(-length * 0.6, 0)], ramp[1])
        self.d.line([(round(MID + a), round(MID + b)) for a, b in (put(length - 2, 0), put(-length * 0.3, 0))], fill=ramp[0])


def around(count, radius, turn=0.0):
    for i in range(count):
        a = math.tau * i / count + turn
        yield i, math.cos(a) * radius, math.sin(a) * radius, a


def pop(n):
    """An enemy that bursts, as wide as it hurts: 1.6 tiles."""
    f = Frame()
    if n == 0: f.spikes(8, 7, 15, INK); f.spikes(8, 6, 13, FIRE[1]); f.disc(0, 0, 6, FIRE[0])
    elif n == 1:
        for i, x, y, _ in around(8, 9): f.puff(x, y, 6, FIRE)
        f.disc(0, 0, 8, FIRE[1]); f.disc(0, 0, 6, FIRE[0])
    elif n in (2, 3):
        for i, x, y, _ in around(8, (15, 19)[n - 2], 0.39): f.puff(x, y, (6.5, 5)[n - 2] - i % 2, FIRE)
        if n == 2:
            for i, x, y, _ in around(8, 8): f.puff(x, y, 3.4, FIRE)
    else:
        for i, x, y, _ in around(8, (21, 23)[n - 4], 0.39): f.puff(x, y - (n - 3), (3.6, 1.6)[n - 4] - i % 2 * 0.6, SMOKE)
    if n in (2, 3, 4):
        for i, x, y, _ in around(8, (20, 24, 25)[n - 2]): f.dot(x, y, FIRE[n - 2], 2 if n < 4 else 1, 2 if n < 4 else 1)
    return f


def plague(n):
    """The fire of a burning enemy jumps over to its neighbours: 2.6 tiles."""
    f = Frame()
    radius, h = (6, 15, 24, 32, 38, 41)[n], (9, 12, 12, 9, 6, 4)[n]
    count = (6, 8, 10, 12, 12, 12)[n]
    for i, x, y, _ in sorted(around(count, radius, n * 0.12), key=lambda p: p[2]): f.flame(x, y + h // 2, h, FIRE, (n + i) % 3 - 1)
    if 0 < n < 5:
        for i, x, y, _ in around(count, radius - 9, 0.3): f.dot(x, y, FIRE[1 + i % 3], 2, 2)
    return f


def ice(n):
    """The horn that freezes a whole room: splinters fly out of a burst of snow."""
    f = Frame()
    if n == 0: f.spikes(8, 6, 14, INK); f.spikes(8, 5, 12, ICE[2]); f.spikes(8, 3, 9, ICE[0])
    elif n == 1:
        for i, x, y, _ in around(8, 10): f.puff(x, y, 5, ICE)
        f.disc(0, 0, 8, ICE[1]); f.disc(0, 0, 5, ICE[0])
    if n:
        for i, x, y, a in around(8, (18, 26, 33, 39, 43)[n - 1], 0.2):
            if n < 4: f.shard(x, y, a, (7, 7, 5)[n - 1], ICE)
            else: f.twinkle(x, y, 6 - n, ICE)
        for i, x, y, _ in around(8, (12, 18, 25, 31, 36)[n - 1], 0.39): f.twinkle(x, y, (1, 2, 3, 2, 1)[n - 1], ICE)
    return f


def undead(n):
    """An enemy gets up again: ghost fire rises out of the floor around it."""
    f = Frame()
    if n < 5:
        # Behind and before the body, so it stands inside.
        for i, x, y, _ in sorted(around(8, (13, 13, 12, 12, 11)[n], n * 0.25), key=lambda p: p[2]):
            f.flame(x, y * 0.5 + 8 - (0, 0, 2, 5, 9)[n], (4, 9, 12, 9, 6)[n], GHOST, (i + n) % 3 - 1)
    for i, x, y, _ in around(6, 10 + n, 0.5):
        rise = n * 5 + i % 3 * 3
        if n: f.twinkle(x, 6 - rise + y * 0.3, max(0, 2 - (n + i) % 3), GHOST)
    return f


def crit(n):
    """A critical hit: a spiky flash with the colours of its picture in the pause, then splinters of light."""
    f = Frame()
    if n == 0: f.spikes(4, 4, 15, INK, short=0.6); f.spikes(4, 3, 13, CRIT[1], short=0.6); f.spikes(4, 2, 9, CRIT[0], short=0.6)
    elif n < 4:
        big, turn = (24, 27, 23)[n - 1], (0, 0.2, 0.2)[n - 1]
        f.spikes(8, big * 0.5, big, INK, turn, 0.8)
        f.spikes(8, big * 0.5 - 1.5, big - 3, CRIT[3], turn, 0.8)
        f.spikes(8, big * 0.42, big - 6, CRIT[2], turn, 0.78)
        if n < 3: f.spikes(8, big * 0.3, big - 10, CRIT[1], turn, 0.76); f.disc(0, 0, big * 0.3, CRIT[0])
        else:
            hole = Image.new('RGBA', (SIZE, SIZE))
            h = Frame()
            h.spikes(8, 8, 15, INK, turn, 0.8)
            f.im.paste(hole, (0, 0), h.im); f.d = ImageDraw.Draw(f.im)
    if n > 1:
        for i, x, y, a in around(8, (26, 28, 31, 34)[n - 2], 0.39 + 0.2):
            f.twinkle(x, y, (2, 3, 2, 1)[n - 2] - i % 2, (CRIT[0], CRIT[1], CRIT[2]))
    return f


def gather(n):
    """Somebody stands up again. Stars close in on them while a light opens from the floor."""
    f = Frame()
    half = (0, 1, 2, 3, 5, 7)[n]
    column(f, half, (0, 20, 32, 42, 46, 46)[n])
    for i, x, y, _ in around(8, (30, 26, 21, 16, 11, 6)[n], n * 0.45): f.twinkle(x, y, 3 - (i + n) % 2, GOLD)
    return f


def column(f, half, high):
    if not half: return
    base = 8
    for c, w in ((GOLD[2], half), (GOLD[1], half - 2), (GOLD[0], half - 4)):
        if w > 0: f.dot(-w, base - high, c, w * 2, high)
    # The upper end breaks up into lines, the way a sprite without transparency lets light go.
    for y in range(high * 2 // 3):
        gone = y < high // 6 and y % 4 or y < high // 3 and y % 3 == 1 or y >= high // 3 and y % 5 == 1
        if gone: f.d.rectangle((MID - half, MID + base - high + y, MID + half, MID + base - high + y), fill=(0, 0, 0, 0))
    if half > 1: f.dot(-half + 1, base, GOLD[2], half * 2 - 2)


def risen(n):
    """The light closes and stars run out over the floor."""
    f = Frame()
    column(f, (9, 6, 4, 2, 0, 0)[n], 46)
    if n < 2: f.spikes(8, 8, 18 - n * 2, GOLD[1]); f.spikes(8, 6, 12 - n, GOLD[0])
    for i, x, y, _ in around(12, (12, 19, 25, 30, 34, 37)[n], 0.26): f.twinkle(x, y * 0.7 + 3, (3, 3, 2, 2, 1, 0)[n], GOLD)
    return f


def shield(n):
    """A guard that nothing hurts for a moment: a bubble with a light that wanders over it."""
    f = Frame()
    f.disc(0, 0, 17, ICE[3]); f.disc(0, 0, 16, ICE[1]); f.disc(0, 0, 15, (0, 0, 0, 0))
    ring = [(x, y) for x in range(-17, 17) for y in range(-17, 17) if 13.4 <= math.hypot(x + 0.5, y + 0.5) < 15]
    for x, y in ring:
        a = (math.atan2(y + 0.5, x + 0.5) / math.tau - n / FRAMES) % 1
        if a < 0.16: f.dot(x, y, ICE[0])
        elif 0.5 < a < 0.6: f.dot(x, y, ICE[2])
    for x, y, w, h in ((-9, -10, 4, 2), (-11, -8, 2, 3), (8, 9, 2, 2)): f.dot(x, y, ICE[0], w, h)
    return f


def doorway(n):
    """The hole of a door opens. The last frames are the door itself, which goes on turning in the sheet."""
    f = Frame()
    door = Image.open(SHEET).convert('RGBA').crop((n % 4 * 16, 112, n % 4 * 16 + 16, 128))
    keep = Frame(); keep.disc(0, 0, (2, 4, 6, 8, 9, 12)[n], INK)
    whole = Image.new('RGBA', (SIZE, SIZE)); whole.paste(door, (MID - 8, MID - 8))
    f.im.paste(whole, (0, 0), keep.im)
    f.d = ImageDraw.Draw(f.im)
    if n < 4:
        for i, x, y, _ in around(6, (4, 7, 10, 12)[n], n * 0.4): f.twinkle(x, y, (1, 2, 2, 1)[n], ((255, 255, 255), (232, 168, 255), (168, 80, 224)))
    return f


ROWS = [pop, plague, ice, undead, crit, gather, risen, shield, doorway]


def main():
    sheet = Image.new('RGBA', (SIZE * FRAMES, SIZE * len(ROWS)))
    for row, draw in enumerate(ROWS):
        for n in range(FRAMES): sheet.paste(draw(n).im, (n * SIZE, row * SIZE))
    assert {a for _, a in sheet.getchannel('A').getcolors()} == {0, 255}
    sheet.save(OUT)
    if len(sys.argv) > 1:
        view = Image.new('RGBA', sheet.size, (72, 128, 80, 255)); view.alpha_composite(sheet)
        view.resize((view.width * 2, view.height * 2), 0).save(sys.argv[1])


if __name__ == '__main__': main()
