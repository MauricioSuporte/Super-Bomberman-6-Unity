"""Writes the short sounds of the roguelike mode, in the key of the song that plays under them. python make_sounds.py [folder]
Heard hundreds of times in a run: short, soft on top, climbing, and never the same twice in a row."""
import sys
from pathlib import Path
import numpy as np
import soundfile as sf
from scipy.signal import fftconvolve
from make_song import RATE, band, bell, crash, kick, pluck, saw, hz

OUT = Path(__file__).resolve().parents[2] / "Assets/Sounds/Roguelike"
rng = np.random.default_rng(9)
# Root and scale steps that sound good over any chord of the song: the pentatonic of its key.
KEYS = [(64, (0, 3, 5, 7, 10)), (62, (0, 3, 5, 7, 10)), (66, (0, 3, 5, 7, 10)), (60, (0, 3, 5, 7, 10))]


def note(key, step):
    root, scale = KEYS[key]
    return root + 12 * (step // 5) + scale[step % 5]


class Sound:
    def __init__(self, seconds): self.x = np.zeros((int(seconds * RATE), 2))

    def add(self, at, sound, gain=1.0, pan=0.0):
        i = int(at * RATE); sound = sound[:max(0, len(self.x) - i)]
        self.x[i:i + len(sound), 0] += sound * gain * np.cos((pan + 1) * np.pi / 4) * 1.414
        self.x[i:i + len(sound), 1] += sound * gain * np.sin((pan + 1) * np.pi / 4) * 1.414
        return self

    def save(self, name, wet=.14, peak=.8):
        n = int(.7 * RATE); tail = rng.normal(0, 1, (n, 2)) * np.exp(-np.arange(n) / RATE * 7)[:, None]
        tail = band(band(tail.T, "highpass", 400), "lowpass", 6500).T; tail /= np.sqrt((tail ** 2).sum(0))
        x = self.x + wet * np.stack([fftconvolve(self.x[:, c], tail[:, c])[:len(self.x)] for c in (0, 1)], 1)
        x = np.tanh(band(x.T, "lowpass", 11000).T * 1.1)
        fade = int(.12 * RATE); x[-fade:] *= np.linspace(1, 0, fade)[:, None] ** 2
        x *= peak / np.abs(x).max()
        with sf.SoundFile(TARGET / f"{name}.ogg", "w", RATE, 2, format="OGG", subtype="VORBIS", compression_level=.3) as file: file.write(x)
        print(f"{name:12} {len(x) / RATE:.2f} s, rms {np.sqrt((x ** 2).mean()):.3f}, start {np.argmax(np.abs(x).max(1) > .05) / RATE * 1000:.0f} ms")


def brass(notes, seconds, bright=2600):
    t = np.arange(int(seconds * RATE)) / RATE
    e = np.minimum(1, t * 70) * np.where(t < seconds - .15, 1, np.clip((seconds - t) / .15, 0, 1)) * (.7 + .3 * np.exp(-t * 6))
    return band(sum(saw(hz(k), len(t), d, .004, p) for k in notes for d, p in ((-8, .1), (7, .6))), "lowpass", bright) * e * .16


def sweep(low, high, seconds, power=1.5):
    """Air that rushes from one pitch to another."""
    k = np.linspace(0, 1, int(seconds * RATE)); out = np.zeros(len(k)); noise = rng.normal(0, 1, len(k)); steps = 6
    for i in range(steps):
        f = low * (high / low) ** (i / (steps - 1))
        out += band(noise, "bandpass", (f * .75, min(18000, f * 1.33))) * np.exp(-((k - i / (steps - 1)) * steps * .8) ** 2)
    return out * np.sin(np.pi * k ** power) * .8


def spark(k):
    x, y = bell(k), .5 * pluck(k); x[:len(y)] += y
    return x


def main():
    # The room is won: four quick steps up and one that stays. Each room of the world starts one step higher.
    for world in range(3):
        for place in range(5):
            s = Sound(1.5)
            for i, up in enumerate((0, 1, 2, 4)):
                s.add(i * .075, spark(note(world, place + up) + 12), .75, (-.3, .3, -.2, .2)[i]); s.add(i * .075, pluck(note(world, place + up)), .5)
            top = [note(world, place + 5), note(world, place + 7)]
            for k in top: s.add(.32, bell(k + 12), .7, .2 if k == top[0] else -.2)
            s.add(.32, brass([note(world, place), *top], .55), .8).add(.32, kick(), .4).add(.38, crash() * .5, .25)
            s.save(f"Clear {world + 1}-{place + 1}")
    # A rival is down: the same steps, wider, and home in a major chord.
    s = Sound(3.4)
    for i, k in enumerate((60, 63, 67, 72, 75, 79)): s.add(i * .085, spark(k + 12), .7, .4 * (-1) ** i)
    s.add(.52, brass([56, 63, 68, 72], .42), 1).add(.52, kick(), .7).add(.94, brass([58, 65, 70, 74], .42), 1).add(.94, kick(), .7)
    s.add(1.36, brass([60, 64, 67, 72, 76, 79], 1.3, 3400), 1.1).add(1.36, kick(), .9).add(1.36, crash(), .7)
    for i, k in enumerate((84, 88, 91, 96, 91, 96)): s.add(1.42 + i * .11, bell(k), .4, .5 * (-1) ** i)
    s.save("Clear Boss")
    for key in range(4):
        # Doors: three knocks of light, one for each door as it pops up.
        s = Sound(1.15)
        for i in range(3):
            s.add(i * .12, kick(), .28).add(i * .12 + .1, spark(note(key, 3 + 2 * i) + 12), .75, (i - 1) * .5).add(i * .12 + .13, bell(note(key, 5 + 2 * i) + 12), .3, (1 - i) * .5)
        s.add(0, sweep(500, 5000, .4), .16); s.save(f"Doors {key + 1}")
        # Going through: air that pulls in, two notes up and a soft landing.
        s = Sound(.95)
        s.add(0, sweep(350, 6500, .42, 2), .5).add(.02, spark(note(key, 3) + 12), .5, -.2).add(.11, spark(note(key, 5) + 12), .6, .2).add(.2, spark(note(key, 8) + 12), .7).add(.3, kick(), .55)
        s.save(f"Enter {key + 1}")
    t = np.arange(int(.5 * RATE)) / RATE
    # Armor: glass and metal, with a bright end.
    s = Sound(.7); metal = sum(np.sin(2 * np.pi * f * t) * np.exp(-t * d) for f, d in ((1870, 16), (2710, 19), (3490, 24), (4630, 30)))
    s.add(0, kick(), .7).add(0, band(rng.normal(0, 1, len(t)), "highpass", 2500) * np.exp(-t * 30), .5).add(0, metal, .25)
    for i in range(6): s.add(.05 + i * .035, pluck(88 + (i * 5) % 12), .22, rng.uniform(-.7, .7))
    s.save("Armor")
    # Somebody strong is here: two low steps.
    s = Sound(1.5)
    s.add(0, brass([36, 43, 48], .24, 1500), 1.2).add(0, kick(), .9).add(.28, brass([37, 44, 49], .8, 2100), 1.3).add(.28, kick(), 1).add(.28, crash(), .4); s.save("Danger")
    # Two bombs become one.
    s = Sound(2.2); s.add(0, sweep(300, 9000, .55, 2.5), .55)
    for i in range(7): s.add(i * .07, pluck(60 + 2 * i + 12), .4, .6 * (-1) ** i)
    s.add(.55, kick(), 1).add(.55, crash(), .7).add(.55, brass([60, 67, 72, 76], 1.0, 3400), 1)
    for i, k in enumerate((84, 88, 91, 96)): s.add(.6 + i * .08, bell(k), .5, .4 * (-1) ** i)
    s.save("Fusion")
    # An artefact: a soft knock, then a small bright figure that opens.
    s = Sound(1.3); s.add(0, kick(), .35).add(0, sweep(900, 7000, .3), .22)
    for i, k in enumerate((76, 83, 88, 95)): s.add(.06 + i * .075, spark(k), .6, .35 * (-1) ** i)
    s.add(.42, bell(100), .3).add(.42, brass([64, 71, 76], .55, 2600), .5); s.save("Relic")
    # A curse: something good on top and something wrong under it.
    s = Sound(1.7); s.add(0, sweep(5000, 260, .6, .8), .5).add(.05, brass([40, 46, 52], .5, 1300), 1).add(.05, kick(), .9)
    for i, k in enumerate((87, 81, 84, 78)): s.add(.12 + i * .1, spark(k), .42, .5 * (-1) ** i)
    s.add(.62, brass([39, 45, 51, 54], .75, 1100), 1.1).add(.62, kick(), 1).add(.66, bell(69), .3); s.save("Curse")
    # The end of a run, twice. The bad one still looks up at the end: there is always another run.
    s = Sound(2.6)
    for i, k in enumerate((67, 63, 60, 55)): s.add(i * .2, spark(k + 12), .7, .2 * (-1) ** i)
    s.add(.8, brass([44, 56, 60, 63], .7, 1500), .8).add(1.45, brass([46, 58, 62, 65], .8, 2000), .8).add(1.5, bell(82), .4).add(1.65, bell(89), .4); s.save("Lost")
    s = Sound(4.6)
    for at, chord in ((0, [60, 64, 67]), (.18, [60, 64, 67]), (.36, [60, 64, 67]), (.54, [65, 69, 72]), (.99, [67, 71, 74]), (1.44, [60, 67, 72, 76, 79])):
        s.add(at, brass(chord, 1.9 if at > 1.4 else .4 if at > .5 else .14, 3400), 1).add(at, kick(), .7)
    s.add(1.44, crash(), .8)
    for i, k in enumerate((84, 88, 91, 96, 100, 96, 91, 96)): s.add(1.5 + i * .12, bell(k), .42, .5 * (-1) ** i)
    s.save("Won")


if __name__ == "__main__":
    TARGET = Path(sys.argv[1]) if len(sys.argv) > 1 else OUT
    TARGET.mkdir(parents=True, exist_ok=True)
    main()
