"""Writes the song of the roguelike mode: an intro and a loop without a seam. Needs numpy, scipy and soundfile.
C sharp minor at 134 BPM. It lies between the title (129) and the achievements (137), with the bass of the boss rush."""
import sys
from pathlib import Path
import numpy as np
import soundfile as sf
from scipy.signal import butter, sosfilt

RATE, BPM = 44100, 134
STEP = 60 / BPM / 4
BAR = 16
OUT = Path(__file__).resolve().parents[2] / "Assets/Sounds"
NAMES = {n: i for i, n in enumerate("C C# D D# E F F# G G# A A# B".split())}
rng = np.random.default_rng(6)


def hz(note):
    if isinstance(note, str):
        note = NAMES[note[:-1]] + 12 * (int(note[-1]) + 1)
    return 440 * 2 ** ((note - 69) / 12)


def midi(note):
    return NAMES[note[:-1]] + 12 * (int(note[-1]) + 1)


def band(x, kind, freq, order=2):
    return sosfilt(butter(order, freq, kind, fs=RATE, output="sos"), x)


def env(n, attack, decay, sustain, release):
    """n samples held, then a release."""
    a, d, r = int(attack * RATE), int(decay * RATE), int(release * RATE)
    t = np.arange(n)
    held = np.where(t < a, t / max(a, 1), sustain + (1 - sustain) * np.exp(-(t - a) / max(d, 1)))
    return np.concatenate([held, held[-1] * np.linspace(1, 0, r) ** 2])


def saw(f, n, detune=0.0, vibrato=0.0, phase=0.0):
    t = np.arange(n) / RATE
    bend = f * 2 ** (detune / 1200) * (1 + vibrato * np.sin(2 * np.pi * 5.6 * t) * np.clip((t - .13) * 6, 0, 1))
    p = phase + np.cumsum(bend) / RATE
    x = 2 * (p % 1) - 1
    # Takes the edge off the step, which would alias.
    dt = bend / RATE
    q = p % 1
    lo, hi = q < dt, q > 1 - dt
    x[lo] -= (2 * (q / dt) - (q / dt) ** 2 - 1)[lo]
    x[hi] -= (((q - 1) / dt) ** 2 + 2 * (q - 1) / dt + 1)[hi]
    return x


class Track:
    def __init__(self, steps):
        self.x = np.zeros((int((steps + 64) * STEP * RATE), 2))

    def add(self, step, sound, gain=1.0, pan=0.0):
        i = int(round(step * STEP * RATE))
        sound = sound[:max(0, len(self.x) - i)]
        self.x[i:i + len(sound), 0] += sound * gain * np.cos((pan + 1) * np.pi / 4) * 1.414
        self.x[i:i + len(sound), 1] += sound * gain * np.sin((pan + 1) * np.pi / 4) * 1.414


# ----- Instruments -----

def lead(note, steps):
    f, n = hz(note), int(steps * STEP * RATE * .94)
    e = env(n, .006, .25, .62, .07)
    m = len(e)
    x = saw(f, m, -7, .006) + saw(f, m, 7, .006, .3) + .7 * np.sign(saw(f, m, 0, .006) - .2)
    return band(x, "lowpass", min(6500, f * 7)) * e * .3


def pluck(note, steps=1):
    f = hz(note)
    t = np.arange(int(.32 * RATE)) / RATE
    x = np.sin(2 * np.pi * f * t + 2.2 * np.exp(-t * 18) * np.sin(2 * np.pi * f * 2 * t)) + .3 * np.sin(2 * np.pi * f * 3 * t) * np.exp(-t * 25)
    return x * np.exp(-t * 11) * np.minimum(1, t * 900) * .5


def bell(note):
    f = hz(note)
    t = np.arange(int(1.4 * RATE)) / RATE
    return np.sin(2 * np.pi * f * t + 1.8 * np.exp(-t * 5) * np.sin(2 * np.pi * f * 3.5 * t)) * np.exp(-t * 3.6) * np.minimum(1, t * 600) * .4


def bass(note, steps):
    f, n = hz(note), int(steps * STEP * RATE * .82)
    e = env(n, .003, .12, .55, .03)
    t = np.arange(len(e)) / RATE
    body = np.sin(2 * np.pi * f * t + (2.6 * np.exp(-t * 16) + .5) * np.sin(2 * np.pi * f * t))
    slap = band(saw(f, len(e)), "lowpass", 1400) * np.exp(-t * 14)
    return np.tanh((body + .55 * slap) * 1.3) * e * .75


def stab(notes, steps=1.4):
    n = int(steps * STEP * RATE)
    e = env(n, .003, .09, .35, .08)
    x = sum(saw(hz(k), len(e), d, 0, p) for k in notes for d, p in ((-9, .1), (8, .6)))
    return band(band(x, "lowpass", 3800), "highpass", 260) * e * .11


