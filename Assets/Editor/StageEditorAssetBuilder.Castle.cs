using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// The castle with brick walls. No arena wears it, so its sheet is cut here and not copied from a scene.
public static partial class StageEditorAssetBuilder
{
    const string CastleId = "24", CastleSheet = Art + "/CastleTiles.png", CastleTiles = Art + "/CastleTiles.asset";

    [MenuItem("Tools/Stage Creator/Build Castle Tiles")]
    public static void BuildCastle()
    {
        CutCastle();
        var sprites = AssetDatabase.LoadAllAssetsAtPath(CastleSheet).OfType<Sprite>().ToDictionary(sprite => sprite.name);
        AssetDatabase.DeleteAsset(CastleTiles);
        var holder = ScriptableObject.CreateInstance<StageTheme>();
        AssetDatabase.CreateAsset(holder, CastleTiles);
        var made = new Dictionary<string, TileBase>();
        // A place on the sheet, as column and row.
        TileBase Piece(string place, bool solid)
        {
            if (made.TryGetValue(place, out var old)) return old;
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.name = place;
            tile.sprite = sprites[place];
            tile.colliderType = solid ? Tile.ColliderType.Grid : Tile.ColliderType.None;
            AssetDatabase.AddObjectToAsset(tile, holder);
            return made[place] = tile;
        }

        var theme = ScriptableObject.CreateInstance<StageTheme>();
        theme.ground = Piece("2,1", false);
        theme.wall = Piece("2,2", true);
        theme.wallFoot = theme.otherWallFoot = Piece("2,3", false);
        theme.block = Piece("0,6", true);

        var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{Breaks}/Break 16.prefab"));
        copy.GetComponent<SpriteRenderer>().sprite = sprites["1,6"];
        var data = new SerializedObject(copy.GetComponent<AnimatedSpriteRenderer>());
        data.FindProperty("idleSprite").objectReferenceValue = sprites["1,6"];
        var frames = data.FindProperty("animationSprite");
        frames.arraySize = 7;
        for (int i = 0; i < 7; i++) frames.GetArrayElementAtIndex(i).objectReferenceValue = sprites[$"{i + 1},6"];
        data.FindProperty("animationTime").floatValue = 0.5f / 7f;
        data.ApplyModifiedPropertiesWithoutUndo();
        theme.breakEffect = PrefabUtility.SaveAsPrefabAsset(copy, $"{Breaks}/Break {CastleId}.prefab").GetComponent<Destructible>();
        Object.DestroyImmediate(copy);

        // The wall around the garden, with two gates on each side and the bricks of the outside.
        var cells = new List<(string place, int x, int y)>();
        cells.Add(("1,0", -8, 5));
        cells.Add(("3,0", 6, 5));
        for (int x = -7; x < 6; x++) cells.Add(("2,0", x, 5));
        for (int x = -8; x < 7; x++) cells.Add(("2,4", x, -7));
        for (int row = 0; row < 11; row++)
        {
            int part = row is 2 or 7 ? 2 : row is 3 or 8 ? 3 : 1;
            cells.Add(($"1,{part}", -8, 4 - row));
            cells.Add(($"3,{part}", 6, 4 - row));
        }
        for (int y = -6; y < 6; y++) { cells.Add(("0,0", -9, y)); cells.Add(("4,0", 7, y)); }
        cells.Add(("0,4", -9, -7));
        cells.Add(("4,4", 7, -7));
        for (int x = -9; x < 8; x++) cells.Add(("5,0", x, 6));
        var frame = ScriptableObject.CreateInstance<StageFrame>();
        frame.parts = cells.GroupBy(cell => cell.place).Select(group => new StageFrame.Part
        {
            layer = 1,
            tile = Piece(group.Key, true),
            cells = group.Select(cell => new Vector3Int(cell.x, cell.y, 0)).ToArray()
        }).ToArray();

        foreach (var (asset, path) in new (Object, string)[] { (theme, $"{Output}/Themes/Theme {CastleId}.asset"), (frame, $"{Output}/Frames/Frame {CastleId}.asset") })
        {
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[StageCreator] Built the castle.");
    }

    static void CutCastle()
    {
        AssetDatabase.ImportAsset(CastleSheet);
        var importer = (TextureImporter)AssetImporter.GetAtPath(CastleSheet);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 16;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.isReadable = true; // Stage previews copy the pixels.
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
        var rects = (from row in Enumerable.Range(0, 7) from column in Enumerable.Range(0, 8) select new SpriteRect
        {
            name = $"{column},{row}",
            rect = new Rect(column * 16, (6 - row) * 16, 16, 16),
            alignment = SpriteAlignment.Center,
            pivot = new Vector2(0.5f, 0.5f),
            spriteID = old.TryGetValue($"{column},{row}", out var id) ? id : GUID.Generate()
        }).ToArray();
        provider.SetSpriteRects(rects);
        provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(rect => new SpriteNameFileIdPair(rect.name, rect.spriteID)));
        provider.Apply();
        importer.SaveAndReimport();
    }
}
