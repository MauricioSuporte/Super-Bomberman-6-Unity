#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Text;
using UnityEditor.U2D.Sprites;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;

public static class BomberSkinSheetGenerator
{
    const string BombersRootAssetPath = "Assets/Resources/Sprites/Bombers";

    readonly struct CharacterSkinSheetSource
    {
        public CharacterSkinSheetSource(
            string characterFolderName,
            string sourceSheetAssetPath,
            string paletteAssetPath,
            string outputFolderAssetPath, int skinOffset = 0)
        {
            CharacterFolderName = characterFolderName;
            SourceSheetAssetPath = sourceSheetAssetPath;
            PaletteAssetPath = paletteAssetPath;
            OutputFolderAssetPath = outputFolderAssetPath;
            SkinOffset = skinOffset;
        }

        public int SkinOffset { get; }
        public string CharacterFolderName { get; }
        public string SourceSheetAssetPath { get; }
        public string PaletteAssetPath { get; }
        public string OutputFolderAssetPath { get; }
    }

    static readonly BomberSkin[] BombermanSkins = BomberSkinResourceCatalog.BombermanSkins;

    [InitializeOnLoadMethod]
    static void GenerateOnEditorLoad()
    {
        EditorApplication.delayCall += GenerateMissingBombermanSheets;
    }

    [MenuItem("Tools/Sprites/Generate Missing Bomber Skin Sheets")]
    public static void GenerateMissingBombermanSheets()
    {
        if (EditorApplication.isCompiling)
        {
            EditorApplication.delayCall += GenerateMissingBombermanSheets;
            return;
        }

        bool generatedAny = false;

        foreach (CharacterSkinSheetSource source in FindCharacterSources())
        {
            if (GenerateMissingSheets(source))
                generatedAny = true;
        }

        if (generatedAny)
            AssetDatabase.Refresh();

        ConvertGeneratedSheetsToSingleSprite();
        UpdatePlayerPrefabPalette1References();

        BomberHudPortraitGenerator.GenerateAll();
        BomberCharacterSelectPortraitGenerator.GenerateAll();
        GenerateResourceCatalog();
    }

