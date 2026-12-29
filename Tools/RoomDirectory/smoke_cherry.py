"""A dedicated server and two real clients: each one plants a cherry bomb in turn, and both must see its blue, longer fire.
Needs a Development player. Writes only inside --output."""
import argparse, json, os, re, secrets, subprocess, time
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("player", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--port", type=int, default=7841)
    args = parser.parse_args()
    out = args.output.resolve(); out.mkdir(parents=True, exist_ok=False)
    environment = dict(os.environ, SB6_ROOM_ID="cherry", SB6_ROOM_TOKEN=secrets.token_hex(32), SB6_ROOM_STATUS=str(out / "status.json"))
    common = ["-load-test-bomb-abilities", "-load-test-cherry", "-online-motion-logs", "-load-test-duration", "75"]
    owned = []

    def launch(name, more, graphics, env):
        save = out / (name + "-save"); save.mkdir()
        owned.append(subprocess.Popen([str(args.player), "-batchmode", *([] if graphics else ["-nographics"]), "-logFile", str(out / (name + ".log")), *common, *more],
                                      cwd=args.player.parent, env=dict(env, SB6_SAVE_DIRECTORY=str(save)), creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)))

    try:
        launch("server", ["-server", "-room-mode", "BattleMode", "-port", str(args.port), "-server-idle-seconds", "0", "-load-test-server", "-load-test-players", "2"], False, environment)
        for _ in range(60):
            try:
                if json.loads((out / "status.json").read_text(encoding="utf-8-sig"))["available"]: break
            except (OSError, ValueError, KeyError): pass
            time.sleep(1)
        for index in (1, 2):
            launch(f"client-{index}", ["-online-join", f"kcp://127.0.0.1:{args.port}", "-load-test-client", "-local-diagnostic-name", f"SB6Smoke{index}",
                   "-load-test-mount-captures", str(out / f"client-{index}-frames"), "-screen-width", "512", "-screen-height", "448"], True, dict(os.environ))
            time.sleep(1)
        end = time.monotonic() + 140
        while time.monotonic() < end and owned[0].poll() is None:
            if "cherry completed" in (out / "server.log").read_text(encoding="utf-8", errors="replace"): time.sleep(2); break
            time.sleep(1)
    finally:
        for process in owned:
            if process.poll() is None: process.terminate()

    problems = []
    logs = {name: (out / (name + ".log")).read_text(encoding="utf-8", errors="replace") for name in ("server", "client-1", "client-2")}
    if "cherry completed" not in logs["server"]: problems.append("the server did not finish")
    planted = re.findall(r"cherry server round=\d+ owner=(\w+) bomb=(\S+)", logs["server"])
    if len(planted) != 4 or any((owner == "True") != bomb.startswith("CherryBomb") for owner, bomb in planted): problems.append(f"planted {planted}")
    for name in ("client-1", "client-2"):
        bombs = re.findall(r"cherry client bomb=(\S+) sprite=(\w+)", logs[name])
        if sum(bomb.startswith("CherryBomb") and sprite.startswith("CherryBomb") for bomb, sprite in bombs) != 2: problems.append(f"{name} saw the bombs {bombs}")
        sounds = re.findall(r"cherry client sound=(\w+)", logs[name])
        print(name, "sounds", sounds)
        if sum(sound.startswith("CherryExplosion") for sound in sounds) != 2 or len(sounds) != 4: problems.append(f"{name} heard {sounds}")
        for fire, low, high in (("blue", 0.75, 1.1), ("usual", 0.35, 0.7)):
            times = [float(value) for value in re.findall(rf"cherry client fire={fire} seconds=([\d.]+)", logs[name])]
            print(name, fire, times)
            if len(times) != 2 or any(not low <= value <= high for value in times): problems.append(f"{name}: {fire} fire {times}")
    for name, text in logs.items():
        for line in re.findall(r"^.*(?:Exception|Failed to spawn|Could not spawn).*$", text, re.M)[:5]: problems.append(f"{name}: {line}")
    print("OK" if not problems else "PROBLEMS\n" + "\n".join(problems))
    raise SystemExit(bool(problems))


if __name__ == "__main__":
    main()
