using System;
using System.Collections.Generic;
using UnityEngine;

// Reads a stage and answers every question the arena, the preview and the editor
// ask about it: what is solid, where random blocks may land, how the powder, belts,
// fuses and rails join, and what the player should fix.
public sealed class CustomLayout
{
    const int W = CustomStage.Width, H = CustomStage.Height;
    static readonly Vector2Int[] Around = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) }; // Map rows grow downwards.
    const string Heading = "^>v<";

    public readonly CustomStage Stage;
    readonly bool[] solid = new bool[CustomStage.Cells];
    readonly bool[] footprint = new bool[CustomStage.Cells];
    readonly string[] wheel = new string[CustomStage.Cells]; // What the end of a piece belongs to.
    readonly bool[] reserved = new bool[CustomStage.Cells];
    readonly bool[] safe = new bool[CustomStage.Cells];
    readonly char[] map = new char[CustomStage.Cells];
    readonly Dictionary<int, string[]> rows = new();
    readonly HashSet<int> mechanics = new();
    readonly List<List<Vector2Int>> fuses = new();
    readonly List<Vector2Int> mainRoute = new(), branchRoute = new();
    readonly List<List<Vector2Int>> tunnels = new();
    readonly List<StageIssue> issues = new();
    int button = -1, fork = -1;

    // Where the enemies of an adventure stage appear, and every cell the players can walk to in the end.
    readonly List<int> enemyCells = new();
    readonly bool[] reach = new bool[CustomStage.Cells];
    public IReadOnlyList<int> EnemyCells => enemyCells;

    // Everything that StageFoe loads for this stage, each kind once and always in the same order.
    public List<string> Foes()
    {
        var result = new List<string>();
        foreach (int cell in enemyCells)
            if (Stage.Foe(cell) is { } id && !result.Contains(id)) result.Add(id);
        result.Sort(System.StringComparer.Ordinal);
        if (Stage.InAdventure && StageBoss.IsGiant(Stage.boss)) result.Add("Boss " + (StageBoss.Kind)Stage.boss);
        return result;
    }
    public bool Reaches(int x, int y) => In(x, y) && reach[At(x, y)];

    public IReadOnlyList<StageIssue> Issues => issues;
    public IReadOnlyList<List<Vector2Int>> Fuses => fuses;

    public CustomLayout(CustomStage stage)
    {
        Stage = stage;
        ReadCells();
        ReadPassages();
        TraceFuse();
        TraceRails();
        ReadMechanics();
        PlaceEnemies();
        ReserveSpawns();
        CheckAdventure();
    }

    static bool In(int x, int y) => CustomStage.InBounds(x, y);
    static int At(int x, int y) => CustomStage.Index(x, y);
    public bool Icy => Stage.ground is "22" or "3-5";
    public bool Uses(int mechanic) => mechanics.Contains(mechanic);
    public bool Has(char symbol) => Array.IndexOf(map, symbol) >= 0;

    // Columns without walls from top to bottom.
    public IReadOnlyList<int> TractorLanes { get; private set; } = Array.Empty<int>();
    public bool IsWall(int x, int y) => In(x, y) && solid[At(x, y)];
    public bool IsReserved(int x, int y) => In(x, y) && reserved[At(x, y)];
    public bool IsSafe(int x, int y) => In(x, y) && safe[At(x, y)];
    public bool HasFootprint(int x, int y) => In(x, y) && footprint[At(x, y)];

    // The cell under the door, where a bomb feeds the boiler.
    public bool IsBoilerDoor(int x, int y) => In(x, y) && y > 1 && map[At(x, y - 2)] == StageGimmick.Boiler;

    // The mechanic that really works on a cell. Incomplete pieces read as '.'.
    public char Gimmick(int x, int y) => In(x, y) ? map[At(x, y)] : CustomStage.Empty;

    public Vector3Int Spawn(int slot)
    {
        int cell = Stage.spawns[Mathf.Clamp(slot, 0, 5)];
        return new Vector3Int(cell % W, cell / W, 0);
    }

    // Every cell a piece covers when its center or only cell is at x, y.
    public static void Footprint(char symbol, int x, int y, List<Vector2Int> result)
    {
        result.Clear();
        var item = StageGimmick.Find(symbol);
        if (item != null && item.large)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                result.Add(new Vector2Int(x + dx, y + dy));
            if (symbol == StageGimmick.Boiler) result.Add(new Vector2Int(x, y + 2));
            return;
        }
        result.Add(new Vector2Int(x, y));
        if (item == null || !item.HasEnds) return;
        var side = item.facing % 2 == 0 ? Vector2Int.right : Vector2Int.up;
        result.Add(new Vector2Int(x, y) + side);
        result.Add(new Vector2Int(x, y) - side);
    }

    public static bool Fits(char symbol, int x, int y)
    {
        var cells = new List<Vector2Int>(10);
        Footprint(symbol, x, y, cells);
        foreach (var cell in cells) if (!In(cell.x, cell.y)) return false;
        return true;
    }

    void ReadCells()
    {
        for (int i = 0; i < map.Length; i++)
        {
            map[i] = CustomStage.Empty;
            solid[i] = Stage.wallCells[i] != CustomStage.Empty;
        }

        var cells = new List<Vector2Int>(10);
        var counts = new Dictionary<char, int>();
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            char symbol = Stage.gimmicks[At(x, y)];
            var item = StageGimmick.Find(symbol);
            if (item == null) continue;
            bool roof = symbol is StageGimmick.BushClosed or StageGimmick.BushOpen;
            if (!roof && !item.solid && solid[At(x, y)]) continue;
            Footprint(symbol, x, y, cells);
            bool fits = true;
            // Two currents may share a wheel, and two shocks a pole.
            bool Shares(Vector2Int cell) => item.HasEnds && cell != new Vector2Int(x, y) && wheel[At(cell.x, cell.y)] == item.key;
            foreach (var cell in cells) fits &= In(cell.x, cell.y) && (roof || !footprint[At(cell.x, cell.y)] || Shares(cell));
            if (!fits)
            {
                issues.Add(new StageIssue("NoRoom", At(x, y), item.key));
                continue;
            }
            counts.TryGetValue(symbol, out int count);
            if (item.limit > 0 && count >= item.limit)
            {
                issues.Add(new StageIssue("TooMany", At(x, y), item.key));
                continue;
            }
            counts[symbol] = count + 1;
            map[At(x, y)] = symbol;
            if (roof) continue;

            foreach (var cell in cells)
            {
                int index = At(cell.x, cell.y);
                footprint[index] = true;
                wheel[index] = item.HasEnds && cell != new Vector2Int(x, y) ? item.key : null;
                reserved[index] = true;
                solid[index] = item.HasEnds ? cell != new Vector2Int(x, y)
                    : symbol == StageGimmick.Igloo ? cell.x != x && cell.y != y // Only its corners.
                    : item.large ? cell.y != y + 2 : item.solid;
            }
            // Keep the way in and out of the pieces people step on.
            if (item.key is "Spring" or "Springboard" or "PortalBlue" or "PortalRed" or "PortalGreen" or "Geyser" or "Station" or "RailButton" or "Current" or "Shock" or "Igloo")
                foreach (var step in Around)
                    if (In(x + step.x, y + step.y)) reserved[At(x + step.x, y + step.y)] = true;
            // The worm bites two cells away from the center of its pyramid.
            if (symbol == StageGimmick.Pyramid)
                foreach (var step in Around)
                    if (In(x + 2 * step.x, y + 2 * step.y)) reserved[At(x + 2 * step.x, y + 2 * step.y)] = true;
        }

        // A snowball needs its block. A large piece of an older stage may stand there.
        for (int x = 0; x < W; x++)
            if (map[x] == StageGimmick.SnowBall && !IsFixedBlock(x)) map[x] = CustomStage.Empty;

        // A lone portal has nowhere to go.
        foreach (char portal in new[] { StageGimmick.PortalBlue, StageGimmick.PortalRed, StageGimmick.PortalGreen })
            if (counts.TryGetValue(portal, out int count) && count == 1)
            {
                int cell = Array.IndexOf(map, portal);
                map[cell] = CustomStage.Empty;
                issues.Add(new StageIssue("LonePortal", cell));
            }

        for (int i = 0; i < map.Length; i++)
        {
            char block = Stage.blockCells[i];
            if (block == CustomStage.Clear) reserved[i] = true;
        }
    }

    // Columns and rows that go on through the border to the other side.
    readonly List<int> openColumns = new(), openRows = new();
    public IReadOnlyList<int> OpenColumns => openColumns;
    public IReadOnlyList<int> OpenRows => openRows;

    void ReadPassages()
    {
        for (int i = 0; i < map.Length; i++)
        {
            bool across = map[i] == StageGimmick.PassageAcross;
            if (!across && map[i] != StageGimmick.PassageUpright) continue;
            int line = across ? i / W : i % W;
            var open = across ? openRows : openColumns;
            if (open.Contains(line)) continue;
            int first = across ? At(0, line) : At(line, 0), last = across ? At(W - 1, line) : At(line, H - 1);
            // The ropes of arena 11 throw everybody back before the border.
            if (solid[first] || solid[last] || Stage.frame == "11")
            {
                map[i] = CustomStage.Empty;
                issues.Add(new StageIssue("PassageBlocked", i));
                continue;
            }
            reserved[first] = reserved[last] = true;
            open.Add(line);
        }
    }

    // Every boiler lights the longest walk along the fuse beside it. They all burn at once.
    void TraceFuse()
    {
        var cells = new List<Vector2Int>();
        var boilers = new List<Vector2Int>();
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            if (map[At(x, y)] == StageGimmick.Fuse) cells.Add(new Vector2Int(x, y));
            if (map[At(x, y)] == StageGimmick.Boiler) boilers.Add(new Vector2Int(x, y));
        }
        if (boilers.Count > 0 && cells.Count < 2) issues.Add(new StageIssue("BoilerNoFuse", At(boilers[0].x, boilers[0].y)));
        if (cells.Count == 0) return;
        if (boilers.Count == 0)
        {
            issues.Add(new StageIssue("FuseNoBoiler", At(cells[0].x, cells[0].y)));
            foreach (var cell in cells) map[At(cell.x, cell.y)] = CustomStage.Empty;
            return;
        }

        bool Beside(Vector2Int cell, Vector2Int boiler)
        {
            foreach (var step in Around)
                if (Mathf.Max(Mathf.Abs(cell.x + step.x - boiler.x), Mathf.Abs(cell.y + step.y - boiler.y)) <= 1) return true;
            return false;
        }
        void Light(Predicate<Vector2Int> from)
        {
            List<Vector2Int> best = null;
            int bestScore = int.MinValue;
            foreach (var start in cells)
            {
                if (IsFuse(start) || !from(start)) continue;
                int joins = 0;
                foreach (var step in Around) if (Is(start + step, StageGimmick.Fuse)) joins++;
                var walk = Walk(start, StageGimmick.Fuse, 26);
                int score = 4 * walk.Count + (joins == 1 ? 2 : 0);
                if (score <= bestScore) continue;
                bestScore = score;
                best = walk;
            }
            if (best != null && best.Count > 1) fuses.Add(best);
        }
        foreach (var boiler in boilers) Light(cell => Beside(cell, boiler));
        // A fuse that touches none still burns with the boilers.
        if (fuses.Count == 0) Light(_ => true);
        bool told = false;
        foreach (var cell in cells)
        {
            if (IsFuse(cell)) continue;
            map[At(cell.x, cell.y)] = CustomStage.Empty;
            if (!told && cells.Count > 1) issues.Add(new StageIssue("FuseLoose", At(cell.x, cell.y)));
            told = true;
        }
    }

    bool IsFuse(Vector2Int cell)
    {
        foreach (var route in fuses) if (route.Contains(cell)) return true;
        return false;
    }

    // Two routes never join, even side by side: the cell before and the one after.
    public bool FuseJoins(Vector2Int a, Vector2Int b)
    {
        foreach (var route in fuses)
        {
            int here = route.IndexOf(a), there = route.IndexOf(b);
            if (here >= 0) return there >= 0 && Math.Abs(here - there) == 1;
        }
        return Stage.gimmicks[At(b.x, b.y)] == StageGimmick.Fuse;
    }

    bool Is(Vector2Int cell, char symbol) => In(cell.x, cell.y) && map[At(cell.x, cell.y)] == symbol;

    List<Vector2Int> Walk(Vector2Int start, char symbol, int limit)
    {
        var path = new List<Vector2Int> { start };
        var heading = Vector2Int.zero;
        while (path.Count < limit)
        {
            var here = path[^1];
            var next = here;
            if (heading != Vector2Int.zero && Open(here + heading)) next = here + heading;
            else
                foreach (var step in Around)
                    if (Open(here + step)) { next = here + step; break; }
            if (next == here) break;
            heading = next - here;
            path.Add(next);
        }
        return path;

        bool Open(Vector2Int cell) => Is(cell, symbol) && !path.Contains(cell) && !IsFuse(cell);
    }

    void TraceRails()
    {
        int station = Array.IndexOf(map, StageGimmick.Station);
        int rail = Array.IndexOf(map, StageGimmick.Rail);
        button = Array.IndexOf(map, StageGimmick.RailButton);
        if (station < 0)
        {
            if (rail >= 0) issues.Add(new StageIssue("RailNoStation", rail));
            ClearRails();
            return;
        }

        var start = new Vector2Int(station % W, station / W);
        TraceTunnels(start);
        if (HasTunnels)
        {
            if (button >= 0) { issues.Add(new StageIssue("ButtonNoFork", button)); map[button] = CustomStage.Empty; button = -1; }
            foreach (var route in tunnels) mainRoute.AddRange(route);
            DropLooseRails();
            return;
        }
        // Carts take the longest way. On a closed track they leave to the right, as on the original one.
        var ride = new List<Vector2Int>();
        foreach (int direction in new[] { 1, 2, 3, 0 })
        {
            if (!Is(start + Around[direction], StageGimmick.Rail)) continue;
            Ride(start, start + Around[direction], ride, -1, default);
            if (ride.Count <= mainRoute.Count) continue;
            mainRoute.Clear();
            mainRoute.AddRange(ride);
        }
        if (mainRoute.Count < 3)
        {
            issues.Add(new StageIssue("StationNoRail", station));
            ClearRails();
            return;
        }

        // The first fork is the one the button switches.
        for (int i = 1; i < mainRoute.Count - 1 && fork < 0; i++)
            foreach (var step in Around)
            {
                var other = mainRoute[i] + step;
                if (!Is(other, StageGimmick.Rail) || mainRoute.Contains(other)) continue;
                Ride(start, mainRoute[1], branchRoute, i, other);
                fork = At(mainRoute[i].x, mainRoute[i].y);
                break;
            }
        if (fork >= 0 && button < 0) issues.Add(new StageIssue("ForkNoButton", fork));
        if (fork < 0 && button >= 0) issues.Add(new StageIssue("ButtonNoFork", button));
        if (fork < 0 || button < 0)
        {
            branchRoute.Clear();
            fork = -1;
            if (button >= 0) map[button] = CustomStage.Empty;
            button = -1;
        }

        DropLooseRails();
    }

    void DropLooseRails()
    {
        for (int i = 0; i < map.Length; i++)
        {
            if (map[i] != StageGimmick.Rail) continue;
            var cell = new Vector2Int(i % W, i / W);
            if (mainRoute.Contains(cell) || branchRoute.Contains(cell)) continue;
            map[i] = CustomStage.Empty;
            if (!issues.Exists(issue => issue.key is "RailLoose" or "ForkNoButton")) issues.Add(new StageIssue("RailLoose", i));
        }
    }

    // Tracks that end in a tunnel. The cart goes into one and comes out of another.
    public bool HasTunnels => tunnels.Count > 1;
    public IReadOnlyList<IReadOnlyList<Vector2Int>> Tunnels => tunnels; // From the stop to the tunnel. The first one has the cart.

    // Follows the rails from a tunnel to the station or to an open end, going straight when it can.
    List<Vector2Int> FindTrack(Vector2Int mouth, Vector2Int station, HashSet<Vector2Int> used)
    {
        var route = new List<Vector2Int> { mouth };
        var best = new List<Vector2Int>();
        int bestScore = int.MinValue, steps = 0;
        void Go(Vector2Int heading)
        {
            var here = route[^1];
            bool end = true;
            if (here != station)
                for (int i = -1; i < 4; i++)
                {
                    var side = i < 0 ? heading : Around[i];
                    if (side == Vector2Int.zero || i >= 0 && side == heading) continue;
                    var next = here + side;
                    if (!Is(next, StageGimmick.Rail) && next != station || used.Contains(next) || route.Contains(next)) continue;
                    end = false;
                    if (++steps > 2000) break; // A whole floor of rails has too many ways to try.
                    route.Add(next);
                    Go(side);
                    route.RemoveAt(route.Count - 1);
                }
            if (!end) return;
            // Stopping in front of another tunnel would block it.
            int score = here == station ? 1000 : route.Count;
            foreach (var side in Around) if (here + side != mouth && Is(here + side, StageGimmick.Tunnel)) score -= 50;
            if (score <= bestScore) return;
            bestScore = score;
            best = new List<Vector2Int>(route);
        }
        Go(Vector2Int.zero);
        return best;
    }

    void TraceTunnels(Vector2Int station)
    {
        var used = new HashSet<Vector2Int>();
        for (int i = 0; i < map.Length; i++)
        {
            if (map[i] != StageGimmick.Tunnel) continue;
            var mouth = new Vector2Int(i % W, i / W);
            var best = FindTrack(mouth, station, used);
            if (best.Count < 3) { issues.Add(new StageIssue("TunnelNoRail", i)); map[i] = CustomStage.Empty; continue; }
            foreach (var cell in best) used.Add(cell);
            best.Reverse();
            if (best[0] == station) tunnels.Insert(0, best); else tunnels.Add(best);
        }
        if (HasTunnels && tunnels[0][0] == station) return;
        int lonely = Array.IndexOf(map, StageGimmick.Tunnel);
        if (tunnels.Count > 0) issues.Add(new StageIssue(HasTunnels ? "TunnelNoStation" : "TunnelAlone", lonely));
        tunnels.Clear();
        for (int i = 0; i < map.Length; i++) if (map[i] == StageGimmick.Tunnel) map[i] = CustomStage.Empty;
    }

    void ClearRails()
    {
        mainRoute.Clear();
        for (int i = 0; i < map.Length; i++)
            if (map[i] is StageGimmick.Rail or StageGimmick.RailButton or StageGimmick.Station or StageGimmick.Tunnel) map[i] = CustomStage.Empty;
        button = -1;
    }

    void Ride(Vector2Int start, Vector2Int second, List<Vector2Int> route, int turnAt, Vector2Int turnTo)
    {
        route.Clear();
        route.Add(start);
        route.Add(second);
        while (route.Count < CustomStage.Cells)
        {
            var here = route[^1];
            var heading = here - route[^2];
            if (turnAt == route.Count - 1) { route.Add(turnTo); continue; }
            if (route.Count > 3 && (here - start).sqrMagnitude == 1) { route.Add(start); return; }
            var next = here;
            if (Is(here + heading, StageGimmick.Rail) && !route.Contains(here + heading)) next = here + heading;
            else
                foreach (var step in Around)
                    if (Is(here + step, StageGimmick.Rail) && !route.Contains(here + step)) { next = here + step; break; }
            if (next == here) return;
            route.Add(next);
        }
    }

    public IReadOnlyList<Vector2Int> RailRoute(bool diverted) => diverted && branchRoute.Count > 0 ? branchRoute : mainRoute;
    public bool HasRailButton => button >= 0;
    public Vector2Int RailButton => new(button % W, button / W);
    public bool IsRailJunction(int x, int y) => In(x, y) && At(x, y) == fork;

    IReadOnlyList<Vector2Int> RouteAt(Vector2Int cell, bool diverted, out int index)
    {
        foreach (var one in tunnels) if ((index = IndexOf(one, cell)) >= 0) return one;
        var route = RailRoute(diverted);
        index = IndexOf(route, cell);
        if (index >= 0) return route;
        route = RailRoute(!diverted);
        index = IndexOf(route, cell);
        return route;
    }

    static int IndexOf(IReadOnlyList<Vector2Int> route, Vector2Int cell)
    {
        for (int i = 0; i < route.Count; i++) if (route[i] == cell) return i;
        return -1;
    }

    // Same palette as BattleArenaLayout.RailTile.
    public int RailTile(int x, int y, bool diverted)
    {
        if (Gimmick(x, y) == StageGimmick.Tunnel) return 13;
        if (Gimmick(x, y) is not (StageGimmick.Rail or StageGimmick.Station)) return -1;
        var route = RouteAt(new Vector2Int(x, y), diverted, out int i);
        if (i < 0) return -1;
        bool loop = route[0] == route[^1];
        var ahead = i < route.Count - 1 ? route[i + 1] - route[i] : Vector2Int.zero;
        var behind = i > 0 ? route[i - 1] - route[i] : loop ? route[^2] - route[i] : Vector2Int.zero;
        if (ahead == Vector2Int.zero || behind == Vector2Int.zero)
        {
            var only = ahead + behind;
            return only.x < 0 ? 7 : only.y < 0 ? 8 : only.x > 0 ? 9 : 10;
        }
        bool east = ahead.x > 0 || behind.x > 0, west = ahead.x < 0 || behind.x < 0;
        bool north = ahead.y < 0 || behind.y < 0;
        if (east && west) return i == 0 ? 0 : 2;
        if (east) return north ? 3 : 5;
        if (west) return north ? 4 : 6;
        return 1;
    }

    public char RailHeading(int x, int y, bool diverted)
    {
        var route = RouteAt(new Vector2Int(x, y), diverted, out int i);
        if (i < 0) return CustomStage.Empty;
        var step = i < route.Count - 1 ? route[i + 1] - route[i] : route[i] - route[i - 1];
        return Heading[Array.IndexOf(Around, step)];
    }

    // Where the cart drops its rider. The cell past the stop, or the nearest open one.
    public Vector2Int RailExit(bool diverted, bool returning)
    {
        var route = RailRoute(diverted);
        bool loop = route[0] == route[^1];
        var end = returning && !loop ? route[0] : route[^1];
        return ExitBeside(end, end - (returning && !loop ? route[1] : route[^2]));
    }

    public Vector2Int ExitBeside(Vector2Int end, Vector2Int heading)
    {
        Vector2Int best = end;
        int bestScore = int.MinValue;
        foreach (var step in Around)
        {
            var cell = end + step;
            if (!In(cell.x, cell.y) || IsWall(cell.x, cell.y)) continue;
            int score = (step == heading ? 2 : 0) + (Gimmick(cell.x, cell.y) == CustomStage.Empty ? 4 : 0) - (IsFixedBlock(At(cell.x, cell.y)) ? 8 : 0);
            if (score <= bestScore) continue;
            bestScore = score;
            best = cell;
        }
        return best;
    }

    void ReadMechanics()
    {
        foreach (char symbol in map)
        {
            var item = StageGimmick.Find(symbol);
            if (item != null) mechanics.Add(item.mechanic);
        }
        if (Stage.Has(CustomStage.Rule.FallingBombs)) mechanics.Add(2);
        if (Stage.Has(CustomStage.Rule.Tractors))
        {
            var lanes = new List<int>();
            for (int x = 0; x < W; x++)
            {
                bool open = true;
                for (int y = 0; y < H; y++) open &= !solid[At(x, y)];
                if (open) lanes.Add(x);
            }
            TractorLanes = lanes;
            if (lanes.Count > 0) mechanics.Add(17);
            else issues.Add(new StageIssue("NoLane", -1));
        }
        if (Stage.Has(CustomStage.Rule.Regrow)) mechanics.Add(16);
        if (Stage.frame == "11") mechanics.Add(11);
        if (Stage.Has(CustomStage.Effect.Night)) mechanics.Add(StageGimmick.Night);
        else if (Stage.Has(CustomStage.Effect.Darkness)) mechanics.Add(13);
        if (Stage.Has(CustomStage.Effect.Thunder) || Stage.Has(CustomStage.Effect.Wind) || Stage.Has(CustomStage.Rule.Quake) ||
            Stage.Has(CustomStage.Rule.FireGrows) || Stage.Has(CustomStage.Rule.Farewell) || Stage.Has(CustomStage.Rule.ItemRain))
            mechanics.Add(StageGimmick.Hazards);
        // Quicksand moves people with the same motor as the belts.
        if (mechanics.Contains(21)) mechanics.Add(5);
    }

    // An enemy stands on free ground. Random blocks never cover it.
    void PlaceEnemies()
    {
        if (!Stage.InAdventure) return;
        for (int i = 0; i < map.Length; i++)
        {
            if (Stage.enemies[i] == CustomStage.Empty) continue;
            if (solid[i] || IsFixedBlock(i)) { issues.Add(new StageIssue("EnemyInWall", i)); continue; }
            enemyCells.Add(i);
            reserved[i] = true;
        }
    }

    void CheckAdventure()
    {
        if (!Stage.InAdventure) return;
        var queue = new Queue<int>();
        for (int slot = 0; slot < CustomStage.BossStart; slot++)
        {
            int start = Stage.spawns[slot];
            if (solid[start] || reach[start]) continue;
            reach[start] = true;
            queue.Enqueue(start);
        }
        while (queue.Count > 0)
        {
            int cell = queue.Dequeue();
            foreach (var step in Around)
            {
                int x = cell % W + step.x, y = cell / W + step.y;
                if (openRows.Contains(y)) x = (x + W) % W;
                if (openColumns.Contains(x)) y = (y + H) % H;
                if (!In(x, y) || solid[At(x, y)] || reach[At(x, y)]) continue;
                reach[At(x, y)] = true;
                queue.Enqueue(At(x, y));
            }
        }

        if (Stage.boss == 0 && enemyCells.Count == 0) issues.Add(new StageIssue("NoEnemies", -1));
        bool far = false, near = false;
        foreach (int cell in enemyCells)
        {
            if (!far && !reach[cell]) { issues.Add(new StageIssue("EnemyFar", cell)); far = true; }
            for (int slot = 0; slot < CustomStage.BossStart && !near; slot++)
            {
                int start = Stage.spawns[slot];
                if (Mathf.Abs(start % W - cell % W) + Mathf.Abs(start / W - cell / W) > 2) continue;
                issues.Add(new StageIssue("EnemyNear", cell, (slot + 1).ToString()));
                near = true;
            }
        }
        if (Stage.portal >= 0 && !Reaches(Stage.portal % W, Stage.portal / W)) issues.Add(new StageIssue("PortalFar", Stage.portal));
    }

    // Finds the closest cell a bomb left at the start cannot reach, for every player. Where there is none,
    // the first bomb may go to a cell the player walks to: in a corner, one step aside and back around it.
    void ReserveSpawns()
    {
        var parent = new int[CustomStage.Cells];
        var walk = new int[CustomStage.Cells];
        var queue = new Queue<int>();
        var walked = new List<int>();
        for (int slot = 0; slot < Stage.Starts; slot++)
        {
            // The big bosses fly over everything.
            if (slot == CustomStage.BossStart && Stage.InAdventure && StageBoss.IsGiant(Stage.boss)) break;
            int start = Stage.spawns[slot];
            int sx = start % W, sy = start / W;
            if (solid[start]) { issues.Add(new StageIssue("SpawnInWall", start, (slot + 1).ToString())); continue; }
            Reserve(start);
            // Random blocks keep away from the player. A block the author put there stays.
            foreach (var step in Around)
                if (In(sx + step.x, sy + step.y) && At(sx + step.x, sy + step.y) is var beside && !solid[beside] && !IsFixedBlock(beside)) Reserve(beside);

            int bomb = start, goal = Escape(start);
            if (goal < 0)
            {
                Array.Copy(parent, walk, walk.Length);
                var steps = walked.ToArray();
                for (int i = 1; i < steps.Length && goal < 0; i++) goal = Escape(bomb = steps[i]);
            }
            if (goal < 0) { issues.Add(new StageIssue("SpawnTrapped", start, (slot + 1).ToString())); continue; }
            for (int cell = goal; cell != bomb; cell = parent[cell]) Reserve(cell);
            for (int cell = bomb; cell != start; cell = walk[cell]) Reserve(cell);
        }

        ReserveExits();

        void Reserve(int cell) => reserved[cell] = safe[cell] = true;

        // The closest cell the bomb cannot reach, or -1. The way there is in parent.
        int Escape(int bomb)
        {
            int bx = bomb % W, by = bomb / W;
            Array.Fill(parent, -1);
            queue.Clear();
            walked.Clear();
            parent[bomb] = bomb;
            queue.Enqueue(bomb);
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                walked.Add(cell);
                int x = cell % W, y = cell / W;
                if (cell != bomb && !Exposed(bx, by, x, y)) return cell;
                // Prefer the middle of the arena so that paths do not hug the border.
                int right = bx <= W / 2 ? 1 : -1, down = by <= H / 2 ? 1 : -1;
                foreach (var step in new[] { new Vector2Int(right, 0), new(0, down), new(-right, 0), new(0, -down) })
                {
                    int nx = x + step.x, ny = y + step.y;
                    if (!In(nx, ny)) continue;
                    int next = At(nx, ny);
                    if (parent[next] >= 0 || solid[next] || IsFixedBlock(next)) continue;
                    parent[next] = cell;
                    queue.Enqueue(next);
                }
            }
            return -1;
        }
    }

    // Whoever leaves the cart needs a free cell to land on.
    void ReserveExits()
    {
        if (mainRoute.Count == 0) return;
        void Reserve(Vector2Int exit)
        {
            reserved[At(exit.x, exit.y)] = true;
            if (IsFixedBlock(At(exit.x, exit.y))) safe[At(exit.x, exit.y)] = true;
        }
        if (HasTunnels)
            foreach (var track in tunnels) Reserve(ExitBeside(track[0], track[0] - track[1]));
        else
            for (int way = 0; way < 4; way++) Reserve(RailExit((way & 1) > 0, way > 1));
    }

    public bool IsFixedBlock(int cell) => !solid[cell] &&
        (Stage.blockCells[cell] is not (CustomStage.Empty or CustomStage.Clear) || StageGimmick.IsBlock(map[cell]));

    // Would the largest blast from one cell reach the other?
    bool Exposed(int ax, int ay, int bx, int by)
    {
        if (ax != bx && ay != by) return false;
        int dx = Math.Sign(bx - ax), dy = Math.Sign(by - ay);
        bool around = ay == by && openRows.Contains(ay) || ax == bx && openColumns.Contains(ax);
        return Burns(dx, dy) || around && Burns(-dx, -dy);

        bool Burns(int stepX, int stepY)
        {
            for (int x = (ax + stepX + W) % W, y = (ay + stepY + H) % H; x != bx || y != by; x = (x + stepX + W) % W, y = (y + stepY + H) % H)
                if (solid[At(x, y)] && map[At(x, y)] != StageGimmick.Grate) return false;
            return true;
        }
    }

    // The cells that receive a random block. They change with the seed of each round.
    public List<Vector3Int> PlacementCells(int seed)
    {
        var cells = new List<Vector3Int>();
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            int cell = At(x, y);
            if (!solid[cell] && !reserved[cell] && Stage.blockCells[cell] == CustomStage.Empty) cells.Add(new Vector3Int(x, y, 0));
        }
        int amount = Mathf.RoundToInt(cells.Count * Stage.density / 100f);
        // Every cell draws its own number, so an edit in one place does not shuffle the others.
        var numbers = new uint[CustomStage.Cells];
        foreach (var cell in cells)
        {
            uint mix = unchecked((uint)seed * 2654435761u ^ (uint)(At(cell.x, cell.y) + 1) * 3266489917u);
            mix = unchecked((mix ^ mix >> 15) * 2246822519u);
            mix = unchecked((mix ^ mix >> 13) * 3266489917u);
            numbers[At(cell.x, cell.y)] = mix ^ mix >> 16;
        }
        cells.Sort((a, b) =>
        {
            int one = At(a.x, a.y), other = At(b.x, b.y);
            int order = numbers[one].CompareTo(numbers[other]);
            return order != 0 ? order : one.CompareTo(other);
        });
        cells.RemoveRange(amount, cells.Count - amount);
        return cells;
    }

    // Translates the stage into the mask a battle arena already understands.
    internal string[] Rows(int stage)
    {
        if (rows.TryGetValue(stage, out var cached)) return cached;
        var result = new string[H];
        var line = new char[W];
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++) line[x] = Translate(stage, x, y);
            result[y] = new string(line);
        }
        rows.Add(stage, result);
        return result;
    }

    char Translate(int stage, int x, int y)
    {
        char symbol = map[At(x, y)];
        int turn;
        switch (stage)
        {
            case 3: return symbol == StageGimmick.Powder ? (char)('A' + PowderShape(x, y)) : '.';
            case 4: return symbol == StageGimmick.Spring ? 'S' : '.';
            case 5: return StageGimmick.Belts.IndexOf(symbol) >= 0 || symbol is StageGimmick.BeltReverse or StageGimmick.BeltSpeed ? symbol : '.';
            case 6:
                if ((turn = StageGimmick.Arrows.IndexOf(symbol)) >= 0) return Heading[turn];
                return (turn = StageGimmick.Spinners.IndexOf(symbol)) >= 0 ? "URDL"[turn] : '.';
            case 7: return symbol switch
            {
                StageGimmick.PortalBlue => 'B',
                StageGimmick.PortalRed => 'R',
                StageGimmick.PortalGreen => 'G',
                _ => '.'
            };
            case 8: return symbol is StageGimmick.BushClosed or StageGimmick.BushOpen ? symbol : '.';
            case 9: return symbol == StageGimmick.RailButton ? 'B' : '.';
            case 13: return symbol == StageGimmick.Switch ? '!' : '.';
            case 14:
                if ((turn = StageGimmick.Magnets.IndexOf(symbol)) >= 0) return Heading[turn];
                return symbol == StageGimmick.Dynamite ? 'D' : symbol == StageGimmick.PowerGround ? 'F' : '.';
            case 15: return symbol == StageGimmick.Grate ? 'O' : '.';
            case 18:
                if (y > 0 && map[At(x, y - 1)] == StageGimmick.Boiler) return 'O'; // The door is the bottom row.
                if (IsBoilerDoor(x, y)) return '!';
                foreach (var route in fuses)
                    if ((turn = route.IndexOf(new Vector2Int(x, y))) >= 0) return (char)('a' + turn);
                return '.';
            case 19: return symbol == StageGimmick.Volcano ? 'O' : '.';
            case 20:
                if ((turn = StageGimmick.Currents.IndexOf(symbol)) >= 0) return Heading[turn];
                return symbol is StageGimmick.Geyser or StageGimmick.Coral ? symbol : '.';
            case 21:
                if ((turn = StageGimmick.Sands.IndexOf(symbol)) >= 0) return Heading[turn];
                return symbol == StageGimmick.Pyramid ? 'W' : '.';
            default: return '.';
        }
    }

    // Which powder drawing joins the neighbors. See BattleArenaLayout.PowderZone.
    public int PowderShape(int x, int y)
    {
        bool up = Gimmick(x, y - 1) == StageGimmick.Powder, down = Gimmick(x, y + 1) == StageGimmick.Powder;
        bool left = Gimmick(x - 1, y) == StageGimmick.Powder, right = Gimmick(x + 1, y) == StageGimmick.Powder;
        int joins = (up ? 1 : 0) + (down ? 1 : 0) + (left ? 1 : 0) + (right ? 1 : 0);
        if (joins == 4) return 12;
        if (joins == 3) return !up ? 8 : !right ? 9 : !down ? 10 : 11;
        if (right && down) return 4;
        if (left && down) return 5;
        if (left && up) return 6;
        if (right && up) return 7;
        return up || down ? 2 : 0;
    }
}

// Something the player may want to fix. Broken pieces are ignored in battle.
public readonly struct StageIssue
{
    public readonly string key, detail;
    public readonly int cell;
    public StageIssue(string key, int cell, string detail = "") { this.key = key; this.cell = cell; this.detail = detail; }
    public bool Blocking => key is "SpawnInWall" or "SpawnTrapped";
}
