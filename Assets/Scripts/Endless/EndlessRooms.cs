using System;
using System.Collections.Generic;
using UnityEngine;

// Turns the drawings of the roguelike rooms into rounds with the rules of the Normal Game.
public static class EndlessRooms
{
    const int W = CustomStage.Width;

    // How much enemy fits in a round. Friends bring more of them.
    public static float Budget(int round, int players) => (4f + round * 0.55f) * (1f + 0.45f * (players - 1));
    public static int Most(int round, int players) => Mathf.Min(EndlessRun.MostFoes, 4 + round / 6 + players - 1);
    // Every ten rounds enemies of another world join.
    public static int Worlds(int round) => Mathf.Min(RogueRun.Worlds, 1 + round / 10);

    // Every place that a round may be played in, and which of the three sets of colours its rival wears.
    static readonly (RogueRooms.Biome look, int colours)[] biomes =
    {
        (new("16", "16", "16", "16"), 1), (new("17", "17", "17", "17"), 1), (new("8", "8", "8", "8"), 1), (new("14", "14", "14", "14"), 1),
        (new("19", "19", "19", "19", CustomStage.Effect.Heat), 2), (new("18", "18", "18", "18", CustomStage.Effect.Heat), 2), (new("21", "21", "21", "21", CustomStage.Effect.Heat), 2),
        (new("22", "22", "22", "22", CustomStage.Effect.Snow), 3), (new("22", "6", "22", "22", CustomStage.Effect.Snow), 3),
        (new("20", "20", "20", "20", CustomStage.Effect.Underwater | CustomStage.Effect.Fish), 3), (new("4", "4", "4", "4"), 3), (new("6", "6", "6", "6"), 3), (new("23", "23", "23", "23"), 3),
        (new("5", "5", "5", "5"), 1), (new("3", "3", "3", "3"), 2), (new("7", "7", "7", "7"), 2)
    };
    public static int Biomes => biomes.Length;

    // The places come like cards of a shuffled deck: all of them before one comes back, and never the same one twice in a row.
    public static int BiomeOf(int seed, int round)
    {
        int leg = round / EndlessRun.ThemeEvery;
        return Deck(seed, leg / biomes.Length)[leg % biomes.Length];
    }

    static List<int> Deck(int seed, int turn)
    {
        var deck = new List<int>();
        for (int i = 0; i < biomes.Length; i++) deck.Add(i);
        RogueRooms.Shuffle(RogueRooms.Dice(seed, turn, 8), deck);
        if (turn > 0 && Deck(seed, turn - 1)[^1] == deck[0]) deck.Reverse();
        return deck;
    }

    public static CustomStage Build(int seed, int round, int players, List<string> recent, out string room)
    {
        for (int attempt = 0; attempt < 24; attempt++)
            if (Try(seed, round, players, recent, attempt, out room) is { } stage) return stage;
        room = "";
        Debug.LogError($"No drawing fits round {round + 1} of seed {seed}");
        return null;
    }

    static CustomStage Try(int seed, int round, int players, List<string> recent, int attempt, out string id)
    {
        var dice = RogueRooms.Dice(seed, round, 300 + attempt);
        bool boss = EndlessRun.IsBossRound(round);
        var choices = RogueContent.Rooms.FindAll(room => room.kind == (boss ? "boss" : "normal"));
        var fresh = choices.FindAll(room => !recent.Contains(room.id));
        if (fresh.Count > 0) choices = fresh;
        var drawing = choices[dice.Next(choices.Count)].Mirrored(dice.Next(2) == 0, dice.Next(2) == 0);
        id = drawing.id;

        // A new place every few rounds.
        var (look, colours) = biomes[BiomeOf(seed, round)];
        var stage = RogueRooms.Raise(drawing, dice, look, players);
        stage.id = stage.adventure = "endless";
        if (boss) SetBoss(stage, dice, seed, round, colours);
        else
        {
            // One of the last rounds before a boss is played in the dark.
            if (round % EndlessRun.BossEvery == 7 && !stage.Has(CustomStage.Effect.Darkness)) stage.effects |= (int)CustomStage.Effect.Night;
            Cast(stage, drawing, dice, round, players);
        }
        Hide(stage, dice, seed, round);
        stage.Normalize();
        foreach (var issue in new CustomLayout(stage).Issues)
            if (issue.key != "EnemyNear") return null;
        return stage;
    }

    static void SetBoss(CustomStage stage, System.Random dice, int seed, int round, int colours)
    {
        int step = (round + 1) / EndlessRun.BossEvery;
        RogueRooms.SetBoss(stage, dice, seed + step, colours);
        stage.bossLevel = Mathf.Clamp((step - 1) / 2, 0, 2);
        stage.bossLife = Mathf.Min(StageBoss.MaxLife, 3 + (step - 1) / 2);
    }

