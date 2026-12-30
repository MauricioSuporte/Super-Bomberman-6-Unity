using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts.Explosions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// Builds everything the stage creator loads at runtime from the finished arenas.
// Run it again after changing a battle scene that lends tiles or a gimmick.
// Batch mode: -executeMethod StageEditorAssetBuilder.Build
public static partial class StageEditorAssetBuilder
{
    const string Art = "Assets/Tiles/StageEditor", Output = "Assets/Resources/StageEditor", Breaks = "Assets/Prefabs/StageEditor";
    const string Sheet = Art + "/StageEditorTiles.png", Tiles = Art + "/StageEditorTiles.asset";

    const string Ice = "World3/Stage_3-5/Tiles_3-5_Palette/", Lab = "World3/Stage_3-6/Tiles_3-6_Palette/";

    // Campaign floors, walls and blocks that work outside of their stage.
    static readonly (string id, string scene, string ground, string wall, string block)[] Campaign =
    {
        ("1-2", "Stage_1-2", "World1/Tiles 1-2_36", "World1/Tiles 1-2_37", "World1/Destrutibles_11"),
        ("1-3", "Stage_1-3", "World1/SNES - Super Bomberman - Story Mode Stages - Stage 3-6_36",
            "World1/SNES - Super Bomberman - Story Mode Stages - Stage 3-6_26", "../Sprites/Tiles/1-3/AnimatedTile"),
        ("1-5", "Stage_1-5", "World1/SNES - Super Bomberman - Story Mode Stages - Stage 6-4_36",
            "../Sprites/Tiles/1-5/AnimatedIndestructible", "World1/Destructible_1-5"),
        ("2-7", "Stage_2-7", "World2/2-7_5", "World2/2-7_2", null),
        // The last official arenas have no scene of their own to copy from.
        ("22", "Stage_3-5", Ice + "Tile_01_06", Ice + "Tile_00_02", Ice + "Destructible_0"),
        ("23", "Stage_3-6", Lab + "Tile_01_01", Lab + "Tile_04_06", Lab + "Destructible_0"),
        ("3-6", "Stage_3-6", "World3/Stage_3-6/Tiles_3-6_Palette/Tile_01_01", "World3/Stage_3-6/Tiles_3-6_Palette/Tile_Obstacle2_00_02",
            "World3/Stage_3-6/Tiles_3-6_Palette/Destructible_0"),
    };

    static readonly Vector3Int Origin = new(-7, 4, 0); // Top left playable cell.

    // Two passes. The first one collects every picture, the second one uses the packed sheet.
    static bool collecting;
    static readonly List<Picture> pictures = new();
    static readonly Dictionary<string, int> pictureByKey = new();
    static Sprite[] packed;
    static readonly Dictionary<string, Texture2D> sources = new();
    static readonly Dictionary<(string, TileBase), TileBase> clones = new();
    static Object container;

    sealed class Picture { public Color32[] pixels; public int size; }

    [MenuItem("Tools/Stage Creator/Rebuild Assets")]
    public static void Build()
    {
        foreach (string folder in new[] { Art, Output + "/Themes", Output + "/Frames", Output + "/Mechanics", Breaks }) Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
        pictures.Clear();
        pictureByKey.Clear();
        clones.Clear();
        packed = null;
        collecting = true;
        BuildAll();
        Pack();

        collecting = false;
        clones.Clear();
        AssetDatabase.DeleteAsset(Tiles);
        container = ScriptableObject.CreateInstance<StageTheme>();
        AssetDatabase.CreateAsset(container, Tiles);
        BuildAll();
        BuildCastle();
        AssetDatabase.SaveAssets();
        foreach (var texture in sources.Values) if (texture) Object.DestroyImmediate(texture);
        sources.Clear();
        BuildScenes();
        BuildAdventure();
        BuildExtras();
        Debug.Log($"[StageCreator] Built {pictures.Count} pictures.");
    }

    // Songs, icons and sounds. Quick to run on its own.
    [MenuItem("Tools/Stage Creator/Build Songs and Sounds")]
    public static void BuildExtras()
    {
        Directory.CreateDirectory(Output + "/Songs");
        AssetDatabase.Refresh();
        void Song(string name, float volume, string loop, string intro = null)
        {
            string path = $"{Output}/Songs/{name}.asset";
            var song = AssetDatabase.LoadAssetAtPath<StageSong>(path);
            if (!song) AssetDatabase.CreateAsset(song = ScriptableObject.CreateInstance<StageSong>(), path);
            song.loop = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/" + loop);
            song.intro = intro == null ? null : AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/" + intro);
            song.volume = volume;
            if (!song.loop) Debug.LogError("Missing song " + loop);
            EditorUtility.SetDirty(song);
        }
        foreach (string name in StageMusic.Relaxed)
        {
            string file = $"Resources/Sounds/StageEditor/{name}.ogg";
            if (AssetImporter.GetAtPath("Assets/" + file) is AudioImporter importer && !importer.loadInBackground)
            {
                // Streaming keeps a two minute song out of the memory of small devices.
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.5f;
                settings.preloadAudioData = false;
                importer.defaultSampleSettings = settings;
                importer.loadInBackground = true;
                importer.SaveAndReimport();
            }
            Song(name, 0.5f, file);
        }
        Song("Title", 0.4f, "Sounds/Title Music 3.wav");
        Song("Normal", 0.5f, "Sounds/Save File Menu Music.wav");
        Song("World", 0.6f, "Sounds/World1Loop.mp3");
        Song("Battle", 0.7f, "Sounds/Pre-Battle Preparations Loop.wav", "Sounds/Pre-Battle Preparations.wav");
        Song("Online", 0.6f, "Sounds/Character Menu Music.wav");
        Song("Achievements", 0.5f, "Sounds/Achievements Menu Music.wav");
        Song("Controls", 0.5f, "Sounds/Controls Menu Music.wav");
        Song("BossRush", 0.5f, "Sounds/Boss Rush Loop.wav", "Sounds/Boss Rush Intro.wav");

        if (AssetImporter.GetAtPath(Output + "/Icons.png") is TextureImporter icons && icons.filterMode != FilterMode.Point)
        {
            icons.textureType = TextureImporterType.Default;
            icons.filterMode = FilterMode.Point;
            icons.textureCompression = TextureImporterCompression.Uncompressed;
            icons.mipmapEnabled = false;
            icons.npotScale = TextureImporterNPOTScale.None;
            icons.alphaIsTransparency = icons.isReadable = true;
            icons.wrapMode = TextureWrapMode.Clamp;
            icons.SaveAndReimport();
        }

        var scene = Open("StageEditor");
        var controller = Find<StageEditorController>(scene);
        var data = new SerializedObject(controller);
        void Sound(string field, string guid) => data.FindProperty(field).objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
        Sound("moveSound", "9095599de31cf8543bb7e82ff2782f12");
        Sound("selectSound", "f4ca5a046054f404aa2ac2df051e75c0");
        Sound("backSound", "30ca55f720379e64ab9b908db035db4c");
        Sound("deniedSound", "2f98cb783cdc9bb4d8ff3b868291f743");
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[StageCreator] Built songs.");
    }

    static void BuildAll()
    {
        foreach (int stage in battle.Keys) BattleStage(stage);
        foreach (var item in Campaign)
        {
            var scene = Open(item.scene);
            var maps = Tilemaps(scene);
            string Path(string tile) => tile == null ? null : tile.StartsWith("..") ? "Assets" + tile.Substring(2) + ".asset" : "Assets/Tiles/" + tile + ".asset";
            var game = Find<GameManager>(scene);
            Theme(item.id, game, Load(Path(item.ground)), Load(Path(item.wall)), Load(Path(item.block)), Grounds(maps, Load(Path(item.ground))));
            if (item.id == "22") IceFrame();
            if (item.id == "23") LabFrame();
            if (item.id == "22") Save(Copy(Find<StageAssets.Stage35SnowfallEffect>(scene).gameObject), "Effect Snow", null);
        }
        HazardPieces();
        GimmickArt();
    }

