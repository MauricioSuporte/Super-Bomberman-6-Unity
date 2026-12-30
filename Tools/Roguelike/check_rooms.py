"""Checks the rooms and the enemies of the Roguelike mode against Docs/roguelike/design.md.

    python Tools/Roguelike/check_rooms.py            every rule, for every mirror
    python Tools/Roguelike/check_rooms.py --show ID  also draws the rooms whose id contains ID

Exits with 1 when any rule is broken. Warnings do not fail.
The reading of the gimmicks follows CustomLayout.cs: a room that passes yields no StageIssue there.
"""
import argparse
import itertools
import json
import re
import sys
from collections import deque
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "Assets/Resources/Roguelike"
EDITOR = ROOT / "Assets/Resources/StageEditor"
W, H = 13, 11
AROUND = ((0, -1), (1, 0), (0, 1), (-1, 0))  # Rows grow downwards.
KINDS = ("normal", "elite", "boss", "shop", "gift")
CALM = ("shop", "gift")  # Before the rival. Nobody fights there, so only the ways count.
EFFECTS = {"Rain", "Snow", "Heat", "Darkness", "Night", "Thunder", "Wind", "Fish"}
ROLES = {"walker", "chaser", "shooter", "tank", "charger", "bomber", "trickster"}
NORMAL_INDEXES = (1, 2, 4, 5)  # Room 3 is the elite and room 6 the boss.
MAX_BLOCKS, MAX_ENEMIES, ENEMY_STEPS, DOOR_STEPS = 18, 24, 5, 5
SAME_ROOM = 4  # Fewer different cells than this, walls and mechanisms together: the same room again.
PILLARS = {(x, y) for x in range(1, W, 2) for y in range(1, H, 2)}
MOST_LOST = 4   # Pillars of the classic grid that a drawing may leave without anything solid.
MOST_CORRIDOR = 3  # Cells in a row with walls on both sides. Longer ones are the parallel corridors nobody wants.

# From StageGimmick.cs.
TURNING = ("^>v<", "wdxa", "1234", "5678", "{]}[", "ikjl", "eyey")
LARGE = set("CTOIQHVW")
SOLID = set("{]}[=MhCLqQHVWo")
BLOCKS = set("DXK")
ROOF = set("TO")
ENDS = set("ikjley")
LIMITS = {"B": 8, "E": 8, "N": 8, "G": 12, "X": 16, "K": 16, "I": 4, "L": 16, "e": 8, "y": 8, "q": 4, "Q": 3, "H": 2, "~": 26, "V": 2, "W": 2, "o": 8}
KNOWN = set("".join(TURNING)) | SOLID | BLOCKS | ROOF | set("RFsJBENGcp!f~Iz")
RAILS = set("tSUu")
LAYOUT = set(".#x+1234ehEBRD")

FIELD = re.compile(r'(\w+)=("[^"]*"|\S+)')


def turned(symbol, sideways):
    """StageGimmick.Mirrored."""
    for turns in TURNING:
        if symbol in turns:
            facing = turns.index(symbol)
            return symbol if facing % 2 == (0 if sideways else 1) else turns[(facing + 2) % 4]
    return symbol


def mirrors(room):
    for h, v in itertools.product((False, True), repeat=2):
        def flip(rows, turn):
            rows = rows[::-1] if v else rows
            rows = [r[::-1] if h else r for r in rows]
            if turn and h:
                rows = ["".join(turned(c, True) for c in r) for r in rows]
            if turn and v:
                rows = ["".join(turned(c, False) for c in r) for r in rows]
            return rows
        yield ("", "H", "V", "HV")[h + 2 * v], flip(room["map"], False), flip(room["gim"], True)


