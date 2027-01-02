"""A dedicated server and two real clients go through battle arenas with two COMs, and the reports are compared.
Needs a Development player (OnlineClientBuild.BuildPerformancePlayer). Writes only inside --output."""
import argparse, json, os, re, secrets, subprocess, sys, time
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--arenas", default="22:0,24:0,24:1,24:2,24:3,24:4")
    parser.add_argument("--port", type=int, default=7991)
    parser.add_argument("--offline", action="store_true", help="one player on its own, without a room")
    parser.add_argument("--passages", action="store_true", help="a stage of the editor whose border opens: players, fire, the sudden death that closes it, and two powder trails apart")
    args = parser.parse_args()
    if args.passages: args.arenas = "0:0"
    out = args.output.resolve()
    out.mkdir(parents=True)
    owned = []

    def launch(name, extra, env=None, drawn=True):
        save = out / f"save-{name}"
        save.mkdir()
        look = ["-screen-fullscreen", "0", "-screen-width", "768", "-screen-height", "672", "-arena-smoke-pictures", str(out / name)] if drawn else ["-batchmode", "-nographics"]
        process = subprocess.Popen([str(args.player), *look, "-logFile", str(out / f"{name}.log"), "-arena-smoke", args.arenas, *(["-campaign-probe", "custom"] if args.passages else []), *(["-campaign-probe-pictures", str(out / name)] if args.passages and drawn else []), *extra],
                                   cwd=args.player.parent, env=dict(os.environ, SB6_SAVE_DIRECTORY=str(save), **(env or {})),
                                   creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        owned.append(process)
        return process

    limit = 60 + 45 * len(args.arenas.split(","))
    try:
        if args.offline: main_process = launch("offline", ["-arena-smoke-offline"])
        else:
            main_process = launch("server", ["-server", "-room-mode", "BattleMode", "-port", str(args.port), "-server-idle-seconds", "0"],
                                  dict(SB6_ROOM_ID="arenas", SB6_ROOM_TOKEN=secrets.token_hex(32), SB6_ROOM_STATUS=str(out / "status.json")), False)
            for _ in range(240):
                try:
                    if json.loads((out / "status.json").read_text(encoding="utf-8-sig"))["available"]: break
                except (OSError, ValueError, KeyError): pass
                if main_process.poll() is not None: sys.exit("server left early")
                time.sleep(.25)
            else: sys.exit("server never opened")
            for index in (1, 2): launch(f"client-{index}", ["-online-join", f"kcp://127.0.0.1:{args.port}", "-local-diagnostic-name", f"Arena{index}"])
        try: code = main_process.wait(limit)
        except subprocess.TimeoutExpired: code = "timeout"
        time.sleep(1)
    finally:
        for process in owned:  # Only what this script started.
            if process.poll() is None: process.terminate()

    names = ("offline",) if args.offline else ("server", "client-1", "client-2")
    logs = {name: (out / f"{name}.log").read_text(encoding="utf-8", errors="replace") for name in names}
    problems = [] if code == 0 else [f"{names[0]} ended with {code}"]
    def looks(name): return dict((arena, rest) for arena, rest in re.findall(r"\[ArenaSmoke\] \w+ arena=(\S+) (.*)", logs[name]))
    def foes(name, arena): return [(float(when), int(count), [tuple(map(float, place.split("/"))) for place in places.split()])
                                   for when, count, places in re.findall(rf"foes={arena} time=([\d.,]+) count=(\d+) at=(.*)", logs[name].replace(",", "."))]
    guests = {"24:0": "MiniBaloon/MiniBaloon/MiniBaloon/MiniBaloon", "24:1": "BigBaloon/BigBaloon", "24:2": "Bakebake/Bakebake/Bakebake/Bakebake",
              "24:3": "Dogman/Dogman/Knight/Knight", "24:4": "Bat/Checker93/Dogman/MiniBaloon"}
    first = looks(names[0])
    for arena in args.arenas.split(","):
        if arena not in first: problems.append(f"{arena} was never played"); continue
        if f"chosen={arena.split(':')[0]}" not in first[arena]: problems.append(f"{arena}: {first[arena]}")
        seen = {name: foes(name, arena) for name in names}
        moved = seen[names[0]] and seen[names[0]][0][2] != seen[names[0]][-1][2]
        if arena.startswith("24") and not moved: problems.append(f"{arena}: the enemies did not move")
        print(arena, first[arena], {name: [count for _, count, _ in items] for name, items in seen.items()})
        for name in names if arena in guests else ():
            kinds = re.findall(rf"kinds={arena} (\S*)", logs[name])
            if not kinds or kinds[0] != guests[arena]: problems.append(f"{name} {arena}: the enemies are {kinds[:1]}")
        for name in names[1:]:
            if looks(name).get(arena) != first[arena]: problems.append(f"{name} {arena}: {looks(name).get(arena)}, server {first[arena]}")
            # Each place on a client is near one where the server had an enemy about then.
            far = 0
            for when, _, places in seen[name]:
                near = min(seen[names[0]], key=lambda item: abs(item[0] - when), default=None)
                if near is None or abs(near[0] - when) > 1.2: continue
                if len(places) > len(near[2]): continue  # One of them is still falling on this screen.
                far += sum(all(abs(x - a) + abs(y - b) > 3.5 for a, b in near[2]) for x, y in places)
            if arena.startswith("24") and (not seen[name] or far > 1): problems.append(f"{name} {arena}: {far} enemies far from the server, {len(seen[name])} looks")
    if args.passages:
        gates = {}
        for name, text in logs.items():
            jumps = {player: len(re.findall(rf"player {player} mine=\w+ jumped", text)) for player in (1, 2)}
            fire = set(re.findall(r"fire at \(([^)]*)\)", text))
            gates[name] = re.findall(r"closed gates=(\d+)", text)
            print(name, "jumps", jumps, "fire", sorted(fire), "gates", gates[name])
            powder = re.findall(r"powder trails=(\d+) lit=(\S+)", text)
            print(name, "powder", powder)
            if len(powder) != 1 or powder[0][0] != "2" or not powder[0][1].isdigit(): problems.append(f"{name}: one of two powder trails should burn: {powder}")
            if not all(jumps.values()): problems.append(f"{name}: a player never went around: {jumps}")
            if not {spot for spot in fire if spot.startswith(("-8", "6"))}: problems.append(f"{name}: the fire never went around: {sorted(fire)}")
            if gates[name][:1] != ["0"] or len(gates[name]) < 2 or gates[name] != gates[names[0]][:len(gates[name])]: problems.append(f"{name}: gates {gates[name]}, {names[0]} {gates[names[0]]}")
    for name, text in logs.items():
        for line in sorted(set(re.findall(r"^(?:\w*Exception: .*|\[Coop\] Missing.*|.*FAILED timeout.*)$", text, re.M)))[:8]: problems.append(f"{name}: {line}")
    (out / "result.json").write_text(json.dumps(dict(problems=problems, arenas=args.arenas), indent=2), encoding="utf-8")
    print("\n".join(problems) or "OK")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
