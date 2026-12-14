"""Open two real Windows clients against the HML server using isolated saves."""
from contextlib import contextmanager
import json
import os
from pathlib import Path
import secrets
import subprocess
import time
from urllib.error import HTTPError, URLError
from urllib.parse import quote
from urllib.request import Request, urlopen

DIRECTORY = "https://sb6.kyvora.dev"


def directory(path, payload=None):
    request = Request(DIRECTORY + path, data=json.dumps(payload).encode("utf-8") if payload else None,
                      headers={"User-Agent": "SB6-HML-Smoke", "Content-Type": "application/json"})
    # urllib wraps TLS handshake timeouts in URLError. Only repeat idempotent
    # reads: a timed-out POST may have already allocated a room.
    for attempt in range(2):
        try:
            with urlopen(request, timeout=8) as response:
                return json.load(response)
        except (TimeoutError, URLError) as error:
            if attempt or request.get_method() != "GET" or not isinstance(getattr(error, "reason", error), TimeoutError):
                raise
            time.sleep(1)


def confirm_connections(route, processes):
    try:
        connected = directory(route)
    except TimeoutError:
        print(f"Final HML room status request timed out for {route}; retrying once.", flush=True)
        connected = directory(route)
    if connected["players"] != 2 or any(process.poll() is not None for process in processes):
        raise RuntimeError("HML did not keep both authenticated clients connected")


@contextmanager
def smoke_names():
    import winreg
    path = r"Software\MauricioSuporte\Super Bomberman 6"
    name_key = "OnlinePlayerName_h3939668798"
    with winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, path, 0, winreg.KEY_QUERY_VALUE | winreg.KEY_SET_VALUE) as prefs:
        try:
            previous = winreg.QueryValueEx(prefs, name_key)
        except FileNotFoundError:
            previous = None
        suffix = secrets.token_hex(2)

        def select(client):
            name = f"HML {suffix} {client}".encode("utf-8") + b"\0"
            winreg.SetValueEx(prefs, name_key, 0, winreg.REG_BINARY, name)

        try:
            yield select
        finally:
            if previous is None:
                try:
                    winreg.DeleteValue(prefs, name_key)
                except FileNotFoundError:
                    pass
            else:
                winreg.SetValueEx(prefs, name_key, 0, previous[1], previous[0])


def smoke(binary, output):
    binary, output = Path(binary).resolve(), Path(output).resolve()
    output.mkdir(parents=True)
    deployment = directory("/health")
    try:
        check_room(binary, output, deployment)
    except HTTPError as error:
        if error.code != 404 or not error.url.startswith(DIRECTORY + "/rooms/"):
            raise
        print("HML test room disappeared. Retrying once with a fresh room and saves.", flush=True)
        retry = output / "retry"
        retry.mkdir()
        check_room(binary, retry, deployment)
        (retry / "result.json").replace(output / "result.json")


def check_room(binary, output, deployment):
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
        with smoke_names() as select_name:
            for client in (1, 2):
                select_name(client)
                save = output / f"save-{client}"
                save.mkdir()
                processes.append(subprocess.Popen([str(binary), "-batchmode", "-nographics", "-online-directory", DIRECTORY, "-online-join",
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
        confirm_connections(route, processes)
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
