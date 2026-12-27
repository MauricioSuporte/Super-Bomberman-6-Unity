"""Writes the songs of the three worlds and of the rivals. Same instruments as make_song.py, other keys, tempos and grooves.
python make_stage_songs.py [folder] [forest|fire|ice|boss]..."""
import sys
from pathlib import Path
import numpy as np
import make_song as m
from make_song import BAR, RATE, Track, band, bass, bell, clap, crash, env, hat, hz, kick, lead, midi, pad, pluck, riser, saw, snare, stab

QUALITY = {"": (0, 4, 7, 12), "m": (0, 3, 7, 12), "7": (0, 4, 7, 10), "m7": (0, 3, 7, 10), "M": (0, 4, 7, 11)}


def chord(name):
    size = 2 if name[1:2] == "#" else 1
    root = 36 + m.NAMES[name[:size]]
    return [root + k for k in QUALITY[name[size:]]]


def tune(text):
    """Bars split by |, notes as name:steps, - for silence. Every bar must hold sixteen steps."""
    bars = []
    for bar in text.split("|"):
        at, notes = 0, []
        for word in bar.split():
            name, length = word.split(":"); length = int(length)
            if name != "-": notes.append((at, length, name))
            at += length
        if at != BAR: raise SystemExit(f"{at} steps in: {bar}")
        bars.append(notes)
    return bars


# ----- More instruments -----

def flute(note, steps):
    f, n = hz(note), int(steps * m.STEP * RATE * .92)
    e = env(n, .02, .3, .75, .08)
    t = np.arange(len(e)) / RATE
    p = np.cumsum(f * (1 + .007 * np.sin(2 * np.pi * 5.3 * t) * np.clip((t - .15) * 5, 0, 1))) / RATE
    x = np.sin(2 * np.pi * p) + .35 * np.sin(4 * np.pi * p) + .14 * np.sin(6 * np.pi * p)
    breath = band(m.rng.normal(0, 1, len(e)), "bandpass", (f, min(9000, f * 4))) * (.05 + .3 * np.exp(-t * 40))
    return (x + breath) * e * .42


def wood(note):
    f = hz(note)
    t = np.arange(int(.5 * RATE)) / RATE
    x = np.sin(2 * np.pi * f * t) * np.exp(-t * 9) + .35 * np.sin(2 * np.pi * f * 3.93 * t) * np.exp(-t * 30) + .12 * np.sin(2 * np.pi * f * 9.2 * t) * np.exp(-t * 70)
    return x * np.minimum(1, t * 1500) * .6


def drum(f, long=9):
    t = np.arange(int(.35 * RATE)) / RATE
    return (np.sin(2 * np.pi * (f * t + .5 * (1 - np.exp(-t * 45)))) + m.rng.normal(0, .3, len(t)) * np.exp(-t * 220)) * np.exp(-t * long) * .6


def shaker(loud=1.0):
    t = np.arange(int(.07 * RATE)) / RATE
    return band(m.rng.normal(0, 1, len(t)), "highpass", 6000) * np.minimum(1, t * 90) * np.exp(-t * 55) * .3 * loud


def guitar(note, steps, muted=False):
    n = int(steps * m.STEP * RATE * .9)
    e = env(n, .002, .05 if muted else .5, 0 if muted else .7, .03)
    f = hz(note)
    x = sum(saw(f * k, len(e), d, 0, p) * g for k, d, p, g in ((1, -5, .1, 1), (1, 6, .4, 1), (1.4983, 3, .7, .8), (2, -3, .2, .5)))
    x = np.tanh(band(x, "highpass", 90) * 2.6)
    return band(band(x, "lowpass", 1500 if muted else 3600), "highpass", 95) * e * .3


def growl(note, steps):
    f, n = hz(note), int(steps * m.STEP * RATE * .85)
    e = env(n, .002, .1, .6, .02)
    t = np.arange(len(e)) / RATE
    x = np.sin(2 * np.pi * f * t) + band(np.tanh(3 * saw(f, len(e), 5)), "lowpass", 500 + 900 * 1) * .6
    return np.tanh(x * 1.5) * e * .62


