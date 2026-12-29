using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts.SaveSystem;
using NUnit.Framework;
using UnityEngine;

public sealed class CommunityEditModeTests
{
    string sandbox, before;

    [SetUp]
    public void SetUp()
    {
        before = Environment.GetEnvironmentVariable("SB6_SAVE_DIRECTORY");
        sandbox = Path.Combine(Path.GetTempPath(), "sb6-community-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("SB6_SAVE_DIRECTORY", sandbox);
        CommunityBook.ResetStatics();
    }

    [TearDown]
    public void TearDown()
    {
        Environment.SetEnvironmentVariable("SB6_SAVE_DIRECTORY", before);
        CommunityBook.ResetStatics();
        if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true);
    }

    static CustomAdventure Island()
    {
        var adventure = CustomAdventure.Create("Ilha");
        adventure.stages.Add(StageTemplates.Populate(StageTemplates.FromArena(3, 0)));
        adventure.stages.Add(StageTemplates.BossRoom(1));
        adventure.stages.Add(StageTemplates.BossRoom(3));
        return adventure.Normalize();
    }

    static CommunityStage Listed(CustomAdventure adventure, string id = "ABC234") => new()
        { id = id, name = "Ilha", author = "ANA", kind = CommunityStage.Adventure, code = CommunityCode.Of(adventure), parts = adventure.stages.Count };

    static CommunityStage Listed(CustomStage stage, string id = "XYZ789") => new()
        { id = id, name = "Arena", author = "BIA", kind = CommunityStage.Battle, code = CommunityCode.Of(stage), parts = 1 };

    [Test]
    public void ProofBelongsToTheDrawingAndNotToItsName()
    {
        var adventure = Island();
        Assert.That(CommunityBook.ProofOf(adventure), Is.Zero);
        CommunityBook.RememberProof(adventure, 83.45f);
        CommunityBook.RememberProof(adventure, 90f);
        CommunityBook.ResetStatics(); // The game was closed.
        Assert.That(CommunityBook.ProofOf(adventure), Is.EqualTo(83450).Within(1));

        var renamed = adventure.Copy().Renewed();
        renamed.name = "Outra";
        renamed.stages[0].name = "x";
        Assert.That(CommunityBook.ProofOf(renamed), Is.GreaterThan(0), "a name is not a new adventure");

        var changes = new (string what, Action<CustomAdventure> change)[]
        {
            ("wall", a => a.stages[0].wallCells = CustomStage.Set(a.stages[0].wallCells, 60, a.stages[0].wallCells[60] == '#' ? '.' : '#')),
            ("enemy", a => a.stages[0].enemies = new string('.', CustomStage.Cells)),
            ("boss", a => a.stages[1].bossLife = 6), ("rule", a => a.stages[1].rules ^= 1), ("effect", a => a.stages[1].effects ^= 1),
            ("order", a => a.stages.Reverse()), ("fewer", a => a.stages.RemoveAt(2)), ("more", a => a.stages.Add(StageTemplates.BossRoom(2)))
        };
        foreach (var (what, change) in changes)
        {
            var other = adventure.Copy();
            change(other);
            Assert.That(CommunityBook.ProofOf(other), Is.Zero, what);
        }
    }

    [Test]
    public void TheKeyIsSecretStableAndNeverPartOfTheSave()
    {
        string key = CommunityBook.Key;
        Assert.That(key, Does.Match("^[0-9a-f]{64}$"));
        CommunityBook.ResetStatics();
        Assert.That(CommunityBook.Key, Is.EqualTo(key));
        CommunityBook.RememberRun("ABC234", "token");
        CommunityBook.RememberRun("ABC234", "newer");
        File.WriteAllText(Path.Combine(sandbox, "community.json"), "{broken"); // The battery ran out while writing.
        CommunityBook.ResetStatics();
        Assert.That(CommunityBook.Key, Is.EqualTo(key));
        Assert.That(SaveSystem.CaptureRoomOwnerSave(), Does.Not.Contain(key));
    }