def footprint(symbol, x, y):
    if symbol in LARGE:
        cells = [(x + dx, y + dy) for dy in (-1, 0, 1) for dx in (-1, 0, 1)]
        return cells + [(x, y + 2)] if symbol == "H" else cells
    if symbol in ENDS:
        dx, dy = (1, 0) if symbol in "ije" else (0, 1)
        return [(x, y), (x + dx, y + dy), (x - dx, y - dy)]
    return [(x, y)]


def inside(cell):
    return 0 <= cell[0] < W and 0 <= cell[1] < H


class Board:
    """One mirror of a room, read the way CustomLayout reads it. The game scatters the soft blocks and keeps the ways open."""

    def __init__(self, rows, gim):
        self.rows, self.gim, self.problems = rows, gim, []
        cells = {(x, y): rows[y][x] for y in range(H) for x in range(W)}
        self.find = lambda symbols: [c for c, s in cells.items() if s in symbols]
        self.walls = set(self.find("#"))
        self.blocks = {c for c, s in cells.items() if s == "x"}
        self.solid = set(self.walls)
        self.devices = {}
        used, ends, counts = set(), {}, {}
        for (x, y) in cells:
            symbol = gim[y][x]
            if symbol == ".":
                continue
            here = f"{symbol} em ({x},{y})"
            if symbol not in KNOWN:
                self.problems.append(f"mecanismo desconhecido {here}")
                continue
            if symbol not in ROOF and (x, y) in self.walls:
                self.problems.append(f"{here} esta dentro de parede")
                continue
            cover = footprint(symbol, x, y)
            key = "ikjl" if symbol in "ikjl" else "ey"
            shares = lambda c: symbol in ENDS and c != (x, y) and ends.get(c) == key
            if not all(inside(c) and (symbol in ROOF or c not in used or shares(c)) for c in cover):
                self.problems.append(f"NoRoom: {here}")
                continue
            counts[symbol] = counts.get(symbol, 0) + 1
            if counts[symbol] > LIMITS.get(symbol, 999):
                self.problems.append(f"TooMany: {here}")
                continue
            self.devices[(x, y)] = symbol
            if symbol in ROOF:
                continue
            for c in cover:
                if c in self.walls or c in self.blocks:
                    self.problems.append(f"{here} cai sobre parede ou bloco em {c}")
                used.add(c)
                ends[c] = key if symbol in ENDS and c != (x, y) else None
                if symbol in ENDS:
                    hard = c != (x, y)
                elif symbol == "I":
                    hard = c[0] != x and c[1] != y
                elif symbol in LARGE:
                    hard = c[1] != y + 2
                else:
                    hard = symbol in SOLID
                if hard:
                    self.solid.add(c)
            if symbol in BLOCKS:
                self.blocks.add((x, y))
        for (x, y), symbol in self.devices.items():
            if symbol in "{]}[":
                dx, dy = AROUND["{]}[".index(symbol)]
                lane = [(x + dx * far, y + dy * far) for far in (1, 2)]
                if (x, y) in PILLARS or not all(inside(c) and cells[c] in "+ehR" and c not in self.solid for c in lane):
                    self.problems.append(f"ima em ({x},{y}) sem corredor livre a frente")
                far = (x + dx, y + dy)
                while inside(far) and far not in self.walls:
                    if self.devices.get(far) == "{]}["[("{]}[".index(symbol) + 2) % 4]:
                        self.problems.append(f"imas de frente um para o outro em ({x},{y}) e {far}")
                    far = (far[0] + dx, far[1] + dy)
        for portal in "BEN":
            if counts.get(portal) == 1:
                self.problems.append(f"LonePortal: {portal}")
        self.fragile = {c for c, s in self.devices.items() if s == "c"}
        self.push = {c for c, s in self.devices.items() if s == "M"}
        self.trace_fuse()

    def trace_fuse(self):
        fuse = {c for c, s in self.devices.items() if s == "~"}
        boilers = [c for c, s in self.devices.items() if s == "H"]
        if boilers and len(fuse) < 2:
            self.problems.append("BoilerNoFuse")
        if fuse and not boilers:
            self.problems.append("FuseNoBoiler")
        if not fuse or not boilers:
            return
        burned = set()

        def walk(start):
            path, heading = [start], None
            while len(path) < 26:
                here, step = path[-1], None
                is_open = lambda c: c in fuse and c not in path and c not in burned
                if heading:
                    ahead = (here[0] + heading[0], here[1] + heading[1])
                    step = ahead if is_open(ahead) else None
                else:
                    step = next((c for c in near(here) if is_open(c)), None)
                if step is None and heading:
                    step = next((c for c in near(here) if is_open(c)), None)
                if step is None:
                    break
                heading = (step[0] - here[0], step[1] - here[1])
                path.append(step)
            return path

        for bx, by in boilers:
            best, score = None, None
            for start in sorted(fuse, key=lambda c: (c[1], c[0])):
                if start in burned or not any(max(abs(x - bx), abs(y - by)) <= 1 for x, y in near(start)):
                    continue
                path = walk(start)
                value = 4 * len(path) + (2 if sum(c in fuse for c in near(start)) == 1 else 0)
                if score is None or value > score:
                    best, score = path, value
            if best is None or len(best) < 2:
                self.problems.append("caldeira sem pavio encostado")
            else:
                burned |= set(best)
        if fuse - burned:
            self.problems.append(f"FuseLoose: {sorted(fuse - burned)[0]}")

    def reach(self, starts, closed):
        steps = {s: 0 for s in starts if s not in closed}
        queue = deque(steps)
        while queue:
            here = queue.popleft()
            for c in near(here):
                if inside(c) and c not in closed and c not in steps:
                    steps[c] = steps[here] + 1
                    queue.append(c)
        return steps

    def exposed(self, a, b):
        """CustomLayout.Exposed: would the largest blast from a reach b?"""
        if a[0] != b[0] and a[1] != b[1]:
            return False
        dx, dy = (b[0] > a[0]) - (b[0] < a[0]), (b[1] > a[1]) - (b[1] < a[1])
        x, y = a[0] + dx, a[1] + dy
        while (x, y) != b:
            if (x, y) in self.solid and self.devices.get((x, y)) != "=":
                return False
            x, y = x + dx, y + dy
        return True

    def shelter(self, cell, closed):
        """Steps from a bomb to the closest cell that its blast cannot reach."""
        return min((n for c, n in self.reach([cell], closed).items() if c != cell and not self.exposed(cell, c)), default=None)

    def check(self, room):
        bad = self.problems
        starts = [c for n in "1234" for c in self.find(n)]
        enemies, heavy = self.find("ehEB"), self.find("hEB")
        doors, rewards = self.find("D"), self.find("R")
        closed = self.solid | self.blocks
        goals = {c: s for s, group in (("inimigo", enemies), ("porta", doors), ("recompensa", rewards)) for c in group}
        special = {c: "inicio" for c in starts} | goals

        for cell, label in special.items():
            if cell in self.solid:
                bad.append(f"{label} {cell} dentro de peca solida")
            if self.devices.get(cell):
                bad.append(f"{label} {cell} em cima de um mecanismo")
        # 1. Everything can be reached. Broken ice counts as a hole.
        firm = self.reach(starts[:1], closed | self.fragile)
        for cell, label in special.items():
            if cell not in firm:
                bad.append(f"{label} {cell} inalcancavel sem quebrar bloco ou pisar em gelo fragil")
        for c in ((x, y) for y in range(H) for x in range(W)):
            if c not in closed and c not in self.reach(starts[:1], self.solid):
                bad.append(f"casa isolada {c}")
                break
        # A stone that fire moves may not lock anything away.
        for stone in self.push:
            still = closed - {stone}
            seen, queue = {stone}, [stone]
            while queue:
                x, y = queue.pop()
                for dx, dy in AROUND:
                    to = (x + dx, y + dy)
                    if inside(to) and to not in still and to not in seen and to not in self.devices and (x - dx, y - dy) not in still and inside((x - dx, y - dy)):
                        seen.add(to)
                        queue.append(to)
            for place in seen:
                steps = self.reach(starts[:1] if starts[0] != place else starts[1:2], still | {place} | self.fragile)
                lost = [c for c in goals if c != place and c not in steps]
                if lost:
                    bad.append(f"pedra {stone} empurrada para {place} fecha o caminho de {lost[0]}")
                    break
        # 2. Every start survives its own bomb, and so does whoever plants one anywhere.
        for s in starts:
            n = self.shelter(s, closed)
            if n is None or n > 4:
                bad.append(f"inicio {s} sem fuga da propria bomba")
        for cell in firm:
            n = self.shelter(cell, closed)
            if n is None or n > 6:
                bad.append(f"bomba em {cell} nao deixa fuga")
                break
        # 3. Enemies far from the starts, starts together. Blocks may be gone, so they do not count as distance.
        for s in starts:
            steps = self.reach([s], self.solid)
            for e in enemies:
                if steps.get(e, 0) < ENEMY_STEPS:
                    bad.append(f"inimigo {e} a {steps.get(e)} passos do inicio {s}")
            for d in doors:
                if steps.get(d, 0) < DOOR_STEPS:
                    bad.append(f"porta {d} a {steps.get(d)} passos do inicio {s}")
            together = self.reach([s], closed)
            if any(together.get(o, 99) > 4 for o in starts):
                bad.append(f"inicio {s} longe dos outros")
        # 4. Room for three pedestals, doors apart.
        for x, y in rewards:
            for side in ((x - 1, y), (x + 1, y)):
                if not inside(side) or side in closed or side in special or side in self.devices:
                    bad.append(f"pedestal {side} ocupado")
            for side in ((x - 2, y), (x + 2, y)):
                if side in self.devices and self.devices[side] not in ROOF:
                    bad.append(f"pedestal {side} em cima de um mecanismo")
        for a, b in itertools.combinations(doors, 2):
            if abs(a[0] - b[0]) + abs(a[1] - b[1]) < 3:
                bad.append(f"portas {a} e {b} coladas")
        # 5. Blocks.
        if len(self.blocks) > MAX_BLOCKS:
            bad.append(f"{len(self.blocks)} blocos")
        if room["kind"] in CALM:
            if self.blocks or self.devices:
                bad.append("sala calma com bloco ou mecanismo")
            self.loops = 99
            return bad
        # 6. The classic grid carries every room.
        lost = [c for c in PILLARS if c not in self.solid]
        if len(lost) > MOST_LOST:
            bad.append(f"faltam {len(lost)} pilares da grade")
        for along, side in (((1, 0), (0, 1)), ((0, 1), (1, 0))):
            for cell in ((x, y) for y in range(H) for x in range(W)):
                size = 0
                while inside(cell) and cell not in self.solid and all(not inside(n) or n in self.solid for n in ((cell[0] + side[0], cell[1] + side[1]), (cell[0] - side[0], cell[1] - side[1]))):
                    size += 1
                    cell = (cell[0] + along[0], cell[1] + along[1])
                if size > MOST_CORRIDOR:
                    bad.append(f"corredor de {size} casas sem saida lateral terminando em {cell}")
        # 7. Dead ends.
        free = set(self.reach(starts[:1], closed))
        for cell in sorted(free):
            if sum(c in free for c in near(cell)) != 1:
                continue
            path = [cell]
            while True:
                ways = [c for c in near(path[-1]) if c in free and c not in path]
                if len(ways) != 1:
                    break
                path.append(ways[0])
            length = len(path) - 1
            if length > 2 and "armadilha" not in room["note"].lower():
                bad.append(f"beco de {length} casas em {cell}")
        # What the roof hides must be light.
        for (x, y), s in self.devices.items():
            if s in "TOI":
                hidden = [c for c in heavy + starts + doors + rewards if abs(c[0] - x) <= 1 and abs(c[1] - y) <= 1]
                if hidden:
                    bad.append(f"{s} em ({x},{y}) esconde {hidden[0]}")
        self.loops = self.count_loops(free)
        return bad

    @staticmethod
    def count_loops(free):
        """Independent ways around, after ignoring open 2x2 floor."""
        edges = sum((c[0] + 1, c[1]) in free for c in free) + sum((c[0], c[1] + 1) in free for c in free)
        squares = sum({(x + 1, y), (x, y + 1), (x + 1, y + 1)} <= free for x, y in free)
        return edges - squares - len(free) + 1


