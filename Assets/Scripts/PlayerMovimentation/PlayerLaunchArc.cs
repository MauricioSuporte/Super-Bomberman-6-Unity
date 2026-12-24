using UnityEngine;

// The native launchers and approved client presentation use the same geometry.
// No collision, input, RNG, protection or landing callbacks live in this value.
public struct PlayerLaunchArc
{
    public enum LaunchKind { Spring, Cannon, BattleSpring, Rope, Geyser }
    public LaunchKind kind;
    public bool groundShadow;
    public Color shadowColor;
    public Vector2 shadowScale;
    public int shadowOrder;
    public Vector2 start, end;
    public float duration, height, ascend, descend, tileSize;
    public Vector4 room; // minX, minY, maxX, maxY
    public bool bounded, rootCarriesHeight, plateau, quantizeVisual;

    public Vector2 Ground(float elapsed)
    {
        float t = Progress(elapsed);
        if (kind == LaunchKind.Geyser) { SampleGeyser(t, out Vector2 ground, out _, out _); return ground; }
        if (kind == LaunchKind.Rope) t = 1f - Mathf.Pow(1f - t, 2f);
        Vector2 point = Wrap(Vector2.Lerp(start, end, t), bounded, room, tileSize);
        return kind == LaunchKind.Rope ? new Vector2(Mathf.Round(point.x * 16f) / 16f, Mathf.Round(point.y * 16f) / 16f) : point;
    }
    public float Progress(float elapsed) => Mathf.Clamp01(elapsed / Mathf.Max(.0001f, duration));
    public float Height(float elapsed)
    {
        float t = Progress(elapsed), value;
        if (kind == LaunchKind.Geyser) { SampleGeyser(t, out _, out value, out _); return value; }
        if (plateau)
        {
            float up = Mathf.Clamp(ascend, 0, duration), down = Mathf.Clamp(descend, 0, duration - up);
            value = elapsed >= duration ? 0 : up > 0 && elapsed < up ? Mathf.Lerp(0, height, Mathf.Clamp01(elapsed / up)) :
                down > 0 && elapsed >= duration - down ? Mathf.Lerp(height, 0, Mathf.Clamp01((elapsed - duration + down) / down)) : height;
        }
        else value = height * (4f * t * (1f - t));
        return ClampHeight(Ground(elapsed).y, value, bounded, room, tileSize);
    }
    public bool Descending(float elapsed)
    {
        float t = Progress(elapsed);
        if (kind != LaunchKind.Geyser) return t >= .5f;
        SampleGeyser(t, out _, out _, out bool descending);
        return descending;
    }

    // How far past the launch bounds a mounted player is fully out of the arena camera.
    const float SideExit = 2.25f, TopExit = 1.4f, BottomExit = 1f;
    // The lowest visible arc, and how far above the bounds its peak stays clear of the HUD.
    const float LowArc = 1.5f, PeakRoom = .6f;

    // A battle geyser. A flight that crosses the arena leaves the screen on one side
    // and comes in from the other, so the player never jumps between two visible places.
    void SampleGeyser(float t, out Vector2 ground, out float lift, out bool descending)
    {
        Vector2 landing = Wrap(end, bounded, room, tileSize);
        float peak = bounded ? Mathf.Clamp(room.w + PeakRoom - (start.y + end.y) * .5f, Mathf.Min(LowArc, height), height) : height;
        lift = peak * (4f * t * (1f - t));
        descending = t >= .5f;
        if ((landing - end).sqrMagnitude < .0001f) { ground = Vector2.Lerp(start, end, t); return; }

        if (Mathf.Abs(landing.x - end.x) > .01f)
        {
            float side = Mathf.Sign(end.x - start.x);
            float exit = (side > 0 ? room.z : room.x) + side * SideExit, entry = (side > 0 ? room.x : room.z) - side * SideExit;
            float leaving = Mathf.Abs(exit - start.x), travelled = t * (leaving + Mathf.Abs(landing.x - entry));
            ground = new Vector2(travelled < leaving ? start.x + side * travelled : entry + side * (travelled - leaving), start.y);
            return;
        }

        // Half of the flight on each edge. Going down is going up played backwards.
        bool up = end.y > start.y, topLeg = up == t < .5f;
        float leg = t < .5f ? t * 2f : t * 2f - 1f;
        float u = up ? leg : 1f - leg; // 0 starts the climb out of the top or the hop in from the bottom.
        if (topLeg)
        {
            float tile = up ? start.y : landing.y, exit = room.w + TopExit, edge = Mathf.Max(tile, exit - height);
            ground = new Vector2(start.x, Mathf.Lerp(tile, edge, u));
            lift = (exit - edge) * (1f - (1f - u) * (1f - u));
            descending = !up;
        }
        else
        {
            ground = new Vector2(start.x, Mathf.Lerp(room.y - BottomExit, up ? landing.y : start.y, u));
            lift = LowArc * 4f * u * (1f - u);
            descending = leg >= .5f;
        }
    }

    public float VisualHeight(float elapsed)
    {
        if (rootCarriesHeight) return 0;
        float value = Height(elapsed);
        return quantizeVisual ? Mathf.Round(value * 16f) / 16f : value;
    }
    public Vector2 Position(float elapsed) => Ground(elapsed) + (rootCarriesHeight ? Vector2.up * Height(elapsed) : Vector2.zero);

    public static Vector4 Room(Collider2D bounds)
    {
        if (bounds == null) return default;
        var b = bounds.bounds; return new Vector4(b.min.x, b.min.y, b.max.x, b.max.y);
    }
    public static Vector2 Wrap(Vector2 position, bool bounded, Vector4 room, float tileSize)
    {
        if (!bounded) return position;
        float width = room.z - room.x, safeTile = Mathf.Max(.0001f, tileSize);
        if (width > 0)
        {
            while (position.x < room.x) position.x += width;
            while (position.x > room.z) position.x -= width;
        }
        if (room.w - room.y > safeTile)
        {
            // Camera bounds include a margin below the board. A landing must fit
              // the entire tile (3-3 lower geyser ends at -7, room bottom -7.3).
              if (position.y - safeTile * .5f < room.y) position.y = Mathf.Floor((room.w - safeTile) / safeTile) * safeTile;
            else if (position.y > room.w) position.y = Mathf.Ceil((room.y + safeTile) / safeTile) * safeTile;
        }
        return position;
    }
    public static float ClampHeight(float groundY, float height, bool bounded, Vector4 room, float tileSize)
    {
        if (!bounded) return height;
        float safeTile = Mathf.Max(.0001f, tileSize);
        return Mathf.Clamp(groundY + height, room.y + safeTile, room.w - safeTile) - groundY;
    }
}
