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
    const int PooledExplosions = 40;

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
        if (!scene.name.StartsWith("BattleMode_", System.StringComparison.Ordinal) ||
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return;

        BombExplosion.Prewarm(Resources.Load<BombExplosion>("Explosions/BombExplosion"), PooledExplosions);
        BombExplosion.PreloadPierceSprites();
        DecodeSoundEffects();
    }

    static void DecodeSoundEffects()
    {
        var watch = Stopwatch.StartNew();
        var queue = new List<AudioClip>();
        var seen = new HashSet<AudioClip>();
        // Captured before the Resources sweep: what this scene and its prefabs reference.
        AudioClip[] referenced = Resources.FindObjectsOfTypeAll<AudioClip>();

        void Add(AudioClip[] clips)
        {
            int first = queue.Count;
            foreach (AudioClip clip in clips)
                if (clip.length <= MaxClipSeconds && seen.Add(clip)) queue.Add(clip);
            queue.Sort(first, queue.Count - first,
                Comparer<AudioClip>.Create((a, b) => a.length.CompareTo(b.length)));
        }

        Add(Resources.LoadAll<AudioClip>(ExplosionFolder));
        Add(referenced);
        Add(Resources.LoadAll<AudioClip>(PierceFolder));
        // Mount, pickup, kick, punch and throw effects that scripts load by name.
        Add(Resources.LoadAll<AudioClip>("Sounds"));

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