    [Test]
    public void AListedStageOpensWithItsNumberAndAStableId()
    {
        var listed = Listed(Island());
        Assert.That(listed.Normalize(), Is.True);
        Assert.That(listed.ShownId, Is.EqualTo("ABC-234"));
        Assert.That(listed.AdventureStages.id, Is.EqualTo("c-ABC234"));
        Assert.That(listed.AdventureStages.stages.Select(stage => stage.community).Distinct(), Is.EqualTo(new[] { "ABC234" }));
        Assert.That(listed.AdventureStages.Copy().stages.All(stage => stage.community == "ABC234" && stage.adventure == "c-ABC234"), Is.True, "the run works on a copy");
        Assert.That(CommunityCode.Digest(listed.AdventureStages), Is.EqualTo(CommunityCode.Digest(Island2(listed))));
        Assert.That(listed.Missing, Is.Zero);

        var battle = Listed(StageTemplates.FromArena(9, 0));
        Assert.That(battle.BattleStage.community, Is.EqualTo("XYZ789"));
        Assert.That(battle.BattleStage.InAdventure, Is.False);
        Assert.That(battle.BattleStage.name, Is.EqualTo("Arena"));

        // A code from anywhere else cannot pretend to be a published stage.
        var crafted = battle.BattleStage.Copy();
        Assert.That(CustomStage.FromCode(crafted.ToCode()).community, Is.Empty);
        Assert.That(CustomAdventure.FromCode(listed.AdventureStages.ToCode()).stages.All(stage => stage.community == ""), Is.True);

        static CustomAdventure Island2(CommunityStage source) => CustomAdventure.FromCode(source.code);
    }

    [Test]
    public void BrokenEntriesOfTheListNeverOpen()
    {
        var good = Listed(StageTemplates.FromArena(1, 0));
        foreach (string code in new[] { "SB6-", "SB6-AAAA", "x", good.code.Substring(0, 60), Listed(Island()).code })
        {
            var stage = new CommunityStage { id = "ABC234", name = "x", kind = CommunityStage.Battle, code = code };
            Assert.That(stage.Readable, Is.False, code);
        }
        Assert.That(new CommunityStage { id = "ABC234", name = "x", kind = "new kind", code = good.code }.Normalize(), Is.False);
        Assert.That(new CommunityStage { id = "ABC234", name = "", code = good.code }.Normalize(), Is.False);
    }

    // ----- Codes of every version -----

    // Published on 26 December 2026. These texts may never change, and every later version has to open them.
    static readonly string[] published = File.Exists("Assets/Tests/EditMode/Editor/CommunityCodes.txt") ? File.ReadAllLines("Assets/Tests/EditMode/Editor/CommunityCodes.txt") : Array.Empty<string>();

    [Test]
    public void CodesPublishedInTheFirstVersionStillOpenTheSame()
    {
        Assert.That(published.Length, Is.GreaterThanOrEqualTo(24));
        foreach (string line in published)
        {
            // What it is, what it holds, and the code.
            var parts = line.Split('|');
            var listed = new CommunityStage { id = "ABC234", name = "x", kind = parts[0], code = parts[2] };
            Assert.That(listed.Readable, Is.True, line);
            Assert.That(listed.Missing, Is.Zero, line);
            Assert.That(Summary(listed), Is.EqualTo(parts[1]), line);
        }
    }

    static string Summary(CommunityStage listed)
    {
        var stages = listed.IsAdventure ? listed.AdventureStages.stages : new List<CustomStage> { listed.BattleStage };
        return string.Join(";", stages.Select(stage =>
        {
            int Count(string cells) => cells.Count(c => c != CustomStage.Empty);
            return $"{Count(stage.wallCells)} {Count(stage.blockCells)} {Count(stage.gimmicks)} {stage.EnemyCount} {stage.boss} {stage.bossMount} {stage.effects} {stage.rules} {stage.ground} {string.Join(",", stage.spawns)} {string.Join(",", stage.items)} {string.Join(",", stage.bossItems)} {string.Join(",", stage.foes)}";
        }));
    }

