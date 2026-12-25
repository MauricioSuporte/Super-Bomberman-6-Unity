// Official arenas drawn with the pieces of the stage creator. They are plain
// stages, so the arena builder, the COMs and the online peers treat them the same.
public static class BuiltInArenas
{
    public const int Ice = 22, Electric = 23;

    // # wall, . random block, + always free, 1 to 6 starts. Anything else is the
    // symbol of a piece in StageGimmick. Corners of an igloo and poles of a shock stay as #.
    static readonly string[][] ice =
    {
        new[]
        {
            "1++.......++2",
            "+#.#.#.#.#.#+",
            "....c.c.c....",
            ".#.#+#.#.q.#.",
            "..++I++...5..",
            ".#.#+#.#+#.#.",
            "..6...++I++..",
            ".#.q.#.#+#.#.",
            "....c.c.c....",
            "+#.#.#.#.#.#+",
            "3++.......++4",
        },
        new[]
        {
            "..1.......2..",
            ".#.#.q.#.#.#.",
            ".............",
            ".#.#c#c#c#.#.",
            "....ccccc....",
            "5#.#c###c#.#6",
            "....ccccc....",
            ".#.#c#c#c#.#.",
            ".............",
            ".#.#.#.q.#.#.",
            "..3.......4..",
        },
        new[]
        {
            "......1......",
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
            "......c......",
            ".#.#.#c#.#.#.",
            "1.....c.....2",
            ".##q.#c#.q##.",
            "......c......",
            ".#.#5#c#6#.#.",
            "......c......",
            ".##q.#c#.q##.",
            "3.....c.....4",
            ".#.#.#c#.#.#.",
            "......c......",
        },
        new[]
        {
            "1.....+.....2",
            ".#.#.#+#.#.#.",
            "....++I++....",
            ".#.#.#+#.#.#.",
            "..ccccccccc..",
            "5#c#.q#q.#c#6",
            "..ccccccccc..",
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

    // Percentage of the free cells that receive a random block.
    static readonly int[] iceDensity = { 65, 70, 65, 70, 65 }, electricDensity = { 65, 65, 65, 55, 65 };

    static readonly CustomLayout[] layouts = new CustomLayout[2 * BattleArenaLayout.Count];

    public static bool Has(int stage) => stage is Ice or Electric;

    public static string[] Map(int stage, int variant) => (stage == Ice ? ice : electric)[variant];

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
        drawing.density = (stage == Ice ? iceDensity : electricDensity)[variant];
        if (stage == Ice)
            drawing.effects = (int)CustomStage.Effect.Snow;
        char[] walls = new char[CustomStage.Cells], blocks = new char[CustomStage.Cells], pieces = new char[CustomStage.Cells];
        var rows = Map(stage, variant);
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            char symbol = rows[i / CustomStage.Width][i % CustomStage.Width];
            walls[i] = blocks[i] = pieces[i] = CustomStage.Empty;
            if (symbol == '#') walls[i] = CustomStage.Default;
            else if (symbol == '+') blocks[i] = CustomStage.Clear;
            else if (symbol is >= '1' and <= '6') drawing.spawns[symbol - '1'] = i;
            else pieces[i] = symbol;
        }
        drawing.wallCells = new string(walls);
        drawing.blockCells = new string(blocks);
        drawing.gimmicks = new string(pieces);
        return drawing.Normalize();
    }
}
