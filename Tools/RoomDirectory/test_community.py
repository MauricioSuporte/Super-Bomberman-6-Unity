import base64
import json
from pathlib import Path
import sqlite3
import tempfile
import threading
import time
import unittest
from unittest.mock import patch
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import Request, urlopen
import zlib

from supervisor import CommunityRefusal, CommunityStore, RoomPool, Server, open_community

ANA, BIA, CAIO = "a" * 64, "b" * 64, "c" * 64


def pack(kind, value):
    zipper = zlib.compressobj(wbits=-15)
    data = zipper.compress(json.dumps(value).encode()) + zipper.flush()
    return CommunityStore.KINDS[kind] + base64.b64encode(data).decode()


def drawing(seed=0, **more):
    return dict(version=1, id="x", name="y", wallCells=str(seed).rjust(143, "."), **more)


def entry(name="Fase", kind="battle", seed=0, author="ANA", parts=2, **more):
    value = drawing(seed) if kind == "battle" else dict(version=1, stages=[drawing(seed), *[drawing(9)] * (parts - 1)])
    return dict(dict(name=name, author=author, kind=kind, code=pack(kind, value), proof=60000 if kind == "adventure" else 0), **more)


class CommunityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.store = CommunityStore(Path(self.temp.name) / "community")

    def tearDown(self):
        self.store.close()
        self.temp.cleanup()

    def add(self, key=ANA, **values):
        return self.store.publish(key, entry(**values))["stage"]

    def refused(self, reason, work):
        with self.assertRaises(CommunityRefusal) as refusal: work()
        self.assertEqual(reason, str(refusal.exception))

    def test_published_code_returns_untouched_with_everything_the_list_shows(self):
        data = entry("  Ilha\u202e <b>do</b>  Fogo muito longa", kind="adventure", parts=4)
        stage = self.store.publish(ANA, data)["stage"]
        self.assertEqual(data["code"], stage["code"])
        self.assertEqual("Ilha bdo/b Fogo", stage["name"])
        self.assertRegex(stage["id"], r"\A[2-9A-HJKMNP-Z]{6}\Z")
        self.assertEqual((4, 0, 0, 0, 0, ""), tuple(stage[k] for k in ("parts", "likes", "plays", "clears", "best", "bestName")))
        self.assertAlmostEqual(time.time(), stage["created"], delta=5)
        self.assertTrue(stage["mine"])
        text = json.dumps(self.store.list(BIA))
        self.assertNotIn(ANA, text)
        self.assertNotIn(self.store.player(ANA), text)

    def test_twenty_for_each_player_and_removing_makes_room(self):
        stages = [self.add(seed=i) for i in range(20)]
        self.refused("full", lambda: self.add(seed=20))
        self.add(BIA, seed=20)
        self.store.remove(ANA, stages[3]["id"])
        self.add(seed=21)
        self.assertEqual(20, self.store.list(ANA, show="mine")["mine"])

    def test_adventure_needs_the_proof_of_its_maker(self):
        for proof in (0, None, "60000", True, -5):
            with self.assertRaises(ValueError): self.add(kind="adventure", proof=proof)
        self.add(kind="adventure")
        self.add(kind="battle")  # Battles have nothing to finish.

    def test_the_same_drawing_is_published_once(self):
        first = self.add(name="Uma")
        self.assertEqual(first["id"], self.add(name="Uma")["id"])  # A repeated request after a lost answer.
        self.refused("duplicate", lambda: self.add(name="Outra"))
        self.refused("duplicate", lambda: self.add(BIA, name="Uma"))

    def test_broken_and_exploding_codes_are_refused(self):
        bomb = zlib.compressobj(wbits=-15)
        huge = "SB6-" + base64.b64encode(bomb.compress(b"a" * 5_000_000) + bomb.flush()).decode()
        for code in (None, 5, "", "SB6-", "SB6-!!!", "SB6-AAAA", "hello", huge, pack("battle", [1]), pack("battle", dict(wallCells="")), "SB6-" + "A" * 70000):
            with self.assertRaises(ValueError): self.store.publish(ANA, dict(entry(), code=code))
        for stages in ([], [5], {}, None, [drawing()] * 65):
            with self.assertRaises(ValueError): self.store.publish(ANA, dict(entry(kind="adventure"), code=pack("adventure", dict(stages=stages))))
        for name in ("", "   ", None, "\u202e", "<>"):
            with self.assertRaises(ValueError): self.add(name=name)

    def test_codes_of_future_versions_are_kept(self):
        code = pack("battle", drawing(1, newThing=dict(a=1), futureCells="zz") | dict(version=9))
        stage = self.store.publish(ANA, dict(entry(), code=code))["stage"]
        self.assertEqual(code, self.store.get("", stage["id"])["stage"]["code"])

    def test_likes_count_once_and_never_your_own(self):
        stage = self.add()["id"]
        self.refused("own", lambda: self.store.like(ANA, stage, True))
        for _ in range(3): self.assertEqual(1, self.store.like(BIA, stage, True)["stage"]["likes"])
        self.store.like(CAIO, stage, True)
        for _ in range(3): self.assertEqual(1, self.store.like(BIA, stage, False)["stage"]["likes"])
        self.assertFalse(self.store.get(BIA, stage)["stage"]["liked"])
        self.assertTrue(self.store.get(CAIO, stage)["stage"]["liked"])

    def test_plays_clears_and_the_best_time(self):
        stage = self.add(kind="adventure")["id"]
        with patch("supervisor.time.time", return_value=1000.0): slow, left = self.store.start(BIA, stage)["run"], self.store.start(CAIO, stage)["run"]
        with patch("supervisor.time.time", return_value=1100.0):
            answer = self.store.clear(BIA, stage, slow, 90000, "BIA")
            self.assertTrue(answer["record"])
            self.refused("run", lambda: self.store.clear(BIA, stage, slow, 50000, "BIA"))
            self.refused("run", lambda: self.store.clear(BIA, stage, left, 50000, "BIA"))
            run = self.store.start(CAIO, stage)["run"]
        with patch("supervisor.time.time", return_value=1200.0):
            result = self.store.clear(CAIO, stage, run, 80000, "CAIO")["stage"]
        self.assertEqual((3, 2, 80000, "CAIO", 80000), tuple(result[k] for k in ("plays", "clears", "best", "bestName", "myBest")))
        self.assertEqual(90000, self.store.get(BIA, stage)["stage"]["myBest"])

    def test_impossible_times_count_as_a_clear_but_not_as_a_record(self):
        stage = self.add(kind="adventure")["id"]
        for best in (0, 1, 1999, 400000):  # Not from the first stage, too fast for two stages, and longer than the wall clock.
            result = self.store.clear(BIA, stage, self.store.start(BIA, stage)["run"], best, "BIA")
            self.assertFalse(result["record"])
        self.assertEqual((4, 4, 0, ""), tuple(result["stage"][k] for k in ("plays", "clears", "best", "bestName")))
        run = self.store.start(BIA, stage)["run"]
        for best in (-1, "5", None, 2.5, True):
            with self.assertRaises(ValueError): self.store.clear(BIA, stage, run, best, "BIA")

    def test_search_ignores_case_and_accents_and_finds_ids_and_authors(self):
        ilha = self.add(name="Ilha Vulcão", author="ZÉ")
        self.add(BIA, name="ゲレンデ", author="BIA", seed=1)
        def names(query, **more): return [s["name"] for s in self.store.list("", query=query, **more)["stages"]]
        for query in ("vulcao", "ILHA", "ze", "ze ilha", ilha["id"], ilha["id"].lower(), f" {ilha['id'][:3]}-{ilha['id'][3:]} "):
            self.assertEqual(["Ilha Vulcão"], names(query), query)
        self.assertEqual(["Ilha Vulcão"], names(ilha["id"], kind="adventure"))
        self.assertEqual(["ゲレンデ"], names("ゲレ"))
        self.assertEqual([], names("%"))
        self.assertEqual([], names("' OR 1=1 --"))
        self.assertEqual(["Ilha Vulcão"], [s["name"] for s in self.store.list("", author=ilha["authorId"])["stages"]])
        self.assertEqual(0, self.store.list("", author="nobody")["total"])

    def test_sorting_filters_and_pages(self):
        made = []
        for i in range(30):
            with patch("supervisor.time.time", return_value=1000.0 + i):
                made.append(self.add(ANA if i < 15 else BIA, name=f"N{i}", kind="adventure" if i % 2 else "battle", seed=i)["id"])
        self.store.like(CAIO, made[4], True)
        for _ in range(6): run = self.store.start(CAIO, made[7])["run"]
        self.store.clear(CAIO, made[7], run, 0, "CAIO")
        for _ in range(5): self.store.start(CAIO, made[9])
        def first(**more): return self.store.list(CAIO, **more)["stages"][0]["name"]
        self.assertEqual(("N29", "N4", "N7", "N9", "N7"), (first(sort="new"), first(sort="likes"), first(sort="plays"), first(sort="hard"), first(sort="easy")))
        self.assertEqual("N4", first(show="liked"))
        self.assertEqual((15, 15, 1, 28, 14, 0), tuple(self.store.list(CAIO, **q)["total"] for q in
            (dict(kind="battle"), dict(kind="adventure"), dict(show="liked"), dict(show="unplayed"), dict(show="uncleared"), dict(show="mine"))))
        for sort in CommunityStore.SORTS:
            pages = [self.store.list(CAIO, sort=sort, page=p, seed=5) for p in range(4)]
            self.assertEqual([12, 12, 6, 0], [len(p["stages"]) for p in pages])
            self.assertEqual(set(made), {s["id"] for p in pages for s in p["stages"]}, sort)
        for wrong in (dict(kind="x"), dict(sort="x"), dict(show="x"), dict(page=-1), dict(query="a" * 65)):
            with self.assertRaises(ValueError): self.store.list(CAIO, **wrong)

    def test_reports_hide_a_stage_until_somebody_looks(self):
        stage = self.add()["id"]
        for i in range(5):
            self.assertEqual(1, self.store.list(BIA)["total"])
            for _ in range(2 if i < 4 else 1): self.store.report(f"{i:064x}", stage)
        self.assertEqual(0, self.store.list(BIA)["total"])
        with self.assertRaises(KeyError): self.store.start(BIA, stage)
        self.assertEqual(1, self.store.list(ANA, show="mine")["total"])
        self.assertIn("HIDDEN", self.store.admin("reported")[0])
        self.store.admin("restore", stage)
        self.assertEqual(1, self.store.list(BIA)["total"])
        self.store.admin("ban", stage)
        self.assertEqual(0, self.store.list(ANA, show="mine")["total"])
        self.refused("blocked", lambda: self.add(seed=3))

    def test_only_the_maker_removes_a_stage(self):
        stage = self.add()["id"]
        with self.assertRaises(PermissionError): self.store.remove(BIA, stage)
        with self.assertRaises(PermissionError): self.store.remove("", stage)
        self.store.remove(ANA, stage)
        with self.assertRaises(KeyError): self.store.get(ANA, stage)

    def test_everything_is_still_there_after_a_restart_and_in_the_backup(self):
        stage = self.add()["id"]
        self.store.like(BIA, stage, True)
        self.store.backup()
        self.store.close()
        self.store = CommunityStore(self.store.folder)
        self.assertEqual(1, self.store.get("", stage)["stage"]["likes"])
        copy = sqlite3.connect(next((self.store.folder / "backup").glob("*.db")))
        self.assertEqual((stage, 1), copy.execute("SELECT id, likes FROM stages").fetchone())
        copy.close()

    def test_many_players_at_once_lose_nothing(self):
        stage = self.add(kind="adventure")["id"]
        def play(number):
            key = f"{number:064x}"
            for _ in range(5):
                self.store.clear(key, stage, self.store.start(key, stage)["run"], 0, "P")
                self.store.like(key, stage, True)
        threads = [threading.Thread(target=play, args=(i,)) for i in range(8)]
        for t in threads: t.start()
        for t in threads: t.join()
        result = self.store.get("", stage)["stage"]
        self.assertEqual((40, 40, 8), (result["plays"], result["clears"], result["likes"]))


class CommunityHttpTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.pool = RoomPool("server", "127.0.0.1", logs=self.temp.name)
        self.store = CommunityStore(Path(self.temp.name) / "community")
        self.server = Server(("127.0.0.1", 0), self.pool, self.store)
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.store.close()
        self.pool.close()
        self.temp.cleanup()

    def call(self, path, body=None, key=ANA, **headers):
        request = Request(f"http://127.0.0.1:{self.server.server_port}/community/{path}",
                          None if body is None else json.dumps(body).encode(), {"X-Player-Key": key, **headers})
        try:
            with urlopen(request, timeout=5) as response: return response.status, json.load(response)
        except HTTPError as error:
            with error: return error.code, json.load(error)

    def test_a_whole_visit_without_any_version_number(self):
        code, answer = self.call("publish", entry("Ilha", kind="adventure"))
        self.assertEqual(200, code)
        stage = answer["stage"]["id"]
        code, listing = self.call("stages?" + urlencode(dict(q="ilha", sort="new", kind="adventure", page=0)), key=BIA)
        self.assertEqual((200, stage), (code, listing["stages"][0]["id"]))
        self.assertEqual(1, self.call(f"stages/{stage}/like", dict(liked=True), BIA)[1]["stage"]["likes"])
        run = self.call(f"stages/{stage}/start", {}, BIA)[1]["run"]
        self.assertEqual(1, self.call(f"stages/{stage}/clear", dict(run=run, best=0, player="BIA"), BIA)[1]["stage"]["clears"])
        self.assertEqual(200, self.call(f"stages/{stage}/report", {}, CAIO)[0])
        self.assertEqual((403, 200, 404), (self.call(f"stages/{stage}/delete", {}, BIA)[0], self.call(f"stages/{stage}/delete", {})[0], self.call(f"stages/{stage}")[0]))

    def test_rooms_answer_while_a_slow_disk_opens_the_list_of_stages(self):
        self.server.community = None
        disk, stopping, tries = threading.Event(), threading.Event(), []

        def slow(folder):
            tries.append(folder)
            disk.wait(5)
            if len(tries) == 1:
                raise sqlite3.OperationalError("disk I/O error")
            return self.store

        with patch("supervisor.CommunityStore", slow), self.assertLogs("rooms", "INFO"):
            opening = threading.Thread(target=open_community, args=(self.server, "x", stopping, 0.01), daemon=True)
            opening.start()
            with urlopen(f"http://127.0.0.1:{self.server.server_port}/health", timeout=2) as response:
                self.assertTrue(json.load(response)["ok"])
            self.assertEqual((503, {"error": "storage"}), self.call("stages"))
            disk.set()
            opening.join(5)
        self.assertEqual(2, len(tries))
        self.assertEqual(200, self.call("stages")[0])

    def test_errors_have_a_reason_the_game_can_show(self):
        self.assertEqual((403, {"error": "player"}), self.call("publish", entry(), key=""))
        self.assertEqual((400, {"error": "invalid"}), self.call("publish", dict(entry(), code="x")))
        self.assertEqual(200, self.call("publish", entry())[0])
        self.assertEqual((409, {"error": "duplicate"}), self.call("publish", entry("Outra"), key=BIA))
        for path, body in (("nothing", None), ("nothing", {}), ("stages/222222", None), ("stages/222222/like", dict(liked=True)), ("stages/222222/fly", {}), ("stages/%2e%2e/like", {})):
            self.assertIn(self.call(path, body)[0], (400, 404), path)
        for path in ("stages?page=x", "stages?sort=x", "stages?page=-1"): self.assertEqual(400, self.call(path)[0])
        self.assertEqual(400, self.call("publish", [1])[0])

    def test_a_flood_is_slowed_down_for_its_own_address_only(self):
        codes = [self.call("stages", **{"CF-Connecting-IP": "203.0.113.5"})[0] for _ in range(60)]
        self.assertIn(429, codes)
        self.assertEqual(200, self.call("stages", **{"CF-Connecting-IP": "203.0.113.6"})[0])
        self.assertEqual(200, self.call("stages", **{"CF-Connecting-IP": "nonsense"})[0])

    def test_rooms_still_work_without_the_storage(self):
        self.server.community = None
        self.assertEqual((503, {"error": "storage"}), self.call("stages"))
        with urlopen(f"http://127.0.0.1:{self.server.server_port}/rooms", timeout=5) as response:
            self.assertEqual({"rooms": []}, json.load(response))


if __name__ == "__main__":
    unittest.main()
