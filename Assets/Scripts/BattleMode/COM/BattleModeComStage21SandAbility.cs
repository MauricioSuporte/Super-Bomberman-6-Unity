using UnityEngine;

// The bites reach every COM through BattleArenaWarnings. This ability covers what
// the sand adds: being dragged into a bite, riding the flow to outrun a blast or
// to close in on someone, and dropping bombs that the flow delivers to an enemy.
[DisallowMultipleComponent]
public sealed class BattleModeComStage21SandAbility : BattleModeComShortcutAbility, IBattleModeComDangerProvider
{
    const int MaxRideCells = 8, HuntCells = 4;
    const float BiteSeconds = 0.5f;

    float nextBombTime, nextRideTime, rideUntil;

    public override string DiagnosticName => "Stage21Sand";
    public override bool IsAvailable => base.IsAvailable && Pyramid && Pyramid.Belts && Pyramid.Belts.isActiveAndEnabled;
    protected override float ShortestSeconds => RideCellSeconds;

    static BattleMode21PyramidController Pyramid => GameManager.Instance ? GameManager.Instance.Pyramid : null;

    // Walking with the flow gains a third of the speed on top of the sand itself.
    float RideCellSeconds => 1f / (Mathf.Max(1f, movement.speed) * 4f / 3f + Pyramid.Belts.SpeedTilesPerSecond);

    protected override void Awake()
    {
        base.Awake();
        nextBombTime = Time.time + Random.Range(2f, 5f);
        nextRideTime = Time.time + Random.Range(4f, 9f);
    }

    static Vector2Int Flow(Vector2Int tile) => BattleArenaLayout.ReefStep(Pyramid.Flow(tile));

    protected override bool HasShortcutNear(Vector2Int tile)
    {
        var pyramid = Pyramid;
        for (int y = -MaxWalkDepth; y <= MaxWalkDepth; y++)
        for (int x = Mathf.Abs(y) - MaxWalkDepth; x <= MaxWalkDepth - Mathf.Abs(y); x++)
            if (pyramid.Flow(tile + new Vector2Int(x, y)) != '.') return true;
        return false;
    }

    // Standing still on the sand can still end inside the mouth of a worm.
    public bool TryGetDangerSeconds(Vector2Int tile, out float dangerSeconds)
    {
        dangerSeconds = float.PositiveInfinity;
        var warnings = GameManager.Instance ? GameManager.Instance.ArenaWarnings : null;
        if (warnings == null || !IsAvailable) return false;
        float cellSeconds = 1f / Pyramid.Belts.SpeedTilesPerSecond;
        for (int step = 1; step <= 2; step++)
        {
            var flow = Flow(tile);
            if (flow == Vector2Int.zero) return false;
            tile += flow;
            float impact = warnings.Seconds(tile, Time.time);
            float arrival = (step - 0.5f) * cellSeconds;
            if (float.IsInfinity(impact) || arrival >= impact + BiteSeconds) continue;
            dangerSeconds = Mathf.Max(impact, arrival);
            return true;
        }
        return false;
    }

    protected override bool TryGetShortcut(BattleModeComController controller, BattleModeComDifficultySettings settings,
        Vector2Int tile, Vector2Int direction, Vector2Int start, float walkSeconds,
        out Vector2Int landing, out float arrivalSeconds)
    {
        landing = tile;
        arrivalSeconds = walkSeconds;
        if (Flow(tile) != direction) return false;
        float cellSeconds = RideCellSeconds;
        for (int length = 0; length < MaxRideCells; length++)
        {
            var flow = Flow(landing);
            if (flow == Vector2Int.zero) break;
            Vector2Int next = landing + flow;
            if (!InBounds(next) || !controller.IsAbilityTileWalkable(next, start)) break;
            float arrival = arrivalSeconds + cellSeconds;
            float danger = controller.GetAbilityDangerAfter(next, arrival);
            if (danger <= arrival + settings.dangerReactionSeconds) break;
            landing = next;
            arrivalSeconds = arrival;
            // The first clear cell is where the COM steps out of the ride.
            if (float.IsInfinity(danger)) break;
        }
        return landing != tile && landing != start;
    }

    protected override bool TryStart(Vector2Int tile, Vector2Int direction, out Vector2 move, out Vector2Int target)
    {
        move = direction;
        target = tile + direction;
        return true;
    }

    public override bool TryBuildCandidateDecision(BattleModeComDifficultySettings settings, BattleModeComController controller,
        Vector2Int myTile, out BattleModeComAbilityDecision decision)
    {
        decision = default;
        if (Time.time < nextBombTime && Time.time < nextRideTime && Time.time >= rideUntil || !IsAvailable) return false;
        var flow = Flow(myTile);
        return flow != Vector2Int.zero && (TrySandBomb(settings, controller, myTile, out decision) ||
            TryHuntRide(settings, controller, myTile, flow, out decision));
    }

    bool TrySandBomb(BattleModeComDifficultySettings settings, BattleModeComController controller, Vector2Int myTile,
        out BattleModeComAbilityDecision decision)
    {
        decision = default;
        if (Time.time < nextBombTime) return false;
        nextBombTime = Time.time + 0.4f;
        if (!Pyramid.Belts.TryPredictConveyorWorldPosition(myTile, controller.GetAbilityBombFuseSeconds(), out Vector2 carried)) return false;
        Vector2Int blast = Vector2Int.RoundToInt(carried);
        if (blast == myTile || !controller.WouldAbilityBlastHitEnemy(blast, myTile) ||
            !controller.TryPlanAbilityBombWithEscape(myTile, settings, out Vector2 escape, out Vector2Int target)) return false;
        nextBombTime = Time.time + Random.Range(3f, 6f);
        decision = new BattleModeComAbilityDecision
        {
            Action = BattleModeComActionType.CombatPlant,
            Weight = settings.combatPlantWeight + 200,
            TargetTile = target,
            HasTarget = true,
            FirstMove = escape,
            Reason = "sand bomb delivery",
            InputDescription = "ActionA+sand",
            TapBomb = true
        };
        return true;
    }

    bool TryHuntRide(BattleModeComDifficultySettings settings, BattleModeComController controller, Vector2Int myTile,
        Vector2Int flow, out BattleModeComAbilityDecision decision)
    {
        decision = default;
        if (Time.time < nextRideTime && Time.time >= rideUntil) return false;
        if (!controller.TryGetAbilityNearestEnemy(myTile, out Vector2Int enemy)) return false;
        Vector2Int end = myTile;
        for (int length = 0; length < HuntCells; length++)
        {
            var step = Flow(end);
            if (step == Vector2Int.zero || !controller.IsAbilityTileWalkable(end + step, myTile) ||
                !float.IsInfinity(controller.GetAbilityDangerSeconds(end + step))) break;
            end += step;
        }
        if (end == myTile || Distance(end, enemy) >= Distance(myTile, enemy)) return false;
        if (Time.time >= rideUntil)
        {
            rideUntil = Time.time + 1.2f;
            nextRideTime = Time.time + Random.Range(6f, 12f);
        }
        decision = new BattleModeComAbilityDecision
        {
            Action = BattleModeComActionType.Reposition,
            Weight = settings.patrolWeight + 150,
            TargetTile = end,
            HasTarget = true,
            FirstMove = flow,
            Reason = "sand ride",
            InputDescription = "shortcut"
        };
        return true;
    }

    static int Distance(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
}