    static TileBase Load(string path)
    {
        if (path == null) return null;
        var tile = AssetDatabase.LoadAssetAtPath<TileBase>(path);
        if (!tile) throw new FileNotFoundException(path);
        return tile;
    }

    static Scene Open(string name) => EditorSceneManager.OpenScene($"Assets/Scenes/{name}.unity", OpenSceneMode.Single);
    static T Find<T>(Scene scene) where T : Component => scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<T>(true)).FirstOrDefault(item => item);
    static Transform Named(Scene scene, string name) => scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).First(item => item.name == name);
    static Dictionary<string, Tilemap> Tilemaps(Scene scene) => scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Tilemap>(true))
        .GroupBy(map => map.name).ToDictionary(group => group.Key, group => group.First());

    static readonly Dictionary<int, (string ground, string wall, string block)> battle = new()
    {
        [1] = ("BattleMode/1/BattleMode1_0", "BattleMode/1/BattleMode1_2", "BattleMode/1/BattleMode1_3"),
        [2] = ("World1/Ground", "World1/1-1Tiles_10", "../Sprites/Tiles/1-1/AnimatedTile"),
        [3] = ("BattleMode/3/BattleStage3_36", "BattleMode/3/BattleStage3_37", "BattleMode/3/BattleMode3Tiles_0"),
        [4] = ("BattleMode/4/BattleMode_4_19", "BattleMode/4/BattleMode_4_37", "../Sprites/Tiles/BattleMode_4/AnimatedTile_BM4"),
        [5] = ("BattleMode/5/BM 5_2", "BattleMode/5/BM 5_1", "BattleMode/5/BM 5_0"),
        [6] = ("BattleMode/6/BattleMode_6_2", "BattleMode/6/BattleMode_6_1", "BattleMode/6/BattleMode_6_0"),
        [7] = ("BattleMode/7/BattleMOde_7_2", "BattleMode/7/BattleMOde_7_1", "BattleMode/7/BattleMOde_7_0"),
        [8] = ("../Sprites/Tiles/3-1/AnimatedTile", "World3/IndestructibleRedone", "World3/Destructible"),
        [9] = ("BattleMode/9/BattleMode_9_2", "BattleMode/9/BattleMode_9_1", "BattleMode/9/BattleMode_9_0"),
        [10] = ("World1/SNES - Super Bomberman - Story Mode Stages - World 4 Boss Arena_42", "World1/SNES - Super Bomberman - Story Mode Stages - World 4 Boss Arena_35", null),
        [11] = ("BattleMode/11/TilesBM11_6", "BattleMode/11/TilesBM11_1", null),
        [12] = ("World2/2-3 tiles_3", "World2/2-3 tiles_1", "../Sprites/Tiles/2-3/AnimatedTile_Destructible"),
        [13] = ("World1/tiles 1-4_36", "World1/tiles 1-4_24", "../Sprites/Tiles/1-4/Destructible_1-4"),
        [14] = ("World2/Stage_2-1_95", "World2/Stage_2-1_96", "World2/2-1 tiles_3"),
        [15] = ("World2/2-5 tiles_6", null, "World2/2-5 tiles_2"),
        [16] = ("BattleMode/16/Grass", "BattleMode/16/Rock", "BattleMode/16/Mushroom"),
        [17] = ("BattleMode/17/Soil", "BattleMode/17/Pillar", "BattleMode/17/Flower"),
        [18] = ("World2/SNES - Super Bomberman 2 - Story Mode Stages - Stage 2-6_83", "World2/SNES - Super Bomberman 2 - Story Mode Stages - Stage 2-6_280",
            "../Sprites/Tiles/2-2/ResurrectingAnimatedTile_fire"),
        [19] = ("World3/Stage_3-2/Ground-TrailDarker_34", "World3/Stage_3-2/Ground-TrailDarker_4", "World3/Stage_3-2/Destructible"),
        [20] = ("World3/Stage_3-3/3-3Tiles_87", "World3/Stage_3-3/3-3Tiles_76", "World3/Stage_3-3/Destructible_1"),
        [21] = ("World3/Stage_3-4/3-4Tiles_296_144", "World3/Stage_3-4/3-4Tiles_32_176", "World3/Stage_3-4/Destructible_0"),
    };

    static void BattleStage(int stage)
    {
        var scene = Open("BattleMode_" + stage);
        var maps = Tilemaps(scene);
        var game = Find<GameManager>(scene);
        string Path(string tile) => tile == null ? null : tile.StartsWith("..") ? "Assets" + tile.Substring(2) + ".asset" : "Assets/Tiles/" + tile + ".asset";
        var entry = battle[stage];
        var ground = Load(Path(entry.ground));
        var grounds = Grounds(maps, ground);
        // The grass around these drawings has shades that no floor tile has.
        soil = stage == 16 ? pixel => pixel.g > pixel.r + 15 && pixel.g > pixel.b + 15 : null;
        Theme(stage.ToString(), game, ground, Load(Path(entry.wall)), Load(Path(entry.block)), grounds);
        soil = null;
        Frame(stage, maps);
        var ignored = game.groundShadowIgnoredTiles;
        context = stage.ToString();
        var keys = grounds;
        // Some pieces were drawn on the floor of another arena.
        void Floors(params Color32[] colors) => keys = keys.Concat(colors.Select(color => Enumerable.Repeat(color, 256).ToArray())).ToArray();
        if (stage == 4) Floors(new Color32(0, 96, 168, 255), new Color32(0, 136, 200, 255));
        if (stage == 14) Floors(new Color32(96, 128, 64, 255));
        if (stage == 20) Floors(new Color32(152, 208, 168, 255), new Color32(168, 240, 208, 255));

        switch (stage)
        {
            case 3:
                var powder = Copy(Named(scene, "BattleMode3PowderTrail").gameObject);
                Remap(powder, keys);
                Powder(powder.GetComponent<BattleMode3PowderTrailController>());
                Save(powder, "Mechanic 3", null);
                break;
            case 4: Save(Copy(Named(scene, "BattleMode4SpringTiles").gameObject), "Mechanic 4", keys); break;
            case 5: Save(Copy(Named(scene, "BattleMode5Conveyor").gameObject), "Mechanic 5", keys); break;
            case 6:
                var arrows = Named(scene, "BattleMode6Redirection").gameObject;
                Extra("spinner", new[] { "upTile", "rightTile", "downTile", "leftTile" }.Select(name => Tinted(Key(Pixels(Sprites(
                    Reference(arrows, name)).First()), keys), new Color32(255, 211, 48, 255))).ToArray());
                Save(Copy(arrows), "Mechanic 6", keys);
                break;
            case 7: Save(Copy(Named(scene, "BattleMode7Portals").gameObject), "Mechanic 7", keys); break;
            case 8:
                Save(Copy(Named(scene, "BattleMode8RoofController").gameObject), "Mechanic 8", keys);
                Save(Copy(Named(scene, "Rain").gameObject), "Effect Rain", null);
                break;
            case 9:
                Extra("cart", Shrunk(CartSprite((GameObject)Reference(Named(scene, "BattleMode9Minecart").gameObject, "minecartPrefab"))));
                Save(With(Copy(Named(scene, "BattleMode9Minecart").gameObject), ignored), "Mechanic 9", keys);
                break;
            case 11: Save(Copy(Named(scene, "BattleMode11ImpulseRope").gameObject), "Mechanic 11", null); break;
            case 12: Save(With(Copy(Named(scene, "BattleMode9Minecart").gameObject), ignored[10]), "Mechanic 12", keys); break;
            case 13:
                Save(With(Copy(Named(scene, "Stage").gameObject, typeof(StageBlackout), typeof(SwapGroundTileBlackoutHandler), typeof(GroundTileResolver)),
                    ignored[2], ignored[3]), "Mechanic 13", keys);
                break;
            case 14:
                Save(With(Copy(Named(scene, "Stage").gameObject, typeof(PowerGroundTileHandler), typeof(GroundTileResolver), typeof(DestructibleTileResolver),
                        typeof(DynamiteTileHandler), typeof(IndestructibleTileResolver), typeof(MagnetIndestructibleTileHandler)),
                    maps["Destructibles"].GetTile(Origin + new Vector3Int(6, -1, 0)), ignored[0]), "Mechanic 14", keys);
                break;
            case 15:
                Save(With(Copy(Named(scene, "Indestructibles").gameObject, typeof(PassThroughIndestructibleTileHandler), typeof(IndestructibleTileResolver)),
                    ignored[0]), "Mechanic 15", keys);
                break;
            case 17:
                var tractors = new GameObject("Tractors").AddComponent<StageMechanic>();
                var data = new SerializedObject(game.GetComponent<BattleMode17TractorController>());
                tractors.sprites = new[] { "first", "second", "idleBomb" }.Select(field => (Sprite)data.FindProperty(field).objectReferenceValue).ToArray();
                Save(tractors.gameObject, "Mechanic 17", null);
                break;
            case 18:
                Save(Copy(Named(scene, "Stage").gameObject, typeof(GroundTileResolver), typeof(BoilerTriggerGroundTileHandler),
                    typeof(BoilerPowderTrailIgniterPrefab), typeof(BattleMode18BoilerController)), "Mechanic 18", keys);
                break;
            case 19: Save(Copy(Named(scene, "Stage").gameObject, typeof(BattleMode19VolcanoController)), "Mechanic 19", keys); break;
            case 20:
                Save(Copy(Named(scene, "Stage").gameObject, typeof(BattleMode20ReefController)), "Mechanic 20", keys);
                Save(Copy(Named(scene, "Stage33SchoolFishEffect").gameObject), "Effect Fish", null);
                var bubbles = new GameObject("Bubbles");
                foreach (var type in new[] { typeof(StageAssets.Stage33DestructibleBubbleBurst), typeof(StageAssets.Stage33AmbientBubbleEffect) })
                    EditorUtility.CopySerialized(game.GetComponent(type), bubbles.AddComponent(type));
                Save(bubbles, "Effect Underwater", null);
                break;
            case 21:
                Save(Copy(Named(scene, "Stage").gameObject, typeof(BattleMode21PyramidController)), "Mechanic 21", null, keys, "quicksand");
                Save(Copy(Named(scene, "Stage34SandstormEffect").gameObject), "Effect Sandstorm", null);
                break;
        }
    }

    // ----- Pieces of the campaign -----

    static TileBase Piece(string path, Predicate<Color32> floorColors = null)
    {
        soil = floorColors;
        var tile = Clone(Load(path), floorColors == null ? null : Array.Empty<Color32[]>());
        soil = null;
        return tile;
    }

    static Tile Drawn(string name, Color32[] pixels, Tile.ColliderType collider = Tile.ColliderType.Grid)
    {
        var sprite = pixels == null ? null : Register(name, pixels, 16);
        if (collecting) return null;
        var tile = ScriptableObject.CreateInstance<Tile>();
        tile.name = name;
        tile.sprite = sprite;
        tile.colliderType = collider;
        AssetDatabase.AddObjectToAsset(tile, container);
        return tile;
    }

    static void HazardPieces()
    {
        const string worlds = "Assets/Tiles/World", art = "Assets/Sprites/StageAssets/", sounds = "Assets/Sounds/";
        Sprite[] Sheet(string path, params int[] order)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToDictionary(sprite => int.Parse(sprite.name[(sprite.name.LastIndexOf('_') + 1)..]));
            return order.Select(i => all[i]).ToArray();
        }
        Sprite[] Small(Sprite[] sprites) => sprites.Select(sprite => Bake(sprite, null)).ToArray();
        AudioClip Sound(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>(path) ?? throw new FileNotFoundException(path);
        Color32[] All(string path)
        {
            var texture = Source(path);
            return Read(texture, 0, 0, texture.width, texture.height);
        }

        context = "hazards";
        var item = new GameObject("Hazards");
        var pieces = item.AddComponent<StageHazards>();
        Predicate<Color32> purple = pixel => pixel.b > pixel.r + 40 && pixel.b > pixel.g + 60;
        string old = worlds + "2/2-5 tiles_", snow = worlds + "3/Stage_3-5/Tiles_3-5_Palette/Tile_0", lab = worlds + "3/Stage_3-6/Tiles_3-6_Palette/";
        pieces.push = Piece(old + "9.asset");
        // Broken earth around a black pit, so nobody takes it for the grate.
        var pit = new Color32[256];
        int[] ragged = { 1, 0, 1, 2, 1, 0, 0, 1, 2, 1, 1, 0, 1, 2, 0, 1 };
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
        {
            int depth = Mathf.Min(Mathf.Min(x - ragged[y], 15 - x - ragged[(y + 5) % 16]), Mathf.Min(y - ragged[(x + 9) % 16], 15 - y - ragged[(x + 3) % 16]));
            pit[y * 16 + x] = depth < 0 ? default : depth == 0 ? new Color32(40, 24, 8, 255) :
                depth == 1 ? y > 7 ? new Color32(168, 112, 56, 255) : new Color32(112, 72, 32, 255) :
                depth == 2 && y > 7 ? new Color32(72, 40, 16, 255) : new Color32(8, 8, 16, 255);
        }
        pieces.hole = Drawn("Hole", pit);
        pieces.cracked = Piece(old + "31.asset", purple);
        soil = purple;
        var cracks = Key(Pixels(Sprites(Load(old + "31.asset")).First()), Array.Empty<Color32[]>());
        soil = null;
        // The floor that still holds shows only the middle of the cracks.
        for (int i = 0; i < 256; i++) if (new Vector2(i % 16 - 7.5f, i / 16 - 7.5f).magnitude > 3.5f) cracks[i] = default;
        // A loose plate: light on top, shadow below.
        for (int i = 1; i < 15; i++)
        {
            cracks[15 * 16 + i] = cracks[i * 16] = new Color32(248, 232, 176, 255);
            cracks[i] = cracks[i * 16 + 15] = new Color32(96, 64, 32, 255);
        }
        pieces.fragile = Drawn("Fragile", cracks, Tile.ColliderType.None); // Floor, so nothing may stop on it.
        // The same three states on ice. The plate that still holds is the clean floor with a crack in the middle.
        Color32[] smooth = Pixels(Sprites(Load($"Assets/Tiles/{Ice}Tile_01_06.asset")).First()), split = Pixels(Sprites(Load($"Assets/Tiles/{Ice}HoleIce_0.asset")).First());
        for (int i = 0; i < 256; i++) if (new Vector2(i % 16 - 7.5f, i / 16 - 7.5f).magnitude < 4.5f) smooth[i] = split[i];
        for (int i = 1; i < 15; i++)
        {
            smooth[15 * 16 + i] = smooth[i * 16] = new Color32(232, 248, 248, 255);
            smooth[i] = smooth[i * 16 + 15] = new Color32(40, 120, 184, 255);
        }
        pieces.ice = new TileBase[] { Drawn("Ice plate", smooth, Tile.ColliderType.None), Piece($"Assets/Tiles/{Ice}HoleIce_0.asset"), Piece($"Assets/Tiles/{Ice}HoleIce_1.asset") };
        Predicate<Color32> ice = pixel => pixel.r > 150 && pixel.b >= pixel.r + 20;
        pieces.pole = Piece(lab + "Tile_04_04.asset", ice);
        pieces.poleLit = Piece(lab + "IndestructibleLigthing.asset", ice);
        pieces.explosive = Piece(lab + "ExplosionDestructible.asset");
        pieces.rocketBlock = Piece(lab + "Rocket.asset");
        pieces.blocker = Drawn("Blocker", null);
        pieces.igloo = new[] { "5_03", "6_03", "7_03", "5_02", "6_02", "7_02", "5_01", "6_01", "7_01" }
            .Select(name => Piece(snow + name + ".asset", pixel => pixel.b > pixel.r + 40)).ToArray();

        string barrelArt = art + "World 3/3-4/Barril.png", rocketArt = art + "World 3/3-6/Rocket.png";
        pieces.barrelRoll = Sheet(barrelArt, 1, 0);
        Color32[] bare = Read(Source(barrelArt), 48, 0, 48, 48), post = All(art + "World 3/3-4/BarrilPilar.png"), whole = (Color32[])bare.Clone();
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 16; x++)
            if (post[y * 16 + x].a > 0) whole[y * 48 + x] = whole[y * 48 + x + 32] = post[y * 16 + x];
        TileBase[] Nine(string name, Color32[] pixels) => Enumerable.Range(0, 9).Select(i =>
        {
            var part = new Color32[256];
            for (int y = 0; y < 16; y++) Array.Copy(pixels, ((2 - i / 3) * 16 + y) * 48 + i % 3 * 16, part, y * 16, 16);
            return (TileBase)Drawn($"{name} {i}", part);
        }).ToArray();
        pieces.barrelWhole = Nine("Barrel", whole);
        pieces.barrelBare = Nine("Bare barrel", bare);

        pieces.lightning = Small(Sheet("Assets/Sprites/Tiles/3-6/Ligthning.png", 0, 1));
        pieces.rocketTarget = Small(Sheet(art + "World 3/3-6/Rocket Target.png", 0, 1));
        pieces.rocketUp = Sheet(rocketArt, 2, 3, 4, 5);
        pieces.rocketDown = Sheet(rocketArt, 7, 8, 9, 10);
        pieces.rocketBoom = Sheet(rocketArt, 11, 12, 13, 14, 15, 16);
        var penguin = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/StageAssets/3-5/RocketPenguin.prefab");
        Sprite[] Frames(string name) => penguin.GetComponentsInChildren<AnimatedSpriteRenderer>(true).First(part => part.name == name).animationSprite;
        pieces.penguinStand = Frames("RocketPenguin");
        pieces.penguinLaunch = Frames("RocketPenguinLaunching");
        pieces.penguinReload = Frames("RocketPenguinReload");
        pieces.dartSmoke = Frames("RockedAscendShadow");
        pieces.dartUp = Frames("RocketAscend");
        pieces.dartDown = Frames("RocketDescend");
        pieces.dartTarget = Frames("RocketTarget");
        pieces.dartBoom = Frames("RocketExplosion");
        pieces.torch = AssetDatabase.LoadAllAssetsAtPath(art + "Torch.png").OfType<Sprite>().OrderBy(sprite => sprite.name).ToArray();
        // Three chevrons that point to the right.
        var chevrons = new Color32[256];
        for (int y = 1; y < 15; y++)
        for (int x = 0; x < 16; x++)
        {
            int step = x + (int)Mathf.Abs(y - 7.5f);
            if (step >= 6 && x < 15) chevrons[y * 16 + x] = step % 5 is 1 or 2 ? new Color32(255, 255, 255, 255) : step % 5 is 0 or 3 ? new Color32(24, 40, 88, 255) : default;
        }
        pieces.windArrow = collecting ? null : Drawn("Wind arrow", chevrons).sprite;
        if (collecting) Drawn("Wind arrow", chevrons);
        pieces.roof = AssetDatabase.LoadAllAssetsAtPath(art + "World 3/3-5/IgluRoof.png").OfType<Sprite>().First();
        pieces.iglooFronts = new[] { 0, 32 }.Select(x => Register("Igloo front", Read(Source(art + "World 3/3-5/TopIglu.png"), x, 16, 16, 16), 16)).ToArray();

        pieces.snow = AssetDatabase.LoadAllAssetsAtPath(art + "World 3/3-5/SnowBall.png").OfType<Sprite>().OrderBy(sprite => sprite.name).ToArray();
        pieces.springboard = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/StageAssets/Sprint.prefab").GetComponent<SpringLauncher>();
        pieces.snowSfx = Sound("Assets/Sounds/SnowBall.wav"); // The one of stage 3-5, which the peers know too.
        pieces.crackSfx = Sound("Assets/Resources/Sounds/Fragile.mp3");
        pieces.shockSfx = Sound(sounds + "Stage_3-6/Shock.mp3");
        pieces.launchSfx = Sound(sounds + "RocketLaunch.wav");
        pieces.descendSfx = Sound(sounds + "RocketDescend.wav");
        pieces.boomSfx = Sound(sounds + "RocketExplosion.wav");
        pieces.barrelSfx = Sound(sounds + "BarrelBounce.wav");
        pieces.roofSfx = Sound("Assets/Sounds/StageAssets/RoofIgluFly.wav");
        pieces.thunderSfx = Sound(sounds + "Explosions/EruptionFall.wav");
        pieces.quakeSfx = Sound(sounds + "Explosions/EruptionStart.wav");
        Extra("miniature", Shrunk(Sprites(Load(lab + "Rocket.asset")).First()), Shrunk(pieces.torch[0]), Shrunk(pieces.penguinStand[0]), Shrunk(pieces.roof));

        void Answer(MonoBehaviour resolver, params TileBase[] tiles)
        {
            var data = new SerializedObject(resolver);
            var groups = data.FindProperty("groups");
            groups.arraySize = 1;
            var group = groups.GetArrayElementAtIndex(0);
            group.FindPropertyRelative("id").stringValue = "";
            group.FindPropertyRelative("handler").objectReferenceValue = pieces;
            var list = group.FindPropertyRelative("tiles");
            list.arraySize = tiles.Length;
            for (int i = 0; i < tiles.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = tiles[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        Answer(item.AddComponent<IndestructibleTileResolver>(), new[] { pieces.push, pieces.blocker }.Concat(pieces.barrelWhole).Concat(pieces.barrelBare).Concat(pieces.igloo).ToArray());
        Answer(item.AddComponent<DestructibleTileResolver>(), pieces.explosive, pieces.rocketBlock);
        Save(item, "Mechanic " + StageGimmick.Hazards, null);

        // The darkness of stage 3-4, over the whole arena.
        var night = Copy(Find<WorldBlackoutRenderer>(Open("Stage_3-4")).gameObject, typeof(StageBlackout), typeof(WorldBlackoutRenderer));
        var room = new GameObject("Room") { layer = LayerMask.NameToLayer("Ignore Raycast") }.AddComponent<BoxCollider2D>();
        room.transform.SetParent(night.transform, false);
        room.isTrigger = true;
        room.size = new Vector2(20f, 18f);
        night.transform.position = Vector3.zero;
        var overlay = new SerializedObject(night.GetComponent<WorldBlackoutRenderer>());
        overlay.FindProperty("roomBounds").objectReferenceValue = room;
        overlay.FindProperty("roomLights").arraySize = 0;
        overlay.FindProperty("roomLightRadius").floatValue = 2f;
        overlay.ApplyModifiedPropertiesWithoutUndo();
        var blackout = new SerializedObject(night.GetComponent<StageBlackout>());
        blackout.FindProperty("onlyForWorldStage").boolValue = false;
        blackout.FindProperty("startActive").boolValue = true;
        blackout.FindProperty("worldOverlay").objectReferenceValue = night.GetComponent<WorldBlackoutRenderer>();
        blackout.ApplyModifiedPropertiesWithoutUndo();
        foreach (Transform child in night.transform.Cast<Transform>().ToArray()) if (child != room.transform) Object.DestroyImmediate(child.gameObject);
        Save(night, "Mechanic " + StageGimmick.Night, null);
    }

    // ----- Themes and frames -----

    static string context = "";
    static Predicate<Color32> soil; // Marks more colors as floor while it is set.

    static void Theme(string id, GameManager game, TileBase ground, TileBase wall, TileBase block, Color32[][] grounds)
    {
        context = id;
        var theme = ScriptableObject.CreateInstance<StageTheme>();
        theme.ground = Clone(ground, null);
        // This pillar shares its outer pixels with the floor on purpose.
        // The blue around the furnace of stage 13 is its old floor, a bit out of place. The furnace itself has no blue.
        var marked = soil;
        if (id == "13") soil = pixel => pixel.b > pixel.r + 80;
        theme.wall = wall ? Clone(wall, id == "5" ? null : grounds) : null;
        soil = marked;
        theme.block = block ? Clone(block, grounds) : null;
        if (id == "22")
        {
            // Two snowmen take turns. Their feet are part of the floor below.
            theme.otherWall = Clone(Load($"Assets/Tiles/{Ice}Tile_01_02.asset"), grounds);
            theme.wallFoot = Clone(Load($"Assets/Tiles/{Ice}Tile_Added_00_10.asset"), null);
            theme.otherWallFoot = Clone(Load($"Assets/Tiles/{Ice}Tile_Added_01_10.asset"), null);
        }
        var broken = block ? game.GetDestructiblePrefab(block) : null;
        if (broken)
        {
            var copy = Object.Instantiate(broken.gameObject);
            copy.name = "Break " + id;
            Remap(copy, grounds);
            if (!collecting) theme.breakEffect = PrefabUtility.SaveAsPrefabAsset(copy, $"{Breaks}/Break {id}.prefab").GetComponent<Destructible>();
            Object.DestroyImmediate(copy);
        }
        Write(theme, $"{Output}/Themes/Theme {id}.asset");
    }

    static void Write(Object asset, string path)
    {
        if (collecting) { Object.DestroyImmediate(asset); return; }
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(asset, path);
    }

    static void Frame(int stage, Dictionary<string, Tilemap> maps)
    {
        if (collecting) return;
        var cells = new Dictionary<(byte, TileBase, byte), List<Vector3Int>>();
        foreach (var (name, layer) in new[] { ("Water", (byte)0), ("Ground", (byte)0), ("Indestructibles", (byte)1) })
        {
            if (!maps.TryGetValue(name, out var map)) continue;
            map.CompressBounds();
            foreach (var cell in map.cellBounds.allPositionsWithin)
            {
                int x = cell.x - Origin.x, y = Origin.y - cell.y;
                var tile = map.GetTile(cell);
                if (!tile || CustomStage.InBounds(x, y)) continue;
                // The scenes reflect the pieces of one side to draw the other.
                var matrix = map.GetTransformMatrix(cell);
                byte turn = (byte)Mathf.Max(0, Enumerable.Range(0, 8).ToList().FindIndex(one => CustomArena.Turn(one) == matrix));
                if (!cells.TryGetValue((layer, tile, turn), out var list)) cells.Add((layer, tile, turn), list = new List<Vector3Int>());
                list.Add(cell);
            }
        }
        var frame = ScriptableObject.CreateInstance<StageFrame>();
        frame.parts = cells.Select(pair => new StageFrame.Part { layer = pair.Key.Item1, tile = pair.Key.Item2, turn = pair.Key.Item3, cells = pair.Value.ToArray() }).ToArray();
        Write(frame, $"{Output}/Frames/Frame {stage}.asset");
    }

    // Snow around a sheet of ice, from the first room of stage 3-5.
    static void IceFrame()
    {
        var cells = new List<(string tile, int x, int y, byte turn)>();
        foreach (var (y, row) in new[] { (5, "07"), (-7, "04") })
        {
            cells.Add(("00_" + row, -8, y, 0));
            for (int x = -7; x < 6; x++) cells.Add(((x % 2 != 0 ? "01_" : "02_") + row, x, y, 0));
            cells.Add(("03_" + row, 6, y, 0));
        }
        for (int y = -6; y < 5; y++)
        {
            string side = y % 2 == 0 ? "03_05" : "03_06";
            cells.Add((side, 6, y, 0));
            cells.Add((side, -8, y, 4));
        }
        for (int y = -7; y < 7; y++) foreach (int x in new[] { -9, 7 }) cells.Add(("00_08", x, y, 0));
        for (int x = -8; x < 7; x++) cells.Add(("00_08", x, 6, 0));
        Frame("22", Ice + "Tile_", cells);
    }

    // The machines on both sides of stage 3-6, closed at the top with others from the same sheet.
    static void LabFrame()
    {
        var cells = new List<(string tile, int x, int y, byte turn)>();
        for (int y = -6; y < 6; y++)
        {
            cells.Add(($"14_{5 - y:00}", 6, y, 0));
            cells.Add(($"15_{5 - y:00}", 7, y, 0));
            cells.Add(($"14_{5 - y:00}", -8, y, 4));
            cells.Add(($"15_{5 - y:00}", -9, y, 4));
        }
        int[] top = { 1, 2, 3, 13, 9, 10, 1, 11, 12, 13, 2, 3, 1 }, bottom = { 14, 15, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 14 };
        for (int i = 0; i < top.Length; i++) cells.Add(($"{top[i]:00}_00", i - 7, 5, 0));
        for (int i = 0; i < bottom.Length; i++) cells.Add(($"{bottom[i]:00}_12", i - 9, -7, 0));
        Frame("23", Lab + "Tile_", cells);
    }

    static void Frame(string id, string folder, List<(string tile, int x, int y, byte turn)> cells)
    {
        if (collecting) return;
        var frame = ScriptableObject.CreateInstance<StageFrame>();
        frame.parts = cells.GroupBy(cell => (cell.tile, cell.turn)).Select(group => new StageFrame.Part
        {
            layer = 1,
            turn = group.Key.turn,
            tile = Load($"Assets/Tiles/{folder}{group.Key.tile}.asset"),
            cells = group.Select(cell => new Vector3Int(cell.x, cell.y, 0)).ToArray()
        }).ToArray();
        Write(frame, $"{Output}/Frames/Frame {id}.asset");
    }

    // Every floor picture that may show behind a tile of this scene.
    static Color32[][] Grounds(Dictionary<string, Tilemap> maps, TileBase ground)
    {
        var result = Sprites(ground).Select(Pixels).Where(pixels => pixels != null).ToList();
        if (maps.TryGetValue("Ground", out var map))
        {
            map.CompressBounds();
            // Tiles with a job, such as belts and rails, are drawings and not floor.
            var pieces = new HashSet<Object>();
            foreach (var part in map.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)))
            {
                if (!part) continue;
                var data = new SerializedObject(part).GetIterator();
                while (data.Next(true))
                    if (data.propertyType == SerializedPropertyType.ObjectReference && data.objectReferenceValue is TileBase piece &&
                        (part is not GameManager || data.propertyPath.StartsWith("groundShadowIgnoredTiles"))) pieces.Add(piece);
            }
            var used = new List<TileBase>();
            foreach (var cell in map.cellBounds.allPositionsWithin) if (map.GetTile(cell) is { } tile && tile && !pieces.Contains(tile)) used.Add(tile);
            var common = used
                .GroupBy(tile => tile).OrderByDescending(group => group.Count()).Take(6);
            foreach (var group in common) result.AddRange(Sprites(group.Key).Select(Pixels).Where(pixels => pixels != null));
        }
        return result.ToArray();
    }

    static IEnumerable<Sprite> Sprites(Object source)
    {
        var data = new SerializedObject(source).GetIterator();
        while (data.Next(true))
            if (data.propertyType == SerializedPropertyType.ObjectReference && data.objectReferenceValue is Sprite sprite) yield return sprite;
    }

    // ----- Gimmick prefabs -----

    static GameObject Copy(GameObject original, params Type[] keep)
    {
        var copy = Object.Instantiate(original);
        copy.transform.SetParent(null);
        copy.transform.SetPositionAndRotation(original.transform.position, original.transform.rotation);
        foreach (var map in copy.GetComponentsInChildren<Tilemap>(true).Where(map => map.gameObject != copy).ToArray())
            if (map) Object.DestroyImmediate(map.gameObject);
        if (keep.Length == 0) return copy;
        for (int pass = 0; pass < 6; pass++)
            foreach (var part in copy.GetComponents<Component>())
                if (part && part is not Transform && !keep.Contains(part.GetType()) && !Needed(copy, part)) Object.DestroyImmediate(part);
        return copy;
    }

    static bool Needed(GameObject item, Component part) => item.GetComponents<Component>().Any(other => other && other != part &&
        other.GetType().GetCustomAttributes(typeof(RequireComponent), true).Cast<RequireComponent>()
            .Any(need => new[] { need.m_Type0, need.m_Type1, need.m_Type2 }.Any(type => type != null && type.IsInstanceOfType(part))));

    static GameObject With(GameObject item, params TileBase[] tiles)
    {
        item.AddComponent<StageMechanic>().tiles = tiles;
        return item;
    }

    static void Save(GameObject item, string name, Color32[][] keys, Color32[][] someKeys = null, string opaqueField = null)
    {
        if (keys != null) Remap(item, keys);
        if (someKeys != null) Remap(item, someKeys, opaqueField);
        // References into the original scene cannot be saved. Clear them so nothing is left dangling.
        foreach (var part in item.GetComponentsInChildren<Component>(true))
        {
            if (!part || part is Transform) continue;
            var data = new SerializedObject(part);
            var field = data.GetIterator();
            while (field.Next(true))
            {
                if (field.propertyType != SerializedPropertyType.ObjectReference || field.name == "m_GameObject") continue;
                var target = field.objectReferenceValue is Component other ? other.gameObject : field.objectReferenceValue as GameObject;
                if (target && !EditorUtility.IsPersistent(target) && !target.transform.IsChildOf(item.transform)) field.objectReferenceValue = null;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        item.name = name;
        // Effects start by themselves. Mechanics wait until the arena hands over its overlays.
        if (name.StartsWith("Mechanic")) item.SetActive(false);
        if (!collecting) PrefabUtility.SaveAsPrefabAsset(item, $"{Output}/Mechanics/{name}.prefab");
        Object.DestroyImmediate(item);
    }

    static void Remap(GameObject item, Color32[][] grounds, string opaqueField = null)
    {
        foreach (var part in item.GetComponentsInChildren<Component>(true))
        {
            if (!part || part is Transform) continue;
            var data = new SerializedObject(part);
            var field = data.GetIterator();
            while (field.Next(true))
            {
                if (field.propertyType != SerializedPropertyType.ObjectReference) continue;
                var keys = opaqueField != null && field.propertyPath.StartsWith(opaqueField) ? null : grounds;
                if (field.objectReferenceValue is TileBase tile) { var next = Clone(tile, keys); if (!collecting) field.objectReferenceValue = next; }
                else if (field.objectReferenceValue is Sprite sprite) { var next = Bake(sprite, keys); if (!collecting) field.objectReferenceValue = next; }
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // Powder paths may fork in custom stages. Compose the missing joints from the straight pieces.
    static void Powder(BattleMode3PowderTrailController controller)
    {
        var data = new SerializedObject(controller);
        var tiles = data.FindProperty("powderGroundTiles");
        var scene = SceneManager.GetActiveScene();
        var original = new SerializedObject(Named(scene, "BattleMode3PowderTrail").GetComponent<BattleMode3PowderTrailController>());
        var keys = Grounds(Tilemaps(scene), Load("Assets/Tiles/BattleMode/3/BattleStage3_36.asset"));
        Color32[] Straight(int index) => Key(Pixels(Sprites(original.FindProperty("powderGroundTiles").GetArrayElementAtIndex(index).objectReferenceValue).First()), keys);
        Color32[] across = Straight(0), upright = Straight(2);
        tiles.arraySize = 13;
        for (int joint = 0; joint < 5; joint++)
        {
            // Closed at the top, right, bottom and left. The last one is a full crossing.
            var pixels = Joint(across, upright, joint);
            var sprite = Register($"powder {joint}", pixels, 16);
            if (collecting) continue;
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.name = "Powder joint " + joint;
            tile.sprite = sprite;
            tile.colliderType = Tile.ColliderType.None;
            AssetDatabase.AddObjectToAsset(tile, container);
            tiles.GetArrayElementAtIndex(8 + joint).objectReferenceValue = tile;
        }
        SerializedProperty rows = original.FindProperty("horizontalExplosionSprites"), columns = original.FindProperty("verticalExplosionSprites");
        var blasts = data.FindProperty("jointExplosionSprites");
        blasts.arraySize = rows.arraySize;
        for (int i = 0; i < rows.arraySize; i++)
        {
            var row = Key(Pixels((Sprite)rows.GetArrayElementAtIndex(i).objectReferenceValue), keys);
            var column = Key(Pixels((Sprite)columns.GetArrayElementAtIndex(i).objectReferenceValue), keys);
            var sprite = Register($"powder blast {i}", Joint(row, column, 4), 16);
            if (!collecting) blasts.GetArrayElementAtIndex(i).objectReferenceValue = sprite;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    static Color32[] Joint(Color32[] across, Color32[] upright, int closed)
    {
        var result = new Color32[256];
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
        {
            int i = y * 16 + x;
            bool useAcross = across[i].a > 0 && !(closed == 1 && x > 9 || closed == 3 && x < 6);
            bool useUpright = upright[i].a > 0 && !(closed == 0 && y > 9 || closed == 2 && y < 6); // Rows grow upwards.
            result[i] = useAcross ? across[i] : useUpright ? upright[i] : default;
        }
        return result;
    }

    // ----- Pictures -----

    static TileBase Clone(TileBase tile, Color32[][] grounds)
    {
        if (!tile) return null;
        string key = context + (grounds == null ? " opaque" : "");
        if (clones.TryGetValue((key, tile), out var known)) return known;
        var sprites = Sprites(tile).ToArray();
        if (collecting)
        {
            foreach (var sprite in sprites) Bake(sprite, grounds);
            return clones[(key, tile)] = tile;
        }
        var copy = Object.Instantiate(tile);
        copy.name = $"{context} {tile.name}";
        var data = new SerializedObject(copy);
        var field = data.GetIterator();
        while (field.Next(true))
        {
            if (field.propertyType == SerializedPropertyType.ObjectReference && field.objectReferenceValue is Sprite sprite)
                field.objectReferenceValue = Bake(sprite, grounds);
            // The outline of a cut out picture must not change what blocks a player.
            if (field.name is "m_ColliderType" or "m_TileColliderType" && field.intValue == (int)Tile.ColliderType.Sprite)
                field.intValue = (int)Tile.ColliderType.Grid;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.AddObjectToAsset(copy, container);
        return clones[(key, tile)] = copy;
    }

    static Sprite Bake(Sprite sprite, Color32[][] grounds)
    {
        var pixels = Pixels(sprite);
        if (pixels == null) return sprite; // Larger art stays where it is.
        return Register(null, grounds == null ? pixels : Key(pixels, grounds), 16);
    }

    static Sprite Register(string label, Color32[] pixels, int size)
    {
        var hash = new Hash128();
        hash.Append(size);
        hash.Append(pixels.SelectMany(pixel => new[] { pixel.r, pixel.g, pixel.b, pixel.a }).ToArray());
        string key = hash.ToString();
        if (!pictureByKey.TryGetValue(key, out int index))
        {
            if (!collecting) throw new InvalidOperationException("A picture appeared after packing: " + label);
            pictureByKey.Add(key, index = pictures.Count);
            pictures.Add(new Picture { pixels = pixels, size = size });
        }
        return collecting ? null : packed[index];
    }

    static Color32[] Pixels(Sprite sprite)
    {
        if (!sprite) return null;
        string path = AssetDatabase.GetAssetPath(sprite.texture);
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
        var rect = sprite.rect;
        if (Mathf.RoundToInt(rect.width) != 16 || Mathf.RoundToInt(rect.height) != 16) return null;
        var texture = Source(path);
        return texture.width == sprite.texture.width ? Read(texture, Mathf.RoundToInt(rect.x), Mathf.RoundToInt(rect.y), 16, 16) : null;
    }

    static Texture2D Source(string path)
    {
        if (sources.TryGetValue(path, out var texture)) return texture;
        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        texture.LoadImage(File.ReadAllBytes(path));
        return sources[path] = texture;
    }

    static Color32[] Read(Texture2D texture, int left, int bottom, int width, int height)
    {
        var all = texture.GetPixels32();
        var result = new Color32[width * height];
        for (int y = 0; y < height; y++) Array.Copy(all, (bottom + y) * texture.width + left, result, y * width, width);
        return result;
    }

    // Clears the floor around a drawing. Only pixels that match a floor of the same
    // arena and connect to the edge of the tile disappear.
    static Color32[] Key(Color32[] pixels, Color32[][] grounds)
    {
        const int size = 16, tolerance = 6;
        var result = (Color32[])pixels.Clone();
        var open = new Stack<int>();
        var seen = new bool[size * size];
        for (int i = 0; i < size; i++) foreach (int edge in new[] { i, (size - 1) * size + i, i * size, i * size + size - 1 }) open.Push(edge);
        while (open.Count > 0)
        {
            int i = open.Pop();
            if (seen[i] || !Floor(i)) continue;
            seen[i] = true;
            result[i] = default;
            int x = i % size, y = i / size;
            if (x > 0) open.Push(i - 1);
            if (x < size - 1) open.Push(i + 1);
            if (y > 0) open.Push(i - size);
            if (y < size - 1) open.Push(i + size);
        }
        return result;

        bool Floor(int i)
        {
            var pixel = pixels[i];
            if (pixel.a == 0 || soil != null && soil(pixel)) return true;
            foreach (var ground in grounds)
            {
                var other = ground[i];
                if (other.a > 0 && Mathf.Abs(pixel.r - other.r) <= tolerance && Mathf.Abs(pixel.g - other.g) <= tolerance &&
                    Mathf.Abs(pixel.b - other.b) <= tolerance) return true;
            }
            return false;
        }
    }

    static void Pack()
    {
        const int width = 512;
        var order = Enumerable.Range(0, pictures.Count).OrderByDescending(i => pictures[i].size).ToArray();
        var places = new Vector2Int[pictures.Count];
        int x = 0, y = 0, row = 0;
        foreach (int i in order)
        {
            int size = pictures[i].size;
            if (x + size > width) { x = 0; y += row; row = 0; }
            places[i] = new Vector2Int(x, y);
            x += size;
            row = Mathf.Max(row, size);
        }
        int height = Mathf.NextPowerOfTwo(y + row);
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.SetPixels32(new Color32[width * height]);
        for (int i = 0; i < pictures.Count; i++) texture.SetPixels32(places[i].x, places[i].y, pictures[i].size, pictures[i].size, pictures[i].pixels);
        File.WriteAllBytes(Sheet, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(Sheet);

        var importer = (TextureImporter)AssetImporter.GetAtPath(Sheet);
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.mipmapEnabled = false;
        importer.isReadable = true; // Stage previews copy the pixels.
        importer.maxTextureSize = 4096;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteGenerateFallbackPhysicsOutline = false;
        settings.spriteExtrude = 0;
        importer.SetTextureSettings(settings);
        var factories = new SpriteDataProviderFactories();
        factories.Init();
        var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        var old = provider.GetSpriteRects().GroupBy(rect => rect.name).ToDictionary(group => group.Key, group => group.First().spriteID);
        var rects = places.Select((place, i) => new SpriteRect
        {
            name = $"Tile {i:000}",
            rect = new Rect(place.x, place.y, pictures[i].size, pictures[i].size),
            alignment = SpriteAlignment.Center,
            pivot = new Vector2(0.5f, 0.5f),
            spriteID = old.TryGetValue($"Tile {i:000}", out var id) ? id : GUID.Generate()
        }).ToArray();
        provider.SetSpriteRects(rects);
        provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(rect => new SpriteNameFileIdPair(rect.name, rect.spriteID)));
        provider.Apply();
        importer.SaveAndReimport();
        var sprites = AssetDatabase.LoadAllAssetsAtPath(Sheet).OfType<Sprite>().ToDictionary(sprite => sprite.name);
        packed = rects.Select(rect => sprites[rect.name]).ToArray();
    }

    // ----- Editor art -----

    static void GimmickArt()
    {
        var art = ScriptableObject.CreateInstance<StageGimmickArt>();
        context = "art";
        if (collecting) { Object.DestroyImmediate(art); return; }

        TileBase[] Many(int mechanic, string field) => Field(mechanic, field, out var data) is { isArray: true } list
            ? Enumerable.Range(0, list.arraySize).Select(i => (TileBase)list.GetArrayElementAtIndex(i).objectReferenceValue).ToArray() : Array.Empty<TileBase>();
        TileBase One(int mechanic, string field) => (TileBase)Field(mechanic, field, out _).objectReferenceValue;
        TileBase[] Held(int mechanic) => Prefab(mechanic).GetComponent<StageMechanic>().tiles;
        TileBase[] Roof(string field)
        {
            var list = Field(8, "roofTiles", out _);
            return Enumerable.Range(0, list.arraySize).Select(i => (TileBase)list.GetArrayElementAtIndex(i).FindPropertyRelative(field).objectReferenceValue).ToArray();
        }

        art.belts = Many(5, "conveyorGroundTiles");
        art.beltReverse = Many(5, "reverseDirectionTiles")[0];
        art.beltSpeed = Many(5, "speedToggleTiles")[0];
        art.sands = Many(21, "quicksand");
        art.pyramid = Many(21, "pyramid");
        art.spring = Many(4, "springGroundTiles")[0];
        art.powder = Many(3, "powderGroundTiles");
        art.arrows = new[] { One(6, "upTile"), One(6, "rightTile"), One(6, "downTile"), One(6, "leftTile") };
        art.portals = new[] { One(7, "bluePortal"), One(7, "redPortal"), One(7, "greenPortal") };
        art.bushOpen = Roof("openTile");
        art.bushClosed = Roof("closedTile");
        art.rails = Held(9);
        art.tunnel = Held(12)[0];
        art.lights = Held(13);
        art.magnets = new[] { One(14, "magnetUp"), One(14, "magnetRight"), One(14, "magnetDown"), One(14, "magnetLeft") };
        art.dynamite = Held(14)[0];
        art.powerGround = Held(14)[1];
        art.grate = Held(15)[0];
        art.boiler = Many(18, "body");
        art.fuse = Many(18, "rails");
        art.socket = One(18, "socket");
        art.volcano = Many(19, "mountain");
        art.coral = Many(20, "coral");
        art.wheels = new[] { One(20, "wheelCounterClockwise"), One(20, "wheelClockwise") };
        art.geyser = (Sprite)new SerializedObject(Prefab(20).GetComponentInChildren<GeyserLauncherBootstrap>(true)).FindProperty("geyserSprite").objectReferenceValue;
        var flows = Field(20, "currents", out _);
        art.currents = Enumerable.Range(0, 4).Select(i => ((GameObject)flows.GetArrayElementAtIndex(i).objectReferenceValue).GetComponent<SpriteRenderer>().sprite).ToArray();
        var pieces = Prefab(StageGimmick.Hazards).GetComponent<StageHazards>();
        art.fragile = pieces.fragile;
        art.push = pieces.push;
        art.hole = pieces.hole;
        art.ice = pieces.ice;
        art.pole = pieces.pole;
        art.explosive = pieces.explosive;
        art.rocketBlock = pieces.rocketBlock;
        art.barrel = pieces.barrelWhole;
        art.igloo = pieces.igloo;
        art.roof = pieces.roof;
        art.shock = pieces.lightning[0];
        art.torch = pieces.torch[0];
        art.penguin = pieces.penguinStand[0];
        art.snowball = pieces.snow[0];
        art.springboard = pieces.springboard.GetComponent<SpriteRenderer>().sprite;
        art.eyes = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlackoutVisibleParts.mat");
        art.drawings = new[] { StagePainter.Picture(art.rocketBlock), art.torch, art.penguin, art.roof };
        art.miniatures = extras["miniature"];
        art.cart = extras["cart"][0];
        art.spinners = extras["spinner"];
        Write(art, $"{Output}/Gimmick Art.asset");
    }

    static GameObject Prefab(int mechanic) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Output}/Mechanics/Mechanic {mechanic}.prefab");

    // Pictures that only the editor shows. They are packed with the others.
    static readonly Dictionary<string, Sprite[]> extras = new();
    static void Extra(string name, params Color32[][] pictures) => extras[name] = pictures.Select(pixels => Register(name, pixels, 16)).ToArray();

    static Object Reference(GameObject item, string field)
    {
        foreach (var part in item.GetComponents<MonoBehaviour>())
            if (new SerializedObject(part).FindProperty(field) is { } property) return property.objectReferenceValue;
        throw new MissingFieldException(item.name + " has no " + field);
    }

    static Color32[] Tinted(Color32[] pixels, Color32 tint) => pixels.Select(pixel =>
        new Color32((byte)(pixel.r * tint.r / 255), (byte)(pixel.g * tint.g / 255), (byte)(pixel.b * tint.b / 255), pixel.a)).ToArray();

    // Fits a larger drawing into one cell.
    static Color32[] Shrunk(Sprite sprite)
    {
        int width = Mathf.RoundToInt(sprite.rect.width), height = Mathf.RoundToInt(sprite.rect.height), side = Mathf.Max(width, height);
        var source = Read(Source(AssetDatabase.GetAssetPath(sprite.texture)), Mathf.RoundToInt(sprite.rect.x), Mathf.RoundToInt(sprite.rect.y), width, height);
        var result = new Color32[256];
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
        {
            int a = x * side / 16 - (side - width) / 2, b = y * side / 16 - (side - height) / 2;
            if (a >= 0 && a < width && b >= 0 && b < height) result[y * 16 + x] = source[b * width + a];
        }
        return result;
    }

    static Sprite CartSprite(GameObject cart)
    {
        var renderers = cart.GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        return (renderers.FirstOrDefault(item => item.name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0) ?? renderers[0]).idleSprite;
    }

    static SerializedProperty Field(int mechanic, string field, out SerializedObject data)
    {
        foreach (var part in Prefab(mechanic).GetComponents<MonoBehaviour>())
        {
            data = new SerializedObject(part);
            if (data.FindProperty(field) is { } property) return property;
        }
        throw new MissingFieldException($"Mechanic {mechanic} has no {field}.");
    }

    // ----- Scenes -----

    static void Borrow(string from, Action<Scene> take)
    {
        var other = EditorSceneManager.OpenScene($"Assets/Scenes/{from}.unity", OpenSceneMode.Additive);
        take(other);
        EditorSceneManager.CloseScene(other, true);
    }

    static void BorrowOverlays(Scene scene, Transform canvas)
    {
        foreach (var (owner, overlay) in new[] { (13, "BlackoutOverlay"), (18, "ScreenRedOverlay") })
            Borrow("BattleMode_" + owner, other =>
            {
                var copy = Object.Instantiate(Named(other, overlay).gameObject);
                SceneManager.MoveGameObjectToScene(copy, scene);
                copy.name = overlay;
                copy.transform.SetParent(canvas, false);
                copy.SetActive(false);
            });
    }

    // An empty copy of the first arena. CustomArena fills it when the match starts.
    static void ArenaScene(int stage, string arena)
    {
        AssetDatabase.DeleteAsset(arena);
        AssetDatabase.CopyAsset("Assets/Scenes/BattleMode_1.unity", arena);
        var scene = EditorSceneManager.OpenScene(arena, OpenSceneMode.Single);
        var maps = Tilemaps(scene);
        foreach (var map in maps.Values) map.ClearAllTiles();
        // Geysers sit between the floor and the tiles that fall in Sudden Death.
        maps["Ground"].GetComponent<TilemapRenderer>().sortingOrder = -2;
        BorrowOverlays(scene, Named(scene, "Canvas"));
        // The trees and animals that watch the first room of stage 3-5.
        if (stage == BuiltInArenas.Ice)
            Borrow("Stage_3-5", other =>
            {
                var audience = new GameObject("Audience");
                SceneManager.MoveGameObjectToScene(audience, scene);
                foreach (var part in other.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToArray())
                {
                    if (PrefabUtility.GetNearestPrefabInstanceRoot(part.gameObject) != part.gameObject) continue;
                    if (!PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(part.gameObject).StartsWith("Assets/Prefabs/StageAssets/3-5/")) continue;
                    Vector2 place = part.position;
                    bool border = place.x is < -7.4f or > 5.9f || place.y < -6.9f; // The rabbit would hide a corner of the board.
                    if (!border || Mathf.Abs(place.x) > 10f || Mathf.Abs(place.y) > 8f) continue;
                    var copy = Object.Instantiate(part.gameObject, audience.transform);
                    copy.name = part.name;
                    copy.transform.SetPositionAndRotation(part.position, part.rotation);
                    copy.transform.localScale = part.lossyScale;
                    copy.SetActive(true);
                    Debug.Log($"[StageCreator] {copy.name} at {place}");
                }
            });
        EditorSceneManager.SaveScene(scene);
    }

    static void BuildScenes()
    {
        const string editor = "Assets/Scenes/StageEditor.unity";
        var arenas = new[] { BattleArenaLayout.CustomStage, BuiltInArenas.Ice, BuiltInArenas.Electric, BuiltInArenas.Castle }.ToDictionary(stage => stage, stage => $"Assets/Scenes/BattleMode_{stage}.unity");
        foreach (var (stage, arena) in arenas) ArenaScene(stage, arena);

        if (!File.Exists(editor))
        {
            var room = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 7f;
            var pixels = camera.gameObject.AddComponent<UnityEngine.U2D.PixelPerfectCamera>();
            pixels.assetsPPU = 16;
            pixels.refResolutionX = 256;
            pixels.refResolutionY = 224;
            pixels.upscaleRT = pixels.cropFrameX = pixels.cropFrameY = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            new GameObject("Stage Editor").AddComponent<StageEditorController>();
            EditorSceneManager.SaveScene(room, editor);
        }
        var scenes = EditorBuildSettings.scenes.ToList();
        foreach (string path in arenas.Values.Append(editor))
            if (scenes.All(item => item.path != path)) scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();
    }
}
