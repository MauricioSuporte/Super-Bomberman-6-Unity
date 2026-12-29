using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// A stage made in the editor. Everything is plain text, one symbol per cell in
// reading order, so a stage file stays small, readable and easy to share.
[Serializable]
public sealed class CustomStage
{
    public const int Width = 13, Height = 11, Cells = Width * Height, Version = 1;
    public const int MaxName = 16, MaxPalette = 60, MaxBlocks = 100;

    [Flags]
    public enum Effect
    {
        Rain = 1, Snow = 2, Heat = 4, Sandstorm = 8, Darkness = 16, Underwater = 32, Fish = 64,
        Night = 128, Thunder = 256, Wind = 512
    }

    [Flags]
    public enum Rule
    {
        FallingBombs = 1, Tractors = 2, Regrow = 4, WallJump = 8, Quake = 16, FireGrows = 32, Farewell = 64, ItemRain = 128
    }

    public int version = Version;
    public string id = "";
    public string name = "";
    public long modified;

    // Default tiles. Cells marked with a palette symbol override them one by one.
    public string ground = "1", wall = "1", block = "1", frame = "1";
    public string[] palette = Array.Empty<string>();
    public string groundCells = "", groundTurns = "";
    public string wallCells = "", wallTurns = "";
    public string blockCells = "";
    public string gimmicks = "";
    public int[] spawns = Array.Empty<int>();

    public int density = 70; // Percentage of the free cells that receive a random soft block.
    public int effects;
    public int rules;
    public bool customItems;
    public int[] items = Array.Empty<int>();

    // The number of a published stage while somebody else plays it. Never part of a shared code.
    public string community = "";

    // Only for the stages of an adventure. The Normal Game plays them one after the other.
    public string adventure = ""; // Id of the adventure. Empty for battle stages.
    public string[] foes = Array.Empty<string>(); // The kinds of enemies in this stage.
    public string enemies = "";
    public int portal = -1; // The cell that hides the exit, or -1 for a random block.
    public string song = "";
    public int boss; // See StageBoss.Kind.
    public int bossLevel = 1, bossLife = 3, bossMount;
    public int bossCharacter, bossSkin = 1;
    public int[] bossItems = Array.Empty<int>();

    // What the players carry when the stage begins. Adventures keep what they had when it is not set.
    public bool customStart;
    public int[] startItems = Array.Empty<int>(); // In the order of StageBoss.Items.
    public int startLife, startMount;

    public const int MaxEnemies = 24, BossStart = 4;
    public bool InAdventure => adventure.Length > 0;
    // Battles start six players. An adventure starts four, and the fifth flag belongs to its boss.
    public int Starts => !InAdventure ? 6 : boss != 0 ? BossStart + 1 : BossStart;

    public string Foe(int cell)
    {
        int slot = InAdventure && enemies.Length == Cells ? Slot(enemies[cell]) : -1;
        return slot >= 0 && slot < foes.Length ? foes[slot] : null;
    }

    public int EnemyCount
    {
        get
        {
            int count = 0;
            foreach (char symbol in enemies) if (symbol != Empty) count++;
            return count;
        }
    }

    // Puts an enemy on a cell, or takes it away when the kind is null.
    public void SetFoe(int cell, string kind)
    {
        char symbol = Empty;
        if (kind != null)
        {
            int slot = Array.IndexOf(foes, kind);
            if (slot < 0)
            {
                DropUnusedFoes();
                Array.Resize(ref foes, foes.Length + 1);
                foes[slot = foes.Length - 1] = kind;
            }
            symbol = Symbols[slot];
        }
        string before = enemies;
        enemies = Set(enemies, cell, symbol);
        if (enemies != before) DropUnusedFoes(); // One drawing, one text.
    }

    void DropUnusedFoes()
    {
        var used = new List<string>();
        var text = enemies.ToCharArray();
        for (int i = 0; i < text.Length; i++)
        {
            int slot = Slot(text[i]);
            if (slot < 0 || slot >= foes.Length) { text[i] = Empty; continue; }
            if (!used.Contains(foes[slot])) used.Add(foes[slot]);
            text[i] = Symbols[used.IndexOf(foes[slot])];
        }
        enemies = new string(text);
        foes = used.ToArray();
    }

