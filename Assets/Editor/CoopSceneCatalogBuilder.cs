using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Assets.Scripts.Netcode;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class CoopSceneCatalogBuilder : IPreprocessBuildWithReport
{
    public int callbackOrder => -100;
    public void OnPreprocessBuild(BuildReport report) => Generate();

    [MenuItem("Tools/Super Bomberman 6/Online/Refresh Co-op Scene Catalogs")]
    public static void Generate()
    {
        GenerateBattleAudio();
        const string root = "Assets/Resources/CoopScenes";
        if (!AssetDatabase.IsValidFolder(root)) AssetDatabase.CreateFolder("Assets/Resources", "CoopScenes");
        // Resources used by scripts at runtime may not be serialized scene dependencies.
        var shared = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources" })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.Contains("/Skin") && !p.StartsWith(Creator, StringComparison.Ordinal))
            .ToArray();
        var soundPaths = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources" })
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => p.Substring("Assets/Resources/".Length))
            .Select(p => p.Substring(0, p.LastIndexOf('.'))).ToArray();
        foreach (var scene in EditorBuildSettings.scenes.Where(s => s.enabled && s.path.Contains("/Stage_")))
        {
            // The geyser scene loads these animation frames through Resources,
            // outside the serialized scene/prefab dependency graph.
            var runtimeResources = scene.path.EndsWith("/Stage_3-3.unity", StringComparison.Ordinal)
                ? new[] { "Assets/Resources/StageAssets/Stage33BubbleAnimations.asset" }
                : scene.path.EndsWith("/Stage_3-4.unity", StringComparison.Ordinal)
                    ? new[] { "Assets/Resources/StageAssets/Worm.png" }
                    : scene.path.EndsWith("/Stage_1-6.unity", StringComparison.Ordinal)
                    // The Mechas wear the sheets of the playable character. White is already in their prefabs.
                    ? new[] { 2, 20 }.Select(palette => $"Assets/Resources/Sprites/Bombers/MechaBomber/Generated/MechaBomber/MechaBomber{palette}.png").ToArray()
                    : scene.path.EndsWith("/" + AdventureSession.SceneName + ".unity", StringComparison.Ordinal) ? CreatorParts() : Array.Empty<string>();
            var dependencies = AssetDatabase.GetDependencies(new[] { scene.path }.Concat(shared).Concat(runtimeResources).ToArray(), true);
            Write(root + "/" + System.IO.Path.GetFileNameWithoutExtension(scene.path) + ".asset", dependencies, soundPaths);
        }

        // Adventures join one of these for each kind of enemy in the stage.
        const string enemies = root + "/Enemies";
        if (!AssetDatabase.IsValidFolder(enemies)) AssetDatabase.CreateFolder(root, "Enemies");
        foreach (string foe in AssetDatabase.FindAssets("t:StageFoe", new[] { Creator + "Enemies" }).Select(AssetDatabase.GUIDToAssetPath))
            Write(enemies + "/" + System.IO.Path.GetFileName(foe), AssetDatabase.GetDependencies(foe, true), Array.Empty<string>());
        AssetDatabase.SaveAssets();
    }

    const string Creator = "Assets/Resources/StageEditor/";

    // Every look and gimmick a drawn stage may use. Its enemies and songs come apart.
    static string[] CreatorParts() => AssetDatabase.FindAssets("", new[] { Creator + "Themes", Creator + "Frames", Creator + "Mechanics", "Assets/Resources/Roguelike" })
        .Select(AssetDatabase.GUIDToAssetPath).Append(Creator + "Gimmick Art.asset").Append("Assets/Resources/StageAssets/Worm.png").Append("Assets/Sounds/Enemy Dies.mp3").Distinct().ToArray();

    static void Write(string path, string[] dependencies, string[] soundPaths)
    {
        // Chameleons select any active player's generated sheet at runtime.
        // These textures are not necessarily readable and cannot use pixel fallback.
        if (dependencies.Any(p => p.Contains("Chameleon", StringComparison.OrdinalIgnoreCase)))
            dependencies = dependencies.Concat(AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Sprites/Bombers" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("/Generated/", StringComparison.Ordinal)))
                .Distinct().ToArray();
        var objects = dependencies.Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) &&
            !p.StartsWith("Assets/Resources/CoopScenes/", StringComparison.Ordinal) && !p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            .SelectMany(AssetDatabase.LoadAllAssetsAtPath).Where(o => o is Sprite or TileBase or Material or AudioClip)
            .Distinct().OrderBy(Key, StringComparer.Ordinal).ToArray();
        var catalog = AssetDatabase.LoadAssetAtPath<CoopSceneCatalog>(path);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<CoopSceneCatalog>();
            AssetDatabase.CreateAsset(catalog, path);
        }
        using var hash = SHA256.Create();
        string checksum = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(
            string.Join("\n", objects.Select(Key).Concat(soundPaths))))).Replace("-", "");
        if (catalog.contentHash == checksum) return;
        catalog.contentHash = checksum;
        catalog.resourceSoundPaths = soundPaths;
        catalog.sprites = objects.OfType<Sprite>().ToArray();
        catalog.tiles = objects.OfType<TileBase>().ToArray();
        catalog.materials = objects.OfType<Material>().ToArray();
        catalog.sounds = objects.OfType<AudioClip>().ToArray();
        EditorUtility.SetDirty(catalog);
    }

    [MenuItem("Tools/Super Bomberman 6/Online/Refresh Battle Audio Catalog")]
    public static void GenerateBattleAudio()
    {
        const string path = "Assets/Resources/OnlineBattleAudio.asset";
        var sounds = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Sounds", "Assets/Resources/Sounds" })
            .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<AudioClip>)
            .Where(clip => clip != null).OrderBy(Key, StringComparer.Ordinal).ToArray();
        var catalog = AssetDatabase.LoadAssetAtPath<CoopSceneCatalog>(path);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<CoopSceneCatalog>();
            AssetDatabase.CreateAsset(catalog, path);
        }
        if (catalog.sounds != null && catalog.sounds.SequenceEqual(sounds)) return;
        catalog.sounds = sounds;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
    }

    static string Key(UnityEngine.Object value)
    {
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string guid, out long id);
        return guid + ":" + id;
    }
}
