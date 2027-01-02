using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerIdentity))]
[RequireComponent(typeof(MovementController))]
[RequireComponent(typeof(BattleModeComController))]
public sealed class BattleModeComStage3PowderTrailAbility :
    MonoBehaviour,
    IBattleModeComStageAbility,
    IBattleModeComDangerProvider,
    IBattleModeComPlannedBombDangerProvider
{
    private readonly List<Vector2> trailWorldPositions = new();
    // Each tile knows its connected trail: fire on one trail is no danger on another.
    private readonly Dictionary<Vector2Int, int> trailTiles = new();
    private readonly List<float> trailDangerSeconds = new();
    private readonly List<Vector2Int> trailTriggerTiles = new();
    private readonly HashSet<int> plannedTrails = new();
    private readonly HashSet<Vector2Int> ignoredBombTiles = new();
    private readonly List<Bomb> activeBombs = new();
    private readonly List<float> predictedDetonationSeconds = new();

    private PlayerIdentity identity;
    private MovementController movement;
    private BattleModeComController comController;
    private BattleMode3PowderTrailController powderTrailController;
    private float tileSize = 1f;
    private int predictionFrame = -1;
    private string lastDecisionTrace = "not evaluated";

    public bool IsAvailable
    {
        get
        {
            CacheReferences();
            return identity != null &&
                   movement != null &&
                   !movement.isDead &&
                   comController != null &&
                   powderTrailController != null &&
                   powderTrailController.isActiveAndEnabled &&
                   trailTiles.Count > 0;
        }
    }

    public string DiagnosticName => "Stage3PowderTrail";
    public string LastDecisionTrace => lastDecisionTrace;

    private void Awake() => CacheReferences();
    private void OnEnable() => CacheReferences();

    private void CacheReferences()
    {
        if (identity == null)
            TryGetComponent(out identity);

        if (movement == null)
            TryGetComponent(out movement);

        if (comController == null)
            TryGetComponent(out comController);

        if (powderTrailController == null)
        {
            powderTrailController =
                FindAnyObjectByType<BattleMode3PowderTrailController>();
        }

        if (movement != null)
            tileSize = Mathf.Max(0.01f, movement.tileSize);

        if (powderTrailController != null && trailTiles.Count == 0)
            RefreshTrailTiles();
    }

    private void RefreshTrailTiles()
    {
        trailTiles.Clear();
        trailWorldPositions.Clear();
        powderTrailController.CopyTrailWorldPositions(trailWorldPositions);

        for (int i = 0; i < trailWorldPositions.Count; i++)
            trailTiles[WorldToTile(trailWorldPositions[i])] = powderTrailController.TrailAt(trailWorldPositions[i]);

        predictionFrame = -1;
    }

    public bool TryGetDangerSeconds(Vector2Int tile, out float dangerSeconds)
    {
        dangerSeconds = float.PositiveInfinity;

        if (!IsAvailable || !trailTiles.TryGetValue(tile, out int trail))
            return false;

        RefreshPrediction();
        if (trail < 0 || trail >= trailDangerSeconds.Count || float.IsInfinity(trailDangerSeconds[trail]))
            return false;

        dangerSeconds = trailDangerSeconds[trail];
        return true;
    }

    public bool TryAppendPlannedBombDangerTiles(
        Vector2Int plantTile,
        List<Vector2Int> plannedDangerTiles)
    {
        if (!IsAvailable || plannedDangerTiles == null)
            return false;

        plannedTrails.Clear();
        for (int i = 0; i < plannedDangerTiles.Count; i++)
            if (trailTiles.TryGetValue(plannedDangerTiles[i], out int trail))
                plannedTrails.Add(trail);

        if (plannedTrails.Count == 0)
            return false;

        foreach (var entry in trailTiles)
        {
            if (plannedTrails.Contains(entry.Value) && !plannedDangerTiles.Contains(entry.Key))
                plannedDangerTiles.Add(entry.Key);
        }

        return true;
    }

    private void RefreshPrediction()
    {
        if (predictionFrame == Time.frameCount)
            return;

        predictionFrame = Time.frameCount;
        trailDangerSeconds.Clear();
        trailTriggerTiles.Clear();
        for (int trail = 0; trail < powderTrailController.TrailCount; trail++)
        {
            trailDangerSeconds.Add(powderTrailController.IsTrailBurning(trail) ? 0f : float.PositiveInfinity);
            trailTriggerTiles.Add(default);
        }

        CollectBombs();
        // Each round can only add trails reached through the bombs of the last one.
        for (int round = 0; round <= trailDangerSeconds.Count; round++)
        {
            RelaxBombChains();
            RelaxTrails();
            if (!RelaxBombsOnTrails())
                break;
        }
    }

    private void RelaxTrails()
    {
        for (int i = 0; i < activeBombs.Count; i++)
        {
            Bomb bomb = activeBombs[i];
            BuildIgnoredBombTiles(predictedDetonationSeconds[i]);

            float dangerSeconds = Mathf.Max(0f, predictedDetonationSeconds[i]);

            foreach (var entry in trailTiles)
            {
                int trail = entry.Value;
                if (trail < 0 || trail >= trailDangerSeconds.Count ||
                    dangerSeconds >= trailDangerSeconds[trail] ||
                    !comController.DoesBombBlastReachTile(bomb, entry.Key, ignoredBombTiles))
                    continue;

                trailDangerSeconds[trail] = dangerSeconds;
                trailTriggerTiles[trail] = WorldToTile(bomb.GetLogicalPosition());
            }
        }
    }

    // A burning trail sets off the bombs on it, and their blast may reach another trail.
    private bool RelaxBombsOnTrails()
    {
        bool changed = false;
        for (int i = 0; i < activeBombs.Count; i++)
        {
            if (!trailTiles.TryGetValue(WorldToTile(activeBombs[i].GetLogicalPosition()), out int trail) ||
                trail < 0 || trail >= trailDangerSeconds.Count)
                continue;

            float chainedSeconds = trailDangerSeconds[trail] + Mathf.Max(0f, activeBombs[i].chainStepDelay);
            if (chainedSeconds >= predictedDetonationSeconds[i])
                continue;

            predictedDetonationSeconds[i] = chainedSeconds;
            changed = true;
        }

        return changed;
    }

    private void CollectBombs()
    {
        activeBombs.Clear();
        predictedDetonationSeconds.Clear();

        foreach (Bomb bomb in Bomb.ActiveBombs)
        {
            if (bomb == null ||
                bomb.HasExploded ||
                bomb.IsBeingHeldByPowerGlove)
            {
                continue;
            }

            activeBombs.Add(bomb);
            predictedDetonationSeconds.Add(
                bomb.IsControlBomb ? 0.65f : bomb.RemainingFuseSeconds);
        }
    }

    private void RelaxBombChains()
    {
        // Relax chain timings so a bomb triggered by another uses the earlier
        // detonation time instead of its original fuse.
        for (int pass = 0; pass < activeBombs.Count - 1; pass++)
        {
            bool changed = false;

            for (int sourceIndex = 0; sourceIndex < activeBombs.Count; sourceIndex++)
            {
                Bomb sourceBomb = activeBombs[sourceIndex];
                float sourceSeconds = predictedDetonationSeconds[sourceIndex];
                BuildIgnoredBombTiles(sourceSeconds);

                for (int targetIndex = 0; targetIndex < activeBombs.Count; targetIndex++)
                {
                    if (sourceIndex == targetIndex)
                        continue;

                    Bomb targetBomb = activeBombs[targetIndex];
                    float chainedSeconds =
                        sourceSeconds +
                        Mathf.Max(0f, targetBomb.chainStepDelay);

                    if (chainedSeconds >= predictedDetonationSeconds[targetIndex])
                        continue;

                    Vector2Int targetTile =
                        WorldToTile(targetBomb.GetLogicalPosition());

                    if (!comController.DoesBombBlastReachTile(
                            sourceBomb,
                            targetTile,
                            ignoredBombTiles))
                    {
                        continue;
                    }

                    predictedDetonationSeconds[targetIndex] = chainedSeconds;
                    changed = true;
                }
            }

            if (!changed)
                break;
        }
    }

    private void BuildIgnoredBombTiles(float detonationSeconds)
    {
        ignoredBombTiles.Clear();

        for (int i = 0; i < activeBombs.Count; i++)
        {
            if (predictedDetonationSeconds[i] > detonationSeconds)
                continue;

            ignoredBombTiles.Add(
                WorldToTile(activeBombs[i].GetLogicalPosition()));
        }
    }

    public bool TryBuildEmergencyDecision(
        BattleModeComDifficultySettings settings,
        BattleModeComController controller,
        Vector2Int myTile,
        float currentDangerSeconds,
        out BattleModeComAbilityDecision decision)
    {
        decision = default;
        lastDecisionTrace = "emergency start";

        if (!TryGetDangerSeconds(myTile, out float dangerSeconds))
        {
            lastDecisionTrace = "emergency outside powder trail danger";
            return false;
        }

        if (controller == null ||
            !controller.TryFindAbilityEscape(
                settings,
                myTile,
                out Vector2 firstMove,
                out Vector2Int targetTile,
                out string route))
        {
            lastDecisionTrace =
                $"emergency trailDanger:{dangerSeconds:F2} no safe escape route";
            return false;
        }

        int trail = trailTiles[myTile];
        string trigger = powderTrailController.IsTrailBurning(trail)
            ? $"active:{powderTrailController.TrailSecondsRemaining(trail):F2}"
            : $"bomb:{trailTriggerTiles[trail]}";

        lastDecisionTrace =
            $"emergency trailDanger:{dangerSeconds:F2} trigger:{trigger} " +
            $"target:{targetTile} route:{route}";
        decision = new BattleModeComAbilityDecision
        {
            Action = BattleModeComActionType.Reposition,
            Weight = settings.patrolWeight + 500,
            TargetTile = targetTile,
            HasTarget = true,
            FirstMove = firstMove,
            Reason = "escape stage 3 powder trail explosion",
            InputDescription = FirstMoveDescription(firstMove)
        };
        return true;
    }

    public bool TryBuildCandidateDecision(
        BattleModeComDifficultySettings settings,
        BattleModeComController controller,
        Vector2Int myTile,
        out BattleModeComAbilityDecision decision)
    {
        decision = default;
        lastDecisionTrace = TryGetDangerSeconds(myTile, out float dangerSeconds)
            ? $"candidate trailDanger:{dangerSeconds:F2} handled as emergency"
            : "candidate no powder trail threat";
        return false;
    }

    private Vector2Int WorldToTile(Vector2 world)
    {
        float size = Mathf.Max(0.01f, tileSize);
        return new Vector2Int(
            Mathf.RoundToInt(world.x / size),
            Mathf.RoundToInt(world.y / size));
    }

    private static string FirstMoveDescription(Vector2 move)
    {
        if (move.x > 0.5f)
            return "MoveRight";

        if (move.x < -0.5f)
            return "MoveLeft";

        if (move.y > 0.5f)
            return "MoveUp";

        if (move.y < -0.5f)
            return "MoveDown";

        return "none";
    }
}
