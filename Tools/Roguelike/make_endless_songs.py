"""Writes the songs of the Endless mode: one for its lobby, four for the rounds and one for the rivals.
Each one has a key, a groove and instruments that no song of the Roguelike mode uses.
python make_endless_songs.py [folder] [hub|neon|tide|caravan|clockwork|rival]..."""
import sys
from pathlib import Path
import numpy as np
from scipy.signal import lfilter
import make_song as m
from make_song import BAR, RATE, Track, band, bass, bell, clap, crash, env, hat, hz, kick, lead, midi, pad, pluck, riser, saw, snare
from make_stage_songs import above, choir, drum, flute, growl, shaker, tune

QUALITY = {"": (0, 4, 7, 12), "m": (0, 3, 7, 12), "7": (0, 4, 7, 10), "m7": (0, 3, 7, 10), "M7": (0, 4, 7, 11), "6": (0, 4, 7, 9),
           "9": (0, 4, 10, 14), "m9": (0, 3, 10, 14), "M9": (0, 4, 11, 14)}


def chord(name):
    size = 2 if name[1:2] == "#" else 1
    root = 36 + m.NAMES[name[:size]]
    return [root + k for k in QUALITY[name[size:]]]


# ----- Instruments of this mode -----

def keys(note, steps=6):
    """An electric piano: a soft tine over a round body."""
    f, n = hz(note), int(steps * m.STEP * RATE)
    e = env(n, .003, .9, .15, .18)
    t = np.arange(len(e)) / RATE
    body = np.sin(2 * np.pi * f * t + 1.1 * np.exp(-t * 4) * np.sin(2 * np.pi * f * t))
    tine = np.sin(2 * np.pi * f * 7 * t) * np.exp(-t * 26) * .12
    return (body + tine) * e * (1 + .12 * np.sin(2 * np.pi * 4.6 * t)) * .34


def string(note, bright=.5):
    """A plucked string: noise that runs around a short loop and loses its edge."""
    f = hz(note)
    whole = RATE / f - 1
    size = int(whole); part = whole - size
    taps = np.convolve((1 - part, part), (bright / 2, 1 - bright, bright / 2)) * .994
    a = np.zeros(size + 5); a[0] = 1; a[size:size + 4] = -taps
    n = int(1.1 * RATE)
    x = np.zeros(n); x[:size] = band(m.rng.uniform(-1, 1, size), "lowpass", 3800) * np.hanning(size + 2)[1:-1] ** .3 * 1.5
    x = lfilter([1], a, x)
    return band(x, "highpass", 110) * np.exp(-np.arange(n) / RATE * 3.2) * .62


def box(note):
    """A music box."""
    f = hz(note)
    t = np.arange(int(.9 * RATE)) / RATE
    x = np.sin(2 * np.pi * f * t) * np.exp(-t * 6) + .4 * np.sin(2 * np.pi * f * 5.4 * t) * np.exp(-t * 19) + .2 * np.sin(2 * np.pi * f * 2 * t) * np.exp(-t * 11)
    return x * np.minimum(1, t * 1800) * .42


def brass(notes, steps):
    n = int(steps * m.STEP * RATE * .9)
    e = env(n, .018, .16, .6, .07)
    x = sum(saw(hz(k), len(e), d, .003, p) for k in notes for d, p in ((-6, .1), (5, .5)))
    soft, hard = band(x, "lowpass", 900), band(x, "lowpass", 4200)
    return band(soft + (hard - soft) * e, "highpass", 180) * e * .13


def reese(note, steps):
    """Two saws that beat against each other over a clean low sine."""
    f, n = hz(note), int(steps * m.STEP * RATE * .95)
    e = env(n, .006, .3, .8, .05)
    t = np.arange(len(e)) / RATE
    x = band(saw(f, len(e), -16) + saw(f, len(e), 16, 0, .4), "lowpass", 620)
    return np.tanh(np.sin(2 * np.pi * f * t) * .9 + band(x, "highpass", 90) * .55) * e * .68


def soft_bass(note, steps):
    f, n = hz(note), int(steps * m.STEP * RATE * .86)
    e = env(n, .008, .35, .5, .06)
    t = np.arange(len(e)) / RATE
    return np.tanh((np.sin(2 * np.pi * f * t) + .3 * np.sin(4 * np.pi * f * t) * np.exp(-t * 6)) * 1.2) * e * .7


