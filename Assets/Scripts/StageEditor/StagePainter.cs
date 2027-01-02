using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Kind = Assets.Scripts.Explosions.BoilerPowderTrailIgniterPrefab.PowderTileKind;

// Draws a stage the way its arena will look. The editor sends the result to
// tilemaps and the menus turn it into small pictures.
public static class StagePainter
{
    public enum Layer { Ground, Gimmick, Wall, Block, Roof, Actor }

    // faded marks pieces that will not work yet, such as a rail without a station.
    public delegate void Put(Layer layer, int x, int y, TileBase tile, char turn, bool faded);

    static readonly Vector2Int[] Around = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };
    static readonly Dictionary<Sprite, TileBase> wrapped = new();

    // Pieces that the arena shows with sprites instead of tiles.
    // The tall ones stand half a cell higher, with their feet on the lower edge of the cell.
    static TileBase Wrap(Sprite sprite, float lift = 0f)
    {
        if (!sprite) return null;
        if (wrapped.TryGetValue(sprite, out var known) && known) return known;
        var tile = ScriptableObject.CreateInstance<Tile>();
        tile.sprite = sprite;
        if (lift > 0f) tile.transform = Matrix4x4.Translate(Vector3.up * lift);
        tile.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return wrapped[sprite] = tile;
    }

    public static void Draw(CustomLayout layout, Put put)
    {
        var stage = layout.Stage;
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            int cell = CustomStage.Index(x, y);
            put(Layer.Ground, x, y, StageTiles.Ground(layout, x, y), stage.groundTurns[cell], false);
            if (stage.wallCells[cell] != CustomStage.Empty && !layout.HasFootprint(x, y))
                put(Layer.Wall, x, y, StageTiles.Wall(stage, x, y), stage.wallTurns[cell], false);
            if (stage.blockCells[cell] is not (CustomStage.Empty or CustomStage.Clear) && !layout.IsWall(x, y))
                put(Layer.Block, x, y, StageTiles.Block(stage.BlockTile(cell)), '0', false);
        }
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
            Gimmick(layout, x, y, put);
    }

    static void Gimmick(CustomLayout layout, int x, int y, Put put)
    {
        char symbol = layout.Stage.gimmicks[CustomStage.Index(x, y)];
        if (symbol == CustomStage.Empty) return;
        bool faded = layout.Gimmick(x, y) != symbol;
        Piece(symbol, (layer, dx, dy, tile, turn) =>
        {
            if (CustomStage.InBounds(x + dx, y + dy)) put(layer, x + dx, y + dy, tile, turn, faded);
        }, layout, x, y);
    }

    public delegate void Part(Layer layer, int x, int y, TileBase tile, char turn);

    // The parts of one piece around its own cell. Without a layout it is drawn alone, as in the palette.
    public static void Piece(char symbol, Part part, CustomLayout layout = null, int x = 0, int y = 0)
    {
        var art = StageGimmickArt.Get();
        if (!art) return;
        void Floor(TileBase tile, char turn = '0') => part(Layer.Gimmick, 0, 0, tile, turn);
        void Square(Layer layer, TileBase[] tiles)
        {
            for (int i = 0; i < 9 && i < tiles.Length; i++) part(layer, i % 3 - 1, i / 3 - 1, tiles[i], '0');
        }

        int turn;
        if (StageGimmick.Belts.IndexOf(symbol) >= 0) { Floor(art.belts[Belt(layout, symbol, x, y)]); return; }
        if ((turn = StageGimmick.Sands.IndexOf(symbol)) >= 0) { Floor(art.sands[turn]); return; }
        if ((turn = StageGimmick.Arrows.IndexOf(symbol)) >= 0) { Floor(art.arrows[turn]); return; }
        if ((turn = StageGimmick.Spinners.IndexOf(symbol)) >= 0) { Floor(Wrap(art.spinners[turn])); return; }
        if ((turn = StageGimmick.Magnets.IndexOf(symbol)) >= 0) { part(Layer.Wall, 0, 0, art.magnets[turn], '0'); return; }
        if ((turn = StageGimmick.Currents.IndexOf(symbol)) >= 0)
        {
            // Seen from the flow, the wheel on the left turns counterclockwise.
            var left = turn switch { 0 => Vector2Int.left, 1 => Vector2Int.down, 2 => Vector2Int.right, _ => Vector2Int.up };
            Floor(Wrap(art.currents[turn]));
            part(Layer.Wall, left.x, left.y, art.wheels[0], '0');
            part(Layer.Wall, -left.x, -left.y, art.wheels[1], '0');
            return;
        }
        switch (symbol)
        {
            case StageGimmick.Fragile: Floor(layout is { Icy: true } ? art.ice[0] : art.fragile); break;
            case StageGimmick.HiddenFragile:
                // Only who draws the stage sees it. The arena shows common floor.
                Floor(layout is { Icy: true } ? art.ice[1] : art.fragile);
                part(Layer.Roof, 0, 0, Wrap(StageIcons.Get(StageIcon.EyeOff)), '0');
                break;
            case StageGimmick.Push: part(Layer.Wall, 0, 0, art.push, '0'); break;
            case StageGimmick.Hole: part(Layer.Wall, 0, 0, layout is { Icy: true } ? art.ice[2] : art.hole, '0'); break;
            case StageGimmick.Explosive: part(Layer.Block, 0, 0, art.explosive, '0'); break;
            case StageGimmick.Rocket: part(Layer.Block, 0, 0, art.rocketBlock, '0'); break;
            case StageGimmick.Torch: part(Layer.Wall, 0, 0, Wrap(art.torch), '0'); break;
            case StageGimmick.SnowBall: part(Layer.Roof, 0, 0, Wrap(art.snowball, StageHazards.SnowLift), '0'); break;
            case StageGimmick.Penguin: part(Layer.Wall, 0, 0, Wrap(art.penguin, StageHazards.TallLift), '0'); break;
            case StageGimmick.ShockAcross or StageGimmick.ShockUpright:
                bool across = symbol == StageGimmick.ShockAcross;
                Floor(Wrap(art.shock), across ? '0' : '1');
                part(Layer.Wall, across ? -1 : 0, across ? 0 : -1, art.pole, '0');
                part(Layer.Wall, across ? 1 : 0, across ? 0 : 1, art.pole, '0');
                break;
            case StageGimmick.Barrel: Square(Layer.Wall, art.barrel); break;
            case StageGimmick.Igloo:
                Square(Layer.Wall, art.igloo);
                part(Layer.Roof, 0, 0, Wrap(art.roof, StageHazards.TallLift), '0');
                break;
            case StageGimmick.BeltReverse: Floor(art.beltReverse); break;
            case StageGimmick.BeltSpeed: Floor(art.beltSpeed); break;
            case StageGimmick.Spring: Floor(art.spring); break;
            case StageGimmick.PassageUpright or StageGimmick.PassageAcross:
                bool sideways = symbol == StageGimmick.PassageAcross;
                Floor(Wrap(PassageArrow(sideways)));
                // The same arrow at the other end, when nothing else is there.
                int farX = sideways ? CustomStage.Width - 1 - x : x, farY = sideways ? y : CustomStage.Height - 1 - y;
                bool border = sideways ? x is 0 or CustomStage.Width - 1 : y is 0 or CustomStage.Height - 1;
                if (layout != null && border && layout.Stage.gimmicks[CustomStage.Index(farX, farY)] == CustomStage.Empty)
                    part(Layer.Gimmick, farX - x, farY - y, Wrap(PassageArrow(sideways)), '0');
                break;
            case StageGimmick.Springboard: Floor(Wrap(art.springboard)); break;
            case StageGimmick.PortalBlue: Floor(art.portals[0]); break;
            case StageGimmick.PortalRed: Floor(art.portals[1]); break;
            case StageGimmick.PortalGreen: Floor(art.portals[2]); break;
            case StageGimmick.Geyser: Floor(Wrap(art.geyser)); break;
            case StageGimmick.Powder: Floor(art.powder[layout == null ? 0 : layout.PowderShape(x, y)]); break;
            case StageGimmick.Dynamite: part(Layer.Block, 0, 0, art.dynamite, '0'); break;
            case StageGimmick.PowerGround: Floor(art.powerGround); break;
            case StageGimmick.Grate: part(Layer.Wall, 0, 0, art.grate, '0'); break;
            case StageGimmick.Switch: Floor(art.lights[layout != null && layout.Stage.Dark ? 0 : 1]); break;
            case StageGimmick.RailButton: Floor(art.rails[11]); break;
            case StageGimmick.Tunnel: Floor(art.tunnel); break;
            case StageGimmick.Station:
                Floor(art.rails[layout == null ? 0 : Mathf.Max(0, layout.RailTile(x, y, false))]);
                part(Layer.Roof, 0, 0, Wrap(art.cart), '0');
                break;
            case StageGimmick.Rail:
                int rail = Rail(layout, x, y);
                Floor(art.rails[rail], RailTurn(layout, rail, x, y));
                break;
            case StageGimmick.Fuse: Floor(art.fuse[(int)Fuse(layout, x, y)]); break;
            case StageGimmick.Boiler:
                Square(Layer.Wall, art.boiler);
                if (layout != null) part(Layer.Gimmick, 0, 2, art.socket, '0');
                break;
            case StageGimmick.Volcano: Square(Layer.Wall, art.volcano); break;
            case StageGimmick.Coral: Square(Layer.Wall, art.coral); break;
            case StageGimmick.Pyramid: Square(Layer.Wall, art.pyramid); break;
            case StageGimmick.BushOpen: Square(Layer.Roof, art.bushOpen); break;
            case StageGimmick.BushClosed: Square(Layer.Roof, art.bushClosed); break;
        }
    }

    // An arrow with two heads, yellow inside a dark line. Only who draws the stage sees it.
    static readonly Sprite[] passageArrows = new Sprite[2];

    static Sprite PassageArrow(bool sideways)
    {
        int index = sideways ? 1 : 0;
        if (passageArrows[index]) return passageArrows[index];
        static bool Inside(int along, int aside)
        {
            float off = Mathf.Abs(aside - 7.5f);
            int tip = Mathf.Min(along, 15 - along);
            return tip >= 1 && (tip < 6 ? off < tip : off < 2f);
        }
        var texture = new Texture2D(Cell, Cell, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < Cell; y++)
        for (int x = 0; x < Cell; x++)
        {
            bool near = false;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) near |= sideways ? Inside(x + dx, y + dy) : Inside(y + dy, x + dx);
            bool inside = sideways ? Inside(x, y) : Inside(y, x);
            texture.SetPixel(x, y, inside ? y < 7 ? new Color32(255, 176, 32, 255) : new Color32(255, 224, 64, 255)
                : near ? new Color32(20, 24, 56, 255) : new Color32(0, 0, 0, 0));
        }
        texture.Apply();
        return passageArrows[index] = Sprite.Create(texture, new Rect(0f, 0f, Cell, Cell), Vector2.one * 0.5f, Cell);
    }

    // Same order as the conveyor palette: right, down, left, up, then the four bends.
    static int Belt(CustomLayout layout, char symbol, int x, int y)
    {
        var outgoing = Around[StageGimmick.Belts.IndexOf(symbol)];
        var incoming = outgoing;
        if (layout != null)
        {
            bool straight = false;
            foreach (var step in Around)
            {
                char other = layout.Gimmick(x - step.x, y - step.y);
                int facing = StageGimmick.Belts.IndexOf(other);
                if (facing < 0 || Around[facing] != step || step == -outgoing || straight) continue;
                incoming = step;
                straight = step == outgoing;
            }
        }
        // Map rows grow downwards, so a positive cross product turns right.
        bool leftTurn = incoming.x * outgoing.y - incoming.y * outgoing.x < 0;
        var heading = leftTurn ? -incoming : outgoing;
        int index = heading.x > 0 ? 0 : heading.y > 0 ? 1 : heading.x < 0 ? 2 : 3;
        return incoming != outgoing ? index + 4 : index;
    }

    static int Rail(CustomLayout layout, int x, int y)
    {
        if (layout == null) return 2;
        int tile = layout.RailTile(x, y, false);
        if (tile >= 0) return tile;
        bool Joins(int a, int b) => CustomStage.InBounds(a, b) &&
            layout.Stage.gimmicks[CustomStage.Index(a, b)] is StageGimmick.Rail or StageGimmick.Station or StageGimmick.Tunnel;
        bool west = Joins(x - 1, y), east = Joins(x + 1, y), north = Joins(x, y - 1), south = Joins(x, y + 1);
        if (west && east || !north && !south) return 2;
        if (north && south || !west && !east) return 1;
        return east ? north ? 3 : 5 : north ? 4 : 6;
    }

    // A bend has an arrow painted on it. Reflected across its diagonal, it shows the other way, as in the arena.
    static char RailTurn(CustomLayout layout, int rail, int x, int y)
    {
        if (layout == null || rail is < 3 or > 6 || layout.RailTile(x, y, false) < 0) return '0';
        return layout.RailHeading(x, y, false) == ">^v<"[rail - 3] ? '0' : rail is 3 or 6 ? '5' : '7';
    }

    internal static Kind Fuse(CustomLayout layout, int x, int y)
    {
        if (layout == null) return Kind.Horizontal;
        bool Joins(int a, int b)
        {
            return CustomStage.InBounds(a, b) && layout.FuseJoins(new Vector2Int(x, y), new Vector2Int(a, b));
        }
        bool left = Joins(x - 1, y), right = Joins(x + 1, y), up = Joins(x, y - 1), down = Joins(x, y + 1);
        if (!left && !right && up != down)
        {
            left = layout.IsWall(x - 1, y);
            right = layout.IsWall(x + 1, y);
        }
        if (!left && !right) return up || down ? Kind.Vertical : Kind.Horizontal;
        if (up) return left ? Kind.CurveUpLeft : Kind.CurveUpRight;
        if (down) return left ? Kind.CurveDownLeft : Kind.CurveDownRight;
        return Kind.Horizontal;
    }

    // ----- Small pictures -----

    public static Sprite Picture(TileBase tile)
    {
        switch (tile)
        {
            case Tile still: return still.sprite;
            case AnimatedTile { m_AnimatedSprites: { Length: > 0 } } animated: return animated.m_AnimatedSprites[0];
            case null: return null;
        }
        var data = new TileData();
        try { tile.GetTileData(Vector3Int.zero, null, ref data); }
        catch (NullReferenceException) { }
        return data.sprite;
    }

    static readonly Dictionary<char, Sprite> icons = new();

    // One gimmick on its own, for the palette.
    public static Sprite Icon(char symbol)
    {
        if (icons.TryGetValue(symbol, out var known) && known) return known;
        var parts = new List<(Layer layer, int x, int y, TileBase tile, char turn)>();
        int reach = 0;
        Piece(symbol, (layer, x, y, tile, turn) =>
        {
            parts.Add((layer, x, y, tile, turn));
            reach = Mathf.Max(reach, Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)));
        });
        if (parts.Count == 1 && reach == 0 && parts[0].turn == '0') return icons[symbol] = Picture(parts[0].tile);
        for (int i = 0; i < parts.Count; i++) parts[i] = (parts[i].layer, parts[i].x + reach, parts[i].y + reach, parts[i].tile, parts[i].turn);
        return icons[symbol] = Compose(parts, reach * 2 + 1, reach * 2 + 1);
    }

    const int Cell = 16;
    static readonly Dictionary<Texture2D, Color32[]> pixels = new();

    // One pixel of the picture per pixel of the arena. Random blocks use a fixed seed.
    public static Sprite Preview(CustomStage stage, bool randomBlocks = true)
    {
        var layout = new CustomLayout(stage);
        var layers = new List<(Layer layer, int x, int y, TileBase tile, char turn)>();
        Draw(layout, (layer, x, y, tile, turn, _) => layers.Add((layer, x, y, tile, turn)));
        if (randomBlocks)
        {
            var block = StageTiles.Block(stage.block);
            foreach (var point in layout.PlacementCells(1)) layers.Add((Layer.Block, point.x, point.y, block, '0'));
        }
        for (int i = 0; i < CustomStage.Cells; i++)
        {
            var actor = stage.Foe(i) is { } foe ? StageFoes.Icon(foe) ?? StageIcons.Get(StageIcon.Enemy)
                : stage.InAdventure && stage.boss != 0 && stage.spawns[CustomStage.BossStart] == i ? StageIcons.Get(StageIcon.Boss) : null;
            if (actor) layers.Add((Layer.Actor, i % CustomStage.Width, i / CustomStage.Width, Wrap(actor), '0'));
        }
        return Compose(layers, CustomStage.Width, CustomStage.Height);
    }

    static Sprite Compose(List<(Layer layer, int x, int y, TileBase tile, char turn)> layers, int columns, int rows)
    {
        int width = columns * Cell, height = rows * Cell;
        var result = new Color32[width * height];
        foreach (Layer layer in Enum.GetValues(typeof(Layer)))
            foreach (var item in layers)
                if (item.layer == layer) Copy(Picture(item.tile), item.turn - '0', item.x * Cell, (rows - 1 - item.y) * Cell);
        pixels.Clear(); // The sheet stays in memory only while pictures are being made.

        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        texture.SetPixels32(result);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);

        void Copy(Sprite sprite, int turn, int left, int bottom)
        {
            if (!sprite) return;
            var art = StageGimmickArt.Get();
            int large = art && art.drawings != null ? Array.IndexOf(art.drawings, sprite) : -1;
            if (large >= 0) sprite = art.miniatures[large];
            if (!sprite.texture.isReadable) return;
            if (!pixels.TryGetValue(sprite.texture, out var source)) pixels.Add(sprite.texture, source = sprite.texture.GetPixels32());
            var rect = sprite.rect;
            float scaleX = Mathf.Min(rect.width, rect.height) / Cell, scaleY = scaleX;
            for (int y = 0; y < Cell; y++)
            for (int x = 0; x < Cell; x++)
            {
                // Undo the turn of the tile to find the pixel that lands here.
                int a = x, b = y;
                for (int i = 0; i < turn % 4; i++) (a, b) = (Cell - 1 - b, a);
                if (turn >= 4) a = Cell - 1 - a;
                var pixel = source[((int)rect.y + (int)(b * scaleY)) * sprite.texture.width + (int)rect.x + (int)(a * scaleX)];
                if (pixel.a > 127) result[(bottom + y) * width + left + x] = pixel;
            }
        }
    }
}