    [Test, Explicit("Writes the fixture once. Run it again only to ADD codes of a new version, never to replace old ones.")]
    public void WriteTheCodesOfThisVersion()
    {
        var lines = new List<string>(published);
        void Add(CommunityStage stage) => lines.Add($"{stage.kind}|{Summary(stage)}|{stage.code}");
        for (int arena = 1; arena <= BattleArenaLayout.Last; arena++)
        {
            var stage = StageTemplates.FromArena(arena, arena % BattleArenaLayout.Count);
            stage.effects = arena * 37 & 1023;
            stage.rules = arena * 11 & 255;
            if (arena % 3 == 0) { stage.customItems = true; stage.items = Enumerable.Range(1, GameManager.BattleModeHiddenDropEntries.Length).ToArray(); }
            Add(Listed(stage.Normalize()));
        }
        var all = CustomAdventure.Create("Tudo");
        for (int kind = 1; kind < StageBoss.Kinds; kind++) all.stages.Add(StageTemplates.BossRoom(kind));
        var foes = StageFoes.All.entries.Select(entry => entry.id).ToArray();
        for (int first = 0; first < foes.Length; first += 20)
        {
            var stage = CustomStage.Blank("x");
            stage.adventure = all.id;
            stage.Normalize();
            for (int i = 0; i < 20 && first + i < foes.Length; i++) stage.SetFoe(26 + 2 * i, foes[first + i]);
            all.stages.Add(stage);
        }
        Add(Listed(all.Normalize()));
        File.WriteAllLines("Assets/Tests/EditMode/Editor/CommunityCodes.txt", lines);
    }

    // Published stages count positions in these lists. New things go to the end, nothing moves or leaves.
    [Test]
    public void OldPlacesInTheListsStayWhereTheyAre()
    {
        string items = string.Join(" ", GameManager.BattleModeHiddenDropEntries.Select(entry => entry.Kind == GameManager.BattleModeHiddenDropEntryKind.Item ? entry.ItemType.ToString() : entry.Kind.ToString()));
        Assert.That(items, Does.StartWith("ExtraBomb BlastRadius SpeedIncrese BombKick BombPunch PierceBomb ControlBomb PowerBomb RubberBomb MagnetBomb FullFire BombPass DestructiblePass InvincibleSuit Heart PowerGlove RandomEggsMin RandomEggsMax Skull LineBomb SearchBomb CherryBomb"));
        Assert.That(string.Join(" ", StageBoss.Items), Does.StartWith("ExtraBomb BlastRadius SpeedIncrese BombKick BombPunch PowerGlove LineBomb FullFire DestructiblePass BombPass PierceBomb ControlBomb PowerBomb RubberBomb MagnetBomb SearchBomb CherryBomb"));
        Assert.That(string.Join(" ", StageBoss.Mounts), Does.StartWith("None Blue Black Purple Green Yellow Pink Red Mole Tank"));
        Assert.That(string.Join(" ", Enum.GetNames(typeof(StageBoss.Kind))), Does.StartWith("None Bomber ClownMask SunMask FreezerVenus"));
        static string Bits<T>() where T : Enum => string.Join(" ", ((T[])Enum.GetValues(typeof(T))).Select(value => $"{value}={Convert.ToInt32(value)}"));
        Assert.That(Bits<CustomStage.Effect>(), Does.StartWith("Rain=1 Snow=2 Heat=4 Sandstorm=8 Darkness=16 Underwater=32 Fish=64 Night=128 Thunder=256 Wind=512"));
        Assert.That(Bits<CustomStage.Rule>(), Does.StartWith("FallingBombs=1 Tractors=2 Regrow=4 WallJump=8 Quake=16 FireGrows=32 Farewell=64 ItemRain=128"));
        Assert.That(CustomStage.Width * CustomStage.Height, Is.EqualTo(143));
        foreach (string theme in "1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 21 22 23 1-2 1-3 1-5 2-7 3-5 3-6".Split(' ')) Assert.That(StageTiles.IsKnown(theme), Is.True, theme);
    }