def gate():
    """The big snare of the eighties: a large room cut short."""
    t = np.arange(int(.26 * RATE)) / RATE
    noise = band(m.rng.normal(0, 1, len(t)), "bandpass", (700, 8000)) * np.where(t < .17, .55 + .45 * np.exp(-t * 30), .55 * np.exp(-(t - .17) * 70))
    return np.tanh(noise * .55 + np.sin(2 * np.pi * (190 * t + 1.4 * (1 - np.exp(-t * 50)))) * np.exp(-t * 20) * .8) * .62


def tick(high):
    t = np.arange(int(.05 * RATE)) / RATE
    f = 2600 if high else 1900
    return (np.sin(2 * np.pi * f * t) + .5 * np.sin(2 * np.pi * f * 2.7 * t)) * np.exp(-t * 150) * .4


def rim():
    t = np.arange(int(.06 * RATE)) / RATE
    return (np.sin(2 * np.pi * 1700 * t) + np.sin(2 * np.pi * 820 * t)) * np.exp(-t * 95) * .4


# ----- The scores -----

SONGS = {
    # The lobby: an electric piano in no hurry, a rim and a soft bass, with a detour through another key.
    "hub": dict(title="Endless Lobby", bpm=98, swing=.32, form="a a2 b c a3", chords=dict(
        a="FM9 Em7 Dm9 C6 A#M9 Am7 Gm9 C9", b="A#M9 C9 Am7 Dm9 Gm9 C9 FM9 F9", c="C#M9 D#9 Cm7 Fm A#m9 D#9 Gm7 C9"),
        a="""C5:2 E5:2 G5:3 A5:5 G5:2 E5:2 | G5:3 E5:3 D5:2 B4:6 -:2 | C5:2 D5:2 F5:3 E5:5 D5:2 C5:2 | E5:6 G5:2 A4:6 -:2 |
             D5:2 F5:2 A5:3 C6:5 A5:2 F5:2 | G5:3 E5:3 C5:2 E5:6 -:2 | A#4:2 D5:2 F5:3 A5:5 G5:2 F5:2 | E5:4 D5:4 A#4:4 G4:4""",
        b="""D6:6 C6:2 A5:4 F5:4 | E5:6 G5:2 D5:4 A#4:4 | C6:6 A5:2 G5:4 E5:4 | F5:6 E5:2 D5:4 A4:4 |
             A#4:2 D5:2 F5:2 A5:6 G5:4 | A#5:4 G5:4 E5:4 D5:4 | C5:3 E5:3 G5:2 C6:8 | A5:4 G5:4 D#5:4 C5:4""",
        c="""F5:4 G#5:4 C6:8 | A#5:6 G5:2 F5:8 | D#5:4 G5:4 A#5:8 | G#5:6 G5:2 C5:8 | C#5:4 F5:4 G#5:8 | G5:6 F5:2 C#5:8 | D5:4 F5:4 A#5:4 F5:4 | E5:8 G5:4 A#5:4"""),
    # A night drive: four on the floor, a bass in octaves and a snare in a big room.
    "neon": dict(title="Endless Neon Run", bpm=118, swing=0, form="a a2 b c a3", chords=dict(
        a="Am F C G Am F Dm E7", b="F G Em Am F G C E7", c="Am Em F C Dm Am F E7"),
        a="""A5:3 E5:3 C5:2 D5:2 E5:6 | C5:3 F5:3 A5:2 G5:2 F5:6 | E5:3 G5:3 C6:2 B5:2 G5:6 | D5:3 G5:3 B5:2 A5:2 G5:2 D5:4 |
             A5:3 E5:3 C5:2 D5:2 E5:6 | C6:3 A5:3 F5:2 A5:2 C6:6 | D6:3 C6:3 A5:2 F5:4 A5:4 | B5:6 G#5:2 E5:4 G#5:4""",
        b="""C6:6 A5:2 F5:4 A5:4 | D6:6 B5:2 G5:8 | B5:4 G5:4 E5:4 G5:4 | C6:10 B5:2 A5:4 |
             A5:2 C6:2 F6:6 E6:2 C6:4 | D6:6 B5:2 G5:4 B5:4 | E6:6 D6:2 C6:4 G5:4 | B5:4 D6:4 B5:4 G#5:4""",
        c="""E5:8 C5:8 | B4:8 E5:8 | A5:8 F5:8 | G5:16 | F5:4 A5:4 D6:8 | C6:8 A5:8 | A5:4 C6:4 F6:8 | E6:16"""),
    # Fast water under a slow tune: broken beats, a bass that beats and glass on top.
    "tide": dict(title="Endless Night Tide", bpm=170, swing=0, form="a a2 b c a3 b2 c2 a4", chords=dict(
        a="GM9 F#m7 Em9 Bm7 GM9 A Bm9 F#m7", b="Em9 A DM7 GM9 Em9 F#m7 Bm9 Bm9", c="GM9 A F#m7 Bm9 Em9 F#m7 GM9 F#7"),
        a="""F#5:6 D5:6 A5:4 | A5:4 F#5:4 E5:8 | G5:6 E5:6 B5:4 | A5:4 F#5:4 D5:8 | F#5:6 D5:6 A5:4 | C#6:6 B5:2 A5:8 | D6:6 C#6:2 B5:4 F#5:4 | A5:6 E5:2 C#5:8""",
        b="""B5:4 D6:4 G5:8 | C#6:6 E6:2 A5:8 | F#6:6 E6:2 D6:4 A5:4 | B5:8 A5:4 F#5:4 | G5:4 B5:4 D6:8 | E6:6 C#6:2 A5:8 | D6:6 C#6:2 F#5:8 | D5:4 F#5:4 B5:8""",
        c="""D6:16 | C#6:8 E6:8 | A5:16 | F#5:8 D5:8 | G5:8 B5:8 | C#6:8 A5:8 | B5:8 D6:8 | C#6:8 A#5:8"""),
    # A long way through sand: a plucked string, a flute and hand drums over a scale with a wide step.
    "caravan": dict(title="Endless Dust Caravan", bpm=116, swing=.12, form="a a2 b c a3", chords=dict(
        a="D D D# D Gm Cm D# D", b="Gm Gm Cm D D# Cm D D", c="D# D Cm D D# Gm Cm D"),
        a="""D5:2 D#5:1 F#5:1 G5:2 F#5:2 D#5:2 F#5:2 D5:4 | A5:3 G5:3 F#5:2 G5:1 F#5:1 D#5:2 D5:4 | G5:3 A#5:3 G5:2 A5:1 G5:1 F#5:2 D#5:4 | F#5:2 G5:2 A5:2 A#5:2 A5:8 |
             A#5:3 A5:3 G5:2 D5:4 G5:4 | C6:3 A#5:3 G5:2 D#5:4 G5:4 | A#5:2 A5:1 G5:1 F#5:2 G5:2 D#5:4 G5:4 | F#5:2 D#5:2 D5:2 C5:2 D5:8""",
        b="""D6:6 C6:2 A#5:4 G5:4 | A#5:2 C6:2 A#5:2 A5:2 G5:8 | D#6:6 D6:2 C6:4 G5:4 | C6:2 A#5:2 A5:2 G5:2 F#5:8 |
             G5:4 A#5:4 D#6:6 D6:2 | C6:6 D6:2 D#6:4 C6:4 | D6:3 D#6:1 D6:2 C6:2 A5:4 F#5:4 | A5:2 A#5:2 A5:2 F#5:2 D5:8""",
        c="""G5:16 | F#5:12 D#5:2 F#5:2 | G5:8 D#5:8 | D5:16 | A#5:12 A5:2 G5:2 | D6:8 A#5:8 | C6:8 G5:8 | A5:8 F#5:8"""),
    # A toy that somebody wound up too much: a music box, short strings and wheels that tick in threes.
    "clockwork": dict(title="Endless Clockwork", bpm=140, swing=0, form="a a2 b c a3 b2", chords=dict(
        a="Gm D7 Gm D# Cm Gm A7 D7", b="D# F A# Gm Cm F D# D7", c="Gm F D# D7 Cm A# A7 D7"),
        a="""G5:2 A#5:2 D6:2 A#5:2 G5:2 D5:2 G5:4 | F#5:2 A5:2 C6:2 A5:2 F#5:2 D5:2 F#5:4 | G5:1 A5:1 A#5:2 D6:2 G6:2 F6:2 D6:2 A#5:4 | G5:2 A#5:2 D#6:4 D6:2 A#5:2 G5:4 |
             C6:2 D#6:2 C6:2 G5:2 D#5:2 G5:2 C6:4 | A#5:2 D6:2 A#5:2 G5:2 D5:4 G5:4 | C#6:2 E6:2 C#6:2 A5:2 G5:2 E5:2 C#5:4 | D5:2 F#5:2 A5:2 C6:2 D6:8""",
        b="""D#6:6 D6:2 A#5:4 G5:4 | C6:6 A#5:2 A5:4 F5:4 | D6:6 C6:2 A#5:4 F5:4 | G5:4 A#5:4 D6:8 |
             D#6:2 D6:2 C6:4 G5:4 C6:4 | F6:6 D#6:2 C6:4 A5:4 | G5:4 A#5:4 D#6:4 G6:4 | F#6:4 D6:4 C6:4 A5:4""",
        c="""D5:8 G5:8 | A5:8 C6:8 | A#5:16 | A5:8 F#5:8 | G5:8 D#5:8 | F5:8 A#5:8 | C#6:8 E6:8 | D6:16"""),
    # A rival: brass that shouts, a heavy broken beat and a choir one half step away from home.
    "rival": dict(title="Endless Rival", bpm=152, swing=0, form="a a2 b c a3", chords=dict(
        a="F#m F#m D E F#m F#m Bm C#7", b="D E C#m F#m Bm C#7 F#m C#7", c="F#m G F#m G Bm D C#7 C#7"),
        a="""F#5:3 F#5:1 A5:2 F#5:2 -:2 C#5:2 E5:2 F#5:2 | F#5:3 F#5:1 A5:2 B5:2 C6:1 B5:1 A5:2 F#5:4 | A5:3 F#5:3 D5:2 F#5:4 A5:4 | G#5:3 B5:3 E6:2 D6:2 B5:2 G#5:4 |
             F#5:3 F#5:1 A5:2 F#5:2 -:2 C#5:2 E5:2 F#5:2 | F#5:3 F#5:1 A5:2 C#6:2 E6:2 D6:2 C#6:4 | D6:3 B5:3 F#5:2 B5:4 D6:4 | F6:3 C#6:3 B5:2 G#5:4 F5:4""",
        b="""F#6:6 E6:2 D6:4 A5:4 | G#5:4 B5:4 E6:8 | E6:6 D#6:2 C#6:4 G#5:4 | A5:4 C#6:4 F#6:8 |
             D6:2 C#6:2 B5:4 F#5:4 B5:4 | C#6:4 F6:4 G#5:8 | A5:3 B5:3 C#6:2 F#5:4 A5:4 | G#5:4 B5:4 C#6:4 F6:4""",
        c="""C#5:8 F#5:8 | G5:8 D5:8 | A5:8 F#5:8 | B5:8 G5:8 | D6:8 B5:8 | F#6:8 D6:8 | C#6:16 | F6:8 G#5:8"""),
}

