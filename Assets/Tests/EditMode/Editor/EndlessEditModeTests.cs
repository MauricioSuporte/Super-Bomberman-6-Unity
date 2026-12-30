using System.Collections.Generic;
using Assets.Scripts.Netcode;
using NUnit.Framework;
using UnityEngine;

public sealed class EndlessEditModeTests
{
    static CustomStage Build(int seed, int round, int players, List<string> recent)
    {
        var stage = EndlessRooms.Build(seed, round, players, recent, out string room);
        Assert.That(stage, Is.Not.Null, $"seed {seed} round {round}");
        recent.Add(room);
        if (recent.Count > 12) recent.RemoveAt(0);
        return stage;
    }

    [Test]
    public void FortyRoundsCanBePlayedByOneToFour()
    {
        for (int seed = 1; seed <= 4; seed++)
        for (int players = 1; players <= 4; players += 3)
        {
            var recent = new List<string>();
            for (int round = 0; round < 40; round++)
            {
                var stage = Build(seed, round, players, recent);
                bool boss = (round + 1) % 10 == 0;
                Assert.That(stage.boss != 0, Is.EqualTo(boss), $"round {round + 1}");
                if (boss) continue;
                Assert.That(stage.EnemyCount, Is.InRange(2, EndlessRun.MostFoes), $"round {round + 1}");
                Assert.That(CustomStage.FromJson(stage.ToJson()).InAdventure, Is.True, "the drawing travels to the peers");
            }
        }
    }

    [Test]
    public void TheSameSeedDrawsTheSameRound()
    {
        for (int round = 0; round < 20; round++)
            Assert.That(Build(7, round, 2, new List<string>()).ToJson(), Is.EqualTo(Build(7, round, 2, new List<string>()).ToJson()));
    }

    [Test]
    public void LaterRoundsAreHarder()
    {
        int First(int from)
        {
            int sum = 0;
            for (int seed = 1; seed <= 10; seed++)
            for (int round = from; round < from + 5; round++)
            {
                var stage = Build(seed, round, 1, new List<string>());
                foreach (char piece in stage.enemies) if (piece != CustomStage.Empty) sum += System.Array.Find(RogueContent.Enemies, foe => foe.id == stage.Foe(stage.enemies.IndexOf(piece)))?.cost ?? 1;
            }
            return sum;
        }
        int early = First(0), middle = First(10), late = First(20);
        Assert.That(middle, Is.GreaterThan(early));
        Assert.That(late, Is.GreaterThan(middle));
        Assert.That(EndlessRun.PaceOf(0), Is.EqualTo(1f));
        Assert.That(EndlessRun.PaceOf(200), Is.EqualTo(1.75f));
    }

    // Round 30 has to be within reach: half of what the enemies grew before.
    [Test]
    public void RoundThirtyIsAsHardAsFifteenWas()
    {
        Assert.That(EndlessRun.PaceOf(29), Is.EqualTo(1.58f).Within(0.001f));
        Assert.That(EndlessRooms.Budget(29, 1), Is.EqualTo(19.95f).Within(0.01f));
        Assert.That(EndlessRooms.Most(29, 1), Is.EqualTo(8));
        Assert.That(EndlessRooms.Worlds(29), Is.EqualTo(3));
        var levels = new List<(int, int)>();
        for (int round = 9; round < 60; round += 10)
        {
            var stage = Build(3, round, 1, new List<string>());
            levels.Add((stage.bossLevel, stage.bossLife));
        }
        Assert.That(levels, Is.EqualTo(new[] { (0, 3), (0, 3), (1, 4), (1, 4), (2, 5), (2, 5) }));
    }

    [Test]
    public void EveryTenRoundsHideOneHeartInAnyOfThem()
    {
        var places = new HashSet<int>();
        for (int seed = 1; seed <= 30; seed++)
        for (int ten = 0; ten < 3; ten++)
        {
            int hearts = 0;
            for (int i = 0; i < 10; i++) if (EndlessRooms.HasHeart(seed, ten * 10 + i)) { hearts++; places.Add(i); }
            Assert.That(hearts, Is.EqualTo(1), $"seed {seed} rounds {ten * 10 + 1}+");
        }
        Assert.That(places.Count, Is.GreaterThan(7));
    }

    [Test]
    public void TheWorldsComeInAnotherOrderEveryGame()
    {
        var firsts = new HashSet<int>();
        for (int seed = 1; seed <= 40; seed++)
        {
            firsts.Add(EndlessRooms.BiomeOf(seed, 0));
            var seen = new HashSet<int>();
            for (int leg = 0; leg < EndlessRooms.Biomes; leg++) Assert.That(seen.Add(EndlessRooms.BiomeOf(seed, leg * EndlessRun.ThemeEvery)), $"seed {seed}: a world came back before all of them were seen");
            for (int leg = 1; leg < EndlessRooms.Biomes * 3; leg++)
                Assert.That(EndlessRooms.BiomeOf(seed, leg * EndlessRun.ThemeEvery), Is.Not.EqualTo(EndlessRooms.BiomeOf(seed, (leg - 1) * EndlessRun.ThemeEvery)));
        }
        Assert.That(firsts.Count, Is.GreaterThan(8));
    }

