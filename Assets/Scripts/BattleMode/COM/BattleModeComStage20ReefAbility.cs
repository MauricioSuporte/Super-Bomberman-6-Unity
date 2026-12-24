using UnityEngine;

// COM routes walk around the reef devices. This ability takes them on purpose,
// to escape or for an occasional ride, and aims every geyser jump.
// Runs after the controller, which releases the synthetic direction while locked.
[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
public sealed class BattleModeComStage20ReefAbility : BattleModeComShortcutAbility
{
    const float GeyserChargeSeconds = 0.5f, GeyserFlightSeconds = 0.75f, CurrentCellsPerSecond = 12f;

    BattleModeComController com;
    Vector2Int committedDevice;
    float committedUntil, nextRideTime, nextAimTime;
    Vector2Int aim;

    public override string DiagnosticName => "Stage20Reef";
    public override bool IsAvailable => base.IsAvailable && Reef;
    protected override float ShortestSeconds => CellSeconds;

    static BattleMode20ReefController Reef => GameManager.Instance ? GameManager.Instance.Reef : null;

    protected override void Awake()
    {
        base.Awake();
        TryGetComponent(out com);
        nextRideTime = Time.time + Random.Range(10f, 20f);
    }

    internal bool IsCommitted(Vector2Int tile) => tile == committedDevice && Time.time < committedUntil;

    protected override bool TryGetShortcut(BattleModeComController controller, BattleModeComDifficultySettings settings,
        Vector2Int tile, Vector2Int direction, Vector2Int start, float walkSeconds,
        out Vector2Int landing, out float arrivalSeconds)
    {
        landing = tile + direction;
        arrivalSeconds = 0f;
        if (!InBounds(landing)) return false;
        var reef = Reef;
        char device = reef.Device(landing);
        if (device == '.' || controller.IsAbilityTileBlockedByBomb(landing)) return false;

        float entry = walkSeconds + CellSeconds;
        float danger = controller.GetAbilityDangerSeconds(landing);
        if (device == 'G')
        {
            if (danger <= entry + GeyserChargeSeconds + settings.dangerReactionSeconds) return false;
            arrivalSeconds = entry + GeyserChargeSeconds + GeyserFlightSeconds;
            return TryAim(controller, reef, landing, false, out _, out landing);
        }

        // Riding against the flow only pushes the player back.
        if (BattleArenaLayout.ReefStep(device) != direction || danger <= entry + settings.dangerReactionSeconds) return false;
        int length = 0;
        while (true)
        {
            Vector2Int next = landing + direction;
            if (!InBounds(next) || !(controller.IsAbilityTileWalkable(next, start) || IsFreeCurrent(controller, reef, next))) break;
            landing = next;
            length++;
        }
        arrivalSeconds = entry + length / CurrentCellsPerSecond;
        return length > 0;
    }

    static bool IsFreeCurrent(BattleModeComController controller, BattleMode20ReefController reef, Vector2Int tile) =>
        reef.Device(tile) is not ('.' or 'G') && !controller.IsAbilityTileBlockedByBomb(tile);

    static bool TryAim(BattleModeComController controller, BattleMode20ReefController reef, Vector2Int geyser,
        bool allowChain, out Vector2Int direction, out Vector2Int landing)
    {
        direction = Vector2Int.zero;
        landing = geyser;
        float best = -1f;
        var room = reef.LaunchRoom;
        foreach (var option in Directions)
        {
            Vector2Int point = BattleMode20ReefController.GeyserLanding(geyser, option, room);
            bool chain = allowChain && reef.Device(point) == 'G';
            if (!chain && !controller.IsAbilityTileWalkable(point, geyser)) continue;
            // Another geyser only keeps the COM in the air, so open floor wins over it.
            float danger = chain ? 0f : controller.GetAbilityDangerSeconds(point);
            if (danger <= best) continue;
            best = danger;
            direction = option;
            landing = point;
        }
        return direction != Vector2Int.zero;
    }

    protected override bool TryStart(Vector2Int tile, Vector2Int direction, out Vector2 move, out Vector2Int target)
    {
        move = direction;
        target = committedDevice = tile + direction;
        committedUntil = Time.time + 0.6f;
        return true;
    }

    public override bool TryBuildCandidateDecision(BattleModeComDifficultySettings settings, BattleModeComController controller,
        Vector2Int myTile, out BattleModeComAbilityDecision decision)
    {
        decision = default;
        // Another decision half way in would turn the COM around on the edge of the device.
        bool entering = Time.time < committedUntil;
        if (!entering && Time.time < nextRideTime || !IsAvailable) return false;
        foreach (var direction in Directions)
        {
            if (entering && myTile + direction != committedDevice) continue;
            if (!TryGetShortcut(controller, settings, myTile, direction, myTile, 0f, out Vector2Int landing, out _) ||
                !float.IsInfinity(controller.GetAbilityDangerSeconds(landing))) continue;
            if (!entering)
            {
                TryStart(myTile, direction, out _, out _);
                nextRideTime = Time.time + Random.Range(10f, 20f);
            }
            decision = new BattleModeComAbilityDecision
            {
                Action = BattleModeComActionType.Reposition,
                Weight = settings.patrolWeight + 600,
                TargetTile = committedDevice,
                HasTarget = true,
                FirstMove = direction,
                Reason = "reef ride",
                InputDescription = "shortcut"
            };
            return true;
        }
        return false;
    }

    // Without a held direction the geyser would keep bouncing the COM in place.
    void Update()
    {
        if (!com || !com.isActiveAndEnabled || !movement || movement.isDead || !movement.InputLocked) return;
        var reef = Reef;
        if (!reef) return;
        Vector2Int tile = Vector2Int.RoundToInt(transform.position);
        if (reef.Device(tile) != 'G')
        {
            nextAimTime = 0f;
            return;
        }
        if (Time.time >= nextAimTime)
        {
            nextAimTime = Time.time + 0.15f;
            if (!TryAim(com, reef, tile, true, out aim, out _)) aim = Vector2Int.up;
        }
        var input = PlayerInputManager.Instance;
        if (!input) return;
        var action = aim == Vector2Int.up ? PlayerAction.MoveUp : aim == Vector2Int.down ? PlayerAction.MoveDown :
            aim == Vector2Int.left ? PlayerAction.MoveLeft : PlayerAction.MoveRight;
        input.SetSyntheticHeld(movement.PlayerId, action, true);
    }
}
