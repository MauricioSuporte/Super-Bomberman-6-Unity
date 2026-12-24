using UnityEngine;

// COM routes walk around the reef devices. This ability takes them on purpose,
// to escape or for an occasional ride, and aims every geyser jump.
// Runs after the controller, which releases the synthetic direction while locked.
[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
public sealed class BattleModeComStage20ReefAbility : BattleModeComShortcutAbility
{
    const float GeyserChargeSeconds = 0.5f, CurrentCellsPerSecond = 12f;
    const int AgainstFlowCells = 3;

    BattleModeComController com;
    Vector2Int committedDevice;
    float committedUntil, nextRideTime, nextAimTime, launchTime;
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

    protected override bool HasShortcutNear(Vector2Int tile) => Reef.HasDeviceWithin(tile, MaxWalkDepth + 1);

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
        if (device == 'G')
            return controller.GetAbilityDangerSeconds(landing) > entry + GeyserChargeSeconds + settings.dangerReactionSeconds &&
                TryAim(controller, reef, landing, entry + GeyserChargeSeconds, false, out _, out landing, out arrivalSeconds);

        // Entering against the flow throws the player back a few cells, which still outruns walking.
        var flow = BattleArenaLayout.ReefStep(device);
        if (flow != direction && flow != -direction) return false;
        int longest = flow == direction ? int.MaxValue : AgainstFlowCells, length = 0;
        arrivalSeconds = entry;
        while (true)
        {
            // Nobody can stop halfway, so every cell has to be clear while the ride crosses it.
            if (controller.GetAbilityDangerAfter(landing, arrivalSeconds) <= arrivalSeconds + settings.dangerReactionSeconds) return false;
            Vector2Int next = landing + flow;
            if (length == longest || !InBounds(next) ||
                !(controller.IsAbilityTileWalkable(next, start) || IsFreeCurrent(controller, reef, next))) break;
            landing = next;
            length++;
            arrivalSeconds += 1f / CurrentCellsPerSecond;
        }
        return length > 0 && landing != start;
    }

    static bool IsFreeCurrent(BattleModeComController controller, BattleMode20ReefController reef, Vector2Int tile) =>
        reef.Device(tile) is not ('.' or 'G') && !controller.IsAbilityTileBlockedByBomb(tile);

    static bool TryAim(BattleModeComController controller, BattleMode20ReefController reef, Vector2Int geyser,
        float launchSeconds, bool allowChain, out Vector2Int direction, out Vector2Int landing, out float arrivalSeconds)
    {
        direction = Vector2Int.zero;
        landing = geyser;
        arrivalSeconds = 0f;
        float best = -1f;
        var room = reef.LaunchRoom;
        foreach (var option in Directions)
        {
            Vector2Int point = BattleMode20ReefController.GeyserLanding(geyser, option, room);
            bool chain = allowChain && reef.Device(point) == 'G';
            if (!chain && !controller.IsAbilityTileWalkable(point, geyser)) continue;
            // Another geyser only keeps the COM in the air, so open floor wins over it.
            bool crosses = point != geyser + option * GeyserLauncherBootstrap.LaunchTiles;
            float arrival = launchSeconds + (crosses ? SpringLauncher.ArenaCrossingSeconds : GeyserLauncherBootstrap.FlightSeconds);
            float slack = chain ? 0f : controller.GetAbilityDangerAfter(point, arrival) - arrival;
            if (slack <= best) continue;
            best = slack;
            direction = option;
            landing = point;
            arrivalSeconds = arrival;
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
            nextAimTime = launchTime = 0f;
            return;
        }
        if (Time.time >= nextAimTime)
        {
            if (launchTime == 0f) launchTime = Time.time + GeyserChargeSeconds;
            nextAimTime = Time.time + 0.15f;
            if (!TryAim(com, reef, tile, Mathf.Max(0f, launchTime - Time.time), true, out aim, out _, out _)) aim = Vector2Int.up;
        }
        var input = PlayerInputManager.Instance;
        if (!input) return;
        var action = aim == Vector2Int.up ? PlayerAction.MoveUp : aim == Vector2Int.down ? PlayerAction.MoveDown :
            aim == Vector2Int.left ? PlayerAction.MoveLeft : PlayerAction.MoveRight;
        input.SetSyntheticHeld(movement.PlayerId, action, true);
    }
}
