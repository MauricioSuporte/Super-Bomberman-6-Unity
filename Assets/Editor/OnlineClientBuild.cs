using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;

/// <summary>
/// F5d — build do CLIENTE online (player gráfico normal) que inicia na TitleScreen
/// (Battle Mode: Online/Offline). Diferente do servidor dedicado, o cliente NÃO é headless: é
/// um player comum que renderiza o jogo e mostra o menu OnGUI de Join.
///
/// Dispare por: menu "Build > Online Client (Linux/Windows)".
/// Força a TitleScreen como cena 0 (independente do EditorBuildSettings) e o
/// subtarget Player (não Server). Saída em Build/OnlineClient/&lt;plataforma&gt;.
/// </summary>
public static class OnlineClientBuild
{
    internal const string WindowsClientPath = "Build/OnlineClient/Windows/Super Bomberman 6.exe";
    const string EntryScene = "Assets/Scenes/TitleScreen.unity";

    [MenuItem("Build/Online Client (Linux)")]
    public static void BuildLinux()
    {
        Build(BuildTarget.StandaloneLinux64, "Build/OnlineClient/Linux/SB6.x86_64");
    }

    // Mono player; building it from Windows needs the "Mac Build Support (Mono)" module.
    // The .app is unsigned: macOS needs it ad-hoc signed and de-quarantined before the first run.
    [MenuItem("Build/Online Client (macOS)")]
    public static void BuildMac()
    {
        // Universal binary (Intel + Apple silicon); the default is the editor-host-dependent single arch.
        // String API: UnityEditor.OSXStandalone only compiles where the Mac module is installed.
        EditorUserBuildSettings.SetPlatformSettings(BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneOSX),
            "Architecture", "x64ARM64");
        Build(BuildTarget.StandaloneOSX, "Build/OnlineClient/macOS/Super Bomberman 6.app");
    }

    [MenuItem("Build/Online Client (Windows)")]
    public static void BuildWindows()
    {
        Build(BuildTarget.StandaloneWindows64, WindowsClientPath);
        string stamp = File.ReadAllText("Assets/Resources/OnlineBuildIdentity.txt", Encoding.UTF8).Trim();
        string manifest = Path.Combine(Path.GetDirectoryName(WindowsClientPath), "build-info.json");
        File.WriteAllText(manifest, "{\"sourceCommit\":\"" + stamp + "\"}", new UTF8Encoding(false));
    }

    [MenuItem("Tools/Super Bomberman 6/Online/Build Performance Test Player")]
    public static void BuildPerformancePlayer() => Build(BuildTarget.StandaloneWindows64,
        "Build/ServerBenchmark/Windows/SB6.exe", BuildOptions.Development);

    [MenuItem("Build/Online Client (Android)")]
    public static void BuildAndroid() => BuildApk("Build/OnlineClient/Android/SB6-Android.apk");

    public static void BuildPortMasterFps()
    {
        BuildPortMasterPlayer(true);
    }

    public static void BuildPortMaster() => BuildPortMasterPlayer(false);

    static void BuildPortMasterPlayer(bool benchmark)
    {
        var previous = PlayerSettings.Android.blitType;
        bool previousTiming = PlayerSettings.enableFrameTimingStats;
        var temporaryAtlases = new System.Collections.Generic.List<string>();
        try
        {
            PlayerSettings.Android.blitType = AndroidBlitType.Never;
            if (benchmark) PlayerSettings.enableFrameTimingStats = true;
            BuildWorld3TileAtlases(temporaryAtlases);
            BuildApk(benchmark ? "Build/PortMasterFps/SB6-Fps.apk" :
                "Build/OnlineClient/PortMaster/SB6-PortMaster.apk", benchmark);
        }
        finally
        {
            PlayerSettings.Android.blitType = previous;
            if (benchmark) PlayerSettings.enableFrameTimingStats = previousTiming;
            foreach (var path in temporaryAtlases)
                AssetDatabase.DeleteAsset(path);
        }
    }

    static void BuildWorld3TileAtlases(System.Collections.Generic.List<string> temporaryAtlases)
    {
        var scenes = Enumerable.Range(1, 6).Select(i => $"Assets/Scenes/Stage_3-{i}.unity").ToArray();
        var prefabs = AssetDatabase.GetDependencies(scenes, false)
            .Where(path => path.StartsWith("Assets/Prefabs/Enemies/", System.StringComparison.Ordinal)).ToArray();
        var enemies = AssetDatabase.GetDependencies(prefabs, false)
            .Where(path => path.StartsWith("Assets/Sprites/Enemies/", System.StringComparison.Ordinal))
            .Concat(AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Sprites/StageAssets/World 3/CoreMechanisms" })
                .Select(AssetDatabase.GUIDToAssetPath)).Distinct().ToArray();
        var folders = Enumerable.Range(1, 6).SelectMany(stage => new[]
            { $"Assets/Sprites/Tiles/3-{stage}", $"Assets/Sprites/StageAssets/World 3/3-{stage}" }).ToArray();
        var sources = enemies.Concat(AssetDatabase.FindAssets("t:Texture2D", folders)
            .Select(AssetDatabase.GUIDToAssetPath)).Distinct();
        var textures = sources
            .Where(path => AssetImporter.GetAtPath(path) is TextureImporter importer &&
                importer.textureType == TextureImporterType.Sprite && !importer.isReadable &&
                importer.filterMode == FilterMode.Point && !importer.mipmapEnabled && importer.sRGBTexture)
            .OrderBy(path => path, System.StringComparer.Ordinal)
            .Select(AssetDatabase.LoadAssetAtPath<Texture2D>).Where(t => t).ToArray();
        if (textures.Length < 2) return;
        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/SB6World3.spriteatlas");
        var atlas = new UnityEngine.U2D.SpriteAtlas();
        atlas.Add(textures);
        var packing = atlas.GetPackingSettings();
        packing.enableRotation = false;
        packing.enableTightPacking = false;
        packing.padding = 4;
        atlas.SetPackingSettings(packing);
        var settings = atlas.GetTextureSettings();
        settings.filterMode = FilterMode.Point;
        settings.generateMipMaps = false;
        atlas.SetTextureSettings(settings);
        var platform = atlas.GetPlatformSettings("DefaultTexturePlatform");
        platform.textureCompression = TextureImporterCompression.Uncompressed;
        platform.maxTextureSize = 4096;
        atlas.SetPlatformSettings(platform);
        atlas.SetIncludeInBuild(true);
        AssetDatabase.CreateAsset(atlas, path);
        temporaryAtlases.Add(path);
        AssetDatabase.SaveAssetIfDirty(atlas);
        Debug.Log($"SB6 atlas World3 inputs={textures.Length}");
    }

    static void BuildApk(string destination, bool benchmark = false)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            throw new BuildFailedException("Install Android Build Support first.");
        string keyStore = System.Environment.GetEnvironmentVariable("SB6_ANDROID_KEYSTORE");
        if (!string.IsNullOrEmpty(keyStore))
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = keyStore;
            PlayerSettings.Android.keystorePass = System.Environment.GetEnvironmentVariable("SB6_ANDROID_KEYSTORE_PASSWORD");
            PlayerSettings.Android.keyaliasName = System.Environment.GetEnvironmentVariable("SB6_ANDROID_KEY_ALIAS");
            PlayerSettings.Android.keyaliasPass = System.Environment.GetEnvironmentVariable("SB6_ANDROID_KEY_PASSWORD");
        }
        if (System.Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" && !PlayerSettings.Android.useCustomKeystore)
            throw new BuildFailedException("Configure a permanent Android signing key before publishing updates.");
        // All platforms use the exact same source stamp, never a platform-specific hash.
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        // The FPS diagnostic runs only on the ARM64 PortMaster host.
        PlayerSettings.Android.targetArchitectures = benchmark ? AndroidArchitecture.ARM64 :
            AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
        PlayerSettings.Android.bundleVersionCode = (int)(System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60);
        EditorUserBuildSettings.buildAppBundle = false;
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
        scenes.Remove(EntryScene); scenes.Insert(0, EntryScene);
        // Benchmark iterations may keep only the boot scene and named scenes, e.g. "Stage_3-4".
        string only = benchmark ? System.Environment.GetEnvironmentVariable("SB6_FPS_BUILD_SCENES") : null;
        if (!string.IsNullOrWhiteSpace(only))
        {
            var keep = only.Split(',').Select(name => name.Trim()).ToArray();
            scenes = scenes.Where(path => path == EntryScene ||
                keep.Contains(Path.GetFileNameWithoutExtension(path))).ToList();
        }
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes.ToArray(), locationPathName = destination,
            extraScriptingDefines = benchmark ? new[] { "SB6_PORTMASTER_FPS" } : System.Array.Empty<string>(),
            // Profiling only: SB6_FPS_DEVELOPMENT=1 exposes per-script markers to the FPS tool.
            options = benchmark && System.Environment.GetEnvironmentVariable("SB6_FPS_DEVELOPMENT") == "1"
                ? BuildOptions.Development : BuildOptions.None,
            target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android
        });
        if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors > 0)
            throw new BuildFailedException("Android client build failed.");
    }

    static void Build(BuildTarget target, string outputPath, BuildOptions options = BuildOptions.None)
    {
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        // Cliente = player gráfico normal (NÃO o subtarget Server).
        EditorUserBuildSettings.standaloneBuildSubtarget = StandaloneBuildSubtarget.Player;

        // TitleScreen como cena 0 (boot), sem depender da ordem do EditorBuildSettings.
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
        scenes.Remove(EntryScene);
        scenes.Insert(0, EntryScene);

        var opts = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = outputPath,
            target = target,
            targetGroup = BuildTargetGroup.Standalone,
            subtarget = (int)StandaloneBuildSubtarget.Player,
            options = options,
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        BuildSummary s = report.summary;
        Debug.Log($"[OnlineClientBuild] {target} result={s.result} errors={s.totalErrors} " +
                  $"sizeMB={(s.totalSize / (1024f * 1024f)):F0} out={s.outputPath}");

        if (s.result != BuildResult.Succeeded || s.totalErrors > 0 ||
            !(File.Exists(outputPath) || Directory.Exists(outputPath)))
            throw new BuildFailedException("Online client build failed. See the build report.");
    }
}
