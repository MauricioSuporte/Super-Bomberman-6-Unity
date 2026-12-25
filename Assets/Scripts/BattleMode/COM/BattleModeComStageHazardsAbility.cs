using System.Collections.Generic;
using UnityEngine;

// What a COM must know about the hazards of custom stages: explosive blocks light each
// other, a quake sets off every bomb and the wind carries bombs away. Shocks, rockets,
// barrels and lightning already reach every COM through BattleArenaWarnings.
[DisallowMultipleComponent]
[RequireComponent(typeof(BattleModeComController))]
public sealed class BattleModeComStageHazardsAbility : MonoBehaviour, IBattleModeComStageAbility, IBattleModeComDangerProvider,
    IBattleModeComPlannedBombDangerProvider
{
    static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
    const float ChainSeconds = 0.1f;

    // Every COM reads the same forecast, made once per frame.
    static readonly Dictionary<Vector2Int, float> blockDanger = new(), windDanger = new();
    static readonly List<(Vector2Int tile, float seconds)> chain = new();
    static readonly List<Vector2Int> cross = new();
    static StageHazards forecastOf;
    static int forecastFrame = -1;

    BattleModeComController controller;
    float nextWindBomb;

    static StageHazards Hazards => GameManager.Instance ? GameManager.Instance.Hazards : null;

    public string DiagnosticName => "StageHazards";
    public string LastDecisionTrace { get; private set; } = "not evaluated";
    public bool IsAvailable => Hazards;

    void Awake()
    {
        TryGetComponent(out controller);
        nextWindBomb = Time.time + Random.Range(3f, 6f);
    }

    static Vector2Int ToTile(Vector3Int cell) => Vector2Int.RoundToInt((Vector2)GameManager.Instance.groundTilemap.GetCellCenterWorld(cell));
    static bool Walled(Vector2Int tile)
    {
        var walls = GameManager.Instance.indestructibleTilemap;
        return walls.HasTile(walls.WorldToCell((Vector2)tile));
    }

    static void Cross(Vector2Int origin)
    {
        cross.Clear();
        cross.Add(origin);
        foreach (var direction in Directions)
            for (int step = 1; step <= StageHazards.ExplosiveRadius && !Walled(origin + direction * step); step++) cross.Add(origin + direction * step);
    }

    static void Mark(Dictionary<Vector2Int, float> map, Vector2Int tile, float seconds)
    {
        if (!map.TryGetValue(tile, out float known) || seconds < known) map[tile] = seconds;
    }

    void Forecast(StageHazards hazards)
    {
        if (forecastFrame == Time.frameCount && forecastOf == hazards) return;
        forecastFrame = Time.frameCount;
        forecastOf = hazards;
        blockDanger.Clear();
        windDanger.Clear();
        float gustSeconds = hazards.GustSecondsLeft(out var wind);
        if (!float.IsInfinity(gustSeconds)) ForecastWind(gustSeconds, wind);
        if (hazards.Explosives.Count == 0) return;

        chain.Clear();
        foreach (var cell in hazards.Explosives)
        {
            var tile = ToTile(cell);
            float seconds = hazards.SecondsUntilLit(cell);
            foreach (var bomb in Bomb.ActiveBombs)
                if (Counts(bomb) && Reaches(bomb, Vector2Int.RoundToInt(bomb.GetLogicalPosition()), tile))
                    seconds = Mathf.Min(seconds, Fuse(bomb) + ChainSeconds);
            var warnings = GameManager.Instance.ArenaWarnings;
            if (warnings != null) seconds = Mathf.Min(seconds, warnings.Seconds(tile, Time.time) + ChainSeconds);
            chain.Add((tile, seconds));
        }
        // One round per block is always enough, whatever the rounding of the times does.
        bool changed = true;
        for (int round = 0; changed && round < chain.Count; round++)
        {
            changed = false;
            for (int i = 0; i < chain.Count; i++)
            {
                if (float.IsInfinity(chain[i].seconds)) continue;
                Cross(chain[i].tile);
                for (int j = 0; j < chain.Count; j++)
                {
                    if (chain[j].seconds <= chain[i].seconds + ChainSeconds + 0.01f || !cross.Contains(chain[j].tile)) continue;
                    chain[j] = (chain[j].tile, chain[i].seconds + ChainSeconds);
                    changed = true;
                }
            }
        }
        foreach (var (tile, seconds) in chain)
        {
            if (float.IsInfinity(seconds)) continue;
            Cross(tile);
            foreach (var hit in cross) Mark(blockDanger, hit, seconds);
        }
    }

    static bool Counts(Bomb bomb) => bomb && !bomb.HasExploded && !bomb.IsBeingHeldByPowerGlove;
    static float Fuse(Bomb bomb) => bomb.IsControlBomb ? 0.65f : bomb.RemainingFuseSeconds;
    bool Reaches(Bomb bomb, Vector2Int from, Vector2Int tile) => (from.x == tile.x || from.y == tile.y) && controller.DoesPredictedBombBlastReachTile(bomb, from, tile);

    static bool Blocked(Vector2Int tile)
    {
        var game = GameManager.Instance;
        return !game.groundTilemap.HasTile(game.groundTilemap.WorldToCell((Vector2)tile)) || Walled(tile) ||
            game.destructibleTilemap.HasTile(game.destructibleTilemap.WorldToCell((Vector2)tile));
    }

    // A bomb may explode anywhere on its way.
    void ForecastWind(float gustSeconds, Vector2Int wind)
    {
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (!Counts(bomb) || Fuse(bomb) < gustSeconds) continue;
            var tile = Vector2Int.RoundToInt(bomb.GetLogicalPosition());
            for (int step = 0; step < CustomStage.Width && !Blocked(tile + wind); step++)
            {
                tile += wind;
                for (int side = 0; side < 4; side++)
                for (int reach = 0; reach < CustomStage.Width; reach++)
                {
                    var hit = tile + Directions[side] * reach;
                    if (!Reaches(bomb, tile, hit)) break;
                    Mark(windDanger, hit, Fuse(bomb));
                }
            }
        }
    }

    public bool TryGetDangerSeconds(Vector2Int tile, out float dangerSeconds)
    {
        dangerSeconds = float.PositiveInfinity;
        var hazards = Hazards;
        if (!hazards) return false;
        Forecast(hazards);
        if (blockDanger.TryGetValue(tile, out float seconds)) dangerSeconds = seconds;
        if (windDanger.TryGetValue(tile, out seconds)) dangerSeconds = Mathf.Min(dangerSeconds, seconds);
        return !float.IsInfinity(dangerSeconds);
    }

    // A bomb beside an explosive block is a much larger bomb.
    public bool TryAppendPlannedBombDangerTiles(Vector2Int plantTile, List<Vector2Int> planned)
    {
        var hazards = Hazards;
        if (!hazards || planned == null) return false;
        bool added = false;
        if (hazards.Explosives.Count > 0)
            for (bool again = true; again;)
            {
                again = false;
                foreach (var cell in hazards.Explosives)
                {
                    var tile = ToTile(cell);
                    if (!planned.Contains(tile)) continue;
                    Cross(tile);
                    foreach (var hit in cross)
                    {
                        if (planned.Contains(hit)) continue;
                        planned.Add(hit);
                        again = added = true;
                    }
                }
            }
        if (float.IsInfinity(hazards.GustSecondsLeft(out var wind))) return added;
        int radius = TryGetComponent<BombController>(out var bomber) ? bomber.GetPlannedExplosionRadius() : 2;
        for (var tile = plantTile; !Blocked(tile + wind);)
        {
            tile += wind;
            cross.Clear();
            controller.AppendAbilityBlastTiles(tile, radius, cross);
            foreach (var hit in cross) if (!planned.Contains(hit)) { planned.Add(hit); added = true; }
        }
        return added;
    }

    public bool TryBuildEmergencyDecision(BattleModeComDifficultySettings settings, BattleModeComController com, Vector2Int myTile,
        float currentDangerSeconds, out BattleModeComAbilityDecision decision)
    {
        decision = default;
        return false;
    }

    // Drops a bomb that the wind is about to deliver to somebody.
    public bool TryBuildCandidateDecision(BattleModeComDifficultySettings settings, BattleModeComController com, Vector2Int myTile,
        out BattleModeComAbilityDecision decision)
    {
        decision = default;
        var hazards = Hazards;
        if (!hazards || Time.time < nextWindBomb || float.IsInfinity(hazards.GustSecondsLeft(out var wind))) return false;
        nextWindBomb = Time.time + 0.4f;
        var landing = myTile;
        while (!Blocked(landing + wind)) landing += wind;
        if (landing == myTile || !com.WouldAbilityBlastHitEnemy(landing, myTile) ||
            !com.TryPlanAbilityBombWithEscape(myTile, settings, out Vector2 escape, out Vector2Int target))
        {
            LastDecisionTrace = "wind has nobody to reach";
            return false;
        }
        nextWindBomb = Time.time + Random.Range(5f, 9f);
        LastDecisionTrace = "wind bomb";
        decision = new BattleModeComAbilityDecision
        {
            Action = BattleModeComActionType.CombatPlant,
            Weight = settings.combatPlantWeight + 200,
            TargetTile = target,
            HasTarget = true,
            FirstMove = escape,
            Reason = "wind bomb delivery",
            InputDescription = "ActionA+wind",
            TapBomb = true
        };
        return true;
    }
}
