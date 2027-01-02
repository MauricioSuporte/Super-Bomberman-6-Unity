using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// The stage as the player sees it while building. Only cells that change are
// written again, so painting stays light.
public sealed class StageBoard
{
    public const int CellPixels = 16, Left = 2, Top = 17; // Pixels of the 256x224 screen, at the first cell.
    const int W = CustomStage.Width, H = CustomStage.Height, Layers = 5;

    static readonly Color faint = new(1f, 1f, 1f, 0.45f), broken = new(1f, 0.55f, 0.55f, 0.6f);

    struct Shown
    {
        public TileBase tile;
        public char turn;
        public byte tint;
    }

    readonly Transform root;
    readonly Tilemap frameFloor, frameWalls, ghost, marks, zone, foes;
    readonly Tilemap[] maps = new Tilemap[Layers];
    readonly Shown[] shown = new Shown[Layers * CustomStage.Cells], next = new Shown[Layers * CustomStage.Cells];
    readonly SpriteRenderer grid, cursor, area;
    readonly SpriteRenderer[] starts = new SpriteRenderer[6];
    readonly SpriteRenderer portal, rival;
    readonly Dictionary<string, Tile> foeTiles = new();
    readonly Tile[] iconTiles = new Tile[2];
    readonly List<Vector3Int> ghosts = new();
    readonly StageWeather weather;
    string shownFrame;
    StageBrush ghostBrush;
    Vector2Int ghostCell = new(-99, 0);
    int drawnVersion = -1, drawnView = -1;
    StageDraft drawnDraft;

    public StageBoard(Transform parent, Camera camera)
    {
        root = new GameObject("Board", typeof(Grid)).transform;
        root.SetParent(parent, false);
        // The camera shows 16x14 tiles, like in every other menu.
        camera.transform.position = new Vector3(0f, 0f, -10f);
        root.localPosition = new Vector3((Left - StageUi.Width * 0.5f) / CellPixels, (StageUi.Height * 0.5f - Top) / CellPixels - 1f) + (Vector3)(Vector2.one * 0.0015f); // Off the exact middle of the screen pixels.
        frameFloor = Map("Frame floor", -2);
        frameWalls = Map("Frame walls", -1);
        string[] names = { "Ground", "Gimmicks", "Walls", "Blocks", "Roofs" };
        for (int i = 0; i < Layers; i++) maps[i] = Map(names[i], i);
        zone = Map("Safe cells", 5);
        marks = Map("Marks", 6);
        foes = Map("Enemies", 7);
        portal = Sprite("Portal", StageIcons.Get(StageIcon.Portal), 7);
        rival = Sprite("Boss", null, 8);
        ghost = Map("Brush", 9);
        ghost.color = new Color(1f, 1f, 1f, 0.7f);
        grid = Sprite("Grid", GridSprite(), 5);
        grid.transform.localPosition = new Vector3(0f, 1f - H); // It hangs from its lower left corner.
        var ring = Ring();
        cursor = Sprite("Cursor", ring, 11);
        cursor.drawMode = SpriteDrawMode.Sliced;
        area = Sprite("Selection", ring, 10);
        area.drawMode = SpriteDrawMode.Sliced;
        area.color = StageUi.Focus;
        for (int i = 0; i < 6; i++) starts[i] = Sprite("Start " + (i + 1), StageIcons.Get(StageIcon.Start1 + i), 8);
        for (int i = 0; i < 2; i++)
        {
            iconTiles[i] = ScriptableObject.CreateInstance<Tile>();
            iconTiles[i].sprite = i == 0 ? StageIcons.Get(StageIcon.Clear) : Solid();
            iconTiles[i].color = i == 0 ? new Color(1f, 1f, 1f, 0.75f) : new Color(0.35f, 1f, 0.45f, 0.28f);
            iconTiles[i].hideFlags = HideFlags.DontSave;
        }
        cursor.enabled = area.enabled = false;
        weather = new StageWeather(root, Solid());
    }

