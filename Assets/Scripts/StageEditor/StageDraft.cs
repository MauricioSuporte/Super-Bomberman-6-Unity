using System;
using System.Collections.Generic;
using UnityEngine;

public enum StageLayer { Ground, Wall, Block, Gimmick, Start, Enemy }

[Flags] public enum StageMirror { None = 0, Sideways = 1, Upright = 2, Both = 3 }

public enum StageEdit { Unchanged, Changed, StartInTheWay, NoRoom, Limit, EnemyLimit }

// What the next click places. An empty tile means the default tile of the stage.
public struct StageBrush
{
    public StageLayer layer;
    public string tile;
    public char symbol; // Gimmick, or the clear marker on the block layer.
    public char turn;
    public int start;

    public static StageBrush Of(StageLayer layer, string tile = null) => new() { layer = layer, tile = tile, turn = '0' };
    public static StageBrush Of(char gimmick) => new() { layer = StageLayer.Gimmick, symbol = gimmick, turn = '0' };

    public bool Same(StageBrush other) => layer == other.layer && tile == other.tile && symbol == other.symbol && turn == other.turn && start == other.start;
}

// The stage on the workbench. Every tool of the editor ends up here, so the rules
// about what may stand where live in one place and undo covers all of them.
public sealed class StageDraft
{
    const int W = CustomStage.Width, H = CustomStage.Height, MaxHistory = 80;
    public const int Portal = 6; // Moves like the flags of the players.

    readonly List<CustomStage> undo = new(), redo = new();
    readonly List<Vector2Int> cells = new(10), others = new(10);
    CustomStage before;
    int depth, dirtyVersion = -1;
    bool dirty;
    CustomLayout layout;
    string saved;

    public CustomStage Stage { get; private set; }
    public StageMirror Mirror { get; set; }
    public int Version { get; private set; }
    public CustomLayout Layout => layout ??= new CustomLayout(Stage);
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public bool Dirty
    {
        get
        {
            if (dirtyVersion == Version) return dirty;
            dirtyVersion = Version;
            return dirty = saved != Content();
        }
    }

    public StageDraft(CustomStage stage, bool unsaved = false)
    {
        Stage = stage.Copy();
        saved = unsaved ? "" : Content();
    }

    string Content()
    {
        long modified = Stage.modified;
        Stage.modified = 0;
        string text = Stage.ToJson();
        Stage.modified = modified;
        return text;
    }

    public void MarkSaved()
    {
        saved = Content();
        dirtyVersion = -1;
    }

    void Touch()
    {
        Stage.SettleSnowBalls();
        layout = null;
        Version++;
    }

    // ----- History -----

    // Forgets the open step, as if it never began.
    public void Cancel()
    {
        if (depth == 0) return;
        Stage = before;
        before = null;
        depth = 0;
        Touch();
    }

    // One stroke of the brush is one step back, however many cells it covers.
    // Steps may be nested. Only the outermost one lands in the history.
    public void Begin()
    {
        if (depth++ == 0) before = Stage.Copy();
    }

    public bool End()
    {
        if (depth == 0 || --depth > 0) return false;
        bool changed = before.ToJson() != Stage.ToJson();
        if (changed)
        {
            undo.Add(before);
            if (undo.Count > MaxHistory) undo.RemoveAt(0);
            redo.Clear();
        }
        before = null;
        return changed;
    }

    public bool Change(Action<CustomStage> edit)
    {
        Begin();
        edit(Stage);
        Stage.Normalize();
        Touch();
        return End();
    }

    public bool Undo() => Step(undo, redo);
    public bool Redo() => Step(redo, undo);

    bool Step(List<CustomStage> from, List<CustomStage> to)
    {
        while (depth > 0) End();
        if (from.Count == 0) return false;
        to.Add(Stage);
        Stage = from[^1];
        from.RemoveAt(from.Count - 1);
        Touch();
        return true;
    }

    // ----- Turns -----

    // Turns are stored as 0-3 clockwise, plus 4 for a tile that was mirrored first.
    public static char Turned(char turn, int quarters)
    {
        int value = turn - '0';
        return (char)('0' + (value & 4) + (((value & 3) + quarters) % 4 + 4) % 4);
    }