def choir(notes, steps):
    n = int(steps * m.STEP * RATE)
    e = env(n, .07, 1, .9, .25)
    x = sum(saw(hz(k), len(e), d, .004, p) for k in notes for d, p in ((-14, .2), (3, .5), (15, .8)))
    return (band(x, "bandpass", (500, 1000)) + .7 * band(x, "bandpass", (1000, 1500)) + .25 * band(x, "bandpass", (2400, 3200))) * e * .085


# ----- The scores -----

SONGS = {
    # An adventure among the trees: a flute, wood and hand drums.
    "forest": dict(title="Roguelike World 1", bpm=126, chords=dict(
        a="Em C G D Em C Am B7", b="C D Bm Em C D G B7", c="Am Bm C D Am Bm C B7"),
        a="""E5:3 G5:3 A5:2 B5:4 A5:2 G5:2 | E5:3 G5:3 E5:2 C5:4 D5:2 E5:2 | D5:3 G5:3 B5:2 D6:4 B5:2 A5:2 | A5:6 F#5:2 D5:6 -:2 |
             E5:3 G5:3 A5:2 B5:4 A5:2 G5:2 | E5:3 G5:3 A5:2 C6:4 B5:2 G5:2 | A5:3 C6:3 B5:2 A5:3 G5:3 E5:2 | F#5:6 D#5:2 B4:4 D#5:2 F#5:2""",
        b="""G5:6 E5:2 G5:4 C6:4 | A5:6 F#5:2 A5:4 D6:4 | B5:4 A5:2 F#5:2 D5:4 F#5:4 | G5:6 F#5:2 E5:8 |
             E5:2 G5:2 C6:4 B5:2 G5:6 | F#5:2 A5:2 D6:4 C6:2 A5:6 | B5:3 A5:3 G5:2 D5:4 G5:4 | F#5:4 A5:4 B5:4 D#6:4""",
        c="""C6:8 B5:4 A5:4 | B5:12 F#5:4 | G5:8 E5:4 G5:4 | A5:16 | C6:8 E6:4 C6:4 | D6:8 B5:8 | C6:4 B5:4 G5:4 E5:4 | F#5:8 D#5:8"""),
    # A run over hot iron: broken drums, a growling bass, a short riff that bites.
    "fire": dict(title="Roguelike World 2", bpm=144, chords=dict(
        a="Dm Dm A# C Dm Dm Gm A7", b="Gm C F A# Gm A7 Dm A7", c="Dm A# Gm A7 Dm A# Gm A7"),
        a="""D5:2 D5:1 F5:1 D5:2 A5:2 G#5:1 G5:1 F5:2 D5:2 C5:2 | D5:2 D5:1 F5:1 D5:2 A5:2 C6:2 A5:2 G5:2 F5:2 | A#5:3 A5:3 F5:2 D5:4 F5:2 A5:2 | G5:3 E5:3 C5:2 E5:4 G5:4 |
             D5:2 D5:1 F5:1 D5:2 A5:2 G#5:1 G5:1 F5:2 D5:2 C5:2 | D5:2 D5:1 F5:1 D5:2 A5:2 D6:3 C6:3 A5:2 | A#5:2 A5:2 G5:2 A#5:2 D6:4 A#5:4 | C#6:3 A#5:3 A5:2 G5:2 E5:2 C#5:4""",
        b="""D6:6 A#5:2 G5:4 A#5:4 | C6:6 G5:2 E5:4 G5:4 | A5:6 C6:2 F5:8 | D5:4 F5:4 A#5:4 A5:4 |
             G5:2 A#5:2 D6:4 C6:2 A#5:6 | A5:4 C#6:4 E6:4 C#6:4 | D6:10 C6:2 A5:4 | A5:3 A#5:3 A5:2 G5:4 E5:4""",
        c="""D5:8 A4:8 | A#4:8 F5:8 | G5:8 D5:8 | E5:16 | D5:4 F5:4 A5:8 | A#5:8 F5:8 | G5:4 A#5:4 D6:8 | C#6:16"""),
    # Glass under the feet: bells, a wide beat and a tune that slides.
    "ice": dict(title="Roguelike World 3", bpm=132, chords=dict(
        a="F#m D A E F#m D Bm C#7", b="D E C#m F#m D E A C#7", c="Bm D A E Bm D C#m C#7"),
        a="""C#6:3 A5:3 F#5:2 A5:4 B5:2 C#6:2 | D6:3 C#6:3 A5:2 F#5:8 | E6:3 C#6:3 A5:2 C#6:4 B5:2 A5:2 | B5:6 G#5:2 E5:8 |
             C#6:3 A5:3 F#5:2 A5:4 B5:2 C#6:2 | D6:3 C#6:3 D6:2 F#6:4 E6:2 D6:2 | D6:3 B5:3 F#5:2 B5:4 C#6:2 D6:2 | C#6:6 G#5:2 F5:4 G#5:4""",
        b="""F#5:2 A5:2 D6:6 C#6:2 A5:4 | G#5:2 B5:2 E6:6 D6:2 B5:4 | C#6:4 E6:4 G#5:4 C#6:4 | A5:10 G#5:2 F#5:4 |
             F#5:2 A5:2 D6:6 E6:2 F#6:4 | E6:6 D6:2 B5:4 G#5:4 | C#6:6 B5:2 A5:4 E5:4 | F5:4 G#5:4 B5:4 C#6:4""",
        c="""D6:8 B5:4 F#5:4 | A5:8 F#5:8 | C#6:8 A5:4 E5:4 | B5:16 | D6:8 F#6:8 | A5:8 D6:8 | E6:8 C#6:8 | B5:8 F5:8"""),
    # Somebody who also knows how to place a bomb: gallop, guitars and a choir.
    "boss": dict(title="Roguelike Boss", bpm=164, chords=dict(
        a="Cm Cm G# G Cm Cm Fm G7", b="G# A# Gm Cm Fm G7 Cm G7", c="Cm C# Cm C# Fm Gm G# G7"),
        a="""C5:1 C5:1 D#5:2 C5:2 G5:2 F#5:2 F5:2 D#5:2 D5:2 | C5:1 C5:1 D#5:2 C5:2 C6:4 A#5:2 G5:4 | G#5:3 G5:3 D#5:2 C5:4 D#5:2 G#5:2 | B5:3 G5:3 D5:2 G5:4 B5:4 |
             C5:1 C5:1 D#5:2 C5:2 G5:2 F#5:2 F5:2 D#5:2 D5:2 | C5:1 C5:1 D#5:2 C5:2 D#6:4 D6:2 C6:4 | C6:3 G#5:3 F5:2 G#5:4 C6:4 | B5:2 C6:2 D6:2 D#6:2 D6:2 B5:2 G5:2 D5:2""",
        b="""C6:6 D#6:2 C6:4 G#5:4 | D6:6 F6:2 D6:4 A#5:4 | A#5:4 D6:4 G5:8 | D#6:6 D6:2 C6:8 |
             C6:2 G#5:2 F5:4 C6:2 D#6:2 F6:4 | D6:6 B5:2 G5:4 D6:4 | D#6:3 D6:3 C6:2 G5:4 C6:4 | B5:4 D6:4 F6:4 D6:4""",
        c="""G4:4 C5:4 D#5:8 | F5:8 C#5:8 | G5:4 D#5:4 C5:8 | F5:8 G#5:8 | C6:8 G#5:4 F5:4 | A#5:8 D6:8 | C6:8 D#6:8 | D6:16"""),
}