    Tilemap Map(string name, int order)
    {
        var map = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer)).GetComponent<Tilemap>();
        map.transform.SetParent(root, false);
        map.GetComponent<TilemapRenderer>().sortingOrder = order;
        return map;
    }

    SpriteRenderer Sprite(string name, Sprite sprite, int order)
    {
        var item = new GameObject(name).AddComponent<SpriteRenderer>();
        item.transform.SetParent(root, false);
        item.sprite = sprite;
        item.sortingOrder = order;
        return item;
    }

    // A bright line between two dark ones, so it shows on any floor.
    static Sprite Ring()
    {
        const int size = 12;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
            pixels[y * size + x] = edge == 1 ? new Color32(255, 255, 255, 255) : edge is 0 or 2 ? new Color32(0, 0, 0, 255) : default;
        }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return UnityEngine.Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, CellPixels, 0, SpriteMeshType.FullRect, Vector4.one * 3f);
    }

    public void ShowWeather(CustomStage stage, bool on) => weather.Draw(stage, on);

    static Sprite Solid()
    {
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
        texture.SetPixel(0, 0, Color.white);
        texture.Apply(false, true);
        return UnityEngine.Sprite.Create(texture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1f, 0, SpriteMeshType.FullRect);
    }

    // One picture for all lines.
    static Sprite GridSprite()
    {
        const int cell = CellPixels, width = W * cell, height = H * cell;
        var pixels = new Color32[width * height];
        var line = new Color32(255, 255, 255, 48);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            if (x % cell == 0 || y % cell == 0) pixels[y * width + x] = line;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return UnityEngine.Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.zero, cell, 0, SpriteMeshType.FullRect);
    }

    static Vector3Int Cell(int x, int y) => new(x, -y, 0);

    public static bool Pick(Vector2 point, out Vector2Int cell)
    {
        cell = new Vector2Int(Mathf.FloorToInt((point.x - Left) / CellPixels), Mathf.FloorToInt((point.y - Top) / CellPixels));
        return CustomStage.InBounds(cell.x, cell.y);
    }

    public static Rect Area => new(Left, Top, W * CellPixels, H * CellPixels);

    public bool Visible
    {
        set => root.gameObject.SetActive(value);
    }

    // hidden holds one bit per StageLayer.
    public void Draw(StageDraft draft, int hidden, bool lines, bool randomBlocks, int seed, bool safeCells)
    {
        int view = hidden | (lines ? 64 : 0) | (randomBlocks ? 128 : 0) | (safeCells ? 256 : 0) | seed << 9;
        if (drawnDraft == draft && drawnVersion == draft.Version && drawnView == view) return;
        drawnDraft = draft;
        drawnVersion = draft.Version;
        drawnView = view;
        ghostCell = new Vector2Int(-99, 0);
        var layout = draft.Layout;
        var stage = draft.Stage;
        System.Array.Clear(next, 0, next.Length);
        bool Hidden(StageLayer layer) => (hidden & 1 << (int)layer) != 0;
        StagePainter.Draw(layout, (layer, x, y, tile, turn, faded) =>
        {
            if (Hidden(layer switch
                {
                    StagePainter.Layer.Ground => StageLayer.Ground,
                    StagePainter.Layer.Wall => stage.wallCells[CustomStage.Index(x, y)] != CustomStage.Empty && !layout.HasFootprint(x, y) ? StageLayer.Wall : StageLayer.Gimmick,
                    StagePainter.Layer.Block => StageGimmick.IsBlock(stage.gimmicks[CustomStage.Index(x, y)]) ? StageLayer.Gimmick : StageLayer.Block,
                    _ => StageLayer.Gimmick
                })) return;
            next[(int)layer * CustomStage.Cells + CustomStage.Index(x, y)] = new Shown { tile = tile, turn = turn, tint = (byte)(faded ? 2 : 0) };
        });
        if (randomBlocks && !Hidden(StageLayer.Block))
        {
            var block = StageTiles.Block(stage.block);
            foreach (var point in layout.PlacementCells(seed))
                next[(int)StagePainter.Layer.Block * CustomStage.Cells + CustomStage.Index(point.x, point.y)] = new Shown { tile = block, turn = '0', tint = 1 };
        }
        for (int i = 0; i < next.Length; i++)
        {
            var item = next[i];
            var old = shown[i];
            if (ReferenceEquals(item.tile, old.tile) && item.turn == old.turn && item.tint == old.tint) continue;
            shown[i] = item;
            int index = i % CustomStage.Cells;
            Set(maps[i / CustomStage.Cells], Cell(index % W, index / W), item.tile, item.turn, item.tint == 0 ? Color.white : item.tint == 1 ? faint : broken);
        }

        // The ground of the cells beside an opening goes on through it.
        string frame = stage.frame;
        foreach (int x in layout.OpenColumns) frame += $"|{x}:{Ground(x, 0)}:{Ground(x, H - 1)}";
        foreach (int y in layout.OpenRows) frame += $"|-{y}:{Ground(0, y)}:{Ground(W - 1, y)}";
        string Ground(int x, int y) => stage.GroundTile(CustomStage.Index(x, y)) + stage.groundTurns[CustomStage.Index(x, y)];
        if (shownFrame != frame)
        {
            shownFrame = frame;
            frameFloor.ClearAllTiles();
            frameWalls.ClearAllTiles();
            var art = StageTiles.Frame(stage.frame);
            if (art)
                foreach (var part in art.parts)
                    foreach (var point in part.cells)
                        CustomArena.Paint(part.layer == 0 ? frameFloor : frameWalls, point - BattleArenaLayout.Origin, part.tile, (char)('0' + part.turn));
            CustomArena.OpenBorder(layout, frameWalls, frameFloor, Vector3Int.zero);
        }

        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            zone.SetTile(Cell(x, y), safeCells && layout.IsReserved(x, y) && !layout.IsWall(x, y) ? iconTiles[1] : null);
            marks.SetTile(Cell(x, y), stage.blockCells[CustomStage.Index(x, y)] == CustomStage.Clear && !Hidden(StageLayer.Block) ? iconTiles[0] : null);
        }
        for (int i = 0; i < 6; i++)
        {
            starts[i].enabled = !Hidden(StageLayer.Start) && i < stage.Starts;
            starts[i].sprite = StageIcons.Get(stage.InAdventure && i == CustomStage.BossStart ? StageIcon.Boss : StageIcon.Start1 + i);
            starts[i].transform.localPosition = Center(stage.spawns[i] % W, stage.spawns[i] / W);
        }
        for (int i = 0; i < CustomStage.Cells; i++)
            foes.SetTile(Cell(i % W, i / W), Hidden(StageLayer.Enemy) ? null : FoeTile(stage.Foe(i)));
        portal.enabled = stage.portal >= 0 && !Hidden(StageLayer.Start);
        if (stage.portal >= 0) portal.transform.localPosition = Center(stage.portal % W, stage.portal / W);
        // The boss shows itself above its flag, so its size is clear.
        rival.enabled = stage.InAdventure && stage.boss != 0 && !Hidden(StageLayer.Start);
        if (rival.enabled)
        {
            rival.sprite = StageBoss.Picture(stage);
            starts[CustomStage.BossStart].enabled &= !rival.sprite;
            rival.transform.localPosition = starts[CustomStage.BossStart].transform.localPosition;
            // Portraits are drawn for the panels, not for the arena.
            rival.transform.localScale = Vector3.one * (rival.sprite && !StageBoss.IsGiant(stage.boss) ? 1.5f / rival.sprite.bounds.size.y : 1f);
        }
        grid.enabled = lines;
    }

    Tile FoeTile(string id)
    {
        if (id == null) return null;
        if (foeTiles.TryGetValue(id, out var tile)) return tile;
        tile = ScriptableObject.CreateInstance<Tile>();
        var icon = StageFoes.Icon(id);
        tile.sprite = icon ? icon : StageIcons.Get(StageIcon.Enemy);
        tile.hideFlags = HideFlags.DontSave;
        return foeTiles[id] = tile;
    }

    static Vector3 Center(int x, int y) => new(x + 0.5f, 0.5f - y);

    static void Set(Tilemap map, Vector3Int cell, TileBase tile, char turn, Color color)
    {
        map.SetTile(cell, tile);
        if (!tile) return;
        map.SetTileFlags(cell, TileFlags.None);
        map.SetTransformMatrix(cell, CustomArena.Turn(turn - '0'));
        map.SetColor(cell, color);
        // Tiles painted one by one still move together.
        map.AddTileAnimationFlags(cell, TileAnimationFlags.SyncAnimation);
    }

    public void ShowCursor(Vector2Int cell, Color color, bool on)
    {
        cursor.enabled = on;
        if (!on) return;
        cursor.transform.localPosition = Center(cell.x, cell.y);
        cursor.size = Vector2.one * 1.125f;
        cursor.color = Color.Lerp(color, Color.white, 0.3f + 0.3f * Mathf.Sin(Time.unscaledTime * 6f));
    }

    public void ShowArea(RectInt? cells)
    {
        area.enabled = cells.HasValue;
        if (cells is not { } rect) return;
        area.transform.localPosition = new Vector3(rect.x + rect.width * 0.5f, 1f - rect.y - rect.height * 0.5f);
        area.size = new Vector2(rect.width + 0.125f, rect.height + 0.125f);
    }

    // What the next click would place.
    public void ShowGhost(StageBrush brush, Vector2Int cell, StageDraft draft, bool on)
    {
        if (!on) { ClearGhost(); return; }
        if (ghostCell == cell && ghostBrush.Same(brush)) return;
        ClearGhost();
        ghostCell = cell;
        ghostBrush = brush;
        var stage = draft.Stage;
        switch (brush.layer)
        {
            case StageLayer.Ground: Put(cell.x, cell.y, StageTiles.Ground(brush.tile ?? stage.ground), brush.turn); break;
            case StageLayer.Wall: Put(cell.x, cell.y, StageTiles.Wall(brush.tile ?? stage.wall), brush.turn); break;
            case StageLayer.Block:
                Put(cell.x, cell.y, brush.symbol == CustomStage.Clear ? iconTiles[0] : StageTiles.Block(brush.tile ?? stage.block), '0');
                break;
            case StageLayer.Gimmick:
                StagePainter.Piece(brush.symbol, (_, x, y, tile, turn) => Put(cell.x + x, cell.y + y, tile, turn));
                break;
            case StageLayer.Enemy: Put(cell.x, cell.y, FoeTile(brush.tile), '0'); break;
            case StageLayer.Start when brush.start == StageDraft.Portal:
                portal.enabled = true;
                portal.transform.localPosition = Center(cell.x, cell.y);
                break;
            case StageLayer.Start: starts[brush.start].transform.localPosition = Center(cell.x, cell.y); break;
        }
    }

    public void ShowGhost(StageArea part, Vector2Int corner, StageDraft draft)
    {
        ClearGhost();
        var stage = draft.Stage;
        for (int y = 0; y < part.Height; y++)
        for (int x = 0; x < part.Width; x++)
        {
            var item = part[x, y];
            int a = corner.x + x, b = corner.y + y;
            if (item.ground != null) Put(a, b, StageTiles.Ground(item.ground), item.groundTurn);
            if (item.hasWall) Put(a, b, StageTiles.Wall(item.wall ?? stage.wall), item.wallTurn);
            else if (item.blockState == CustomStage.Always) Put(a, b, StageTiles.Block(item.block ?? stage.block), '0');
        }
        for (int y = 0; y < part.Height; y++)
        for (int x = 0; x < part.Width; x++)
        {
            if (part[x, y].gimmick != CustomStage.Empty)
                StagePainter.Piece(part[x, y].gimmick, (_, a, b, tile, turn) => Put(corner.x + x + a, corner.y + y + b, tile, turn));
            if (part[x, y].foe != null) Put(corner.x + x, corner.y + y, FoeTile(part[x, y].foe), '0');
        }
    }

    void Put(int x, int y, TileBase tile, char turn)
    {
        if (!CustomStage.InBounds(x, y)) return;
        Set(ghost, Cell(x, y), tile, turn, Color.white);
        ghosts.Add(Cell(x, y));
    }

    void ClearGhost()
    {
        foreach (var cell in ghosts) ghost.SetTile(cell, null);
        ghosts.Clear();
        if (ghostBrush.layer == StageLayer.Start && ghostCell.x >= 0) drawnVersion = -1; // The flag goes home.
        ghostCell = new Vector2Int(-99, 0);
        ghostBrush = default;
    }
}
