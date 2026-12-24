using UnityEngine;

// Shared planner for arenas whose mechanic is also a way out, such as the maze
// jump or the reef geysers. Walking always comes first. When no safe walk is
// left, it looks for the nearest shortcut that ends somewhere safe.
[RequireComponent(typeof(MovementController))]
public abstract class BattleModeComShortcutAbility : MonoBehaviour, IBattleModeComStageAbility
{
    const int Width = 13, Height = 11, MinX = -7, MinY = -6;
    protected const int MaxWalkDepth = 5;

    protected static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

    // Decisions are synchronous on the main thread, so every COM shares one scratch area.
    static readonly Vector2Int[] queue = new Vector2Int[Width * Height];
    static readonly int[] stamps = new int[Width * Height];
    static readonly byte[] depths = new byte[Width * Height];
    static readonly Vector2Int[] firstSteps = new Vector2Int[Width * Height];
    static int stamp;

    protected MovementController movement;
    protected BattleSuddenDeathController suddenDeath;
    string lastDecisionTrace = "not evaluated";

    public abstract string DiagnosticName { get; }
    public string LastDecisionTrace => lastDecisionTrace;
    public virtual bool IsAvailable => movement && !movement.isDead;

    protected abstract float ShortestSeconds { get; }

    // Reports where a shortcut taken from this cell ends and when. Seconds already
    // include the walk to the cell.
    protected abstract bool TryGetShortcut(BattleModeComController controller, BattleModeComDifficultySettings settings,
        Vector2Int tile, Vector2Int direction, Vector2Int start, float walkSeconds,
        out Vector2Int landing, out float arrivalSeconds);

    protected abstract bool TryStart(Vector2Int tile, Vector2Int direction, out Vector2 move, out Vector2Int target);

    // Skips the whole search when the arena has nothing within reach.
    protected virtual bool HasShortcutNear(Vector2Int tile) => true;

    protected virtual void Awake()
    {
        TryGetComponent(out movement);
        suddenDeath = FindAnyObjectByType<BattleSuddenDeathController>();
    }

    protected static bool InBounds(Vector2Int tile) =>
        tile.x >= MinX && tile.x < MinX + Width && tile.y >= MinY && tile.y < MinY + Height;

    protected float CellSeconds => 1f / Mathf.Max(1f, movement.speed);

    protected bool ClosedBySuddenDeath(Vector2Int tile) => suddenDeath && suddenDeath.IsActiveSuddenDeathWorldPosition(tile);

    static int Index(Vector2Int tile) => tile.x - MinX + (tile.y - MinY) * Width;

    public bool TryBuildEmergencyDecision(BattleModeComDifficultySettings settings, BattleModeComController controller,
        Vector2Int myTile, float currentDangerSeconds, out BattleModeComAbilityDecision decision)
    {
        decision = default;
        if (!IsAvailable || !InBounds(myTile))
        {
            lastDecisionTrace = "emergency unavailable";
            return false;
        }
        if (!HasShortcutNear(myTile))
        {
            lastDecisionTrace = "emergency no shortcut near";
            return false;
        }
        if (controller.TryFindAbilityEscape(settings, myTile, out _, out _, out _))
        {
            lastDecisionTrace = "emergency walking escape available";
            return false;
        }
        if (!TryPlan(settings, controller, myTile, currentDangerSeconds,
                out Vector2Int firstStep, out Vector2Int direction, out Vector2Int target))
        {
            lastDecisionTrace = "emergency no shortcut";
            return false;
        }

        Vector2 move = firstStep;
        if (firstStep == Vector2Int.zero && !TryStart(myTile, direction, out move, out target))
        {
            lastDecisionTrace = "emergency shortcut refused";
            return false;
        }

        lastDecisionTrace = firstStep == Vector2Int.zero ? "emergency shortcut" : "emergency walk to shortcut";
        decision = new BattleModeComAbilityDecision
        {
            Action = BattleModeComActionType.Reposition,
            Weight = settings.patrolWeight + 500,
            TargetTile = target,
            HasTarget = true,
            FirstMove = move,
            Reason = "arena shortcut escape",
            InputDescription = "shortcut"
        };
        return true;
    }

    public virtual bool TryBuildCandidateDecision(BattleModeComDifficultySettings settings, BattleModeComController controller,
        Vector2Int myTile, out BattleModeComAbilityDecision decision)
    {
        decision = default;
        lastDecisionTrace = "candidate not used";
        return false;
    }

    // Walks at most a few cells and stops as soon as no earlier landing is possible.
    bool TryPlan(BattleModeComDifficultySettings settings, BattleModeComController controller, Vector2Int start,
        float currentDangerSeconds, out Vector2Int bestStep, out Vector2Int bestDirection, out Vector2Int target)
    {
        bestStep = bestDirection = Vector2Int.zero;
        target = start;
        float bestSeconds = float.PositiveInfinity;
        // A threatened landing still helps if it burns clearly later than this cell.
        float latestDanger = currentDangerSeconds + 0.3f;
        bool found = false;
        float cellSeconds = CellSeconds;

        int head = 0, tail = 0;
        stamp++;
        queue[tail++] = start;
        stamps[Index(start)] = stamp;
        depths[Index(start)] = 0;
        while (head < tail)
        {
            Vector2Int tile = queue[head++];
            int index = Index(tile);
            int depth = depths[index];
            float walk = depth == 0 ? 0f :
                (depth - 1) * cellSeconds + controller.GetAbilityFirstMoveTraversalSeconds(firstSteps[index]);
            if (walk + ShortestSeconds >= bestSeconds) break;

            foreach (var direction in Directions)
            {
                if (!TryGetShortcut(controller, settings, tile, direction, start, walk,
                        out Vector2Int landing, out float arrival)) continue;
                float danger = controller.GetAbilityDangerAfter(landing, arrival);
                if (float.IsInfinity(danger))
                {
                    if (arrival >= bestSeconds) continue;
                    bestSeconds = arrival;
                }
                else
                {
                    if (!float.IsInfinity(bestSeconds) || danger <= latestDanger ||
                        danger <= arrival + settings.dangerReactionSeconds) continue;
                    latestDanger = danger;
                }
                found = true;
                bestStep = depth == 0 ? Vector2Int.zero : firstSteps[index];
                bestDirection = direction;
                target = depth == 0 ? landing : tile;
            }

            if (depth >= MaxWalkDepth) continue;
            foreach (var direction in Directions)
            {
                Vector2Int next = tile + direction;
                if (!InBounds(next)) continue;
                int nextIndex = Index(next);
                if (stamps[nextIndex] == stamp || !controller.IsAbilityTileWalkable(next, start)) continue;
                Vector2Int first = depth == 0 ? direction : firstSteps[index];
                float arrival = depth * cellSeconds + controller.GetAbilityFirstMoveTraversalSeconds(first);
                if (controller.IsAbilityTileDangerousAt(next, arrival, settings)) continue;
                stamps[nextIndex] = stamp;
                depths[nextIndex] = (byte)(depth + 1);
                firstSteps[nextIndex] = first;
                queue[tail++] = next;
            }
        }
        return found;
    }
}