def pad(notes, steps):
    n = int(steps * STEP * RATE)
    e = env(n, .12, 1, .85, .35)
    x = sum(saw(hz(k), len(e), d, .002, p) for k in notes for d, p in ((-11, .2), (0, .5), (12, .8)))
    return band(band(x, "lowpass", 1700), "highpass", 200) * e * .055


def kick():
    t = np.arange(int(.3 * RATE)) / RATE
    x = np.sin(2 * np.pi * (49 * t + 5.2 * (1 - np.exp(-t * 34)))) * np.exp(-t * 11)
    return np.tanh(x * 1.8) * .95 + rng.normal(0, 1, len(t)) * np.exp(-t * 500) * .15


def snare(ghost=False):
    t = np.arange(int(.24 * RATE)) / RATE
    noise = band(rng.normal(0, 1, len(t)), "bandpass", (1300, 9500)) * np.exp(-t * (38 if ghost else 19))
    tone = np.sin(2 * np.pi * (185 * t + 1.6 * (1 - np.exp(-t * 60)))) * np.exp(-t * 26)
    return np.tanh(noise * .5 + tone * .8) * (.22 if ghost else .75)


def clap():
    t = np.arange(int(.22 * RATE)) / RATE
    hits = sum(np.where(t >= d, np.exp(-(t - d) * (160 if d < .02 else 22)), 0) for d in (0, .009, .019, .028))
    return band(rng.normal(0, 1, len(t)), "bandpass", (900, 5200)) * hits * .42


def hat(opened=False):
    t = np.arange(int((.2 if opened else .05) * RATE)) / RATE
    metal = sum(np.sign(np.sin(2 * np.pi * f * t)) for f in (4021, 5333, 6521, 7919, 8803))
    return band(metal * .2 + rng.normal(0, .6, len(t)), "highpass", 7500, 4) * np.exp(-t * (16 if opened else 85)) * .34


def crash():
    t = np.arange(int(1.8 * RATE)) / RATE
    return band(rng.normal(0, 1, len(t)), "highpass", 4200) * np.exp(-t * 2.8) * .3


def riser(steps):
    n = int(steps * STEP * RATE)
    k = np.linspace(0, 1, n)
    out, noise = np.zeros(n), rng.normal(0, 1, n)
    for low, high in ((600, 1500), (1500, 4000), (4000, 10000)):
        out += band(noise, "bandpass", (low, high)) * np.exp(-((k - np.log2(high / 600) / 4.2) * 3) ** 2)
    return out * k ** 2 * .35


# ----- The score. Chords of eight bars, melodies as (step, length, note). -----

CHORDS = {"C#m": "C#3 E3 G#3 B3", "A": "A2 C#3 E3 G#3", "B": "B2 D#3 F#3 A3", "G#7": "G#2 C3 D#3 F#3", "F#m": "F#2 A2 C#3 E3", "E": "E2 G#2 B2 D#3"}
A = "C#m C#m A B C#m C#m A G#7".split()
B = "F#m B E A F#m G#7 C#m C#m".split()
C = "A B C#m E A B G#7 G#7".split()

HOOK = [(0, 3, "C#5"), (3, 3, "E5"), (6, 2, "G#5"), (8, 3, "F#5"), (11, 1, "E5"), (12, 2, "D#5"), (14, 2, "E5")]
THEME_A = [HOOK,
    [(0, 6, "C#5"), (6, 2, "G#4"), (8, 2, "B4"), (10, 4, "C#5"), (14, 2, "D#5")],
    [(0, 3, "E5"), (3, 3, "C#5"), (6, 2, "A4"), (8, 3, "C#5"), (11, 1, "E5"), (12, 4, "A5")],
    [(0, 3, "G#5"), (3, 3, "F#5"), (6, 2, "D#5"), (8, 6, "F#5"), (14, 2, "G#5")],
    HOOK,
    [(0, 3, "B5"), (3, 3, "G#5"), (6, 2, "E5"), (8, 6, "G#5"), (14, 1, "A5"), (15, 1, "G#5")],
    [(0, 3, "A5"), (3, 3, "G#5"), (6, 2, "E5"), (8, 4, "C#5"), (12, 4, "E5")],
    [(0, 3, "D#5"), (3, 3, "F#5"), (6, 2, "G#5"), (8, 4, "C6"), (12, 2, "G#5"), (14, 2, "D#5")]]
