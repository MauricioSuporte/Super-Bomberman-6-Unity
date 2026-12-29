"""Bounded, local Unity room supervisor. Public HTTP is exposed through a proxy."""
import argparse
import base64
import binascii
import hmac
import hashlib
import ipaddress
import json
import logging
from logging.handlers import RotatingFileHandler
import os
import re
from pathlib import Path
import secrets
import signal
import sqlite3
import subprocess
import sys
import shutil
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit, parse_qs
from collections import deque
import unicodedata
import zlib

PROTOCOL = 100
MODES = {"BattleMode": ("Battle Mode", 6), "NormalGame": ("Normal Game", 4), "BossRush": ("Boss Rush", 4), "Roguelike": ("Roguelike", 4), "Endless": ("Endless", 4)}
log = logging.getLogger("rooms")


class RoomPool:
    def __init__(self, binary, host, *, first_port=7777, capacity=3, logs="logs", spawn=subprocess.Popen):
        self.binary, self.host = str(Path(binary).resolve()), host
        self.first_port, self.capacity, self.spawn = first_port, capacity, spawn
        self.build_identity = "local-development"
        for filename in ("deployment.json", "build-info.json"):
            manifest = Path(self.binary).parent / filename
            if manifest.is_file():
                value = json.loads(manifest.read_text(encoding="utf-8-sig"))
                self.build_identity = value.get("buildIdentity", value.get("sourceCommit", ""))
                if not isinstance(self.build_identity, str) or not re.fullmatch(r"[0-9a-f]{40}", self.build_identity):
                    raise ValueError("invalid server build identity")
                break
        self.logs = Path(logs).resolve()
        self.logs.mkdir(parents=True, exist_ok=True)
        self.rooms, self.last_create = {}, {}
        self.lock = threading.RLock()

    def reap(self):
        for key, room in list(self.rooms.items()):
            code = room["process"].poll()
            expired = time.monotonic() - room["heartbeat"] > 30
            if code is None and expired:
                room["process"].terminate()
                # Keep the port reserved until the OS confirms the process stopped.
                if time.monotonic() - room["heartbeat"] > 35:
                    room["process"].kill()
            if code is not None:
                log.info(json.dumps(dict(event="room_exit", room=key, exit_code=code)))
                del self.rooms[key]

    def create(self, ip, mode="BattleMode", password="", name="", creator="", max_players=None, allow_spectators=False):
        if type(allow_spectators) is not bool:
            raise ValueError("invalid spectator setting")
        if not isinstance(mode, str) or mode not in MODES:
            raise ValueError("invalid room mode")
        if not isinstance(password, str) or (password and not re.fullmatch(r"[0-9]{6}", password)):
            raise ValueError("private room passwords require six digits")
        for value, limit, punctuation in ((name, 32, " _-'"), (creator, 16, " _-'!@#$%&*()+.,:;=?[]{}~^|/")):
            if not isinstance(value, str) or len(value) > limit or any(not (c.isalnum() or c in punctuation) for c in value):
                raise ValueError("invalid room name or creator")
        if max_players is None:
            max_players = MODES[mode][1]
        if type(max_players) is not int or not 2 <= max_players <= MODES[mode][1]:
            raise ValueError("invalid player limit")
        with self.lock:
            self.reap()
            now = time.monotonic()
            if now - self.last_create.get(ip, -100) < 5:
                raise OverflowError("wait before creating another room")
            self.last_create = {k: t for k, t in self.last_create.items() if now - t < 60}
            if len(self.rooms) >= self.capacity:
                raise OverflowError("server capacity reached")
            key, token = secrets.token_hex(16), secrets.token_hex(32)
            used = {r["port"] for r in self.rooms.values()}
            port = next(p for p in range(self.first_port, self.first_port + self.capacity) if p not in used)
            directory = self.logs / key
            directory.mkdir()
            env = dict(os.environ, SB6_ROOM_ID=key, SB6_SPECTATORS="2" if allow_spectators else "0", SB6_ROOM_TOKEN=token,
                       SB6_ROOM_STATUS=str(directory / "status.json"))
            salt = secrets.token_hex(16) if password else ""
            digest = hashlib.sha256((salt + password).encode("utf-8")).hexdigest() if password else ""
            env["SB6_ROOM_PASSWORD_SALT"] = salt
            env["SB6_ROOM_PASSWORD_HASH"] = digest
            # Preserve loader/native failures that happen before Unity opens its log.
            with (directory / "launcher.log").open("ab") as launch_log:
                process = self.spawn([self.binary, "-batchmode", "-nographics", "-noaudio", "-server",
                                      "-room-mode", mode, "-room-max-players", str(max_players), "-port", str(port), "-server-idle-seconds", "60",
                                      "-logFile", str(directory / "unity.log")],
                                     cwd=str(Path(self.binary).parent), env=env,
                                     stdout=launch_log, stderr=subprocess.STDOUT)
            room = dict(id=key, mode=mode, maxPlayers=max_players, creator=creator.strip(), name=name.strip() or (creator.strip() + "'s Room" if creator.strip() else MODES[mode][0] + " " + key[:6]), uri=f"kcp://{self.host}:{port}",
                        spectatorLimit=2 if allow_spectators else 0, spectators=0, players=0, available=False, inMatch=False, requiresPassword=bool(password), process=process, port=port, token=token,
                        heartbeat=now, status=directory / "status.json", last_status=0)
            self.rooms[key] = room
            self.last_create[ip] = now
            log.info(json.dumps(dict(event="room_create", room=key, pid=process.pid, port=port)))
            return self.public(room)

    @staticmethod
    def public(room):
        result = {k: room[k] for k in ("id", "creator", "name", "uri", "players", "spectators", "spectatorLimit", "available", "inMatch", "mode", "maxPlayers", "requiresPassword")}

        result["playerNames"] = room.get("playerNames", [])
        result["activePlayers"] = room.get("activePlayers", [])
        if room.get("admin") in result["playerNames"]:
            result["creator"] = room["admin"]
        return result

    def refresh(self):
        with self.lock:
            for room in self.rooms.values():
                try:
                    modified = room["status"].stat().st_mtime_ns
                    if modified == room["last_status"]:
                        continue
                    data = json.loads(room["status"].read_text(encoding="utf-8-sig"))
                    if not hmac.compare_digest(data.get("token", ""), room["token"]):
                        continue
                    names = data.get("playerNames", [])
                    states = data.get("activePlayers", [])
                    if not isinstance(names, list) or not isinstance(states, list) or not all(
                            isinstance(n, str) and 0 < len(n) <= 16 for n in names):
                        names, states = [], []
                    names = names[:room["maxPlayers"]]
                    room.update(playerNames=names, admin=data.get("admin", ""),
                                activePlayers=[i < len(states) and states[i] is True for i in range(len(names))])
                    room.update(spectators=int(data.get("spectators", 0)), players=int(data["players"]), available=bool(data["available"]), inMatch=bool(data.get("inMatch", False)),
                                heartbeat=time.monotonic(), last_status=modified)
                except (OSError, ValueError, KeyError, TypeError):
                    pass  # Atomic status replacement can race the first read.
            self.reap()
            for key, room in self.rooms.items():
                for name in ("unity.log", "launcher.log", "events.jsonl", "metrics.jsonl"):
                    path = self.logs / key / name
                    if path.exists() and path.stat().st_size > 10_000_000:
                        # Unity holds the file open. Copy/truncate keeps its descriptor valid.
                        for i in (2, 1):
                            old = path.with_name(f"{name}.{i}")
                            if old.exists():
                                old.replace(path.with_name(f"{name}.{i + 1}"))
                        shutil.copyfile(path, path.with_name(f"{name}.1"))
                        with path.open("r+b") as stream:
                            stream.truncate(0)

    def close(self):
        with self.lock:
            processes = [r["process"] for r in self.rooms.values()]
        for process in processes:
            if process.poll() is None:
                process.terminate()
        for process in processes:
            try:
                process.wait(timeout=5)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(timeout=5)

    def prune_history(self, budget_bytes=512 * 1024 * 1024):
        # Only completed room folders created by this supervisor are eligible.
        with self.lock:
            folders = [p for p in self.logs.iterdir() if p.is_dir() and not p.is_symlink()
                       and re.fullmatch(r"[a-f0-9]{32}", p.name)
                       and p.resolve().parent == self.logs]
            sizes = {p: sum(f.stat().st_size for f in p.iterdir() if f.is_file()) for p in folders}
            total = sum(sizes.values())
            for folder in sorted(folders, key=lambda p: p.stat().st_mtime):
                if total <= budget_bytes:
                    break
                if folder.name in self.rooms:
                    continue
                shutil.rmtree(folder)
                total -= sizes[folder]
                log.info(json.dumps(dict(event="history_pruned", room=folder.name, bytes=sizes[folder])))


