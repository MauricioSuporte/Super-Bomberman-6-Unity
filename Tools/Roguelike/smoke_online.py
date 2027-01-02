"""Two real clients and a dedicated server go through a roguelike run (elite, boss, curses, defeat, another run, the menu)
or through endless rounds.
Needs a Development player (OnlineClientBuild.BuildPerformancePlayer). Writes only inside --output."""
import argparse, json, os, re, secrets, subprocess, sys, time
from pathlib import Path


def check_return(logs, problems):
    """The room leaves in the middle of a fight and goes on from the same moment."""
    if "server return same=True seed=True" not in logs["server"]: problems.append("the kept run did not go on from the same moment")
    owners = 0
    for name in ("client-1", "client-2"):
        asked = re.search(r"client question room=1 owner=(\w+) kept=(\w+)", logs[name])
        if not asked: problems.append(f"{name} never saw the question"); continue
        owners += asked[1] == "True"
        if asked[1] != asked[2]: problems.append(f"{name}: owner {asked[1]}, but the run on this machine is {asked[2]}")
        if "client back room=1 paused=True question=False" not in logs[name]: problems.append(f"{name} did not come back to the pause")
        if "client kept=False" not in logs[name]: problems.append(f"{name}: a lost run can still be continued")
    if owners != 1: problems.append(f"{owners} owners saw the question")


def check_alarm(logs, problems):
    """The bombs blink on both clients before a quake, and behind a skull each player takes two things."""
    for name in ("client-1", "client-2"):
        turns = re.findall(r"client quake bombs=(\d+) turns=(\d+)", logs[name])
        if not turns or int(turns[0][1]) < 10: problems.append(f"{name} saw the bombs blink as {turns}")
        else: print(name, "quake", turns[0])
    # Without a bomb to raise, the one of an elite room comes with level 2, on the server and on both clients. Player 1 is down.
    elite = re.search(r"server elite bombs=(\S*)", logs["server"])
    if not elite or elite[1].split("/")[-1] != "2": problems.append(f"the bomb of the elite came as {elite and elite[1]}")
    for name in ("client-1", "client-2"):
        if not re.search(r'client room=2 phase=\w+ .* levels=\S*2', logs[name]): problems.append(f"{name} never saw the bomb of the elite with level 2")
    rooms = re.findall(r"server danger room=(\d+) first=(\S+) taken=(\S+) left=(\d+)", logs["server"])
    if not rooms: problems.append("no room with a skull")
    for room, first, taken, left in rooms:
        print("skull room", room, first, taken, left)
        if set(first.split("/")) != {"1"} or set(taken.split("/")) != {"2"}: problems.append(f"room {room}: first {first}, then {taken}")


def check_shelves(logs, problems):
    """In the pause every client can read the collection, and it closes when the pause ends."""
    for name in ("client-1", "client-2"):
        if "client shelves opened=True closed=True paused=True after=False" not in logs[name]: problems.append(f"{name}: shelves {re.findall('client shelves.*', logs[name])}")


def check_star(logs, problems):
    """The two arrows lie away from both players, stay in place after they were used, and both peers see the same doors."""
    server = re.search(r"server star room=(\d+) cell=(-?\d+)/(-?\d+) gap=([\d.]+) doors=(\S*)", logs["server"])
    if not server: problems.append("the server never laid the arrows"); return
    room, cell, after, gap, doors = server.groups()
    if int(cell) < 0 or cell != after or float(gap) < 3: problems.append(f"the arrows: {server[0]}")
    for name in ("client-1", "client-2"):
        views = re.findall(rf"client star room={room} cell=(\d+) doors=(\S*)", logs[name])
        if not views or views[-1] != (cell, doors): problems.append(f"{name} saw the arrows as {views[-1:]}, server {cell} {doors}")


def check_lobby(args, logs, problems):
    """The room opens the menu of the mode for everybody, and each room begins with the arrow over the own player."""
    for name in ("client-1", "client-2"):
        lobbies = re.findall(r"client lobby number=\d+ kept=(\w+) owner=\w+ menu=(\w+) characters=(\w+)", logs[name])
        if [lobby[0] for lobby in lobbies] != ["True", "False"]: problems.append(f"{name} saw the menu as {lobbies}")
        if any(lobby[1:] != ("True", "False") for lobby in lobbies): problems.append(f"{name}: the room did not open the menu of the mode: {lobbies}")
        marked = {int(room): shown for room, shown in re.findall(r"client marker room=(\d+) shown=(\d+)", logs[name])}
        owner = "owner=True" in logs[name]
        for room in range(args.rooms):
            if args.mode == "Roguelike" and owner and 2 <= room <= 5: continue  # Down until the rival of the act falls.
            if marked.get(room) != "1": problems.append(f"{name} room {room}: {marked.get(room, 'no')} arrows")