THEME_B = [
    [(0, 6, "A5"), (6, 2, "G#5"), (8, 4, "F#5"), (12, 4, "C#5")],
    [(0, 6, "F#5"), (6, 2, "E5"), (8, 8, "D#5")],
    [(0, 6, "G#5"), (6, 2, "F#5"), (8, 4, "E5"), (12, 4, "B4")],
    [(0, 6, "E5"), (6, 2, "D#5"), (8, 8, "C#5")],
    [(0, 2, "A4"), (2, 2, "C#5"), (4, 4, "F#5"), (8, 2, "G#5"), (10, 6, "A5")],
    [(0, 6, "G#5"), (6, 2, "A5"), (8, 4, "G#5"), (12, 4, "C6")],
    [(0, 10, "C#6"), (10, 2, "B5"), (12, 4, "G#5")],
    [(0, 3, "B5"), (3, 3, "G#5"), (6, 2, "F#5"), (8, 4, "E5"), (12, 4, "D#5")]]
THEME_C = [[(0, 8, "E5"), (8, 4, "C#5"), (12, 4, "E5")], [(0, 8, "F#5"), (8, 8, "D#5")], [(0, 12, "G#5"), (12, 4, "E5")], [(0, 16, "B4")],
    [(0, 8, "C#5"), (8, 4, "E5"), (12, 4, "A5")], [(0, 8, "B5"), (8, 8, "F#5")], [(0, 16, "G#5")], []]
THIRD = {"C#": "E", "D#": "F#", "E": "G#", "F#": "A", "G#": "B", "A": "C#", "B": "D#", "C": "D#"}  # Above, inside the scale.


def upper(note):
    name, octave = THIRD[note[:-1]], int(note[-1])
    return f"{name}{octave + (NAMES[name] < NAMES[note[:-1]])}"


SECTIONS = [("intro", A[:4], []), ("a", A, THEME_A), ("a2", A, THEME_A), ("b", B, THEME_B), ("c", C, THEME_C), ("a3", A, THEME_A)]


def render():
    order = SECTIONS + SECTIONS[1:]  # The second time carries the echo of the first one, so the cut can not be heard.
    bars = sum(len(section[1]) for section in order)
    names = "drums hats bass keys lead arp pads".split()
    t = {name: Track(bars * BAR) for name in names}
    kicks = []
    bar = 0
    for name, chords, theme in order:
        size = len(chords)
        for i, chord in enumerate(chords):
            at, last = bar * BAR, i == size - 1
            tones = [midi(k) for k in CHORDS[chord].split()]
            root = tones[0]
            calm, full = name == "c" and i < 6, name in ("a2", "b", "a3")
            # Drums
            if not calm and not (name == "intro" and i < 1):
                for s in ((0, 4, 8, 12) if not last else (0, 4, 8)):
                    t["drums"].add(at + s, kick()); kicks.append(at + s)
                if full and i % 2: t["drums"].add(at + 14.5, kick(), .6)
                if name != "intro" or i > 1:
                    for s in (4, 12):
                        t["drums"].add(at + s, snare(), .8); t["drums"].add(at + s, clap(), .8, .1)
                    for s in (7, 9.08, 15.08): t["drums"].add(at + s, snare(True), .8, -.15)
            elif calm:
                t["drums"].add(at, kick(), .7); kicks.append(at)
                if i > 1: t["drums"].add(at + 8, clap(), .5)
            if last:
                for s in range(8, 16): t["drums"].add(at + s, snare(), .25 + .07 * (s - 8), (s - 12) * .06)
            if name == "c" and i in (4, 5): t["hats"].add(at, riser(16), .5)
            for s in range(0, 16, 1 if full else 2):
                if calm and s % 4: continue
                t["hats"].add(at + s + (.1 if s % 2 else 0), hat(), (.9, .42, .65, .42)[s % 4], .25)
            if not calm:
                for s in (2, 6, 10, 14): t["hats"].add(at + s, hat(True), .62, -.2)
            if i == 0 and name != "c": t["hats"].add(at, crash(), .9, -.1)
            # Bass: octaves that leave room for the kick.
            low = root - 12 if root >= 45 else root
            if calm:
                t["bass"].add(at, bass(low, 6), .8); t["bass"].add(at + 6, bass(low, 2), .7); t["bass"].add(at + 10, bass(low + 7, 4), .7)
            else:
                for s, length, up in ((0, 1.5, 0), (2, 1, 12), (3, 1, 0), (5, 1, 0), (6, 1.6, 12), (8, 1.5, 0), (10, 1, 12), (11, 1, 0), (13, 1, 7), (14, 1, 12), (15, 1, 10)):
                    t["bass"].add(at + s, bass(low + up, length), .95 if up == 0 else .7)
            # Chords
            voicing = [k + 12 if k < 56 else k for k in tones]
            if calm: t["pads"].add(at, pad(voicing, 16), 1.5)
            else:
                t["pads"].add(at, pad(voicing, 16), .7 if full else .45)
                for s in (3, 6, 11, 14) if name != "b" else (2, 6, 10, 14): t["keys"].add(at + s, stab(voicing), .9, -.25 if s % 4 else .25)
            # A little machine that never stops
            run = [voicing[0] + 12, voicing[1] + 12, voicing[2] + 12, voicing[3] + 12, voicing[2] + 12, voicing[1] + 12]
            for s in range(16):
                level = .5 if name in ("intro", "c") else .2
                t["arp"].add(at + s, pluck(run[s % 6]), level * (1 if s % 4 == 0 else .7), .5 * np.sin(s * 1.3))
            # The tune
            if i < len(theme):
                for s, length, note in theme[i]:
                    if name == "c": t["arp"].add(at + s, bell(note), 1.05, .1); t["lead"].add(at + s, lead(midi(note) - 12, length), .35, -.2)
                    else:
                        t["lead"].add(at + s, lead(note, length), 1.0)
                        if name in ("a2", "a3"): t["lead"].add(at + s, lead(upper(note), length), .42, .45)
                        if name == "a3": t["lead"].add(at + s, lead(midi(note) - 12, length), .4, -.45)
                        if name == "b": t["arp"].add(at + s, bell(note), .5, -.3)
            bar += 1
    gains = dict(drums=.8, hats=.75, bass=.62, keys=1.05, lead=.62, arp=.62, pads=1.0)
    return master(t, kicks, gains, 4, 40)


