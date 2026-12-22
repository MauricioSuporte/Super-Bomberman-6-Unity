"""Check 13x11 Battle Mode drafts before running Unity. Standard library only."""
import argparse
from collections import deque
from pathlib import Path
import re
import sys

WIDTH, HEIGHT = 13, 11
SLOTS = "123456"


def neighbors(cell):
    x, y = cell
    return ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))


def distances(start, allowed):
    result = {start: 0}
    pending = deque([start])
    while pending:
        cell = pending.popleft()
        for other in neighbors(cell):
            if other in allowed and other not in result:
                result[other] = result[cell] + 1
                pending.append(other)
    return result


def check(rows):
    if len(rows) != HEIGHT or any(len(row) != WIDTH for row in rows):
        raise ValueError("expected 11 rows of 13 cells")
    board = {(x, y): value for y, row in enumerate(rows) for x, value in enumerate(row)}
    for (x, y), value in board.items():
        if value not in "#.+" + SLOTS:
            raise ValueError(f"unknown symbol {value!r} at {(x, y)}")
        if x % 2 and y % 2 and value != "#":
            raise ValueError(f"missing shared pillar at {(x, y)}")
    starts = []
    for slot in SLOTS:
        points = [p for p, value in board.items() if value == slot]
        if len(points) != 1:
            raise ValueError(f"P{slot} must occur once, found {len(points)}")
        starts.extend(points)
    floor = {p for p in board if board[p] != "#"}
    isolated = floor - distances(starts[0], floor).keys()
    if isolated:
        raise ValueError(f"isolated cells after clearing all bricks: {sorted(isolated)}")
    clear = {p for p in board if board[p] == "+"}
    steps = []
    for slot, start in enumerate(starts, 1):
        # The origin is occupied by the bomb. Other starts and all dots are blocked.
        paths = distances(start, clear)
        escape = min((n for (x, y), n in paths.items()
                      if x != start[0] and y != start[1]), default=999)
        if escape > 5:
            raise ValueError(f"P{slot} at {start} cannot turn out of the blast in five steps")
        steps.append(escape)
    candidates = sum(value == "." for value in board.values())
    if candidates <= 6:
        raise ValueError("no placements left after reserving six empty cells")
    return starts, steps, candidates


def maps_from_file(path):
    text = path.read_text(encoding="utf-8-sig")
    if path.suffix.lower() != ".cs":
        yield path.name, text.splitlines()
        return
    # Convenience reader for the current BombZone arrays. Reject a changed schema.
    section = re.search(r"string\[\]\[\]\s+BombZone\s*=\s*\{(.*?)\};", text, re.S)
    groups = re.findall(r"new\[\]\s*\{([^{}]*)\}", section[1]) if section else []
    if len(groups) != 4:
        raise ValueError("expected four BombZone alternatives, check the C# schema")
    for number, group in enumerate(groups, 1):
        yield f"BombZone/{number}", re.findall(r'"([^"]*)"', group)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("maps", nargs="+", type=Path, help="one UTF-8 draft per file or BattleArenaLayout.cs")
    args = parser.parse_args()
    formations = {}
    failed = False
    for path in args.maps:
        try:
            for name, rows in maps_from_file(path):
                try:
                    starts, steps, candidates = check(rows)
                    key = frozenset(starts)
                    if key in formations:
                        raise ValueError(f"same formation as {formations[key]}")
                    formations[key] = name
                    print(f"{name}: starts={starts} escape={steps} candidates={candidates}")
                except ValueError as error:
                    print(f"{name}: {error}", file=sys.stderr)
                    failed = True
        except (ValueError, OSError) as error:
            print(f"{path}: {error}", file=sys.stderr)
            failed = True
    return int(failed)


if __name__ == "__main__":
    sys.exit(main())