class ChatStore:
    """Ephemeral public channel. Names are display aliases, not verified accounts."""
    def __init__(self):
        self.sessions = {}
        self.messages = deque(maxlen=64)
        self.last_send = {}
        self.last_join = {}
        self.sequence = 0
        self.next_color = 0
        self.lock = threading.RLock()

    def prune(self, now):
        self.sessions = {k: s for k, s in self.sessions.items() if now - s["seen"] < 90}
        self.last_send = {k: state for k, state in self.last_send.items() if now - state[1] < 90}
        self.last_join = {k: t for k, t in self.last_join.items() if now - t < 90}
        while self.messages and now - self.messages[0][0] >= 300:
            self.messages.popleft()

    def join(self, ip, name):
        if not isinstance(name, str) or len(name) > 64:
            raise ValueError("invalid name")
        name = unicodedata.normalize("NFKC", name.strip())
        if not 1 <= len(name) <= 16 or any(not (c.isalnum() or c in " _-'!@#$%&*()+.,:;=?[]{}~^|/") for c in name):
            raise ValueError("invalid name")
        with self.lock:
            now = time.monotonic()
            self.prune(now)
            if len(self.sessions) >= 4096 or sum(s["ip"] == ip for s in self.sessions.values()) >= 8 or now - self.last_join.get(ip, -100) < 0.75:
                raise OverflowError("chat busy")
            self.last_join[ip] = now
            token = secrets.token_hex(32)
            self.next_color += 1
            self.sessions[token] = dict(ip=ip, name=name, seen=now, colorIndex=self.next_color)
            return dict(token=token, colorIndex=self.next_color, messages=[m for _, m in self.messages])

    def session(self, ip, token, now):
        self.prune(now)
        session = self.sessions.get(token) if isinstance(token, str) else None
        if session is None or session["ip"] != ip:
            raise PermissionError("chat session expired")
        session["seen"] = now
        return session

    def poll(self, ip, token, after, away=False):
        with self.lock:
            now = time.monotonic()
            visitor = self.session(ip, token, now)
            visitor["away"] = away
            # Only browsers poll. Keep the presence lease shorter than the chat session.
            waiting = [dict(name=s["name"], active=not s.get("away", False))
                       for s in self.sessions.values() if now - s["seen"] < 3]
            return dict(messages=[m for _, m in self.messages if m["id"] > after], waiting=waiting)

    def send(self, ip, token, text, nonce=""):
        if not isinstance(nonce, str) or (nonce and not re.fullmatch(r"[0-9a-f]{32}", nonce)):
            raise ValueError("invalid message nonce")
        if not isinstance(text, str) or len(text) > 512:
            raise ValueError("invalid message")
        text = "".join(" " if c.isspace() else "" if unicodedata.category(c) in ("Cc", "Cf", "Cs") else c for c in text)
        # Match the client's UTF-16 limit without cutting a surrogate pair.
        text = text.encode("utf-16-le")[:256].decode("utf-16-le", errors="ignore").strip()
        if not text:
            raise ValueError("empty message")
        with self.lock:
            now = time.monotonic()
            session = self.session(ip, token, now)
            if nonce:
                for _, previous in self.messages:
                    if previous.get("nonce") == nonce and previous["sender"] == session["name"]:
                        return dict(ok=True, message=previous)
            credits, last = self.last_send.get(ip, (4.0, now))
            credits = min(4.0, credits + max(0, now - last) / 0.25)
            self.last_send[ip] = (credits, now)
            if credits < 1:
                raise OverflowError("wait before sending again")
            self.last_send[ip] = (credits - 1, now)
            self.sequence += 1
            message = dict(id=self.sequence, sender=session["name"], text=text, nonce=nonce, colorIndex=session["colorIndex"])
            self.messages.append((now, message))
            return dict(ok=True, message=message)