def check_fallen(logs, problems):
    """Player 1 falls for good in the second room and comes back only after the rival of the act."""
    standing = dict(re.findall(r"server standing room=(\d+) players=(\S*)", logs["server"]))
    for room, players in standing.items():
        if players != ("2" if 1 <= int(room) <= 5 else "1/2"): problems.append(f"room {room}: {players or 'nobody'} played")
    faces = re.search(r"server menu run players=2 faces=(\S+)/(\S+)", logs["server"])
    if not faces or faces[1] == faces[2]: problems.append(f"the run from the menu has the faces {faces and faces.groups()}")


def check_doors(logs, problems):
    passed = re.search(r"server passed over door chosen=(\w+) leaving=(\w+)", logs["server"])
    if not passed or passed.groups() != ("False", "False"): problems.append(f"passing over a door opened it: {passed and passed[0]}")


def check_gimmicks(logs, problems):
    for name in re.findall(r"server machine=(\w+) never found", logs["server"]): problems.append(f"no round with {name}")
    push = re.search(r"server push .* gone=(\w+) filled=(\w+)", logs["server"])
    if push and push.groups() != ("True", "True"): problems.append(f"the block did not fall into the hole: {push[0]}")
    for name in ("client-1", "client-2"):
        for line in re.findall(r"client machine=.*", logs[name]): print(name, line)


def check_first_room(logs, problems):
    """First a special bomb without doors, then bomb, fire, speed and two skills with them. Both clients see the same offers."""
    offers = re.findall(r"server first room round=(\d) prizes=(\S+) doors=(\d+)", logs["server"])[:2]
    kinds = [re.sub(r"\d", "", prizes) for _, prizes, _ in offers]
    if len(offers) != 2 or set(kinds[0].split("/")) != {"Special"} or offers[0][2] != "0" or kinds[1] != "Bomb/Fire/Speed/Skill/Skill" or offers[1][2] == "0":
        problems.append(f"the first room offered {offers}")
        return
    for name in ("client-1", "client-2"):
        views = re.findall(r"client first room prizes=(\S+) doors=(\d+)", logs[name])
        for _, prizes, doors in offers:
            if (prizes, doors) not in views: problems.append(f"{name} never saw {prizes} with {doors} doors in the first room, only {views}")