    public static char Mirrored(char turn, bool sideways)
    {
        int value = turn - '0', angle = (4 - (value & 3) + (sideways ? 0 : 2)) % 4;
        return (char)('0' + ((value & 4) ^ 4) + angle);
    }

    static StageBrush Reflect(StageBrush brush, bool sideways)
    {
        if (brush.layer == StageLayer.Gimmick) brush.symbol = StageGimmick.Find(brush.symbol)?.Mirrored(sideways) ?? brush.symbol;
        // Light falls from one side on every pillar. Only mirror art the player already turned.
        else if (brush.turn != '0') brush.turn = Mirrored(brush.turn, sideways);
        return brush;
    }

    // ----- Painting -----

    public StageEdit Paint(StageBrush brush, int x, int y)
    {
        var result = Place(brush, x, y);
        if (brush.layer == StageLayer.Start) return result;
        ForMirrors(x, y, (a, b, sideways, upright) =>
        {
            var copy = brush;
            if (sideways) copy = Reflect(copy, true);
            if (upright) copy = Reflect(copy, false);
            var other = Place(copy, a, b);
            if (result == StageEdit.Unchanged) result = other;
        });
        return result;
    }

    public StageEdit Erase(int x, int y, Predicate<StageLayer> shown = null)
    {
        var result = Remove(x, y, shown);
        ForMirrors(x, y, (a, b, _, _) => { if (Remove(a, b, shown) == StageEdit.Changed) result = StageEdit.Changed; });
        return result;
    }

    void ForMirrors(int x, int y, Action<int, int, bool, bool> visit)
    {
        bool sideways = (Mirror & StageMirror.Sideways) != 0 && x != W - 1 - x, upright = (Mirror & StageMirror.Upright) != 0 && y != H - 1 - y;
        if (sideways) visit(W - 1 - x, y, true, false);
        if (upright) visit(x, H - 1 - y, false, true);
        if (sideways && upright) visit(W - 1 - x, H - 1 - y, true, true);
    }