class CommunityStore:
    """Stages published by players. Survives releases: it lives beside this file, never inside server/.

    Nothing here depends on the game protocol or build. A code is kept exactly as it was published,
    so every version of the game, older or newer, reads the same list. Players are anonymous: the game
    makes a random key, and only its hash is stored."""
    LIMIT = 20
    PAGE = 12
    CODE = 65536
    TEXT = 196608
    NAME = 16
    LETTERS = "23456789ABCDEFGHJKMNPQRSTUVWXYZ"  # Without the ones that look alike.
    KINDS = {"battle": "SB6-", "adventure": "SB6A-"}
    RUN_SECONDS = 7 * 86400
    TOTAL_BYTES = 1024 * 1024 * 1024
    SORTS = {
        "hot": "(likes * 4.0 + plays) / ((:now - created) / 86400.0 + 2) DESC, created DESC",
        "new": "created DESC",
        "likes": "likes DESC, plays DESC, created DESC",
        "plays": "plays DESC, likes DESC, created DESC",
        # Few attempts say nothing about a stage, so those come last.
        "hard": "(plays >= 5) DESC, clears * 1.0 / MAX(plays, 1), plays DESC, created DESC",
        "easy": "(plays >= 5) DESC, clears * 1.0 / MAX(plays, 1) DESC, plays DESC, created DESC",
        "random": "((serial * 7919 + :seed) * 104729) % 1000003, serial"}
    SHOWS = {
        "all": "", "mine": "owner = :player",
        "liked": "EXISTS (SELECT 1 FROM marks m WHERE m.stage = stages.id AND m.player = :player AND m.liked)",
        "unplayed": "NOT EXISTS (SELECT 1 FROM marks m WHERE m.stage = stages.id AND m.player = :player AND m.played)",
        "uncleared": "kind = 'adventure' AND NOT EXISTS (SELECT 1 FROM marks m WHERE m.stage = stages.id AND m.player = :player AND m.cleared)"}

    def __init__(self, folder):
        self.folder = Path(folder)
        self.folder.mkdir(parents=True, exist_ok=True)
        self.lock = threading.RLock()
        self.buckets = {}
        self.next_backup = 0
        self.db = sqlite3.connect(self.folder / "stages.db", check_same_thread=False, isolation_level=None, timeout=5)
        self.db.row_factory = sqlite3.Row
        self.db.executescript("""
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            BEGIN IMMEDIATE;
            CREATE TABLE IF NOT EXISTS stages (
                serial INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE, owner TEXT NOT NULL, author TEXT NOT NULL,
                name TEXT NOT NULL, search TEXT NOT NULL, kind TEXT NOT NULL, code TEXT NOT NULL, digest TEXT NOT NULL UNIQUE,
                parts INTEGER NOT NULL, created INTEGER NOT NULL, likes INTEGER NOT NULL DEFAULT 0, plays INTEGER NOT NULL DEFAULT 0,
                clears INTEGER NOT NULL DEFAULT 0, best INTEGER NOT NULL DEFAULT 0, bestName TEXT NOT NULL DEFAULT '',
                reports INTEGER NOT NULL DEFAULT 0, hidden INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX IF NOT EXISTS stages_owner ON stages(owner);
            CREATE TABLE IF NOT EXISTS marks (
                stage TEXT NOT NULL, player TEXT NOT NULL, liked INTEGER NOT NULL DEFAULT 0, played INTEGER NOT NULL DEFAULT 0,
                cleared INTEGER NOT NULL DEFAULT 0, best INTEGER NOT NULL DEFAULT 0, reported INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (stage, player)) WITHOUT ROWID;
            CREATE INDEX IF NOT EXISTS marks_player ON marks(player);
            CREATE TABLE IF NOT EXISTS runs (
                token TEXT PRIMARY KEY, stage TEXT NOT NULL, player TEXT NOT NULL, started REAL NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS banned (player TEXT PRIMARY KEY) WITHOUT ROWID;
            COMMIT;
        """)

    def close(self):
        with self.lock:
            self.db.close()

    # ----- Safety -----

    def spend(self, ip, what, burst, every):
        """A bucket for each address, only in memory. Addresses are never written down."""
        with self.lock:
            now = time.monotonic()
            if len(self.buckets) > 20000:
                self.buckets = {k: v for k, v in self.buckets.items() if now - v[1] < 3600}
            credits, last = self.buckets.get((ip, what), (float(burst), now))
            credits = min(float(burst), credits + (now - last) / every)
            if credits < 1:
                self.buckets[(ip, what)] = (credits, now)
                raise OverflowError("slow down")
            self.buckets[(ip, what)] = (credits - 1, now)

    @staticmethod
    def player(key, required=True):
        if isinstance(key, str) and re.fullmatch(r"[0-9a-f]{64}", key):
            return hashlib.sha256(b"sb6-player:" + key.encode()).hexdigest()
        if required:
            raise PermissionError("player key required")
        return ""

    @classmethod
    def clean(cls, name):
        if not isinstance(name, str) or len(name) > 256:
            raise ValueError("name")
        name = unicodedata.normalize("NFKC", name)
        name = "".join(" " if c.isspace() else c for c in name if (c.isspace() or unicodedata.category(c)[0] in "LNPSM") and c not in "<>\\")
        name = " ".join(name.split())
        while len(name.encode("utf-16-le")) > cls.NAME * 2:  # The game counts UTF-16 units.
            name = name[:-1]
        if not name.strip():
            raise ValueError("name")
        return name.strip()

    @staticmethod
    def fold(text):
        text = unicodedata.normalize("NFKD", text.casefold())
        return "".join(c for c in text if not unicodedata.combining(c) or c in "\u3099\u309a")

    @classmethod
    def short(cls, text):
        """An ID as people type it: any case, with or without the dash."""
        text = re.sub(r"[\s\-#]", "", text).upper()
        return text if len(text) == 6 and all(c in cls.LETTERS for c in text) else ""

    @classmethod
    def read(cls, kind, code):
        """Checks the envelope only. What the pieces mean is the business of the game."""
        prefix = cls.KINDS.get(kind)
        if prefix is None or not isinstance(code, str) or len(code) > cls.CODE or not code.startswith(prefix):
            raise ValueError("code")
        try:
            unzip = zlib.decompressobj(-15)
            text = unzip.decompress(base64.b64decode(code[len(prefix):], validate=True), cls.TEXT + 1)
            if len(text) > cls.TEXT or not unzip.eof:
                raise ValueError("code")
            value = json.loads(text.decode("utf-8"))
        except (binascii.Error, zlib.error, UnicodeError, RecursionError, ValueError):
            raise ValueError("code") from None
        stages = value.get("stages") if kind == "adventure" and isinstance(value, dict) else [value]
        if not isinstance(stages, list) or not 1 <= len(stages) <= 64 \
                or any(not isinstance(s, dict) or not isinstance(s.get("wallCells"), str) or not s["wallCells"] for s in stages):
            raise ValueError("code")
        # The same drawing under another name is still the same drawing.
        labels = {"id", "name", "modified", "adventure", "version", "community"}
        drawing = [{k: v for k, v in s.items() if k not in labels} for s in stages]
        digest = hashlib.sha256((kind + json.dumps(drawing, sort_keys=True)).encode("utf-8")).hexdigest()
        return len(stages), digest

    # ----- Reading -----

    COLUMNS = "id, owner, author, name, kind, code, parts, created, likes, plays, clears, best, bestName"

    def public(self, row, player):
        mark = self.db.execute("SELECT * FROM marks WHERE stage = ? AND player = ?", (row["id"], player)).fetchone() if player else None
        result = {key: row[key] for key in ("id", "author", "name", "kind", "code", "parts", "created", "likes", "plays", "clears", "best", "bestName")}
        result.update(authorId=hashlib.sha256(b"sb6-author:" + row["owner"].encode()).hexdigest()[:16],
                      mine=bool(player) and row["owner"] == player, liked=bool(mark and mark["liked"]), played=bool(mark and mark["played"]),
                      cleared=bool(mark and mark["cleared"]), myBest=mark["best"] if mark else 0)
        return result

    def find(self, stage, player="", hidden=False):
        row = self.db.execute("SELECT * FROM stages WHERE id = ?", (self.short(stage),)).fetchone()
        if row is None or row["hidden"] and not hidden and row["owner"] != player:
            raise KeyError("stage")
        return row

    def get(self, key, stage):
        with self.lock:
            player = self.player(key, required=False)
            return dict(stage=self.public(self.find(stage, player), player))

    def list(self, key, *, kind="", sort="hot", show="all", query="", author="", page=0, seed=0):
        if kind and kind not in self.KINDS or sort not in self.SORTS or show not in self.SHOWS or not 0 <= page <= 100000 or len(query) > 64:
            raise ValueError("list")
        player = self.player(key, required=False)
        values = dict(player=player, now=int(time.time()), seed=seed % 1000003)
        where = ["(hidden = 0 OR owner = :player)" if show == "mine" else "hidden = 0"]
        if kind:
            where.append("kind = :kind")
            values["kind"] = kind
        if self.SHOWS[show]:
            where.append(self.SHOWS[show])
        with self.lock:
            if author:
                owners = [row[0] for row in self.db.execute("SELECT DISTINCT owner FROM stages")
                          if hashlib.sha256(b"sb6-author:" + row[0].encode()).hexdigest()[:16] == author]
                where.append("owner = :author")
                values["author"] = owners[0] if owners else ""
            words = self.fold(query).split()[:6]
            for index, word in enumerate(words):
                where.append(f"instr(search, :word{index}) > 0")
                values[f"word{index}"] = word
            first = "id = :short DESC, " if self.short(query) else ""
            if first:
                # A typed ID always finds its stage, whatever the filters say.
                values["short"] = self.short(query)
                where = ["hidden = 0 AND (id = :short OR (" + " AND ".join(where) + "))"]
            matching = " AND ".join(where)
            total = self.db.execute(f"SELECT COUNT(*) FROM stages WHERE {matching}", values).fetchone()[0]
            values.update(size=self.PAGE, skip=page * self.PAGE)
            rows = self.db.execute(f"SELECT {self.COLUMNS} FROM stages WHERE {matching} ORDER BY {first}{self.SORTS[sort]} LIMIT :size OFFSET :skip", values).fetchall()
            mine = self.db.execute("SELECT COUNT(*) FROM stages WHERE owner = ?", (player,)).fetchone()[0] if player else 0
            return dict(total=total, page=page, pageSize=self.PAGE, mine=mine, limit=self.LIMIT, stages=[self.public(row, player) for row in rows])

    # ----- Writing -----

    def change(self, work):
        """Runs a group of statements that counts as a whole or not at all."""
        with self.lock:
            self.db.execute("BEGIN IMMEDIATE")
            try:
                result = work()
                self.db.execute("COMMIT")
                return result
            except BaseException:
                self.db.execute("ROLLBACK")
                raise

    def mark(self, stage, player):
        self.db.execute("INSERT OR IGNORE INTO marks (stage, player) VALUES (?, ?)", (stage, player))
        return self.db.execute("SELECT * FROM marks WHERE stage = ? AND player = ?", (stage, player)).fetchone()

    def publish(self, key, data):
        player = self.player(key)
        name, author, kind, code = self.clean(data.get("name")), self.clean(data.get("author")), data.get("kind"), data.get("code")
        parts, digest = self.read(kind, code)
        proof = data.get("proof", 0)
        # The game only offers this after its maker beat every stage in one go.
        if kind == "adventure" and (type(proof) is not int or not 1000 <= proof <= 360000000):
            raise ValueError("proof")

        def work():
            if self.db.execute("SELECT 1 FROM banned WHERE player = ?", (player,)).fetchone():
                raise CommunityRefusal(403, "blocked")
            same = self.db.execute("SELECT * FROM stages WHERE digest = ?", (digest,)).fetchone()
            if same is not None:
                if same["owner"] == player and same["name"] == name:  # The answer to the first try got lost.
                    return dict(stage=self.public(same, player))
                raise CommunityRefusal(409, "duplicate")
            if self.db.execute("SELECT COUNT(*) FROM stages WHERE owner = ?", (player,)).fetchone()[0] >= self.LIMIT:
                raise CommunityRefusal(409, "full")
            if self.db.execute("SELECT COALESCE(SUM(LENGTH(code)), 0) FROM stages").fetchone()[0] + len(code) > self.TOTAL_BYTES:
                raise CommunityRefusal(503, "storage")
            for _ in range(50):
                stage = "".join(secrets.choice(self.LETTERS) for _ in range(6))
                if not self.db.execute("SELECT 1 FROM stages WHERE id = ?", (stage,)).fetchone():
                    break
            else:
                raise CommunityRefusal(503, "storage")
            self.db.execute("INSERT INTO stages (id, owner, author, name, search, kind, code, digest, parts, created) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                            (stage, player, author, name, self.fold(name + "\n" + author), kind, code, digest, parts, int(time.time())))
            return dict(stage=self.public(self.find(stage), player))
        return self.change(work)

    def like(self, key, stage, liked):
        player = self.player(key)
        if type(liked) is not bool:
            raise ValueError("liked")

        def work():
            row = self.find(stage, player)
            if row["owner"] == player:
                raise CommunityRefusal(409, "own")
            before = self.mark(row["id"], player)["liked"]
            if before != liked:
                self.db.execute("UPDATE marks SET liked = ? WHERE stage = ? AND player = ?", (int(liked), row["id"], player))
                self.db.execute("UPDATE stages SET likes = likes + ? WHERE id = ?", (1 if liked else -1, row["id"]))
            return dict(stage=self.public(self.find(stage, player), player))
        return self.change(work)

    def start(self, key, stage):
        player = self.player(key)

        def work():
            row = self.find(stage, player)
            now = time.time()
            self.db.execute("DELETE FROM runs WHERE started < ?", (now - self.RUN_SECONDS,))
            # One open run for each player and stage.
            self.db.execute("DELETE FROM runs WHERE stage = ? AND player = ?", (row["id"], player))
            token = secrets.token_hex(16)
            self.db.execute("INSERT INTO runs VALUES (?, ?, ?, ?)", (token, row["id"], player, now))
            self.mark(row["id"], player)
            self.db.execute("UPDATE marks SET played = played + 1 WHERE stage = ? AND player = ?", (row["id"], player))
            self.db.execute("UPDATE stages SET plays = plays + 1 WHERE id = ?", (row["id"],))
            return dict(run=token)
        return self.change(work)

    def clear(self, key, stage, run, best, name):
        """best is in thousandths of a second, or 0 when the run did not begin at the first stage."""
        player, name = self.player(key), self.clean(name)
        if type(best) is not int or best < 0 or not isinstance(run, str):
            raise ValueError("clear")

        def work():
            row = self.find(stage, player)
            started = self.db.execute("SELECT started FROM runs WHERE token = ? AND stage = ? AND player = ?", (run, row["id"], player)).fetchone()
            if started is None or row["kind"] != "adventure":
                raise CommunityRefusal(409, "run")
            self.db.execute("DELETE FROM runs WHERE token = ?", (run,))
            mark = self.mark(row["id"], player)
            # Nobody plays faster than the clock on the wall.
            taken = (time.time() - started["started"]) * 1000 + 3000
            fair = best if best >= 1000 * row["parts"] and best <= taken else 0
            record = fair > 0 and (row["best"] == 0 or fair < row["best"])
            own = fair if fair and (mark["best"] == 0 or fair < mark["best"]) else mark["best"]
            self.db.execute("UPDATE marks SET cleared = cleared + 1, best = ? WHERE stage = ? AND player = ?", (own, row["id"], player))
            self.db.execute("UPDATE stages SET clears = clears + 1 WHERE id = ?", (row["id"],))
            if record:
                self.db.execute("UPDATE stages SET best = ?, bestName = ? WHERE id = ?", (fair, name, row["id"]))
            return dict(record=record, stage=self.public(self.find(stage, player), player))
        return self.change(work)

    def report(self, key, stage):
        player = self.player(key)

        def work():
            row = self.find(stage, player)
            if row["owner"] == player:
                raise CommunityRefusal(409, "own")
            if not self.mark(row["id"], player)["reported"]:
                self.db.execute("UPDATE marks SET reported = 1 WHERE stage = ? AND player = ?", (row["id"], player))
                # Out of the list until somebody looks at it, unless many more people like it.
                self.db.execute("UPDATE stages SET reports = reports + 1, hidden = (hidden OR (reports + 1 >= 5 AND reports + 1 > likes)) WHERE id = ?", (row["id"],))
            return dict(ok=True)
        return self.change(work)

    def remove(self, key, stage):
        player = self.player(key)

        def work():
            row = self.find(stage, player)
            if row["owner"] != player:
                raise PermissionError("not yours")
            self.erase(row["id"])
            return dict(ok=True)
        return self.change(work)

    def erase(self, stage):
        for table, column in (("stages", "id"), ("marks", "stage"), ("runs", "stage")):
            self.db.execute(f"DELETE FROM {table} WHERE {column} = ?", (stage,))

    # ----- Upkeep -----

    def backup(self):
        """One copy for each day of the week."""
        if time.monotonic() < self.next_backup:
            return
        self.next_backup = time.monotonic() + 6 * 3600
        target = self.folder / "backup" / f"{time.gmtime().tm_wday}.db"
        target.parent.mkdir(exist_ok=True)
        fresh = target.with_suffix(".new")
        fresh.unlink(missing_ok=True)
        source, copy = sqlite3.connect(self.folder / "stages.db", timeout=5), sqlite3.connect(fresh)
        try:
            source.backup(copy)
        finally:
            copy.close()
            source.close()
        fresh.replace(target)

    def admin(self, action, stage=""):
        """For the person who runs the server: python3 supervisor.py community reported|remove|restore|ban [ID]"""
        def work():
            if action == "reported":
                rows = self.db.execute("SELECT * FROM stages WHERE reports > 0 ORDER BY hidden DESC, reports DESC LIMIT 100")
                return [f"{r['id']}  reports {r['reports']}  likes {r['likes']}  {'HIDDEN' if r['hidden'] else 'listed'}  {r['name']}  by {r['author']}" for r in rows]
            row = self.find(stage, hidden=True)
            if action == "remove":
                self.erase(row["id"])
            elif action == "restore":
                self.db.execute("UPDATE stages SET hidden = 0, reports = 0 WHERE id = ?", (row["id"],))
                self.db.execute("UPDATE marks SET reported = 0 WHERE stage = ?", (row["id"],))
            elif action == "ban":
                self.db.execute("INSERT OR IGNORE INTO banned VALUES (?)", (row["owner"],))
                for own in self.db.execute("SELECT id FROM stages WHERE owner = ?", (row["owner"],)).fetchall():
                    self.erase(own["id"])
            else:
                raise ValueError("action")
            return [f"{action}: {row['id']}  {row['name']}"]
        return self.change(work)


class CommunityRefusal(Exception):
    def __init__(self, code, reason):
        super().__init__(reason)
        self.code = code


class Server(ThreadingHTTPServer):
    daemon_threads = True

    def __init__(self, address, pool, community=None):
        self.pool = pool
        self.chat = ChatStore()
        self.community = community
        super().__init__(address, Handler)


class Handler(BaseHTTPRequestHandler):
    def setup(self):
        super().setup()
        self.connection.settimeout(5)

    def log_message(self, *_args):
        pass

    def reply(self, code, body):
        data = json.dumps(body).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def visitor(self):
        """The address behind the proxy. Only the proxy on this machine may name another one."""
        address = self.client_address[0]
        try:
            peer = ipaddress.ip_address(address)
            if peer.is_loopback:
                peer = ipaddress.ip_address(self.headers.get("CF-Connecting-IP", address).strip())
            # One home has a whole block of new addresses.
            return str(ipaddress.ip_network(f"{peer}/64", strict=False)) if peer.version == 6 else str(peer)
        except ValueError:
            return address

    def community(self, method):
        store, ip, key = self.server.community, self.visitor(), self.headers.get("X-Player-Key", "")
        if store is None:
            return self.reply(503, {"error": "storage"})
        url = urlsplit(self.path)
        parts = url.path.strip("/").split("/")[1:]
        try:
            if method == "GET" and parts == ["stages"]:
                store.spend(ip, "read", 40, 0.25)
                query = {k: v[0] for k, v in parse_qs(url.query).items()}
                return self.reply(200, store.list(key, kind=query.get("kind", ""), sort=query.get("sort", "hot"), show=query.get("show", "all"),
                    query=query.get("q", ""), author=query.get("author", ""), page=int(query.get("page", "0")), seed=int(query.get("seed", "0"))))
            if method == "GET" and len(parts) == 2 and parts[0] == "stages":
                store.spend(ip, "read", 40, 0.25)
                return self.reply(200, store.get(key, parts[1]))
            if method != "POST" or parts != ["publish"] and (len(parts) != 3 or parts[0] != "stages"):
                raise KeyError("path")
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= 73728:
                raise ValueError("size")
            data = json.loads(self.rfile.read(length).decode("utf-8"))
            if not isinstance(data, dict):
                raise ValueError("body")
            if parts == ["publish"]:
                store.spend(ip, "publish", 25, 600)
                return self.reply(200, store.publish(key, data))
            store.spend(ip, "write", 30, 1)
            stage, action = parts[1:]
            if action == "like": return self.reply(200, store.like(key, stage, data.get("liked")))
            if action == "start": return self.reply(200, store.start(key, stage))
            if action == "clear": return self.reply(200, store.clear(key, stage, data.get("run"), data.get("best"), data.get("player")))
            if action == "report": return self.reply(200, store.report(key, stage))
            if action == "delete": return self.reply(200, store.remove(key, stage))
            raise KeyError("action")
        except CommunityRefusal as refusal:
            self.reply(refusal.code, {"error": str(refusal)})
        except PermissionError:
            self.reply(403, {"error": "player"})
        except OverflowError:
            self.reply(429, {"error": "slow"})
        except KeyError:
            self.reply(404, {"error": "missing"})
        except (ValueError, UnicodeError, RecursionError):
            self.reply(400, {"error": "invalid"})
        except sqlite3.Error:
            log.exception("community storage failed")
            self.reply(503, {"error": "storage"})

    def do_GET(self):
        path = urlsplit(self.path).path
        if path.startswith("/community/"):
            return self.community("GET")
        if path == "/chat":
            try:
                query = parse_qs(urlsplit(self.path).query)
                after = int(query.get("after", ["0"])[0])
                if after < 0: raise ValueError()
                return self.reply(200, self.server.chat.poll(self.client_address[0], self.headers.get("X-Chat-Token", ""), after, query.get("away") == ["1"]))
            except PermissionError:
                return self.reply(401, {"error": "chat session expired"})
            except ValueError:
                return self.reply(400, {"error": "invalid cursor"})
        self.server.pool.refresh()
        with self.server.pool.lock:
            if path == "/health":
                return self.reply(200, {"ok": True, "protocol": PROTOCOL, "buildIdentity": self.server.pool.build_identity, "capacity": self.server.pool.capacity})
            if path == "/rooms":
                rooms = [self.server.pool.public(r) for r in self.server.pool.rooms.values()]
                return self.reply(200, {"rooms": rooms})
            if re.fullmatch(r"/invite/[0-9a-f]{32}", path) and path[8:] in self.server.pool.rooms:
                self.send_response(302)
                local = self.server.pool.host in ("127.0.0.1", "localhost", "::1")
                secret = path[8:] + (":" + str(self.server.server_port) if local else "")
                self.send_header("Location", "sb6://join/" + secret)
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                return
            if path.startswith("/rooms/"):
                room = self.server.pool.rooms.get(path.split("/")[-1])
                if room:
                    return self.reply(200, self.server.pool.public(room))
        self.reply(404, {"error": "room not found"})

    def do_POST(self):
        if self.path.startswith("/community/"):
            return self.community("POST")
        if self.path not in ("/rooms", "/chat", "/chat/session"):
            return self.reply(404, {"error": "not found"})
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= 4096:
                raise ValueError()
            data = json.loads(self.rfile.read(length).decode("utf-8"))
            if data.get("protocol") != PROTOCOL or data.get("buildIdentity") != self.server.pool.build_identity:
                return self.reply(409, {"error": "incompatible build or protocol"})
            if self.path == "/chat/session":
                return self.reply(200, self.server.chat.join(self.client_address[0], data.get("name")))
            if self.path == "/chat":
                return self.reply(200, self.server.chat.send(self.client_address[0], data.get("token"), data.get("text"), data.get("nonce", "")))
            private = data.get("isPrivate", False)
            password = data.get("password", "") if private else ""
            if not isinstance(private, bool) or (private and not re.fullmatch(r"[0-9]{6}", password if isinstance(password, str) else "")):
                raise ValueError("private room passwords require six digits")
            room = self.server.pool.create(self.client_address[0], data.get("mode", "BattleMode"), password, data.get("name", ""), data.get("creator", ""), data.get("maxPlayers"), data.get("allowSpectators", False))
            self.reply(202, room)
        except PermissionError:
            self.reply(401, {"error": "chat session expired"})
        except OverflowError as error:
            self.reply(429, {"error": str(error)})
        except (ValueError, AttributeError, UnicodeError):
            self.reply(400, {"error": "invalid request"})
        except OSError:
            log.exception("room launch failed")
            self.reply(503, {"error": "room launch failed"})


def open_community(server, folder, stopping, retry=30):
    while not stopping.is_set():
        try:
            server.community = CommunityStore(folder)
            log.info("community storage ready")
            return
        except (OSError, sqlite3.Error):
            log.exception("community storage unavailable")
        stopping.wait(retry)


def main():
    if sys.argv[1:2] == ["community"]:
        store = CommunityStore(Path(__file__).resolve().parent / "community")
        print("\n".join(store.admin(*sys.argv[2:4])) or "nothing")
        return store.close()
    parser = argparse.ArgumentParser()
    parser.add_argument("--binary", required=True)
    parser.add_argument("--host", required=True, help="Client-reachable KCP address")
    parser.add_argument("--bind", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8080)
    parser.add_argument("--first-port", type=int, default=7777)
    parser.add_argument("--capacity", type=int, default=3)
    parser.add_argument("--logs", default="logs")
    parser.add_argument("--community", default=str(Path(__file__).resolve().parent / "community"), help="Folder of the published stages")
    parser.add_argument("--stop-file", help="Local launcher stop request file")
    args = parser.parse_args()
    if not 1 <= args.capacity <= 32 or not 1 <= args.first_port <= 65536 - args.capacity:
        parser.error("invalid capacity/port range")
    Path(args.logs).mkdir(parents=True, exist_ok=True)
    handler = RotatingFileHandler(Path(args.logs) / "supervisor.log", maxBytes=5_000_000, backupCount=3, encoding="utf-8")
    logging.Formatter.converter = time.gmtime
    logging.basicConfig(level=logging.INFO, handlers=[handler, logging.StreamHandler()],
                        format="%(asctime)sZ %(levelname)s %(message)s")
    pool = RoomPool(args.binary, args.host, first_port=args.first_port, capacity=args.capacity, logs=args.logs)
    stopping = threading.Event()
    server = Server((args.bind, args.port), pool)
    # Rooms must still open when the list of stages cannot, or while a slow disk is still opening it.
    threading.Thread(target=open_community, args=(server, args.community, stopping), daemon=True).start()
    def monitor():
        next_report = 0
        next_prune = 0
        while not stopping.wait(1):
            try:
                pool.refresh()
                if time.monotonic() >= next_prune:
                    next_prune = time.monotonic() + 60
                    pool.prune_history()
                    if server.community is not None:
                        server.community.backup()
                if time.monotonic() >= next_report:
                    next_report = time.monotonic() + 10
                    memory = {}
                    if Path("/proc/meminfo").exists():
                        memory = {line.split(":")[0]: int(line.split()[1])
                                  for line in Path("/proc/meminfo").read_text(encoding="utf-8").splitlines()}
                    with pool.lock:
                        count = len(pool.rooms)
                    log.info(json.dumps(dict(event="host_metrics", rooms=count,
                        load1=os.getloadavg()[0] if hasattr(os, "getloadavg") else None,
                        availableMiB=memory["MemAvailable"] / 1024 if "MemAvailable" in memory else None,
                        diskFreeGiB=shutil.disk_usage(pool.logs).free / 1073741824)))
            except (OSError, sqlite3.Error):
                log.exception("supervisor monitoring failed")
    threading.Thread(target=monitor, daemon=True).start()
    def stop(*_args):
        raise KeyboardInterrupt()
    signal.signal(signal.SIGTERM, stop)
    try:
        with server:
            log.info("room service ready capacity=%s", args.capacity)
            server.timeout = 1
            while not args.stop_file or not Path(args.stop_file).exists():
                server.handle_request()
    except KeyboardInterrupt:
        pass
    finally:
        stopping.set()
        pool.close()


if __name__ == "__main__":
    main()
