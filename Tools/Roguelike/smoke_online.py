"""Two real clients and a dedicated server go through a roguelike run: elite, boss, curses, defeat, another run, the menu.
Needs a Development player (OnlineClientBuild.BuildPerformancePlayer). Writes only inside --output."""
import argparse, json, os, re, secrets, subprocess, sys, time
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--rooms", type=int, default=7)
    parser.add_argument("--port", type=int, default=7961)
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
        process = subprocess.Popen([str(args.player), *graphics, "-logFile", str(out / f"{name}.log"), "-rogue-smoke", str(args.rooms), *extra, *pictures],
                                   cwd=args.player.parent, env=dict(os.environ, SB6_SAVE_DIRECTORY=str(save), **(env or {})),
                                   creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        owned.append(process)
        return process

    try:
        server = launch("server", ["-server", "-room-mode", "Roguelike", "-port", str(args.port), "-server-idle-seconds", "0", "-load-test-server",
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
        try: code = server.wait(60 + args.rooms * 15)
        except subprocess.TimeoutExpired: code = "timeout"
        time.sleep(1)
    finally:
        for process in owned:  # Only what this script started.
            if process.poll() is None: process.terminate()

    logs = {name: (out / f"{name}.log").read_text(encoding="utf-8", errors="replace") for name in ("server", "client-1", "client-2")}
    problems = [] if code == 0 else [f"server ended with {code}"]
    seen = {}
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
        if "client characters" not in logs[name]: problems.append(f"{name} never came back to the characters")
    for key in set(seen["client-1"]) & set(seen["client-2"]):
        if set(seen["client-1"][key]) != set(seen["client-2"][key]): problems.append(f"room {key}: the peers have different drawings")
    for name, text in logs.items():
        for line in sorted(set(re.findall(r"^(?:\w*Exception: .*|\[Coop\] Missing.*|.*FAILED timeout.*)$", text, re.M)))[:8]: problems.append(f"{name}: {line}")
    (out / "result.json").write_text(json.dumps(dict(problems=problems, rooms=args.rooms), indent=2), encoding="utf-8")
    print("\n".join(problems) or "OK")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
