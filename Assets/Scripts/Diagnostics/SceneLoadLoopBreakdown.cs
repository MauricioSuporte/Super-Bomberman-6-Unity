#if SB6_PORTMASTER_FPS || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;

/// <summary>
/// Diagnostic builds only: timestamps every PlayerLoop subsystem so a slow frame after a
/// scene load names the subsystems that held it (scripts, coroutines, rendering, uploads).
/// </summary>
static class SceneLoadLoopBreakdown
{
    struct Marker { }

    static readonly List<string> names = new();
    static double[] stamps = System.Array.Empty<double>();
    static double frameStart;
    static int watchFrames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        var root = PlayerLoop.GetCurrentPlayerLoop();
        var phases = root.subSystemList;
        for (int p = 0; p < phases.Length; p++)
        {
            var subs = phases[p].subSystemList;
            if (subs == null) continue;
            var list = new List<PlayerLoopSystem>(subs.Length * 2);
            foreach (var sub in subs)
            {
                list.Add(MarkerBefore(phases[p].type.Name + "." + sub.type.Name));
                list.Add(sub);
            }
            phases[p].subSystemList = list.ToArray();
        }
        root.subSystemList = phases;
        stamps = new double[names.Count + 1];
        PlayerLoop.SetPlayerLoop(root);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => watchFrames = 8;
    }

    static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    static PlayerLoopSystem MarkerBefore(string name)
    {
        int index = names.Count;
        names.Add(name);
        return new PlayerLoopSystem
        {
            type = typeof(Marker),
            updateDelegate = () =>
            {
                double now = Now;
                if (index == 0)
                {
                    Report(now);
                    frameStart = now;
                }
                stamps[index] = now;
            }
        };
    }

    static void Report(double frameEnd)
    {
        if (watchFrames <= 0) return;
        watchFrames--;
        double total = frameEnd - frameStart;
        if (total < 250 || frameStart <= 0) return;
        var spans = new List<(double ms, string name)>();
        for (int i = 0; i < names.Count; i++)
        {
            double end = i + 1 < names.Count ? stamps[i + 1] : frameEnd;
            if (stamps[i] > 0 && end >= stamps[i]) spans.Add((end - stamps[i], names[i]));
        }
        spans.Sort((a, b) => b.ms.CompareTo(a.ms));
        var line = new StringBuilder($"[SceneLoad] slow frame={Time.frameCount} ms={total:F0}");
        for (int i = 0; i < spans.Count && i < 6; i++)
            line.Append($" {spans[i].name}={spans[i].ms:F0}");
        UnityEngine.Debug.Log(line.ToString());
    }
}
#endif