def check_rogue(args, logs, problems, seen):
    check_first_room(logs, problems)
    check_shelves(logs, problems)
    for name in ("client-1", "client-2"):
        seen[name] = {}
        for room, phase, state, stage, hud, sprites in re.findall(r"\[RogueSmoke\] client room=(\d+) phase=(\w+) hash=(\w+) stage=(\w+) hud=(\w+) rogueSprites=(\d+)", logs[name]):
            seen[name].setdefault((int(room), phase), []).append(stage)
            if hud != "True": problems.append(f"{name} room {room}: no HUD")
            if phase in ("Fight", "Prize") and int(sprites) == 0: problems.append(f"{name} room {room} {phase}: nothing of the mode is drawn")
        for room in range(args.rooms):
            for phase in ("Fight", "Prize"):
                if (room, phase) not in seen[name]: problems.append(f"{name} never saw room {room} {phase}")
        if len(re.findall(r"client result counted=True", logs[name])) < 2: problems.append(f"{name} did not count both runs")
    check_return(logs, problems)
    if args.rooms > 2: check_star(logs, problems)
    if args.rooms > 3: check_alarm(logs, problems)
    check_lobby(args, logs, problems)
    check_fallen(logs, problems)
    check_doors(logs, problems)
    for name in ("client-1", "client-2"):  # The tractors of the first rival: never stopped for long, never in leaps.
        ways = re.findall(r"client machine=1 longestStop=([\d.,]+) largestStep=([\d.,]+)", logs[name])
        if not ways: problems.append(f"{name} never saw the tractors")
        elif float(ways[0][1].replace(",", ".")) == 0 or float(ways[0][0].replace(",", ".")) > .15 or float(ways[0][1].replace(",", ".")) > .3: problems.append(f"{name}: the tractors do not run evenly: {ways[0]}")
        else: print(name, "tractors", ways[0])
    # Both fall once in the second room and stand up again, on the server and in both views.
    if len(re.findall(r"server rise player=\d+ rising=True life=1 left=0 phase=Fight", logs["server"])) != 2: problems.append("the server did not bring both back")
    for name in ("client-1", "client-2"):
        views = re.findall(r"client rise player=(\d+) dead=(\w+) life=(\d+) drawn=(\w+)", logs[name])
        if len(views) != 2 or any(view[1:] != ("False", "1", "True") for view in views): problems.append(f"{name} saw the return as {views}")
    # The shop and the free item before a rival: both peers stand in the same room, with the same stock and the same purses.
    server = re.findall(r"server stop=(\w+) world=(\d+) stock=(\d+) left=(\d+) doors=(\d+) coins=(\S+)", logs["server"])
    if len(server) < args.rooms // 6: problems.append("the server never opened a quiet room")
    for kind, world, stock, left, doors, coins in server:
        if kind == "Shop" and int(left) >= int(stock): problems.append(f"world {world}: nobody could buy")
        stages = set()
        for name in ("client-1", "client-2"):
            views = re.findall(rf"client stop={kind} world={world} prizes=(\d+) stage=(\w+) rogueSprites=(\d+) coins=(\S+)", logs[name])
            if not views: problems.append(f"{name} never saw the {kind} of world {world}"); continue
            stages |= {view[1] for view in views}
            if int(views[0][2]) == 0: problems.append(f"{name} world {world}: nothing of the {kind} is drawn")
            if (views[-1][0], views[-1][3]) != (left, coins): problems.append(f"{name} world {world}: {views[-1][0]} left and {views[-1][3]} coins, server {left} and {coins}")
        if len(stages) > 1: problems.append(f"world {world}: the peers stand in different quiet rooms")
    for key in set(seen["client-1"]) & set(seen["client-2"]):
        if set(seen["client-1"][key]) != set(seen["client-2"][key]): problems.append(f"room {key}: the peers have different drawings")