    public const char Empty = '.', Default = '#', Clear = '+', Always = '#';
    const string Symbols = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    public static int Index(int x, int y) => y * Width + x;
    public static bool InBounds(int x, int y) => x is >= 0 and < Width && y is >= 0 and < Height;

    static readonly int AllEffects = All(typeof(Effect)), AllRules = All(typeof(Rule));

    static int All(Type options)
    {
        int all = 0;
        foreach (int option in Enum.GetValues(options)) all |= option;
        return all;
    }

    public static bool KnowsOptions(int effects, int rules) => (effects & ~AllEffects) == 0 && (rules & ~AllRules) == 0;
    public bool Has(Effect effect) => (effects & (int)effect) != 0;
    public bool Has(Rule rule) => (rules & (int)rule) != 0;

    public bool Dark => Has(Effect.Darkness) || Has(Effect.Night);

    public static int Slot(char symbol) => Symbols.IndexOf(symbol);

    // Returns the palette symbol of a tile, adding it when there is room.
    public char Symbol(string tile)
    {
        int slot = Array.IndexOf(palette, tile);
        if (slot < 0)
        {
            if (palette.Length >= MaxPalette) Compact();
            if (palette.Length >= MaxPalette) return Default;
            Array.Resize(ref palette, palette.Length + 1);
            slot = palette.Length - 1;
            palette[slot] = tile;
        }
        return Symbols[slot];
    }

    public string Tile(char symbol, string fallback)
    {
        int slot = Slot(symbol);
        return slot >= 0 && slot < palette.Length ? palette[slot] : fallback;
    }

    // The letter a tile already has in this stage, or Default when it is not painted anywhere.
    public char Letter(string tile)
    {
        int slot = Array.IndexOf(palette, tile);
        return slot < 0 ? Default : Symbols[slot];
    }

    public string GroundTile(int cell) => Tile(groundCells[cell], ground);
    public string WallTile(int cell) => Tile(wallCells[cell], wall);
    public string BlockTile(int cell) => Tile(blockCells[cell], block);

    public static string Set(string cells, int cell, char symbol)
    {
        if (cells[cell] == symbol) return cells;
        var text = cells.ToCharArray();
        text[cell] = symbol;
        return new string(text);
    }

    // Drops palette entries that no cell uses any more.
    public void Compact()
    {
        var used = new List<string>();
        string Remap(string cells)
        {
            var text = cells.ToCharArray();
            for (int i = 0; i < text.Length; i++)
            {
                int slot = Slot(text[i]);
                if (slot < 0) continue;
                if (slot >= palette.Length) { text[i] = Default; continue; }
                int next = used.IndexOf(palette[slot]);
                if (next < 0) { next = used.Count; used.Add(palette[slot]); }
                text[i] = Symbols[next];
            }
            return new string(text);
        }
        groundCells = Remap(groundCells);
        wallCells = Remap(wallCells);
        blockCells = Remap(blockCells);
        palette = used.ToArray();
    }

