using System;
using System.Collections.Generic;
using UnityEngine;

// Ways to begin a stage without an empty board: an official arena or a surprise.
public static class StageTemplates
{
    const int W = CustomStage.Width, H = CustomStage.Height;

    public static CustomStage Open()
    {
        var stage = CustomStage.Blank("");
        stage.wallCells = new string(CustomStage.Empty, CustomStage.Cells);
        return stage;
    }

    // Turns an official arena into a regular stage, with every piece ready to be moved.
    static readonly string[] beginners = { "RedRobot", "CrazyCup", "Fooler", "Springer" };

    // A few easy enemies, far from the corners where players start. The author changes them at will.
    public static CustomStage Populate(CustomStage stage)
    {
        stage.adventure = "new";
        stage.Normalize();
        for (int i = CustomStage.BossStart; i < 6; i++)
            if (stage.gimmicks[stage.spawns[i]] == CustomStage.Empty) stage.wallCells = CustomStage.Set(stage.wallCells, stage.spawns[i], CustomStage.Empty);
        var layout = new CustomLayout(stage);
        var free = new List<int>();
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            int x = i % CustomStage.Width, y = i / CustomStage.Width;
            if (!layout.Reaches(x, y) || layout.HasFootprint(x, y) || stage.gimmicks[i] != CustomStage.Empty || stage.blockCells[i] != CustomStage.Empty) continue;
            bool near = false;
            for (int slot = 0; slot < CustomStage.BossStart; slot++)
                near |= Mathf.Abs(stage.spawns[slot] % CustomStage.Width - x) + Mathf.Abs(stage.spawns[slot] / CustomStage.Width - y) < 5;
            if (!near) free.Add(i);
        }
        for (int i = 0; i < 4 && free.Count > 0; i++)
        {
            int pick = free[(i * 2 + 1) * free.Count / 8];
            stage.SetFoe(pick, beginners[i % 2]);
        }
        return stage;
    }

    // A room for a duel: the players below, the boss above.
    public static CustomStage BossRoom(int kind)
    {
        bool giant = StageBoss.IsGiant(kind);
        var stage = CustomStage.Blank(""); // With the pillars of the campaign: the big bosses move over them.
        stage.adventure = "new";
        stage.boss = kind;
        stage.density = giant ? 0 : 35;
        string look = (StageBoss.Kind)kind switch { StageBoss.Kind.ClownMask => "10", StageBoss.Kind.SunMask => "2-7", StageBoss.Kind.FreezerVenus => "3-6", _ => "11" };
        stage.ground = StageTiles.HasGround(look) ? look : "23";
        if (StageTiles.HasWall(look)) stage.wall = look;
        if (StageTiles.HasBlock(look)) stage.block = look;
        stage.frame = StageTiles.HasFrame(look) ? look : look == "3-6" ? "23" : "10";
        stage.spawns = new[] { 134, 138, 132, 140, giant ? 45 : 6, 75 };
        return stage.Normalize();
    }

    public static CustomStage FromArena(int arena, int variant)
    {
        var stage = CustomStage.Blank("");
        if (BuiltInArenas.Has(arena))
        {
            // Already a drawing. Only the identity changes.
            var copy = BuiltInArenas.Layout(arena, variant).Stage.Copy();
            copy.id = stage.id;
            return copy;
        }
        string id = arena.ToString();
        stage.ground = stage.frame = id;
        stage.wall = StageTiles.HasWall(id) ? id : "1";
        stage.block = StageTiles.HasBlock(id) ? id : "1";

        var walls = new char[CustomStage.Cells];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
            walls[CustomStage.Index(x, y)] = BattleArenaLayout.IsWall(variant, x, y, arena) ? CustomStage.Default : CustomStage.Empty;
        stage.wallCells = new string(walls);
        for (int i = 0; i < 6; i++)
        {
            var start = BattleArenaLayout.Spawn(variant, i, arena);
            stage.spawns[i] = CustomStage.Index(start.x, start.y);
        }

        var draft = new StageDraft(stage);
        var map = BattleArenaLayout.Map(arena, variant);
        int mechanic = BattleArenaLayout.ArenaMechanic(arena, variant);
        if (map != null)
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                char symbol = Piece(mechanic, variant, map[y][x], x, y);
                if (symbol == StageGimmick.Boiler) draft.Paint(StageBrush.Of(symbol), x, y - 1);
                else if (symbol != CustomStage.Empty) draft.Paint(StageBrush.Of(symbol), x, y);
            }
        if (mechanic == 12)
        {
            // Every track of that arena has a stop. The cart starts at the first one.
            int stop = string.Concat(map).IndexOfAny("AHIJ".ToCharArray());
            draft.Paint(StageBrush.Of(StageGimmick.Station), stop % W, stop / W);
        }
        stage = draft.Stage;
        // Tracks here are free drawings. A stop beside the station joins the loop, so drop what no cart reaches.
        var layout = new CustomLayout(stage);
        var pieces = stage.gimmicks.ToCharArray();
        for (int i = 0; i < pieces.Length; i++)
            if (pieces[i] is StageGimmick.Rail or StageGimmick.Tunnel && layout.Gimmick(i % W, i / W) == CustomStage.Empty) pieces[i] = CustomStage.Empty;
        stage.gimmicks = new string(pieces);
        stage.rules = (int)(mechanic switch { 2 => CustomStage.Rule.FallingBombs, 16 => CustomStage.Rule.Regrow | CustomStage.Rule.WallJump, 17 => CustomStage.Rule.Tractors, _ => default(CustomStage.Rule) });
        stage.effects = (int)(mechanic switch
        {
            8 => CustomStage.Effect.Rain, 13 => CustomStage.Effect.Darkness, 19 => CustomStage.Effect.Heat,
            20 => CustomStage.Effect.Underwater | CustomStage.Effect.Fish, 21 => CustomStage.Effect.Sandstorm, _ => default(CustomStage.Effect)
        });
        // The same amount of soft blocks as the original.
        stage.density = 100;
        int room = new CustomLayout(stage).PlacementCells(0).Count;
        stage.density = arena is 10 or 11 || room == 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(BattleArenaLayout.BlockCount(arena, variant) * 100f / room / 5f) * 5, 0, 95);
        return stage.Normalize();
    }

    static char Piece(int mechanic, int variant, char symbol, int x, int y)
    {
        const string heading = "^>v<";
        int turn = heading.IndexOf(symbol);
        switch (mechanic)
        {
            case 3: return symbol is >= 'A' and <= 'M' ? StageGimmick.Powder : CustomStage.Empty;
            case 4: return symbol == 'S' ? StageGimmick.Spring : CustomStage.Empty;
            case 5: return turn >= 0 ? StageGimmick.Belts[turn] : symbol is 'R' or 'F' ? symbol : CustomStage.Empty;
            case 6:
                if (turn >= 0) return StageGimmick.Arrows[turn];
                return (turn = "URDL".IndexOf(symbol)) >= 0 ? StageGimmick.Spinners[turn] : CustomStage.Empty;
            case 7: return symbol switch { 'B' => StageGimmick.PortalBlue, 'R' => StageGimmick.PortalRed, 'G' => StageGimmick.PortalGreen, _ => CustomStage.Empty };
            case 8: return symbol is 'T' or 'O' ? symbol : CustomStage.Empty;
            case 9:
                if (symbol == 'S') return StageGimmick.Station;
                if (symbol == 'B') return StageGimmick.RailButton;
                return BattleArenaLayout.RailTile(variant, x, y) >= 0 ? StageGimmick.Rail : CustomStage.Empty;
            case 12:
                if (symbol == 'K') return StageGimmick.Tunnel;
                return BattleArenaLayout.PortalRailTile(variant, x, y, false) >= 0 ? StageGimmick.Rail : CustomStage.Empty;
            case 13: return symbol == '!' ? StageGimmick.Switch : CustomStage.Empty;
            case 14:
                if (turn >= 0) return StageGimmick.Magnets[turn];
                return symbol == 'D' ? StageGimmick.Dynamite : symbol == 'F' ? StageGimmick.PowerGround : CustomStage.Empty;
            case 15: return symbol == 'O' ? StageGimmick.Grate : CustomStage.Empty;
            case 18: return symbol is >= 'a' and <= 'z' ? StageGimmick.Fuse : symbol == 'O' ? StageGimmick.Boiler : CustomStage.Empty;
            case 19: return symbol == 'O' ? StageGimmick.Volcano : CustomStage.Empty;
            case 20: return turn >= 0 ? StageGimmick.Currents[turn] : symbol is 'G' or 'C' ? symbol : CustomStage.Empty;
            case 21: return turn >= 0 ? StageGimmick.Sands[turn] : symbol == 'W' ? StageGimmick.Pyramid : CustomStage.Empty;
            default: return CustomStage.Empty;
        }
    }

    // ----- Surprise -----

    static readonly string[] patterns =
    {
        "xxxxxxx|x#x#x#x|xxxxxxx|x#x#x#x|xxxxxxx|x#x#x#x",   // Pillars.
        "xxxxxxx|x##x#x#|xxxxxxx|x#x##x#|xxxxxxx|x#x#x#x",
        "xxxxxxx|x#x#x#x|xxx#xxx|x#x#x##|xxxxxxx|x#x#x#x",
        "xxxxxxx|x#x#x##|xxxxxxx|x##x#xx|xxxxxx#|x#x#x#x",
        "xxxxxxx|x#xx#x#|xxxxxxx|x#x#x#x|xx#xxxx|x#x##x#",
        "xxxxxxx|xx#x#xx|x#xxx#x|xx#x#xx|xxxxxx#|x#x#x##"
    };

    // A quarter is chosen and mirrored, so every surprise is fair to all corners.
    public static CustomStage Surprise(int seed)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var random = new System.Random(unchecked(seed * 397 + attempt));
            T Any<T>(IReadOnlyList<T> list) => list[random.Next(list.Count)];
            var stage = CustomStage.Blank("");
            string look = Any(StageTiles.Themes);
            stage.ground = look;
            stage.wall = StageTiles.HasWall(look) ? look : "1";
            stage.block = StageTiles.HasBlock(look) ? look : "1";
            stage.frame = StageTiles.HasFrame(look) ? look : "1";
            stage.density = 50 + random.Next(7) * 5;
            var rows = Any(patterns).Split('|');
            var walls = new char[CustomStage.Cells];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                walls[CustomStage.Index(x, y)] = rows[Math.Min(y, H - 1 - y)][Math.Min(x, W - 1 - x)] == '#' ? CustomStage.Default : CustomStage.Empty;
            stage.wallCells = new string(walls);

            var draft = new StageDraft(stage) { Mirror = StageMirror.Both };
            var pieces = new[] { "s", "B", "56", "13", "G", "=", "D", "f", "{[", "wd", "T", "O", "c", "XK", "ey", "MM", "I", "q" };
            int kinds = 1 + random.Next(3);
            for (int kind = 0; kind < kinds; kind++)
            {
                string symbols = Any(pieces);
                int count = symbols is "T" or "O" or "B" or "I" or "q" ? 1 : 1 + random.Next(3);
                for (int i = 0; i < count; i++)
                {
                    int x = random.Next(1, 6), y = random.Next(1, 5);
                    if (symbols == "=" ? walls[CustomStage.Index(x, y)] != CustomStage.Default : walls[CustomStage.Index(x, y)] == CustomStage.Default && symbols is not ("T" or "O")) continue;
                    draft.Paint(StageBrush.Of(symbols[random.Next(symbols.Length)]), x, y);
                }
            }
            stage = draft.Stage;
            if (random.Next(3) == 0) stage.effects = (int)Any(new[] { CustomStage.Effect.Rain, CustomStage.Effect.Snow, CustomStage.Effect.Heat, CustomStage.Effect.Sandstorm,
                CustomStage.Effect.Night, CustomStage.Effect.Thunder, CustomStage.Effect.Wind });
            if (random.Next(4) == 0) stage.rules = (int)Any(new[] { CustomStage.Rule.FallingBombs, CustomStage.Rule.Regrow, CustomStage.Rule.Quake,
                CustomStage.Rule.FireGrows, CustomStage.Rule.Farewell, CustomStage.Rule.ItemRain });
            stage.Normalize();
            if (new CustomLayout(stage).Issues.Count == 0) return stage;
        }
        return CustomStage.Blank("");
    }

    // Six open cells as far apart as possible.
    public static int[] RandomStarts(CustomStage stage)
    {
        var random = new System.Random();
        var open = new List<int>();
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            int x = i % W, y = i / W, exits = 0;
            if (stage.wallCells[i] != CustomStage.Empty || StageGimmick.Find(stage.gimmicks[i]) is { solid: true }) continue;
            foreach (var step in new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left })
                if (CustomStage.InBounds(x + step.x, y + step.y) && stage.wallCells[CustomStage.Index(x + step.x, y + step.y)] == CustomStage.Empty) exits++;
            if (exits > 1) open.Add(i);
        }
        if (open.Count < 6) return (int[])stage.spawns.Clone();
        var starts = new List<int> { open[random.Next(open.Count)] };
        while (starts.Count < 6)
        {
            int best = -1;
            float bestScore = -1f;
            foreach (int cell in open)
            {
                if (starts.Contains(cell)) continue;
                float nearest = float.MaxValue;
                foreach (int other in starts)
                    nearest = Mathf.Min(nearest, Mathf.Abs(cell % W - other % W) + Mathf.Abs(cell / W - other / W));
                nearest += (float)random.NextDouble() * 2f;
                if (nearest > bestScore) { bestScore = nearest; best = cell; }
            }
            starts.Add(best);
        }
        return starts.ToArray();
    }
}