def check_endless(args, logs, problems):
    for name in ("client-1", "client-2"):
        clouds = re.findall(r"client smoke clouds=(\d+)", logs[name])
        if not clouds or int(clouds[-1]) < args.rooms: problems.append(f"{name} saw the smoke of {clouds[-1:]} enemies")
        else: print(name, "smoke", clouds[-1])
    check_return(logs, problems)
    check_lobby(args, logs, problems)
    drawings = {}
    for name in ("client-1", "client-2"):
        for number, phase, stage, hud, foes, portal, swamp, wet in re.findall(r"client round=(\d+) phase=(\w+) stage=(\w+) hud=(\w+) foes=(\d+) portal=(\w+) swamp=(\w+) wet=(\d+)", logs[name]):
            drawings.setdefault((int(number), phase), {}).setdefault(name, []).append(stage)
            if hud != "True": problems.append(f"{name} round {number}: no HUD")
            if phase == "Clear" and portal != "True": problems.append(f"{name} round {number}: no portal")
            if swamp == "True" and int(wet) < 2: problems.append(f"{name} round {number} {phase}: nobody stands in the water")
            if phase == "Fight" and int(foes) == 0 and (int(number) + 1) % 10: problems.append(f"{name} round {number}: no enemies are drawn")
        for number in range(args.rooms):
            for phase in ("Fight", "Clear"):
                if name not in drawings.get((number, phase), {}): problems.append(f"{name} never saw round {number} {phase}")
        if not re.search(r"swamp=True", logs[name]): problems.append(f"{name} never saw the swamp")
        if len(re.findall(r"client result counted=True", logs[name])) < 2: problems.append(f"{name} did not count both games")
        prizes = re.findall(r"client result .*bonsaber=(\w+)", logs[name])
        if prizes != ["False", "True"]: problems.append(f"{name}: Bonsaber Bomber has to come with round 30 only, got {prizes}")
        # A build without the updater channel is not a test build, so the server must ignore the debug menu.
        if "client debug" in logs[name]: problems.append(f"{name}: the debug menu works outside the test environment")
    # The song chosen in the pause and the pieces beside the ice come from the server, neither missing nor doubled.
    server = {int(number): (int(decor), song) for number, decor, song in re.findall(r"server round=(\d+) decor=(\d+) song=(\d+)", logs["server"])}
    if not any(decor for decor, _ in server.values()): problems.append("the server never raised the pieces of the ice")
    for name in ("client-1", "client-2"):
        extra = re.findall(r"client extra round=(\d+) decor=(\d+) song=(\d+) clock=(\d+)", logs[name])
        if not extra: problems.append(f"{name}: no song nor pieces reported")
        for number, decor, song, clock in extra:
            if int(number) not in server: continue
            if server[int(number)] != (int(decor), song): problems.append(f"{name} round {number}: decor and song {(int(decor), song)}, server {server[int(number)]}")
            if int(number) > 0 and int(clock) == 0: problems.append(f"{name} round {number}: the clock stands still")
    for key, both in drawings.items():
        if len({tuple(stages) for stages in both.values()}) > 1: problems.append(f"round {key}: the peers have different drawings")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--rooms", type=int, default=7)
    parser.add_argument("--mode", choices=("Roguelike", "Endless"), default="Roguelike")
    parser.add_argument("--port", type=int, default=7961)
    parser.add_argument("--gimmicks", action="store_true", help="Endless only: one round for each machine, with pictures")
    parser.add_argument("--rendered", action="store_true", help="draw the clients and keep pictures")
    args = parser.parse_args()
    out = args.output.resolve()
    out.mkdir(parents=True)
    owned = []

    def launch(name, extra, env=None):
        save = out / f"save-{name}"
        save.mkdir()
        graphics = ["-screen-fullscreen", "0"] if args.rendered and name != "server" else ["-batchmode", "-nographics"]  # A batch player draws only black.
        pictures = ["-rogue-smoke-pictures", str(out / name), "-screen-width", "768", "-screen-height", "672"] if args.rendered and name != "server" else []
        process = subprocess.Popen([str(args.player), *graphics, "-logFile", str(out / f"{name}.log"), "-rogue-smoke", str(args.rooms), *extra, *pictures, *(["-rogue-smoke-gimmicks"] if args.gimmicks else [])],
                                   cwd=args.player.parent, env=dict(os.environ, SB6_SAVE_DIRECTORY=str(save), **(env or {})),
                                   creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        owned.append(process)
        return process

    try:
        server = launch("server", ["-server", "-room-mode", args.mode, "-port", str(args.port), "-server-idle-seconds", "0", "-load-test-server",
                                   "-load-test-players", "2", "-load-test-duration", "900"],
                        dict(SB6_ROOM_ID="rogue", SB6_ROOM_TOKEN=secrets.token_hex(32), SB6_ROOM_STATUS=str(out / "status.json")))
        for _ in range(240):
            try:
                if json.loads((out / "status.json").read_text(encoding="utf-8-sig"))["available"]: break
            except (OSError, ValueError, KeyError): pass
            if server.poll() is not None: sys.exit("server left early")
            time.sleep(.25)
        else: sys.exit("server never opened")
        for index in (1, 2):
            launch(f"client-{index}", ["-online-join", f"kcp://127.0.0.1:{args.port}", "-load-test-client", "-load-test-duration", "900", "-local-diagnostic-name", f"Rogue{index}"])
        try: code = server.wait(260 if args.gimmicks else 60 + args.rooms * 15)
        except subprocess.TimeoutExpired: code = "timeout"
        time.sleep(1)
    finally:
        for process in owned:  # Only what this script started.
            if process.poll() is None: process.terminate()

    logs = {name: (out / f"{name}.log").read_text(encoding="utf-8", errors="replace") for name in ("server", "client-1", "client-2")}
    problems = [] if code == 0 else [f"server ended with {code}"]
    seen = {}
    if args.gimmicks: check_gimmicks(logs, problems)
    elif args.mode == "Endless": check_endless(args, logs, problems)
    else: check_rogue(args, logs, problems, seen)
    for name, text in logs.items():
        for line in sorted(set(re.findall(r"^(?:\w*Exception: .*|\[Coop\] Missing.*|\[Coop\] Catalog asset unavailable.*|.*FAILED timeout.*)$", text, re.M)))[:8]: problems.append(f"{name}: {line}")
    (out / "result.json").write_text(json.dumps(dict(problems=problems, rooms=args.rooms), indent=2), encoding="utf-8")
    print("\n".join(problems) or "OK")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
