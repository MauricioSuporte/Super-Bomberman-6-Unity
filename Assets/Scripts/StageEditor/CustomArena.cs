using System;
using System.Collections.Generic;
using StageAssets;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// Turns the selected drawing into a playable arena, official or made by the player. Only the pieces that the
// stage uses are loaded, and every peer builds the same objects in the same order.
public static class CustomArena
{
    static string source;
    static CustomLayout layout;

    // Set while the editor tries a stage. The results screen returns to the editor.
    public static bool Testing { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        source = null;
        layout = null;
        Testing = false;
        RailTiles = null;
    }

    public static CustomLayout Layout
    {
        get
        {
            if (AdventureSession.Active) return AdventureSession.Layout;
            var data = SaveSystem.BattleConfigurationData;
            if (BuiltInArenas.Has(data.battleModeStageIndex)) return BuiltInArenas.Layout(data.battleModeStageIndex, data.battleVariant);
            string selected = data.battleCustomStage;
            if (layout != null && ReferenceEquals(selected, source)) return layout;
            source = selected;
            return layout = new CustomLayout(CustomStage.FromJson(selected) ?? CustomStage.Blank("Stage"));
        }
    }

    public static CustomStage Stage => Layout.Stage;
    public static bool Active(string scene) => BattleArenaLayout.Drawn(BattleArenaLayout.Stage(scene));
    public static bool Shows(string scene, CustomStage.Effect effect) => Active(scene) && Stage.Has(effect);

    internal static TileBase[] RailTiles { get; private set; }

    // The cart of stage 12 lends its stars and sound to the tunnels.
    internal static BattleMode9MinecartController TunnelCart =>
        Resources.Load<BattleMode9MinecartController>("StageEditor/Mechanics/Mechanic 12");
    internal static bool HasTunnels => Active(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) && Layout.HasTunnels;

    static readonly Dictionary<int, GameObject> mechanics = new();

    static T Mechanic<T>(int id) where T : Component =>
        mechanics.TryGetValue(id, out var item) ? item.GetComponentInChildren<T>(true) : null;

    static TileBase MechanicTile(int id, int index)
    {
        var tiles = Mechanic<StageMechanic>(id)?.tiles;
        return tiles != null && index < tiles.Length ? tiles[index] : null;
    }

    static Vector3Int Cell(int x, int y) => BattleArenaLayout.Origin + new Vector3Int(x, -y, 0);

    internal static List<Vector3Int> Populate(GameManager game, int seed)
    {
        const int variant = BattleArenaLayout.Custom;
        var walls = game.indestructibleTilemap;
        var blocks = game.destructibleTilemap;
        var floor = game.groundTilemap;
        if (!walls || !blocks || !floor) return null;
        var map = Layout;
        var stage = map.Stage;
        walls.ClearAllTiles();
        blocks.ClearAllTiles();
        floor.ClearAllTiles();
        mechanics.Clear();

        // The stage keeps its original colors on every floor. Ground shadows stay off.
        game.groundShadowTile = game.destructibleGroundShadowTile = game.indestructibleGroundShadowTile = null;
        game.shadowDestructibleTile = null;
        game.groundShadowIgnoredTiles = null;
        game.indestructibleGroundShadowCasterTiles = null;
        game.groundTile = StageTiles.Ground(stage.ground);
        PaintFrame(StageTiles.Frame(stage.frame), walls, floor);

        var under = Underlay(floor);
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            int index = CustomStage.Index(x, y);
            var cell = Cell(x, y);
            var ground = StageTiles.Ground(map, x, y);
            Paint(floor, cell, ground, stage.groundTurns[index]);
            // Gimmick art has a transparent background. Show this cell's ground behind it.
            if (map.Gimmick(x, y) != CustomStage.Empty || map.HasFootprint(x, y) || map.IsBoilerDoor(x, y)) Paint(under, cell, ground, stage.groundTurns[index]);
            if (stage.wallCells[index] != CustomStage.Empty && !map.HasFootprint(x, y))
                Paint(walls, cell, StageTiles.Wall(stage, x, y), stage.wallTurns[index]);
        }

        if (map.OpenColumns.Count + map.OpenRows.Count > 0)
            OpenBorder(map, walls, floor, BattleArenaLayout.Origin, game.gameObject.AddComponent<StageEdgePassages>());