    // Repairs anything a hand-edited, truncated or received file could break.
    public CustomStage Normalize()
    {
        name = Clean(name, MaxName);
        id = Clean(id, 40);
        community = Clean(community, 12);
        ground = Clean(ground, 64, "1");
        wall = Clean(wall, 64, "1");
        block = Clean(block, 64, "1");
        frame = Clean(frame, 64, "1");
        palette ??= Array.Empty<string>();
        if (palette.Length > MaxPalette) Array.Resize(ref palette, MaxPalette);
        for (int i = 0; i < palette.Length; i++) palette[i] = Clean(palette[i], 64, "1");
        groundCells = Fit(groundCells, Empty, c => Slot(c) >= 0 && Slot(c) < palette.Length);
        wallCells = Fit(wallCells, Empty, c => c == Default || Slot(c) >= 0 && Slot(c) < palette.Length);
        blockCells = Fit(blockCells, Empty, c => c is Clear or Always || Slot(c) >= 0 && Slot(c) < palette.Length);
        gimmicks = Fit(gimmicks, Empty, c => StageGimmick.Find(c) != null);
        groundTurns = Fit(groundTurns, '0', c => c is >= '0' and <= '7');
        wallTurns = Fit(wallTurns, '0', c => c is >= '0' and <= '7');
        density = Mathf.Clamp(density, 0, 100);
        effects &= AllEffects;
        rules &= AllRules;
        items ??= Array.Empty<int>();
        if (customItems)
        {
            Array.Resize(ref items, GameManager.BattleModeHiddenDropEntries.Length);
            for (int i = 0; i < items.Length; i++) items[i] = Mathf.Clamp(items[i], 0, 99);
        }
        else items = Array.Empty<int>();

        startItems = StageStart.Fit(startItems, customStart);
        startLife = customStart ? Mathf.Clamp(startLife, 0, StageStart.MaxLife) : 0;
        startMount = customStart ? Mathf.Clamp(startMount, 0, StageBoss.Mounts.Length - 1) : 0;

        NormalizeAdventure();

        // Six different cells, always.
        var old = spawns ?? Array.Empty<int>();
        spawns = new int[6];
        for (int i = 0; i < 6; i++) spawns[i] = -1;
        for (int i = 0; i < 6; i++)
        {
            int cell = i < old.Length ? old[i] : -1;
            if (cell is < 0 or >= Cells || Array.IndexOf(spawns, cell) >= 0) cell = DefaultSpawns[i];
            for (int step = 0; Array.IndexOf(spawns, cell) >= 0 && step < Cells; step++) cell = (cell + 1) % Cells;
            spawns[i] = cell;
        }
        SettleSnowBalls();
        version = Version;
        return this;
    }

    // Snowballs always hang over the first row, on a block of the second one. Losing that block lets them go.
    // Stages of older versions had them anywhere: those go up in their column.
    public void SettleSnowBalls()
    {
        for (int cell = gimmicks.IndexOf(StageGimmick.SnowBall, Width); cell >= 0; cell = gimmicks.IndexOf(StageGimmick.SnowBall, Width))
            gimmicks = Set(Set(gimmicks, cell, Empty), cell % Width, StageGimmick.SnowBall);
        for (int x = 0; x < Width; x++)
        {
            if (gimmicks[x] != StageGimmick.SnowBall) continue;
            int below = Index(x, 1);
            if (Array.IndexOf(spawns, below, 0, Starts) >= 0) { gimmicks = Set(gimmicks, x, Empty); continue; }
            wallCells = Set(Set(wallCells, x, Empty), below, Empty);
            wallTurns = Set(Set(wallTurns, x, '0'), below, '0');
            if (gimmicks[below] is not (StageGimmick.BushOpen or StageGimmick.BushClosed)) gimmicks = Set(gimmicks, below, Empty);
            if (blockCells[below] is Empty or Clear) blockCells = Set(blockCells, below, Always);
            SetFoe(below, null);
        }
    }

    void NormalizeAdventure()
    {
        adventure = Clean(adventure, 40);
        song = Clean(song, 64);
        foes ??= Array.Empty<string>();
        for (int i = 0; i < foes.Length; i++) foes[i] = Clean(foes[i], 40, "?");
        enemies = Fit(enemies, Empty, c => InAdventure && Slot(c) >= 0 && Slot(c) < foes.Length);
        DropUnusedFoes();
        int count = 0;
        for (int i = 0; i < Cells; i++)
            if (enemies[i] != Empty && ++count > MaxEnemies) enemies = Set(enemies, i, Empty);
        if (!InAdventure) { boss = 0; portal = -1; }
        if (portal is < -1 or >= Cells) portal = -1;
        boss = Mathf.Clamp(boss, 0, StageBoss.Kinds - 1);
        bossLevel = Mathf.Clamp(bossLevel, 0, 2);
        bossLife = Mathf.Clamp(bossLife, 1, StageBoss.MaxLife);
        bossMount = Mathf.Clamp(bossMount, 0, StageBoss.Mounts.Length - 1);
        if (!StageBoss.Exists(bossCharacter)) bossCharacter = 0; // From a newer game.
        bossItems = StageBoss.FitItems(bossItems, boss != 0);
    }

    static readonly int[] DefaultSpawns = { 0, 12, 130, 142, 67, 75 };

