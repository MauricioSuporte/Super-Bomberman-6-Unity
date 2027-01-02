using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Assets.Scripts.SaveSystem;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class StageEditorEditModeTests
{
    static IEnumerable<int[]> Arenas()
    {
        for (int stage = 1; stage <= BattleArenaLayout.Last; stage++)
            for (int variant = 0; variant < BattleArenaLayout.Count; variant++)
                yield return new[] { stage, variant };
    }

    [Test]
    public void EveryTextExistsInTheFourLanguages()
    {
        foreach (string key in StageText.Keys)
            foreach (GameLanguage language in System.Enum.GetValues(typeof(GameLanguage)))
                Assert.That(StageText.Get(key, language), Is.Not.Empty, key + " " + language);

        var missing = new HashSet<string>();
        foreach (string file in Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories))
        {
            string code = File.ReadAllText(file);
            if (!code.Contains("StageText")) continue;
            foreach (Match match in Regex.Matches(code, "StageText\\.Get\\(\"(\\w+)\"\\)"))
                if (!StageText.Has(match.Groups[1].Value)) missing.Add(match.Groups[1].Value);
        }
        foreach (var item in StageGimmick.All) if (!StageText.Has(item.key) || !StageText.Has(item.key + "Info")) missing.Add(item.key);
        foreach (string name in System.Enum.GetNames(typeof(CustomStage.Effect)).Concat(System.Enum.GetNames(typeof(CustomStage.Rule))))
            if (!StageText.Has(name) || !StageText.Has(name + "Info")) missing.Add(name);
        foreach (string issue in new[] { "BoilerNoFuse", "ButtonNoFork", "ForkNoButton", "FuseLoose", "FuseNoBoiler", "LonePortal", "NoLane", "NoRoom", "PassageBlocked", "RailNoStation", "SpawnInWall", "SpawnTrapped", "StationNoRail", "TooMany" })
            if (!StageText.Has("Issue" + issue)) missing.Add("Issue" + issue);
        foreach (string kind in System.Enum.GetNames(typeof(StageBoss.Kind))) if (!StageText.Has("Boss" + kind)) missing.Add("Boss" + kind);
        foreach (var mount in StageBoss.Mounts) if (!StageText.Has("Mount" + mount)) missing.Add("Mount" + mount);
        foreach (var item in StageBoss.Items) if (!StageText.Has("Item" + item)) missing.Add("Item" + item);
        foreach (StageLayer layer in System.Enum.GetValues(typeof(StageLayer)))
            if (layer != StageLayer.Start && (!StageText.Has("Show" + layer) || !StageText.Has("Clear" + layer))) missing.Add("Show, Clear " + layer);
        foreach (string key in new[]
                 {
                     "BossKind", "BossLevel", "BossCharacter", "BossColor", "BossLife", "BossMount", "BossPlace", "StageSong", "PortalPlace", "ModeNormal", "ModeBattle",
                     "TabEnemies", "TabBoss", "StartsBottom", "EditEnemyLimit", "ItemsHelpAdventure", "ItemsHelpMouseAdventure",
                     "IssueEnemyInWall", "IssueNoEnemies", "IssueEnemyFar", "IssueEnemyNear", "IssuePortalFar"
                 })
            if (!StageText.Has(key)) missing.Add(key);
        Assert.That(missing, Is.Empty);
    }

    static StageDraft AdventureDraft(CustomStage stage)
    {
        stage.adventure = "test";
        return new StageDraft(stage.Normalize());
    }

    [Test]
    public void EnemiesAndThePortalNeverShareACellWithAWallOrAStart()
    {
        var foes = StageFoes.All.entries.Select(entry => entry.id).ToArray();
        var random = new System.Random(3);
        for (int round = 0; round < 24; round++)
        {
            var draft = AdventureDraft(StageTemplates.Surprise(round));
            if (round % 3 == 0) draft.Change(stage => stage.boss = 1 + round / 3);
            for (int step = 0; step < 300; step++)
            {
                int x = random.Next(13), y = random.Next(11);
                draft.Mirror = (StageMirror)random.Next(4);
                switch (random.Next(9))
                {
                    case 0: draft.Paint(StageBrush.Of(StageLayer.Wall, "4"), x, y); break;
                    case 1: draft.Paint(StageBrush.Of(StageLayer.Block, "6"), x, y); break;
                    case 2: draft.Paint(new StageBrush { layer = StageLayer.Start, start = random.Next(5), turn = '0' }, x, y); break;
                    case 3: draft.Paint(new StageBrush { layer = StageLayer.Start, start = StageDraft.Portal, turn = '0' }, x, y); break;
                    case 4: draft.Erase(x, y); break;
                    case 5: draft.Paint(StageBrush.Of(StageGimmick.All[random.Next(StageGimmick.All.Length)].symbol), x, y); break;
                    case 6: draft.Paste(draft.Copy(new RectInt(random.Next(9), random.Next(8), 4, 3)).Turned(), random.Next(-2, 12), random.Next(-2, 10)); break;
                    default: draft.Paint(StageBrush.Of(StageLayer.Enemy, foes[random.Next(foes.Length)]), x, y); break;
                }
                string about = $"round {round} step {step}", json = draft.Stage.ToJson();
                Assert.That(CustomStage.FromJson(json).ToJson(), Is.EqualTo(json), about);
                var layout = new CustomLayout(draft.Stage);
                Assert.That(draft.Stage.EnemyCount, Is.LessThanOrEqualTo(CustomStage.MaxEnemies), about);
                if (draft.Stage.portal >= 0) Assert.That(layout.IsWall(draft.Stage.portal % 13, draft.Stage.portal / 13), Is.False, "portal in a wall, " + about);
                for (int cell = 0; cell < CustomStage.Cells; cell++)
                {
                    if (draft.Stage.Foe(cell) == null) continue;
                    Assert.That(layout.IsWall(cell % 13, cell / 13), Is.False, $"enemy in a wall {cell}, {about}");
                    Assert.That(System.Array.IndexOf(draft.Stage.spawns, cell, 0, draft.Stage.Starts), Is.LessThan(0), $"enemy on a start {cell}, {about}");
                }
                foreach (var block in layout.PlacementCells(step)) Assert.That(draft.Stage.Foe(CustomStage.Index(block.x, block.y)), Is.Null, "random block on an enemy, " + about);
            }
        }
    }

    [Test]
    public void EveryTemplateOfAnAdventureIsPlayable()
    {
        for (int kind = 1; kind < StageBoss.Kinds; kind++)
        {
            var room = StageTemplates.BossRoom(kind);
            Assert.That(new CustomLayout(room).Issues, Is.Empty, "boss " + kind);
            Assert.That(room.boss, Is.EqualTo(kind));
            Assert.That(room.wallCells.Count(cell => cell != CustomStage.Empty), Is.EqualTo(30), "the pillars of the campaign, boss " + kind);
            Assert.That(room.spawns.All(spawn => room.wallCells[spawn] == CustomStage.Empty), Is.True, "boss " + kind);
        }
        for (int stage = 1; stage <= BattleArenaLayout.Last; stage++)
        {
            var filled = StageTemplates.Populate(StageTemplates.FromArena(stage, 0));
            Assert.That(filled.EnemyCount, Is.InRange(stage == 16 ? 2 : 4, 4), "arena " + stage); // The maze has little room.
            Assert.That(new CustomLayout(filled).Issues.Select(issue => issue.key), Is.Empty, "arena " + stage);
        }
    }

    [Test]
    public void AdventureCodesBringTheSameStagesBack()
    {
        var adventure = CustomAdventure.Create("Ilha");
        for (int i = 1; i < StageBoss.Kinds; i++) adventure.stages.Add(StageTemplates.BossRoom(i));
        adventure.stages.Add(StageTemplates.Populate(StageTemplates.FromArena(9, 0)));
        adventure.Normalize();
        var back = CustomAdventure.FromCode(adventure.ToCode());
        Assert.That(back.ToJson(), Is.EqualTo(adventure.ToJson()));
        Assert.That(CustomAdventure.FromCode(adventure.stages[0].ToCode()), Is.Null, "a stage is not an adventure");
        Assert.That(CustomStage.FromCode(adventure.ToCode()), Is.Null, "an adventure is not a stage");
        foreach (string bad in new[] { null, "", "SB6A-", "SB6A-hello", adventure.ToCode().Substring(0, 90) }) Assert.That(CustomAdventure.FromCode(bad), Is.Null, bad);
        var copy = adventure.Copy().Renewed();
        Assert.That(copy.stages.Select(stage => stage.id).Intersect(adventure.stages.Select(stage => stage.id)), Is.Empty);
        Assert.That(copy.stages.All(stage => stage.adventure == copy.id), Is.True);
    }

    [Test]
    public void TheListOfEnemiesLoadsAndEveryOneCanBeDrawn()
    {
        Assert.That(StageFoes.All.entries.Length, Is.GreaterThan(40));
        Assert.That(StageFoes.All.entries.Select(entry => entry.title), Is.Unique);
        Assert.That(StageFoes.All.giants.Length, Is.EqualTo(3));
        foreach (var entry in StageFoes.All.entries)
        {
            Assert.That(entry.icon, Is.Not.Null, entry.id);
            Assert.That(entry.icon.texture.isReadable, Is.True, entry.id);
            Assert.That(StageFoe.Load(entry.id), Is.Not.Null, entry.id);
        }
        for (int kind = 2; kind < StageBoss.Kinds; kind++) Assert.That(StageFoe.Load("Boss " + (StageBoss.Kind)kind), Is.Not.Null);
        foreach (string song in StageMusic.Campaign)
            Assert.That(StageMusic.OfStage(new CustomStage { song = StageMusic.CampaignPrefix + song }, 0)?.loop, Is.Not.Null, song);
    }

    [Test]
    public void EnemiesOfAnAdventureCarryNoCoreMechanism()
    {
        int carriers = 0;
        foreach (var entry in StageFoes.All.entries)
        {
            var prefab = StageFoe.Load(entry.id).prefab;
            if (!prefab.GetComponentInChildren<CoreMechanismsDestructible>(true)) continue;
            carriers++;
            var enemy = AdventureStage.Spawn(prefab, Vector3.zero, null);
            try { Assert.That(enemy.GetComponentsInChildren<CoreMechanismsDestructible>(true), Is.Empty, entry.id); }
            finally { Object.DestroyImmediate(enemy); }
        }
        Assert.That(carriers, Is.GreaterThan(0));
    }

    [Test]
    public void ABombOfTheRivalHasOnePower()
    {
        var items = StageBoss.FitItems(null, true);
        for (int i = 0; i < StageBoss.Items.Length; i++) for (int turn = 0; turn < 3; turn++)
        {
            StageBoss.Give(items, i, 1);
            Assert.That(StageBoss.FitItems(items, true), Is.EqualTo(items), $"{StageBoss.Items[i]} {turn}");
        }
    }

    [Test]
    public void AnAdventureWalksThroughItsStages()
    {
        CustomArena.Testing = true; // Keeps the progress of the player out of it.
        try
        {
            var adventure = CustomAdventure.Create("Run");
            for (int i = 0; i < 3; i++) adventure.stages.Add(StageTemplates.Populate(StageTemplates.Open()));
            adventure.stages[1].boss = 1;
            adventure.Normalize();
            AdventureSession.Begin(adventure, 1, NormalGameDifficulty.Hard);
            Assert.That(AdventureSession.HasBomberBoss, Is.True);
            Assert.That(AdventureSession.IsBoss(StageBoss.PlayerId), Is.True);
            Assert.That(AdventureSession.AreRivals(1, StageBoss.PlayerId) && AdventureSession.AreRivals(StageBoss.PlayerId, 2), Is.True);
            Assert.That(AdventureSession.AreRivals(1, 2), Is.False);
            Assert.That(AdventureSession.Advance(), Is.True);
            Assert.That(AdventureSession.IsLast && !AdventureSession.HasBomberBoss, Is.True);
            Assert.That(AdventureSession.Advance(), Is.False);
            Assert.That(AdventureSession.Cleared, Is.True);
        }
        finally { AdventureSession.End(); CustomArena.Testing = false; }
    }

    [Test]
    public void EveryOfficialArenaIsAPlayableStartingPoint([ValueSource(nameof(Arenas))] int[] arena)
    {
        var stage = StageTemplates.FromArena(arena[0], arena[1]);
        var layout = new CustomLayout(stage);
        string about = $"arena {arena[0]}/{arena[1]}: ";
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
            Assert.That(layout.IsWall(x, y), Is.EqualTo(BattleArenaLayout.IsWall(arena[1], x, y, arena[0])), about + $"wall {x},{y}");
        Assert.That(layout.Issues.Select(issue => issue.key), Is.Empty, about);
        for (int seed = 0; seed < 5; seed++)
        {
            var blocks = layout.PlacementCells(seed);
            Assert.That(blocks.Any(cell => layout.IsWall(cell.x, cell.y) || stage.spawns.Contains(CustomStage.Index(cell.x, cell.y))), Is.False, about);
        }
    }

    // A bomb one step aside of the corner leaves the other side of the corner safe. In a straight dead end nothing does.
    [Test]
    public void AnElbowBesideTheStartIsEnoughToHideFromABomb()
    {
        CustomLayout Layout(string firstRow, string secondRow)
        {
            string map = string.Concat(firstRow, secondRow, "b#...#.#...#b", "b#.#.#.#.#.#b", "b#.........#b", "b...........b",
                "b#.........#b", "b#.#.#.#.#.#b", "b#...#.#...#b", ".#####.#####.", "..bbb.bbbbb..");
            var stage = CustomStage.Blank("");
            stage.wallCells = map.Replace('b', '.').Replace('#', CustomStage.Default);
            stage.blockCells = map.Replace('#', '.').Replace('b', CustomStage.Always);
            stage.spawns = new[] { 0, 12, CustomStage.Index(0, 10), CustomStage.Index(12, 10), CustomStage.Index(2, 5), CustomStage.Index(10, 5) };
            stage.density = 100;
            return new CustomLayout(stage.Normalize());
        }

        var elbows = Layout("..bbb.bbbbb..", ".#####.#####.");
        Assert.That(elbows.Issues.Select(issue => issue.key), Is.Empty);
        var blocks = elbows.PlacementCells(1);
        foreach (var cell in new[] { new Vector3Int(0, 0), new Vector3Int(1, 0), new Vector3Int(0, 1), new Vector3Int(11, 0), new Vector3Int(12, 1) })
            Assert.That(blocks, Has.No.Member(cell));

        var closed = Layout("..bbb.bbbbb..", ".#####.#####b");
        Assert.That(closed.IsSafe(12, 1), Is.False, "the block of the author stays");
        var trapped = closed.Issues;
        Assert.That(trapped.Select(issue => issue.key + issue.detail), Is.EqualTo(new[] { "SpawnTrapped2" }));
    }

    // The only blocks that keep away from a start are the random ones.
    [Test]
    public void BlocksOfTheAuthorStayBesideEveryStart()
    {
        var stage = CustomStage.Blank("");
        stage.wallCells = stage.gimmicks = new string(CustomStage.Empty, CustomStage.Cells);
        stage.blockCells = new string(CustomStage.Empty, CustomStage.Cells);
        stage.density = 100;
        stage.Normalize();
        var drawn = new List<Vector2Int>();
        foreach (int start in stage.spawns)
        {
            int x = start % CustomStage.Width, y = start / CustomStage.Width;
            var cell = new Vector2Int(x, y > 0 ? y - 1 : 1);
            drawn.Add(cell);
            stage.blockCells = CustomStage.Set(stage.blockCells, CustomStage.Index(cell.x, cell.y), CustomStage.Always);
        }
        var layout = new CustomLayout(stage.Normalize());
        Assert.That(layout.Issues.Select(issue => issue.key), Is.Empty);
        var random = layout.PlacementCells(1);
        for (int slot = 0; slot < drawn.Count; slot++)
        {
            Assert.That(layout.IsSafe(drawn[slot].x, drawn[slot].y), Is.False, "player " + (slot + 1));
            int x = stage.spawns[slot] % CustomStage.Width, y = stage.spawns[slot] / CustomStage.Width;
            foreach (var step in new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down })
                Assert.That(random, Has.No.Member(new Vector3Int(x, y) + step), "player " + (slot + 1));
        }
    }

    [Test]
    public void SurprisesAreAlwaysPlayableAndDifferent()
    {
        var seen = new HashSet<string>();
        for (int seed = 0; seed < 60; seed++)
        {
            var stage = StageTemplates.Surprise(seed);
            Assert.That(new CustomLayout(stage).Issues, Is.Empty, seed.ToString());
            seen.Add(stage.wallCells + stage.gimmicks + stage.ground);
        }
        Assert.That(seen.Count, Is.GreaterThan(50));
    }

    [Test]
    public void ShareCodesBringTheSameStageBackAndRefuseGarbage()
    {
        var stage = StageTemplates.FromArena(20, 2);
        stage.name = "Ação";
        var back = CustomStage.FromCode(stage.ToCode());
        Assert.That(back, Is.Not.Null);
        back.id = stage.id;
        Assert.That(back.ToJson(), Is.EqualTo(stage.Normalize().ToJson()));
        foreach (string bad in new[] { null, "", "hello", stage.ToCode().Substring(3), stage.ToCode().Substring(0, stage.ToCode().Length / 2) })
            Assert.DoesNotThrow(() => CustomStage.FromCode(bad));
        Assert.That(CustomStage.FromCode("hello"), Is.Null);
    }

    [Test]
    public void DamagedStagesAreRepaired()
    {
        var broken = new CustomStage
        {
            groundCells = "zz", wallCells = new string('?', 400), blockCells = null, gimmicks = new string('H', 143),
            palette = new[] { "1", null, new string('x', 900) }, spawns = new[] { 5, 5, -4, 9000 }, density = 900, effects = -1, rules = 9999,
            items = null, customItems = true, name = "<size=900>\n\t" + new string('W', 90), ground = null
        }.Normalize();
        Assert.That(broken.spawns.Distinct().Count(), Is.EqualTo(6));
        Assert.That(broken.name.Length, Is.LessThanOrEqualTo(CustomStage.MaxName));
        Assert.That(broken.wallCells.Length, Is.EqualTo(CustomStage.Cells));
        Assert.DoesNotThrow(() => new CustomLayout(broken).PlacementCells(3));
    }

    [Test]
    public void UndoAndRedoWalkThroughEveryKindOfEdit()
    {
        var draft = new StageDraft(CustomStage.Blank("test"));
        var states = new List<string> { draft.Stage.ToJson() };
        void Did(bool changed) { Assert.That(changed, Is.True); states.Add(draft.Stage.ToJson()); }
        // The editor opens a step around each stroke.
        bool Stroke(System.Func<StageEdit> edit) { draft.Begin(); edit(); return draft.End(); }
        Did(Stroke(() => draft.Paint(StageBrush.Of(StageLayer.Wall, "3"), 2, 4)));
        Did(Stroke(() => draft.Paint(StageBrush.Of(StageLayer.Ground, "2"), 4, 4)));
        Did(Stroke(() => draft.Paint(StageBrush.Of(StageGimmick.Spring), 4, 4)));
        Did(Stroke(() => draft.Rectangle(StageBrush.Of(StageLayer.Block, "5"), new RectInt(4, 6, 3, 1))));
        Did(draft.SetDefault(StageLayer.Ground, "7"));
        Did(draft.Reflect(true));
        Did(draft.Clear(StageLayer.Gimmick));
        for (int i = states.Count - 2; i >= 0; i--) { Assert.That(draft.Undo(), Is.True); Assert.That(draft.Stage.ToJson(), Is.EqualTo(states[i])); }
        Assert.That(draft.Undo(), Is.False);
        for (int i = 1; i < states.Count; i++) { Assert.That(draft.Redo(), Is.True); Assert.That(draft.Stage.ToJson(), Is.EqualTo(states[i])); }
        Assert.That(draft.Redo(), Is.False);
    }

    [Test]
    public void CopiedAreasTurnFourTimesBackToTheSame()
    {
        var draft = new StageDraft(StageTemplates.FromArena(5, 1));
        var area = draft.Copy(new RectInt(2, 2, 5, 5));
        var turned = area.Turned().Turned().Turned().Turned();
        for (int y = 0; y < 5; y++) for (int x = 0; x < 5; x++) Assert.That(turned[x, y], Is.EqualTo(area[x, y]));
        var flipped = area.Flipped(true).Flipped(true);
        for (int y = 0; y < 5; y++) for (int x = 0; x < 5; x++) Assert.That(flipped[x, y], Is.EqualTo(area[x, y]));
        string before = draft.Stage.ToJson();
        draft.Paste(area, 2, 2);
        Assert.That(draft.Stage.ToJson(), Is.EqualTo(before));
    }

    [Test]
    public void RandomEditingNeverBreaksAStage()
    {
        var random = new System.Random(7);
        for (int round = 0; round < 24; round++)
        {
            var draft = new StageDraft(StageTemplates.Surprise(round));
            for (int step = 0; step < 300; step++)
            {
                int x = random.Next(13), y = random.Next(11);
                var gimmick = StageGimmick.All[random.Next(StageGimmick.All.Length)];
                draft.Mirror = (StageMirror)random.Next(4);
                switch (random.Next(9))
                {
                    case 0: draft.Paint(StageBrush.Of(StageLayer.Wall, "4"), x, y); break;
                    case 1: draft.Paint(StageBrush.Of(StageLayer.Block, "6"), x, y); break;
                    case 2: draft.Erase(x, y); break;
                    case 3: draft.TurnCell(x, y, 1); break;
                    case 4: draft.FlipCell(x, y, random.Next(2) == 0); break;
                    case 5: draft.Paste(draft.Copy(new RectInt(random.Next(9), random.Next(8), 4, 3)).Turned(), random.Next(-2, 12), random.Next(-2, 10)); break;
                    case 6: draft.Undo(); break;
                    default: draft.Paint(StageBrush.Of(gimmick.symbol), x, y); break;
                }
                string json = draft.Stage.ToJson();
                Assert.That(CustomStage.FromJson(json).Normalize().ToJson(), Is.EqualTo(json), $"round {round} step {step}");
                var layout = new CustomLayout(draft.Stage);
                foreach (var cell in layout.PlacementCells(step)) Assert.That(layout.IsWall(cell.x, cell.y), Is.False);
                Assert.That(draft.Stage.spawns.Any(cell => layout.IsWall(cell % 13, cell / 13)), Is.False, $"start in a wall: round {round} step {step}");
            }
        }
    }

    [Test]
    public void ASnowballAlwaysHangsOverABlockOfTheFirstRow()
    {
        var draft = new StageDraft(CustomStage.Blank("snow"));
        foreach (int x in new[] { 3, 6 }) // One column with a pillar in the second row and one without.
            Assert.That(draft.Paint(StageBrush.Of(StageGimmick.SnowBall), x, 5), Is.EqualTo(StageEdit.Changed));
        foreach (int x in new[] { 3, 6 })
        {
            Assert.That(draft.Stage.gimmicks[x], Is.EqualTo(StageGimmick.SnowBall));
            Assert.That(draft.Layout.IsWall(x, 0), Is.False);
            Assert.That(draft.Layout.IsFixedBlock(x), Is.True, "the block that lets it go is right below");
        }
        Assert.That(draft.Stage.gimmicks.Count(symbol => symbol == StageGimmick.SnowBall), Is.EqualTo(2));
        draft.Erase(6, 0);
        Assert.That(draft.Layout.IsFixedBlock(6), Is.EqualTo(draft.Stage.gimmicks[6] == StageGimmick.SnowBall), "the block stays as long as the ball");
        draft.Paint(StageBrush.Of(StageLayer.Wall), 6, 0);
        Assert.That(draft.Stage.gimmicks[6], Is.EqualTo(CustomStage.Empty), "a wall there takes the ball away");

        var old = CustomStage.Blank("old");
        old.gimmicks = CustomStage.Set(old.gimmicks, CustomStage.Index(5, 3), StageGimmick.SnowBall);
        old.Normalize();
        Assert.That(old.gimmicks.IndexOf(StageGimmick.SnowBall), Is.EqualTo(5), "older stages follow the rule too");
        Assert.That(new CustomLayout(old).Gimmick(5, 0), Is.EqualTo(StageGimmick.SnowBall));
    }

    [Test]
    public void OneEditDoesNotShuffleTheRandomBlocks()
    {
        var draft = new StageDraft(StageTemplates.Open());
        for (int seed = 1; seed < 20; seed++)
        {
            var before = draft.Layout.PlacementCells(seed);
            var free = Enumerable.Range(0, CustomStage.Cells).First(i => draft.Layout.PlacementCells(seed).Any(c => c.x == i % 13 && c.y == i / 13));
            draft.Paint(StageBrush.Of(StageLayer.Wall), free % 13, free / 13);
            var after = draft.Layout.PlacementCells(seed);
            Assert.That(before.Except(after).Count(), Is.LessThanOrEqualTo(2), "seed " + seed);
            draft.Undo();
        }
    }

    [Test]
    public void ANewDefaultFreesTheCellsPaintedWithIt()
    {
        var draft = new StageDraft(StageTemplates.Open());
        draft.Paint(StageBrush.Of(StageLayer.Ground, "4"), 5, 5);
        draft.Paint(StageBrush.Of(StageLayer.Wall, "4"), 6, 5);
        foreach (var layer in new[] { StageLayer.Ground, StageLayer.Wall }) { draft.SetDefault(layer, "4"); draft.SetDefault(layer, "5"); }
        Assert.That(draft.Stage.GroundTile(CustomStage.Index(5, 5)), Is.EqualTo("5"));
        Assert.That(draft.Stage.WallTile(CustomStage.Index(6, 5)), Is.EqualTo("5"));
    }

    [Test]
    public void AFuseWithoutABoilerNeverReachesTheArena()
    {
        var draft = new StageDraft(StageTemplates.Open());
        for (int x = 3; x < 8; x++) draft.Paint(StageBrush.Of(StageGimmick.Fuse), x, 5);
        Assert.That(draft.Layout.Uses(18), Is.False);
        Assert.That(draft.Layout.Issues.Select(issue => issue.key), Is.EqualTo(new[] { "FuseNoBoiler" }));
    }

    [Test]
    public void TwentyFullStagesFitInTheOnlineSave()
    {
        var save = new SaveData();
        for (int i = 0; i < SaveSystem.MaxCustomStages; i++)
        {
            var stage = StageTemplates.FromArena(1 + i, i % 5);
            stage.name = new string('W', CustomStage.MaxName);
            foreach (string theme in StageTiles.Themes) stage.Symbol(theme);
            stage.customItems = true;
            stage.Normalize();
            save.customStages.Add(stage);
        }
        Assert.That(JsonUtility.ToJson(save).Length, Is.LessThan(90000));
    }

    [Test]
    public void FullAdventuresFitInTheOnlineSave()
    {
        var adventure = CustomAdventure.Create(new string('W', CustomStage.MaxName));
        for (int i = 0; i < CustomAdventure.MaxStages; i++)
        {
            var stage = StageTemplates.Populate(StageTemplates.FromArena(1 + i, i % 5));
            stage.name = new string('W', CustomStage.MaxName);
            stage.boss = 1;
            stage.customItems = true;
            adventure.stages.Add(stage);
        }
        string code = adventure.Normalize().ToCode();
        Assert.That(code.Length * SaveSystem.MaxAdventures, Is.LessThan(110000), "ten adventures"); // The server refuses saves above 128 KB.
        Assert.That(CustomAdventure.FromCode(code)?.stages.Count, Is.EqualTo(CustomAdventure.MaxStages));
    }

    [Test]
    public void EveryThemeHasPicturesAndEveryGimmickAnIcon()
    {
        foreach (string id in StageTiles.Themes)
        {
            Assert.That(StageTiles.Ground(id), Is.Not.Null, id);
            Assert.That(StageTiles.Wall(id), Is.Not.Null, id);
            Assert.That(StageTiles.Block(id), Is.Not.Null, id);
            if (StageTiles.HasBlock(id)) Assert.That(StageTiles.BreakEffect(id), Is.Not.Null, id);
        }
        foreach (var item in StageGimmick.All) Assert.That(StagePainter.Icon(item.symbol), Is.Not.Null, item.key);
    }

    static Color32[] PixelsOf(TileBase tile)
    {
        var sprite = StagePainter.Picture(tile);
        var rect = sprite.rect;
        return sprite.texture.GetPixels((int)rect.x, (int)rect.y, (int)rect.width, (int)rect.height).Select(color => (Color32)color).ToArray();
    }

    // The floor of the arena that lent a drawing must not come along.
    [Test]
    public void BorrowedDrawingsBringNoFloorWithThem()
    {
        int Count(TileBase tile, System.Func<Color32, bool> match) => PixelsOf(tile).Count(pixel => pixel.a > 0 && match(pixel));
        System.Func<Color32, bool> grass = pixel => pixel.g > pixel.r + 15 && pixel.g > pixel.b + 15, water = pixel => pixel.r < 40 && pixel.b > 150;
        var art = StageGimmickArt.Get();
        // A few green pixels inside of the drawing are part of it.
        foreach (var tile in new[] { StageTiles.Wall("16"), StageTiles.Block("16") })
        {
            Assert.That(Count(tile, grass), Is.LessThan(12), tile.name);
            Assert.That(PixelsOf(tile).Count(pixel => pixel.a == 0), Is.GreaterThan(10), tile.name);
        }
        Assert.That(Count(art.spring, water), Is.Zero, "spring");
        foreach (var tile in art.igloo) Assert.That(Count(tile, pixel => pixel.b > pixel.r + 60), Is.LessThan(12), tile.name);
        foreach (var picture in art.miniatures) Assert.That(picture.rect.size, Is.EqualTo(new Vector2(16f, 16f)));
        Assert.That(art.drawings.Length, Is.EqualTo(art.miniatures.Length));
    }

    [Test]
    public void PiecesOfTheCampaignKeepTheirShape()
    {
        var stage = StageTemplates.FromArena(1, 0);
        stage.wallCells = new string(CustomStage.Empty, CustomStage.Cells);
        var draft = new StageDraft(stage);
        void Put(char symbol, int x, int y, StageEdit expected = StageEdit.Changed) =>
            Assert.That(draft.Paint(StageBrush.Of(symbol), x, y), Is.EqualTo(expected), $"{symbol} {x},{y}");
        Put(StageGimmick.ShockAcross, 4, 2);
        Put(StageGimmick.ShockAcross, 6, 2); // They share the pole in the middle.
        Put(StageGimmick.Igloo, 6, 6);
        Put(StageGimmick.Barrel, 10, 3);
        Put(StageGimmick.Explosive, 2, 8);
        Put(StageGimmick.Fragile, 2, 6);
        var layout = draft.Layout;
        Assert.That(layout.Issues, Is.Empty);
        Assert.That(layout.Uses(StageGimmick.Hazards));
        foreach (int x in new[] { 3, 5, 7 }) Assert.That(layout.IsWall(x, 2), "pole " + x);
        foreach (int x in new[] { 4, 6 }) Assert.That(layout.IsWall(x, 2), Is.False, "shock " + x);
        for (int y = 5; y <= 7; y++)
        for (int x = 5; x <= 7; x++)
            Assert.That(layout.IsWall(x, y), Is.EqualTo(x != 6 && y != 6), $"igloo {x},{y}");
        for (int seed = 0; seed < 5; seed++)
            Assert.That(layout.PlacementCells(seed).Any(cell => layout.Gimmick(cell.x, cell.y) != CustomStage.Empty), Is.False);
    }

    // Like the first room of stage 3-2: out on one side, in on the other.
    [Test]
    public void TheDemonstrationLeavesTheBattleSettingsAlone()
    {
        string before = JsonUtility.ToJson(SaveSystem.Data);
        try
        {
            for (int seed = 0; seed < 60; seed++)
            {
                int stage = TitleDemo.PickStage(seed, 1);
                Assert.That(SaveSystem.IsBattleModeStageUnlocked(stage));
                Assert.That(stage, Is.Not.EqualTo(1));
            }
            TitleDemo.Arrange(2, 3);
            Assert.That(SaveSystem.GetBattleModeStageIndex(), Is.EqualTo(2));
            var modes = SaveSystem.GetBattleModePlayerControlModes();
            for (int i = 0; i < modes.Length; i++) Assert.That(modes[i], Is.EqualTo(i < 4 ? BattleModePlayerControlMode.Com : BattleModePlayerControlMode.Off));
        }
        finally { SaveSystem.EndOnlineBattleSettings(); }
        Assert.That(JsonUtility.ToJson(SaveSystem.Data), Is.EqualTo(before));
    }

    [Test]
    public void APassageOpensBothSidesOfTheBorder()
    {
        var draft = new StageDraft(CustomStage.Blank(""));
        void Put(char symbol, int x, int y, StageEdit expected = StageEdit.Changed) =>
            Assert.That(draft.Paint(StageBrush.Of(symbol), x, y), Is.EqualTo(expected), $"{symbol} {x},{y}");
        Put(StageGimmick.PassageUpright, 4, 9); // It goes to the closer end.
        Assert.That(draft.Stage.gimmicks[CustomStage.Index(4, 10)], Is.EqualTo(StageGimmick.PassageUpright));
        Put(StageGimmick.PassageUpright, 4, 1, StageEdit.Unchanged);
        Put(StageGimmick.PassageAcross, 2, 5);
        var layout = draft.Layout;
        Assert.That(layout.Issues, Is.Empty);
        Assert.That(layout.OpenColumns, Is.EqualTo(new[] { 4 }));
        Assert.That(layout.OpenRows, Is.EqualTo(new[] { 5 }));
        foreach (var (x, y) in new[] { (4, 0), (4, 10), (0, 5), (12, 5) }) Assert.That(layout.IsReserved(x, y), $"{x},{y}");
        Assert.That(CustomStage.FromCode(draft.Stage.ToCode()).gimmicks, Is.EqualTo(draft.Stage.gimmicks));

        var root = new GameObject("arena", typeof(Grid));
        root.transform.position = new Vector3(-0.5f, -0.5f); // As in the arenas: the middle of a cell has whole numbers.
        try
        {
            Tilemap Map(string name)
            {
                var item = new GameObject(name, typeof(Tilemap)).GetComponent<Tilemap>();
                item.transform.SetParent(root.transform, false);
                return item;
            }
            Tilemap walls = Map("walls"), floor = Map("floor");
            CustomArena.PaintFrame(StageTiles.Frame("1"), walls, floor);
            var origin = BattleArenaLayout.Origin;
            var gate = origin + new Vector3Int(4, 1, 0);
            Assert.That(walls.HasTile(gate));
            CustomArena.OpenBorder(layout, walls, floor, origin, root.AddComponent<StageAssets.StageEdgePassages>());
            foreach (var cell in new[] { gate, gate + Vector3Int.up, origin + new Vector3Int(4, -11, 0), origin + new Vector3Int(-1, -5, 0), origin + new Vector3Int(13, -5, 0) })
            {
                Assert.That(walls.HasTile(cell), Is.False, cell.ToString());
                Assert.That(floor.HasTile(cell), cell.ToString());
            }
            Assert.That(walls.HasTile(gate + Vector3Int.right));

            Vector2 Middle(Vector3Int cell) => floor.GetCellCenterWorld(cell);
            Vector2 top = Middle(gate), bottom = Middle(origin + new Vector3Int(4, -11, 0));
            Assert.That(StageAssets.StageEdgePassages.TryStep(top, Vector2.up, out var next));
            Assert.That(next, Is.EqualTo(bottom));
            Assert.That(StageAssets.StageEdgePassages.TryStep(bottom, Vector2.down, out next));
            Assert.That(next, Is.EqualTo(top));
            Assert.That(StageAssets.StageEdgePassages.TryStep(Middle(origin + new Vector3Int(13, -5, 0)), Vector2.right, out next));
            Assert.That(next, Is.EqualTo(Middle(origin + new Vector3Int(-1, -5, 0))));
            Assert.That(StageAssets.StageEdgePassages.TryStep(top + Vector2.right, Vector2.up, out _), Is.False);
            Assert.That(StageAssets.StageEdgePassages.TryStep(top, Vector2.right, out _), Is.False);

            // What an observer draws between two samples stays at the border and never sweeps through the room.
            Assert.That(StageAssets.StageEdgePassages.TryBlend(top + Vector2.up * 0.4f, bottom + Vector2.down * 0.4f, 0.25f, out var drawn));
            Assert.That(drawn.y, Is.EqualTo(top.y + 0.45f).Within(0.001f));
            Assert.That(StageAssets.StageEdgePassages.TryBlend(top + Vector2.up * 0.4f, bottom + Vector2.down * 0.4f, 0.75f, out drawn));
            Assert.That(drawn.y, Is.EqualTo(bottom.y - 0.45f).Within(0.001f));
            Assert.That(StageAssets.StageEdgePassages.TryBlend(top, top + Vector2.down, 0.5f, out _), Is.False);

            // Bots know that fire goes around, and never walk into the border.
            var first = Vector2Int.RoundToInt(Middle(origin + new Vector3Int(4, 0, 0)));
            var last = Vector2Int.RoundToInt(Middle(origin + new Vector3Int(4, -10, 0)));
            Assert.That(BattleModeComController.DebugIsTileInExplosionLine(first, last, 3, null));
            Assert.That(BattleModeComController.DebugIsTileInExplosionLine(first, last, 2, null), Is.False);
            Assert.That(BattleModeComController.DebugIsTileInExplosionLine(first + Vector2Int.right, last + Vector2Int.right, 3, null), Is.False);
            Assert.That(StageAssets.StageEdgePassages.IsOutside(Vector2Int.RoundToInt(top)));
            Assert.That(StageAssets.StageEdgePassages.IsOutside(first), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        Assert.That(draft.Erase(4, 0), Is.EqualTo(StageEdit.Changed), "the arrow shows at both ends");
        Assert.That(draft.Layout.OpenColumns, Is.Empty);
        Assert.That(draft.Paint(StageBrush.Of(StageLayer.Wall), 12, 5), Is.EqualTo(StageEdit.Changed));
        Assert.That(draft.Layout.OpenRows, Is.Empty);
        Assert.That(draft.Layout.Issues.Any(issue => issue.key == "PassageBlocked"));
    }

    // Weather and rules live in the same prefab as the pieces of the campaign.
    [Test]
    public void EveryRuleLoadsWhatItNeeds()
    {
        CustomLayout Layout(System.Action<CustomStage> change)
        {
            var stage = CustomStage.Blank("");
            change(stage);
            return new CustomLayout(stage);
        }
        CustomStage Shared(System.Action<CustomStage> change)
        {
            var stage = CustomStage.Blank("");
            change(stage);
            return CustomStage.FromCode(stage.ToCode());
        }
        foreach (var effect in new[] { CustomStage.Effect.Thunder, CustomStage.Effect.Wind })
            Assert.That(Layout(stage => stage.effects = (int)effect).Uses(StageGimmick.Hazards), effect.ToString());
        foreach (var rule in new[] { CustomStage.Rule.Quake, CustomStage.Rule.FireGrows, CustomStage.Rule.Farewell, CustomStage.Rule.ItemRain })
            Assert.That(Layout(stage => stage.rules = (int)rule).Uses(StageGimmick.Hazards), rule.ToString());
        var night = Layout(stage => stage.effects = (int)(CustomStage.Effect.Night | CustomStage.Effect.Darkness));
        Assert.That(night.Uses(StageGimmick.Night));
        Assert.That(night.Uses(13), Is.False, "two kinds of darkness at once");
        foreach (CustomStage.Effect effect in System.Enum.GetValues(typeof(CustomStage.Effect))) Assert.That(Shared(stage => stage.effects = (int)effect).Has(effect), effect.ToString());
        foreach (CustomStage.Rule rule in System.Enum.GetValues(typeof(CustomStage.Rule))) Assert.That(Shared(stage => stage.rules = (int)rule).Has(rule), rule.ToString());
        foreach (int id in new[] { StageGimmick.Hazards, StageGimmick.Night })
            Assert.That(Resources.Load<GameObject>("StageEditor/Mechanics/Mechanic " + id), Is.Not.Null);
        var pieces = Resources.Load<GameObject>("StageEditor/Mechanics/Mechanic " + StageGimmick.Hazards).GetComponent<StageHazards>();
        foreach (var field in typeof(StageHazards).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            object value = field.GetValue(pieces);
            if (value is System.Array list)
            {
                Assert.That(list.Length, Is.GreaterThan(0), field.Name);
                foreach (object item in list) Assert.That(item as Object ? true : false, field.Name);
            }
            else if (value is Object || field.FieldType.IsSubclassOf(typeof(Object))) Assert.That(value as Object ? true : false, field.Name);
        }
    }

    // A block of Sudden Death may land while the old block is still breaking.
    [TestCase(false)]
    [TestCase(true)]
    public void NoItemIsBornInsideOfAFallenBlock(bool buried)
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        var root = new GameObject("root");
        root.SetActive(false);
        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true; // The sleeping game cannot start its own routines.
        try
        {
            Tilemap Map(string name)
            {
                var map = new GameObject(name, typeof(Grid), typeof(Tilemap)).GetComponent<Tilemap>();
                map.transform.SetParent(root.transform, false);
                return map;
            }
            Tilemap ground = Map("Ground"), walls = Map("Indestructibles"), blocks = Map("Destructibles");
            ground.SetTile(Vector3Int.zero, StageTiles.Ground("1"));
            if (buried) walls.SetTile(Vector3Int.zero, StageTiles.Wall("1"));
            var game = new GameObject("game").AddComponent<GameManager>();
            game.transform.SetParent(root.transform, false);
            (game.groundTilemap, game.indestructibleTilemap, game.destructibleTilemap) = (ground, walls, blocks);
            var bomber = new GameObject("bomber", typeof(BoxCollider2D)).AddComponent<BombController>();
            bomber.transform.SetParent(root.transform, false);
            void Give(string field, object value) => typeof(BombController).GetField(field, any).SetValue(bomber, value);
            Give("_gm", game);
            Give("stageBoundsTiles", walls);
            Give("destructibleTiles", blocks);
            var prefab = new GameObject("prize");
            prefab.transform.SetParent(root.transform, false);
            var spawning = (System.Collections.IEnumerator)typeof(BombController).GetMethod("SpawnHiddenObjectAfterDelay", any)
                .Invoke(bomber, new object[] { prefab, Vector3Int.zero, root.transform, 0f });
            for (int i = 0; i < 10 && spawning.MoveNext(); i++) { }
            int prizes = root.GetComponentsInChildren<Transform>(true).Count(item => item.name.StartsWith("prize"));
            Assert.That(prizes, Is.EqualTo(buried ? 1 : 2));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // Solid ground would trap every player where the match starts.
    [Test]
    public void PlayersCanWalkOnEveryGroundAndNeverThroughWallsOrBlocks()
    {
        var map = new GameObject("map", typeof(Grid), typeof(Tilemap)).GetComponent<Tilemap>();
        var picture = Sprite.Create(new Texture2D(16, 16), new Rect(0, 0, 16, 16), Vector2.one * 0.5f, 16f);
        try
        {
            Tile.ColliderType Shape(TileBase tile)
            {
                map.SetTile(Vector3Int.zero, tile);
                return map.GetColliderType(Vector3Int.zero);
            }
            foreach (string id in StageTiles.Themes)
            {
                Assert.That(Shape(StageTiles.Ground(id)), Is.EqualTo(Tile.ColliderType.None), "ground " + id);
                Assert.That(Shape(StageTiles.Wall(id)), Is.Not.EqualTo(Tile.ColliderType.None), "wall " + id);
                Assert.That(Shape(StageTiles.Block(id)), Is.Not.EqualTo(Tile.ColliderType.None), "block " + id);
            }
            foreach (int frames in new[] { 1, 4 })
            foreach (bool solid in new[] { false, true })
            {
                var own = new StageUserTiles.Entry { name = "own", frames = Enumerable.Repeat(picture, frames).ToArray(), solid = solid };
                Assert.That(Shape(own.Tile) != Tile.ColliderType.None, Is.EqualTo(solid), frames + " frames");
            }
        }
        finally
        {
            Object.DestroyImmediate(map.gameObject);
        }
    }

    [Test]
    public void TunnelsLinkEveryTrackOfTheMysteryCarts()
    {
        for (int variant = 0; variant < 5; variant++)
        {
            var layout = new CustomLayout(StageTemplates.FromArena(12, variant));
            Assert.IsTrue(layout.HasTunnels, "variant " + variant);
            Assert.GreaterOrEqual(layout.Tunnels.Count, 3, "variant " + variant);
            foreach (var track in layout.Tunnels)
            {
                Assert.AreEqual(StageGimmick.Tunnel, layout.Gimmick(track[^1].x, track[^1].y));
                Assert.AreEqual(13, layout.RailTile(track[^1].x, track[^1].y, false));
                for (int i = 1; i < track.Count; i++) Assert.AreEqual(1, (track[i] - track[i - 1]).sqrMagnitude);
            }
            var random = layout.PlacementCells(1);
            foreach (var track in layout.Tunnels)
            {
                var exit = layout.ExitBeside(track[0], track[0] - track[1]);
                Assert.IsFalse(layout.IsWall(exit.x, exit.y) || random.Contains(new Vector3Int(exit.x, exit.y)), "variant " + variant + " exit " + exit);
            }
            var first = layout.Tunnels[0][0];
            Assert.AreEqual(StageGimmick.Station, layout.Gimmick(first.x, first.y));
        }
    }

    [Test]
    public void OneTunnelAloneIsReportedAndLeavesTheTrackAlone()
    {
        var draft = new StageDraft(StageTemplates.Open());
        draft.Paint(StageBrush.Of(StageGimmick.Station), 4, 5);
        for (int x = 5; x < 8; x++) draft.Paint(StageBrush.Of(StageGimmick.Rail), x, 5);
        draft.Paint(StageBrush.Of(StageGimmick.Tunnel), 8, 5);
        var layout = draft.Layout;
        Assert.IsFalse(layout.HasTunnels);
        Assert.IsTrue(layout.Issues.Any(issue => issue.key == "TunnelAlone"));
        Assert.AreEqual(4, layout.RailRoute(false).Count);
    }

    [Test]
    public void EveryBoilerLightsItsOwnFuse()
    {
        var draft = new StageDraft(StageTemplates.Open(), true);
        draft.Paint(StageBrush.Of(StageGimmick.Boiler), 4, 3);
        draft.Paint(StageBrush.Of(StageGimmick.Boiler), 8, 7);
        foreach (var (x, y) in new[] { (6, 3), (7, 3), (6, 7), (5, 7), (4, 7) }) draft.Paint(StageBrush.Of(StageGimmick.Fuse), x, y);
        Assert.IsEmpty(draft.Layout.Issues);
        Assert.That(draft.Layout.Fuses.Select(fuse => fuse.Count), Is.EqualTo(new[] { 2, 3 }));
        Assert.AreEqual(new Vector2Int(6, 3), draft.Layout.Fuses[0][0]);
        Assert.AreEqual(new Vector2Int(6, 7), draft.Layout.Fuses[1][0]);
        // One line between two boilers is one fuse.
        draft.Paint(StageBrush.Of(StageGimmick.Fuse), 8, 3);
        Assert.IsTrue(draft.Layout.FuseJoins(new Vector2Int(7, 3), new Vector2Int(8, 3)));
        Assert.IsFalse(draft.Layout.FuseJoins(new Vector2Int(6, 3), new Vector2Int(8, 3)));
    }

    [Test]
    public void TheBoilerDoorTakesTheBombThatLightsIt()
    {
        var draft = new StageDraft(StageTemplates.Open());
        draft.Paint(StageBrush.Of(StageGimmick.Boiler), 6, 4);
        Assert.IsTrue(draft.Layout.IsBoilerDoor(6, 6));
    }

    // Both sides of these arenas are drawn with the same pieces, so one side has to be a reflection of the other.
    [TestCase("5"), TestCase("6"), TestCase("9"), TestCase("11"), TestCase("15"), TestCase("18")]
    public void TheRightSideOfABorderReflectsTheLeft(string id)
    {
        var turns = new Dictionary<Vector3Int, (TileBase tile, Matrix4x4 matrix)>();
        foreach (var part in StageTiles.Frame(id).parts)
            if (part.layer == 1) foreach (var cell in part.cells) turns[cell] = (part.tile, CustomArena.Turn(part.turn));
        int same = 0;
        for (int y = -5; y < 4; y++)
            foreach (var (left, right) in new[] { (-9, 7), (-8, 6) })
            {
                if (!turns.TryGetValue(new Vector3Int(left, y, 0), out var one) || !turns.TryGetValue(new Vector3Int(right, y, 0), out var two) || one.tile != two.tile) continue;
                same++;
                Assert.Less(one.matrix.m00 * two.matrix.m00, 0f, $"{id}: {right},{y}");
            }
        Assert.Greater(same, 0);
    }

    // Whoever walks in the editor has to answer the barrel, with a picture of their own or the common flat one.
    [Test]
    public void EveryEnemyOfTheEditorCanBeFlattened()
    {
        foreach (var entry in StageFoes.All.entries)
        {
            var prefab = StageFoe.Load(entry.id).prefab;
            Assert.IsTrue(prefab.TryGetComponent<EnemyMovementController>(out _), entry.id);
            Assert.IsTrue(prefab.TryGetComponent<Collider2D>(out _), entry.id);
            Assert.IsTrue(prefab.GetComponentsInChildren<SpriteRenderer>(true).Length > 0, entry.id);
        }
        foreach (var type in typeof(EnemyMovementController).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(EnemyMovementController))))
            if (type.GetMethod("TryBarrelCrushStun", new[] { typeof(float) }) is { } crush)
                Assert.AreEqual(typeof(EnemyMovementController), crush.GetBaseDefinition().DeclaringType, type.Name + " hides the method that the barrel calls");
    }

    [Test]
    public void TheExitIgnoresWhoeverTravelsOverIt()
    {
        var exit = new GameObject("Exit", typeof(BoxCollider2D)).AddComponent<EndStagePortal>();
        var traveller = new GameObject("Traveller", typeof(Rigidbody2D), typeof(BoxCollider2D)) { tag = "Player" };
        try
        {
            traveller.AddComponent<MovementController>();
            var body = traveller.GetComponent<Collider2D>();
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(EndStage).GetField("isUnlocked", hidden).SetValue(exit, true);
            typeof(EndStagePortal).GetField("open", hidden).SetValue(exit, true);
            bool Opens() => (bool)typeof(EndStage).GetMethod("CanTrigger", hidden).Invoke(exit, new object[] { body });
            Assert.IsTrue(Opens());
            body.enabled = false;
            Assert.IsFalse(Opens());
        }
        finally { Object.DestroyImmediate(exit.gameObject); Object.DestroyImmediate(traveller); }
    }
}
