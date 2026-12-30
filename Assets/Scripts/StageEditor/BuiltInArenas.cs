using System.Collections.Generic;
using UnityEngine;

// Official arenas drawn with the pieces of the stage creator. They are plain
// stages, so the arena builder, the COMs and the online peers treat them the same.
public static class BuiltInArenas
{
    public const int Ice = 22, Electric = 23, Castle = 24;

    // # wall, . random block, + always free, 1 to 6 starts. Anything else is the
    // symbol of a piece in StageGimmick. Corners of an igloo and poles of a shock stay as #.
    // The enemies of the castle are * and @.
    static readonly string[][] ice =
    {
        new[]
        {
            "1++.....o.++2",
            "+#.#.#.#.#.#+",
            "....z.z.z....",
            ".#.#+#.#.#.#.",
            "..++I++...5..",
            ".#.#+#.#+#.#.",
            "..6...++I++..",
            ".#.#.#.#+#.#.",
            "....z.z.z....",
            "+#.#.#.#.#.#+",
            "3++.......++4",
        },
        new[]
        {
            "..1.o...o.2..",
            ".#.#.q.#.#.#.",
            ".............",
            ".#.#z#z#z#.#.",
            "....zzzzz....",
            "5#.#z###z#.#6",
            "....zzzzz....",
            ".#.#z#z#z#.#.",
            ".............",
            ".#.#.#.q.#.#.",
            "..3.......4..",
        },
        new[]
        {
            "....o.1.o....",
            ".#+#.#.#.#+#.",
            ".+I+.....+I+.",
            ".#+#.#.#.#+#.",
            "3.......6...4",
            ".#.#.#q#.#.#.",
            "....5........",
            ".#+#.#.#.#+#.",
            ".+I+.....+I+.",
            ".#+#.#.#.#+#.",
            "......2......",
        },
        new[]
        {
            "....o.z.o....",
            ".#.#.#z#.#.#.",
            "1.....z.....2",
            ".##q.#z#.q##.",
            "......z......",
            ".#.#5#z#6#.#.",
            "......z......",
            ".##q.#z#.q##.",
            "3.....z.....4",
            ".#.#.#z#.#.#.",
            "......z......",
        },
        new[]
        {
            "1...o.+.o...2",
            ".#.#.#+#.#.#.",
            "....++I++....",
            ".#.#.#+#.#.#.",
            "..zzzzzzzzz..",
            "5#z#.q#q.#z#6",
            "..zzzzzzzzz..",
            ".#.#.#+#.#.#.",
            "....++I++....",
            ".#.#.#+#.#.#.",
            "3.....+.....4",
        },
    };

    // The original has only the current. Belts, rockets and explosives come with the variants.
    static readonly string[][] electric =
    {
        new[]
        {
            "1...........2",
            ".#.#.#.#.#.#.",
            "...y.....y...",
            ".#.#.#e#.#.#.",
            ".............",
            ".#5#e#.#e#6#.",
            ".............",
            ".#.#.#e#.#.#.",
            "...y.....y...",
            ".#.#.#.#.#.#.",
            "3...........4",
        },
        new[]
        {
            "..1.......2..",
            ".#.#.#.#.#.#.",
            "....>>>>v....",
            ".#.#^#e#v#.#.",
            "....^...v....",
            "5#e#^#X#v#e#6",
            "....^...v....",
            ".#.#^#e#v#.#.",
            "....^<<<<....",
            ".#.#.#.#.#.#.",
            "..3.......4..",
        },
        new[]
        {
            ".1....K....2.",
            ".#.#.#.#.#.#.",
            "..>>>>>>>>v..",
            ".#^#.###.#v#.",
            "..^...y...v..",
            "5#^#e###e#v#6",
            "..^...y...v..",
            ".#^#.###.#v#.",
            "..^<<<<<<<<..",
            ".#.#.#.#.#.#.",
            ".3....K....4.",
        },
        new[]
        {
            "......5......",
            ".#.#.#.#.#.#.",
            "1...X...X...2",
            ".#.#.#K#.#.#.",
            "..X..X....X..",
            ".#.#K#e#K#.#.",
            "..X....X..X..",
            ".#.#.#K#.#.#.",
            "3...X...X...4",
            ".#.#.#.#.#.#.",
            "......6......",
        },
        new[]
        {
            "....1...2....",
            ".#.#.#.#.#.#.",
            ".....y.y.....",
            ".#e#.#.#.#e#.",
            ".>>>..X..<<<.",
            "5#.#K###K#.#6",
            ".<<<..X..>>>.",
            ".#e#.#.#.#e#.",
            ".....y.y.....",
            ".#.#.#.#.#.#.",
            "....3...4....",
        },
    };