    StageEdit Place(StageBrush brush, int x, int y)
    {
        if (!CustomStage.InBounds(x, y)) return StageEdit.Unchanged;
        int cell = CustomStage.Index(x, y);
        string ground = Stage.groundCells, groundTurns = Stage.groundTurns, walls = Stage.wallCells, wallTurns = Stage.wallTurns;
        string blocks = Stage.blockCells, gimmicks = Stage.gimmicks, enemies = Stage.enemies;
        switch (brush.layer)
        {
            case StageLayer.Ground:
                Stage.groundCells = CustomStage.Set(Stage.groundCells, cell, Override(brush.tile, Stage.ground, CustomStage.Empty));
                Stage.groundTurns = CustomStage.Set(Stage.groundTurns, cell, brush.turn);
                break;
            case StageLayer.Wall:
                if (StartAt(cell) >= 0) return StageEdit.StartInTheWay;
                RemovePieces(x, y, OnFloor);
                Vacate(cell);
                Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, CustomStage.Empty);
                Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, Override(brush.tile, Stage.wall, CustomStage.Default));
                Stage.wallTurns = CustomStage.Set(Stage.wallTurns, cell, brush.turn);
                break;
            case StageLayer.Block:
                if (brush.symbol != CustomStage.Clear && StartAt(cell) >= 0) return StageEdit.StartInTheWay;
                RemovePieces(x, y, HitsBlock);
                if (brush.symbol != CustomStage.Clear) Stage.SetFoe(cell, null);
                Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, CustomStage.Empty);
                Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, brush.symbol == CustomStage.Clear
                    ? CustomStage.Clear : Override(brush.tile, Stage.block, CustomStage.Always));
                break;
            case StageLayer.Gimmick:
                var result = PlaceGimmick(brush.symbol, x, y);
                if (result != StageEdit.Changed) return result;
                break;
            case StageLayer.Start:
                return brush.start == Portal ? MovePortal(cell, x, y) : MoveStart(brush.start, x, y);
            case StageLayer.Enemy:
                if (!Stage.InAdventure || brush.tile == null) return StageEdit.Unchanged;
                if (StartAt(cell) >= 0) return StageEdit.StartInTheWay;
                if (Stage.enemies[cell] == CustomStage.Empty && Stage.EnemyCount >= CustomStage.MaxEnemies) return StageEdit.EnemyLimit;
                ClearSolids(x, y);
                Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, CustomStage.Empty);
                if (Stage.blockCells[cell] != CustomStage.Clear) Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, CustomStage.Empty);
                Stage.SetFoe(cell, brush.tile);
                break;
        }
        if (ground == Stage.groundCells && groundTurns == Stage.groundTurns && walls == Stage.wallCells &&
            wallTurns == Stage.wallTurns && blocks == Stage.blockCells && gimmicks == Stage.gimmicks && enemies == Stage.enemies) return StageEdit.Unchanged;
        Touch();
        return StageEdit.Changed;
    }

    // Nothing walks or opens inside of a wall.
    void Vacate(int cell)
    {
        Stage.SetFoe(cell, null);
        if (Stage.portal == cell) Stage.portal = -1;
    }

    // The way out hides under a block that is always there.
    StageEdit MovePortal(int cell, int x, int y)
    {
        if (!Stage.InAdventure || Stage.portal == cell) return StageEdit.Unchanged;
        if (StartAt(cell) >= 0) return StageEdit.StartInTheWay;
        Stage.portal = cell;
        Stage.SetFoe(cell, null);
        Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, CustomStage.Empty);
        ClearSolids(x, y);
        if (Stage.blockCells[cell] is CustomStage.Empty or CustomStage.Clear) Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, CustomStage.Always);
        Touch();
        return StageEdit.Changed;
    }

    char Override(string tile, string fallback, char symbol)
    {
        if (tile == null || tile == fallback) return symbol;
        char slot = Stage.Symbol(tile);
        return slot == CustomStage.Default ? symbol : slot;
    }

    StageEdit PlaceGimmick(char symbol, int x, int y)
    {
        var item = StageGimmick.Find(symbol);
        if (item == null) return StageEdit.Unchanged;
        bool snow = symbol == StageGimmick.SnowBall;
        if (snow) y = 0; // See CustomStage.SettleSnowBalls.
        if (snow && StartAt(x) >= 0) return StageEdit.StartInTheWay;
        // A passage belongs to the border. It goes to the closer end, and nothing solid may stay at the other one.
        if (item.key == "Passage")
        {
            if (symbol == StageGimmick.PassageUpright) y = y * 2 < H ? 0 : H - 1;
            else x = x * 2 < W ? 0 : W - 1;
            if (PassageAt(x, y, symbol) >= 0) return StageEdit.Unchanged;
            var (endX, endY) = symbol == StageGimmick.PassageUpright ? (x, H - 1 - y) : (W - 1 - x, y);
            int end = CustomStage.Index(endX, endY);
            RemovePieces(endX, endY, HitsSolid);
            Stage.wallCells = CustomStage.Set(Stage.wallCells, end, CustomStage.Empty);
        }
        if (!CustomLayout.Fits(symbol, x, y)) return StageEdit.NoRoom;
        int cell = CustomStage.Index(x, y);
        if (Stage.gimmicks[cell] == symbol && Stage.wallCells[cell] == CustomStage.Empty) return StageEdit.Unchanged;
        CustomLayout.Footprint(symbol, x, y, cells);
        bool roof = IsRoof(item);
        if (!roof)
            foreach (var part in cells)
                // Players may start on a floor piece, but not inside of a solid one.
                if (StartAt(CustomStage.Index(part.x, part.y)) >= 0 && (item.solid && symbol != StageGimmick.Igloo || StageGimmick.IsBlock(symbol) || part != new Vector2Int(x, y)))
                    return StageEdit.StartInTheWay;

        if (item.limit > 0)
        {
            int count = 0;
            foreach (char other in Stage.gimmicks) if (other == symbol) count++;
            if (count >= item.limit)
            {
                // There is one station and one switch. Placing it again moves it.
                if (item.limit > 1) return StageEdit.Limit;
                Stage.gimmicks = CustomStage.Set(Stage.gimmicks, Stage.gimmicks.IndexOf(symbol), CustomStage.Empty);
            }
        }

        foreach (var part in cells.ToArray())
        {
            if (roof) continue;
            // Two currents may share a wheel.
            bool isWheel = item.HasEnds && part != new Vector2Int(x, y);
            RemovePieces(part.x, part.y, (other, center) => OnFloor(other, center) && !(isWheel && !center && other.key == item.key));
            int index = CustomStage.Index(part.x, part.y);
            Stage.wallCells = CustomStage.Set(Stage.wallCells, index, CustomStage.Empty);
            Stage.blockCells = CustomStage.Set(Stage.blockCells, index, CustomStage.Empty);
            if (item.solid || isWheel || StageGimmick.IsBlock(symbol) || IsCorner(symbol, part - new Vector2Int(x, y))) Vacate(index);
        }
        Stage.gimmicks = CustomStage.Set(Stage.gimmicks, cell, symbol);
        return StageEdit.Changed;
    }

    // The cell with the passage of a border cell: itself or the opposite one. -1 without one.
    int PassageAt(int x, int y, char symbol)
    {
        if (symbol == StageGimmick.PassageUpright ? y != 0 && y != H - 1 : x != 0 && x != W - 1) return -1;
        int here = CustomStage.Index(x, y), there = symbol == StageGimmick.PassageUpright ? CustomStage.Index(x, H - 1 - y) : CustomStage.Index(W - 1 - x, y);
        return Stage.gimmicks[here] == symbol ? here : Stage.gimmicks[there] == symbol ? there : -1;
    }

    // Its arrow shows at both ends, so either one takes it away.
    bool RemovePassage(int x, int y)
    {
        int cell = Mathf.Max(PassageAt(x, y, StageGimmick.PassageUpright), PassageAt(x, y, StageGimmick.PassageAcross));
        if (cell < 0) return false;
        Stage.gimmicks = CustomStage.Set(Stage.gimmicks, cell, CustomStage.Empty);
        return true;
    }

    static bool HitsSolid(StageGimmick item, bool center) => !IsRoof(item) && (item.solid || item.HasEnds && !center);

    static bool IsRoof(StageGimmick item) => item.symbol is StageGimmick.BushOpen or StageGimmick.BushClosed;

    // Bushes hang above everything else, so nothing on the floor pushes them away.
    static bool OnFloor(StageGimmick item, bool center) => !IsRoof(item);
    static bool HitsBlock(StageGimmick item, bool center) => !IsRoof(item) &&
        (item.solid || StageGimmick.IsBlock(item.symbol) || item.HasEnds && !center);

    // An igloo stands on its corners. The rest of it is floor.
    static bool IsCorner(char symbol, Vector2Int part) => symbol == StageGimmick.Igloo && part.x != 0 && part.y != 0;

    // Makes room for somebody to stand on a cell.
    void ClearSolids(int x, int y)
    {
        RemovePieces(x, y, HitsBlock);
        for (int dy = -1; dy <= 1; dy += 2)
        for (int dx = -1; dx <= 1; dx += 2)
            if (CustomStage.InBounds(x + dx, y + dy) && Stage.gimmicks[CustomStage.Index(x + dx, y + dy)] == StageGimmick.Igloo)
                Stage.gimmicks = CustomStage.Set(Stage.gimmicks, CustomStage.Index(x + dx, y + dy), CustomStage.Empty);
    }

    // Takes away the pieces that cover a cell, wherever their centers are.
    bool RemovePieces(int x, int y, Func<StageGimmick, bool, bool> match)
    {
        bool removed = false;
        var point = new Vector2Int(x, y);
        for (int dy = -2; dy <= 2; dy++)
        for (int dx = -2; dx <= 2; dx++)
        {
            if (!CustomStage.InBounds(x + dx, y + dy)) continue;
            int cell = CustomStage.Index(x + dx, y + dy);
            var item = StageGimmick.Find(Stage.gimmicks[cell]);
            if (item == null || !match(item, dx == 0 && dy == 0)) continue;
            CustomLayout.Footprint(item.symbol, x + dx, y + dy, others);
            if (!others.Contains(point)) continue;
            Stage.gimmicks = CustomStage.Set(Stage.gimmicks, cell, CustomStage.Empty);
            removed = true;
        }
        return removed;
    }

    // Lifts the topmost thing off a cell: block, wall, gimmick and at last a floor override.
    StageEdit Remove(int x, int y, Predicate<StageLayer> shown)
    {
        if (!CustomStage.InBounds(x, y)) return StageEdit.Unchanged;
        bool Shown(StageLayer layer) => shown == null || shown(layer);
        int cell = CustomStage.Index(x, y);
        if (Shown(StageLayer.Enemy) && Stage.enemies[cell] != CustomStage.Empty) Stage.SetFoe(cell, null);
        else if (Shown(StageLayer.Block) && Stage.blockCells[cell] != CustomStage.Empty)
            Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, CustomStage.Empty);
        else if (Shown(StageLayer.Wall) && Stage.wallCells[cell] != CustomStage.Empty)
        {
            Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, CustomStage.Empty);
            Stage.wallTurns = CustomStage.Set(Stage.wallTurns, cell, '0');
        }
        else if (Shown(StageLayer.Gimmick) && (RemovePieces(x, y, (item, _) => IsRoof(item)) || RemovePieces(x, y, OnFloor) || RemovePassage(x, y))) { }
        else if (Shown(StageLayer.Start) && Stage.portal == cell) Stage.portal = -1;
        else if (Shown(StageLayer.Ground) && (Stage.groundCells[cell] != CustomStage.Empty || Stage.groundTurns[cell] != '0'))
        {
            Stage.groundCells = CustomStage.Set(Stage.groundCells, cell, CustomStage.Empty);
            Stage.groundTurns = CustomStage.Set(Stage.groundTurns, cell, '0');
        }
        else return StageEdit.Unchanged;
        Touch();
        return StageEdit.Changed;
    }

    // Only the flags that this kind of stage uses.
    public int StartAt(int cell) => Array.IndexOf(Stage.spawns, cell, 0, Stage.Starts);

    StageEdit MoveStart(int player, int x, int y)
    {
        int cell = CustomStage.Index(x, y), old = Stage.spawns[player];
        if (old == cell) return StageEdit.Unchanged;
        int other = Array.IndexOf(Stage.spawns, cell);
        if (other >= 0) Stage.spawns[other] = old; // Two players trade places.
        Stage.spawns[player] = cell;
        ClearSolids(x, y);
        Vacate(cell);
        Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, CustomStage.Empty);
        if (Stage.blockCells[cell] != CustomStage.Clear) Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, CustomStage.Empty);
        Touch();
        return StageEdit.Changed;
    }

    // ----- Eyedropper and buckets -----

    // The brush that would paint what is visible on a cell.
    public StageBrush Pick(int x, int y, Predicate<StageLayer> shown = null)
    {
        bool Shown(StageLayer layer) => shown == null || shown(layer);
        int cell = CustomStage.Index(x, y);
        char block = Stage.blockCells[cell], wall = Stage.wallCells[cell];
        if (Shown(StageLayer.Enemy) && Stage.Foe(cell) is { } foe) return StageBrush.Of(StageLayer.Enemy, foe);
        if (Shown(StageLayer.Block) && block != CustomStage.Empty)
        {
            var brush = StageBrush.Of(StageLayer.Block, CustomStage.Slot(block) >= 0 ? Stage.BlockTile(cell) : null);
            if (block == CustomStage.Clear) brush.symbol = CustomStage.Clear;
            return brush;
        }
        if (Shown(StageLayer.Wall) && wall != CustomStage.Empty)
            return new StageBrush { layer = StageLayer.Wall, tile = wall == CustomStage.Default ? null : Stage.WallTile(cell), turn = Stage.wallTurns[cell] };
        if (Shown(StageLayer.Gimmick))
        {
            if (Stage.gimmicks[cell] != CustomStage.Empty) return StageBrush.Of(Stage.gimmicks[cell]);
            for (int dy = -2; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!CustomStage.InBounds(x + dx, y + dy)) continue;
                char symbol = Stage.gimmicks[CustomStage.Index(x + dx, y + dy)];
                if (symbol == CustomStage.Empty) continue;
                CustomLayout.Footprint(symbol, x + dx, y + dy, others);
                if (others.Contains(new Vector2Int(x, y))) return StageBrush.Of(symbol);
            }
        }
        return new StageBrush
        {
            layer = StageLayer.Ground, turn = Stage.groundTurns[cell],
            tile = Stage.groundCells[cell] == CustomStage.Empty ? null : Stage.GroundTile(cell)
        };
    }

    // Fills the connected area that looks the same on the layer of the brush.
    public StageEdit Fill(StageBrush brush, int x, int y)
    {
        if (brush.layer is StageLayer.Start or StageLayer.Enemy || StageGimmick.Find(brush.symbol) is { large: true }) return Paint(brush, x, y);
        var open = new Queue<Vector2Int>();
        var seen = new HashSet<Vector2Int>();
        string target = Look(brush.layer, x, y);
        open.Enqueue(new Vector2Int(x, y));
        while (open.Count > 0)
        {
            var point = open.Dequeue();
            if (!CustomStage.InBounds(point.x, point.y) || seen.Contains(point) || Look(brush.layer, point.x, point.y) != target) continue;
            seen.Add(point);
            foreach (var step in new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left }) open.Enqueue(point + step);
        }
        return PaintAll(brush, seen);
    }

    // Every cell that looks like this one, wherever it is.
    public StageEdit Replace(StageBrush brush, int x, int y)
    {
        if (brush.layer == StageLayer.Start || StageGimmick.Find(brush.symbol) is { large: true }) return Paint(brush, x, y);
        if (brush.layer == StageLayer.Enemy && Stage.Foe(CustomStage.Index(x, y)) == null) return Paint(brush, x, y);
        string target = Look(brush.layer, x, y);
        var same = new List<Vector2Int>();
        for (int b = 0; b < H; b++)
        for (int a = 0; a < W; a++)
            if (Look(brush.layer, a, b) == target) same.Add(new Vector2Int(a, b));
        return PaintAll(brush, same);
    }

    public StageEdit Rectangle(StageBrush brush, RectInt area)
    {
        if (brush.layer == StageLayer.Start) return Paint(brush, area.xMax - 1, area.yMax - 1);
        var inside = new List<Vector2Int>();
        foreach (var point in area.allPositionsWithin) inside.Add(point);
        return PaintAll(brush, inside);
    }

    StageEdit PaintAll(StageBrush brush, IEnumerable<Vector2Int> points)
    {
        var result = StageEdit.Unchanged;
        foreach (var point in points)
        {
            var one = Paint(brush, point.x, point.y);
            if (one == StageEdit.Changed || result == StageEdit.Unchanged) result = one;
        }
        return result;
    }

    string Look(StageLayer layer, int x, int y)
    {
        int cell = CustomStage.Index(x, y);
        if (layer == StageLayer.Enemy) return Stage.Foe(cell) ?? "";
        // Walls and blocks form the outline that a bucket respects.
        string solid = Stage.wallCells[cell] != CustomStage.Empty ? "wall " + Stage.WallTile(cell)
            : Stage.blockCells[cell] == CustomStage.Clear ? "clear"
            : Stage.blockCells[cell] != CustomStage.Empty ? "block " + Stage.BlockTile(cell)
            : Layout.HasFootprint(x, y) ? "piece " + Stage.gimmicks[cell] : "";
        return layer == StageLayer.Ground ? Stage.GroundTile(cell) + Stage.groundTurns[cell] : solid;
    }

    // ----- Turning what is already on the board -----

    public bool TurnCell(int x, int y, int quarters) => Rearrange(x, y,
        turn => Turned(turn, quarters), item => item.Turned(quarters));

    public bool FlipCell(int x, int y, bool sideways) => Rearrange(x, y,
        turn => Mirrored(turn, sideways), item => item.Mirrored(sideways));

    bool Rearrange(int x, int y, Func<char, char> tile, Func<StageGimmick, char> piece)
    {
        int cell = CustomStage.Index(x, y);
        if (Stage.blockCells[cell] is not (CustomStage.Empty or CustomStage.Clear)) return false;
        if (Stage.wallCells[cell] != CustomStage.Empty) Stage.wallTurns = CustomStage.Set(Stage.wallTurns, cell, tile(Stage.wallTurns[cell]));
        else if (StageGimmick.Find(Stage.gimmicks[cell]) is { } item)
        {
            char next = piece(item);
            if (next == item.symbol) return false;
            // A current covers other cells after a turn. Place it again so the rules apply.
            return PlaceGimmick(next, x, y) == StageEdit.Changed && Touched();
        }
        else Stage.groundTurns = CustomStage.Set(Stage.groundTurns, cell, tile(Stage.groundTurns[cell]));
        return Touched();
    }

    bool Touched()
    {
        Touch();
        return true;
    }

    // ----- Defaults -----

    // Every cell that shows the old default shows the new one at once.
    public bool SetDefault(StageLayer layer, string tile) => Change(stage =>
    {
        // Cells painted with this very tile follow the default from now on.
        char slot = stage.Letter(tile);
        string Free(string cells, char plain) => slot == CustomStage.Default ? cells : cells.Replace(slot, plain);
        if (layer == StageLayer.Ground)
        {
            stage.ground = tile;
            stage.groundCells = Free(stage.groundCells, CustomStage.Empty);
        }
        else if (layer == StageLayer.Wall) { stage.wall = tile; stage.wallCells = Free(stage.wallCells, CustomStage.Default); }
        else if (layer == StageLayer.Block) { stage.block = tile; stage.blockCells = Free(stage.blockCells, CustomStage.Always); }
    });

    public string Default(StageLayer layer) => layer switch
    {
        StageLayer.Wall => Stage.wall,
        StageLayer.Block => Stage.block,
        _ => Stage.ground
    };

    // Dresses the whole stage in the look of one arena.
    public bool SetTheme(string id) => Change(stage =>
    {
        stage.ground = id;
        if (StageTiles.HasWall(id)) stage.wall = id;
        if (StageTiles.HasBlock(id)) stage.block = id;
        if (StageTiles.HasFrame(id)) stage.frame = id;
    });

    public bool Clear(StageLayer layer) => Change(stage =>
    {
        string empty = new(CustomStage.Empty, CustomStage.Cells), upright = new('0', CustomStage.Cells);
        if (layer == StageLayer.Ground) { stage.groundCells = empty; stage.groundTurns = upright; }
        if (layer == StageLayer.Wall) { stage.wallCells = empty; stage.wallTurns = upright; }
        if (layer == StageLayer.Block) stage.blockCells = empty;
        if (layer == StageLayer.Gimmick) stage.gimmicks = empty;
        if (layer == StageLayer.Enemy) stage.enemies = empty;
    });

    // ----- Areas -----

    public StageArea Copy(RectInt area)
    {
        var copy = new StageArea(area.width, area.height);
        for (int y = 0; y < area.height; y++)
        for (int x = 0; x < area.width; x++)
        {
            int cell = CustomStage.Index(area.x + x, area.y + y);
            copy[x, y] = new StageArea.Cell
            {
                ground = Stage.groundCells[cell] == CustomStage.Empty ? null : Stage.GroundTile(cell),
                groundTurn = Stage.groundTurns[cell],
                hasWall = Stage.wallCells[cell] != CustomStage.Empty,
                wall = CustomStage.Slot(Stage.wallCells[cell]) >= 0 ? Stage.WallTile(cell) : null,
                wallTurn = Stage.wallTurns[cell],
                blockState = Stage.blockCells[cell] is CustomStage.Empty or CustomStage.Clear ? Stage.blockCells[cell] : CustomStage.Always,
                block = CustomStage.Slot(Stage.blockCells[cell]) >= 0 ? Stage.BlockTile(cell) : null,
                gimmick = Stage.gimmicks[cell],
                foe = Stage.Foe(cell)
            };
        }
        return copy;
    }

    public void Empty(RectInt area)
    {
        foreach (var point in area.allPositionsWithin)
        {
            int cell = CustomStage.Index(point.x, point.y);
            Stage.groundCells = CustomStage.Set(Stage.groundCells, cell, CustomStage.Empty);
            Stage.groundTurns = CustomStage.Set(Stage.groundTurns, cell, '0');
            Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, CustomStage.Empty);
            Stage.wallTurns = CustomStage.Set(Stage.wallTurns, cell, '0');
            Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, CustomStage.Empty);
            Stage.gimmicks = CustomStage.Set(Stage.gimmicks, cell, CustomStage.Empty);
            Stage.SetFoe(cell, null);
        }
        Touch();
    }

    // Parts that fall outside of the board or onto a start are left out.
    public void Paste(StageArea area, int left, int top)
    {
        for (int pass = 0; pass < 2; pass++)
        for (int y = 0; y < area.Height; y++)
        for (int x = 0; x < area.Width; x++)
        {
            int a = left + x, b = top + y;
            if (!CustomStage.InBounds(a, b)) continue;
            var part = area[x, y];
            int cell = CustomStage.Index(a, b);
            if (pass == 1)
            {
                // Pieces go last, because the large ones clear the cells around them.
                if (part.gimmick != CustomStage.Empty) PlaceGimmick(part.gimmick, a, b);
                if (part.foe != null) Place(StageBrush.Of(StageLayer.Enemy, part.foe), a, b);
                continue;
            }
            Place(new StageBrush { layer = StageLayer.Ground, tile = part.ground, turn = part.groundTurn }, a, b);
            RemovePieces(a, b, OnFloor);
            Stage.SetFoe(cell, null);
            Stage.gimmicks = CustomStage.Set(Stage.gimmicks, cell, CustomStage.Empty);
            Stage.wallCells = CustomStage.Set(Stage.wallCells, cell, CustomStage.Empty);
            Stage.blockCells = CustomStage.Set(Stage.blockCells, cell, CustomStage.Empty);
            if (part.hasWall) Place(new StageBrush { layer = StageLayer.Wall, tile = part.wall, turn = part.wallTurn }, a, b);
            else if (part.blockState != CustomStage.Empty)
                Place(new StageBrush { layer = StageLayer.Block, tile = part.block, turn = '0', symbol = part.blockState == CustomStage.Clear ? CustomStage.Clear : '\0' }, a, b);
        }
        Touch();
    }

    // Mirrors the finished half onto the other one.
    public bool Reflect(bool sideways) => Change(_ =>
    {
        var half = Copy(sideways ? new RectInt(0, 0, W / 2, H) : new RectInt(0, 0, W, H / 2));
        half = half.Flipped(sideways);
        if (sideways) Paste(half, W - W / 2, 0);
        else Paste(half, 0, H - H / 2);
    });
}

