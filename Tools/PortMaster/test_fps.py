import tempfile
import unittest
from pathlib import Path

from check_fps import check, scenes


class FpsReportTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.report = Path(folder.name) / "fps.csv"
        self.header = "scene,mode,status,setup_s,frames,seconds,fps,p95_ms,p99_ms,max_ms,over_budget,over_25ms,players,hard_com,pan,travel_px\n"
        self.sample = "Stage_3-3#1,4P,OK,3,480,8,60,17,18,19,120,0,4,0,0,0\n"

    def test_campaign_and_all(self):
        for selection in ("campaign", "all", "battle", "gameplay", "quick", "rooms"):
            names = scenes(selection)
            self.assertEqual("Stage_3-3#1" in names, selection not in ("battle", "quick"))
            self.assertEqual("TitleScreen" in names, selection == "all")
            rows = []
            for scene in names:
                row = self.sample.replace("Stage_3-3#1", scene)
                if scene.startswith("BattleMode_"):
                    row = row.replace("4P", "6P").replace(",4,0", ",6,5")
                elif not scene.startswith("Stage_"):
                    row = row.replace("4P", "idle").replace(",4,0", ",0,0")
                rows.append(row)
            self.report.write_text(self.header + "".join(rows), encoding="utf-8")
            self.assertEqual([], check(self.report, selection))

    def test_reject_missing_wrong_mode_interruption_and_spikes(self):
        for row in ("", self.sample * 2, self.sample.replace(",4,0,0,0", ",4,0,1,0"), self.sample.replace("4P", "idle"),
                    self.sample.replace("OK", "INVALID"), self.sample.replace(",19,", ",34,"),
                    self.sample.replace(",18,19,", ",21,22,"), self.sample.replace("480,8,60", "468,8,58.5")):
            with self.subTest(row=row):
                self.report.write_text(self.header + row, encoding="utf-8")
                self.assertTrue(check(self.report, "Stage_3-3#1"))


    def test_quick_retry(self):
        retry = self.report.with_name("retry.txt")
        stage = self.sample.replace("Stage_3-3#1", "Stage_1-1").replace("480,8", "240,4")
        battle = stage.replace("Stage_1-1", "BattleMode_1").replace("4P", "6P").replace(",4,0", ",6,5")
        for row in ("", battle.replace(",6,5", ",6,4"), battle.replace(",6,5", ",5,5"), battle[:-6]):
            self.report.write_text(self.header + stage + row, encoding="utf-8")
            self.assertTrue(check(self.report, "quick", retry))
            self.assertEqual("BattleMode_1", retry.read_text(encoding="utf-8-sig"))
        self.assertEqual(scenes("quick"), scenes("BattleMode_1, Stage_1-1"))
        with self.assertRaises(ValueError):
            scenes("Stage_1-1,typo")


    def test_world_three(self):
        self.assertEqual(20, len(scenes("rooms")))
        self.assertEqual(["Stage_3-7", "Stage_3-8"], scenes("rooms")[-2:])
        self.assertEqual(["Stage_3-8"], scenes("Stage_3-8"))
        with self.assertRaises(ValueError):
            scenes("Stage_3-7#1")
        self.assertEqual(50, len(scenes("gameplay")))
        self.assertEqual(["Stage_3-4#1", "Stage_3-4#2", "Stage_3-4#3"], scenes("Stage_3-4"))
        self.assertEqual(["Stage_3-4#3"], scenes("Stage_3-4#3"))


    def test_rounded_short_sample(self):
        for fps, accepted in (("59.986", True), ("60.100", False)):
            row = self.sample.replace("480,8,60", f"135,2.251,{fps}")
            self.report.write_text(self.header + row, encoding="utf-8")
            self.assertEqual(not check(self.report, "Stage_3-3#1"), accepted)
