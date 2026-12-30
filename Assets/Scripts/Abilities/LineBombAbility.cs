using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MovementController), typeof(BombController))]
public sealed class LineBombAbility : MonoBehaviour, IPlayerAbility
{
    public const string AbilityId = "LineBomb";
    [SerializeField] private bool enabledAbility;
    public string Id => AbilityId;
    public bool IsEnabled => enabledAbility;
    public int SuccessfulCastVersion { get; private set; }

    public void Enable()
    {
        enabledAbility = true;
    }

    public void Disable()
    {
        enabledAbility = false;
    }

    public bool CanUseOnExistingBomb(Vector2? origin = null)
    {
        if (!enabledAbility)
            return false;

        var movement = GetComponent<MovementController>();
        if (movement.isDead || movement.InputLocked || movement.IsEndingStage ||
            movement.IsRidingPlaying() || GamePauseController.IsPaused)
            return false;

        return HasLineSeed(movement, origin ?? GetLineOrigin(movement));
    }

    public static Vector2 GetLineOrigin(MovementController movement)
    {
        Vector2 origin = movement.Rigidbody != null ? movement.Rigidbody.position : (Vector2)movement.transform.position;
        origin.x = Mathf.Round(origin.x / movement.tileSize) * movement.tileSize;
        origin.y = Mathf.Round(origin.y / movement.tileSize) * movement.tileSize;
        return origin;
    }

    public static bool HasLineSeed(MovementController movement, Vector2 origin)
    {
        var hit = Physics2D.OverlapBox(origin, Vector2.one * (movement.tileSize * 0.6f),
            0f, LayerMask.GetMask("Bomb"));
        return hit != null && hit.TryGetComponent<Bomb>(out _) &&
               hit.GetComponent<BoilerCapturedBomb>() == null;
    }

    // Called by BombController before normal ActionA placement, never in a second Update.
    public bool TryUseOnExistingBomb(Vector2? origin = null)
    {
        if (!CanUseOnExistingBomb(origin))
            return false;

        var movement = GetComponent<MovementController>();
        var bomb = GetComponent<BombController>();
        Vector2 dir = movement.FacingDirection;
        if (dir == Vector2.zero) dir = Vector2.down;
        dir = Mathf.Abs(dir.x) >= Mathf.Abs(dir.y)
            ? (dir.x >= 0f ? Vector2.right : Vector2.left)
            : (dir.y >= 0f ? Vector2.up : Vector2.down);
        int placed = PlaceLine(movement, bomb, dir, trackOwnerBombTraversal: false, requestedOrigin: origin);
        if (placed > 0) SuccessfulCastVersion++;
        if (placed > 0 && bomb.playerAudioSource != null && bomb.placeBombSfx != null)
        {
            if (Assets.Scripts.Netcode.NetSync.IsServer && TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx) && fx.isServer && fx.netId != 0)
                fx.ServerLinePlacementSound(1);
            else GameAudioSettings.PlaySfx(bomb.playerAudioSource, bomb.placeBombSfx);
        }
        return true;
    }

    // Shared with PurpleLouie: placement retains the bomb controller's tile/variant rules.
    static readonly System.Collections.Generic.List<Collider2D> lineHits = new(8);

    public static bool IsLineBlocked(Vector2 position)
    {
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(LayerMask.GetMask("Stage", "Enemy"));
        Physics2D.OverlapBox(position, Vector2.one * 0.4f, 0f, filter, lineHits);
        foreach (var hit in lineHits)
        {
            if (hit.isTrigger && hit.TryGetComponent<WaterCycleCurrent>(out _))
                continue;
            return true;
        }
        return false;
    }

    public static int PlaceLine(
        MovementController movement,
        BombController bomb,
        Vector2 dir,
        bool trackOwnerBombTraversal = true,
        byte networkAction = 1, Vector2? requestedOrigin = null)
    {
        if (movement == null || bomb == null) return 0;
        int count = bomb.BombsRemaining;
        Vector2 origin = requestedOrigin ?? GetLineOrigin(movement);
        Vector2 pos = origin + dir * movement.tileSize;
        int placed = 0;
        // Everything one cast lays down goes off together, and so does the bomb of the same player it began on.
        var line = new System.Collections.Generic.List<Bomb>();
        foreach (var seed in Bomb.ActiveBombs)
            if (seed && !seed.HasExploded && seed.Owner == bomb && Vector2.Distance(seed.GetLogicalPosition(), origin) < movement.tileSize * 0.5f) line.Add(seed);

        for (int i = 0; i < count; i++)
        {
            if (IsLineBlocked(pos) ||
                !bomb.TryPlaceBombAtIgnoringInputLock(
                    pos,
                    out var spawned,
                    consumeBomb: true,
                    playSfx: false,
                    trackOwnerBombTraversal: trackOwnerBombTraversal))
            {
                break;
            }
            if (Assets.Scripts.Netcode.NetSync.IsServer && movement.TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx) && fx.isServer && fx.netId != 0)
                fx.ServerConfirmPlacement(spawned, networkAction);
            if (spawned && spawned.TryGetComponent<Bomb>(out var laid) && !laid.HasExploded) line.Add(laid);
            placed++;
            pos += dir * movement.tileSize;
            if (bomb.BombsRemaining <= 0) break;
        }
        if (placed > 0) Bomb.JoinLine(line);
        if (placed > 0)
            GameplayPerformanceCapture.RecordPlacement(bomb.PlayerId, origin + dir * movement.tileSize,
                networkAction == 2 ? "PurpleLouie" : "LineBomb", placed);
        return placed;
    }
}
