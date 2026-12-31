using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class RoguelikeEditModeTests
{
    static RogueSnapshot Moment()
    {
        var plan = RogueRooms.Build(7, 3, false, 2, 0, false, new List<string>());
        var state = new RogueState { seed = 7, room = 3, sparks = 12, seconds = 90f };
        foreach (int id in new[] { 1, 2 }) state.players.Add(new RoguePlayer { id = id, gold = id * 5 });
        var moment = new RogueSnapshot { version = 1, state = state, stage = plan.stage.ToJson() };
        moment.people.Add(new RogueSnapshot.Person { id = 1, life = 2, place = new Vector2(1f, 2f) });
        moment.people.Add(new RogueSnapshot.Person { id = 2, down = true });
        moment.foes.Add(new RogueSnapshot.Foe { kind = "Foe", life = 4, full = 9 });
        moment.bombs.Add(new RogueSnapshot.Charge { owner = 2, fuse = 0.7f });
        return moment;
    }

    static RogueSnapshot Again(RogueSnapshot moment) => RogueSave.Read(RogueSave.Pack(JsonUtility.ToJson(moment)));

    [Test]
    public void AKeptRunComesBackAsItWas()
    {
        var moment = Moment();
        Assert.That(JsonUtility.ToJson(Again(moment)), Is.EqualTo(JsonUtility.ToJson(moment)));
    }

    [Test]
    public void ABrokenOrTamperedRunIsRefused()
    {
        Assert.That(RogueSave.Read(null), Is.Null);
        Assert.That(RogueSave.Read(new byte[] { 1, 2, 3, 4 }), Is.Null);
        Assert.That(RogueSave.Read(RogueSave.Pack("{")), Is.Null);
        Assert.That(RogueSave.Read(RogueSave.Pack(new string(' ', 3 << 20))), Is.Null, "longer than any run");
        void Refused(string what, Action<RogueSnapshot> change)
        {
            var moment = Moment();
            change(moment);
            Assert.That(Again(moment), Is.Null, what);
        }
        Refused("another version", moment => moment.version = 99);
        Refused("a room that does not exist", moment => moment.state.room = 999);
        Refused("a run that is over", moment => moment.state.phase = (int)RoguePhase.Lost);
        Refused("nobody stands", moment => moment.people[0].down = true);
        Refused("no stage", moment => moment.stage = "");
        Refused("a player without a body", moment => moment.people.RemoveAt(1));
        var odd = Moment();
        odd.state.sparks = int.MaxValue;
        odd.foes[0].life = 0;
        Assert.That(Again(odd).state.sparks, Is.LessThanOrEqualTo(5000));
        Assert.That(Again(odd).foes, Is.Empty);
    }

    [Test]
    public void AKeptRunFitsTheSeatsOfTheNewRoom()
    {
        var moment = Moment();
        Assert.That(RogueSave.Seat(moment, new[] { 3 }), Is.False, "another number of players");
        Assert.That(RogueSave.Seat(moment, new[] { 4, 2 }), Is.True);
        Assert.That(moment.state.players.ConvertAll(build => build.id), Is.EqualTo(new[] { 2, 4 }));
        Assert.That(moment.people.ConvertAll(person => person.id), Is.EqualTo(new[] { 2, 4 }));
        Assert.That(moment.bombs[0].owner, Is.EqualTo(4));
    }

    [Test]
    public void LeavingAndGoingOnPaysOnce()
    {
        var once = new RogueProfile();
        var often = new RogueProfile();
        once.Finish(new RogueTally { runs = 1, kills = 9 }, 30, 100f, 5);
        often.Finish(new RogueTally { runs = 1, kills = 4 }, 10, 50f, 5);
        often.Finish(new RogueTally { runs = 1, kills = 4 }, 10, 50f, 5);
        often.Finish(new RogueTally { runs = 1, kills = 9 }, 30, 100f, 5);
        Assert.That((often.wallet, often.tally.runs, often.tally.kills), Is.EqualTo((once.wallet, once.tally.runs, once.tally.kills)));
        often.Finish(new RogueTally { runs = 1, kills = 1 }, 3, 10f, 6);
        Assert.That((often.wallet, often.tally.runs), Is.EqualTo((33, 2)), "another run counts again");
    }

    [Test]
    public void EveryRoomOfManyRunsCanBePlayedByOneToFour()
    {
        for (int seed = 1; seed <= 12; seed++)
        for (int players = 1; players <= 4; players += 3)
        {
            var recent = new List<string>();
            for (int room = 0; room < RogueRun.Rooms; room++)
            {
                var plan = RogueRooms.Build(seed, room, room % 5 == 1, players, 0, false, recent);
                Assert.That(plan, Is.Not.Null, $"seed {seed} room {room}");
                Assert.That(recent, Does.Not.Contain(plan.room), $"seed {seed} room {room}");
                recent.Add(plan.room);
                int place = room % RogueRun.RoomsPerWorld + 1;
                bool boss = place == RogueRun.RoomsPerWorld;
                Assert.That(plan.reward, Is.GreaterThanOrEqualTo(0));
                Assert.That(plan.doors.Length, Is.GreaterThanOrEqualTo(2), plan.room);
                Assert.That(plan.eliteFoe != null, Is.EqualTo(place == RogueRun.EliteRoom));
                Assert.That(plan.stage.boss, Is.EqualTo(boss ? (int)StageBoss.Kind.Bomber : 0));
                if (!boss) Assert.That(new CustomLayout(plan.stage).Foes(), Is.Not.Empty, plan.room);
            }
        }
    }

    [Test]
    public void SnowballsOfARunHangOverTheFirstRow()
    {
        int found = 0;
        for (int seed = 1; seed <= 12; seed++)
        for (int room = 0; room < RogueRun.Rooms; room++)
        {
            var plan = RogueRooms.Build(seed, room, false, 1, 0, false, new List<string>());
            var layout = new CustomLayout(plan.stage);
            for (int cell = 0; cell < CustomStage.Cells; cell++)
            {
                if (plan.stage.gimmicks[cell] != StageGimmick.SnowBall) continue;
                found++;
                Assert.That(cell, Is.LessThan(CustomStage.Width), plan.room);
                Assert.That(layout.Gimmick(cell, 0), Is.EqualTo(StageGimmick.SnowBall), plan.room);
                Assert.That(layout.IsFixedBlock(cell), Is.True, plan.room);
                Assert.That(System.Array.IndexOf(plan.doors, cell), Is.LessThan(0), plan.room);
            }
        }
        Assert.That(found, Is.GreaterThan(0));
    }

    [Test]
    public void TheRoomBeforeARivalIsCalmAndHasPlaceForEverybody()
    {
        foreach (var stop in new[] { RogueStop.Shop, RogueStop.Gift })
        for (int seed = 1; seed <= 12; seed++)
        for (int world = 0; world < RogueRun.Worlds; world++)
        for (int players = 1; players <= 4; players++)
        {
            var plan = RogueRooms.BuildStop(seed, world * RogueRun.RoomsPerWorld + RogueRun.RoomsPerWorld - 2, stop, players);
            Assert.That(plan, Is.Not.Null);
            var layout = new CustomLayout(plan.stage);
            Assert.That(layout.Foes(), Is.Empty, plan.room);
            Assert.That(plan.stage.blockCells, Does.Not.Contain(CustomStage.Always.ToString()), plan.room);
            Assert.That(plan.doors, Has.Length.EqualTo(3));
            Assert.That(plan.doors, Has.No.Member(plan.stage.spawns[0]), plan.room);
            for (int one = 0; one < plan.doors.Length; one++)
            for (int two = 0; two < one; two++)
                Assert.That(RogueDirector.Beside(plan.doors[one], plan.doors[two]), Is.False, plan.room + ": a door hides another one");
            // The row of the stock, and a second one for a group.
            for (int i = 0; i < RogueRun.StockSize; i++)
            for (int row = 0; stop == RogueStop.Shop && row < 2; row++)
            {
                int cell = plan.reward + row * 2 * CustomStage.Width + i * 2 - (RogueRun.StockSize - 1);
                Assert.That(layout.IsWall(cell % CustomStage.Width, cell / CustomStage.Width), Is.False, $"{plan.room} {cell}");
            }
            if (stop == RogueStop.Gift)
                foreach (int cell in new[] { plan.reward - 2, plan.reward, plan.reward + 2 }) Assert.That(layout.IsWall(cell % CustomStage.Width, cell / CustomStage.Width), Is.False, plan.room);
        }
    }

    [Test]
    public void EveryRunHasThreeDifferentRivalsAndTheyChange()
    {
        var all = new HashSet<int>();
        for (int seed = 1; seed <= 12; seed++)
        {
            var run = new HashSet<int>();
            for (int world = 1; world <= 3; world++) run.Add(RogueRooms.Build(seed, world * RogueRun.RoomsPerWorld - 1, false, 1, 0, false, null).stage.bossCharacter);
            Assert.That(run, Has.Count.EqualTo(3));
            all.UnionWith(run);
        }
        Assert.That(all.Count, Is.GreaterThan(6));
    }

    [Test]
    public void BossesOnlyGetTricksTheyCanDo()
    {
        foreach (var item in RogueContent.Modifiers)
            if (item.boss) foreach (var (stat, _) in RogueStats.Read(item.effects)) Assert.That(stat, Is.Not.EqualTo(RogueStat.blink).And.Not.EqualTo(RogueStat.split).And.Not.EqualTo(RogueStat.regen), item.id);
    }

    [Test]
    public void OutsideTheModeNobodyIsSlowerThanTheBase() =>
        Assert.That(PlayerPersistentStats.ClampSpeedInternal(0), Is.EqualTo(PlayerPersistentStats.MinSpeedInternal));

    [Test]
    public void TheSameSeedDrawsTheSameRoomForEveryPeer()
    {
        for (int room = 0; room < RogueRun.Rooms; room++)
            Assert.That(RogueRooms.Build(77, room, false, 2, 0, false, null).stage.ToJson(), Is.EqualTo(RogueRooms.Build(77, room, false, 2, 0, false, null).stage.ToJson()));
    }

    [Test]
    public void ContentIsCompleteInFourLanguages()
    {
        var ids = new HashSet<string>();
        foreach (var list in new[] { RogueContent.Characters, RogueContent.Relics, RogueContent.Curses, RogueContent.Upgrades, RogueContent.Modifiers, RogueContent.Bombs })
        foreach (var item in list)
        {
            Assert.That(ids.Add(item.id), item.id);
            Assert.That(item.name.Length, Is.EqualTo(4), item.id);
            Assert.That(item.desc.Length, Is.EqualTo(4), item.id);
            foreach (string text in item.name) Assert.That(text, Is.Not.Empty, item.id);
            foreach (string text in item.desc) Assert.That(text, Is.Not.Empty, item.id);
            Assert.DoesNotThrow(() => { foreach (var _ in RogueStats.Read(item.effects)) { } }, item.id);
        }
        foreach (string key in RogueText.Keys)
        foreach (GameLanguage language in Enum.GetValues(typeof(GameLanguage)))
            Assert.That(RogueText.Get(key, language), Is.Not.Empty, key);
        foreach (var foe in RogueContent.Enemies) Assert.That(StageFoe.Load(foe.id), Is.Not.Null, foe.id);
        foreach (var foe in RogueContent.Elites) Assert.That(StageFoe.Load(foe.id), Is.Not.Null, foe.id);
        // Every relic and every curse has a picture of its own.
        var icons = new HashSet<string>();
        foreach (var list in new[] { RogueContent.Relics, RogueContent.Curses })
        foreach (var item in list)
        {
            Assert.That(RogueArt.Icon(item.icon), Is.Not.Null, item.id);
            Assert.That(icons.Add(item.icon), Is.True, item.id);
        }
        Assert.That(RogueArt.Shop(0) && RogueArt.Shop(1), Is.True);
    }

    [Test]
    public void ANewPlayerOnlyHasTheFirstBomberAndEverythingElseCanBeOpened()
    {
        var profile = new RogueProfile();
        foreach (var character in RogueContent.Characters)
        {
            Assert.That(profile.Has(character), Is.EqualTo(character.id == "Bomberman"), character.id);
            if (character.id == "Bomberman") Assert.That(character.effects, Is.Empty);
        }
        foreach (var list in new[] { RogueContent.Characters, RogueContent.Relics, RogueContent.Curses, RogueContent.Upgrades })
        foreach (var item in list)
            if (item.unlock.Length > 0) Assert.That(RogueProfile.Goal(item.unlock).goal, Is.GreaterThan(0), item.id);
    }

    [Test]
    public void AShortFirstRunOpensSomething()
    {
        var profile = new RogueProfile();
        var opened = profile.Finish(new RogueTally { runs = 1, rooms = 2, best = 3, kills = 9, deaths = 1, sparks = 14 }, 14, 90f);
        Assert.That(opened, Is.Not.Empty);
        Assert.That(profile.wallet, Is.EqualTo(14));
        Assert.That(profile.Nearest().item, Is.Not.Null);
    }

    [Test]
    public void TwoFinishedBombsFuseOnTheNextElite()
    {
        var build = new RoguePlayer { id = 1 };
        var tally = new RogueTally();
        for (int i = 0; i < 3; i++) RogueBombs.Give(build, RogueBombs.Kind.Power, tally);
        for (int i = 0; i < 2; i++) RogueBombs.Give(build, RogueBombs.Kind.Rubber, tally);
        Assert.That(RogueBombs.Wants(build, RogueBombs.Kind.Control), Is.False);
        Assert.That(RogueBombs.Evolve(build, tally), Is.False); // Rubber reaches its last level.
        Assert.That(build.Bomb(RogueBombs.Kind.Rubber).level, Is.EqualTo(3));
        Assert.That(build.fused, Is.False);
        Assert.That(RogueBombs.Evolve(build, tally), Is.True);
        Assert.That(build.fused, Is.True);
        Assert.That(RogueBombs.Evolve(build, tally), Is.False);
    }

    [Test]
    public void TheBombOfADoorFusesTwoFinishedBombsWithoutAnythingToCollect()
    {
        RoguePlayer Build(int one, int two)
        {
            var build = new RoguePlayer { id = 1 };
            for (int i = 0; i < one; i++) RogueBombs.Give(build, RogueBombs.Kind.Power);
            for (int i = 0; i < two; i++) RogueBombs.Give(build, RogueBombs.Kind.Rubber);
            return build;
        }
        var tally = new RogueTally();
        var ready = Build(3, 2);
        Assert.That(RogueBombs.Evolve(ready, tally), Is.False);
        Assert.That(RogueBombs.Complete(ready, tally), Is.True);
        Assert.That(ready.fused, Is.True);
        Assert.That(tally.fusions, Is.EqualTo(1));
        Assert.That(RogueBombs.Complete(ready, tally), Is.False, "only once");
        foreach (var (one, two) in new[] { (3, 1), (2, 2), (3, 0), (0, 0) })
        {
            var build = Build(one, two);
            RogueBombs.Evolve(build, tally);
            Assert.That(RogueBombs.Complete(build, tally), Is.False, $"{one} and {two} still have something to choose");
            Assert.That(build.fused, Is.False);
        }
    }

    [Test]
    public void BombLevelsFollowTheDesign()
    {
        Assert.That(new[] { RogueBombs.PowerReach(1), RogueBombs.PowerReach(2), RogueBombs.PowerReach(3) }, Is.EqualTo(new[] { 5, 10, 15 }));
        Assert.That(new[] { RogueBombs.PierceBlocks(1), RogueBombs.PierceBlocks(2), RogueBombs.PierceBlocks(3) }, Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(new[] { RogueBombs.ControlDelay(1), RogueBombs.ControlDelay(2), RogueBombs.ControlDelay(3) }, Is.EqualTo(new[] { 1f, 0.75f, 0.5f }));
        Assert.That(new[] { RogueBombs.SearchReach(1), RogueBombs.SearchReach(2), RogueBombs.SearchReach(3) }, Is.EqualTo(new[] { 2, 3, 4 }));
        Assert.That(new[] { RogueBombs.SearchSpeed(1, false), RogueBombs.SearchSpeed(2, false), RogueBombs.SearchSpeed(3, false), RogueBombs.SearchSpeed(3, true) }, Is.EqualTo(new[] { 0.25f, 0.5f, 0.75f, 1f }).Within(0.001f));
        Assert.That(new[] { RogueBombs.RubberShare(1), RogueBombs.RubberShare(2), RogueBombs.RubberShare(3) }, Is.EqualTo(new[] { 0.5f, 0.75f, 1f }));
    }

    [Test]
    public void TheCardOfTheSearchBombTellsItsRealSpeed()
    {
        var prefab = Resources.Load<GameObject>("Bombs/SearchBomb");
        float full = prefab.GetComponent<Bomb>().SearchMovementSpeed * new UnityEditor.SerializedObject(prefab.GetComponent<SearchBomb>()).FindProperty("movementSpeedMultiplier").floatValue;
        Assert.That(RogueBombs.SearchFullSpeed, Is.EqualTo(full).Within(0.001f));
        Assert.That(RogueText.BombDetail(RogueBombs.Kind.Search, 3), Does.Contain(2.25f.ToString("0.##")));
    }

    [Test]
    public void TheCollectionShowsCommonRelicsFirstAndTheEasyOnesBeforeTheOthers()
    {
        var sorted = RogueProfile.ByRarity(RogueContent.Relics);
        Assert.That(sorted, Is.EquivalentTo(RogueContent.Relics));
        for (int i = 1; i < sorted.Length; i++)
        {
            Assert.That(sorted[i].rarity, Is.GreaterThanOrEqualTo(sorted[i - 1].rarity));
            if (sorted[i].rarity == sorted[i - 1].rarity) Assert.That(RogueProfile.Effort(sorted[i].unlock), Is.GreaterThanOrEqualTo(RogueProfile.Effort(sorted[i - 1].unlock)));
        }
    }

    [Test]
    public void TheCollectionFillsFourRowsAndKeepsTheGoodSidesOfTheCursesFirst()
    {
        Assert.That(RogueContent.Relics.Length, Is.EqualTo(4 * 12));
        Assert.That(RogueContent.Curses.Length, Is.EqualTo(4 * 11));
        var sorted = RogueProfile.BySide(RogueContent.Curses);
        Assert.That(sorted, Is.EquivalentTo(RogueContent.Curses));
        for (int i = 0; i < sorted.Length; i++)
        {
            Assert.That(sorted[i].kind, Is.EqualTo(i < 22 ? "boon" : "bane"), sorted[i].id);
            if (i % 22 > 0) Assert.That(RogueProfile.Effort(sorted[i].unlock), Is.GreaterThanOrEqualTo(RogueProfile.Effort(sorted[i - 1].unlock)), sorted[i].id);
        }
    }

    [Test]
    public void ABombOfAnEliteRoomComesWithTheLevelThatHadNoBombToGoTo()
    {
        var bare = Carrying(false);
        Assert.That(RogueBombs.NothingToRaise(bare), Is.True);
        Assert.That(RogueBombs.Levels(bare, RogueBombs.Kind.Power, false), Is.EqualTo(1), "anywhere else");
        bare.spare = true;
        Assert.That(RogueBombs.Levels(bare, RogueBombs.Kind.Power, false), Is.EqualTo(2));
        for (int i = 0; i < 2; i++) RogueBombs.Give(bare, RogueBombs.Kind.Power);
        Assert.That(bare.Bomb(RogueBombs.Kind.Power).level, Is.EqualTo(2));
        Assert.That(RogueBombs.Levels(bare, RogueBombs.Kind.Power, false), Is.EqualTo(1), "only a new one");
        Assert.That(RogueBombs.NothingToRaise(Carrying(false, (RogueBombs.Kind.Power, 1))), Is.False, "this one grew already");
        Assert.That(RogueBombs.NothingToRaise(Carrying(false, (RogueBombs.Kind.Power, 3))), Is.True);
        Assert.That(RogueBombs.NothingToRaise(Carrying(false, (RogueBombs.Kind.Power, 3), (RogueBombs.Kind.Rubber, 3))), Is.False, "these two fuse");
        Assert.That(JsonUtility.FromJson<RoguePlayer>(JsonUtility.ToJson(bare)).spare, Is.True, "friends online and a kept run know it");
    }

    [Test]
    public void TheWorkshopIsWrittenDownWhenARunBegins()
    {
        var bought = new List<string> { "a", "a", "b" };
        string kept = RogueRun.Freeze(bought);
        bought.Add("c");
        Assert.That(kept, Is.EqualTo("a,a,b"));
        // A run without any level is not one that still waits for the workshop.
        Assert.That(RogueRun.Freeze(new List<string>()), Is.Not.Empty);
        Assert.That(RogueRun.Freeze(new List<string>()).Split(',', StringSplitOptions.RemoveEmptyEntries), Is.Empty);
    }

    [Test]
    public void AFusedPierceBombHasNoLimitOfBlocks()
    {
        Assert.That(RogueBombs.PierceBlocks(3, true), Is.EqualTo(int.MaxValue));
        Assert.That(RogueBombs.PierceBlocks(3), Is.EqualTo(3), "alone it keeps its levels");
        Assert.That(RogueText.BombDetail(RogueBombs.Kind.Pierce, 3, true), Is.EqualTo(RogueText.Get("DetailPierceFused")));
    }

    [Test]
    public void TwoMealsDoNotAddUp() =>
        Assert.That(new RogueStats().Add("feast:18").Add("feast:14")[RogueStat.feast], Is.EqualTo(14f));

    static RoguePlayer Carrying(bool fused, params (RogueBombs.Kind kind, int level)[] bombs)
    {
        var build = new RoguePlayer { id = 1, fused = fused };
        foreach (var (kind, level) in bombs) build.bombs.Add(new RogueOwnedBomb { kind = (int)kind, level = level });
        return build;
    }

    [Test]
    public void EachBombHasOnePowerAndTheOneForASingleBombGoesFirst()
    {
        const RogueBombs.Kind Search = RogueBombs.Kind.Search, Power = RogueBombs.Kind.Power, Control = RogueBombs.Kind.Control, None = RogueBombs.Kind.None;
        void Next(RoguePlayer build, RogueBombs.Kind[] placed, RogueBombs.Kind first, RogueBombs.Kind second = None)
        {
            var charge = RogueBombs.Next(build, kind => Array.IndexOf(placed, kind) >= 0);
            Assert.That((charge.first, charge.second), Is.EqualTo((first, second)));
            Assert.That(charge.Look, second == None ? Is.Zero : Is.GreaterThan(0));
        }
        var one = Carrying(false, (Search, 1));
        Next(one, new RogueBombs.Kind[0], Search);
        Next(one, new[] { Search }, None);
        var two = Carrying(false, (Search, 2), (Power, 1));
        Next(two, new RogueBombs.Kind[0], Search);
        Next(two, new[] { Search }, Power);
        Next(two, new[] { Search, Power }, None);
        var timed = Carrying(false, (Search, 1), (Control, 1));
        Next(timed, new RogueBombs.Kind[0], Search);
        Next(timed, new[] { Search }, Control);
        Next(timed, new[] { Search, Control }, Control);
        // Whatever was found first, the bomb that only works once is laid first and all the others are of the other kind.
        var late = Carrying(false, (Control, 2), (Power, 1));
        Next(late, new RogueBombs.Kind[0], Power);
        Next(late, new[] { Power }, Control);
        Next(late, new[] { Power, Control }, Control);
        Next(Carrying(true, (Search, 3), (Control, 3)), new RogueBombs.Kind[0], Search, Control);
    }

    [Test]
    public void NoPrizeStandsInTheWayOfAnother()
    {
        // A corridor of one cell: whoever wants the one in the middle has to touch another one first.
        bool Corridor(int x, int y) => y == 0;
        var starts = new List<int> { 0 };
        Assert.That(RogueDirector.StaysReachable(4, new HashSet<int>(), starts, Corridor), Is.True);
        Assert.That(RogueDirector.StaysReachable(6, new HashSet<int> { 4 }, starts, Corridor), Is.False);
        Assert.That(RogueDirector.StaysReachable(2, new HashSet<int> { 4 }, starts, Corridor), Is.False);
        Assert.That(RogueDirector.StaysReachable(6, new HashSet<int> { 4 }, starts, (x, y) => y < 2), Is.True);
        Assert.That(RogueDirector.Touches(1, new[] { 0 }), Is.True);
        Assert.That(RogueDirector.Beside(0, 3 * CustomStage.Width), Is.True, "the sign of the lower door reaches the upper one");
        Assert.That(RogueDirector.Beside(0, 4 * CustomStage.Width), Is.False);
        Assert.That(RogueDirector.Hides(2 * CustomStage.Width, 0), Is.True);
        Assert.That(RogueDirector.Hides(0, 2 * CustomStage.Width), Is.False, "nothing hangs below a door");
        Assert.That(RogueDirector.Touches(CustomStage.Width + 1, new[] { 0 }), Is.True);
        Assert.That(RogueDirector.Touches(2, new[] { 0 }), Is.False);
        Assert.That(RogueDirector.Touches(CustomStage.Width, new[] { CustomStage.Width - 1 }), Is.False, "the end of a row is not beside the start of the next");
    }

    // The walls are '#', what breaks is '+', the players are 'P'.
    static (List<int> cells, List<int> starts, System.Func<int, int, bool> walks) Scattered(params string[] rows)
    {
        char At(int x, int y) => y < rows.Length && x < rows[y].Length ? rows[y][x] : '#';
        bool Walks(int x, int y) => At(x, y) is not ('#' or '+');
        var starts = Enumerable.Range(0, CustomStage.Cells).Where(cell => At(cell % CustomStage.Width, cell / CustomStage.Width) == 'P').ToList();
        var players = starts.ConvertAll(cell => (Vector2)BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width));
        return (RogueDirector.Scatter(1 * CustomStage.Width + 3, new[] { -2, 0, 2 }, starts, Walks, (x, y) => At(x, y) != '#', (_, _) => true, cell => RogueDirector.Crowd(cell, players)), starts, Walks);
    }

    [Test]
    public void TheWordsAboutAFusionFitTheirCards()
    {
        var stage = new GameObject("Cards");
        int language = SaveSystem.Data.language;
        try
        {
            var ui = new StageUi(stage.transform);
            var label = ui.Label(ui.root, new Rect(0f, 0f, 238f, 34f), "", 7f, wrap: true);
            label.enableAutoSizing = false;
            float Tall(string words, float width, float size) { label.fontSize = size; return label.GetPreferredValues(words, width, 1000f).y; }
            foreach (GameLanguage spoken in Enum.GetValues(typeof(GameLanguage)))
            {
                SaveSystem.Data.language = (int)spoken;
                foreach (var one in RogueBombs.All)
                    foreach (var two in RogueBombs.All)
                    {
                        if (one == two) continue;
                        string details = RogueText.BombDetail(one, 3, true), others = RogueText.BombDetail(two, 3, true);
                        Assert.That(Tall(RogueText.Get("FusedText") + "\n" + details + "\n" + others, 238f, 7f), Is.LessThanOrEqualTo(34f), $"pause {spoken} {one} {two}");
                        // Beside the arrows of the pause, at the smallest size of a label.
                        label.fontSize = 6f;
                        Assert.That(label.GetPreferredValues(RogueText.Fused(one, two) + "  " + RogueText.Get("Fused"), 9999f, 100f).x, Is.LessThanOrEqualTo(204f), $"name {spoken} {one} {two}");
                        Assert.That(Tall(details + " " + others, 222f, 5.5f), Is.LessThanOrEqualTo(16f), $"collection {spoken} {one} {two}");
                    }
            }
        }
        finally
        {
            SaveSystem.Data.language = language;
            UnityEngine.Object.DestroyImmediate(stage);
        }
    }

    [Test]
    public void ALineCountsAsAChainFromThePlayerOutwards()
    {
        var line = new List<Vector2> { new(1f, 0f), new(2f, 0f), new(3f, 0f), new(4f, 0f) };
        Assert.That(RogueCombat.ChainOrder(line, Vector2.zero), Is.EqualTo(new[] { 0, 1, 2, 3 }));
        Assert.That(RogueCombat.ChainOrder(line, new Vector2(5f, 0f)), Is.EqualTo(new[] { 3, 2, 1, 0 }));
        Assert.That(RogueCombat.ChainOrder(line, new Vector2(2f, 1f)), Is.EqualTo(new[] { 1, 0, 2, 3 }));
    }

    [Test]
    public void EveryMagnetHasACorridorInFrontOfIt()
    {
        int magnets = 0;
        foreach (var room in RogueContent.Rooms)
            for (int cell = 0; cell < CustomStage.Cells; cell++)
            {
                int turn = StageGimmick.Magnets.IndexOf(room.pieces[cell]), x = cell % CustomStage.Width, y = cell / CustomStage.Width;
                if (turn < 0) continue;
                magnets++;
                Assert.That(x % 2 == 1 && y % 2 == 1, Is.False, $"{room.id}: the magnet at {x},{y} stands in the place of a pillar");
                var step = new[] { Vector2Int.down, Vector2Int.right, Vector2Int.up, Vector2Int.left }[turn]; // Rows grow downwards.
                for (int far = 1; far <= 2; far++)
                {
                    int lane = (y + step.y * far) * CustomStage.Width + x + step.x * far;
                    Assert.That("+ehR", Does.Contain(room.map[lane].ToString()), $"{room.id}: blocks may fall in front of the magnet at {x},{y}");
                    Assert.That(room.pieces[lane], Is.EqualTo('.'), room.id);
                }
                // Two that look at each other throw a bomb back and forth.
                for (int ahead = 1; ; ahead++)
                {
                    int column = x + step.x * ahead, row = y + step.y * ahead;
                    if (!CustomStage.InBounds(column, row) || room.map[row * CustomStage.Width + column] == '#') break;
                    Assert.That(room.pieces[row * CustomStage.Width + column], Is.Not.EqualTo(StageGimmick.Magnets[(turn + 2) % 4]), room.id);
                }
            }
        Assert.That(magnets, Is.GreaterThanOrEqualTo(6));
    }

    [Test]
    public void ThePrizesNeverShutAPlayerIn()
    {
        void Free((List<int> cells, List<int> starts, System.Func<int, int, bool> walks) made)
        {
            Assert.That(made.cells, Has.Count.EqualTo(3));
            foreach (int cell in made.cells)
                foreach (int start in made.starts)
                    Assert.That(RogueDirector.StaysReachable(cell, new HashSet<int>(made.cells.Where(other => other != cell)), new List<int> { start }, made.walks), Is.True, string.Join(",", made.cells));
        }
        // A bay with a single way out, as in the picture that reported it.
        Free(Scattered("++P..#", "+#.#+#", ".......", ".#.#.#.", "......."));
        Free(Scattered("P.....P", "#.#.#.#", ".......", ".#.#.#.", "......."));

        // Closed in by blocks: nothing lies inside, so nothing can hold the player there.
        var (shut, _, _) = Scattered("P..+...", ".#.#.#.", "+++....", ".#.#.#.", ".......");
        Assert.That(shut, Has.Count.EqualTo(3));
        Assert.That(shut.Exists(cell => new[] { 0, 1, 2, 13, 15 }.Contains(cell)), Is.False, string.Join(",", shut));

        // One is closed in and the other is not: the prizes lie together, where the free one walks.
        var (apart, _, walks) = Scattered("P.+....", "++#.#.#", ".......", ".#.#.#.", "......P");
        Assert.That(apart, Has.Count.EqualTo(3));
        foreach (int cell in apart)
            Assert.That(RogueDirector.StaysReachable(cell, new HashSet<int>(apart.Where(other => other != cell)), new List<int> { 4 * CustomStage.Width + 6 }, walks), Is.True);
        Assert.That(Scattered("P.#").cells, Is.Null);
    }

    [Test]
    public void NoDoorShutsAPrizeIn()
    {
        // As it was reported: a corridor with a prize between another prize and the place that the drawing gives to a door.
        bool Hall(int x, int y) => y == 0 || y == 4 || x is 0 or 12 && y < 4;
        const int width = CustomStage.Width;
        var prizes = new HashSet<int> { 4, 6 };
        Assert.That(RogueDirector.Freedom(9, prizes, new List<int> { 4 * width + 2 }, Hall, Hall), Is.Zero);
        var door = RogueDirector.Gates(1, new[] { 9 }, new HashSet<int>(prizes), new List<int> { 4 * width + 2 }, Hall, Hall, (cell, _) => Hall(cell % width, cell / width));
        Assert.That(door, Has.Count.EqualTo(1));
        Assert.That(RogueDirector.Freedom(door[0], prizes, new List<int> { 4 * width + 2 }, Hall, Hall), Is.EqualTo(2), door[0].ToString());
        // Behind a block it is only far away, as long as the way beyond it is free.
        Assert.That(RogueDirector.Freedom(9, new HashSet<int> { 6 }, new List<int> { 0 }, (x, y) => Hall(x, y) && (x, y) != (3, 0) && (x, y) != (0, 2), Hall), Is.EqualTo(1));
    }

    // Both choices of the first room in every drawing it can have, from many places, with all, some and none of the blocks.
    [Test]
    public void EveryPrizeAndDoorOfTheFirstRoomCanBeTaken([Values(2, 3, 5)] int offers)
    {
        const int width = CustomStage.Width;
        var shifts = offers switch { 2 => new[] { -1, 1 }, 3 => new[] { -2, 0, 2 }, _ => new[] { -4, -2, 0, 2, 4 } };
        var bad = new List<string>();
        var rooms = new HashSet<string>();
        int asked = 0, placeless = 0, old = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var plan = RogueRooms.Build(seed, 0, false, 1, 0, false, new List<string>());
            var map = new CustomLayout(plan.stage);
            rooms.Add(plan.room);
            var dice = new System.Random(seed);
            var broken = Enumerable.Range(0, CustomStage.Cells).Select(_ => dice.Next(3) < seed % 4).ToArray();
            bool Breaks(int x, int y) => map.Reaches(x, y) && !map.IsWall(x, y) && !map.HasFootprint(x, y);
            bool Walks(int x, int y) => Breaks(x, y) && (broken[y * width + x] || !map.IsFixedBlock(y * width + x));
            for (int start = seed % 7; start < CustomStage.Cells; start += 7)
            {
                if (!Walks(start % width, start / width)) continue;
                var spawn = map.Spawn(0);
                var starts = new List<int> { RogueDirector.Start(start, spawn.y * width + spawn.x, Breaks) };
                Vector2 player = BattleArenaLayout.CellCenter(start % width, start / width);
                float Gap(int cell) => Vector2.Distance(player, BattleArenaLayout.CellCenter(cell % width, cell / width));
                asked++;
                var prizes = RogueDirector.Scatter(plan.reward, shifts, starts, Walks, Breaks, (_, _) => true, cell => RogueDirector.Crowd(cell, new List<Vector2> { player }));
                if (prizes == null)
                {
                    placeless++;
                    bad.Add($"placeless {plan.room} seed {seed} from {start}: " + string.Join("|", Enumerable.Range(0, CustomStage.Height).Select(y => new string(Enumerable.Range(0, width).Select(x => y * width + x == start ? 'P' : Walks(x, y) ? '.' : Breaks(x, y) ? '+' : map.Reaches(x, y) ? 'o' : '#').ToArray()))));
                    continue;
                }
                var doors = RogueDirector.Gates(3, plan.doors, new HashSet<int>(prizes), starts, Walks, Breaks, (cell, gap) => Walks(cell % width, cell / width) && Gap(cell) >= gap);
                var all = new HashSet<int>(prizes);
                all.UnionWith(doors);
                string where = $"{plan.room} seed {seed} from {start}: prizes {string.Join("/", prizes)} doors {string.Join("/", doors)}";
                if (doors.Count < 3 || all.Count < offers + 3) bad.Add("missing " + where);
                else if (doors.Exists(door => Gap(door) < RogueDirector.DoorGap - 2f)) bad.Add("near " + where);
                // No wall and no door between a player and any of it, and what they could walk to before the doors they still can.
                var before = RogueDirector.Met(starts[0], new HashSet<int>(prizes), Walks);
                before.ExceptWith(RogueDirector.Met(starts[0], all, Walks));
                if (before.Count > 0 || RogueDirector.Met(starts[0], all, Breaks).Count < all.Count) bad.Add("shut " + where);
                // What the drawing alone would have done.
                var plain = new HashSet<int>(prizes);
                plain.UnionWith(plan.doors);
                if (plain.Count == offers + plan.doors.Length && !RogueDirector.StaysReachable(prizes[0], new HashSet<int>(plain.Where(cell => cell != prizes[0])), starts, Breaks)) old++;
            }
        }
        TestContext.WriteLine($"{asked} times in {rooms.Count} rooms, {placeless} without a place for the prizes, {old} shut by the doors of the drawing alone");
        Assert.That(asked, Is.GreaterThan(200));
        Assert.That(bad, Is.Empty, bad.Count + " of " + asked + "\n" + string.Join("\n", bad.Take(12)));
    }

    [Test]
    public void TheCharactersOpenHereWithoutTheAchievements()
    {
        var profile = new RogueProfile();
        Assert.That(profile.CharacterMask(), Is.Zero);
        profile.tally.best = 5; // Tiny Bomber.
        Assert.That(profile.Has(RogueContent.Character(BomberCharacter.TinyBomber)), Is.True);
        Assert.That(UnlockProgress.CanSelectWithMask(BomberCharacter.TinyBomber, profile.CharacterMask()), Is.True);
        Assert.That(UnlockProgress.CanSelectWithMask(BomberCharacter.TinyBomber, new RogueProfile().CharacterMask()), Is.False);
        Assert.That(profile.Remembers(2), Is.False);
        profile.Remember(2, BomberCharacter.TinyBomber, BomberSkin.Palette3);
        var copy = JsonUtility.FromJson<RogueProfile>(JsonUtility.ToJson(profile));
        Assert.That(copy.Remembers(2), Is.True);
        Assert.That((BomberCharacter)copy.characters[1], Is.EqualTo(BomberCharacter.TinyBomber));
    }

    [Test]
    public void EveryEnemyHasEyesForTheDark()
    {
        foreach (var foe in RogueContent.Enemies) Assert.That(EnemyEyes.Of(StageFoe.Load(foe.id).name), Is.Not.Empty, foe.id);
        Assert.That(StageGimmickArt.Get().eyes, Is.Not.Null);
    }

    [Test]
    public void PrizesPreferPlacesAwayFromThePlayers()
    {
        var player = new List<Vector2> { BattleArenaLayout.CellCenter(6, 5) };
        int Cell(int x, int y) => y * CustomStage.Width + x;
        Assert.That(RogueDirector.Crowd(Cell(6, 5), player), Is.GreaterThan(RogueDirector.Crowd(Cell(7, 5), player)));
        Assert.That(RogueDirector.Crowd(Cell(10, 5), player), Is.GreaterThan(0f));
        Assert.That(RogueDirector.Crowd(Cell(11, 5), player), Is.Zero);
        Assert.That(RogueDirector.Crowd(Cell(6, 5), new List<Vector2>()), Is.Zero);
    }

    [Test]
    public void OnlyEnglishSaysRun()
    {
        var word = new System.Text.RegularExpressions.Regex(@"\b[Rr][Uu][Nn]s?\b");
        foreach (var list in new[] { RogueContent.Characters, RogueContent.Relics, RogueContent.Curses, RogueContent.Upgrades, RogueContent.Modifiers, RogueContent.Bombs })
            foreach (var item in list)
                for (int language = 1; language < 4; language++)
                {
                    if (language < item.name.Length) Assert.That(word.IsMatch(item.name[language]), Is.False, item.id);
                    if (language < item.desc.Length) Assert.That(word.IsMatch(item.desc[language]), Is.False, item.id);
                }
        foreach (string key in RogueText.Keys)
            foreach (var language in new[] { GameLanguage.PortugueseBr, GameLanguage.Spanish, GameLanguage.Japanese })
                Assert.That(word.IsMatch(RogueText.Get(key, language)), Is.False, key);
    }

    [Test]
    public void DoorsToTheEliteAndTheRivalHaveTheirOwnIcons()
    {
        var elite = RogueArt.Get(RogueArt.Mark.Elite);
        var boss = RogueArt.Get(RogueArt.Mark.Boss);
        Assert.That(elite && boss, Is.True);
        Assert.That(elite.rect, Is.Not.EqualTo(boss.rect));
        var skull = AutoItemDatabase.Get(ItemType.Skull);
        Assert.That(skull && skull.idleRenderer && skull.idleRenderer.idleSprite, Is.True, "the skull of the battle mode");
    }

    [Test]
    public void TheFirstRivalAttacksMoreThanAnEasyOneAndStillNoticesBombsLate()
    {
        var easy = new BattleModeComDifficultySettings();
        easy.ResetFor(BattleModeComputerLevel.Easy);
        var rival = new BattleModeComDifficultySettings();
        rival.ResetFor(BattleModeComputerLevel.Easy);
        rival.MakeDuelist();
        Assert.That(rival.combatPlantWeight, Is.GreaterThan(easy.combatPlantWeight * 2));
        Assert.That(rival.decisionInterval, Is.LessThan(easy.decisionInterval));
        Assert.That(rival.hunts, Is.True);
        Assert.That(rival.difficulty, Is.EqualTo(BattleModeComputerLevel.Easy));
        rival.ResetFor(BattleModeComputerLevel.Easy);
        Assert.That(rival.hunts, Is.False);
    }

    [Test]
    public void TheSecondRivalIsADuelistThatDecidesSlower()
    {
        var balance = RogueContent.Balance;
        Assert.That(balance.bossLevel, Is.EqualTo(new[] { 0, 0, 2 }));
        Assert.That(RogueBalance.At(balance.duelPause, 0), Is.EqualTo(0.2f).Within(0.001f));
        var rival = BattleModeComDifficultySettings.For((BattleModeComputerLevel)balance.bossLevel[1]);
        rival.MakeDuelist(RogueBalance.At(balance.duelPause, 1));
        Assert.That(rival.hunts, Is.True);
        Assert.That(rival.decisionInterval, Is.EqualTo(0.36f).Within(0.001f));
    }

    [Test]
    public void ASkullRoomGivesTwoThingsInsteadOfOneWorthTwo()
    {
        var alone = new List<RogueOffer> { new() { prize = (int)RoguePrize.Heart } };
        RogueRun.Pair(alone);
        Assert.That(alone.ConvertAll(offer => (offer.Prize, offer.rare)), Is.EqualTo(new[] { (RoguePrize.Heart, false), (RoguePrize.Heart, false) }));
        var relic = new List<RogueOffer> { new() { prize = (int)RoguePrize.Relic, item = "bear_hug" } };
        RogueRun.Pair(relic);
        Assert.That(relic[1].Prize, Is.EqualTo(RoguePrize.Damage), "nobody has a relic twice");

        var state = new RogueState { prizes = alone, players = new List<RoguePlayer> { new() { id = 1 }, new() { id = 2 } } };
        var (first, second) = (alone[0], alone[1]);
        (first.cell, second.cell) = (10, 12);
        RogueRun.Mark(state, state.players[0], first, RogueRun.DangerPrizes, id => true);
        Assert.That(state.players[0].picked, Is.False, "one more to take");
        Assert.That(state.prizes, Has.Count.EqualTo(2), "the friend still wants it");
        RogueRun.Mark(state, state.players[1], first, RogueRun.DangerPrizes, id => true);
        Assert.That(state.prizes, Is.EqualTo(new[] { second }));
        var copy = JsonUtility.FromJson<RogueState>(JsonUtility.ToJson(state));
        Assert.That(copy.players[0].taken, Is.EqualTo(new[] { 10 }), "a kept run and the friends online know it");
        RogueRun.Mark(state, state.players[0], second, RogueRun.DangerPrizes, id => true);
        RogueRun.Mark(state, state.players[1], second, RogueRun.DangerPrizes, id => true);
        Assert.That(state.players.TrueForAll(build => build.picked) && state.prizes.Count == 0, Is.True);

        var usual = new RogueState { prizes = new List<RogueOffer> { new() { cell = 1 }, new() { cell = 2 } }, players = new List<RoguePlayer> { new() { id = 1 } } };
        RogueRun.Mark(usual, usual.players[0], usual.prizes[0], 1, id => true);
        Assert.That(usual.players[0].picked, Is.True, "a common room gives one");
    }

    [Test]
    public void OnlyTwoBombsAreOpenFromTheStartAndTheRestGetsHarder()
    {
        Assert.That(RogueContent.Bombs, Has.Length.EqualTo(RogueBombs.All.Length));
        foreach (var kind in RogueBombs.All) Assert.That(RogueContent.Bomb(kind), Is.Not.Null, kind.ToString());
        var profile = new RogueProfile();
        Assert.That(Array.FindAll(RogueBombs.All, kind => profile.Has(RogueContent.Bomb(kind))), Is.EquivalentTo(new[] { RogueBombs.Kind.Power, RogueBombs.Kind.Rubber }));
        float last = 0f;
        foreach (var kind in new[] { RogueBombs.Kind.Pierce, RogueBombs.Kind.Control, RogueBombs.Kind.Magnet, RogueBombs.Kind.Search, RogueBombs.Kind.Cherry })
        {
            float effort = RogueProfile.Effort(RogueContent.Bomb(kind).unlock);
            Assert.That(effort, Is.GreaterThan(last), kind.ToString());
            last = effort;
        }
        // Each one has a condition of its own, so no order is forced.
        profile.tally.kills = 250;
        Assert.That(profile.Has(RogueContent.Bomb(RogueBombs.Kind.Cherry)), Is.True);
        Assert.That(profile.Has(RogueContent.Bomb(RogueBombs.Kind.Control)), Is.False);
        foreach (var kind in RogueBombs.All) Assert.That(RogueContent.Bomb(kind).unlock, Does.Not.StartWith("wins"), "no bomb asks for a won run");
        var order = RogueProfile.BombsByEffort();
        Assert.That(order, Is.EquivalentTo(RogueBombs.All));
        Assert.That(Array.ConvertAll(order, kind => RogueProfile.Effort(RogueContent.Bomb(kind).unlock)), Is.Ordered);
        Assert.That(new RogueProfile().Finish(new RogueTally { kills = 20 }, 0, 1f).Exists(one => one.kind == "bomb" && one.item.id == "Pierce"), Is.True, "it is announced");
    }

    [Test]
    public void OnlyOpenBombsAreOfferedButNobodyIsLeftWithAHalfFinishedOne()
    {
        bool Open(RogueBombs.Kind kind) => kind is RogueBombs.Kind.Power or RogueBombs.Kind.Rubber;
        var fresh = new RoguePlayer { id = 1 };
        Assert.That(RogueBombs.Offered(new List<RoguePlayer> { fresh }, Open), Is.EquivalentTo(new[] { RogueBombs.Kind.Power, RogueBombs.Kind.Rubber }));
        var other = Carrying(false, (RogueBombs.Kind.Cherry, 1), (RogueBombs.Kind.Power, 3));
        Assert.That(RogueBombs.Offered(new List<RoguePlayer> { other }, Open), Is.EqualTo(new[] { RogueBombs.Kind.Cherry }), "what they carry goes on");
        Assert.That(RogueBombs.Offered(new List<RoguePlayer> { Carrying(false, (RogueBombs.Kind.Rubber, 3), (RogueBombs.Kind.Power, 3)) }, Open), Is.Empty);
    }

    [Test]
    public void TheWorkshopHasMoreLevelsAndTheThreeBasicsHaveTwo()
    {
        foreach (var upgrade in RogueContent.Upgrades)
        {
            var stat = Read(upgrade.effects);
            Assert.That(upgrade.costs, Is.Ordered, upgrade.id);
            if (stat is RogueStat.bombs or RogueStat.fire or RogueStat.speed) Assert.That(upgrade.costs, Has.Length.EqualTo(2), upgrade.id);
            else Assert.That(upgrade.costs.Length, Is.GreaterThanOrEqualTo(2), upgrade.id);
            Assert.That(upgrade.costs.Length, Is.LessThanOrEqualTo(6), upgrade.id + ": the marks have to fit beside the price");
        }
        Assert.That(new RogueStats().Add(RogueContent.Find(RogueContent.Upgrades, "spark_jar").effects)[RogueStat.sparks], Is.EqualTo(20f));

        static RogueStat Read(string effects)
        {
            foreach (var (stat, _) in RogueStats.Read(effects)) return stat;
            throw new ArgumentException(effects);
        }
    }

    [Test]
    public void TheShortcutOfTheTestersOpensEverythingAndKeepsTheRecords()
    {
        var save = new SaveData { rogue = new RogueProfile { wallet = 7 } };
        save.rogue.tally.kills = 3;
        DebugMenu.Earn(save);
        foreach (var entry in AchievementCatalog.All)
        {
            Assert.That(entry.IsUnlocked(save), Is.True, entry.Id);
            Assert.That(entry.MeetsRequirement(save), Is.True, entry.Id + ": what it opens is open too");
        }
        foreach (var (_, item) in RogueProfile.Openable()) Assert.That(save.rogue.Has(item), Is.True, item.id);
        Assert.That((save.rogue.tally.kills, save.rogue.wallet), Is.EqualTo((3, 7)));
        Assert.That(save.rogue.Finish(new RogueTally { kills = 500 }, 0, 1f), Is.Empty, "nothing is left to announce");
        Assert.That(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)).rogue.everything, Is.True);
    }

    [Test]
    public void TheArrowsForOtherDoorsLieBesideTheWay()
    {
        Assert.That(RogueDirector.Detour(new Vector2(5f, 0f), Vector2.zero, new Vector2(10f, 0f)), Is.Zero.Within(0.001f), "right on the way");
        Assert.That(RogueDirector.Detour(new Vector2(5f, 5f), Vector2.zero, new Vector2(10f, 0f)), Is.GreaterThan(3f));
        Assert.That(RogueDirector.RerollGap, Is.GreaterThanOrEqualTo(5f));
        var old = JsonUtility.FromJson<RogueState>("{\"room\":3}");
        Assert.That(old.reroll, Is.EqualTo(-1), "a run from before has no place for them yet");
    }

    [Test]
    public void WhatARunHasSeenRaisesTheDamageOfTheBuildsThatCount()
    {
        var before = RogueRun.State.tally;
        try
        {
            RogueRun.State.tally = new RogueTally { elites = 2, bosses = 1, kills = 23, flawless = 4 };
            var build = new RoguePlayer { id = 1, gold = 80f };
            float Points(string effects) => RogueCombat.Points(build, new RogueStats().Add(effects), new RogueBlast { player = 1 }, null);
            Assert.That(Points("trophy:8"), Is.EqualTo(12.4f).Within(0.01f));
            Assert.That(Points("harvest:2"), Is.EqualTo(10.8f).Within(0.01f));
            Assert.That(Points("poise:6"), Is.EqualTo(12.4f).Within(0.01f));
            Assert.That(Points("wealth:1"), Is.EqualTo(15f).Within(0.01f), "a full purse has a limit");
        }
        finally { RogueRun.State.tally = before; }
    }

    [Test]
    public void TheTinyBomberHitsHarderTheFasterItIs()
    {
        var tiny = RogueContent.Character(BomberCharacter.TinyBomber);
        var saved = PlayerPersistentStats.Get(1);
        int before = saved.SpeedInternal;
        try
        {
            var stats = new RogueStats().Add(tiny.effects);
            Assert.That(stats[RogueStat.speed], Is.EqualTo(1f));
            float At(int ups)
            {
                saved.SpeedInternal = PlayerPersistentStats.BaseSpeedNormal + ups * PlayerPersistentStats.SpeedStep;
                return RogueCombat.Points(new RoguePlayer { id = 1 }, stats, new RogueBlast { player = 1 }, null);
            }
            float still = At(0);
            Assert.That(At(1) - still, Is.EqualTo(1f).Within(0.01f));
            Assert.That(At(4) - still, Is.EqualTo(4f).Within(0.01f));
        }
        finally { saved.SpeedInternal = before; }
        Assert.That(RogueContent.Find(RogueContent.Characters, "BigBomber").effects, Does.Not.Contain("discount"));
        Assert.That(RogueContent.Find(RogueContent.Characters, "GrampaBomber").unlock, Does.Not.Contain("refused"));
    }

    [Test]
    public void FusionsKeepTheirPlaceInTheCollection()
    {
        // These numbers are in the saves of the players.
        Assert.That(RogueBombs.FusedRow(RogueBombs.Kind.Power, RogueBombs.Kind.Pierce), Is.Zero);
        Assert.That(RogueBombs.FusedRow(RogueBombs.Kind.Search, RogueBombs.Kind.Power), Is.EqualTo(4));
        Assert.That(RogueBombs.FusedRow(RogueBombs.Kind.Magnet, RogueBombs.Kind.Search), Is.EqualTo(14));
        Assert.That(RogueBombs.FusedRow(RogueBombs.Kind.Power, RogueBombs.Kind.Cherry), Is.EqualTo(15));
        Assert.That(RogueBombs.FusedRow(RogueBombs.Kind.Cherry, RogueBombs.Kind.Search), Is.EqualTo(20));
        Assert.That(RogueArt.Bomb(RogueBombs.Kind.Cherry).name, Is.EqualTo("RogueSheet_179"));
    }

    [Test]
    public void TheSumOnlyShowsAFusionThatWasMade()
    {
        const RogueBombs.Kind Cherry = RogueBombs.Kind.Cherry, Power = RogueBombs.Kind.Power, Magnet = RogueBombs.Kind.Magnet, None = RogueBombs.Kind.None;
        var build = new RoguePlayer { id = 1 };
        var found = new List<string>();
        Assert.That(RogueBombs.Sum(build, None, found.Contains).one, Is.EqualTo(None), "nothing to add");
        Assert.That(RogueBombs.Sum(build, Cherry, found.Contains), Is.EqualTo((Cherry, None, false)));
        RogueBombs.Give(build, Power);
        Assert.That(RogueBombs.Sum(build, Power, found.Contains), Is.EqualTo((Power, None, false)));
        Assert.That(RogueBombs.Sum(build, Cherry, found.Contains), Is.EqualTo((Power, Cherry, false)));
        found.Add("fusion/15");
        Assert.That(RogueBombs.Sum(build, Cherry, found.Contains), Is.EqualTo((Power, Cherry, true)));
        RogueBombs.Give(build, Cherry);
        Assert.That(RogueBombs.Sum(build, Magnet, found.Contains), Is.EqualTo((Power, Cherry, true)), "a third kind feeds the two");
        build.fused = true;
        Assert.That(RogueBombs.Sum(build, None, found.Contains).one, Is.EqualTo(None));
    }

    [Test]
    public void EveryFusionHasItsOwnFrames()
    {
        var seen = new HashSet<Rect>();
        for (int a = 0; a < RogueBombs.All.Length; a++)
        for (int b = a + 1; b < RogueBombs.All.Length; b++)
        {
            int look = RogueBombs.Encode(RogueBombs.All[a], RogueBombs.All[b]) + RogueBombs.FusedLook;
            Assert.That(RogueBombs.Decode(look), Is.EqualTo((RogueBombs.All[a], RogueBombs.All[b])));
            var frames = RogueBombs.Frames(look);
            Assert.That(frames, Is.Not.Null.And.Length.EqualTo(4));
            Assert.That(seen.Add(frames[0].rect), $"{RogueBombs.All[a]} + {RogueBombs.All[b]}");
            Assert.That(look, Is.LessThanOrEqualTo(255), "the look travels as one byte");
        }
        Assert.That(RogueBombs.Arming, Has.Length.EqualTo(3));
    }

    [Test]
    public void TheRubberBombTellsItsDamageAndTheFusedOneItsTwins()
    {
        for (int level = 1; level <= 3; level++) Assert.That(RogueText.BombDetail(RogueBombs.Kind.Rubber, level), Does.Contain($"{25 * (level + 1)}%"));
    }

    [Test]
    public void WhoFellWaitsForTheBossWhileAFriendStands()
    {
        var team = new List<int> { 1, 2, 3 };
        Assert.That(QuickDirector.WhoStaysOut(team, false, id => id == 2), Is.EqualTo(new[] { 1, 3 }));
        Assert.That(QuickDirector.WhoStaysOut(team, true, id => id == 2), Is.Empty, "the rival of the act is down");
        Assert.That(QuickDirector.WhoStaysOut(team, false, id => false), Is.Empty, "somebody has to play");
        Assert.That(QuickDirector.WhoStaysOut(team, false, id => true), Is.Empty);
    }

    [Test]
    public void ABombUnderThePlayerKeepsTheEnemyBesideItAway()
    {
        Assert.That(MovementController.Shelters(Vector2.zero, new Vector2(0.2f, 0f), Vector2.right, 1f), Is.True);
        Assert.That(MovementController.Shelters(Vector2.zero, Vector2.zero, new Vector2(0.3f, 0f), 1f), Is.False, "it stands on the same tile");
        Assert.That(MovementController.Shelters(Vector2.zero, new Vector2(1f, 0f), new Vector2(2f, 0f), 1f), Is.False, "the player left the bomb");
    }

    [Test]
    public void BombsBlinkFasterUntilTheQuakeSetsThemOff()
    {
        int Turns(float from, float to)
        {
            int turns = 0;
            for (float left = from; left > to; left -= 0.005f) if (QuakeAlarm.Red(left, 2.5f) != QuakeAlarm.Red(left - 0.005f, 2.5f)) turns++;
            return turns;
        }
        Assert.That(QuakeAlarm.Red(0f, 2.5f), Is.True);
        Assert.That(Turns(1.25f, 0.01f), Is.GreaterThan(Turns(2.5f, 1.26f)));
    }

    [Test]
    public void TheArrowShowsOnlyTheOwnPlayerOnline()
    {
        var team = new List<int> { 1, 2 };
        Assert.That(QuickMarker.Whose(team, true, 2), Is.EqualTo(new[] { 2 }));
        Assert.That(QuickMarker.Whose(team, true, 5), Is.Empty);
        Assert.That(QuickMarker.Whose(team, false, 1), Is.EqualTo(team));
        Assert.That(QuickMarker.Whose(new List<int> { 1 }, false, 1), Is.EqualTo(new[] { 1 }), "alone as well");
    }

    [Test]
    public void EnemiesThatNothingStopsDoNotHurry()
    {
        var coin = System.Array.Find(Resources.LoadAll<StageFoe>("StageEditor/Enemies"), foe => foe.prefab && foe.prefab.GetComponent<JunctionPursuitCrazyMovementController>());
        Assert.That(coin, Is.Not.Null);
        Assert.That(EnemyTemper.PaceOf(coin.prefab.GetComponent<EnemyMovementController>()), Is.EqualTo(0.8f));
    }

    [Test]
    public void LifeBarsKeepTheirWidthAndWarmUpAsTheyEmpty()
    {
        var (full, _, part) = RogueFoeBody.Layer(200, 200);
        Assert.That(part, Is.EqualTo(1f));
        var (last, _, half) = RogueFoeBody.Layer(20, 200);
        Assert.That(half, Is.EqualTo(0.5f));
        Assert.That(last.r, Is.GreaterThan(last.b));
        Assert.That(full.b, Is.GreaterThan(full.r));
        Assert.That(RogueFoeBody.Layer(10, 10).part, Is.EqualTo(1f));
    }

    [Test]
    public void TheBarOfAWeakEnemyIsShorter()
    {
        Assert.That(RogueFoeBody.Width(10), Is.LessThan(RogueFoeBody.Width(20)));
        Assert.That(RogueFoeBody.Width(20), Is.LessThan(RogueFoeBody.Width(40)));
        Assert.That(RogueFoeBody.Width(400), Is.EqualTo(RogueFoeBody.Width(40)));
    }

    [Test]
    public void TheSearchBombGoesStraightToItsPrey()
    {
        var way = new List<Vector2Int>();
        bool Pillars(Vector2Int cell) => cell.x % 2 == 0 || cell.y % 2 == 0;
        int cost = SearchBomb.PlanRoute(Vector2Int.zero, new Vector2Int(3, 0), Vector2Int.zero, Pillars, way);
        Assert.That(way, Is.EqualTo(new[] { new Vector2Int(1, 0), new Vector2Int(2, 0) }));
        Assert.That(cost, Is.EqualTo(3));
        // Around a block two ways are equally long. Having chosen one, it stays with it.
        bool Block(Vector2Int cell) => cell != new Vector2Int(2, 0);
        foreach (var side in new[] { Vector2Int.up, Vector2Int.down })
        {
            var place = new Vector2Int(1, 0);
            var last = side;
            for (int i = 0; i < 6; i++)
            {
                SearchBomb.PlanRoute(place, new Vector2Int(4, 0), last, Block, way);
                if (way.Count == 0) break;
                Assert.That(way[0], Is.Not.EqualTo(place - last), "it turned back");
                last = way[0] - place;
                place = way[0];
            }
            Assert.That(Mathf.Abs(place.x - 4) + Mathf.Abs(place.y), Is.EqualTo(1));
        }
        // Nobody can be reached behind a wall. It still comes as close as it can and rests there.
        bool Wall(Vector2Int cell) => cell.x < 3;
        Assert.That(SearchBomb.PlanRoute(Vector2Int.zero, new Vector2Int(5, 0), Vector2Int.zero, Wall, way), Is.GreaterThan(20));
        Assert.That(way[^1], Is.EqualTo(new Vector2Int(2, 0)));
        SearchBomb.PlanRoute(way[^1], new Vector2Int(5, 0), Vector2Int.right, Wall, way);
        Assert.That(way, Is.Empty);
    }

    [Test]
    public void NoGuardHidesInTwoWays()
    {
        Assert.That(System.Array.FindAll(RogueContent.Modifiers, RogueRun.Hides).Length, Is.GreaterThan(1));
        for (int seed = 1; seed < 300; seed++)
            foreach (bool flies in new[] { false, true })
            {
                var guard = RogueRun.Choose(new List<RogueItem>(RogueContent.Modifiers), 4, flies, new System.Random(seed).Next);
                Assert.That(guard.Count, Is.EqualTo(4));
                Assert.That(guard.FindAll(RogueRun.Hides).Count, Is.LessThanOrEqualTo(flies ? 0 : 1));
            }
    }

    [Test]
    public void DamageAddsUpAndOnlyCriticalHitsMultiply()
    {
        var build = new RoguePlayer { id = 1, damage = 2 };
        var stats = new RogueStats().Add("damage:30");
        float plain = RogueCombat.Points(build, stats, new RogueBlast { player = 1 }, null);
        Assert.That(plain, Is.EqualTo(10f * (1f + (2 * RogueContent.Balance.damageStep + 30f) / 100f)).Within(0.01f));
        Assert.That(RogueCombat.Points(build, stats, new RogueBlast { player = 1, crit = true }, null), Is.EqualTo(plain * 2f).Within(0.01f));
        foreach (var (change, times) in new[] { (50, 2.5f), (-50, 1.5f), (-300, 1f) })
        {
            stats = new RogueStats().Add("damage:30;critDamage:" + change);
            Assert.That(RogueCombat.CritDamage(stats), Is.EqualTo(times));
            Assert.That(RogueCombat.Points(build, stats, new RogueBlast { player = 1 }, null), Is.EqualTo(plain).Within(0.01f), "only critical hits");
            Assert.That(RogueCombat.Points(build, stats, new RogueBlast { player = 1, crit = true }, null), Is.EqualTo(plain * times).Within(0.01f));
        }
    }

    [Test]
    public void ACurseThatSomebodyTookDoesNotComeBack()
    {
        var players = new List<RoguePlayer> { new() { id = 1 }, new() { id = 2 } };
        foreach (string kind in new[] { "boon", "bane" })
        {
            var all = RogueRun.FreshSides(players, kind, _ => true);
            Assert.That(all.Count, Is.EqualTo(22));
            var open = all.FindAll(item => item.unlock.Length == 0);
            // One deal for each of four players still leaves a full choice of three to a new profile.
            Assert.That(open.Count, Is.GreaterThanOrEqualTo(4 + 3), kind);
            var taken = all[3];
            (kind == "boon" ? players[1].boons : players[1].banes).Add(taken.id);
            var left = RogueRun.FreshSides(players, kind, _ => true);
            Assert.That(left.Count, Is.EqualTo(21));
            Assert.That(left.Contains(taken), Is.False);
            Assert.That(RogueRun.FreshSides(players, kind, item => item == taken), Is.Empty);
        }
    }

    [Test]
    public void CriticalHitsTellTheirChanceAndTheirDamage()
    {
        Assert.That(RogueArt.Crit() && RogueArt.Crit() != RogueArt.Mystery(), Is.True);
        Assert.That(RogueCombat.CritChance(6), Is.EqualTo(0), "nobody carries it");
        foreach (GameLanguage language in Enum.GetValues(typeof(GameLanguage)))
        foreach (string key in new[] { "Crit", "CritText" })
            Assert.That(string.Format(RogueText.Get(key, language), 25, "2x"), Does.Contain("25%").And.Contain("2x"), key);
        Assert.That(RogueText.Times(2f), Is.EqualTo("2x"));
        // Both ways exist, so the number in the pause is worth a look.
        foreach (int way in new[] { 1, -1 })
            Assert.That(RogueContent.Relics.Any(relic => RogueStats.Read(relic.effects).Any(part => part.stat == RogueStat.critDamage && part.value * way > 0f)), Is.True);
        foreach (var item in RogueContent.Relics.Concat(RogueContent.Curses).Concat(RogueContent.Characters))
            Assert.That(string.Join(" ", item.desc), Does.Not.Contain("double damage").And.Not.Contain("dano dobrado").And.Not.Contain("daño doble").And.Not.Contain("ダメージ2倍"), item.id);
    }

    // The effects are pixel art: whole pixels of a short ramp, sixteen for each tile.
    [Test]
    public void EveryEffectHasItsFrames()
    {
        var seen = new HashSet<Sprite>();
        foreach (RogueArt.Effect effect in Enum.GetValues(typeof(RogueArt.Effect)))
            for (int frame = 0; frame < RogueArt.EffectFrames; frame++)
            {
                var sprite = RogueArt.Frame(effect, frame);
                Assert.That(sprite && seen.Add(sprite), Is.True, $"{effect} {frame}");
                Assert.That((sprite.pixelsPerUnit, sprite.rect.width, sprite.texture.filterMode), Is.EqualTo((16f, 96f, FilterMode.Point)), $"{effect} {frame}");
                Assert.That(sprite.rect.y, Is.EqualTo(sprite.texture.height - 96f * ((int)effect + 1)), $"{effect} {frame}");
            }
        Assert.That(RogueArt.Snap(new Vector3(1.04f, -2.51f, 0f)), Is.EqualTo(new Vector3(1.0625f, -2.5f, 0f)));
    }

    [Test]
    public void TheRunTravelsWholeToOtherPeers()
    {
        var state = new RogueState { seed = 5, room = 7, phase = (int)RoguePhase.Prize, doorTimer = 2f, boss = "X" };
        state.stop = (int)RogueStop.Shop;
        state.prizes.Add(new RogueOffer { prize = (int)RoguePrize.Heart, price = 18 });
        state.players.Add(new RoguePlayer { id = 3, damage = 4, gold = 12.5f, relics = { "a" }, bombs = { new RogueOwnedBomb { kind = 2, level = 3 } } });
        state.doors.Add(new RogueOffer { prize = (int)RoguePrize.Relic, cell = 9, danger = true });
        var copy = JsonUtility.FromJson<RogueState>(JsonUtility.ToJson(state));
        Assert.That(JsonUtility.ToJson(copy), Is.EqualTo(JsonUtility.ToJson(state)));
        Assert.That(copy.players[0].bombs[0].level, Is.EqualTo(3));
        Assert.That(copy.doors[0].danger, Is.True);
        Assert.That((copy.Stop, copy.prizes[0].price, copy.players[0].Coins), Is.EqualTo((RogueStop.Shop, 18, 12)));
    }

    [Test]
    public void RoomsHaveHalfTheBlocksOfABattleAndAlwaysAWayOut()
    {
        int total = 0, places = 0;
        for (int seed = 1; seed <= 20; seed++)
        for (int room = 0; room < RogueRun.Rooms; room++)
        {
            var plan = RogueRooms.Build(seed, room, false, 1, 0, false, null);
            var layout = new CustomLayout(plan.stage);
            string blocks = plan.stage.blockCells;
            bool Wall(int cell) => layout.IsWall(cell % CustomStage.Width, cell / CustomStage.Width) || StageGimmick.IsBlock(layout.Gimmick(cell % CustomStage.Width, cell / CustomStage.Width));
            int free = 0, soft = 0;
            for (int cell = 0; cell < CustomStage.Cells; cell++)
            {
                if (blocks[cell] == CustomStage.Always) { soft++; Assert.That(Wall(cell), Is.False, plan.room); }
                if (!Wall(cell) && !layout.HasFootprint(cell % CustomStage.Width, cell / CustomStage.Width)) free++;
            }
            Assert.That(plan.stage.items, Is.All.Zero, plan.room + ": the blocks hide nothing");
            Assert.That(soft, Is.GreaterThanOrEqualTo(10), $"seed {seed} {plan.room}");
            total += soft;
            places += free;

            var seen = new HashSet<int> { plan.stage.spawns[0] };
            var queue = new Queue<int>(seen);
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue(), x = cell % CustomStage.Width;
                foreach (int next in new[] { x > 0 ? cell - 1 : -1, x < CustomStage.Width - 1 ? cell + 1 : -1, cell - CustomStage.Width, cell + CustomStage.Width })
                    if (next >= 0 && next < CustomStage.Cells && !Wall(next) && blocks[next] != CustomStage.Always && seen.Add(next)) queue.Enqueue(next);
            }
            foreach (int door in plan.doors) Assert.That(seen, Does.Contain(door), $"seed {seed} {plan.room} door");
            Assert.That(seen, Does.Contain(plan.reward), $"seed {seed} {plan.room} prize");
            if (plan.elite >= 0) Assert.That(seen, Does.Contain(plan.elite), $"seed {seed} {plan.room} elite");
        }
        Assert.That(total / (float)places, Is.InRange(0.27f, 0.37f));
    }

    static void CheckCorners(CustomStage stage, int players, string room)
    {
        var layout = new CustomLayout(stage);
        int Steps(int one, int other) => Mathf.Abs(one % CustomStage.Width - other % CustomStage.Width) + Mathf.Abs(one / CustomStage.Width - other / CustomStage.Width);
        var corners = new List<int> { 0, CustomStage.Width - 1, CustomStage.Cells - CustomStage.Width, CustomStage.Cells - 1 };
        for (int slot = 0; slot < 4; slot++)
        {
            int start = stage.spawns[slot], corner = corners.Find(cell => Steps(cell, start) <= 3);
            Assert.That(corners.RemoveAll(cell => cell == corner && Steps(cell, start) <= 3), Is.EqualTo(1), $"{room}: start {slot + 1} at {start} has a corner of its own");
            for (int cell = 0; cell < CustomStage.Cells; cell++)
            {
                if (layout.IsSafe(cell % CustomStage.Width, cell / CustomStage.Width) || Steps(cell, start) <= 1) Assert.That(stage.blockCells[cell], Is.Not.EqualTo(CustomStage.Always), $"{room}: block on the way out at {cell}");
                if (stage.enemies[cell] != CustomStage.Empty) Assert.That(Steps(cell, start), Is.GreaterThanOrEqualTo(slot < players ? RogueRooms.FoeGap : RogueRooms.EmptyGap), $"{room}: enemy at {cell}, start {slot + 1}");
            }
            if (stage.boss != 0) Assert.That(Steps(stage.spawns[CustomStage.BossStart], start), Is.GreaterThanOrEqualTo(RogueRooms.FoeGap), room);
        }
    }

    [Test]
    public void EverybodyStartsSafeInACornerOfTheirOwn()
    {
        for (int seed = 1; seed <= 8; seed++)
        for (int players = 1; players <= 4; players++)
        {
            for (int room = 0; room < RogueRun.Rooms; room++)
            {
                var plan = RogueRooms.Build(seed, room, false, players, 0, false, null);
                CheckCorners(plan.stage, players, $"seed {seed} {plan.room} x{players}");
                Assert.That(plan.doors, Has.No.Member(plan.stage.spawns[0]), plan.room + ": nobody starts on a door");
            }
            for (int round = 0; round < 20; round++)
                CheckCorners(EndlessRooms.Build(seed, round, players, new List<string>(), out string id), players, $"endless {seed} {id} x{players}");
        }
    }

    [Test]
    public void EveryWorldHasItsAirAndTheRivalsTheirDanger()
    {
        for (int seed = 1; seed <= 20; seed++)
        for (int room = 0; room < RogueRun.Rooms; room++)
        {
            var stage = RogueRooms.Build(seed, room, false, 1, 0, false, null).stage;
            int world = room / RogueRun.RoomsPerWorld + 1;
            bool boss = (room + 1) % RogueRun.RoomsPerWorld == 0;
            Assert.That(stage.Has(CustomStage.Effect.Heat), Is.EqualTo(world == 2));
            Assert.That(stage.Has(CustomStage.Effect.Snow), Is.EqualTo(world == 3));
            Assert.That(stage.Has(CustomStage.Rule.Tractors), Is.EqualTo(boss && world == 1));
            Assert.That(stage.Has(CustomStage.Rule.Quake), Is.False);
            if (boss && world == 3) Assert.That(stage.Has(CustomStage.Effect.Wind), Is.True);
            if (boss && world == 1) Assert.That(new CustomLayout(stage).TractorLanes.Count, Is.GreaterThanOrEqualTo(3));
        }
    }

    [Test]
    public void EveryRivalHasColoursForEveryWorld()
    {
        foreach (var bomber in BomberSkinResourceCatalog.GetAvailableCharacters())
            for (int world = 1; world <= RogueRun.Worlds; world++)
                Assert.That(RogueRooms.BossColours(bomber, world).Length, Is.GreaterThanOrEqualTo(3), $"{bomber} world {world}");
        for (int seed = 1; seed <= 12; seed++)
        for (int world = 1; world <= RogueRun.Worlds; world++)
        {
            var stage = RogueRooms.Build(seed, world * RogueRun.RoomsPerWorld - 1, false, 1, 0, false, null).stage;
            Assert.That(RogueRooms.BossColours((BomberCharacter)stage.bossCharacter, world), Does.Contain(stage.bossSkin));
        }
    }

    [Test]
    public void EveryWorldTheRivalsAndTheHubHaveTheirOwnSong()
    {
        var loops = new HashSet<AudioClip>();
        foreach (string name in new[] { "Song", "SongWorld1", "SongWorld2", "SongWorld3", "SongBoss" })
        {
            var song = Resources.Load<StageSong>("Roguelike/" + name);
            Assert.That(song && song.intro && song.loop, name);
            Assert.That(loops.Add(song.loop), name);
        }
        var sounds = Resources.Load<RogueSounds>("Roguelike/Sounds");
        Assert.That(sounds.doors, Has.Length.EqualTo(RogueRun.Worlds + 1).And.All.Not.Null);
        Assert.That(sounds.relic, Has.Length.EqualTo(RogueRun.Worlds + 1).And.All.Not.Null);
        Assert.That(sounds.enter, Has.Length.EqualTo(RogueRun.Worlds + 1).And.All.Not.Null);
        foreach (var clip in new[] { sounds.armor, sounds.danger, sounds.fusion, sounds.lost, sounds.won, sounds.coin, sounds.levelUp, sounds.special, sounds.skull, sounds.skullVoice }) Assert.That(clip, Is.Not.Null);
    }
}
