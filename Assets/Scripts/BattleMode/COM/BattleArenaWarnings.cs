using UnityEngine;

// Shared by every COM in this arena. No scene searches or per-frame rebuilds.
internal sealed class BattleArenaWarnings
{
    private const int Width = 13, Height = 11;
    private readonly Vector2Int topLeft;
    private readonly (float impact, float end)[] cells = new (float, float)[Width * Height];

    internal BattleArenaWarnings(Vector2Int topLeft) => this.topLeft = topLeft;

    private int Index(Vector2Int tile)
    {
        int x = tile.x - topLeft.x;
        int y = topLeft.y - tile.y;
        return (uint)x < Width && (uint)y < Height ? y * Width + x : -1;
    }

    internal void Announce(Vector2Int tile, float now, float delay, float duration)
    {
        int index = Index(tile);
        if (index < 0) return;
        ref var cell = ref cells[index];
        float impact = now + delay;
        float end = impact + duration;
        // Two volcanoes may mark the same target. Keep it unsafe through both hits.
        if (cell.end > now)
            cell = (Mathf.Min(cell.impact, impact), Mathf.Max(cell.end, end));
        else
            cell = (impact, end);
    }

    internal float Seconds(Vector2Int tile, float now)
    {
        int index = Index(tile);
        if (index < 0 || cells[index].end <= now) return float.PositiveInfinity;
        return Mathf.Max(0f, cells[index].impact - now);
    }
}