    // The kinds that this round may bring: the easy ones at first, more expensive ones later.
    public static List<RogueFoe> Known(int round)
    {
        int worlds = Worlds(round), dearest = 1 + round / 4;
        return new List<RogueFoe>(Array.FindAll(RogueContent.Enemies, foe => foe.cost <= dearest && Array.Exists(foe.worlds, world => world <= worlds) && StageFoe.Load(foe.id)));
    }

    static void Cast(CustomStage stage, RogueRoom drawing, System.Random dice, int round, int players)
    {
        var known = Known(round);
        if (known.Count == 0) return;
        // Three kinds at most, so everybody can learn them while they run.
        var cast = new List<RogueFoe>();
        for (int i = 0; i < 3 && known.Count > 0; i++)
        {
            int pick = dice.Next(known.Count);
            cast.Add(known[pick]);
            known.RemoveAt(pick);
        }
        cast.Sort((one, two) => two.cost.CompareTo(one.cost));
        float budget = Budget(round, players);
        int most = Most(round, players), placed = 0;
        foreach (int cell in Places(stage, drawing, dice, most, players))
        {
            if (placed >= most) break;
            // One of the strong ones, and the others share the rest.
            var next = cast[placed == 0 ? 0 : placed % cast.Count];
            if (next.cost > budget) next = cast[^1];
            if (next.cost > budget && placed > 2) break;
            stage.SetFoe(cell, next.id);
            budget -= next.cost;
            placed++;
        }
    }

    // Where the drawing wants them first, then any open place that is far from the players.
    static List<int> Places(CustomStage stage, RogueRoom drawing, System.Random dice, int most, int players)
    {
        var places = drawing.Cells('e');
        places.AddRange(drawing.Cells('h'));
        RogueRooms.Shuffle(dice, places);
        if (places.Count >= most) return places;
        var layout = new CustomLayout(stage);
        var more = new List<int>();
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            int x = cell % W, y = cell / W;
            if (places.Contains(cell) || stage.blockCells[cell] != CustomStage.Empty || layout.IsWall(x, y) || layout.HasFootprint(x, y) || layout.Gimmick(x, y) != CustomStage.Empty || !layout.Reaches(x, y)) continue;
            if (RogueRooms.FarFromStarts(stage, cell, players, 1)) more.Add(cell);
        }
        RogueRooms.Shuffle(dice, more);
        places.AddRange(more);
        return places;
    }

    static readonly ItemType[] basics = { ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.SpeedIncrese };
    static readonly ItemType[] treats =
    {
        ItemType.BombKick, ItemType.PierceBomb, ItemType.BombPunch, ItemType.ControlBomb, ItemType.PowerGlove, ItemType.PowerBomb, ItemType.LineBomb,
        ItemType.RubberBomb, ItemType.MagnetBomb, ItemType.SearchBomb, ItemType.DestructiblePass, ItemType.BombPass, ItemType.FullFire, ItemType.CherryBomb
    };

    // One heart in every ten rounds. Nobody knows in which one.
    public static bool HasHeart(int seed, int round) => round % 10 == RogueRooms.Dice(seed, round / 10, 9).Next(10);

    // What the blocks keep: two or three basics, a treat every other round, and an egg now and then.
    static void Hide(CustomStage stage, System.Random dice, int seed, int round)
    {
        stage.customItems = true;
        var items = new int[GameManager.BattleModeHiddenDropEntries.Length];
        void Add(ItemType item)
        {
            int slot = Array.FindIndex(GameManager.BattleModeHiddenDropEntries, entry => entry.Kind == GameManager.BattleModeHiddenDropEntryKind.Item && entry.ItemType == item);
            if (slot >= 0) items[slot]++;
        }
        int first = dice.Next(basics.Length);
        for (int i = 0; i < (round < 6 ? 3 : 2); i++) Add(basics[(first + i) % basics.Length]);
        if (round % 2 == 1) Add(treats[dice.Next(round < 6 ? 5 : treats.Length)]);
        if (HasHeart(seed, round)) Add(ItemType.Heart);
        if (round % 5 == 2)
            items[Array.FindIndex(GameManager.BattleModeHiddenDropEntries, entry => entry.Kind == GameManager.BattleModeHiddenDropEntryKind.RandomEggsMin)] =
            items[Array.FindIndex(GameManager.BattleModeHiddenDropEntries, entry => entry.Kind == GameManager.BattleModeHiddenDropEntryKind.RandomEggsMax)] = 1;
        stage.items = items;
    }
}
