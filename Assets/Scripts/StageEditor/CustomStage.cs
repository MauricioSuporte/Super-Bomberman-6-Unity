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
        version = Version;
        return this;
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

    static string Clean(string value, int length, string fallback = "")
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

    public static CustomStage FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 32768) return null;
        try
        {
            var stage = JsonUtility.FromJson<CustomStage>(json);
            return stage == null || stage.version is < 1 or > Version || string.IsNullOrEmpty(stage.wallCells)
                ? null : stage.Normalize();
        }
        catch (ArgumentException) { return null; }
    }

    const string CodePrefix = "SB6-";

    // A short text a player can paste anywhere to share the stage.
    public string ToCode()
    {
        using var output = new System.IO.MemoryStream();
        using (var zip = new System.IO.Compression.DeflateStream(output, System.IO.Compression.CompressionLevel.Optimal))
        {
            var bytes = Encoding.UTF8.GetBytes(ToJson());
            zip.Write(bytes, 0, bytes.Length);
        }
        return CodePrefix + Convert.ToBase64String(output.ToArray());
    }

    public static CustomStage FromCode(string code)
    {
        code = code?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 16384 || !code.StartsWith(CodePrefix, StringComparison.Ordinal)) return null;
        try
        {
            using var input = new System.IO.MemoryStream(Convert.FromBase64String(code.Substring(CodePrefix.Length)));
            using var zip = new System.IO.Compression.DeflateStream(input, System.IO.Compression.CompressionMode.Decompress);
            // Bounded on purpose. A crafted code must not expand without limit.
            var buffer = new byte[32768];
            int length = 0, read;
            while (length < buffer.Length && (read = zip.Read(buffer, length, buffer.Length - length)) > 0) length += read;
            var stage = FromJson(Encoding.UTF8.GetString(buffer, 0, length));
            if (stage != null) stage.id = NewId();
            return stage;
        }
        catch (Exception error) when (error is FormatException or System.IO.IOException or System.IO.InvalidDataException)
        {
            return null;
        }
    }
}