    // The balloons float over the hall of the castle. Each variant has other guests.
    static readonly string[][] castle =
    {
        new[]
        {
            "1...........2",
            ".#.#.#.#.#.#.",
            "...+*+.+*+...",
            ".#.#+#.#+#.#.",
            ".............",
            "5#.L.#.#.L.#6",
            ".............",
            ".#.#+#.#+#.#.",
            "...+*+.+*+...",
            ".#.#.#.#.#.#.",
            "3...........4",
        },
        new[]
        {
            "..1.......2..",
            ".#.#.#.#.#.#.",
            "......+......",
            ".#L#.#+#.#L#.",
            ".....+*+.....",
            "5#.M.###.M.#6",
            ".....+@+.....",
            ".#L#.#+#.#L#.",
            "......+......",
            ".#.#.#.#.#.#.",
            "..3.......4..",
        },
        new[]
        {
            "....5.L......",
            ".#.#.#.#.#.#.",
            "1.B..+*+..E.2",
            ".#.L.#+#.L.#.",
            "..+.......+..",
            ".#*#.#L#.#*#.",
            "..+.......+..",
            ".#.L.#+#.L.#.",
            "3.E..+*+..B.4",
            ".#.#.#.#.#.#.",
            "......L.6....",
        },
        new[]
        {
            "......1......",
            ".#L#.#.#.#L#.",
            "..+*+...+*+..",
            ".#+#.#X#.#+#.",
            "3...........4",
            ".#X#.#L#.#X#.",
            "5...........6",
            ".#+#.#X#.#+#.",
            "..+@+...+@+..",
            ".#L#.#.#.#L#.",
            "......2......",
        },
        new[]
        {
            "......3.....5",
            ".#.#.#.#.#.#.",
            "s..+*+.+@+..s",
            ".#.#+#L#+#.#.",
            "1.....K......",
            ".#L#.#s#.#L#.",
            "......K.....2",
            ".#.#+#L#+#.#.",
            "s..+%+.+&+..s",
            ".#.#.#.#.#.#.",
            "6.....4......",
        },
    };

    // Who hides behind each symbol of the castle. Big balloons break into small ones.
    const string Guests = "*@%&";
    static readonly string[][] guests =
    {
        new[] { "MiniBaloon" },
        new[] { "BigBaloon", "BigBaloon" },
        new[] { "Bakebake" },
        new[] { "Knight", "Dogman" },
        new[] { "MiniBaloon", "Bat", "Checker93", "Dogman" },
    };

    // Percentage of the free cells that receive a random block.
    static readonly int[] iceDensity = { 65, 70, 65, 70, 65 }, electricDensity = { 65, 65, 65, 55, 65 }, castleDensity = { 65, 65, 60, 65, 65 };

    static readonly CustomLayout[] layouts = new CustomLayout[(Castle - Ice + 1) * BattleArenaLayout.Count];

    public static bool Has(int stage) => stage is >= Ice and <= Castle;

    public static string[] Map(int stage, int variant) => (stage == Ice ? ice : stage == Electric ? electric : castle)[variant];

    public static bool IsFoe(char symbol) => Guests.IndexOf(symbol) >= 0;

    // The enemies of an arena and the cells where they wait.
    public static List<(Vector2Int cell, string kind)> Foes(int stage, int variant)
    {
        var list = new List<(Vector2Int, string)>();
        if (stage != Castle) return list;
        if (variant is < 0 or >= BattleArenaLayout.Count) variant = 0;
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
            if (IsFoe(castle[variant][y][x])) list.Add((new Vector2Int(x, y), guests[variant][Guests.IndexOf(castle[variant][y][x])]));
        return list;
    }

    // Shared and read only. Copy the stage before changing it.
    public static CustomLayout Layout(int stage, int variant)
    {
        if (variant is < 0 or >= BattleArenaLayout.Count) variant = 0;
        return layouts[(stage - Ice) * BattleArenaLayout.Count + variant] ??= new CustomLayout(Draw(stage, variant));
    }

    static CustomStage Draw(int stage, int variant)
    {
        var drawing = CustomStage.Blank("");
        drawing.id = $"arena-{stage}-{variant}";
        drawing.ground = drawing.wall = drawing.block = drawing.frame = stage.ToString();
        drawing.density = (stage == Ice ? iceDensity : stage == Electric ? electricDensity : castleDensity)[variant];
        if (stage == Ice)
            drawing.effects = (int)CustomStage.Effect.Snow;
        char[] walls = new char[CustomStage.Cells], blocks = new char[CustomStage.Cells], pieces = new char[CustomStage.Cells];
        var rows = Map(stage, variant);
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            char symbol = rows[i / CustomStage.Width][i % CustomStage.Width];
            walls[i] = blocks[i] = pieces[i] = CustomStage.Empty;
            if (symbol == '#') walls[i] = CustomStage.Default;
            else if (symbol == '+' || IsFoe(symbol)) blocks[i] = CustomStage.Clear;
            else if (symbol is >= '1' and <= '6') drawing.spawns[symbol - '1'] = i;
            else pieces[i] = symbol;
        }
        drawing.wallCells = new string(walls);
        drawing.blockCells = new string(blocks);
        drawing.gimmicks = new string(pieces);
        return drawing.Normalize();
    }
}
