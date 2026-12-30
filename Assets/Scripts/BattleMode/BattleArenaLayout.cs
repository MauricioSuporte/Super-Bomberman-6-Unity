using System.Collections.Generic;
using UnityEngine;

// Coordinates are relative to the top-left playable tile, excluding the border.
public static class BattleArenaLayout
{
    public const int Count = 5;
    public const int AllItems = 4;
    internal static readonly Vector3Int Origin = new(-7, 4, 0);

    // This arena plays the stages made in the editor. Their masks come from the
    // stage file instead of the tables below.
    public const int CustomStage = 0;
    public const int None = -1;                    // A scene that is no battle arena.
    public const int Last = BuiltInArenas.Castle; // The highest official number.
    internal const int Custom = 100;

    // Arenas described by a CustomStage: the last official ones and those made by the player.
    internal static bool Drawn(int stage) => stage == CustomStage || BuiltInArenas.Has(stage);

    // One mask per variant, written as rows of 13 symbols.
    internal sealed class Zone : System.Collections.IEnumerable
    {
        readonly List<string[]> variants = new();
        readonly int stage;
        internal Zone(int stage) => this.stage = stage;
        public void Add(string[] rows) => variants.Add(rows);
        internal string[] this[int variant] => variant == Custom ? CustomArena.Layout.Rows(stage) : variants[variant];
        internal int Length => variants.Count;
        public System.Collections.IEnumerator GetEnumerator() => variants.GetEnumerator();
    }

    // Does this arena run the behaviour first seen in the given battle stage?
    internal static bool Has(string scene, int mechanic)
    {
        int stage = Stage(scene);
        return Drawn(stage) ? CustomArena.Layout.Uses(mechanic)
            : ArenaMechanic(stage, stage is 10 or 11 ? Current(scene) : 0) == mechanic;
    }