def near(cell):
    return [(cell[0] + dx, cell[1] + dy) for dx, dy in AROUND]


def parse(path, errors):
    rooms, room, layer = [], None, None
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        line = line.rstrip()
        if line.startswith("@"):
            fields = {k: v.strip('"') for k, v in FIELD.findall(line)}
            room = {"id": "?", "note": "", "effects": "", **fields, "map": [], "gim": [], "line": number}
            rooms.append(room)
            layer = "map"
        elif not line or line.startswith("//"):
            continue
        elif room is None:
            errors.append(f"linha {number}: texto antes da primeira sala")
        elif line == "~":
            layer = "gim"
        else:
            if len(line) != W:
                errors.append(f"{room['id']} linha {number}: {len(line)} caracteres em vez de {W}")
            room[layer].append(line.ljust(W, ".")[:W])
    return rooms


def header(room):
    bad = []
    try:
        room["worlds"] = [int(w) for w in room["worlds"].split(",")]
        room["min"], room["max"], room["size"] = int(room["min"]), int(room["max"]), int(room["size"])
    except (KeyError, ValueError) as error:
        return [f"cabecalho invalido: {error!r}"]
    if room["kind"] not in KINDS:
        bad.append("kind desconhecido")
    if not set(room["worlds"]) <= {1, 2, 3}:
        bad.append("worlds fora de 1..3")
    if not 1 <= room["min"] <= room["max"] <= 6:
        bad.append("min/max fora de 1..6")
    if len(room["note"]) < 20:
        bad.append("falta a nota de intencao")
    unknown = set(filter(None, room["effects"].split("+"))) - EFFECTS
    if unknown:
        bad.append(f"efeito desconhecido {sorted(unknown)}")
    if len(room["map"]) != H:
        bad.append(f"{len(room['map'])} linhas de sala")
    if not room["gim"]:
        room["gim"] = ["." * W] * H
    if len(room["gim"]) != H:
        bad.append(f"{len(room['gim'])} linhas de mecanismos")
    if bad:
        return bad
    text = "".join(room["map"])
    gimmicks = set("".join(room["gim"]))
    if set(text) - LAYOUT:
        bad.append(f"simbolos {sorted(set(text) - LAYOUT)}")
    if gimmicks & RAILS:
        bad.append("trilhos nao sao usados neste modo")
    count = {s: text.count(s) for s in LAYOUT}
    for symbol, amount in {"1": 1, "2": 1, "3": 1, "4": 1, "R": 1, "D": 3,
                           "E": room["kind"] == "elite", "B": room["kind"] == "boss"}.items():
        if count[symbol] != amount:
            bad.append(f"{count[symbol]} '{symbol}' em vez de {int(amount)}")
    seats = sum(count[s] for s in "ehEB")
    if not room["size"] <= seats <= MAX_ENEMIES:
        bad.append(f"size={room['size']} mas ha {seats} posicoes de inimigo")
    if count["x"] + sum("".join(room["gim"]).count(s) for s in BLOCKS) > MAX_BLOCKS:
        bad.append("mais de 18 blocos desenhados")
    if "L" in gimmicks and "Night" not in room["effects"]:
        bad.append("tocha sem Night")
    index = {"elite": (3, 3), "boss": (6, 6)}.get(room["kind"])
    if index and (room["min"], room["max"]) != index:
        bad.append(f"{room['kind']} so aparece na sala {index[0]}")
    return bad