def master(t, kicks, gains, intro_bars, loop_bars):
    """Puts the tracks together. The song holds the loop twice and the second one is kept, with the echo of the first."""
    # The kick makes room for itself.
    duck = np.ones(len(t["bass"].x))
    dip = 1 - .5 * np.exp(-np.arange(int(.2 * RATE)) / RATE * 17)
    for k in kicks:
        i = int(round(k * STEP * RATE)); piece = duck[i:i + len(dip)]; piece[:] = np.minimum(piece, dip[:len(piece)])
    # Echo in dotted eighths, from side to side.
    def echo(x, amount, repeat=.38):
        d, out, wet = int(3 * STEP * RATE), x.copy(), x
        for k in range(1, 5):
            wet = band(np.roll(wet, d, 0)[:, ::-1].T, "lowpass", 3600).T; wet[:d] = 0
            out += wet * amount * repeat ** (k - 1)
        return out
    def room(x, amount):
        n = int(1.1 * RATE); g = rng.normal(0, 1, (n, 2)) * np.exp(-np.arange(n) / RATE * 5.5)[:, None]
        from scipy.signal import fftconvolve
        g = band(band(g.T, "highpass", 350), "lowpass", 6000).T; g /= np.sqrt((g ** 2).sum(0))
        return x + amount * np.stack([fftconvolve(x[:, c], g[:, c])[:len(x)] for c in (0, 1)], 1)
    x = {k: t[k].x * gains[k] for k in t}
    for k, depth in (("bass", 1), ("pads", 1), ("keys", .6), ("arp", .5)): x[k] = x[k] * (1 - depth * (1 - duck))[:, None]
    x["lead"], x["arp"] = room(echo(x["lead"], .26), .16), room(echo(x["arp"], .34), .22)
    x["keys"], x["drums"] = room(x["keys"], .15), room(x["drums"], .07)
    mix = band(sum(x.values()).T, "highpass", 28).T
    mix = np.tanh(mix * 1.05) / 1.05
    mix *= .9 / np.abs(mix).max()
    intro = int(round(intro_bars * BAR * STEP * RATE))
    length = int(round(loop_bars * BAR * STEP * RATE))
    return mix[:intro], mix[intro + length:intro + 2 * length], x


def save(title, intro, loop, parts, target=OUT):
    for name, sound in (("Intro", intro), ("Loop", loop)):
        with sf.SoundFile(target / f"{title} {name}.ogg", "w", RATE, 2, format="OGG", subtype="VORBIS", compression_level=.2) as file:
            for i in range(0, len(sound), 8192): file.write(sound[i:i + 8192])
    print(title, "intro", round(len(intro) / RATE, 2), "loop", round(len(loop) / RATE, 2), "rms", round(float(np.sqrt((loop ** 2).mean())), 3),
          "seam", round(float(np.abs(loop[-1] - loop[0]).max()), 3), "largest step", round(float(np.abs(np.diff(loop, axis=0)).max()), 3))
    print({k: round(float(np.sqrt((v ** 2).mean())), 3) for k, v in parts.items()})


if __name__ == "__main__":
    save("Roguelike", *render(), Path(sys.argv[1]) if len(sys.argv) > 1 else OUT)
