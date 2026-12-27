using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// Finds the art behind a tile name. "5" is the look of battle stage 5, "3-5" of
// campaign stage 3-5, and "@name" a picture from the player's own folder.
public static class StageTiles
{
    public const string UserPrefix = "@";

    // Palette order. Battle stages first, in the order players already know.
    public static readonly string[] Themes =
    {
        "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "17", "18", "19", "20", "21", "22", "23", "24",
        "1-2", "1-3", "1-5", "2-7", "3-6"
    };

    static readonly string[] noGround = { "3-6" }; // Arena 23 shares its floor and blocks.
    static readonly string[] noWall = { "15" }; // Its pillars let fire through. The palette offers them as a gimmick.
    static readonly string[] noBlock = { "10", "11", "2-7", "3-6" };

    public static bool IsKnown(string id) => Known(id) || id == "3-5" || IsUser(id);
    static bool Known(string id) => Array.IndexOf(Themes, id) >= 0;
    public static bool HasGround(string id) => Known(id) && Array.IndexOf(noGround, id) < 0;
    public static bool HasWall(string id) => Known(id) && Array.IndexOf(noWall, id) < 0;
    public static bool HasBlock(string id) => Known(id) && Array.IndexOf(noBlock, id) < 0;
    public static bool HasFrame(string id) => Known(id) && id.IndexOf('-') < 0;

    static readonly Dictionary<string, StageTheme> themes = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => themes.Clear();

    public static StageTheme Theme(string id)
    {
        if (id == "3-5") id = "22"; // The look of stage 3-5 became an arena.
        if (!Known(id)) id = "1";
        if (themes.TryGetValue(id, out var theme) && theme) return theme;
        return themes[id] = Resources.Load<StageTheme>("StageEditor/Themes/Theme " + id);
    }

    public static StageFrame Frame(string id)
    {
        if (!HasFrame(id)) id = "1";
        return Resources.Load<StageFrame>("StageEditor/Frames/Frame " + id);
    }

    public static TileBase Ground(string id) => User(StageUserTiles.Kind.Ground, id)?.Tile ?? Or(Theme(id)?.ground, Theme("1")?.ground);
    public static TileBase Wall(string id) => User(StageUserTiles.Kind.Walls, id)?.Tile ?? Or(Theme(id)?.wall, Theme("1")?.wall);
    // Some walls come in pairs. They alternate over the pillars like a chessboard.
    static bool Odd(int x, int y) => (x + y) / 2 % 2 == 1;

    public static TileBase Wall(CustomStage stage, int x, int y)
    {
        string id = stage.WallTile(CustomStage.Index(x, y));
        return Odd(x, y) && !IsUser(id) && Theme(id)?.otherWall is { } other && other ? other : Wall(id);
    }

    public static TileBase Ground(CustomLayout layout, int x, int y)
    {
        var stage = layout.Stage;
        string id = stage.GroundTile(CustomStage.Index(x, y));
        int above = CustomStage.Index(x, y - 1);
        if (y > 0 && !IsUser(id) && stage.wallCells[above] != CustomStage.Empty && stage.WallTile(above) == id && stage.wallTurns[above] == '0' &&
            !layout.HasFootprint(x, y - 1) && !layout.IsWall(x, y) && Theme(id) is { } theme && theme.wallFoot)
            return Odd(x, y - 1) ? theme.otherWallFoot : theme.wallFoot;
        return Ground(id);
    }

    static bool IsUser(string id) => id.StartsWith(UserPrefix, StringComparison.Ordinal);

    public static TileBase Block(string id) => User(StageUserTiles.Kind.Blocks, id)?.Tile ?? Or(Theme(id)?.block, Theme("1")?.block);

    public static Destructible BreakEffect(string id)
    {
        var original = Theme("1")?.breakEffect;
        if (User(StageUserTiles.Kind.Blocks, id) is { } own) return own.BreakEffect(original);
        var effect = Theme(id)?.breakEffect;
        return effect ? effect : original;
    }

    static TileBase Or(TileBase tile, TileBase fallback) => tile ? tile : fallback;

    static StageUserTiles.Entry User(StageUserTiles.Kind kind, string id) =>
        id != null && id.StartsWith(UserPrefix, StringComparison.Ordinal) ? StageUserTiles.Find(kind, id.Substring(1)) : null;
}
