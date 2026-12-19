using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Pays first-use costs while a Battle Mode scene is still loading. Sound effects are imported
/// without preload, so the first play of each one decoded it synchronously on the main thread
/// (50-90 ms on RK3326) in the middle of the match. Presentation only: no gameplay state.
/// </summary>
static class BattleModePrewarm
{
    const float MaxClipSeconds = 4f;
    const long MaxDecodedBytes = 24L * 1024 * 1024;
    const long MaxMilliseconds = 3000;
    // Explosion parts cloned while a stage loads: four players' first Full Fire bombs. The
    // pool grows from there while fuses burn, within a frame budget.
    const int PooledExplosions = 64;

    // Loaded from Resources on first use by gameplay scripts, so no scene references them yet.
    const string ExplosionFolder = "Sounds/Explosions/BombExplosion";
    const string PierceFolder = "Sounds/Explosions/PierceBombExplosion";

    // Keeps decoded clips alive between rounds so a rematch pays nothing.
    static readonly HashSet<AudioClip> retained = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        bool stage = scene.name.StartsWith("Stage_", System.StringComparison.Ordinal);
        bool battle = scene.name.StartsWith("BattleMode_", System.StringComparison.Ordinal);
        if ((!stage && !battle) ||
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return;

        // Cloning a part mid-match cost ~1 ms each on RK3326; a stage load hides it.
        BombExplosion.Prewarm(Resources.Load<BombExplosion>("Explosions/BombExplosion"), PooledExplosions);
        PrewarmBlockBreaks(scene);
        // Once per session: the pierce flame frames come from a load of the whole item
        // sheet, which otherwise landed on the first pierce bomb of the session.
        BombExplosion.PreloadPierceSprites();

        bool blackoutStage = scene.name == "Stage_3-4" && MobileControlsAutoBootstrap.IsPortMaster;
        if (!blackoutStage && !battle)
            return;

        DecodeSoundEffects(blackoutStage);
    }

    // Break animations a Pierce + Full Fire blast of four players may need at once.
    const int PooledBlockBreaks = 32;
    static readonly List<Destructible> breakPrefabs = new();

    static void PrewarmBlockBreaks(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            var manager = root.GetComponentInChildren<GameManager>(true);
            if (manager == null)
                continue;
            breakPrefabs.Clear();
            manager.GetDestructiblePrefabs(breakPrefabs);
            foreach (Destructible prefab in breakPrefabs)
                Destructible.Prewarm(prefab, PooledBlockBreaks);
            return;
        }
    }

    static void DecodeSoundEffects(bool explosionsOnly)
    {
        var watch = Stopwatch.StartNew();
        var queue = new List<AudioClip>();
        var seen = new HashSet<AudioClip>();
        // Captured before the Resources sweep: what this scene and its prefabs reference.
        AudioClip[] referenced = explosionsOnly ? null : Resources.FindObjectsOfTypeAll<AudioClip>();

        void Add(AudioClip[] clips)
        {
            int first = queue.Count;
            foreach (AudioClip clip in clips)
                if (clip.length <= MaxClipSeconds && seen.Add(clip)) queue.Add(clip);
            queue.Sort(first, queue.Count - first,
                Comparer<AudioClip>.Create((a, b) => a.length.CompareTo(b.length)));
        }

        Add(Resources.LoadAll<AudioClip>(ExplosionFolder));
        if (!explosionsOnly) Add(referenced);
        Add(Resources.LoadAll<AudioClip>(PierceFolder));
        // Mount, pickup, kick, punch and throw effects that scripts load by name.
        if (!explosionsOnly) Add(Resources.LoadAll<AudioClip>("Sounds"));

        long bytes = 0;
        int decoded = 0;
        foreach (AudioClip clip in queue)
        {
            if (bytes >= MaxDecodedBytes || watch.ElapsedMilliseconds >= MaxMilliseconds)
                break;

            if (clip.loadType != AudioClipLoadType.DecompressOnLoad)
                continue;

            bytes += (long)clip.samples * clip.channels * sizeof(short);
            retained.Add(clip);
            if (clip.loadState != AudioDataLoadState.Unloaded)
                continue;

            clip.LoadAudioData();
            decoded++;
        }

        UnityEngine.Debug.Log($"[BattlePerf] prewarm clips={decoded}/{queue.Count} " +
            $"decodedMB={bytes >> 20} ms={watch.ElapsedMilliseconds}");
    }
}
