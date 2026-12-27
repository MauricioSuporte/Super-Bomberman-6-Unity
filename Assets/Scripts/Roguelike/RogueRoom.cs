using System;
using System.Collections.Generic;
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

    static void Shuffle<T>(System.Random dice, IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = dice.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // The look of a world stays the same during a run. Its walls may come from another theme.
    static (string floor, string wall, string frame, string block) Look(int seed, int world)
    {
        var look = Array.Find(RogueContent.Looks, item => item.world == world);
        if (look == null || look.themes.Length == 0) return world switch { 2 => ("19", "19", "19", "19"), 3 => ("22", "22", "22", "22"), _ => ("16", "16", "16", "16") };
        int pick = Dice(seed, world, 7).Next(look.themes.Length);
        string Of(string[] list) => pick < list.Length ? list[pick] : look.themes[pick];
        return (look.themes[pick], Of(look.walls), Of(look.frames), Of(look.blocks));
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

        var stage = CustomStage.Blank(drawing.id);
        stage.id = "rogue";
        stage.adventure = "rogue";
        var (look, wall, frame, block) = Look(seed, world);
        stage.ground = StageTiles.HasGround(look) ? look : "1";
        stage.wall = StageTiles.HasWall(wall) ? wall : "1";
        stage.block = StageTiles.HasBlock(block) ? block : "1";
        stage.frame = StageTiles.HasFrame(frame) ? frame : "1";
        stage.density = 0;
        stage.effects = drawing.effects | (dark ? (int)CustomStage.Effect.Night : 0);
        if (stage.Has(CustomStage.Effect.Night)) stage.effects &= ~(int)CustomStage.Effect.Darkness;
        stage.customItems = true; // Blocks are only part of the scenery here.
        stage.items = new int[GameManager.BattleModeHiddenDropEntries.Length];

        // One or two of the optional groups of blocks stand, never none when the drawing has them.
        var groups = new List<char>();
        foreach (char group in "abc") if (drawing.Cell(group) >= 0) groups.Add(group);
        Shuffle(dice, groups);
        if (groups.Count > 1)
        {
            int keep = 1 + dice.Next(Mathf.Min(2, groups.Count));
            groups.RemoveRange(keep, groups.Count - keep);
        }
        var walls = new char[CustomStage.Cells];
        var blocks = new char[CustomStage.Cells];
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            char mark = drawing.map[i];
            walls[i] = mark == '#' ? CustomStage.Default : CustomStage.Empty;
            blocks[i] = mark == 'x' || groups.Contains(mark) ? CustomStage.Always : CustomStage.Empty;
        }
        stage.wallCells = new string(walls);
        stage.blockCells = new string(blocks);
        stage.gimmicks = new string(drawing.pieces);

        var plan = new Plan { stage = stage, room = drawing.id, reward = drawing.Cell('R'), doors = drawing.Cells('D').ToArray() };
        int[] starts = { drawing.Cell('1'), drawing.Cell('2'), drawing.Cell('3'), drawing.Cell('4'), drawing.Cell('B'), -1 };
        stage.spawns = starts;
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

    static void SetBoss(CustomStage stage, System.Random dice, int seed, int world)
    {
        stage.boss = (int)StageBoss.Kind.Bomber;
        var balance = RogueContent.Balance;
        stage.bossLevel = Mathf.Clamp(RogueBalance.At(balance.bossLevel, world - 1), 0, 2);
        stage.bossLife = 1; // The real one is counted in points. See RogueFoeBody.
        // Three different rivals in one run.
        var bombers = new List<BomberCharacter>(BomberSkinResourceCatalog.GetAvailableCharacters());
        Shuffle(Dice(seed, 0, 55), bombers);
        stage.bossCharacter = (int)bombers[world % bombers.Count];
        stage.bossSkin = StageBoss.NextSkin(stage.bossCharacter, 1 + dice.Next(BomberSkinResourceCatalog.CossackPalettesPerForm), 1);
        var items = new int[StageBoss.Items.Length];
        items[0] = world;          // Bombs, fire and speed grow with the world.
        items[1] = 1 + world;
        items[2] = world;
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