// A rectangle of cells on the clipboard.
public sealed class StageArea
{
    public struct Cell
    {
        public string ground, wall, block, foe;
        public char groundTurn, wallTurn, blockState, gimmick;
        public bool hasWall;
    }

    readonly Cell[] cells;
    public readonly int Width, Height;

    public StageArea(int width, int height)
    {
        Width = width;
        Height = height;
        cells = new Cell[width * height];
    }

    public Cell this[int x, int y]
    {
        get => cells[y * Width + x];
        set => cells[y * Width + x] = value;
    }

    public StageArea Flipped(bool sideways)
    {
        var result = new StageArea(Width, Height);
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            var cell = this[x, y];
            cell.gimmick = StageGimmick.Find(cell.gimmick)?.Mirrored(sideways) ?? cell.gimmick;
            if (cell.groundTurn != '0') cell.groundTurn = StageDraft.Mirrored(cell.groundTurn, sideways);
            if (cell.wallTurn != '0') cell.wallTurn = StageDraft.Mirrored(cell.wallTurn, sideways);
            result[sideways ? Width - 1 - x : x, sideways ? y : Height - 1 - y] = cell;
        }
        return result;
    }

    // A quarter turn clockwise.
    public StageArea Turned()
    {
        var result = new StageArea(Height, Width);
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            var cell = this[x, y];
            cell.gimmick = StageGimmick.Find(cell.gimmick)?.Turned(1) ?? cell.gimmick;
            if (cell.groundTurn != '0') cell.groundTurn = StageDraft.Turned(cell.groundTurn, 1);
            if (cell.wallTurn != '0') cell.wallTurn = StageDraft.Turned(cell.wallTurn, 1);
            result[Height - 1 - y, x] = cell;
        }
        return result;
    }
}