    [Test]
    public void AStageOfANewerGameOpensWithoutThePiecesThisOneLacks()
    {
        var stage = StageTemplates.Populate(StageTemplates.FromArena(5, 0));
        stage.adventure = "x";
        stage.Normalize();
        string foe = stage.foes[0];
        string json = stage.ToJson().Replace("\"version\":1", "\"version\":7,\"laser\":{\"power\":9},\"tides\":[1,2]")
            .Replace($"\"{foe}\"", "\"DragonFromTheFuture\"").Replace("\"ground\":\"5\"", "\"ground\":\"99\"");
        Assert.That(json, Does.Contain("DragonFromTheFuture").And.Contain("\"99\""));
        string code = CustomStage.Pack("SB6-", json);
        Assert.That(CustomStage.FromCode(code), Is.Null, "the own list still refuses what it could damage by saving");
        var listed = new CommunityStage { id = "ABC234", name = "x", kind = CommunityStage.Battle, code = code };
        Assert.That(listed.Readable, Is.True);
        Assert.That(listed.Missing, Is.EqualTo(2));
        Assert.That(listed.BattleStage.wallCells, Is.EqualTo(stage.wallCells));

        var adventure = Island();
        adventure.stages[1].bossCharacter = 987;
        code = CustomStage.Pack("SB6A-", adventure.ToJson().Replace("\"version\":1", "\"version\":7"));
        listed = new CommunityStage { id = "ABC234", name = "x", kind = CommunityStage.Adventure, code = code };
        Assert.That(listed.Missing, Is.EqualTo(1));
        Assert.That(listed.AdventureStages.stages.Count, Is.EqualTo(3));
        Assert.That(listed.AdventureStages.stages[1].bossCharacter, Is.Zero);
    }

    [Test]
    public void OwnPicturesNeverTravel()
    {
        var stage = CustomStage.Blank("Minha");
        stage.ground = "@secret";
        stage.wallCells = CustomStage.Set(stage.wallCells, 14, stage.Symbol("@family photo"));
        Assert.That(CommunityCode.HasUserTiles(stage), Is.True);
        Assert.That(stage.ground, Is.EqualTo("@secret"));
        var sent = CustomStage.FromCode(CommunityCode.Of(stage));
        Assert.That(sent.ToJson(), Does.Not.Contain("@"));
        Assert.That(CommunityCode.HasUserTiles(sent), Is.False);
        Assert.That(stage.ground, Is.EqualTo("@secret"), "the original keeps its pictures");
    }

    [Test]
    public void BigAdventuresFitTheServer()
    {
        var adventure = CustomAdventure.Create("Grande");
        for (int i = 0; i < CustomAdventure.MaxStages; i++) adventure.stages.Add(StageTemplates.Populate(StageTemplates.Surprise(i)));
        Assert.That(CommunityCode.Of(adventure.Normalize()).Length, Is.LessThan(65536 / 2));
    }

    // ----- Stages kept on this device -----