DRUMS = {  # Kick, second bar of the kick, snare, ghost, open hat.
    "hub": ((0, 7, 10), (0, 6, 10, 15), (4, 12), (), ()),
    "neon": ((0, 4, 8, 12), (0, 4, 8, 12, 14), (4, 12), (), (2, 6, 10, 14)),
    "tide": ((0, 10), (0, 2, 11), (4, 12), (7, 9, 15), (6,)),
    "caravan": ((0, 6, 10), (0, 6, 10, 14), (12,), (4,), ()),
    "clockwork": ((0, 8), (0, 6, 8), (4, 12), (14,), ()),
    "rival": ((0, 3, 10), (0, 3, 6, 10, 13), (4, 12), (7, 9, 15), (8,)),
}
HANDS = {  # Step, pitch, side.
    "hub": ((3, 330, .5), (6, 330, .5), (11, 250, -.4), (14, 330, .5)),
    "caravan": ((0, 95, 0), (3, 300, .4), (4, 300, .4), (6, 95, 0), (8, 230, -.4), (10, 300, .4), (11, 300, .4), (12, 95, 0), (14, 230, -.4), (15, 300, .4)),
    "clockwork": ((3, 420, .5), (6, 420, .5), (11, 340, -.5), (14, 420, .5)),
}
BASS = {  # Step, length, and semitones above the root.
    "hub": ((0, 3, 0), (3, 1.4, 7), (7, 2.4, 12), (10, 2.6, 0), (14, 1.6, 7)),
    "neon": tuple((s, .9, 12 if s % 4 == 2 else 0) for s in range(0, 16)),
    "tide": ((0, 5.5, 0), (6, 3.4, 0), (10, 3.6, 7), (14, 1.8, 12)),
    "caravan": ((0, 2.6, 0), (3, 2.6, 0), (6, 1.8, 7), (8, 1.8, 0), (10, 2.6, 0), (14, 1.6, 7)),
    "clockwork": ((0, 1.4, 0), (4, 1.4, 7), (8, 1.4, 0), (12, 1.4, 7), (14, 1.2, 12)),
    "rival": ((0, 2.6, 0), (3, 1, 0), (4, 1, 12), (6, 1.6, 0), (8, 1.6, 0), (10, 2.6, 0), (13, 1, 10), (14, 1.6, 12)),
}
GAINS = {
    "hub": dict(drums=.68, hats=1.0, bass=.66, keys=.95, lead=.58, arp=.42, pads=.75),
    "neon": dict(drums=.78, hats=.6, bass=.52, keys=.85, lead=.64, arp=.5, pads=1.0),
    "tide": dict(drums=.72, hats=.62, bass=.62, keys=.8, lead=.62, arp=.55, pads=1.1),
    "caravan": dict(drums=.6, hats=.7, bass=.62, keys=.9, lead=.62, arp=.7, pads=.6),
    "clockwork": dict(drums=.62, hats=.65, bass=.66, keys=.95, lead=.6, arp=.7, pads=.6),
    "rival": dict(drums=.72, hats=.62, bass=.62, keys=1.0, lead=.6, arp=.38, pads=.9),
}
LOW = {"hub": soft_bass, "neon": bass, "tide": reese, "caravan": soft_bass, "clockwork": bass, "rival": growl}
ARP = {"hub": (0, 2, 3, 1), "neon": (0, 1, 2, 3, 2, 1, 3, 2), "tide": (0, 2, 1, 3, 2, 3), "caravan": (0, 0, 2, 0, 1, 0, 2, 3), "clockwork": (0, 2, 1, 2, 3, 2), "rival": (0, 3, 2, 3)}


