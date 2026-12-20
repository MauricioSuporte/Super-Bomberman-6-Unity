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
/// The boot line, once per process, gives the process age in seconds at each startup stage where /proc
/// exists (Linux, Android, PortMaster, whose host starts first); elsewhere seconds since subsystems.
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
    static double subsystemsAt;
    static double beforeSceneAt;
    static double firstSceneAt;
    static bool booted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void MarkSubsystems()
    {
        subsystemsAt = Now;
        firstSceneAt = 0;
        booted = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        Application.onBeforeRender -= OnFrame;
        Application.onBeforeRender += OnFrame;
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        lastFrame = Now;
        beforeSceneAt = lastFrame;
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
        if (!booted && firstSceneAt <= 0)
            firstSceneAt = now;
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
            if (!booted)
                LogBoot(now);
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

    static void LogBoot(double frameAt)
    {
        booted = true;
        double process = ProcessSeconds();
        // Milestones are Stopwatch times; shift them so the first frame lands on the process age.
        double origin = process > 0 ? frameAt - process * 1000 : subsystemsAt;
        string At(double at) => ((at - origin) / 1000).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        UnityEngine.Debug.Log($"[SceneLoad] boot scene={pending} clock={(process > 0 ? "process" : "subsystems")} " +
            $"subsystems_s={At(subsystemsAt)} before_scene_s={At(beforeSceneAt)} scene_loaded_s={At(firstSceneAt)} " +
            $"first_frame_s={At(frameAt)}");
    }

    // Age of the process from /proc (Linux, Android, PortMaster); -1 elsewhere.
    static double ProcessSeconds()
    {
        try
        {
            if (!System.IO.File.Exists("/proc/self/stat")) return -1;
            string stat = System.IO.File.ReadAllText("/proc/self/stat");
            // Fields after the parenthesised name: state is field 3, starttime field 22 (clock ticks).
            string[] fields = stat.Substring(stat.LastIndexOf(')') + 2).Split(' ');
            double started = double.Parse(fields[19], System.Globalization.CultureInfo.InvariantCulture) / 100.0;
            string uptime = System.IO.File.ReadAllText("/proc/uptime").Split(' ')[0];
            return double.Parse(uptime, System.Globalization.CultureInfo.InvariantCulture) - started;
        }
        catch (System.Exception)
        {
            return -1;
        }
    }
}
