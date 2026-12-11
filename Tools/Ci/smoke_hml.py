"""Open two real Windows clients against the HML server using isolated saves."""
import json
import os
from pathlib import Path
import subprocess
import time
from urllib.parse import quote
from urllib.request import Request, urlopen

DIRECTORY = "https://sb6.kyvora.dev"


def directory(path, payload=None):
    request = Request(DIRECTORY + path, data=json.dumps(payload).encode("utf-8") if payload else None,
                      headers={"User-Agent": "SB6-HML-Smoke", "Content-Type": "application/json"})
    with urlopen(request, timeout=8) as response:
        return json.load(response)


def smoke(binary, output):
    binary, output = Path(binary).resolve(), Path(output).resolve()
    output.mkdir(parents=True)
    deployment = directory("/health")
    room = directory("/rooms", dict(protocol=deployment["protocol"], buildIdentity=deployment["buildIdentity"],
                                    name="HML publish smoke", mode="BattleMode", maxPlayers=2))
    route = "/rooms/" + quote(room["id"], safe="")
    deadline = time.monotonic() + 40
    while not directory(route)["available"]:
        if time.monotonic() >= deadline:
            raise RuntimeError("HML room did not boot")
        time.sleep(1)
    processes = []
    try:
        for client in (1, 2):
            save = output / f"save-{client}"
            save.mkdir()
            processes.append(subprocess.Popen([str(binary), "-batchmode", "-nographics", "-online-join",
                                               room["uri"], "-logFile", str(output / f"client-{client}.log")],
                                              cwd=binary.parent, env=dict(os.environ, SB6_SAVE_DIRECTORY=str(save)),
                                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                              creationflags=subprocess.CREATE_NO_WINDOW))
            deadline = time.monotonic() + 40
            while directory(route).get("players", 0) < client:
                if processes[-1].poll() is not None or time.monotonic() >= deadline:
                    raise RuntimeError(f"real Windows client {client} did not authenticate")
                time.sleep(1)
        time.sleep(3)
        connected = directory(route)
        if connected["players"] != 2 or any(p.poll() is not None for p in processes):
            raise RuntimeError("HML did not keep both authenticated clients connected")
        (output / "result.json").write_text(json.dumps(dict(sourceCommit=deployment["buildIdentity"],
            protocol=deployment["protocol"], clients=2, scope="dedicated server lobby and authentication"), indent=2), encoding="utf-8")
        print("Two Windows clients authenticated through the public HML endpoint.")
    finally:
        for process in reversed(processes):
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait(timeout=5)