def render(style):
    song = SONGS[style]
    m.STEP = 60 / song["bpm"] / 4
    m.rng = np.random.default_rng(11)
    form = song["form"].split()
    parts = ["intro"] + form + form
    tunes = {k: tune(song[k]) for k in "abc"}
    t = {name: Track((4 + 16 * len(form)) * BAR) for name in "drums hats bass keys lead arp pads".split()}
    kick_a, kick_b, snare_at, ghost_at, open_at = DRUMS[style]
    kicks, bar, swing = [], 0, song["swing"]

    def put(track, step, sound, gain=1.0, pan=0.0):
        """Every second sixteenth comes a little late in the songs that swing."""
        whole = int(step)
        t[track].add(step + (swing if whole % 2 and whole == step else 0), sound, gain, pan)

    for name in parts:
        key = "a" if name == "intro" else name[0]
        chords = song["chords"][key].split()[:4 if name == "intro" else 8]
        first_time = name == "a"
        for i, title in enumerate(chords):
            at, last, odd = bar * BAR, i == len(chords) - 1, i % 2 == 1
            tones = chord(title); root = tones[0]
            calm, early = key == "c" and i < 6, name == "intro" and i < 2
            full = not calm and name not in ("intro", "a", "c", "c2")
            voicing = [k + 12 for k in tones]
            low = root if root < 43 else root - 12
            if style in ("hub", "tide"): low = root if root < 41 else root - 12

            # ----- Drums -----
            if not calm and not early:
                for s in kick_b if odd else kick_a:
                    if last and s >= 13: continue
                    put("drums", at + s, kick(), 1 if s % 4 == 0 else .8); kicks.append(at + s)
                for s in snare_at:
                    if style == "hub": put("drums", at + s, rim(), 1.0, .1)
                    elif style == "neon": put("drums", at + s, gate(), .85)
                    elif style == "caravan": put("drums", at + s, clap(), .8, .15)
                    else:
                        put("drums", at + s, snare(), .85)
                        if style == "rival": put("drums", at + s, gate(), .45)
                for s in ghost_at: put("drums", at + s, snare(True), .85, -.15)
            elif calm:
                put("drums", at, kick(), .7); kicks.append(at)
                if i > 1 and style != "hub": put("drums", at + 8, rim() if style in ("clockwork", "tide") else clap(), .6)
            for s, f, side in HANDS.get(style, ()):
                if (calm or early) and s % 2: continue
                put("drums", at + s, drum(f, 14 if f > 200 else 7), .5 if f > 200 else .8, side)
            if last and name != "intro" or name == "intro" and last:
                for s in range(12, 16):
                    fill = {"hub": rim(), "caravan": drum((300, 260, 200, 150)[s - 12], 8), "clockwork": tick(s % 2 == 0), "neon": gate()}.get(style, snare())
                    if style != "neon" or s % 2 == 0: put("drums", at + s, fill, .35 + .1 * (s - 12), (s - 13.5) * .2)
            if key == "c" and i in (5, 7): t["hats"].add(at, riser(16), .45)
            for s in range(16):
                if (calm or early) and s % 4: continue
                if style in ("hub", "caravan"): put("hats", at + s, shaker((.8, .5, 1, .5)[s % 4]), .95, .3)
                elif style == "clockwork":
                    if s % 3 == 0: put("hats", at + s, tick(s % 2 == 0), .7, .5 if s % 2 else -.5)
                    if s % 4 == 2 and not calm: put("hats", at + s, hat(), .6, .2)
                elif style == "tide":
                    if s % 2 == 0 or full and s in (3, 11, 15): put("hats", at + s, hat(), (.8, .5, .65, .5)[s % 4], .25)
                elif full or s % 2 == 0: put("hats", at + s, hat(), (.6, .4, .8, .4)[s % 4], .25)
            if not calm and not early:
                for s in open_at: put("hats", at + s, hat(True), .5, -.2)
            if i == 0 and key != "c" and name != "intro" and style != "hub": t["hats"].add(at, crash(), .75, -.1)

            # ----- Bass -----
            sound = LOW[style]
            if calm: put("bass", at, sound(low, 7), .8); put("bass", at + 8, sound(low + 7, 3.6), .55); put("bass", at + 12, sound(low, 3.6), .7)
            elif not early or style == "neon":
                for s, length, up in BASS[style]: put("bass", at + s, sound(low + up, length), .9 if up == 0 else .7)

            # ----- Chords -----
            if style == "hub":
                for s, length in ((0, 6), (7, 3), (10, 5)) if not calm else ((0, 14),):
                    for k, note in enumerate(voicing): put("keys", at + s + k * .04, keys(note, length), .42, (k - 1.5) * .25)
                t["pads"].add(at, pad(voicing, 16), .9 if calm else .4)
            elif style == "neon":
                t["pads"].add(at, pad(voicing, 16), 1.3 if calm else .8 if full else .6)
                if full:
                    for s in (0, 3, 6, 11): put("keys", at + s, brass(voicing[:3], 1.6), .5, -.3 if s % 2 else .3)
            elif style == "tide":
                t["pads"].add(at, pad(voicing, 16), 1.4 if calm else .9)
                for s in (3, 11) if not calm else (0,):
                    for k, note in enumerate(voicing): put("keys", at + s, keys(note + (0 if note > 52 else 12), 5), .4, (k - 1.5) * .3)
            elif style == "caravan":
                t["pads"].add(at, choir(voicing[:3], 16), .9 if calm else .5)
                for s in (0, 3, 6, 10, 12) if not calm else (0, 8):
                    for k, note in enumerate(voicing[:3]): put("keys", at + s + k * .12, string(note, .6), .5, -.35 + k * .1)
            elif style == "clockwork":
                t["pads"].add(at, choir(voicing[:3], 16), 1.1 if calm else .45)
                for s in (2, 6, 10, 14) if not calm else (4, 12):
                    for k, note in enumerate(voicing[:3]): put("keys", at + s, string(note, .8) * np.exp(-np.arange(int(1.1 * RATE)) / RATE * 9), .62, (k - 1) * .3)
            else:
                t["pads"].add(at, choir(voicing[:3], 16), 1.3 if calm else .7)
                for s, length in ((0, 2.6), (3, 1), (6, 1.6), (10, 2.6)) if not calm else ((0, 7),):
                    put("keys", at + s, brass(voicing[:3], length), .85, .25 if s % 4 else -.25)

            # ----- The small voice that never stops -----
            shape = ARP[style]
            for s in range(16):
                if style == "hub" and (s % 4 != 2 or first_time) or style in ("rival", "tide") and s % 2 and not full: continue
                note = voicing[shape[s % len(shape)]] + 12
                level = {"hub": .5, "neon": .45, "tide": .38, "caravan": .42, "clockwork": .36, "rival": .3}[style] * (1.5 if name == "intro" or calm else 1)
                if style in ("caravan", "clockwork"): voice = string(note - 12 if style == "caravan" else note, .4) if style == "caravan" else box(note)
                elif style == "tide": voice = pluck(note + 12 if note < 74 else note)
                else: voice = bell(note) if style == "hub" else pluck(note)
                put("arp", at + s, voice, level * (1 if s % 4 == 0 else .7), .55 * np.sin(s * 1.3 + i))

            # ----- The tune -----
            if name != "intro":
                for s, length, word in tunes[key][i]:
                    note = midi(word)
                    if style == "hub":
                        if name == "a": put("lead", at + s, keys(note, length + 1), 1.15)
                        else:
                            put("lead", at + s, flute(note, length), .72); put("lead", at + s, keys(note, length + 1), .6, -.25)
                        if name == "a3" and length > 2: put("lead", at + s, keys(above(note, tones), length), .5, .4)
                    elif style == "neon":
                        put("lead", at + s, lead(note, length), .95 if not calm else .5)
                        if calm: put("arp", at + s, bell(note), .8, .1)
                        if name in ("a2", "a3") and length > 1: put("lead", at + s, lead(above(note, tones), length), .34, .45)
                        if name in ("b", "a3"): put("lead", at + s, lead(note - 12, length), .42, -.4)
                    elif style == "tide":
                        put("lead", at + s, flute(note, length), .8); put("arp", at + s, bell(note), .6, -.2)
                        if full: put("lead", at + s, lead(note - 12, length), .36, .35)
                        if name in ("a4", "b2") and length > 3: put("lead", at + s, flute(above(note, tones), length), .4, -.4)
                    elif style == "caravan":
                        if name in ("a", "a3") or calm: put("arp", at + s, string(note, .3), 1.25, -.1); put("arp", at + s + .5, string(note, .3), .4, .3)
                        if name != "a": put("lead", at + s, flute(note, length), .85, .1)
                        if name in ("b", "a3"): put("lead", at + s, lead(note - 12, length), .3, -.35)
                    elif style == "clockwork":
                        put("arp", at + s, box(note), 1.05, .1)
                        if key != "a" or name != "a": put("lead", at + s, flute(note - (12 if note > 84 else 0), length), .6, -.2)
                        if name in ("b", "b2", "a3"): put("lead", at + s, lead(note - 12, length), .42, .35)
                    else:
                        put("lead", at + s, lead(note, length), .95 if not calm else .55)
                        if name != "a": put("lead", at + s, brass([note - 12], length), 1.5, -.3)
                        if name == "a3" and length > 1: put("lead", at + s, lead(above(note, tones), length), .34, .45)
            bar += 1
    return m.master(t, kicks, GAINS[style], 4, 8 * len(form))


if __name__ == "__main__":
    words = sys.argv[1:]
    target = Path(words.pop(0)) if words and words[0] not in SONGS else m.OUT
    target.mkdir(parents=True, exist_ok=True)
    for style in words or SONGS: m.save(SONGS[style]["title"], *render(style), target)
