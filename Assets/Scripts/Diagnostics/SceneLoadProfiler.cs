using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// One log line per scene load on every rendering player (offline, online clients, PortMaster).
/// blocked_ms: last rendered frame before the load until sceneLoaded (unload, read, Awake/OnEnable).
/// start_ms: sceneLoaded until the first rendered frame (Start and the first Update).
/// audio_ms: synchronous AudioClip.LoadAudioData time inside that window.
/// The settle line reports frame spikes during the next two seconds. Presentation only.
/// </summary>
public static class SceneLoadProfiler
{
    const double SettleSeconds = 2;

    static double lastFrame;
    static double loadedAt;
    static double audioMs;
    static string pending;
    static string settling;
    static double settleUntil;
    static double maxFrameMs;
    static double hitchMs;
    static int settleFrames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        Application.onBeforeRender -= OnFrame;
        Application.onBeforeRender += OnFrame;
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        lastFrame = Now;
    }

    static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>Counts a synchronous audio decode so a load line can attribute it.</summary>
    public static void LoadAudioData(AudioClip clip)
    {
        if (clip == null || clip.loadState != AudioDataLoadState.Unloaded) return;
        double start = Now;
        clip.LoadAudioData();
        double elapsed = Now - start;
        audioMs += elapsed;
        if (elapsed >= 50)
            UnityEngine.Debug.Log($"[SceneLoad] audio clip={clip.name} type={clip.loadType} ms={elapsed:F0}");
    }

    static void OnLoaded(Scene scene, LoadSceneMode mode)
    {
        double now = Now;
        if (pending == null)
        {
            // Additive loads in the same frame keep the first scene's window.
            loadedAt = now;
            UnityEngine.Debug.Log($"[SceneLoad] scene={scene.name} mode={mode} blocked_ms={now - lastFrame:F0} " +
                $"audio_ms={audioMs:F0}");
            audioMs = 0;
        }
        pending = scene.name;
    }

    static void OnFrame()
    {
        double now = Now;
        if (pending != null)
        {
            double audio = audioMs;
            UnityEngine.Debug.Log($"[SceneLoad] scene={pending} start_ms={now - loadedAt:F0} audio_ms={audio:F0}");
            audioMs = 0;
            settling = pending;
            pending = null;
            settleUntil = now + SettleSeconds * 1000;
            maxFrameMs = hitchMs = 0;
            settleFrames = 0;
        }
        else if (settling != null)
        {
            double frame = now - lastFrame;
            settleFrames++;
            if (frame > maxFrameMs) maxFrameMs = frame;
            if (frame > 33.4) hitchMs += frame - 16.7;
            if (now >= settleUntil)
            {
                UnityEngine.Debug.Log($"[SceneLoad] scene={settling} settle frames={settleFrames} " +
                    $"max_frame_ms={maxFrameMs:F0} hitch_ms={hitchMs:F0} audio_ms={audioMs:F0}");
                audioMs = 0;
                settling = null;
            }
        }
        lastFrame = now;
    }
}