    // > ^ < v water cycle flow between two pillars that become wheels, G geyser,
    // C center of a 3x3 coral block. Devices sit on lanes that stay walkable around them.
    internal const string ReefFlows = "^>v<";
    internal static readonly Zone ReefField = new(20)
    {
        new[]
        {
            "1++...5++.++2",
            ".#+#.#.#+#+#.",
            "..+>+.....+..",
            ".#.#.#.#.#v#.",
            "....+...+.+..",
            ".#.#G#.#G#.#.",
            "..+.+...+....",
            ".#^#.#.#.#.#.",
            "..+.....+<+..",
            ".#+#+#.#.#+#.",
            "3++.++6...++4",
        },
        new[]
        {
            "++1.......2++",
            "+#.#.#.#.#.#+",
            ".+G+.....+G+.",
            ".#.#.#+#.#.#.",
            "++..+<+>+....",
            "5#.#v#^#v#.#6",
            "....+>+<+..++",
            ".#.#+#.#+#.#.",
            ".+G+.....+G+.",
            "+#.#.#.#.#.#+",
            "++3.......4++",
        },
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            ".+G+.+G+.+G+.",
            ".#.#.#.#.#.#.",
            "........+<+..",
            ".#.#.#.#.#.#.",
            ".+G+.+G+.+G+.",
            ".#.#.#.#.#.#.",
            "3.+>+.......4",
            "+#.#.#+#.#+#+",
            "++..5++.6++++",
        },
        new[]
        {
            "..1....+G+..6",
            ".#+#.#.#.#.#+",
            "+>++..+....++",
            ".#.#.#^#.#.#.",
            "3++..++...+<+",
            ".#+#.#5#.#+#.",
            "+>+...+...++4",
            ".#.#.#v#.#.#.",
            "......+..++<+",
            ".#.#.#.#.#+#.",
            "...+G+....2..",
        },
        new[]
        {
            "1....++....+G",
            "+#.#.#5#.#.#+",
            "++###...+>+.4",
            ".##C##.#.#.#+",
            "..###.+....++",
            ".#.#.#^#.#.#.",
            "++....+.###..",
            "+#.#.#.##C##.",
            "3.+<+...###++",
            "+#.#.#6#.#.#+",
            "G+....++....2",
        },
    };

    internal static Vector2Int ReefStep(char flow) => flow switch
    {
        '^' => Vector2Int.up,
        '>' => Vector2Int.right,
        'v' => Vector2Int.down,
        '<' => Vector2Int.left,
        _ => Vector2Int.zero
    };

    // W center of a 3x3 pyramid. Its worm bites two cells away in each direction.
    // > ^ < v quicksand, + also marks the bites and the way out of the sand.
    internal static readonly Zone PyramidField = new(21)
    {
        new[]
        {
            "1++..+..+..++",
            ".#+#.#+#.#+#2",
            "+...+.+.+...+",
            ".#.#.###.#.#.",
            "5++.+#W#+.++6",
            "+#+#.###.#+#+",
            "+.....+.....+",
            ".#.#.#.#.#.#.",
            "......+......",
            "+#+#.#.#.#+#+",
            "3++..+.+..++4",
        },
        new[]
        {
            "++1.......2++",
            "+#+#+#+#+#+#+",
            "..+.>>>>v.+..",
            ".#.#^###v#.#.",
            "5+++^#W#v+++6",
            "+#+#^###v#+#+",
            "..+.^<<<<.+..",
            ".#.#+#+#+#.#.",
            ".............",
            "+#+#.#.#.#+#+",
            "++3.......4++",
        },
        new[]
        {
            "1++...+.6++.+",
            "+#+#.#v#.#+#+",
            "..+...v<<<<+2",
            ".###.#v#.#+#+",
            "+#W#+.v...+++",
            ".###.#v#.###.",
            "..+...v.+#W#+",
            "+#+#.#v#.###.",
            "3+>>>>v...+..",
            "+#+#.#v#+#+#+",
            "++....+5++++4",
        },
        new[]
        {
            "1++..++..+++2",
            "+#+#.###.#+#+",
            "+...+#W#+...+",
            ".#.#.###.#.#.",
            ">>>>>>>>>>>>v",
            "^#.#.#.#.#.#v",
            "^<<<<<<<<<<<<",
            ".#.#.###.#.#.",
            "+...+#W#+...+",
            "+#+#.###.#+#+",
            "3+++5+++6+++4",
        },
        new[]
        {
            "1++...+...++2",
            "+#+#.#v#.#+#+",
            "..+.+.v.+.+..",
            ".#.#.#v#.#.#.",
            "5++...v...++6",
            "+#+#.#v#.#+#+",
            "+>>>>>+<<<<<+",
            ".#.#.###.#.#.",
            "3...+#W#+...4",
            "+#+#.###.#+#+",
            "++...+++...++",
        },
    };

    internal static char PyramidFlow(int variant, int x, int y)
    {
        if (x is < 0 or > 12 || y is < 0 or > 10) return '.';
        char symbol = PyramidField[variant][y][x];
        return ReefFlows.IndexOf(symbol) >= 0 ? symbol : '.';
    }

    internal static bool IsPyramid(int variant, int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
            if (x + dx is >= 0 and < 13 && y + dy is >= 0 and < 11 && PyramidField[variant][y + dy][x + dx] == 'W')
                return true;
        return false;
    }

    internal static bool IsCoral(int variant, int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
            if (x + dx is >= 0 and < 13 && y + dy is >= 0 and < 11 && ReefField[variant][y + dy][x + dx] == 'C')
                return true;
        return false;
    }

    internal static char ReefDevice(int variant, int x, int y)
    {
        if (x is < 0 or > 12 || y is < 0 or > 10) return '.';
        char symbol = ReefField[variant][y][x];
        return symbol == 'G' || ReefFlows.IndexOf(symbol) >= 0 ? symbol : '.';
    }

    // Bomb Zone alternatives. 1-6 are spawn slots before player shuffling.
    // # pillar, + guaranteed opening or escape route, . eligible for soft blocks.
    static readonly Zone BombZone = new(2)
    {
        // Turbine
        new[]
        {
            "..++1+.......",
            ".#+#+#.#.#+#+",
            ".....#.#..++2",
            ".###+#.#####+",
            "...+5#..++...",
            ".#.#+#+#+#.#.",
            "...++..#6+...",
            "+#####.#+###.",
            "3++..#.#.....",
            "+#+#.#.#+#+#.",
            ".......+4++..",
        },
        // Bunkers
        new[]
        {
            ".++.......++.",
            ".#+###.###+#.",
            ".+1#.....#2+.",
            ".#+###.###+#.",
            "++....+.....+",
            "5#.###+###.#6",
            "+.....+....++",
            ".#+###.###+#.",
            ".+3#.....#4+.",
            ".#+###.###+#.",
            ".++.......++.",
        },
        // Twin Runways
        new[]
        {
            ".............",
            ".#.#.#.#.#.#.",
            "+++1+++++2+..",
            "+#+###.###+#.",
            "5+...#.#.....",
            "+#.#.#.#.#.#+",
            ".....#.#...+6",
            ".#+###.###+#+",
            "..+3+++++4+++",
            ".#.#.#.#.#.#.",
            ".............",
        },
        // Bullseye
        new[]
        {
            "..1+.....+2..",
            ".#+#.#.#.#+#.",
            ".++..###..++.",
            ".#+#+#.#.#.#.",
            ".+5++++++....",
            ".#.###+###.#.",
            "....++++++6+.",
            ".#.#.#.#+#+#.",
            ".++..###..++.",
            ".#+#.#.#.#+#.",
            "..3+.....+4..",
        },
    };

    // A/B = top/bottom, C/D = left/right, E-H = corners clockwise from top left.
    // Order matches powderGroundTiles in BattleMode_3. Custom stages add I-L for
    // junctions closed on the top, right, bottom or left, and M for a crossing.
    static readonly Zone PowderZone = new(3)
    {
        // Original
        new[]
        {
            "1++.......++2",
            "+#+#.#.#.#+#+",
            "..EAAAAAAAF..",
            ".#C#.#.#+#D#.",
            "..C...++6+D..",
            ".#C#+#+#+#D#.",
            "..C+5++...D..",
            ".#C#+#.#.#D#.",
            "..HBBBBBBBG..",
            "+#+#.#.#.#+#+",
            "3++.......++4",
        },
        // Cross
        new[]
        {
            "..1++...++2..",
            ".#.#+#.#+#.#.",
            "....EAAAF....",
            ".#.#C#5#D#.#.",
            "EAAAG.++HAAAF",
            "C#.#.#.#.#.#D",
            "HBBBF++.EBBBG",
            ".#.#C#6#D#.#.",
            "....HBBBG....",
            ".#.#+#.#+#.#.",
            "..3++...++4..",
        },
        // Hourglass
        new[]
        {
            "..1++...++2..",
            ".#.#+#.#+#.#.",
            "..EAAAAAAAF..",
            ".#C#.#.#.#D#.",
            "++HBF...EBG++",
            "5#.#C#.#D#.#6",
            "..EAG...HAF..",
            ".#C#.#.#.#D#.",
            "..HBBBBBBBG..",
            ".#.#+#.#+#.#.",
            "..3++...++4..",
        },
        // Switchback
        new[]
        {
            "........++2..",
            ".#.#.#.#+#.#.",
            "1.EAAAF.6++..",
            "+#C#.#D#.#+#.",
            "++C...HAAAF..",
            ".#C#.#.#.#D#.",
            "..HBBBF...D++",
            ".#+#.#C#.#D#+",
            "..++5.HBBBG.4",
            ".#.#+#.#.#.#.",
            "..3++........",
        },
        // Castle
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "......EAF....",
            ".#.#.#C#D#.#.",
            "++EAF.C.HAF++",
            "5#C#D#C#.#D#6",
            "..C.HAG...D..",
            ".#C#.#.#.#D#.",
            "..HBBBBBBBG..",
            ".#.#+#.#+#.#.",
            "..3++...++4..",
        },
    };

    internal static int PowderTile(int variant, int x, int y)
    {
        char tile = PowderZone[variant][y][x];
        return tile is >= 'A' and <= 'M' ? tile - 'A' : -1;
    }

    // S is a spring. Adjacent + cells leave room to land even on a full board.
    static readonly Zone SpringZone = new(4)
    {
        // Original
        new[]
        {
            "1++.+S+.S+++2",
            ".#+#.#.#+#+#.",
            "+.+S+........",
            "S#.#.#.#.#.#.",
            "+...S+++6...+",
            ".#.#+#+#.#.#S",
            "....5++.+S+S+",
            ".#.#.#.#.#.#.",
            "S+......S+...",
            "+#+#.#.#+#+#.",
            "3++..+S+..++4",
        },
        // Diamond
        new[]
        {
            "......S+.....",
            ".#.#.#+#.#.#.",
            "1++.S+#.S+++2",
            ".#+#+#.#+#+#.",
            "..S+5++...S+.",
            ".#.###+###.#.",
            "..S+..++6.S+.",
            ".#+#.#.#.#+#.",
            "3++.S+#.S+++4",
            ".#.#+#.#+#.#.",
            ".....+S+.....",
        },
        // Twin rings
        new[]
        {
            "..1++...++2..",
            ".#.#+###+#.#.",
            "..S+......S+.",
            ".#+#.#5#.#+#.",
            "S+..S+++S+.+S",
            "+###+#.#.###+",
            "S+..S++.S+.+S",
            "+#.#.#6#+#.#+",
            "..S+......S+.",
            ".#+#+###+#+#.",
            "..3++...++4..",
        },
        // Slalom
        new[]
        {
            "....1+++2....",
            ".#.#.#+#.#.#.",
            "S+#.S+#.S+#+S",
            "+#.#+#.#+#.#+",
            "+++...+...+++",
            "5#S#.#S#.#S#6",
            "..+...+...+..",
            ".#.#.#.#.#.#.",
            "S+#.S+#.S+#+S",
            "+#.#+#+#+#.#+",
            "....3+++4....",
        },
        // Constellation
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "..S+#.5++.S+.",
            ".#.#.#.#+#.#.",
            "....S++.S+...",
            ".###+#S#.###.",
            "....S.+.S+...",
            ".#.#+#.#+#.#.",
            "..S+++6.#.S+.",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
    };

    internal static bool IsSpring(int variant, int x, int y) => SpringZone[variant][y][x] == 'S';

    // Arrows point to the next belt cell at round start. R reverses, F toggles speed.
    static readonly Zone ConveyorZone = new(5)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "..>>>>>>>>v..",
            ".#^#.#.#.#v#.",
            "..^.++R.6.v..",
            ".#^#+#.#+#v#.",
            "..^.5.F++.v..",
            ".#^#.#.#.#v#.",
            "..^<<<<<<<<..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Twin engines
        new[]
        {
            "..1++...++2..",
            ".#.#+#.#+#.#.",
            "..>>v.R.>>v..",
            ".#^#v#.#^#v#.",
            "++^.v...^.v++",
            "5#^#v#.#^#v#6",
            "..^.v...^.v..",
            ".#^#v#.#^#v#.",
            "..^<<.F.^<<..",
            ".#.#+#.#+#.#.",
            "..3++...++4..",
        },
        // Chicane
        new[]
        {
            "..........++2",
            ".#.#.#.#.#+#.",
            "1.>>>>>>v.R..",
            "+#^#.#.#v#.#.",
            "++^.5++.>>v..",
            ".#^#.#+#.#v#.",
            "..^<<.++6.v++",
            ".#.#^#.#.#v#+",
            "..F.^<<<<<<.4",
            ".#+#.#.#.#.#.",
            "3++..........",
        },
        // Express
        new[]
        {
            "1++...R...++2",
            ".#+#.#.#.#+#.",
            "..>>>>>>>>v..",
            ".#^#.#.#.#v#.",
            "5.^<<<<<<<<++",
            "+#.#.#.#.#.#+",
            "++v<<<<<<<<.6",
            ".#v#.#.#.#^#.",
            "..>>>>>>>>^..",
            ".#+#.#.#.#+#.",
            "3++...F...++4",
        },
        // Windmill
        new[]
        {
            "1++.>>v...++2",
            ".#+#^#v#.#+#.",
            "++5.^.v.R....",
            "+#.#^#v#.#.#.",
            "..>>^.>>>>v..",
            ".#^#.#.#.#v#.",
            "..^<<<<.v<<..",
            ".#.#.#^#v#.#+",
            "....F.^.v.6++",
            ".#+#.#^#v#+#.",
            "3++...^<<.++4",
        },
    };

    internal static char ConveyorCell(int variant, int x, int y) => ConveyorZone[variant][y][x];

    internal static Vector3Int ConveyorStep(char tile) => tile switch
    {
        '>' => Vector3Int.right,
        'v' => Vector3Int.down,
        '<' => Vector3Int.left,
        '^' => Vector3Int.up,
        _ => Vector3Int.zero
    };

    // > v < ^ redirect a kick. R D L U turn clockwise when struck by a blast.
    static readonly Zone ArrowZone = new(6)
    {
        // Original
        new[]
        {
            "1++...v...++2",
            "+#+#.#+#.#+#.",
            "..>+......v..",
            ".#.#.#.#.#+#.",
            "..++D..+L++..",
            ".#5#+#.#+#6#.",
            "....R+..U....",
            ".#+#.#.#.#.#.",
            "..^......+<..",
            ".#+#.#+#.#+#+",
            "3++...^...++4",
        },
        // Pinball
        new[]
        {
            "++1.v...++2..",
            "+#.#+###+#.#.",
            "..R+....v.D..",
            ".#.#.#.#+#+#.",
            ">+...+L...++6",
            ".#+###.###+#.",
            "5++...R+...+<",
            ".#+#+#.#.#.#.",
            "..U.^....+L..",
            ".#.#+###+#.#+",
            "..3++...^.4++",
        },
        // Crossfire
        new[]
        {
            "1++...v...++2",
            ".#+###+###+#.",
            ">+....D....+<",
            ".#.#.#+#.#.#.",
            "..R+5++...v..",
            ".#+#.#+#.#+#.",
            "..^...++6+L..",
            ".#.#.#+#.#.#.",
            ">+....U....+<",
            ".#+###+###+#.",
            "3++...^...++4",
        },
        // Mirrors
        new[]
        {
            "...........++",
            ".#.#.#.#.#.#+",
            "1.>+D.#.D+<.2",
            "+#.#+#.#+#.#.",
            "++..++L++..+<",
            ".#.#5#.#6#.#.",
            ">+....R+...++",
            ".#+#.#.#.#+#+",
            "3.U+<.#.>+U.4",
            "+#.#.#.#.#.#.",
            "++...........",
        },
        // Roulette
        new[]
        {
            "..1++.v.++2..",
            ".#.#+#+#+#.#.",
            "#...R+..D...#",
            ".#+#.#5#+#.#.",
            ">+U.>+++.+L..",
            ".#.#.#.#.#.#.",
            "..R+.+++<.D+<",
            ".#.#+#6#.#+#.",
            "#...U..+L...#",
            ".#.#+#+#+#.#.",
            "..3++.^.++4..",
        },
    };

    internal static char ArrowCell(int variant, int x, int y, int stage = 6)
    {
        if (stage is 10 or 11) return PowerZone[variant][y][x];
        char cell = ArrowZone[variant][y][x];
        // The four corner players in Original stand on fixed arrows.
        if (variant == 0 && cell is >= '1' and <= '4') return "v<>^"[cell - '1'];
        return cell;
    }

    internal static bool TurnsOnBlast(char cell) => cell is 'R' or 'D' or 'L' or 'U';

    internal static char ArrowHeading(char cell) => cell switch
    {
        'R' => '>',
        'D' => 'v',
        'L' => '<',
        'U' => '^',
        _ => cell
    };

    // Each color forms a pair or a clockwise rectangle. + includes clear exits and bomb landings.
    static readonly Zone PortalZone = new(7)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "..B+.+....B+.",
            ".#.#.#.#.#.#.",
            "..++.....++..",
            ".#5#.#.#.#6#.",
            ".............",
            ".#.#.#.#.#.#.",
            "..B+...+..B+.",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Junction
        new[]
        {
            "..1++...++2..",
            ".#.#+###+#.#.",
            "....R+..G+...",
            ".#.#.###.#.#.",
            "..B+.+.+..B+.",
            ".#+#+#.#+#+#.",
            "5++.......++6",
            ".#.#.###.#.#.",
            "....R+..G+...",
            ".#.#+###+#.#.",
            "..3++...++4..",
        },
        // Sidelines
        new[]
        {
            ".............",
            ".###.#.#.#.#.",
            "1++.B+#+B+++2",
            ".#+#+#.#.#+#.",
            "R+++.....+++R",
            "+#5#+#.#+#6#+",
            "G+.+.....+..G",
            ".#+#.#.#.#+#+",
            "3++.B+#.B+++4",
            ".#.#+#.#+###.",
            ".............",
        },
        // Orbit
        new[]
        {
            "1.R+.+....R+2",
            "+#+#.#.#.#+#+",
            "++..G+#+G+.++",
            ".#.#+#.#.#+#.",
            "..#.5++...#..",
            ".#.#+#+#+#.#.",
            "..B+.+++6.B+.",
            ".#+#.#.#.#+#.",
            "++..G+#.G+.++",
            "+#.#+#.#+#.#+",
            "3+R+...+.+R+4",
        },
        // Prism
        new[]
        {
            "..R+1+++2.R+.",
            ".#+#.#+#.#+#.",
            "B+.+G+.+G+.+B",
            "+#.#.#5#.#+#+",
            "..#...++..#..",
            "+#.#+#.#+#.#+",
            "....#++.#....",
            ".#+#.#6#.#.#.",
            "B+..G+..G+.+B",
            "+#.#+#+#+#.#+",
            ".+R+3+++4+R+.",
        },
    };

    internal static char PortalColor(int variant, int x, int y, int stage = 7)
    {
        char tile = (stage is 10 or 11 ? PowerZone : PortalZone)[variant][y][x];
        return tile is 'B' or 'R' or 'G' ? tile : '\0';
    }

    // Fixed 3x3 canopies share a walkable center. O has an opening, T is solid.
    static readonly Zone Wetlands = new(8)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "....O+.......",
            ".#.#+#.#.#.#.",
            "....++.++....",
            ".#.#5#.#6#.#.",
            ".............",
            ".#.#.#.#.#.#.",
            "........O+...",
            ".#+#.#.#+#+#.",
            "3++.......++4",
        },
        // Islets
        new[]
        {
            "..1++...++2..",
            ".#.#+###+#.#.",
            "..T+......T+.",
            ".#+#.###.#+#.",
            "++.........++",
            "5#.#.#.#.#.#6",
            ".............",
            ".#.#.###.#.#.",
            "..T+......T+.",
            ".#+#+###+#+#.",
            "..3++...++4..",
        },
        // Rapids
        new[]
        {
            "..........++2",
            ".#####.#.#+#.",
            "1++.......O+.",
            ".#+#.#+#.#.#.",
            "....5++......",
            ".#.#.#T#.#.#.",
            "......++6....",
            ".#.#.#+#.#+#.",
            "..O+......++4",
            ".#+#.#.#####.",
            "3++..........",
        },
        // Mangrove
        new[]
        {
            "1++.......++2",
            ".#+###.###+#.",
            "..O+..T+..O+.",
            ".#.#.#+#.#.#.",
            "..++.....++..",
            ".#5#.#.#.#6#.",
            ".............",
            ".#.#.#.#.#.#.",
            "..T+..O+..T+.",
            ".#+###+###+#.",
            "3++.......++4",
        },
        // Lagoon
        new[]
        {
            "....1+++2....",
            ".#.#.#+#.#.#.",
            "..#...T+..#..",
            ".#.#.#.#.#.#.",
            "+++.......+++",
            "5#O#.#.#.#O#6",
            "..+.......+..",
            ".#.#.#.#.#.#.",
            "..#...T+..#..",
            ".#.#.#+#.#.#.",
            "....3+++4....",
        },
    };

    internal static bool IsBushCenter(int variant, int x, int y) => Wetlands[variant][y][x] is 'T' or 'O';
    internal static bool HasBushOpening(int variant, int x, int y) => Wetlands[variant][y][x] == 'O';

    // S departs east. L/R/U are junctions: follow the letter or divert south to another X.
    static readonly Zone MinecartZone = new(9)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "..v<<<<<<<<..",
            ".#v#.#.#.#^#.",
            "..v...++6.^..",
            ".#v#.#+#.#^#.",
            "..v.5++...^..",
            ".#v#.#.#.#^#.",
            "..>>>>S>>>^..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Slalom
        new[]
        {
            "..1++...++2..",
            ".#.#+#.#+#.#.",
            ".+S>>>>>v....",
            ".#.#.#.#v#.#.",
            "++..v<<<L..++",
            "5#.#v#.#v#.#6",
            "....v+B.>>X+.",
            ".#.#v#.#.#.#.",
            "....>>>>>>X+.",
            ".#.#+#.#+#.#.",
            "..3++...++4..",
        },
        // Cascade
        new[]
        {
            "..........++2",
            ".#.#.#.#.#+#.",
            "1++...>>>>v..",
            ".#+#.#^#.#v#.",
            ".+S>>>^...v..",
            ".#.#.#+#.#v#.",
            "....5+++6.v..",
            ".#.#.#.#.#X#.",
            "..........+..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Spiral
        new[]
        {
            "1++..+B+..++2",
            ".#+#.#.#.#+#.",
            "..v<<<<<<<<..",
            ".#v#.#.#.#^#.",
            "++v.+X<<<.^++",
            "5#v#.#.#^#^#6",
            "..R>>>>>^.^..",
            ".#v#.#.#.#^#.",
            "+X<S>>>>>>^..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Crown
        new[]
        {
            "....1+++2....",
            ".#.#.#+#.#.#.",
            "..v<<.B.v<<..",
            ".#v#^#.#v#^#.",
            "5.v.U<<<<.^++",
            "+#v#v#+#.#^#+",
            "++v.>>>>X+^.6",
            ".#v#.#.#.#^#.",
            "..>>>>S>>>^..",
            ".#.#.#+#.#.#.",
            "....3+++4....",
        },
    };

    static char RailHeading(char tile, bool diverted) => tile switch
    {
        'L' => diverted ? 'v' : '<',
        'R' => diverted ? 'v' : '>',
        'U' => diverted ? 'v' : '^',
        _ => tile
    };

    internal static bool IsRailJunction(int variant, int x, int y) =>
        variant == Custom ? CustomArena.Layout.IsRailJunction(x, y) : MinecartZone[variant][y][x] is 'L' or 'R' or 'U';

    internal static void CopyMinecartPath(int variant, List<Vector3Int> path, bool diverted = false, bool returning = false)
    {
        path.Clear();
        if (variant == Custom)
        {
            foreach (var p in CustomArena.Layout.RailRoute(diverted))
                path.Add(Origin + new Vector3Int(p.x, -p.y, 0));
            if (returning && path[0] != path[^1]) path.Reverse();
            return;
        }
        var rows = MinecartZone[variant];
        for (int y = 0; y < rows.Length; y++)
        {
            int x = rows[y].IndexOf('S');
            if (x < 0) continue;
            var cell = Origin + new Vector3Int(x, -y, 0);
            path.Add(cell);
            for (int i = 0; i < 143; i++)
            {
                cell += i == 0 ? Vector3Int.right : ConveyorStep(RailHeading(rows[Origin.y - cell.y][cell.x - Origin.x], diverted));
                path.Add(cell);
                if (rows[Origin.y - cell.y][cell.x - Origin.x] is 'X' or 'S')
                {
                    if (returning && cell != path[0]) path.Reverse();
                    return;
                }
            }
            throw new System.InvalidOperationException("Minecart path never reaches a stop.");
        }
        throw new System.InvalidOperationException("Missing minecart station.");
    }

    // Indices in the shadow-exclusion palette: Trail 0..6, then the four
    // end stops from arena 12 (east, south, west, north).
    internal static int RailTile(int variant, int x, int y, bool diverted = false)
    {
        if (variant == Custom) return CustomArena.Layout.RailTile(x, y, diverted);
        var rows = MinecartZone[variant];
        char tile = RailHeading(rows[y][x], diverted);
        if (tile == 'S') return 0;
        if (tile is not ('>' or 'v' or '<' or '^' or 'X')) return -1;
        bool west = x > 0 && rows[y][x - 1] is '>' or 'S' or 'R';
        bool east = x < 12 && rows[y][x + 1] is '<' or 'L';
        bool north = y > 0 && (rows[y - 1][x] == 'v' || IsRailJunction(variant, x, y - 1));
        if (tile == 'X') return west ? 7 : north ? 8 : east ? 9 : 10;
        west |= tile == '<';
        east |= tile == '>';
        north |= tile == '^';
        if (west && east) return 2;
        if (east) return north ? 3 : 5;
        if (west) return north ? 4 : 6;
        return 1;
    }

    internal static bool IsRailButton(int variant, int x, int y) => MinecartZone[variant][y][x] == 'B';

    internal static bool TryGetRailButton(int variant, out Vector3Int cell)
    {
        for (int y = 0; y < 11; y++)
        {
            int x = MinecartZone[variant][y].IndexOf('B');
            if (x < 0) continue;
            cell = Origin + new Vector3Int(x, -y, 0);
            return true;
        }
        cell = default;
        return false;
    }

    static char RailExit(int variant, int x, int y, bool diverted) => variant == Custom
        ? CustomArena.Layout.RailHeading(x, y, diverted) : RailHeading(MinecartZone[variant][y][x], diverted);

    internal static void PaintMinecartRoute(GameManager game, int variant, bool diverted, bool requested, bool returning = false)
    {
        var palette = variant == Custom ? CustomArena.RailTiles : game.groundShadowIgnoredTiles;
        if (palette == null || palette.Length < 13) return;
        var floor = game.groundTilemap;
        var active = new List<Vector3Int>();
        CopyMinecartPath(variant, active, diverted);
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            bool button = IsRailButton(variant, x, y);
            int rail = button ? (requested ? 12 : 11) : RailTile(variant, x, y, diverted);
            if (rail < 0) continue;
            var cell = Origin + new Vector3Int(x, -y, 0);
            if (floor.GetTile(cell) != palette[rail]) floor.SetTile(cell, palette[rail]);
            if (button) continue;
            floor.RemoveTileFlags(cell, UnityEngine.Tilemaps.TileFlags.LockColor);
            floor.SetColor(cell, active.Contains(cell) ? Color.white : new Color(0.55f, 0.55f, 0.55f));
            if (rail is < 3 or > 6)
            {
                if (IsRailJunction(variant, x, y)) floor.SetTransformMatrix(cell, Matrix4x4.identity);
                continue;
            }

            // Reflect a turn across its diagonal to reverse its painted arrow.
            var matrix = Matrix4x4.identity;
            if ((RailExit(variant, x, y, diverted) != ">^v<"[rail - 3]) != (returning && active.Contains(cell)))
            {
                matrix.m00 = matrix.m11 = 0;
                matrix.m01 = matrix.m10 = rail is 3 or 6 ? 1 : -1;
            }
            floor.SetTransformMatrix(cell, matrix);
        }
    }

    // A..K follow the stage 12 palette. Stops A/H/I/J face east/north/south/west.
    // d and g switch the horizontal arm, e switches the vertical arm. ! is the button.
    static readonly Zone PortalRails = new(12)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "..+.FCCCJ+...",
            ".#I#B#.#.#.#.",
            "..B.K...KCG..",
            "5#B#.#.#.#B#6",
            "++DCK...K.B++",
            ".#.#.#.#B#H#.",
            "...+ACCCE.+..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Wings
        new[]
        {
            "..K...5++....",
            ".#B#.#.#+#.#.",
            "1.DCCJ+.FCK.2",
            "+#.#.#.#B#.#+",
            "++..+...B..++",
            ".#.#I#.#H#.#.",
            "....B...+....",
            ".#.#B#.#.#.#.",
            "3.KCE.+ACCG.4",
            "+#.#.#.#+#B#+",
            "++....6++.K++",
        },
        // Fork
        new[]
        {
            "..1++.....2++",
            ".#.#+#.#.#.#+",
            "..KCgCK.FCK..",
            ".#.#B#.#H#.#.",
            "5++.B.!.+.++6",
            ".#+#H#.#.#+#.",
            "..K.+.+ACCG..",
            ".#B#.#.#.#B#.",
            "..DCCJ+...K..",
            ".#.#+#.#.#.#+",
            "..3++.....4++",
        },
        // Crossroads
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "..FCK.K...+..",
            ".#B#.#B#.#I#.",
            "..B+ACe...B.6",
            ".#B#.#B#.#B#+",
            "5.B.K.K.!.B++",
            "+#H#B#.#.#B#.",
            "+++.DCCJ+KE..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Double switch
        new[]
        {
            "....1++.2++..",
            ".#+#.#+#.#+#.",
            "..I..+ACG....",
            ".#B#.#.#B#.#.",
            "KCdCK...K.++6",
            ".#.#.#!#.#+#.",
            "5++.K...KCgCK",
            ".#+#B#.#.#B#.",
            "....DCJ+..H..",
            ".#.#.#+#.#+#.",
            "....3++.4++..",
        },
    };

    internal static char PortalTrack(int variant, int x, int y) => PortalRails[variant][y][x];

    internal static int PortalRailTile(int variant, int x, int y, bool diverted)
    {
        char tile = PortalTrack(variant, x, y);
        return tile switch
        {
            'd' => diverted ? 4 : 3,
            'e' => diverted ? 6 : 4,
            'g' => diverted ? 5 : 6,
            >= 'A' and <= 'K' => tile - 'A',
            _ => -1
        };
    }

    internal static void PaintPortalRails(GameManager game, int variant, bool diverted, bool requested,
        List<Vector3Int> active = null)
    {
        var palette = game.groundShadowIgnoredTiles;
        if (palette == null || palette.Length < 13) return;
        var floor = game.groundTilemap;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            bool button = PortalTrack(variant, x, y) == '!';
            int tile = button ? (requested ? 12 : 11) : PortalRailTile(variant, x, y, diverted);
            if (tile < 0) continue;
            var cell = Origin + new Vector3Int(x, -y, 0);
            floor.SetTile(cell, palette[tile]);
            if (button || active == null) continue;
            floor.RemoveTileFlags(cell, UnityEngine.Tilemaps.TileFlags.LockColor);
            floor.SetColor(cell, active.Contains(cell) ? Color.white : new Color(0.55f, 0.55f, 0.55f));
        }
    }

    // Stages 10 and 11 retain their own painted floors, full equipment and no bricks.
    static readonly Zone PowerZone = new(10)
    {
        // Original
        new[]
        {
            "1...........2",
            "+#.#.#.#.#.#+",
            "++.........++",
            ".#.#.#.#.#.#.",
            ".............",
            ".#5#.#.#.#6#.",
            "..++......++.",
            ".#.#.#.#.#.#.",
            ".............",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Fortress
        new[]
        {
            "++1.......2++",
            "+#.###.###.#+",
            "..#.......#..",
            ".#.#.###.#.#.",
            "...#.........",
            "5#.#.#.#.#.#6",
            "++.......#.++",
            ".#.#.###.#.#.",
            "..#.......#..",
            "+#.###.###.#+",
            "++3.......4++",
        },
        // Pinball
        new[]
        {
            ".............",
            ".#.#.#.#.#.#.",
            "1...D.......2",
            "+#.#.#.#.#.#+",
            "++........<++",
            ".#.#5#.#6#.#.",
            "..>.++..++...",
            ".#.#.#.#.#.#.",
            "3.......U...4",
            "+#.#.#.#.#.#+",
            "++.........++",
        },
        // Barrage
        new[]
        {
            "....1...2....",
            ".#.#+#.#+#.#.",
            "....++..++...",
            ".#.#.#.#.#.#.",
            ".............",
            "5#.#.#.#.#.#6",
            "++.........++",
            ".#.#.#.#.#.#.",
            ".............",
            ".#.#.#+#.#+#.",
            "....3++.4++..",
        },
        // Crossfire
        new[]
        {
            "1...........2",
            "+#.#.#.#.#.#+",
            "++B.......G++",
            ".#.#.#.#.#.#.",
            ".............",
            ".#.#5#.#6#.#.",
            "....++..++...",
            ".#.#.#.#.#.#.",
            "..G.......B..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
    };

    // ! is an explosion switch. All switches share the room's light state.
    static readonly Zone BlackoutZone = new(13)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            ".............",
            ".#.#.#+#.#.#.",
            "......!+.....",
            ".#5#.#.#.#6#.",
            "..++......++.",
            ".#.#.#.#.#.#.",
            ".............",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Poles
        new[]
        {
            "..1++.....2++",
            ".#.#+#.#.#.#+",
            "..+!+........",
            ".#.#.#.###.#.",
            ".....#.......",
            "5#.#.#.#.#.#6",
            "++.....#...++",
            ".#.###.#.#.#.",
            "........+!+..",
            ".#.#+#.#.#.#+",
            "..3++.....4++",
        },
        // Triangle
        new[]
        {
            "......5++....",
            ".#.#.#+#+#.#.",
            "1++...!+..++2",
            ".#+#.###.#+#.",
            "...#.........",
            ".#+#.#.#.#.#.",
            "..!+.....#...",
            ".#.#.###.#+#.",
            "3++.......!+4",
            ".#+#.#.#+#.#+",
            "......6++..++",
        },
        // Orbit
        new[]
        {
            "1++.......++2",
            ".#+#+#.#.#+#.",
            "...+!#.......",
            ".#.#.#.#.#+#.",
            "..........!+.",
            ".###5#.#6###.",
            "..!+++..++...",
            ".#+#.#.#+#.#.",
            ".......#!+...",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Constellation
        new[]
        {
            "....1++.2++..",
            ".#.#.#+#.#+#.",
            "..+.....+!+..",
            ".#!###.###.#.",
            "..+...+......",
            "5#.#.#!#.#.#6",
            "++....+...+++",
            ".#.###.###!#.",
            "..+!+.....+..",
            ".#.#.#+#.#+#.",
            "....3++.4++..",
        },
    };

    internal static bool IsLightSwitch(int variant, int x, int y) => BlackoutZone[variant][y][x] == '!';

    internal static IEnumerable<Vector3Int> LightSwitchCells(int variant)
    {
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
            if (IsLightSwitch(variant, x, y))
                yield return Origin + new Vector3Int(x, -y, 0);
    }

    // D = dynamite, F = Power Ground, arrows = initial magnet facing.
    static readonly Zone MagnetZone = new(14)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".#+#.#D#.#+#.",
            ".............",
            ".#.#.#.#.#.#.",
            "..++<........",
            ".#5#.#D#.#6#.",
            "..++..++<.++.",
            ".#.#.#.#.#.#.",
            ".............",
            ".#+#.#D#.#+#.",
            "3++.......++4",
        },
        // Vortex
        new[]
        {
            "..1++.....2++",
            ".#.#+#.#.#.#+",
            "..>++.D...v..",
            ".#.###.#.#+#.",
            "....D..#..+..",
            "5#.#.#.#.#.#6",
            "+++..#..D..++",
            ".#+#.#.###.#.",
            "..^...D.++<..",
            ".#.#+#.#.#.#+",
            "..3++.....4++",
        },
        // Furnace
        new[]
        {
            "......5++....",
            ".#.#.#.#+#.#.",
            "1++.v#....++2",
            ".#+#+#D#.#+#.",
            "...#+.+..D...",
            ".###.#F#.###.",
            "...D..+.+#...",
            ".#.#.#D#+#.#.",
            "3++....#^.++4",
            ".#+#.#.#+#+#.",
            "......6++....",
        },
        // Crossfire
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "....D.>++....",
            ".#.#.#.###.#.",
            "..+F+.D......",
            ".#+#5#.#6#D#.",
            "..^.++D++F+..",
            ".#.###.#.#.#.",
            "....++<.D....",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        // Chain reaction
        new[]
        {
            "..++1#..2++..",
            ".#+#.#.#.#+#.",
            "..v#.+F+++<..",
            ".#+#.#.#.#.#.",
            "..+.D.D.D.+..",
            "5#F#.#.#.#F#6",
            "+++.D.D.D.+++",
            ".#.#.#.#.#+#.",
            "..>+++F+.#^..",
            ".#.#.#+#.#+#.",
            "....3++#4++..",
        },
    };

    internal static char MagnetZoneCell(int variant, int x, int y) => MagnetZone[variant][y][x];

    // Matches MagnetIndestructibleTileHandler's clockwise direction indices.
    internal static int MagnetDirection(char cell) => "<^>v".IndexOf(cell);

    // O stops movement but transmits fire. # stops both. Leave open firing
    // positions on opposite sides of selected grates even on dense rolls.
    static readonly Zone GrateZone = new(15)
    {
        // Original
        new[]
        {
            "1++.......++2",
            ".O+O.O.O.O+O.",
            ".............",
            ".O.O.O.O.O.O.",
            ".............",
            ".O5O.O.O.O6O.",
            "..++......++.",
            ".O.O.O.O.O.O.",
            ".............",
            ".O+O.O.O.O+O.",
            "3++.......++4",
        },
        // Shutters
        new[]
        {
            "..1++.....2++",
            ".#.#+#.#.#.#+",
            "..+...+...+..",
            ".OOO.OOO.OOO.",
            "..+...+...+..",
            "5#.#.#.#.#.#6",
            "+++...+...+++",
            ".OOO.OOO.OOO.",
            "..+...+...+..",
            ".#.#+#.#.#.#+",
            "..3++.....4++",
        },
        // Twin walls
        new[]
        {
            "......5++....",
            ".#.O.#.#+O.#.",
            "1++O+...+O++2",
            ".#+O.#.#.O+#.",
            ".............",
            ".#+O+#.#+O+#.",
            ".............",
            ".#.O.#.#.O.#.",
            "3++O+...+O++4",
            ".#+O.#.#+O+#.",
            "......6++....",
        },
        // Bastion
        new[]
        {
            "1++.......++2",
            ".O+#.#.#.#+O.",
            ".............",
            ".#.OO#.#OO.#.",
            "..+O+...+O+..",
            ".#.#5O.O6#.#.",
            "..+O++.++O+..",
            ".#.OO#.#OO.#.",
            ".............",
            ".O+#.#.#.#+O.",
            "3++.......++4",
        },
        // Fire cross
        new[]
        {
            "....1++.2++..",
            ".#.#.#+#.#+#.",
            "......+......",
            ".O.#.#O#.#.O.",
            "......O......",
            "5#+O+OOO+O+#6",
            "++....O....++",
            ".O.#.#O#.#.O.",
            "......+......",
            ".#.#.#+#.#+#.",
            "....3++.4++..",
        },
    };

    internal static bool IsGrate(int variant, int x, int y) => GrateZone[variant][y][x] == 'O';

    // Stone partitions deliberately split walking regions. + keeps the first escape clear.
    static readonly Zone HoppingMaze = new(16)
    {
        new[]
        {
            "1..#.....#..3",
            "+###.###.###+",
            "+#..++....#++",
            "+###+#.#.###.",
            "++#.5#.+#..#.",
            "##+###+###+##",
            ".#.+#..#6.#++",
            ".###.#.#+###+",
            "++#.....++.#+",
            "+###.###.###+",
            "4..#.....#..2",
        },
        new[]
        {
            "++1.#.5.#.3++",
            "+#.###+###.#+",
            "......++.....",
            ".#.#######+#.",
            "....#...#+...",
            ".#.###+###.#.",
            "...+#+..#....",
            ".#.#######+#.",
            "....+.+++....",
            "+#.###+###.#+",
            "++4.#.6.#.2++",
        },
        new[]
        {
            ".........+...",
            ".#+#.#.#.#+#.",
            "1++...5++.++3",
            ".###.#.#+###.",
            "####+###+####",
            ".###.#+#.###.",
            "####+###+####",
            ".###.#+#.###.",
            "4+++..6++.++2",
            ".#+#.#.#+#+#.",
            ".....+.......",
        },
        new[]
        {
            "1++..#.#..++3",
            ".#+###.###+#.",
            "...#.+#..#...",
            ".###+#.#.###.",
            ".#..#.+.#..#.",
            "##5#.#.#.#6##",
            ".#++#...#++#.",
            ".###.#.#+###.",
            "...#..#+.#...",
            ".#+###.###+#.",
            "4++..#.#..++2",
        },
        new[]
        {
            ".....+#......",
            ".#.#.###+#.#.",
            "..1++.+...3++",
            ".#.#+###.#+#+",
            "......#...++6",
            "##+#######+##",
            "5++...#..+...",
            ".#+#.###.#.#.",
            "..4++.+...2++",
            ".#.#+###.#.#+",
            "......#+.....",
        },
    };

    static readonly Zone TractorField = new(17)
    {
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            ".............",
            ".#.#.#.#.#.#.",
            ".............",
            ".#5#.#.#.#6#.",
            "..++......++.",
            ".#.#.#.#.#.#.",
            ".............",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        new[]
        {
            "..1++.....2++",
            ".#.#+#.#.#.#+",
            "...#.....#...",
            ".#.#.#.#.#.#.",
            "...#.....#...",
            "5#.#.#.#.#.#6",
            "++.#.....#.++",
            ".#.#.#.#.#.#.",
            "...#.....#...",
            ".#.#+#.#.#.#+",
            "..3++.....4++",
        },
        new[]
        {
            "......5++....",
            ".#.#.#.#+#.#.",
            "1#...#.#...#2",
            "+#.#.#.#.#.#+",
            "++.........++",
            ".#.#.#.#.#.#.",
            "...#.....#...",
            ".#.#.#.#.#.#.",
            "3#...#.#...#4",
            "+#.#.#.#+#.#+",
            "++....6++..++",
        },
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            ".............",
            ".#.#.#.#.#.#.",
            ".#...#.#...#.",
            ".#.#5#.#6#.#.",
            ".#.++#.#++.#.",
            ".#.#.#.#.#.#.",
            ".............",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        new[]
        {
            "....1++.2++..",
            ".#.#.#+#.#+#.",
            ".#.........#.",
            ".#.#.#.#.#.#.",
            "...#.....#...",
            "5#.#.#.#.#.#6",
            "++...#.#...++",
            ".#.#.#.#.#.#.",
            ".............",
            ".#.#.#+#.#+#.",
            "....3++.4++..",
        },
    };

    // O = door, ! = fuse socket, a-z = flame travel order.
    internal static readonly Zone BoilerRoom = new(18)
    {
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            "..efghijklm..",
            ".#d#.###.#n#.",
            "..cba###..o..",
            ".#5#.#O#6#p#.",
            "..++..!.++q..",
            ".#.#.#.#.#r#.",
            "...#yxwvuts..",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        new[]
        {
            "..1++.....2++",
            ".###+#.#.###+",
            ".###a...y###.",
            ".#O#b#.#x#O#.",
            "..!.c...w.!..",
            "5#.#d#.#v#.#6",
            "++gfe...uts++",
            ".#h#.#.#.#r#.",
            "..ijklmnopq..",
            ".#.#+#.#.#.#+",
            "..3++.....4++",
        },
        new[]
        {
            "......5++....",
            ".#.#.###+#.#.",
            "1+cba###..++2",
            ".#d#.#O#.#+#.",
            "..e...!......",
            ".#f#.#.#.#.#.",
            "..ghijklmno..",
            ".#.#.#.#.#p#.",
            "3++#wvutsrq+4",
            ".#+#.#.#+#+#.",
            "......6++....",
        },
        new[]
        {
            "1++...++2....",
            ".#+#.#+#.###.",
            "....efg.y###.",
            ".#+#d#h#x#O#.",
            "5++.c.i.w.!..",
            ".###b#j#v#.#.",
            ".###a.k.uts+6",
            ".#O#.#l#.#r#.",
            "..!...mnopq..",
            ".#.#.#+#.#+#.",
            "....3++...++4",
        },
        new[]
        {
            "..++1...2++..",
            ".#+#.###.#+#.",
            "..cba###.....",
            ".#d#.#O#.#.#.",
            "..e...!......",
            "5#f#.###.#.#6",
            "++g..###yxw++",
            ".#h#.#O#.#v#.",
            "..i.3+!.4+u..",
            ".#j#.#+#.#t#.",
            "..klmnopqrs..",
        },
    };

    internal static readonly Zone VolcanoField = new(19)
    {
        new[]
        {
            "1++.......++2",
            ".#+#.#.#.#+#.",
            ".............",
            ".#.#.#.#.#.#.",
            ".....###.....",
            ".#5#.#O#.#6#.",
            "..++.###..++.",
            ".#.#.#.#.#.#.",
            ".............",
            ".#+#.#.#.#+#.",
            "3++.......++4",
        },
        new[]
        {
            "..1++.....2++",
            ".#.#+#.#.#.#+",
            "...###...#...",
            ".#.#O#.#.#.#.",
            "...###...#...",
            "5#.#.#.#.#.#6",
            "++.........++",
            ".#.#.#.#.#.#.",
            "...#.#.......",
            ".#.#+#.#.#.#+",
            "..3++.....4++",
        },
        new[]
        {
            "1++.....2++..",
            ".#+#.#.#.#+#.",
            ".........###.",
            ".#.#.#.#.#O#.",
            "5++..#...###.",
            ".#+#.#.#.#.#.",
            ".###...#..++6",
            ".#O#.#.#.#+#.",
            ".###.........",
            ".#.#.#+#.#+#.",
            "....3++...++4",
        },
        new[]
        {
            "......5++....",
            ".#.#.#.#+#.#.",
            "1++....#.#++2",
            ".#+#.#.#.#+#.",
            ".............",
            ".#.#.#.#.#.#.",
            "...#...###...",
            ".#.#.#.#O#.#.",
            "3++#...###++4",
            ".#+#.#.#+#+#.",
            "......6++....",
        },
        new[]
        {
            "....1++.2++..",
            ".#.#.#+#.#+#.",
            ".###.#.......",
            ".#O#.#.#.#.#.",
            ".###.....#.++",
            "5#.#.#.#.#.#6",
            "++.#.....###.",
            ".#.#.#.#.#O#.",
            "....3++#4###.",
            ".#.#.#+#+#.#.",
            "........++...",
        },
    };

    internal static int ArenaMechanic(int stage, int variant) => stage is 10 or 11
        ? variant switch { 2 => 6, 3 => 2, 4 => 7, _ => 0 }
        : stage;

    internal static int ActiveMechanic(string scene) => ArenaMechanic(Stage(scene), Current(scene));

    public static int Stage(string scene) => scene switch
    {
        "BattleMode_1" => 1,
        "BattleMode_2" => 2,
        "BattleMode_3" => 3,
        "BattleMode_4" => 4,
        "BattleMode_5" => 5,
        "BattleMode_6" => 6,
        "BattleMode_7" => 7,
        "BattleMode_8" => 8,
        "BattleMode_9" => 9,
        "BattleMode_10" => 10,
        "BattleMode_11" => 11,
        "BattleMode_12" => 12,
        "BattleMode_13" => 13,
        "BattleMode_14" => 14,
        "BattleMode_15" => 15,
        "BattleMode_16" => 16,
        "BattleMode_17" => 17,
        "BattleMode_18" => 18,
        "BattleMode_19" => 19,
        "BattleMode_20" => 20,
        "BattleMode_21" => 21,
        "BattleMode_22" => BuiltInArenas.Ice,
        "BattleMode_23" => BuiltInArenas.Electric,
        "BattleMode_24" => BuiltInArenas.Castle,
        "BattleMode_0" or AdventureSession.SceneName => CustomStage,
        _ => None
    };

    public static bool HasVariants(int stage) => stage is >= CustomStage and <= Last;
    public static bool StartsWithItems(int stage, int variant) => stage == 1 && variant == AllItems;

    public static int Current(string scene)
    {
        int stage = Stage(scene);
        if (stage == None) return 0;
        if (Drawn(stage)) return Custom;
        var data = SaveSystem.BattleConfigurationData;
        return data.battleModeStageIndex == stage && data.battleVariant >= 0 && data.battleVariant < Count
            ? data.battleVariant : 0;
    }

    // The rows of one arena, or null for those that are described by a rule.
    internal static string[] Map(int stage, int variant) => stage switch
    {
        BuiltInArenas.Ice or BuiltInArenas.Electric or BuiltInArenas.Castle => BuiltInArenas.Map(stage, variant),
        21 => PyramidField[variant],
        20 => ReefField[variant],
        19 => VolcanoField[variant],
        18 => BoilerRoom[variant],
        17 => TractorField[variant],
        16 => HoppingMaze[variant],
        15 => GrateZone[variant],
        14 => MagnetZone[variant],
        13 => BlackoutZone[variant],
        12 => PortalRails[variant],
        10 or 11 => PowerZone[variant],
        9 => MinecartZone[variant],
        8 => Wetlands[variant],
        7 => PortalZone[variant],
        6 => ArrowZone[variant],
        5 => ConveyorZone[variant],
        4 => SpringZone[variant],
        3 => PowderZone[variant],
        2 when variant > 0 => BombZone[variant - 1],
        _ => null
    };

    // The arena on screen, or an official one that is asked about by its own variant.
    static CustomLayout LayoutOf(int stage, int variant) => variant == Custom || stage == CustomStage ? CustomArena.Layout
        : BuiltInArenas.Has(stage) ? BuiltInArenas.Layout(stage, variant) : null;

    public static Vector3Int Spawn(int variant, int slot, int stage = 1)
    {
        if (LayoutOf(stage, variant) is { } drawn) return drawn.Spawn(slot);
        if (stage is >= 3 and <= 21 || (stage == 2 && variant > 0))
        {
            var rows = Map(stage, variant);
            for (int y = 0; y < rows.Length; y++)
            {
                int x = rows[y].IndexOf((char)('1' + slot));
                if (x >= 0) return new Vector3Int(x, y, 0);
            }
            throw new System.InvalidOperationException($"Stage {stage} variant {variant} has no spawn for slot {slot + 1}.");
        }
        int inset = variant == 1 ? 4 : variant == 3 ? 2 : 0;
        // Keep the Unity slot order and split the fifth SNES spawn into two lanes.
        if (slot >= 4) return new Vector3Int(slot == 4 ? 2 : 10, 5, 0);
        return new Vector3Int((slot & 1) == 0 ? inset : 12 - inset,
            slot < 2 ? inset : 10 - inset, 0);
    }

    public static Vector3 CellCenter(int x, int y) => Origin + new Vector3Int(x, -y, 0);

    public static Vector3Int WorldSpawn(int variant, int slot, int stage = 1)
    {
        var p = Spawn(variant, slot, stage);
        return Origin + new Vector3Int(p.x, -p.y, 0);
    }

    public static bool IsWall(int variant, int x, int y, int stage = 1)
    {
        if (LayoutOf(stage, variant) is { } drawn) return drawn.IsWall(x, y);
        if (stage == 21) return PyramidField[variant][y][x] is '#' or 'W';
        if (stage == 20) return ReefField[variant][y][x] is '#' or 'C';
        if (stage == 19) return VolcanoField[variant][y][x] is '#' or 'O';
        if (stage == 18) return BoilerRoom[variant][y][x] is '#' or 'O';
        if (stage == 17) return TractorField[variant][y][x] == '#';
        if (stage == 16) return HoppingMaze[variant][y][x] == '#';
        // The shared pillar grid keeps every 2x2 area divided after all bricks break.
        // Variants can add walls, but cannot remove these supports.
        if (x % 2 == 1 && y % 2 == 1) return true;
        if (stage == 15) return GrateZone[variant][y][x] is '#' or 'O';
        if (stage == 14)
        {
            char tile = MagnetZoneCell(variant, x, y);
            return tile == '#' || MagnetDirection(tile) >= 0;
        }
        if (stage == 13) return BlackoutZone[variant][y][x] == '#';
        if (stage == 12) return PortalTrack(variant, x, y) == '#';
        if (stage is 10 or 11) return PowerZone[variant][y][x] == '#';
        if (stage == 9) return MinecartZone[variant][y][x] == '#';
        if (stage == 8) return Wetlands[variant][y][x] == '#';
        if (stage == 7) return PortalZone[variant][y][x] == '#';
        if (stage == 6) return ArrowZone[variant][y][x] == '#';
        if (stage == 5) return ConveyorCell(variant, x, y) == '#';
        if (stage == 4) return SpringZone[variant][y][x] == '#';
        if (stage == 3) return false;
        if (stage == 2 && variant > 0) return BombZone[variant - 1][y][x] == '#';
        if (variant == 1) return (y == 1 || y == 9) && (x == 2 || x == 10);
        if (variant != 2) return false;
        if (x == 1 || x == 11) return y >= 1 && y <= 9;
        if (y == 1 || y == 9) return x == 6;
        return (y == 3 || y == 7) && (x == 4 || x == 8);
    }

    public static bool IsReserved(int variant, int x, int y, int stage = 1)
    {
        if (LayoutOf(stage, variant) is { } drawn) return drawn.IsReserved(x, y);
        if (stage == 21) return PyramidField[variant][y][x] != '.';
        if (stage == 20) return ReefField[variant][y][x] != '.';
        if (stage == 19) return VolcanoField[variant][y][x] != '.';
        if (stage == 18) return BoilerRoom[variant][y][x] != '.';
        if (stage == 17) return TractorField[variant][y][x] != '.';
        if (stage == 16) return HoppingMaze[variant][y][x] != '.';
        if (stage == 15) return GrateZone[variant][y][x] != '.';
        if (stage == 14) return MagnetZoneCell(variant, x, y) != '.';
        if (stage == 13) return BlackoutZone[variant][y][x] != '.';
        // The animated stage 12 brick is opaque, so keep the short portal legs visible.
        if (stage == 12) return PortalTrack(variant, x, y) != '.';
        if (stage is 10 or 11) return PowerZone[variant][y][x] != '.';
        if (stage == 9)
        {
            if (MinecartZone[variant][y][x] == '.') return false;
            // Keep the controls, turns, stations, exits and first step readable.
            return IsRailJunction(variant, x, y) || RailTile(variant, x, y) is not (1 or 2) ||
                   (x > 0 && MinecartZone[variant][y][x - 1] == 'S') ||
                   (x < 12 && MinecartZone[variant][y][x + 1] == 'S');
        }
        if (stage == 8) return Wetlands[variant][y][x] != '.';
        if (stage == 7) return PortalZone[variant][y][x] != '.';
        if (stage == 6) return ArrowZone[variant][y][x] != '.';
        if (stage == 5) return ConveyorCell(variant, x, y) != '.';
        if (stage == 4) return SpringZone[variant][y][x] != '.';
        if (stage == 3) return PowderZone[variant][y][x] != '.';
        if (stage == 2 && variant > 0)
        {
            char cell = BombZone[variant - 1][y][x];
            return cell == '+' || (cell >= '1' && cell <= '6');
        }
        for (int i = 0; i < 6; i++)
        {
            var p = Spawn(variant, i);
            // Mirror each route toward the same corner. A safe endpoint must be
            // off BOTH axes of the bomb, even with maximum fire power.
            int inward = (x - p.x) * (p.x < 6 ? 1 : -1);
            int vertical = y - p.y;
            if (Mathf.Abs(inward) + Mathf.Abs(vertical) <= 1) return true;

            if (i >= 4)
            {
                // The side lanes have pillars on both sides of the start.
                if (vertical == (i == 4 ? -1 : 1) && inward == (variant == 1 ? -1 : 1))
                    return true;
                continue;
            }

            int towardCenter = vertical * (p.y < 5 ? 1 : -1);
            if (variant is 1 or 3)
            {
                // Inset starts escape away from the other central players.
                if (towardCenter == -2 && (inward == 0 || inward == -1)) return true;
            }
            else if (inward == 2 && (towardCenter == 0 || towardCenter == 1))
                return true;
        }
        return false;
    }

    public static List<Vector3Int> Apply(GameManager game)
    {
        int stage = Stage(game.gameObject.scene.name);
        if (stage == None) return null;
        int seed = Assets.Scripts.Netcode.NetSync.IsOnline
            ? SaveSystem.BattleConfigurationData.battleLayoutSeed
            : System.Guid.NewGuid().GetHashCode();
        return Drawn(stage) ? CustomArena.Populate(game, seed)
            : Populate(game, Current(game.gameObject.scene.name), seed, stage);
    }

    // Soft blocks on a full board.
    internal static int BlockCount(int stage, int variant) => stage switch
    {
        21 => 52,
        20 => 52,
        19 => 57,
        18 => 46,
        17 => 64,
        16 => 42,
        15 => variant == 0 ? 70 : 60,
        14 => 68,
        13 => 70,
        12 => 55,
        9 => 68,
        8 => 56,
        7 => 77,
        6 => 71,
        5 => 67,
        4 => 48,
        3 => 63,
        2 => 76,
        _ => variant switch { 0 or AllItems => 75, 1 => 70, _ => 80 }
    };

    // Only shuffle eligible cells. Keep some empty even on the densest layouts,
    // otherwise every permutation produces exactly the same board.
    internal static List<Vector3Int> PlacementCells(int variant, int seed, int stage = 1)
    {
        if (LayoutOf(stage, variant) is { } drawn) return drawn.PlacementCells(seed);
        var cells = new List<Vector3Int>();
        if (stage is 10 or 11) return cells;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
            if (!IsWall(variant, x, y, stage) && !IsReserved(variant, x, y, stage))
                cells.Add(new Vector3Int(x, y, 0));

        int target = BlockCount(stage, variant);
        int amount = Mathf.Clamp(target, 0, Mathf.Max(0, cells.Count - 6));
        var random = new System.Random(seed);
        for (int i = 0; i < amount; i++)
        {
            int j = random.Next(i, cells.Count);
            (cells[i], cells[j]) = (cells[j], cells[i]);
        }
        cells.RemoveRange(amount, cells.Count - amount);
        return cells;
    }

    internal static List<Vector3Int> Populate(GameManager game, int variant, int seed, int stage = 1)
    {
        var walls = game.indestructibleTilemap;
        var blocks = game.destructibleTilemap;
        var floor = game.groundTilemap;
        if (!walls || !blocks || !floor) return null;
        var pillar = walls.GetTile(Origin + new Vector3Int(1, -1, 0));
        if (stage is 10 or 11)
        {
            blocks.ClearAllTiles();
            if (variant == 1)
            {
                var pillarShadow = floor.GetTile(Origin + new Vector3Int(1, -2, 0));
                for (int y = 0; y < 11; y++)
                for (int x = 0; x < 13; x++)
                {
                    var cell = Origin + new Vector3Int(x, -y, 0);
                    if (!IsWall(variant, x, y, stage) || walls.HasTile(cell)) continue;
                    walls.SetTile(cell, pillar);
                    floor.SetTile(cell, null);
                    if (floor.HasTile(cell + Vector3Int.down)) floor.SetTile(cell + Vector3Int.down, pillarShadow);
                }
            }
            if (ArenaMechanic(stage, variant) == 6)
            {
                var redirect = floor.GetComponentInParent<BattleMode6RedirectionController>();
                if (redirect) redirect.enabled = true;
            }
            if (ArenaMechanic(stage, variant) == 7)
            {
                foreach (var portal in Object.FindObjectsByType<BattleMode7PortalController>(FindObjectsInactive.Include))
                {
                    if (portal.gameObject.scene != game.gameObject.scene) continue;
                    portal.ConfigureArena(variant, floor);
                    portal.gameObject.SetActive(true);
                    break;
                }
            }
            return null;
        }
        // Read the original center-column dynamite before clearing the scene.
        var dynamite = stage == 14 ? blocks.GetTile(Origin + new Vector3Int(6, -1, 0)) : null;
        var magnets = stage == 14 ? walls.GetComponentInParent<MagnetIndestructibleTileHandler>() : null;
        UnityEngine.Tilemaps.TileBase brick = null;
        UnityEngine.Tilemaps.TileBase trackBlock = null;
        if (stage == 9)
        {
            var cart = Object.FindAnyObjectByType<BattleMode9MinecartController>();
            if (cart && cart.gameObject.scene == game.gameObject.scene) trackBlock = cart.TrackBlock;
        }
        var bank = stage == 9 ? floor.GetTile(Origin + Vector3Int.down) : null;
        var shadow = stage == 6 ? game.indestructibleGroundShadowTile ?? floor.GetTile(Origin) : floor.GetTile(Origin);
        if (!pillar || !game.groundTile) return null;

        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            var cell = Origin + new Vector3Int(x, -y, 0);
            if (!brick || brick == game.shadowDestructibleTile || brick == trackBlock) brick = blocks.GetTile(cell);
            bool wall = IsWall(variant, x, y, stage);
            char special = stage == 14 ? MagnetZoneCell(variant, x, y) : '.';
            int direction = MagnetDirection(special);
            var solid = direction >= 0 && magnets ? magnets.GetTileForIndex(direction) : pillar;
            if (stage == 15 && wall && game.groundShadowIgnoredTiles is { Length: >= 2 } barriers)
                solid = barriers[IsGrate(variant, x, y) ? 0 : 1];
            walls.SetTile(cell, wall ? solid : null);
            var ground = y == 0 ? shadow : !IsWall(variant, x, y - 1, stage) ? game.groundTile :
                stage is 8 or 16 or 17 ? game.indestructibleGroundShadowTile : shadow;
            // This floor has a distinct top border and no pillar shadows.
            if (stage is >= 18 and <= 21 || (stage == 15 && y > 0)) ground = game.groundTile;
            if (stage == 13 && game.groundShadowTile && y > 0 && IsWall(variant, x, y - 1, stage))
                ground = game.groundShadowTile;
            if (stage == 9 && !wall)
            {
                if (y > 0 && (x == 0 || x == 12))
                    ground = bank;
                else if (y > 0 && IsWall(variant, x, y - 1, stage))
                    ground = game.indestructibleGroundShadowTile;
            }
            if (special == 'F' && game.groundShadowIgnoredTiles is { Length: > 0 } fireTiles)
                ground = fireTiles[0];
            // The wooden posts have transparent corners over animated water.
            floor.SetTile(cell, wall && stage is not (8 or 19 or 20 or 21) ? null : ground);
            blocks.SetTile(cell, special == 'D' ? dynamite : null);
        }

        if (magnets) magnets.BuildMagnetListAndResetDirection();
        if (stage == 13 && game.groundShadowIgnoredTiles is { Length: >= 4 } palette)
        {
            // The first two entries are the original border and brick. Start in darkness.
            foreach (var cell in LightSwitchCells(variant))
                floor.SetTile(cell, palette[2]);
        }
        if (stage == 12)
        {
            var cart = Object.FindAnyObjectByType<BattleMode9MinecartController>();
            if (cart && cart.gameObject.scene == game.gameObject.scene) cart.PaintPortalRails(game);
        }
        if (stage == 9) PaintMinecartRoute(game, variant, false, false);
        if (stage == 3)
        {
            var trail = Object.FindAnyObjectByType<BattleMode3PowderTrailController>();
            if (trail && trail.gameObject.scene == game.gameObject.scene)
                trail.PaintTrail(floor, variant);
        }

        if (stage == 4)
        {
            var springs = Object.FindAnyObjectByType<BattleMode4SpringTileController>();
            if (springs && springs.gameObject.scene == game.gameObject.scene)
                springs.PaintSprings(floor, variant);
        }

        if (stage == 5)
        {
            var belts = Object.FindAnyObjectByType<BattleMode5ConveyorController>();
            if (belts && belts.gameObject.scene == game.gameObject.scene)
                belts.PaintConveyors(floor, variant);
        }

        if (stage == 6)
        {
            var arrows = Object.FindAnyObjectByType<BattleMode6RedirectionController>();
            if (arrows && arrows.gameObject.scene == game.gameObject.scene)
                arrows.ConfigureArena(variant);
        }

        if (stage == 7)
        {
            var portals = Object.FindAnyObjectByType<BattleMode7PortalController>();
            if (portals && portals.gameObject.scene == game.gameObject.scene)
                portals.ConfigureArena(variant, floor);
        }

        if (stage == 8)
        {
            var roof = Object.FindAnyObjectByType<BattleMode8RoofController>();
            if (roof && roof.gameObject.scene == game.gameObject.scene)
                roof.ConfigureArena(variant, Origin);
        }

        if ((stage is 18 or 19 or 21 || QuickRooms.Active) && Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            game.ArenaWarnings = new BattleArenaWarnings(Vector2Int.RoundToInt(floor.GetCellCenterWorld(Origin)));

        if (stage == 20 && floor.GetComponentInParent<BattleMode20ReefController>() is { } reef)
        {
            reef.Configure(variant, Origin, walls, floor, game.groundTile);
            game.Reef = reef;
        }

        if (stage == 21 && floor.GetComponentInParent<BattleMode21PyramidController>() is { } pyramids)
        {
            pyramids.Configure(variant, Origin, walls, blocks, floor);
            game.Pyramid = pyramids;
        }

        if (stage == 19 && floor.GetComponentInParent<BattleMode19VolcanoController>() is { } volcanoes)
            volcanoes.Configure(variant, Origin, walls, floor);

        if (stage == 18 && floor.GetComponentInParent<BattleMode18BoilerController>() is { } boilers)
            boilers.Configure(variant, Origin, walls, floor);

        var cells = PlacementCells(variant, seed, stage);
        bool items = StartsWithItems(stage, variant);
        for (int i = 0; i < cells.Count; i++)
        {
            var point = cells[i];
            cells[i] = Origin + new Vector3Int(point.x, -point.y, 0);
            if (items) continue;
            // The stage 9 track sprite has transparent corners. The regular
            // tire includes its own opaque floor and belongs off the rails.
            bool onTrack = trackBlock && RailTile(variant, point.x, point.y) >= 0;
            blocks.SetTile(cells[i], onTrack ? trackBlock : brick);
        }
        // Item prefabs depend on the configured loadout, which is resolved in Start.
        return items ? cells : null;
    }
}
