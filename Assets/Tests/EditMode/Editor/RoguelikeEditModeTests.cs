using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class RoguelikeEditModeTests
{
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
            if (item.boss) foreach (var (stat, _) in RogueStats.Read(item.effects)) Assert.That(stat, Is.Not.EqualTo(RogueStat.blink).And.Not.EqualTo(RogueStat.split), item.id);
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
        foreach (var list in new[] { RogueContent.Characters, RogueContent.Relics, RogueContent.Curses, RogueContent.Upgrades, RogueContent.Modifiers })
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
        foreach (var relic in RogueContent.Relics) Assert.That(RogueArt.Icon(relic.icon), Is.Not.Null, relic.id);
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
    public void BombLevelsFollowTheDesign()
    {
        Assert.That(new[] { RogueBombs.PowerReach(1), RogueBombs.PowerReach(2), RogueBombs.PowerReach(3) }, Is.EqualTo(new[] { 5, 10, 15 }));
        Assert.That(new[] { RogueBombs.PierceBlocks(1), RogueBombs.PierceBlocks(2), RogueBombs.PierceBlocks(3) }, Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(new[] { RogueBombs.ControlDelay(1), RogueBombs.ControlDelay(2), RogueBombs.ControlDelay(3) }, Is.EqualTo(new[] { 1f, 0.75f, 0.5f }));
        Assert.That(new[] { RogueBombs.RubberBounces(1), RogueBombs.RubberBounces(2), RogueBombs.RubberBounces(3) }, Is.EqualTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void EveryFusionHasItsOwnFrames()
    {
        var seen = new HashSet<Rect>();
        for (int a = 0; a < RogueBombs.All.Length; a++)
        for (int b = a + 1; b < RogueBombs.All.Length; b++)
        {
            int look = RogueBombs.Encode(RogueBombs.All[a], RogueBombs.All[b]);
            Assert.That(RogueBombs.Decode(look), Is.EqualTo((RogueBombs.All[a], RogueBombs.All[b])));
            var frames = RogueBombs.Frames(look);
            Assert.That(frames, Is.Not.Null.And.Length.EqualTo(4));
            Assert.That(seen.Add(frames[0].rect), $"{RogueBombs.All[a]} + {RogueBombs.All[b]}");
        }
        Assert.That(RogueBombs.Arming, Has.Length.EqualTo(3));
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
    public void DamageAddsUpAndOnlyCriticalHitsMultiply()
    {
        var build = new RoguePlayer { id = 1, damage = 2 };
        var stats = new RogueStats().Add("damage:30");
        float plain = RogueCombat.Points(build, stats, new RogueBlast { player = 1 }, null);
        Assert.That(plain, Is.EqualTo(10f * (1f + (2 * RogueContent.Balance.damageStep + 30f) / 100f)).Within(0.01f));
        Assert.That(RogueCombat.Points(build, stats, new RogueBlast { player = 1, crit = true }, null), Is.EqualTo(plain * 2f).Within(0.01f));
    }

    [Test]
    public void TheRunTravelsWholeToOtherPeers()
    {
        var state = new RogueState { seed = 5, room = 7, phase = (int)RoguePhase.Prize, doorTimer = 2f, boss = "X" };
        state.players.Add(new RoguePlayer { id = 3, damage = 4, relics = { "a" }, bombs = { new RogueOwnedBomb { kind = 2, level = 3 } } });
        state.doors.Add(new RogueOffer { prize = (int)RoguePrize.Relic, cell = 9, danger = true });
        var copy = JsonUtility.FromJson<RogueState>(JsonUtility.ToJson(state));
        Assert.That(JsonUtility.ToJson(copy), Is.EqualTo(JsonUtility.ToJson(state)));
        Assert.That(copy.players[0].bombs[0].level, Is.EqualTo(3));
        Assert.That(copy.doors[0].danger, Is.True);
    }
}
