using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// The parts that only adventures need: enemies, big bosses, campaign songs and the scene.
// Batch mode: -executeMethod StageEditorAssetBuilder.BuildAdventure
public static partial class StageEditorAssetBuilder
{
    const string AdventureScene = "Assets/Scenes/" + AdventureSession.SceneName + ".unity", EnemySheet = Art + "/StageEditorEnemies.png";

    // Shots, halves that split from a larger enemy, and parts that need the machine of their own stage.
    static readonly string[] notEnemies =
    {
        "FishManSpear", "JellyFishShot", "MiniBaloon", "MiniHogera", "MiniIceTower", "MiniTelpio", "Poyo"
    };

    [MenuItem("Tools/Stage Creator/Build Adventure Assets")]
    public static void BuildAdventure()
    {
        Directory.CreateDirectory(Output + "/Enemies");
        AssetDatabase.Refresh();
        BuildCampaignSongs();
        BuildGiants();
        BuildEnemies();
        BuildAdventureScene();
        foreach (var texture in sources.Values) if (texture) Object.DestroyImmediate(texture);
        sources.Clear();
        AssetDatabase.SaveAssets();
        Debug.Log("[StageCreator] Built the adventure.");
    }

    static T Asset<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!asset) AssetDatabase.CreateAsset(asset = ScriptableObject.CreateInstance<T>(), path);
        EditorUtility.SetDirty(asset);
        return asset;
    }

    static void BuildCampaignSongs()
    {
        foreach (string stage in StageMusic.Campaign)
        {
            var song = Asset<StageSong>($"{Output}/Songs/{StageMusic.CampaignPrefix}{stage}.asset");
            AudioClip first, loop;
            if (stage == "3-8")
            {
                var data = new SerializedObject(Find<StageAssets.World3HallStageSevenSequence>(Open("Stage_World3Hall")));
                first = (AudioClip)data.FindProperty("stageEightIntro").objectReferenceValue;
                loop = (AudioClip)data.FindProperty("stageEightLoop").objectReferenceValue;
                song.volume = data.FindProperty("stageEightLoopVolume").floatValue;
            }
            else
            {
                var music = Find<GameMusicController>(Open("Stage_" + stage));
                (first, loop, song.volume) = (music.defaultMusic, music.defaultMusicLoop, music.defaultMusicVolume);
            }
            song.intro = loop ? first : null;
            song.loop = loop ? loop : first;
            if (!song.loop) Debug.LogError("Missing song of stage " + stage);
        }
    }

    // The bosses keep the values of their own stage. AdventureStage wakes them up.
    static void BuildGiants()
    {
        void Giant(StageBoss.Kind kind, GameObject original)
        {
            var copy = Object.Instantiate(original);
            copy.SetActive(false);
            copy.name = kind.ToString();
            foreach (var part in copy.GetComponentsInChildren<Component>(true))
            {
                if (!part || part is Transform) continue;
                var data = new SerializedObject(part);
                var field = data.GetIterator();
                while (field.Next(true))
                {
                    if (field.propertyType == SerializedPropertyType.Boolean && field.name.StartsWith("debug", StringComparison.OrdinalIgnoreCase)) field.boolValue = false;
                    if (field.propertyType != SerializedPropertyType.ObjectReference || field.name == "m_GameObject") continue;
                    var target = field.objectReferenceValue is Component other ? other.gameObject : field.objectReferenceValue as GameObject;
                    if (target && !EditorUtility.IsPersistent(target) && !target.transform.IsChildOf(copy.transform)) field.objectReferenceValue = null;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            string path = $"{Breaks}/Boss {kind}.prefab";
            Directory.CreateDirectory(Breaks);
            var prefab = PrefabUtility.SaveAsPrefabAsset(copy, path);
            Object.DestroyImmediate(copy);
            Asset<StageFoe>($"{Output}/Enemies/Boss {kind}.asset").prefab = prefab;
        }
        Giant(StageBoss.Kind.ClownMask, Find<ClownMaskBoss>(Open("Stage_1-7")).gameObject);
        Giant(StageBoss.Kind.SunMask, Find<SunMaskBoss>(Open("Stage_2-7")).gameObject);
        Giant(StageBoss.Kind.FreezerVenus, AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bosses/FreezerVenus/FreezerVenus.prefab"));
    }

    static void BuildEnemies()
    {
        var places = EditorBuildSettings.scenes.Select(scene => scene.path).Where(path => path.Contains("/Stage_") && path != AdventureScene)
            .OrderBy(path => path, StringComparer.Ordinal).Select(path => (path, text: File.ReadAllText(path))).ToArray();
        var entries = new List<(StageFoes.Entry entry, Sprite picture, int order)>();
        foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemies" }).Select(AssetDatabase.GUIDToAssetPath)
                     .Where(path => Path.GetDirectoryName(path)!.Replace('\\', '/') == "Assets/Prefabs/Enemies").OrderBy(path => path, StringComparer.Ordinal))
        {
            string id = Path.GetFileNameWithoutExtension(path);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (notEnemies.Contains(id) || !prefab.TryGetComponent<EnemyMovementController>(out var enemy)) continue;
            string guid = AssetDatabase.AssetPathToGUID(path);
            int order = Array.FindIndex(places, place => place.text.Contains(guid));
            if (order < 0) { Debug.LogWarning("[StageCreator] No stage uses " + id); continue; }
            var picture = Picture0(enemy.spriteDown) ?? Picture0(enemy.spriteLeft) ?? prefab.GetComponentsInChildren<AnimatedSpriteRenderer>(true).Select(Picture0).FirstOrDefault(sprite => sprite)
                ?? prefab.GetComponentsInChildren<SpriteRenderer>(true).Select(item => item.sprite).FirstOrDefault(sprite => sprite);
            if (!picture) { Debug.LogWarning("[StageCreator] No picture of " + id); continue; }
            Asset<StageFoe>($"{Output}/Enemies/{id}.asset").prefab = prefab;
            int world = int.Parse(Regex.Match(places[order].path, @"Stage_(\d)")!.Groups[1].Value);
            entries.Add((new StageFoes.Entry { id = id, world = world }, picture, order));
        }
        // The big balloon breaks into these. The balloon arena has them from the start.
        Asset<StageFoe>($"{Output}/Enemies/MiniBaloon.asset").prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/MiniBaloon.prefab");
        entries = entries.OrderBy(item => item.order).ThenBy(item => item.entry.id, StringComparer.Ordinal).ToList();
        // Some enemies came back redrawn in another game. Number them instead of naming the game.
        var names = new Dictionary<string, int>();
        foreach (var (entry, _, _) in entries)
        {
            string name = Regex.Replace(entry.id, @"(SB\d|9\d|Enemy)$", "");
            name = Regex.Replace(name, "([a-z])([A-Z])", "$1 $2").Replace("Base Core Mechanims", "Base Robot").Replace("Baloon", "Balloon").Replace("Asshii", "Ashii");
            names[name] = names.GetValueOrDefault(name) + 1;
            entry.title = names[name] == 1 ? name : name + " " + names[name];
        }

        var giants = new[] { StageBoss.Kind.ClownMask, StageBoss.Kind.SunMask, StageBoss.Kind.FreezerVenus }.Select(kind =>
        {
            var prefab = AssetDatabase.LoadAssetAtPath<StageFoe>($"{Output}/Enemies/Boss {kind}.asset").prefab;
            if (prefab.TryGetComponent<ClownMaskBoss>(out var clown)) return Picture0(clown.idleRenderer);
            if (prefab.TryGetComponent<FreezerVenusBoss>(out var venus)) return venus.idleFrames[0];
            return prefab.GetComponentsInChildren<AnimatedSpriteRenderer>(true).Select(Picture0).Where(sprite => sprite).OrderByDescending(sprite => sprite.rect.width * sprite.rect.height).First();
        }).ToArray();
        var icons = PackIcons(entries.Select(item => (item.entry.id, item.picture)).Concat(giants.Select((sprite, i) => ("Boss " + i, sprite))).ToArray());
        foreach (var (entry, _, _) in entries) entry.icon = icons[entry.id];
        var list = Asset<StageFoes>(Output + "/Enemies.asset");
        list.entries = entries.Select(item => item.entry).ToArray();
        list.giants = giants.Select((_, i) => icons["Boss " + i]).ToArray();
        Debug.Log($"[StageCreator] {list.entries.Length} enemies: {string.Join(", ", list.entries.Select(item => item.title))}");
    }

    static Sprite Picture0(AnimatedSpriteRenderer animation) => !animation ? null
        : animation.idleSprite ? animation.idleSprite : animation.animationSprite?.FirstOrDefault(sprite => sprite);

    // One small sheet for the editor, so the list never loads the sheets of a hundred enemies.
    static Dictionary<string, Sprite> PackIcons((string name, Sprite sprite)[] pictures)
    {
        const int side = 512;
        var sheet = new Color32[side * side];
        var data = new List<SpriteRect>();
        int left = 0, top = 0, tall = 0;
        foreach (var (name, sprite) in pictures.OrderByDescending(item => item.sprite.rect.height))
        {
            var area = sprite.rect;
            int width = Mathf.RoundToInt(area.width), height = Mathf.RoundToInt(area.height);
            var pixels = Read(Source(AssetDatabase.GetAssetPath(sprite.texture)), Mathf.RoundToInt(area.x), Mathf.RoundToInt(area.y), width, height);
            int x0 = width, y0 = height, x1 = -1, y1 = -1;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0) continue;
                (x0, x1) = (Mathf.Min(x0, i % width), Mathf.Max(x1, i % width));
                (y0, y1) = (Mathf.Min(y0, i / width), Mathf.Max(y1, i / width));
            }
            if (x1 < 0) (x0, y0, x1, y1) = (0, 0, 0, 0);
            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            if (left + w > side) { left = 0; top += tall + 1; tall = 0; }
            if (top + h > side) throw new InvalidOperationException("The enemy sheet is full.");
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) sheet[(top + y) * side + left + x] = pixels[(y0 + y) * width + x0 + x];
            data.Add(new SpriteRect
            {
                name = name, rect = new Rect(left, top, w, h), alignment = SpriteAlignment.Custom, spriteID = new GUID(Hash128.Compute("Enemy " + name).ToString()),
                pivot = new Vector2((sprite.pivot.x - x0) / w, (sprite.pivot.y - y0) / h)
            });
            left += w + 1;
            tall = Mathf.Max(tall, h);
        }
        var texture = new Texture2D(side, side, TextureFormat.RGBA32, false);
        texture.SetPixels32(sheet);
        File.WriteAllBytes(EnemySheet, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(EnemySheet, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(EnemySheet);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 16;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.isReadable = true; // The pictures of saved stages copy from it.
        importer.SaveAndReimport();
        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        provider.SetSpriteRects(data.ToArray());
        provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(data.Select(item => new SpriteNameFileIdPair(item.name, item.spriteID)));
        provider.Apply();
        importer.SaveAndReimport();
        return AssetDatabase.LoadAllAssetsAtPath(EnemySheet).OfType<Sprite>().ToDictionary(sprite => sprite.name);
    }

    // The first campaign stage without its map and enemies. CustomArena fills it.
    static void BuildAdventureScene()
    {
        AssetDatabase.DeleteAsset(AdventureScene);
        AssetDatabase.CopyAsset("Assets/Scenes/Stage_1-1.unity", AdventureScene);
        var scene = EditorSceneManager.OpenScene(AdventureScene, OpenSceneMode.Single);
        var maps = Tilemaps(scene);
        foreach (var map in maps.Values) map.ClearAllTiles();
        maps["Ground"].GetComponent<TilemapRenderer>().sortingOrder = -2;
        foreach (var enemy in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<EnemyMovementController>(true)).ToArray())
            Object.DestroyImmediate(enemy.gameObject);
        BorrowOverlays(scene, Named(scene, "Canvas"));
        EditorSceneManager.SaveScene(scene);
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.All(item => item.path != AdventureScene)) scenes.Add(new EditorBuildSettingsScene(AdventureScene, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