def picture(rows, gim):
    """What a player recognizes a room by: its walls and its mechanisms."""
    return {(x, y, "#" if rows[y][x] == "#" else gim[y][x]) for y in range(H) for x in range(W) if rows[y][x] == "#" or gim[y][x] != "."}


def guid(path):
    return re.search(r"guid: (\w+)", Path(str(path) + ".meta").read_text(encoding="utf-8"))[1]


def always_wet(ids):
    """Enemies whose prefab paints them half under water, even on dry ground."""
    water = guid(ROOT / "Assets/Scripts/PlayerMovimentation/PlayerWaterSubmersionEffect.cs")
    prefabs = {guid(p): p for p in (ROOT / "Assets/Prefabs/Enemies").glob("*.prefab")}
    wet = {"Frog"}  # Its controller adds the effect by itself.
    for foe in ids:
        prefab = prefabs.get(re.search(r"prefab: .*guid: (\w+)", (EDITOR / "Enemies" / f"{foe}.asset").read_text(encoding="utf-8"))[1])
        if prefab and water in prefab.read_text(encoding="utf-8"):
            wet.add(foe)
    return wet


def check_enemies(path, errors, warnings):
    data = json.loads(path.read_text(encoding="utf-8"))
    foes = {p.stem for p in (EDITOR / "Enemies").glob("*.asset")}
    themes = {p.stem.removeprefix("Theme ") for p in (EDITOR / "Themes").glob("*.asset")}
    seen = set()
    for look in data["looks"]:
        for theme in look["themes"] + look.get("walls", []):
            if theme and theme not in themes:
                errors.append(f"tema {theme} nao existe")
        if not 2 <= len(look["themes"]) <= 4:
            errors.append(f"mundo {look['world']} com {len(look['themes'])} temas")
        if len(look.get("walls", look["themes"])) != len(look["themes"]):
            errors.append(f"mundo {look['world']}: walls precisa de um valor por tema")
    if sorted(look["world"] for look in data["looks"]) != [1, 2, 3]:
        errors.append("looks precisa de uma entrada por mundo")
    for foe in data["enemies"] + data["elites"]:
        elite = "world" in foe
        if foe["id"] not in foes or foe["id"].startswith("Boss "):
            errors.append(f"inimigo {foe['id']} nao existe")
        if (elite, foe["id"]) in seen:
            errors.append(f"inimigo {foe['id']} repetido")
        seen.add((elite, foe["id"]))
        if foe["hp"] <= 0 or foe["armor"] < 0:
            errors.append(f"{foe['id']}: hp ou armor fora da escala")
        if elite:
            continue
        if foe["role"] not in ROLES:
            errors.append(f"{foe['id']}: papel {foe['role']}")
        if not (1 <= foe["cost"] <= 5 and 1 <= foe["min"] <= 6) or not set(foe["worlds"]) <= {1, 2, 3} or not foe["worlds"]:
            errors.append(f"{foe['id']}: cost, min ou worlds fora do contrato")
    chosen = {f["id"] for f in data["enemies"] + data["elites"]} & foes
    for foe in sorted(always_wet(chosen) & chosen):
        errors.append(f"inimigo {foe} so faz sentido na agua")
    for world in (1, 2, 3):
        here = [f for f in data["enemies"] if world in f["worlds"]]
        first = [f for f in here if f["min"] == 1]
        elites = [f for f in data["elites"] if f["world"] == world]
        print(f"  mundo {world}: {len(here)} inimigos ({len(first)} desde a sala 1), {len(elites)} elites, "
              f"papeis {', '.join(sorted({f['role'] for f in here}))}")
        if not 8 <= len(here) <= 16:
            warnings.append(f"mundo {world} com {len(here)} inimigos")
        if len(first) < 3:
            errors.append(f"mundo {world} com poucos inimigos para a sala 1")
        if not 2 <= len(elites) <= 4:
            errors.append(f"mundo {world} com {len(elites)} elites")