DRUMS = {  # Kick, snare, ghost, open hat and small percussion, by step.
    "forest": ((0, 6, 8, 14), (4, 12), (15,), (2, 10), ((2, 220), (3, 220), (6, 165), (7, 220), (10, 165), (11, 220), (13, 220), (14, 130))),
    "fire": ((0, 2, 10, 11), (4, 12), (7, 9, 15), (6, 14), ((3, 110), (13, 140))),
    "ice": ((0, 3, 8, 11), (4, 12), (10,), (2, 6, 10, 14), ()),
    "boss": ((0, 3, 4, 8, 11, 14), (4, 12), (7, 15), (2, 6, 10, 14), ()),
}
BASS = {  # Step, length, and semitones above the root.
    "forest": ((0, 2.6, 0), (3, 2.6, 0), (6, 1.6, 7), (8, 2, 12), (11, 1, 7), (12, 1.8, 0), (14, 1.6, 7)),
    "fire": ((0, 1, 0), (1, 1, 0), (2, 1.6, 12), (4, 1, 0), (5, 1, 0), (6, 1.6, 10), (8, 1, 0), (9, 1, 0), (10, 1.6, 12), (12, 1, 0), (13, 1, 0), (14, 1, 7), (15, 1, 10)),
    "ice": ((0, 2.6, 0), (3, 1.6, 0), (6, 1.6, 12), (8, 2.6, 0), (11, 1.6, 7), (14, 1.6, 12)),
    "boss": ((0, 1.6, 0), (2, 1, 0), (3, 1, 0), (4, 1.6, 0), (6, 1, 0), (7, 1, 0), (8, 1.6, 0), (10, 1, 0), (11, 1, 12), (12, 1.6, 0), (14, 1, 7), (15, 1, 10)),
}
GAINS = {
    "forest": dict(drums=.72, hats=.7, bass=.62, keys=1.1, lead=.56, arp=.6, pads=.85),
    "fire": dict(drums=.85, hats=.75, bass=.6, keys=.9, lead=.62, arp=.45, pads=.8),
    "ice": dict(drums=.76, hats=.65, bass=.62, keys=1.1, lead=.62, arp=.68, pads=1.1),
    "boss": dict(drums=.62, hats=.65, bass=.68, keys=1.0, lead=.62, arp=.4, pads=1.0),
}


