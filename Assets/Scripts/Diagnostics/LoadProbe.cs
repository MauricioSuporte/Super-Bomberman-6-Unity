using System.Diagnostics;

/// <summary>Diagnostic builds only: logs the time between consecutive marks inside one frame.</summary>
public static class LoadProbe
{
    static long last;

    [Conditional("SB6_PORTMASTER_FPS")]
    public static void Begin() => last = Stopwatch.GetTimestamp();

    [Conditional("SB6_PORTMASTER_FPS")]
    public static void Mark(string label)
    {
        long now = Stopwatch.GetTimestamp();
        double ms = (now - last) * 1000.0 / Stopwatch.Frequency;
        last = now;
        if (ms >= 10) UnityEngine.Debug.Log($"[SceneLoad] probe {label} ms={ms:F0}");
    }
}