    [Test]
    public void TheModeHasSongsOfItsOwn()
    {
        var loops = new HashSet<AudioClip>();
        foreach (string name in new[] { "Song", "SongWorld1", "SongWorld2", "SongWorld3", "SongBoss", "SongEndlessHub", "SongEndless1", "SongEndless2", "SongEndless3", "SongEndless4", "SongEndless5" })
        {
            var song = Resources.Load<StageSong>("Roguelike/" + name);
            Assert.That(song && song.intro && song.loop, name);
            Assert.That(loops.Add(song.loop), name);
        }
    }

    [Test]
    public void OnlyABetterGameIsARecord()
    {
        var book = new EndlessRecord();
        var alone = new List<int> { 1 };
        Assert.That(EndlessRun.Write(book, new EndlessState { round = 5, seconds = 100f, players = alone }), Is.True);
        Assert.That(EndlessRun.Write(book, new EndlessState { round = 4, seconds = 10f, players = alone }), Is.False);
        Assert.That(book.solo, Is.EqualTo(5));
        Assert.That(EndlessRun.Write(book, new EndlessState { round = 5, seconds = 80f, players = alone }), Is.False);
        Assert.That(book.soloTime, Is.EqualTo(80f));
        Assert.That(EndlessRun.Write(book, new EndlessState { round = 2, players = new List<int> { 1, 2 } }), Is.True);
        Assert.That((book.solo, book.team, book.runs), Is.EqualTo((5, 2, 4)));
        Assert.That(EndlessRun.Write(new EndlessRecord(), new EndlessState { players = alone }), Is.False, "no round cleared");
        // A game that was left and goes on is the same game.
        var again = new EndlessRecord();
        EndlessRun.Write(again, new EndlessState { seed = 5, round = 3, kills = 20, players = alone });
        EndlessRun.Write(again, new EndlessState { seed = 5, round = 6, kills = 33, players = alone });
        Assert.That((again.runs, again.kills, again.solo), Is.EqualTo((1, 33, 6)));
        EndlessRun.Write(again, new EndlessState { seed = 6, round = 1, kills = 4, players = alone });
        Assert.That((again.runs, again.kills), Is.EqualTo((2, 37)));
    }

    [Test]
    public void AKeptGameIsReadBackAndNothingWrongIs()
    {
        var stage = EndlessRooms.Build(77, 4, 2, new List<string>(), out _);
        RogueSnapshot Moment()
        {
            var moment = new RogueSnapshot { version = 1, state = new RogueState(), stage = stage.ToJson(), endless = new EndlessState { seed = 77, round = 4, players = new List<int> { 1, 2 } } };
            foreach (int id in new[] { 1, 2 }) moment.people.Add(new RogueSnapshot.Person { id = id, life = 1 });
            moment.hidden.Add(new RogueSnapshot.Thing { type = (int)ItemType.Heart, value = 40 });
            return moment;
        }
        RogueSnapshot Again(RogueSnapshot moment, bool endless = true) => RogueSave.Read(RogueSave.Pack(JsonUtility.ToJson(moment)), endless);
        var back = Again(Moment());
        Assert.That(back, Is.Not.Null);
        Assert.That((back.endless.round, back.hidden.Count), Is.EqualTo((4, 1)));
        Assert.That(Again(Moment(), false), Is.Null, "a game of the other mode");
        var lost = Moment();
        lost.endless.phase = (int)EndlessPhase.Lost;
        Assert.That(Again(lost), Is.Null, "a lost game");
        var far = Moment();
        far.endless.round = -1;
        Assert.That(Again(far), Is.Null);
        Assert.That(RogueSave.Seat(back, new[] { 3 }), Is.False);
        Assert.That(RogueSave.Seat(back, new[] { 4, 2 }), Is.True);
        Assert.That(back.endless.players, Is.EquivalentTo(new[] { 2, 4 }));
        Assert.That(back.people.ConvertAll(person => person.id), Is.EquivalentTo(new[] { 2, 4 }));
    }

    [Test]
    public void TheWordsExistInFourLanguages()
    {
        foreach (string key in EndlessText.Keys)
            foreach (var language in new[] { GameLanguage.English, GameLanguage.PortugueseBr, GameLanguage.Spanish, GameLanguage.Japanese })
                Assert.That(EndlessText.Get(key, language), Is.Not.Empty, key);
    }

    [Test]
    public void TheModeIsAnOnlineRoom()
    {
        Assert.That(OnlineRoomRules.IsValid(OnlineRoomMode.Endless), Is.True);
        Assert.That(OnlineRoomRules.Capacity(OnlineRoomMode.Endless), Is.EqualTo(4));
        Assert.That(OnlineRoomRules.Order, Does.Contain(OnlineRoomMode.Endless));
        Assert.That(OnlineRoomRules.ReadMode(new[] { "-room-mode", "Endless" }), Is.EqualTo(OnlineRoomMode.Endless));
        Assert.That(BombermanNetworkManager.IsOwnerMenuScene(EndlessRun.HubScene), Is.True);
    }

    [Test]
    public void TheDebugMenuNamesEverythingItChanges()
    {
        for (int item = 0; item < DebugItems.Count; item++) Assert.That(DebugItems.Name(item), Is.Not.Empty);
    }
}