    [Test]
    public void PlayedStagesJoinTheListsOnThisDeviceAndInRooms()
    {
        var original = SaveSystem.Data;
        try
        {
            SetSave(new SaveData());
            SaveSystem.StoreCustomStage(StageTemplates.FromArena(2, 0));
            var battle = Listed(StageTemplates.FromArena(9, 0));
            SaveSystem.ChooseCommunityBattle(battle);
            Assert.That(SaveSystem.BattleCustomStages.Select(stage => stage.community), Is.EqualTo(new[] { "", "XYZ789" }));
            Assert.That(SaveSystem.GetBattleModeStageIndex(), Is.EqualTo(BattleArenaLayout.CustomStage));
            Assert.That(SaveSystem.OwnBattleStages, Is.EqualTo(1), "Battle Mode shows them in two places");
            Assert.That(CustomStage.FromJson(SaveSystem.BattleConfigurationData.battleCustomStage).community, Is.EqualTo("XYZ789"));

            // A new stage of the player moves the list, not the choice.
            var newer = StageTemplates.FromArena(4, 0);
            SaveSystem.StoreCustomStage(newer);
            Assert.That(SaveSystem.BattleConfigurationData.battleVariant, Is.EqualTo(2));
            SaveSystem.DeleteCustomStage(newer.id);
            Assert.That(CustomStage.FromJson(SaveSystem.BattleConfigurationData.battleCustomStage).community, Is.EqualTo("XYZ789"));

            for (int i = 0; i < SaveSystem.MaxPicks + 3; i++)
            {
                SaveSystem.PickCommunityStage(Listed(Island(), "AAA" + (234 + i)));
                SaveSystem.PickCommunityStage(Listed(Island(), "AAA" + (234 + i)));
            }
            Assert.That(SaveSystem.CommunityAdventures.Count, Is.EqualTo(SaveSystem.MaxPicks));
            Assert.That(SaveSystem.CommunityAdventures[0].stages[0].community, Is.EqualTo("AAA" + (234 + SaveSystem.MaxPicks + 2)));
            Assert.That(SaveSystem.BattleCustomStages.Count, Is.EqualTo(2), "adventures never push battle stages out");
            Assert.That(SaveSystem.Adventures, Is.Empty, "the stages of others are not the player's own");

            SaveSystem.ChooseCommunityAdventure(Listed(Island(), "AAA240"));
            var normal = JsonUtility.FromJson<SaveData>(SaveSystem.CaptureRoomOwnerSave(false));
            Assert.That(normal.communityChosen, Is.EqualTo("c-AAA240"));
            Assert.That(normal.communityPicks[0].id, Is.EqualTo("AAA240"));
            Assert.That(normal.communityPicks.All(pick => pick.kind == CommunityStage.Adventure), Is.True);
            Assert.That(SaveSystem.CaptureRoomOwnerSave(false).Length, Is.LessThan(131072));
            var arena = JsonUtility.FromJson<SaveData>(SaveSystem.CaptureRoomOwnerSave(true));
            Assert.That(arena.communityPicks.Single().id, Is.EqualTo("XYZ789"));
            Assert.That(SaveSystem.TakeChosenAdventure(), Is.Empty, "only the first room opens on it");
        }
        finally { SetSave(original); }
    }

    static void SetSave(SaveData value)
    {
        var field = typeof(SaveSystem).GetField("data", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        field.SetValue(null, value);
        typeof(SaveSystem).GetMethod("NormalizeProfile", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] { value, false });
    }

    [Test]
    public void EveryAnswerOfTheServerHasAText()
    {
        var reasons = new HashSet<string>();
        string code = File.ReadAllText("Tools/RoomDirectory/supervisor.py");
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(code, "CommunityRefusal\\(\\d+, \"(\\w+)\"\\)")) reasons.Add(match.Groups[1].Value);
        reasons.UnionWith(new[] { "offline", "player", "slow", "missing", "invalid", "storage" });
        Assert.That(reasons.Count, Is.GreaterThan(9));
        foreach (string reason in reasons) Assert.That(StageText.Has("Community_" + reason), Is.True, reason);
        foreach (string kind in new[] { CommunityStage.Adventure, CommunityStage.Battle }) Assert.That(CommunityQuery.Kinds, Does.Contain(kind)); // Each mode shows only its own.
        foreach (string sort in CommunityQuery.Sorts) { Assert.That(StageText.Has("Sort_" + sort), Is.True, sort); Assert.That(code, Does.Contain($"\"{sort}\":")); }
        foreach (string show in CommunityQuery.Shows) { Assert.That(StageText.Has("Show_" + show), Is.True, show); if (show != CommunityQuery.Recent) Assert.That(code, Does.Contain($"\"{show}\":")); }
        foreach (string name in StageMini.Names) Assert.That(StageMini.Get(name).rect.width, Is.EqualTo(8), name);
        Assert.That(code, Does.Contain("LIMIT = 20"));
    }

    [Test]
    public void ClearRatesNeverHideARealClear()
    {
        Assert.That(new CommunityStage().ClearRate, Is.Zero);
        Assert.That(new CommunityStage { plays = 5000, clears = 1 }.ClearRate, Is.EqualTo(1));
        Assert.That(new CommunityStage { plays = 3, clears = 2 }.ClearRate, Is.EqualTo(67));
        Assert.That(new CommunityStage { plays = 3, clears = 3 }.ClearRate, Is.EqualTo(100));
    }
}
