#if SB6_PORTMASTER_FPS
using UnityEngine;

/// <summary>
/// FPS harness only: counts how often a movement step reuses a stored obstacle box and, with
/// fps-probe-verify.flag, asks Box2D again on every reuse and counts any difference.
/// </summary>
static class ObstacleProbeStats
{
    public static bool Verify;
    public static readonly Collider2D[] Fresh = new Collider2D[16];
    public static long Hits, Misses, Mismatches, OrderMismatches;
    static int logged;

    public static void Reset() { Hits = Misses = Mismatches = OrderMismatches = 0; logged = 0; }
    public static void Hit() => Hits++;
    public static void Miss() => Misses++;

    public static void Check(int freshCount, Collider2D[] cached, int cachedCount, string owner, Vector2 position)
    {
        Hits++;
        bool sameSet = freshCount == cachedCount;
        for (int i = 0; sameSet && i < freshCount; i++)
            sameSet = System.Array.IndexOf(cached, Fresh[i], 0, cachedCount) >= 0;
        bool sameOrder = sameSet;
        for (int i = 0; sameOrder && i < freshCount; i++)
            sameOrder = Fresh[i] == cached[i];

        if (!sameSet) Mismatches++;
        else if (!sameOrder) OrderMismatches++;
        if ((!sameSet || !sameOrder) && logged++ < 20)
            Debug.LogWarning($"SB6 probe mismatch owner={owner} pos={position} fresh={freshCount} cached={cachedCount} set={sameSet}");
        System.Array.Clear(Fresh, 0, Fresh.Length);
    }
}
#endif