def show(room):
    print(f"\n{room['id']}  {room['kind']}  mundos {room['worlds']}  salas {room['min']}-{room['max']}  "
          f"{room['size']} inimigos  {room['effects']}\n  {room['note']}")
    print("  " + "sala".ljust(W + 3) + "mecanismos".ljust(W + 3) + "juntos")
    for a, b in zip(room["map"], room["gim"]):
        print("  " + a + "   " + b + "   " + "".join(g if g != "." else c for c, g in zip(a, b)))


def main():
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    args.add_argument("--show", metavar="ID")
    args.add_argument("--rooms", type=Path, default=DATA / "rooms.txt")
    args.add_argument("--enemies", type=Path, default=DATA / "enemies.json")
    args = args.parse_args()
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    errors, warnings, boards = [], [], 0
    rooms = parse(args.rooms, errors)
    ids = [room["id"] for room in rooms]
    errors += [f"id repetido {i}" for i in sorted(set(ids)) if ids.count(i) > 1]
    good = []
    for room in rooms:
        bad = header(room)
        if bad:
            errors += [f"{room['id']}: {b}" for b in bad]
            continue
        good.append(room)
        found, loops = {}, 99
        for mirror, rows, gim in mirrors(room):
            board = Board(rows, gim)
            boards += 1
            for problem in board.check(room):
                # The same fault in every mirror is told once.
                found.setdefault(re.sub(r"\(\d+, ?\d+\)|\d+", "", problem), (problem, mirror or "-"))
            loops = min(loops, board.loops)
        errors += [f"{room['id']}: {p} [espelho {m}]" for p, m in found.values()]
        if loops < 3:
            warnings.append(f"{room['id']}: so {loops} rotas em laco")

    shapes = [(room, list(mirrors(room))) for room in good]
    for (a, am), (b, bm) in itertools.combinations(shapes, 2):
        base = picture(am[0][1], am[0][2])
        gap = min(len(base ^ picture(rows, gim)) for _, rows, gim in bm)
        if gap < SAME_ROOM:
            errors.append(f"{a['id']} e {b['id']} sao quase a mesma sala ({gap} casas de diferenca)")

    print(f"{len(rooms)} salas, {boards} espelhos verificados")
    for world in (1, 2, 3):
        here = [r for r in good if world in r["worlds"]]
        normal = [r for r in here if r["kind"] == "normal"]
        table = {i: sum(r["min"] <= i <= r["max"] for r in normal) for i in NORMAL_INDEXES}
        elite, boss = (sum(r["kind"] == k for r in here) for k in ("elite", "boss"))
        print(f"  mundo {world}: {len(normal)} normais, {elite} elite, {boss} chefe; opcoes por sala {table}")
        calm = {k: sum(r["kind"] == k for r in here) for k in CALM}
        if min(calm.values()) < 1:
            errors.append(f"mundo {world} sem sala calma: {calm}")
        if min(table.values()) < 3 or elite < 2 or boss < 1:
            errors.append(f"mundo {world} tem poucas salas para uma run variada")
    if args.enemies.exists():
        check_enemies(args.enemies, errors, warnings)
    else:
        errors.append(f"falta {args.enemies}")
    if args.show:
        chosen = [r for r in good if args.show in r["id"]]
        for room in chosen:
            show(room)
        if not chosen:
            print(f"nenhuma sala valida com '{args.show}'")
    for text in warnings:
        print("aviso:", text)
    for text in errors:
        print("ERRO:", text)
    print("OK" if not errors else f"{len(errors)} erros")
    return bool(errors)


if __name__ == "__main__":
    sys.exit(main())
