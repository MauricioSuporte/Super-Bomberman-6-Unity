using UnityEngine;

// Mounted COMs may only cross stone, the same rule as a human pressing Y while facing it.
[DisallowMultipleComponent]
public sealed class BattleModeComStage16MazeJumpAbility : BattleModeComShortcutAbility
{
    const float FirstArcSeconds = 0.34f, NextArcSeconds = 0.17f;

    MazeJumpAbility jump;

    public override string DiagnosticName => "Stage16MazeJump";
    public override bool IsAvailable => base.IsAvailable && (jump || TryGetComponent(out jump));
    protected override float ShortestSeconds => FirstArcSeconds + NextArcSeconds;

    protected override bool TryGetShortcut(BattleModeComController controller, BattleModeComDifficultySettings settings,
        Vector2Int tile, Vector2Int direction, Vector2Int start, float walkSeconds,
        out Vector2Int landing, out float arrivalSeconds)
    {
        bool found = TryGetLanding(controller, tile, direction, out landing, out int length);
        arrivalSeconds = walkSeconds + FirstArcSeconds + (length - 1) * NextArcSeconds;
        return found;
    }

    protected override bool TryStart(Vector2Int tile, Vector2Int direction, out Vector2 move, out Vector2Int target)
    {
        move = Vector2.zero;
        target = tile;
        return jump.TryComJump(direction);
    }

    bool TryGetLanding(BattleModeComController controller, Vector2Int start, Vector2Int direction,
        out Vector2Int landing, out int length)
    {
        landing = start;
        length = 0;
        if (movement.IsMounted && !MazeJumpAbility.IsStone(start + direction)) return false;
        while (true)
        {
            landing += direction;
            length++;
            if (!InBounds(landing) || ClosedBySuddenDeath(landing)) return false;
            // The first cell must be the obstacle that the jump crosses.
            if (controller.IsAbilityTileWalkable(landing, start)) return length > 1;
        }
    }

    // Occasional jumps connect the walled pockets, but never into a threatened cell.
    internal bool TryRoam(BattleModeComController controller, Vector2 facing)
    {
        Vector2Int tile = Vector2Int.RoundToInt(transform.position);
        if (!IsAvailable || !float.IsInfinity(controller.GetAbilityDangerSeconds(tile))) return false;
        Vector2Int direction = Vector2Int.RoundToInt(facing);
        for (int i = 0; i < 4 && direction != Vector2Int.zero; i++)
        {
            if (TryGetLanding(controller, tile, direction, out Vector2Int landing, out _) &&
                float.IsInfinity(controller.GetAbilityDangerSeconds(landing)) &&
                HasExit(controller, landing) && jump.TryComJump(direction)) return true;
            direction = new Vector2Int(direction.y, -direction.x);
        }
        return false;
    }

    static bool HasExit(BattleModeComController controller, Vector2Int tile)
    {
        foreach (var direction in Directions)
            if (controller.IsAbilityTileWalkable(tile + direction, tile)) return true;
        return false;
    }
}
