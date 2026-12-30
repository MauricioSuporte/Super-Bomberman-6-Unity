using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// One room drawn by hand, in the format of Docs/roguelike/design.md, and the variations a run may show of it.
public sealed class RogueRoom
{
    const int W = CustomStage.Width, H = CustomStage.Height;

    public string id = "", kind = "normal", note = "";
    public int[] worlds = { 1, 2, 3 };
    public int min = 1, max = 6, size = 6, effects;
    public char[] map = new char[W * H], pieces = new char[W * H];

    public bool InWorld(int world) => Array.IndexOf(worlds, world) >= 0;

    public static List<RogueRoom> Parse(string text)
    {
        var rooms = new List<RogueRoom>();
        RogueRoom room = null;
        bool second = false;
        int row = 0;
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("//", StringComparison.Ordinal) || line.Length == 0) continue;
            if (line[0] == '@')
            {
                rooms.Add(room = new RogueRoom());
                Array.Fill(room.map, '.');
                Array.Fill(room.pieces, CustomStage.Empty);
                room.ReadHead(line);
                second = false;
                row = 0;
                continue;
            }
            if (room == null) continue;
            if (line == "~") { second = true; row = 0; continue; }
            if (row >= H || line.Length != W) continue;
            var target = second ? room.pieces : room.map;
            for (int x = 0; x < W; x++) target[row * W + x] = line[x];
            row++;
        }
        return rooms;
    }

    void ReadHead(string line)
    {
        int quote = line.IndexOf("note=\"", StringComparison.Ordinal);
        if (quote >= 0)
        {
            note = line.Substring(quote + 6).TrimEnd('"');
            line = line.Substring(0, quote);
        }
        foreach (string part in line.Substring(1).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int equal = part.IndexOf('=');
            if (equal < 0) continue;
            string value = part.Substring(equal + 1);
            switch (part.Substring(0, equal))
            {
                case "id": id = value; break;
                case "kind": kind = value; break;
                case "min": min = int.Parse(value); break;
                case "max": max = int.Parse(value); break;
                case "size": size = int.Parse(value); break;
                case "worlds": worlds = Array.ConvertAll(value.Split(','), int.Parse); break;
                case "effects":
                    foreach (string name in value.Split('+'))
                        if (Enum.TryParse(name, out CustomStage.Effect effect)) effects |= (int)effect;
                    break;
            }
        }
    }

    // Mirrors keep the design and change the way it is read. Boilers only stand upright.
    public RogueRoom Mirrored(bool sideways, bool upsideDown)
    {
        if (Array.IndexOf(pieces, StageGimmick.Boiler) >= 0) upsideDown = false;
        var copy = new RogueRoom { id = id, kind = kind, note = note, worlds = worlds, min = min, max = max, size = size, effects = effects };
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            int from = y * W + x, to = (upsideDown ? H - 1 - y : y) * W + (sideways ? W - 1 - x : x);
            char piece = pieces[from];
            if (StageGimmick.Find(piece) is { } item)
            {
                if (sideways) piece = item.Mirrored(true);
                if (upsideDown) piece = StageGimmick.Find(piece).Mirrored(false);
            }
            copy.map[to] = map[from];
            copy.pieces[to] = piece;
        }
        return copy;
    }

    public List<int> Cells(char mark)
    {
        var cells = new List<int>();
        for (int i = 0; i < map.Length; i++) if (map[i] == mark) cells.Add(i);
        return cells;
    }

    public int Cell(char mark) => Array.IndexOf(map, mark);
}

// Turns a drawing into the stage of this run: which mirror, which blocks, who waits inside.
public static class RogueRooms
{
    const int W = CustomStage.Width;

    public sealed class Plan
    {
        public CustomStage stage;
        public string room = "";
        public int elite = -1, reward = -1;
        public int[] doors = Array.Empty<int>();
        public RogueFoe eliteFoe;
        public int extraArmor; // Budget that found no place for another enemy.
    }

    static int Hash(int seed, int room) => unchecked((seed * 486187739 + room * 16777619) ^ 0x5bd1e995);
    public static System.Random Dice(int seed, int room, int use) => new(Hash(seed, room * 31 + use));

    static T Any<T>(System.Random dice, IReadOnlyList<T> list) => list[dice.Next(list.Count)];