    [MenuItem("Tools/Sprites/Refresh Bomber Skin Resource Catalog")]
    public static void GenerateResourceCatalog()
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var sheets = new SortedSet<string>(StringComparer.Ordinal);
        var sheetLayouts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        // Generated palette sheets past the first import as one sprite; their frames are the
        // ones of a sliced sheet in the same folder, which all palettes of a form share.
        var folderLayouts = new Dictionary<string, string>(StringComparer.Ordinal);
        var singleSheets = new List<(string folder, string sheetPath)>();
        var factories = new SpriteDataProviderFactories();
        factories.Init();
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { BombersRootAssetPath }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path);
            // Match the former runtime texture-name discovery, including custom characters.
            if (!string.IsNullOrWhiteSpace(name) && !HasGeneratedSheetSuffix(name) &&
                name.IndexOf("palette", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("pallete", StringComparison.OrdinalIgnoreCase) < 0)
                names.Add(name == "CossackBomberSamll" || name == "CossackBomberBig" ? "CossackBomber" : name);

            if (AssetImporter.GetAtPath(path) is not TextureImporter importer ||
                importer.textureType != TextureImporterType.Sprite)
                continue;
            bool hasSprites = importer.spriteImportMode == SpriteImportMode.Single;
            SpriteRect[] spriteRects = null;
            if (importer.spriteImportMode == SpriteImportMode.Multiple)
            {
                var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
                if (provider != null)
                {
                    provider.InitSpriteEditorDataProvider();
                    spriteRects = provider.GetSpriteRects();
                    hasSprites = spriteRects.Length > 0;
                }
            }
            if (hasSprites)
            {
                string resourcePath = path.Substring("Assets/Resources/".Length);
                string sheetPath = resourcePath.Substring(0, resourcePath.LastIndexOf('.'));
                sheets.Add(sheetPath);
                string layout = DescribeSheetLayout(importer, spriteRects);
                string folder = Path.GetDirectoryName(path).Replace('\\', '/');
                if (layout != null)
                {
                    sheetLayouts[sheetPath] = layout;
                    if (IsGeneratedSheetPath(path) && !folderLayouts.ContainsKey(folder))
                        folderLayouts[folder] = layout;
                }
                else if (importer.spriteImportMode == SpriteImportMode.Single && IsGeneratedSheetPath(path))
                    singleSheets.Add((folder, sheetPath));
            }
        }
        foreach (var (folder, sheetPath) in singleSheets)
        {
            if (folderLayouts.TryGetValue(folder, out string layout))
                sheetLayouts[sheetPath] = layout;
            else
                Debug.LogError($"[BomberSkinSheetGenerator] '{sheetPath}' has no sliced sheet in its folder to take frames from.");
        }
        var text = new StringBuilder(BomberSkinResourceCatalog.MetadataHeader).Append('\n');
        foreach (string name in names) text.Append("character:").Append(name).Append('\n');
        foreach (string path in sheets) text.Append("skin:").Append(path).Append('\n');
        // Frame rectangles let the player build its sprites from the sheet texture instead of
        // Resources.LoadAll, which reads every sprite object behind the inline texture data.
        var layoutIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var frameLines = new StringBuilder();
        foreach (var sheet in sheetLayouts)
        {
            if (!layoutIds.TryGetValue(sheet.Value, out int id))
            {
                id = layoutIds.Count;
                layoutIds.Add(sheet.Value, id);
                text.Append("layout:").Append(id).Append(':').Append(sheet.Value).Append('\n');
            }
            frameLines.Append("frames:").Append(id).Append(':').Append(sheet.Key).Append('\n');
        }
        text.Append(frameLines);
        const string output = "Assets/Resources/" + BomberSkinResourceCatalog.MetadataResourcePath + ".txt";
        string content = text.ToString();
        if (File.Exists(output) && File.ReadAllText(output, Encoding.UTF8) == content)
            return;
        File.WriteAllText(output, content, new UTF8Encoding(false));
        AssetDatabase.ImportAsset(output, ImportAssetOptions.ForceSynchronousImport);
    }

    static bool IsGeneratedSheetPath(string assetPath) =>
        assetPath.Replace('\\', '/').Contains("/Generated/", StringComparison.Ordinal);

    // Palette 1 stays sliced: the Player prefab refers to its frames, and the catalog reads
    // every other palette's frames from it.
    static bool KeepsSlicedFrames(string assetPath)
    {
        string folder = Path.GetFileName(Path.GetDirectoryName(assetPath));
        return Path.GetFileNameWithoutExtension(assetPath) == folder + "1";
    }

    /// <summary>
    /// Imports generated palette sheets as a single sprite. Each sliced sheet put ~138 sprites
    /// into the Resources index that the player reads at startup (54k entries, ~0.7 s on the
    /// R36H); the game builds the frames from the sheet texture and the catalog layout instead.
    /// </summary>
    [MenuItem("Tools/Sprites/Import Generated Bomber Sheets As One Sprite")]
    public static void ConvertGeneratedSheetsToSingleSprite()
    {
        var factories = new SpriteDataProviderFactories();
        factories.Init();
        var converted = new List<string>();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { BombersRootAssetPath }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsGeneratedSheetPath(path) || KeepsSlicedFrames(path) ||
                    AssetImporter.GetAtPath(path) is not TextureImporter importer ||
                    importer.textureType != TextureImporterType.Sprite ||
                    importer.spriteImportMode != SpriteImportMode.Multiple)
                    continue;
                var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
                if (provider != null)
                {
                    provider.InitSpriteEditorDataProvider();
                    provider.SetSpriteRects(Array.Empty<SpriteRect>());
                    provider.Apply();
                }
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.SaveAndReimport();
                converted.Add(path);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
        if (converted.Count > 0)
            Debug.Log($"[BomberSkinSheetGenerator] Imported {converted.Count} generated sheets as one sprite.");
    }

    // "ppu:index,x,y,width,height,pivotX,pivotY;..." for sheets of numbered sprites without
    // borders, else null. The runtime builds full-rect sprites: the importer's tight mesh only
    // skips texels whose alpha is zero, so alpha-blended rendering is the same.
    static string DescribeSheetLayout(TextureImporter importer, SpriteRect[] spriteRects)
    {
        if (spriteRects == null || spriteRects.Length == 0)
            return null;

        var frames = new SortedDictionary<int, string>();
        foreach (SpriteRect sprite in spriteRects)
        {
            int separator = sprite.name.LastIndexOf('_');
            if (separator < 0 || !int.TryParse(sprite.name.Substring(separator + 1), out int index) ||
                frames.ContainsKey(index) || sprite.border != Vector4.zero)
                return null;
            Vector2 pivot = SpriteAlignmentPivot(sprite.alignment, sprite.pivot);
            frames.Add(index, string.Join(",", index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                LayoutNumber(sprite.rect.x), LayoutNumber(sprite.rect.y), LayoutNumber(sprite.rect.width),
                LayoutNumber(sprite.rect.height), LayoutNumber(pivot.x), LayoutNumber(pivot.y)));
        }
        return LayoutNumber(importer.spritePixelsPerUnit) + ":" + string.Join(";", frames.Values);
    }

    static string LayoutNumber(float value) =>
        value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);

    static Vector2 SpriteAlignmentPivot(SpriteAlignment alignment, Vector2 custom) => alignment switch
    {
        SpriteAlignment.TopLeft => new Vector2(0f, 1f),
        SpriteAlignment.TopCenter => new Vector2(0.5f, 1f),
        SpriteAlignment.TopRight => new Vector2(1f, 1f),
        SpriteAlignment.LeftCenter => new Vector2(0f, 0.5f),
        SpriteAlignment.RightCenter => new Vector2(1f, 0.5f),
        SpriteAlignment.BottomLeft => new Vector2(0f, 0f),
        SpriteAlignment.BottomCenter => new Vector2(0.5f, 0f),
        SpriteAlignment.BottomRight => new Vector2(1f, 0f),
        SpriteAlignment.Custom => custom,
        _ => new Vector2(0.5f, 0.5f),
    };

    static bool HasGeneratedSheetSuffix(string name)
    {
        int last = name.Length - 1;
        if (!char.IsDigit(name[last]))
            return false;
        while (last >= 0 && char.IsDigit(name[last]))
            last--;
        return last >= 0;
    }

    static void UpdatePlayerPrefabPalette1References()
    {
        // Online (Mirror): NÃO recarregar o Player.prefab via LoadPrefabContents
        // durante o BUILD. O Player tem NetworkIdentity, e o OnValidate do Mirror
        // dispara AssignSceneID (que lança exceção quando BuildPipeline.isBuildingPlayer),
        // quebrando o build. As referências de paleta já são atualizadas no Editor
        // (delayCall / menu), então pular no build é seguro.
        if (UnityEditor.BuildPipeline.isBuildingPlayer)
            return;

        const string prefabPath = "Assets/Prefabs/Player.prefab";
        const string sheetPath = "Assets/Resources/Sprites/Bombers/Bomberman/Generated/Bomberman/Bomberman1.png";
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
        Dictionary<int, Sprite> palette1Frames = new();
        for (int i = 0; i < assets.Length; i++)
            if (assets[i] is Sprite sprite && TryGetFrameIndex(sprite.name, out int frame)) palette1Frames[frame] = sprite;

        if (palette1Frames.Count == 0)
            return;

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        bool changed = false;
        bool needsSkinApply = false;

        foreach (AnimatedSpriteRenderer renderer in root.GetComponentsInChildren<AnimatedSpriteRenderer>(true))
        {
            if (RendererNeedsPalette1Refresh(renderer, palette1Frames))
            {
                needsSkinApply = true;
                break;
            }
        }

        if (needsSkinApply)
        {
            foreach (PlayerBomberSkinController skinController in root.GetComponentsInChildren<PlayerBomberSkinController>(true))
            {
                if (skinController == null)
                    continue;

                skinController.Apply(BomberCharacter.Bomberman, BomberSkin.Palette1);
            }

            changed = true;
        }

        foreach (AnimatedSpriteRenderer renderer in root.GetComponentsInChildren<AnimatedSpriteRenderer>(true))
        {
            Sprite[] frames = renderer.animationSprite;
            if (frames == null)
                continue;

            for (int i = 0; i < frames.Length; i++)
            {
                if (frames[i] != null &&
                    TryGetFrameIndex(frames[i].name, out int frame) &&
                    palette1Frames.TryGetValue(frame, out Sprite replacement) &&
                    frames[i] != replacement)
                {
                    frames[i] = replacement;
                    changed = true;
                }
            }
        }

        if (changed) PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    static bool RendererNeedsPalette1Refresh(AnimatedSpriteRenderer renderer, Dictionary<int, Sprite> palette1Frames)
    {
        if (renderer == null)
            return false;

        if (renderer.idleSprite == null)
            return true;

        if (TryGetFrameIndex(renderer.idleSprite.name, out int idleFrame) &&
            palette1Frames.TryGetValue(idleFrame, out Sprite palette1Idle) &&
            renderer.idleSprite != palette1Idle)
        {
            return true;
        }

        Sprite[] frames = renderer.animationSprite;
        if (frames == null || frames.Length == 0)
            return true;

        for (int i = 0; i < frames.Length; i++)
        {
            Sprite frameSprite = frames[i];
            if (frameSprite == null)
                return true;

            if (TryGetFrameIndex(frameSprite.name, out int frame) &&
                palette1Frames.TryGetValue(frame, out Sprite palette1Frame) &&
                frameSprite != palette1Frame)
            {
                return true;
            }
        }

        return false;
    }

    static bool TryGetFrameIndex(string name, out int frame)
    {
        frame = -1;
        int separator = name.LastIndexOf('_');
        return separator >= 0 && int.TryParse(name.Substring(separator + 1), out frame);
    }

    static bool GenerateMissingSheets(CharacterSkinSheetSource sheetSource)
    {
        if (!File.Exists(sheetSource.SourceSheetAssetPath) || !File.Exists(sheetSource.PaletteAssetPath))
            return false;

        EnsureFolder(sheetSource.OutputFolderAssetPath);

        Texture2D source = LoadTexture(sheetSource.SourceSheetAssetPath);
        Texture2D palette = LoadTexture(sheetSource.PaletteAssetPath);

        if (source == null || palette == null)
            return false;

        int limit = sheetSource.CharacterFolderName == "CossackBomber"
            ? BomberSkinResourceCatalog.CossackPalettesPerForm : BombermanSkins.Length;
        int skinCount = Mathf.Min(limit, palette.width - 1);
        bool generatedAny = false;

        for (int i = 0; i < skinCount; i++)
        {
            BomberSkin skin = (BomberSkin)(sheetSource.SkinOffset + i + 1);
            int paletteColumn = i + 1;
            string sheetName = BomberSkinResourceCatalog.GetSheetName(sheetSource.CharacterFolderName, skin);
            string outputPath = $"{sheetSource.OutputFolderAssetPath}/{sheetName}.png";

            if (File.Exists(outputPath))
                continue;

            Dictionary<Color32, Color32> colorMap = BuildPaletteMap(palette, paletteColumn);
            Texture2D generated = Recolor(source, colorMap);
            ApplyPaletteAnimationOverrides(sheetSource, skin, generated);
            File.WriteAllBytes(outputPath, generated.EncodeToPNG());

            Object.DestroyImmediate(generated);
            WriteMetaFromSource(sheetSource.SourceSheetAssetPath, outputPath, sheetName);
            generatedAny = true;
        }

        Object.DestroyImmediate(source);
        Object.DestroyImmediate(palette);

        return generatedAny;
    }

    static void ApplyPaletteAnimationOverrides(CharacterSkinSheetSource source, BomberSkin skin, Texture2D generated)
    {
        if (source.CharacterFolderName != "Bomberman" || skin != BomberSkin.Palette2)
            return;

        const string overridePath = "Assets/Sprites/Bomberman2/Bomberman2IdleVictory.png";
        Texture2D animation = LoadTexture(overridePath);
        if (animation == null)
            return;

        int[] targetFrames = { 128, 129, 130, 131, 132, 108, 109, 110 };
        Object[] sourceAssets = AssetDatabase.LoadAllAssetsAtPath(source.SourceSheetAssetPath);
        foreach (Object asset in sourceAssets)
        {
            if (asset is not Sprite sprite || !TryGetFrameIndex(sprite.name, out int frame))
                continue;

            int index = Array.IndexOf(targetFrames, frame);
            if (index < 0)
                continue;

            Rect rect = sprite.rect;
            generated.SetPixels((int)rect.x, (int)rect.y, 64, 64, animation.GetPixels(index * 64, 0, 64, 64));
        }

        generated.Apply(false, false);
        Object.DestroyImmediate(animation);
    }

    static IEnumerable<CharacterSkinSheetSource> FindCharacterSources()
    {
        if (!Directory.Exists(BombersRootAssetPath))
            yield break;

        string[] characterFolders = Directory.GetDirectories(BombersRootAssetPath, "*", SearchOption.TopDirectoryOnly);
        Array.Sort(characterFolders, StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < characterFolders.Length; i++)
        {
            string characterFolder = characterFolders[i].Replace('\\', '/');
            string characterFolderName = Path.GetFileName(characterFolder);
            string palettePath = FindPalettePath(characterFolder, characterFolderName);
            string sourceSheetPath = FindSourceSheetPath(characterFolder);

            if (palettePath == null || sourceSheetPath == null)
            {
                Debug.LogWarning($"[BomberSkinSheetGenerator] '{characterFolderName}' needs one source sprite sheet and one palette PNG.");
                continue;
            }

            if (characterFolderName == "CossackBomber")
            {
                string output = $"{characterFolder}/Generated/{characterFolderName}";
                yield return new CharacterSkinSheetSource(characterFolderName,
                    $"{characterFolder}/CossackBomberSamll.png", palettePath, output);
                yield return new CharacterSkinSheetSource(characterFolderName,
                    $"{characterFolder}/CossackBomberBig.png", palettePath, output,
                    BomberSkinResourceCatalog.CossackPalettesPerForm);
                continue;
            }

            yield return new CharacterSkinSheetSource(
                characterFolderName,
                sourceSheetPath,
                palettePath,
                $"{characterFolder}/Generated/{characterFolderName}");
        }
    }

    static string FindPalettePath(string characterFolder, string characterFolderName)
    {
        string[] pngPaths = Directory.GetFiles(characterFolder, "*.png", SearchOption.TopDirectoryOnly);
        Array.Sort(pngPaths, StringComparer.OrdinalIgnoreCase);

        string expectedPaletteName = characterFolderName + "Palette";
        string legacyPaletteName = characterFolderName + "Pallete";

        for (int i = 0; i < pngPaths.Length; i++)
        {
            string fileName = Path.GetFileNameWithoutExtension(pngPaths[i]);
            if (string.Equals(fileName, expectedPaletteName, StringComparison.OrdinalIgnoreCase))
                return pngPaths[i].Replace('\\', '/');
        }

        // Compatibility for the existing source files named "Pallete".
        for (int i = 0; i < pngPaths.Length; i++)
        {
            string fileName = Path.GetFileNameWithoutExtension(pngPaths[i]);
            if (string.Equals(fileName, legacyPaletteName, StringComparison.OrdinalIgnoreCase))
                return pngPaths[i].Replace('\\', '/');
        }

        return null;
    }

    static string FindSourceSheetPath(string characterFolder)
    {
        string[] pngPaths = Directory.GetFiles(characterFolder, "*.png", SearchOption.TopDirectoryOnly);
        Array.Sort(pngPaths, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < pngPaths.Length; i++)
        {
            string fileName = Path.GetFileNameWithoutExtension(pngPaths[i]);
            if (fileName.IndexOf("palette", StringComparison.OrdinalIgnoreCase) < 0 &&
                fileName.IndexOf("pallete", StringComparison.OrdinalIgnoreCase) < 0)
                return pngPaths[i].Replace('\\', '/');
        }

        return null;
    }

    internal static Texture2D LoadTexture(string assetPath)
    {
        byte[] bytes = File.ReadAllBytes(assetPath);
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.name = Path.GetFileNameWithoutExtension(assetPath);

        if (!texture.LoadImage(bytes))
        {
            Object.DestroyImmediate(texture);
            return null;
        }

        return texture;
    }

    internal static Dictionary<Color32, Color32> BuildPaletteMap(Texture2D palette, int targetColumn)
    {
        Dictionary<Color32, Color32> map = new();

        for (int y = 0; y < palette.height; y++)
        {
            Color32 reference = palette.GetPixel(0, y);
            Color32 target = palette.GetPixel(targetColumn, y);

            if (reference.a == 0)
                continue;

            map[reference] = target;
        }

        return map;
    }

    internal static Texture2D Recolor(Texture2D source, Dictionary<Color32, Color32> colorMap)
    {
        Texture2D generated = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
        Color32[] pixels = source.GetPixels32();

        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].a == 0)
                continue;

            if (colorMap.TryGetValue(pixels[i], out Color32 replacement))
                pixels[i] = replacement;
        }

        generated.SetPixels32(pixels);
        generated.Apply(false, false);
        generated.filterMode = FilterMode.Point;
        return generated;
    }

    static void WriteMetaFromSource(string sourceSheetAssetPath, string outputPath, string sheetName)
    {
        string sourceMetaPath = sourceSheetAssetPath + ".meta";
        string outputMetaPath = outputPath + ".meta";

        if (!File.Exists(sourceMetaPath) || File.Exists(outputMetaPath))
            return;

        string meta = File.ReadAllText(sourceMetaPath);
        string sourceSheetName = Path.GetFileNameWithoutExtension(sourceSheetAssetPath);
        meta = Regex.Replace(meta, @"^guid: \w+", "guid: " + GUID.Generate().ToString(), RegexOptions.Multiline);
        meta = meta.Replace(sourceSheetName + "_", sheetName + "_");
        File.WriteAllText(outputMetaPath, meta);
    }

    static void EnsureFolder(string assetFolderPath)
    {
        string[] parts = assetFolderPath.Split('/');
        string current = parts[0];

        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);

            current = next;
        }
    }
}

sealed class BomberSkinSheetBuildPreprocessor : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        BomberSkinSheetGenerator.GenerateMissingBombermanSheets();
    }
}
#endif