def above(note, tones):
    """The closest tone of the chord at least a third above."""
    return min(k + 12 * o for k in tones for o in range(8) if k + 12 * o >= note + 3)


def render(style):
    song = SONGS[style]
    m.STEP = 60 / song["bpm"] / 4
    m.rng = np.random.default_rng(6)
    parts = [("intro", "a"), ("a", "a"), ("a2", "a"), ("b", "b"), ("c", "c"), ("a3", "a")]
    parts += parts[1:]
    tunes = {k: tune(song[k]) for k in "abc"}
    t = {name: Track((4 + 80) * BAR) for name in "drums hats bass keys lead arp pads".split()}
    kick_at, snare_at, ghost_at, open_at, hand = DRUMS[style]
    low_end = growl if style in ("fire", "boss") else bass
    kicks, bar = [], 0
    for name, key in parts:
        chords = song["chords"][key].split()[:4 if name == "intro" else 8]
        for i, title in enumerate(chords):
            at, last = bar * BAR, i == len(chords) - 1
            tones = chord(title); root = tones[0]
            calm, full, early = name == "c" and i < 6, name in ("a2", "b", "a3"), name == "intro" and i < 2
            voicing = [k + 12 for k in tones]
            # Drums
            if not calm and not early:
                for s in kick_at:
                    if last and s >= 12: continue
                    t["drums"].add(at + s, kick(), 1 if s % 4 == 0 else .8); kicks.append(at + s)
                if style == "boss" and full and i % 4 == 3:
                    for s in range(8, 12): t["drums"].add(at + s, kick(), .6)
                for s in snare_at: t["drums"].add(at + s, snare(), .8); t["drums"].add(at + s, clap(), .6, .1)
                for s in ghost_at: t["drums"].add(at + s, snare(True), .8, -.15)
            elif calm:
                t["drums"].add(at, kick(), .75); kicks.append(at)
                if i > 1: t["drums"].add(at + 8, clap(), .5)
            for s, f in hand:
                if calm and s % 2: continue
                t["drums"].add(at + s, drum(f), .5, .5 if f > 200 else -.4)
            if last:
                for s in range(10, 16): t["drums"].add(at + s, drum((300, 260, 220, 180, 150, 120)[s - 10], 7) if style in ("forest", "boss") else snare(), .35 + .07 * (s - 10), (s - 13) * .15)
            if name == "c" and i in (5, 7): t["hats"].add(at, riser(16), .5)
            for s in range(16):
                if (calm or early) and s % 4: continue
                if style in ("forest", "ice"): t["hats"].add(at + s + (.16 if s % 2 else 0), shaker((1, .5, .75, .5)[s % 4]), .9, .3)
                elif full or s % 2 == 0: t["hats"].add(at + s, hat(), (.85, .4, .6, .4)[s % 4], .25)
            if not calm and not early:
                for s in open_at: t["hats"].add(at + s, hat(True), .5, -.2)
            if i == 0 and name not in ("c", "intro"): t["hats"].add(at, crash(), .85, -.1)
            # Bass
            low = root if root < 44 else root - 12
            if calm: t["bass"].add(at, low_end(low, 7), .8); t["bass"].add(at + 8, low_end(low + 7, 4), .6); t["bass"].add(at + 12, low_end(low, 4), .7)
            else:
                for s, length, up in BASS[style]: t["bass"].add(at + s, low_end(low + up, length), .9 if up == 0 else .72)
            # Chords
            wide = choir if style in ("ice", "boss") else pad
            t["pads"].add(at, wide(voicing[:3] if style == "boss" else voicing, 16), 1.4 if calm else .75 if full else .5)
            if style == "forest" and not calm:
                for s in (3, 6, 11, 14): t["keys"].add(at + s, stab(voicing, 1), .75, .25 if s % 2 else -.25)
            elif style == "ice" and not calm:
                for s in (0, 6, 12) if full else (6, 14): t["keys"].add(at + s, stab([k + 12 for k in voicing], 2.4), .55, .3 if s % 4 else -.3)
            elif style in ("fire", "boss") and not (calm and i < 4):
                strong = (0, 6, 8, 14) if style == "fire" else (0, 8)
                for s in range(16):
                    if s in strong: t["keys"].add(at + s, guitar(root if root >= 40 else root + 12, 1.8), .8, -.35)
                    elif full and s % 4 != 1: t["keys"].add(at + s, guitar(root if root >= 40 else root + 12, 1, True), .7, .35)
            # The small voice that never stops
            shape = {"forest": (0, 2, 1, 3, 2, 1, 3, 2), "fire": (0, 0, 2, 0, 3, 0, 2, 1), "ice": (0, 1, 2, 3, 2, 3, 1, 2), "boss": (0, 2, 3, 2, 1, 2, 3, 1)}[style]
            for s in range(16):
                if style == "fire" and s % 2 and not full: continue
                note = voicing[shape[s % 8]] + 12
                sound = wood(note) if style == "forest" else pluck(note + (12 if style == "ice" else 0))
                level = .55 if name in ("intro", "c") else .3 if style in ("forest", "ice") else .22
                t["arp"].add(at + s, sound, level * (1 if s % 4 == 0 else .7), .55 * np.sin(s * 1.3))
            # The tune
            if name != "intro":
                for s, length, word in tunes[key][i]:
                    note = midi(word)
                    if name == "c":
                        t["arp"].add(at + s, bell(note), .9, .1); t["lead"].add(at + s, (flute if style in ("forest", "ice") else lead)(note - (0 if style == "forest" else 12), length), .5, -.2)
                        continue
                    if style == "forest":
                        t["lead"].add(at + s, flute(note, length)); t["arp"].add(at + s, wood(note), .75, .15)
                        if full: t["lead"].add(at + s, lead(note - 12, length), .3, -.35)
                    elif style == "ice":
                        t["arp"].add(at + s, bell(note), .8, -.1); t["lead"].add(at + s, lead(note, length), .7)
                    else: t["lead"].add(at + s, lead(note, length), 1.0)
                    if name in ("a2", "a3") and length > 1: t["lead"].add(at + s, (flute if style == "forest" else lead)(above(note, tones), length), .36, .45)
                    if name == "a3" and style != "forest": t["lead"].add(at + s, lead(note - 12, length), .42, -.45)
                    if name == "b" and style in ("fire", "boss"): t["lead"].add(at + s, lead(note - 12, length), .45, .3)
            bar += 1
    return m.master(t, kicks, GAINS[style], 4, 40)


if __name__ == "__main__":
    words = sys.argv[1:]
    target = Path(words.pop(0)) if words and words[0] not in SONGS else m.OUT
    for style in words or SONGS: m.save(SONGS[style]["title"], *render(style), target)