    internal static void Shuffle<T>(System.Random dice, IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = dice.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // What a place is made of. The air goes with it: heat, snow or nothing special.
    public readonly struct Biome
    {
        public readonly string floor, wall, frame, block;
        public readonly CustomStage.Effect air;
        public Biome(string floor, string wall, string frame, string block, CustomStage.Effect air = 0) =>
            (this.floor, this.wall, this.frame, this.block, this.air) = (floor, wall, frame, block, air);
    }

    static CustomStage.Effect AirOf(int world) => world == 2 ? CustomStage.Effect.Heat : world == 3 ? CustomStage.Effect.Snow : 0;

    // The look of a world stays the same during a run. Its walls may come from another theme.
    static Biome Look(int seed, int world)
    {
        var look = Array.Find(RogueContent.Looks, item => item.world == world);
        if (look == null || look.themes.Length == 0) return world switch { 2 => new Biome("19", "19", "19", "19", AirOf(2)), 3 => new Biome("22", "22", "22", "22", AirOf(3)), _ => new Biome("16", "16", "16", "16") };
        int pick = Dice(seed, world, 7).Next(look.themes.Length);
        string Of(string[] list) => pick < list.Length ? list[pick] : look.themes[pick];
        return new Biome(look.themes[pick], Of(look.walls), Of(look.frames), Of(look.blocks), AirOf(world));
    }

    public static Plan Build(int seed, int index, bool danger, int players, int moreEnemies, bool dark, List<string> recent)
    {
        for (int attempt = 0; attempt < 24; attempt++)
        {
            var plan = Try(seed, index, danger, players, moreEnemies, dark, recent, attempt);
            if (plan != null) return plan;
        }
        Debug.LogError($"No room fits place {index + 1} of seed {seed}");
        return null;
    }

    static Plan Try(int seed, int index, bool danger, int players, int moreEnemies, bool dark, List<string> recent, int attempt)
    {
        var dice = Dice(seed, index, 100 + attempt);
        int world = index / RogueRun.RoomsPerWorld + 1, place = index % RogueRun.RoomsPerWorld + 1;
        string kind = place == RogueRun.RoomsPerWorld ? "boss" : place == RogueRun.EliteRoom ? "elite" : "normal";
        var choices = RogueContent.Rooms.FindAll(room => room.kind == kind && room.InWorld(world) && (kind != "normal" || room.min <= place && place <= room.max));
        // Not the same drawing twice in a run, while there are others.
        var fresh = choices.FindAll(room => recent == null || !recent.Contains(room.id));
        if (fresh.Count > 0) choices = fresh;
        if (choices.Count == 0) choices = RogueContent.Rooms.FindAll(room => room.kind == kind);
        if (choices.Count == 0) return null;
        var drawing = Any(dice, choices).Mirrored(dice.Next(2) == 0, attempt < 12 && dice.Next(2) == 0);

        var stage = Raise(drawing, dice, Look(seed, world), players);
        stage.id = stage.adventure = "rogue";
        if (dark) stage.effects = (stage.effects | (int)CustomStage.Effect.Night) & ~(int)CustomStage.Effect.Darkness;
        // The rival of each world brings the danger that goes with it.
        if (kind == "boss" && world == 1) stage.rules |= (int)CustomStage.Rule.Tractors;
        if (kind == "boss" && world == 2) stage.rules |= (int)CustomStage.Rule.Quake;
        if (kind == "boss" && world == 3) stage.effects |= (int)CustomStage.Effect.Wind;

        var plan = new Plan { stage = stage, room = drawing.id, reward = drawing.Cell('R'), doors = drawing.Cells('D').ToArray() };
        if (kind == "boss") SetBoss(stage, dice, seed, world);
        else Cast(plan, drawing, dice, index, world, place, danger, players, moreEnemies);

        stage.Normalize();
        var issues = new CustomLayout(stage).Issues;
        foreach (var issue in issues)
        {
            // Enemies are placed by hand at a fair distance. The editor only asks for more than that.
            if (issue.key is "EnemyNear") continue;
            if (attempt == 23) Debug.LogError($"Room {drawing.id}: {issue.key} at {issue.cell}");
            return null;
        }
        return plan;
    }

    // The quiet room before a rival: no enemies, no blocks, no surprises, and always bright.
    public static Plan BuildStop(int seed, int index, RogueStop stop, int players)
    {
        var dice = Dice(seed, index, 900);
        string kind = stop == RogueStop.Shop ? "shop" : "gift";
        var choices = RogueContent.Rooms.FindAll(room => room.kind == kind);
        if (choices.Count == 0) { Debug.LogError("No room for the " + kind); return null; }
        var drawing = Any(dice, choices).Mirrored(false, false);
        var stage = Raise(drawing, dice, Look(seed, index / RogueRun.RoomsPerWorld + 1), players, true);
        stage.id = stage.adventure = "rogue";
        stage.Normalize();
        return new Plan { stage = stage, room = drawing.id, reward = drawing.Cell('R'), doors = drawing.Cells('D').ToArray() };
    }

    // A drawing with the walls, blocks, pieces and air of a world. Nobody is inside yet.
    // Everybody starts in a corner of their own, so the marks of the drawing move.
    internal static CustomStage Raise(RogueRoom drawing, System.Random dice, Biome look, int players, bool calm = false)
    {
        var stage = CustomStage.Blank(drawing.id);
        stage.adventure = drawing.id; // Four starts, not the six of a battle.
        stage.ground = StageTiles.HasGround(look.floor) ? look.floor : "1";
        stage.wall = StageTiles.HasWall(look.wall) ? look.wall : "1";
        stage.block = StageTiles.HasBlock(look.block) ? look.block : "1";
        stage.frame = StageTiles.HasFrame(look.frame) ? look.frame : "1";
        stage.density = 0;
        stage.effects = drawing.effects | (int)look.air;
        if (stage.Has(CustomStage.Effect.Night)) stage.effects &= ~(int)CustomStage.Effect.Darkness;
        stage.customItems = true; // Blocks are only part of the scenery here.
        stage.items = new int[GameManager.BattleModeHiddenDropEntries.Length];

        var walls = new char[CustomStage.Cells];
        var blocks = new char[CustomStage.Cells];
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            char mark = drawing.map[i];
            walls[i] = mark == '#' ? CustomStage.Default : CustomStage.Empty;
            blocks[i] = mark == 'x' ? CustomStage.Always : CustomStage.Empty;
        }
        stage.wallCells = new string(walls);
        stage.blockCells = new string(blocks);
        stage.gimmicks = new string(drawing.pieces);
        TakeCorners(stage, drawing, dice, players);
        if (calm) return stage;
        Hidden(stage, drawing, dice, look.air == CustomStage.Effect.Snow);
        // The layout keeps the closest shelter of every start free, as in the stage creator.
        Scatter(stage, drawing, dice);
        if (look.air == CustomStage.Effect.Snow) SnowBalls(stage, drawing, dice);
        return stage;
    }