    static string Fit(string cells, char fallback, Func<char, bool> valid)
    {
        cells ??= "";
        var text = new char[Cells];
        for (int i = 0; i < Cells; i++)
            text[i] = i < cells.Length && valid(cells[i]) ? cells[i] : fallback;
        return new string(text);
    }

    internal static string Clean(string value, int length, string fallback = "")
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var text = new StringBuilder(length);
        foreach (char c in value.Trim())
        {
            // Rich text brackets would format the menus that print these names.
            if (char.IsControl(c) || c is '<' or '>' or '\\') continue;
            text.Append(c);
            if (text.Length == length) break;
        }
        return text.Length == 0 ? fallback : text.ToString();
    }

    public static CustomStage Blank(string name)
    {
        var stage = new CustomStage { id = NewId(), name = name };
        stage.Normalize();
        // The classic pillar grid is the best canvas to start from.
        var walls = new char[Cells];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
            walls[Index(x, y)] = x % 2 == 1 && y % 2 == 1 ? Default : Empty;
        stage.wallCells = new string(walls);
        return stage;
    }

    public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 12);

    public CustomStage Copy() => FromJson(ToJson());

    public CustomStage DropUserTiles()
    {
        static string Known(string id) => id.StartsWith(StageTiles.UserPrefix, StringComparison.Ordinal) ? "1" : id;
        ground = Known(ground);
        wall = Known(wall);
        block = Known(block);
        for (int i = 0; i < palette.Length; i++) palette[i] = Known(palette[i]);
        Compact();
        return this;
    }
    public string ToJson(bool pretty = false) => JsonUtility.ToJson(this, pretty);

    // Files only grow: new fields are added, old ones keep their meaning. So a published stage of a newer
    // game opens too, without the pieces that this version does not know.
    public static CustomStage FromJson(string json, bool anyVersion = false) =>
        Raw(json) is { } stage && (anyVersion || stage.version <= Version) ? stage.Normalize() : null;

    static CustomStage Raw(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 32768) return null;
        try
        {
            var stage = JsonUtility.FromJson<CustomStage>(json);
            return stage == null || stage.version < 1 || string.IsNullOrEmpty(stage.wallCells) ? null : stage;
        }
        catch (ArgumentException) { return null; }
    }

    const string CodePrefix = "SB6-";

    // A short text a player can paste anywhere to share the stage.
    public string ToCode() => Pack(CodePrefix, ToJson());

    public static CustomStage FromCode(string code, bool anyVersion = false)
    {
        var stage = FromJson(Unpack(CodePrefix, code, 16384, 32768), anyVersion);
        if (stage == null) return null;
        stage.id = NewId();
        stage.community = "";
        return stage;
    }

    // Exactly what the code says, before anything is repaired.
    internal static CustomStage RawFromCode(string code) => Raw(Unpack(CodePrefix, code, 16384, 32768));

    public static string Pack(string prefix, string json)
    {
        using var output = new System.IO.MemoryStream();
        using (var zip = new System.IO.Compression.DeflateStream(output, System.IO.Compression.CompressionLevel.Optimal))
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            zip.Write(bytes, 0, bytes.Length);
        }
        return prefix + Convert.ToBase64String(output.ToArray());
    }

    // Null for anything that is not a code with this prefix.
    internal static string Unpack(string prefix, string code, int longestCode, int longestText)
    {
        code = code?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > longestCode || !code.StartsWith(prefix, StringComparison.Ordinal)) return null;
        try
        {
            using var input = new System.IO.MemoryStream(Convert.FromBase64String(code.Substring(prefix.Length)));
            using var zip = new System.IO.Compression.DeflateStream(input, System.IO.Compression.CompressionMode.Decompress);
            // Bounded on purpose. A crafted code must not expand without limit.
            var buffer = new byte[longestText];
            int length = 0, read;
            while (length < buffer.Length && (read = zip.Read(buffer, length, buffer.Length - length)) > 0) length += read;
            return Encoding.UTF8.GetString(buffer, 0, length);
        }
        catch (Exception error) when (error is FormatException or System.IO.IOException or System.IO.InvalidDataException)
        {
            return null;
        }
    }
}
