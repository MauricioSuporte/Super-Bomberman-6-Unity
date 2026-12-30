using System.Collections.Generic;
using UnityEngine;

// What a COM must know about the enemies of an arena: to stay out of their way, and to bomb one that comes close.
[DisallowMultipleComponent]
[RequireComponent(typeof(BattleModeComController))]
public sealed class BattleModeComFoesAbility : MonoBehaviour, IBattleModeComStageAbility, IBattleModeComDangerProvider
{
    const float TouchSeconds = 0.05f, ShortestSeconds = 0.25f;
    const int TilesAhead = 2;

    static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

    // Every COM reads the same forecast, made once per frame.
    static readonly Dictionary<Vector2Int, float> danger = new();
    static int forecastFrame = -1;

    readonly List<Vector2Int> blast = new();
    float nextHunt;

    public string DiagnosticName => "Foes";
    public string LastDecisionTrace { get; private set; } = "not evaluated";
    public bool IsAvailable => BattleFoes.Current;

    void Awake() => nextHunt = Time.time + Random.Range(3f, 6f);

    static void Mark(Vector2Int tile, float seconds)
    {
        if (!danger.TryGetValue(tile, out float known) || seconds < known) danger[tile] = seconds;
    }

    static void Forecast()
    {
        if (forecastFrame == Time.frameCount) return;
        forecastFrame = Time.frameCount;
        danger.Clear();
        foreach (var foe in BattleFoes.Current.Alive)
        {
            var place = (Vector2)foe.transform.position;
            var tile = Vector2Int.RoundToInt(place);
            Mark(tile, TouchSeconds);
            float step = 1f / Mathf.Max(0.5f, foe.speed);
            foreach (var direction in Directions)
                for (int i = 1; i <= TilesAhead; i++)
                {
                    var next = tile + direction * i;
                    if (Closed(next)) break;
                    Mark(next, Mathf.Max(ShortestSeconds, (Vector2.Distance(place, next) - 0.8f) * step));
                }
        }
    }

    static bool Closed(Vector2Int tile)
    {
        var game = GameManager.Instance;
        return game.indestructibleTilemap.HasTile(game.indestructibleTilemap.WorldToCell((Vector2)tile)) ||
            game.destructibleTilemap.HasTile(game.destructibleTilemap.WorldToCell((Vector2)tile));
    }

    public bool TryGetDangerSeconds(Vector2Int tile, out float dangerSeconds)
    {
        dangerSeconds = float.PositiveInfinity;
        if (!IsAvailable || !GameManager.Instance) return false;
        Forecast();
        return danger.TryGetValue(tile, out dangerSeconds);
    }

    public bool TryBuildEmergencyDecision(BattleModeComDifficultySettings settings, BattleModeComController com, Vector2Int myTile,
        float currentDangerSeconds, out BattleModeComAbilityDecision decision)
    {
        decision = default;
        return false;
    }

    public bool TryBuildCandidateDecision(BattleModeComDifficultySettings settings, BattleModeComController com, Vector2Int myTile,
        out BattleModeComAbilityDecision decision)
    {
        decision = default;
        if (!IsAvailable || Time.time < nextHunt) return false;
        nextHunt = Time.time + 0.4f;
        blast.Clear();
        com.AppendAbilityBlastTiles(myTile, TryGetComponent<BombController>(out var bomber) ? bomber.GetPlannedExplosionRadius() : 2, blast);
        bool reaches = false;
        foreach (var foe in BattleFoes.Current.Alive) reaches |= blast.Contains(Vector2Int.RoundToInt(foe.transform.position));
        if (!reaches || !com.TryPlanAbilityBombWithEscape(myTile, settings, out Vector2 escape, out Vector2Int target))
        {
            LastDecisionTrace = "no enemy in reach";
            return false;
        }
        nextHunt = Time.time + Random.Range(4f, 8f);
        LastDecisionTrace = "enemy in reach";
        decision = new BattleModeComAbilityDecision
        {
            Action = BattleModeComActionType.CombatPlant,
            Weight = settings.combatPlantWeight,
            TargetTile = target,
            HasTarget = true,
            FirstMove = escape,
            Reason = "bomb for an enemy of the arena",
            InputDescription = "ActionA",
            TapBomb = true
        };
        return true;
    }
}