    static int Steps(int one, int other) => Mathf.Abs(one % W - other % W) + Mathf.Abs(one / W - other / W);

    // How far enemies wait from a corner: one where somebody starts, or one that stays empty.
    public const int FoeGap = 5, EmptyGap = 3;
    internal static bool FarFromStarts(CustomStage stage, int cell, int players, int extra)
    {
        for (int slot = 0; slot < CustomStage.BossStart; slot++)
            if (Steps(stage.spawns[slot], cell) < (slot < players ? FoeGap + extra : EmptyGap)) return false;
        return true;
    }

    // Open floor that players can reach, with nothing on it.
    static bool OpenFloor(CustomLayout layout, int cell)
    {
        int x = cell % W, y = cell / W;
        return !layout.IsWall(x, y) && !layout.HasFootprint(x, y) && layout.Gimmick(x, y) == CustomStage.Empty && layout.Reaches(x, y) && layout.Stage.blockCells[cell] == CustomStage.Empty;
    }

    static void TakeCorners(CustomStage stage, RogueRoom drawing, System.Random dice, int players)
    {
        const int H = CustomStage.Height;
        int from = drawing.Cell('1'), boss = drawing.Cell('B');
        stage.spawns = new[] { from, drawing.Cell('2'), drawing.Cell('3'), drawing.Cell('4'), boss, -1 };
        var floor = new CustomLayout(stage);
        for (int i = 0; i < CustomStage.Cells; i++) if (drawing.map[i] is '1' or '2' or '3' or '4') drawing.map[i] = '.';

        // The first player takes the corner closest to the drawn start, the second one the opposite corner.
        int near = (from % W * 2 >= W ? 1 : 0) + (from / W * 2 >= H ? 2 : 0);
        var corners = new[] { near, 3 - near, near ^ 1, near ^ 2 };
        for (int slot = 0; slot < CustomStage.BossStart; slot++)
        {
            int corner = (corners[slot] & 2) / 2 * (H - 1) * W + (corners[slot] & 1) * (W - 1);
            var places = new List<int>();
            for (int i = 0; i < CustomStage.Cells; i++) if (drawing.map[i] is '.' or 'e' or 'h' && OpenFloor(floor, i)) places.Add(i);
            places.Sort((one, two) => Steps(one, corner) != Steps(two, corner) ? Steps(one, corner).CompareTo(Steps(two, corner)) : one.CompareTo(two));
            foreach (int cell in places)
            {
                if (Array.IndexOf(stage.spawns, cell, 0, slot) >= 0) continue;
                stage.spawns[slot] = cell;
                // A bomb at the start always leaves a way to hide.
                if (!new CustomLayout(stage).Issues.Any(issue => issue.cell == cell && issue.key.StartsWith("Spawn", StringComparison.Ordinal))) break;
            }
        }
        for (int slot = 0; slot < CustomStage.BossStart; slot++) drawing.map[stage.spawns[slot]] = (char)('1' + slot);

        // Whoever would wait too close to a corner waits somewhere else.
        var moved = new List<char>();
        int posts = 0;
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            if (drawing.map[i] is not ('e' or 'h' or 'E')) continue;
            posts++;
            if (FarFromStarts(stage, i, players, 0)) continue;
            moved.Add(drawing.map[i]);
            drawing.map[i] = '.';
        }
        // The marks that a start took.
        for (; posts < drawing.size; posts++) moved.Add('e');
        var free = new List<int>();
        for (int i = 0; i < CustomStage.Cells; i++)
            if (drawing.map[i] == '.' && OpenFloor(floor, i) && FarFromStarts(stage, i, players, 1)) free.Add(i);
        Shuffle(dice, free);
        foreach (char mark in moved)
        {
            int cell = free.FindIndex(place => !Array.Exists(new[] { -1, 1, -W, W }, step => place + step is >= 0 and < CustomStage.Cells && drawing.map[place + step] is 'e' or 'h' or 'E' or 'B'));
            if (cell < 0) cell = free.Count - 1;
            if (cell < 0) break;
            drawing.map[free[cell]] = mark;
            free.RemoveAt(cell);
        }
    }

    // ----- Surprises of the place -----

    const int MostHoles = 4;

    // Nobody sees which floor gives way, as in stage 3-5, and what fell stays open. So the room must work without it.
    static void Hidden(CustomStage stage, RogueRoom drawing, System.Random dice, bool ice)
    {
        int luck = dice.Next(6);
        var pieces = stage.gimmicks.ToCharArray();
        var cells = new List<int>();
        for (int i = 0; i < pieces.Length; i++) if (pieces[i] == StageGimmick.Fragile) cells.Add(i);
        if (cells.Count > 0)
        {
            if (luck >= 2 || !Holds(stage, drawing, cells)) return;
        }
        else
        {
            if (!ice || luck >= 2) return;
            var layout = new CustomLayout(stage);
            var open = new List<int>();
            for (int i = 0; i < CustomStage.Cells; i++) if (drawing.map[i] == '.' && OpenFloor(layout, i) && FarFromStarts(stage, i, 0, 0)) open.Add(i);
            Shuffle(dice, open);
            foreach (int cell in open)
            {
                if (cells.Count >= MostHoles) break;
                cells.Add(cell);
                if (!Holds(stage, drawing, cells)) cells.RemoveAt(cells.Count - 1);
            }
        }
        foreach (int cell in cells) pieces[cell] = StageGimmick.HiddenFragile;
        stage.gimmicks = new string(pieces);
    }

    // True when everybody, every prize and every door still meet with all these cells gone.
    internal static bool Holds(CustomStage stage, RogueRoom drawing, List<int> holes)
    {
        const int H = CustomStage.Height;
        var layout = new CustomLayout(stage);
        var seen = new HashSet<int>(holes);
        int start = stage.spawns[0];
        if (!seen.Add(start)) return false;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int here = queue.Dequeue(), x = here % W, y = here / W;
            foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                if (nx >= 0 && ny >= 0 && nx < W && ny < H && !layout.IsWall(nx, ny) && seen.Add(ny * W + nx)) queue.Enqueue(ny * W + nx);
        }
        // Nothing else may be cut off: neither a goal nor a piece of floor.
        for (int i = 0; i < CustomStage.Cells; i++)
            if (!seen.Contains(i) && layout.Reaches(i % W, i / W) || holes.Contains(i) && drawing.map[i] is not ('.' or 'x')) return false;
        return true;
    }

    // One or two snowballs hang over the first row, each one on a block of that row. Where the scenery has a block already is the best place.
    static void SnowBalls(CustomStage stage, RogueRoom drawing, System.Random dice)
    {
        if (dice.Next(2) == 0) return;
        var layout = new CustomLayout(stage);
        var places = new List<int>();
        for (int x = 1; x < W - 1; x++)
            if (drawing.map[x] is '.' or 'x' && !layout.IsWall(x, 0) && !layout.HasFootprint(x, 0) && layout.Gimmick(x, 0) == CustomStage.Empty && FarFromStarts(stage, x, 0, 0) &&
                (stage.blockCells[x] == CustomStage.Always || !Closes(stage, drawing, x))) places.Add(x);
        Shuffle(dice, places);
        places.Sort((one, two) => (stage.blockCells[one] == CustomStage.Always ? 0 : 1).CompareTo(stage.blockCells[two] == CustomStage.Always ? 0 : 1));
        for (int i = 0, left = 1 + dice.Next(2); i < places.Count && left > 0; i++)
        {
            if (i > 0 && Mathf.Abs(places[i] - places[0]) < 3) continue;
            stage.gimmicks = CustomStage.Set(stage.gimmicks, places[i], StageGimmick.SnowBall);
            left--;
        }
        stage.SettleSnowBalls();
    }

    // Would one more block here shut the open way to a door, a prize or an enemy?
    static bool Closes(CustomStage stage, RogueRoom drawing, int cell)
    {
        var layout = new CustomLayout(stage);
        bool[] Open(int shut)
        {
            var seen = new bool[CustomStage.Cells];
            var queue = new Queue<int>();
            queue.Enqueue(stage.spawns[0]);
            seen[stage.spawns[0]] = true;
            while (queue.Count > 0)
            {
                int here = queue.Dequeue(), x = here % W, y = here / W;
                foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    int next = ny * W + nx;
                    if (!CustomStage.InBounds(nx, ny) || seen[next] || next == shut || layout.IsWall(nx, ny) || stage.blockCells[next] == CustomStage.Always) continue;
                    seen[next] = true;
                    queue.Enqueue(next);
                }
            }
            return seen;
        }
        bool[] before = Open(-1), after = Open(cell);
        for (int i = 0; i < CustomStage.Cells; i++) if (i != cell && before[i] && !after[i]) return true;
        return false;
    }

    // Half of the blocks of a battle arena. Both sides receive the same ones, so the room still looks drawn and not spilled.
    const float BlockShare = 0.35f;

    static void Scatter(CustomStage stage, RogueRoom drawing, System.Random dice)
    {
        const int H = CustomStage.Height;
        var layout = new CustomLayout(stage);
        var blocks = stage.blockCells.ToCharArray();
        // Nothing stands where somebody starts or waits, nor where prizes and doors appear.
        var kept = new HashSet<int>();
        void Keep(int cell, int across, int down)
        {
            for (int y = cell / W - down; y <= cell / W + down; y++)
            for (int x = cell % W - across; x <= cell % W + across; x++)
                if (x >= 0 && y >= 0 && x < W && y < H) kept.Add(y * W + x);
        }
        for (int i = 0; i < CustomStage.Cells; i++)
            switch (drawing.map[i])
            {
                case '1': case '2': case '3': case '4': Keep(i, 1, 0); Keep(i, 0, 1); break;
                case 'E': case 'B': Keep(i, 1, 0); Keep(i, 0, 1); break;
                case 'R': Keep(i, 2, 0); break;
                case 'e': case 'h': case 'D': case '+': kept.Add(i); break;
            }
        bool Free(int cell) => !layout.IsWall(cell % W, cell / W) && !layout.HasFootprint(cell % W, cell / W) && blocks[cell] == CustomStage.Empty;
        var open = new List<int>();
        int room = 0;
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            if (!Free(i)) continue;
            room++;
            if (!kept.Contains(i) && !layout.IsReserved(i % W, i / W)) open.Add(i);
        }
        Shuffle(dice, open);
        int left = Mathf.RoundToInt(room * BlockShare);
        foreach (int cell in open)
        {
            if (left <= 0) break;
            int twin = cell / W * W + W - 1 - cell % W;
            foreach (int place in new[] { cell, twin })
                if (left > 0 && blocks[place] == CustomStage.Empty && open.Contains(place)) { blocks[place] = CustomStage.Always; left--; }
        }
        // A way to every door, to the prize and to the guard is always open. Blocks hide shortcuts, never the exit.
        int start = drawing.Cell('1');
        foreach (char goal in "DREBeh")
            foreach (int cell in drawing.Cells(goal)) Clear(blocks, layout, start, cell, goal is 'e' or 'h' ? 1 : 0);
        stage.blockCells = new string(blocks);
    }

    // Takes away the fewest blocks that join two places. An enemy may stay behind one, but not walled in.
    static void Clear(char[] blocks, CustomLayout layout, int from, int to, int allowed)
    {
        const int H = CustomStage.Height;
        var cost = new int[CustomStage.Cells];
        var before = new int[CustomStage.Cells];
        Array.Fill(cost, int.MaxValue);
        cost[to] = 0;
        var queue = new LinkedList<int>();
        queue.AddFirst(to);
        while (queue.Count > 0)
        {
            int here = queue.First.Value;
            queue.RemoveFirst();
            if (here == from) break;
            for (int way = 0; way < 4; way++)
            {
                int x = here % W + (way == 0 ? 1 : way == 1 ? -1 : 0), y = here / W + (way == 2 ? 1 : way == 3 ? -1 : 0);
                if (x < 0 || y < 0 || x >= W || y >= H || layout.IsWall(x, y)) continue;
                // Charges stand in the way until somebody lights them.
                if (StageGimmick.IsBlock(layout.Gimmick(x, y))) continue;
                int next = y * W + x, price = cost[here] + (blocks[next] == CustomStage.Always ? 1 : 0);
                if (price >= cost[next]) continue;
                cost[next] = price;
                before[next] = here;
                if (price == cost[here]) queue.AddFirst(next); else queue.AddLast(next);
            }
        }
        if (cost[from] == int.MaxValue || cost[from] <= allowed) return;
        // From the player towards the goal, so what stays closed is the last bit.
        for (int cell = from, open = cost[from] - allowed; cell != to && open > 0; cell = before[cell])
            if (blocks[cell] == CustomStage.Always) { blocks[cell] = CustomStage.Empty; open--; }
    }

    // The rival wears the colours of the world: green, red and orange, or blue. The palettes come in three sets of their own.
    static readonly int[][] commonColours = { new[] { 5, 11, 18 }, new[] { 3, 13, 17 }, new[] { 4, 12, 15 } };
    static readonly int[][] kamikazeColours = { new[] { 5, 11, 18, 23, 29, 36 }, new[] { 3, 13, 21, 31, 40 }, new[] { 4, 12, 15, 22, 30, 33 } };
    static readonly int[][] cossackColours = { new[] { 6, 12, 19, 31, 37, 44 }, new[] { 4, 14, 29, 39 }, new[] { 5, 13, 16, 30, 38, 41 } };

    public static int[] BossColours(BomberCharacter bomber, int world)
    {
        string folder = BomberSkinResourceCatalog.GetCharacterFolderName(bomber);
        var colours = folder == "CossackBomber" ? cossackColours : BomberSkinResourceCatalog.UsesKamikazePalette(folder) ? kamikazeColours : commonColours;
        return Array.FindAll(colours[Mathf.Clamp(world, 1, 3) - 1], skin => BomberSkinResourceCatalog.IsGeneratedSkin(bomber, (BomberSkin)skin));
    }

    internal static void SetBoss(CustomStage stage, System.Random dice, int seed, int world)
    {
        stage.boss = (int)StageBoss.Kind.Bomber;
        var balance = RogueContent.Balance;
        stage.bossLevel = Mathf.Clamp(RogueBalance.At(balance.bossLevel, world - 1), 0, 2);
        stage.bossLife = 1; // The real one is counted in points. See RogueFoeBody.
        // Three different rivals in one run.
        var bombers = new List<BomberCharacter>(BomberSkinResourceCatalog.GetAvailableCharacters());
        Shuffle(Dice(seed, 0, 55), bombers);
        stage.bossCharacter = (int)bombers[world % bombers.Count];
        var colours = BossColours((BomberCharacter)stage.bossCharacter, world);
        stage.bossSkin = colours.Length > 0 ? Any(dice, colours) : StageBoss.NextSkin(stage.bossCharacter, 1, 1);
        var items = new int[StageBoss.Items.Length];
        // More bombs, fire and speed with every world. With fewer bombs the first rival would only wait for its own.
        items[0] = Mathf.Max(2, world);
        items[1] = 1 + world;
        items[2] = world - 1;
        items[3] = 1;
        if (world > 1) items[4] = 1;
        items[10 + dice.Next(world == 1 ? 1 : 5)] = 1;
        stage.bossItems = items;
        stage.bossMount = world == 1 ? 0 : dice.Next(8);
    }

    // A small cast tells a clearer story than a bit of everything: one kind leads, one supports, sometimes one surprises.
    static void Cast(Plan plan, RogueRoom drawing, System.Random dice, int index, int world, int place, bool danger, int players, int moreEnemies)
    {
        var balance = RogueContent.Balance;
        var stage = plan.stage;
        var light = drawing.Cells('e');
        var heavy = drawing.Cells('h');
        Shuffle(dice, light);
        Shuffle(dice, heavy);
        float budget = RogueBalance.At(balance.roomBudget, index) * (1f + balance.coopBudget / 100f * (players - 1)) * (danger ? 1.4f : 1f) + moreEnemies * 1.5f;

        if (place == RogueRun.EliteRoom)
        {
            var elites = Array.FindAll(RogueContent.Elites, foe => foe.world == world || Array.IndexOf(foe.worlds, world) >= 0);
            if (elites.Length > 0 && drawing.Cell('E') >= 0)
            {
                plan.eliteFoe = Any(dice, elites);
                plan.elite = drawing.Cell('E');
                stage.SetFoe(plan.elite, plan.eliteFoe.id);
            }
        }

        var known = new List<RogueFoe>(Array.FindAll(RogueContent.Enemies, foe => Array.IndexOf(foe.worlds, world) >= 0 && foe.min <= place && StageFoe.Load(foe.id)));
        if (known.Count == 0) return;
        Shuffle(dice, known);
        static bool Heavy(RogueFoe foe) => foe.role is "tank" or "shooter" or "bomber";
        var leads = known.FindAll(foe => !Heavy(foe));
        var backs = known.FindAll(Heavy);
        var lead = leads.Count > 0 ? leads[0] : known[0];
        var second = leads.Count > 1 ? leads[1] : lead;
        var back = backs.Count > 0 ? backs[0] : second;
        int most = Mathf.Min(CustomStage.MaxEnemies, Mathf.Max(2, drawing.size + players - 1 + moreEnemies + (danger ? 1 : 0)));
        int placed = 0;
        if (heavy.Count > 0 && budget >= back.cost + lead.cost)
        {
            stage.SetFoe(heavy[0], back.id);
            heavy.RemoveAt(0);
            budget -= back.cost;
            placed++;
        }
        light.AddRange(heavy);
        foreach (int cell in light)
        {
            if (placed >= most) break;
            var next = placed % 3 == 2 ? second : lead;
            if (next.cost > budget && placed > 1) next = lead.cost < second.cost ? lead : second;
            if (next.cost > budget && placed > 1) break;
            stage.SetFoe(cell, next.id);
            budget -= next.cost;
            placed++;
        }
        // What the budget could not place makes the others tougher instead.
        plan.extraArmor = budget > 1f && placed > 0 ? Mathf.Clamp(Mathf.RoundToInt(budget * 5f / placed), 0, 10) : 0;
    }
}