        foreach (int id in new[] { 3, 4, 5, 6, 7, 8, 9, 11, StageGimmick.Night, 13, 14, 15, 18, 19, 20, 21, StageGimmick.Hazards })
            if (map.Uses(id)) Load(id, game.transform.parent);
        PlaceMechanics(game, map, variant, walls, blocks, floor);

        var overrides = new Dictionary<TileBase, Destructible>();
        void Block(Vector3Int cell, string id)
        {
            var tile = StageTiles.Block(id);
            blocks.SetTile(cell, tile);
            if (tile && !overrides.ContainsKey(tile)) overrides.Add(tile, StageTiles.BreakEffect(id));
        }
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            int index = CustomStage.Index(x, y);
            if (stage.blockCells[index] is CustomStage.Empty or CustomStage.Clear || map.IsWall(x, y)) continue;
            if (map.IsSafe(x, y) || blocks.HasTile(Cell(x, y))) continue;
            Block(Cell(x, y), stage.BlockTile(index));
        }
        foreach (var point in map.PlacementCells(seed)) Block(Cell(point.x, point.y), stage.block);
        game.SetDestructiblePrefabs(StageTiles.BreakEffect(stage.block), overrides);
        PlaceEffects(game, map);
        StageDecor.Place(stage, seed, game.transform.parent);
        if (AdventureSession.Active) AdventureStage.Create(game, map);
        else BattleFoes.Create(game, BuiltInArenas.Foes(BattleArenaLayout.Stage(game.gameObject.scene.name), SaveSystem.BattleConfigurationData.battleVariant));
        // The blocks that fall in the end look like the walls of the stage.
        if (Object.FindAnyObjectByType<BattleSuddenDeathController>() is { } ending) ending.UseTile(StageTiles.Wall(stage.wall));
        return null;
    }

    internal static TileBase BlockAt(Vector3Int cell)
    {
        int x = cell.x - BattleArenaLayout.Origin.x, y = BattleArenaLayout.Origin.y - cell.y;
        if (!CustomStage.InBounds(x, y) || Layout.IsWall(x, y)) return null;
        // Dynamite and its kind blow up once.
        return StageGimmick.IsBlock(Layout.Gimmick(x, y)) ? null : StageTiles.Block(Stage.BlockTile(CustomStage.Index(x, y)));
    }

    internal static void Paint(Tilemap map, Vector3Int cell, TileBase tile, char turn)
    {
        map.SetTile(cell, tile);
        if (turn == '0') return;
        // Palette tiles are drawn upright. Unlock only the ones that turn.
        map.SetTileFlags(cell, TileFlags.None);
        map.SetTransformMatrix(cell, Turn(turn - '0'));
    }

    // 0-3 are quarter turns clockwise. 4-7 also mirror sideways first.
    public static Matrix4x4 Turn(int turn) => Matrix4x4.TRS(Vector3.zero,
        Quaternion.Euler(0, 0, -90 * (turn % 4)), turn >= 4 ? new Vector3(-1, 1, 1) : Vector3.one);

    public static void PaintFrame(StageFrame theme, Tilemap walls, Tilemap floor)
    {
        if (!theme) return;
        foreach (var part in theme.parts)
            foreach (var cell in part.cells)
                Paint(part.layer == 0 ? floor : walls, cell, part.tile, (char)('0' + part.turn));
    }

    // The floor goes on through the border, one cell more than the screen shows, so that nothing stops who leaves.
    public static void OpenBorder(CustomLayout map, Tilemap walls, Tilemap floor, Vector3Int origin, StageEdgePassages passages = null)
    {
        void Open(bool across, int line)
        {
            var border = new StageEdgePassages.Border { walls = walls };
            for (int end = 0; end < 2; end++)
            {
                // Rows grow downwards: the last one is the low end.
                int x = across ? end * (CustomStage.Width - 1) : line, y = across ? line : (1 - end) * (CustomStage.Height - 1);
                var inside = border.ends[end] = origin + new Vector3Int(x, -y, 0);
                var outwards = (across ? Vector3Int.right : Vector3Int.up) * (end * 2 - 1);
                for (int step = 1; step <= 2; step++)
                {
                    var cell = inside + outwards * step;
                    border.tiles.Add((cell, walls.GetTile(cell), walls.GetTransformMatrix(cell)));
                    walls.SetTile(cell, null);
                    Paint(floor, cell, StageTiles.Ground(map, x, y), map.Stage.groundTurns[CustomStage.Index(x, y)]);
                }
            }
            if (!passages) return;
            Vector2 low = floor.GetCellCenterWorld(border.ends[0]), high = floor.GetCellCenterWorld(border.ends[1]);
            passages.Open(across, across ? low.y : low.x, (across ? low.x : low.y) - 1f, (across ? high.x : high.y) + 1f, border: border);
        }
        foreach (int x in map.OpenColumns) Open(false, x);
        foreach (int y in map.OpenRows) Open(true, y);
    }

    static Tilemap Underlay(Tilemap floor)
    {
        var item = new GameObject("Underlay", typeof(Tilemap), typeof(TilemapRenderer));
        item.transform.SetParent(floor.transform.parent, false);
        item.transform.localPosition = floor.transform.localPosition;
        var map = item.GetComponent<Tilemap>();
        map.tileAnchor = floor.tileAnchor;
        var drawing = item.GetComponent<TilemapRenderer>();
        var original = floor.GetComponent<TilemapRenderer>();
        drawing.sharedMaterial = original.sharedMaterial;
        drawing.sortingLayerID = original.sortingLayerID;
        drawing.sortingOrder = original.sortingOrder - 1;
        return map;
    }

    static GameObject Load(int id, Transform parent)
    {
        var prefab = Resources.Load<GameObject>("StageEditor/Mechanics/Mechanic " + id);
        if (!prefab)
        {
            Debug.LogError("Missing custom stage mechanic " + id);
            return null;
        }
        // Fixed names keep the paths that peers use to match networked parts.
        var item = Object.Instantiate(prefab, parent);
        item.name = prefab.name;
        mechanics[id] = item;
        // Prefabs are saved inactive. Give them the parts that belong to this scene first.
        if (id == StageGimmick.Night) item.transform.position = GameManager.Instance.groundTilemap.GetCellCenterWorld(Cell(CustomStage.Width / 2, CustomStage.Height / 2));
        else if (item.TryGetComponent<StageBlackout>(out var blackout))
        {
            // Only one darkness at a time. The switches work with either.
            if (Layout.Uses(StageGimmick.Night)) Object.DestroyImmediate(blackout);
            else blackout.UseImage(Overlay("BlackoutOverlay"));
        }
        if (item.TryGetComponent<Assets.Scripts.Explosions.BoilerPowderTrailIgniterPrefab>(out var fuse))
            fuse.UseScene(GameManager.Instance.groundTilemap, Overlay("ScreenRedOverlay"));
        if (item.TryGetComponent<BoilerTriggerGroundTileHandler>(out var doors)) doors.UseDoors(GameManager.Instance.indestructibleTilemap);
        if (item.TryGetComponent<MagnetIndestructibleTileHandler>(out var magnets))
            magnets.UseMaps(GameManager.Instance.indestructibleTilemap, GameManager.Instance.destructibleTilemap);
        item.SetActive(true);
        return item;
    }

    static UnityEngine.UI.Image Overlay(string name)
    {
        foreach (var image in Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsInactive.Include))
            if (image.name == name && image.gameObject.scene == GameManager.Instance.gameObject.scene) return image;
        return null;
    }

    static void PlaceMechanics(GameManager game, CustomLayout map, int variant, Tilemap walls, Tilemap blocks, Tilemap floor)
    {
        var origin = BattleArenaLayout.Origin;
        Mechanic<BattleMode3PowderTrailController>(3)?.PaintTrail(floor, variant);
        Mechanic<BattleMode4SpringTileController>(4)?.PaintSprings(floor, variant);
        Mechanic<BattleMode6RedirectionController>(6)?.ConfigureArena(variant);
        Mechanic<BattleMode7PortalController>(7)?.ConfigureArena(variant, floor);

        if (map.Uses(8)) Roof(floor);
        Mechanic<BattleMode8RoofController>(8)?.ConfigureArena(variant, origin);

        if (map.Uses(13) && MechanicTile(13, map.Stage.Dark ? 0 : 1) is { } dark)
            foreach (var cell in BattleArenaLayout.LightSwitchCells(variant)) floor.SetTile(cell, dark);

        var magnets = Mechanic<MagnetIndestructibleTileHandler>(14);
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            var cell = Cell(x, y);
            char symbol = BattleArenaLayout.MagnetZoneCell(variant, x, y);
            int direction = BattleArenaLayout.MagnetDirection(symbol);
            if (direction >= 0 && magnets) walls.SetTile(cell, magnets.GetTileForIndex(direction));
            if (symbol == 'D') blocks.SetTile(cell, MechanicTile(14, 0));
            if (symbol == 'F') floor.SetTile(cell, MechanicTile(14, 1));
            if (BattleArenaLayout.IsGrate(variant, x, y)) walls.SetTile(cell, MechanicTile(15, 0));
        }
        if (magnets) magnets.BuildMagnetListAndResetDirection();

        if (map.Uses(9))
        {
            RailTiles = Mechanic<StageMechanic>(9)?.tiles;
            // The mouth of a tunnel comes after the rails, stops and buttons.
            if (map.HasTunnels && RailTiles != null) RailTiles = new List<TileBase>(RailTiles) { StageGimmickArt.Get().tunnel }.ToArray();
            BattleArenaLayout.PaintMinecartRoute(game, variant, false, false);
        }

        if ((map.Uses(18) || map.Uses(19) || map.Uses(21) || map.Uses(StageGimmick.Hazards)) && Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            game.ArenaWarnings = new BattleArenaWarnings(Vector2Int.RoundToInt(floor.GetCellCenterWorld(origin)));

        if (Mechanic<BattleMode18BoilerController>(18) is { } boilers) boilers.Configure(variant, origin, walls, floor);
        if (Mechanic<BattleMode19VolcanoController>(19) is { } volcanoes) volcanoes.Configure(variant, origin, walls, floor);
        if (Mechanic<BattleMode20ReefController>(20) is { } reef)
        {
            reef.Configure(variant, origin, walls, floor, null);
            game.Reef = reef;
        }

        var belts = Mechanic<BattleMode5ConveyorController>(5);
        if (Mechanic<BattleMode21PyramidController>(21) is { } pyramids)
        {
            pyramids.UseBelts(belts);
            pyramids.Configure(variant, origin, walls, blocks, floor);
            game.Pyramid = pyramids;
        }
        if (belts) belts.PaintConveyors(floor, variant);
        if (Mechanic<StageHazards>(StageGimmick.Hazards) is { } hazards)
        {
            hazards.Configure(game, map);
            Mechanic<WorldBlackoutRenderer>(StageGimmick.Night)?.UseLights(hazards.Torches);
        }
    }

    // Stops every machine of the arena where it is. What is only seen, like the darkness, stays.
    public static void Rest()
    {
        foreach (var item in mechanics.Values)
        {
            if (!item) continue;
            foreach (var part in item.GetComponentsInChildren<MonoBehaviour>(true))
                if (part && part is not (AnimatedSpriteRenderer or StageBlackout or WorldBlackoutRenderer or StageMechanic or Mirror.NetworkBehaviour or Mirror.NetworkIdentity)) part.enabled = false;
        }
        if (!GameManager.Instance) return;
        if (GameManager.Instance.TryGetComponent<BattleMode17TractorController>(out var tractor)) tractor.enabled = false;
        if (GameManager.Instance.TryGetComponent<BattleMode16MushroomRespawn>(out var mushrooms)) mushrooms.enabled = false;
    }

    static void Roof(Tilemap floor)
    {
        var item = new GameObject("Roof", typeof(Tilemap), typeof(TilemapRenderer));
        item.transform.SetParent(floor.transform.parent, false);
        var drawing = item.GetComponent<TilemapRenderer>();
        drawing.sharedMaterial = floor.GetComponent<TilemapRenderer>().sharedMaterial;
        drawing.sortingLayerID = floor.GetComponent<TilemapRenderer>().sortingLayerID;
        drawing.sortingOrder = 20;
        item.GetComponent<Tilemap>().tileAnchor = floor.tileAnchor;
    }

    static void PlaceEffects(GameManager game, CustomLayout map)
    {
        var stage = map.Stage;
        // The regrowth and tractor scripts live beside the GameManager in their arenas.
        if (map.Uses(17) && Resources.Load<StageMechanic>("StageEditor/Mechanics/Mechanic 17") is { } tractor)
            game.gameObject.AddComponent<BattleMode17TractorController>().UseArt(tractor.sprites);
        if (map.Uses(16)) game.gameObject.AddComponent<BattleMode16MushroomRespawn>();

        foreach (var effect in new[] { CustomStage.Effect.Rain, CustomStage.Effect.Snow, CustomStage.Effect.Sandstorm,
            CustomStage.Effect.Underwater, CustomStage.Effect.Fish })
        {
            if (!stage.Has(effect)) continue;
            var prefab = Resources.Load<GameObject>("StageEditor/Mechanics/Effect " + effect);
            if (prefab) Object.Instantiate(prefab, game.transform.parent).name = prefab.name;
        }
    }
}
