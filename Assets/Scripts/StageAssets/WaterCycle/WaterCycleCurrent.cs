using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Assets.Scripts.Netcode;

/// <summary>
/// A directional current inside a rotating water cycle. Only players are
/// carried by the current; bombs and enemies pass through unchanged.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public sealed class WaterCycleCurrent : MonoBehaviour
{
    public enum CurrentDirection { Up, Down, Left, Right }

    [Header("Current")]
    [SerializeField] private CurrentDirection direction = CurrentDirection.Right;
    [SerializeField, Min(0.1f)] private float tileSize = 1f;
    [SerializeField, Min(1)] private int againstCurrentDistanceTiles = 3;
    [SerializeField, Min(0.1f)] private float initialPushSpeed = 12f;
    [SerializeField, Min(0.1f)] private float brakeDeceleration = 14f;
    [SerializeField, Min(0.1f)] private float withCurrentBrakeDeceleration = 36f;

    [Header("SFX")]
    [SerializeField] private AudioClip pushSfx;
    [SerializeField, Range(0f, 1f)] private float pushSfxVolume = 1f;

    float nextSfxTime;
    readonly HashSet<MovementController> pushedPlayers = new();
    readonly Dictionary<MovementController, PushState> activePushes = new();
    sealed class PushState
    {
        public bool inputLocked, externalMotion, hazardDamage;
        public NetworkPlayerInput.AuthorityMotionScope presentation;
    }

    public struct NetworkBarrier
    {
        public Vector2 safePosition, direction;
        public float tileSize;
        public bool active;
    }

    public static NetworkBarrier CaptureNetworkBarrier(MovementController player) =>
        player != null && obstacleBarriers.TryGetValue(player, out var barrier) && ObstacleRemains(barrier)
            ? new NetworkBarrier { active = true, safePosition = barrier.safePosition, direction = barrier.direction, tileSize = barrier.tileSize } : default;

    // A block that breaks later opens the lane again.
    static bool ObstacleRemains(ObstacleBarrier barrier)
    {
        var game = GameManager.Instance;
        if (!game || !game.destructibleTilemap || !game.indestructibleTilemap) return true;
        var cell = game.indestructibleTilemap.WorldToCell(barrier.safePosition + barrier.direction * barrier.tileSize);
        return game.indestructibleTilemap.HasTile(cell) || game.destructibleTilemap.HasTile(cell);
    }

    public static bool BlocksNetworkBarrier(ref NetworkBarrier barrier, Vector2 targetPosition)
    {
        if (!barrier.active) return false;
        Vector2 offset = targetPosition - barrier.safePosition;
        float forwardDistance = Vector2.Dot(offset, barrier.direction);
        if (forwardDistance < -barrier.tileSize * 0.25f) { barrier.active = false; return false; }
        if (forwardDistance <= 0.0001f) return false;
        return (offset - barrier.direction * forwardDistance).magnitude <= barrier.tileSize * 0.45f;
    }

    void OnDisable()
    {
        StopAllCoroutines();
        foreach (var player in new List<MovementController>(activePushes.Keys)) FinishPush(player);
        pushedPlayers.Clear();
    }

    void FinishPush(MovementController player)
    {
        if (!activePushes.Remove(player, out var state)) return;
        if (player != null)
        {
            player.SetExternalMovementOverride(state.externalMotion);
            player.SetExternalMovementAllowsHazardDamage(state.hazardDamage);
            if (!player.isDead && !player.IsEndingStage)
            {
                player.SetInputLocked(state.inputLocked, forceIdle: false);
                player.ApplyDirectionFromVector(Vector2.zero);
            }
        }
        state.presentation.Dispose();
    }
    static readonly Dictionary<MovementController, ObstacleBarrier> obstacleBarriers = new();
    Tilemap destructibleTilemap;
    Tilemap indestructibleTilemap;

    readonly struct ObstacleBarrier
    {
        public readonly Vector2 safePosition;
        public readonly Vector2 direction;
        public readonly float tileSize;

        public ObstacleBarrier(Vector2 safePosition, Vector2 direction, float tileSize)
        {
            this.safePosition = safePosition;
            this.direction = direction;
            this.tileSize = tileSize;
        }
    }

    void Awake()
    {
        GetComponent<BoxCollider2D>().isTrigger = true;
        ResolveReferences();
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (NetSync.Mode == NetSync.NetMode.Client || other == null)
            return;

        MovementController player = other.GetComponentInParent<MovementController>();
        if (player == null || player.isDead || player.IsEndingStage || player.ExternalMovementOverride)
            return;

        if (!pushedPlayers.Add(player))
            return;

        StartCoroutine(PushPlayerRoutine(player, EnteredWithCurrent(player)));
    }

    void OnTriggerExit2D(Collider2D other)
    {
        MovementController player = other != null ? other.GetComponentInParent<MovementController>() : null;
        if (player != null)
            pushedPlayers.Remove(player);
    }

    IEnumerator PushPlayerRoutine(MovementController player, bool enteredWithCurrent)
    {
        if (NetSync.Mode == NetSync.NetMode.Client || player == null || player.Rigidbody == null) yield break;
        float size = GetTileSize(player.tileSize);
        // Keep the player's actual tile-relative position. Rounding to the
        // global tile grid can move an entering player across a cell boundary
        // before the first obstacle probe, skipping the safe tile between the
        // cycle and a destructible block.
        Vector2 current = QuantizeToPixelGrid(GetPlayerPosition(player));
        Vector2 currentDirection = ToVector(direction);
        float remainingDistance = enteredWithCurrent
            ? float.PositiveInfinity
            : Mathf.Max(1, againstCurrentDistanceTiles) * size;
        float speed = initialPushSpeed;

        if (IsBlockedAhead(current, currentDirection, size, player.gameObject, out _, out _))
            yield break;

        // Release the dash lock before saving the state to restore after the current.
        CancelActiveMountMovementAbilities(player);
        activePushes[player] = new PushState { inputLocked = player.InputLocked,
            externalMotion = player.ExternalMovementOverride, hazardDamage = player.ExternalMovementAllowsHazardDamage,
            presentation = NetworkPlayerInput.PresentAuthorityMotion(player) };
        try
        {
            player.SetInputLocked(true, forceIdle: true, idleFacing: currentDirection);
            player.SetExternalMovementOverride(true);
            player.SetExternalMovementAllowsHazardDamage(true);
            player.ApplyDirectionFromVector(currentDirection);
            PlayPushSfx(player.GetComponent<AudioSource>() ?? player.GetComponentInChildren<AudioSource>(true));

            while (player != null && !player.isDead && !player.IsEndingStage)
            {
                if (GamePauseController.IsPaused) { yield return new WaitForFixedUpdate(); continue; }
                if (IsOpposingDirectionHeld(player.PlayerId, currentDirection))
                {
                    float deceleration = enteredWithCurrent
                        ? withCurrentBrakeDeceleration
                        : brakeDeceleration;
                    speed = Mathf.MoveTowards(speed, 0f, deceleration * Time.fixedDeltaTime);
                }

                if (speed <= 0.001f)
                    break;

                float step = Mathf.Min(speed * Time.fixedDeltaTime, remainingDistance);
                Vector2 next = QuantizeToPixelGrid(current + currentDirection * step);

                if (TryGetPassableBombStopPosition(current, next, currentDirection, size, player.gameObject, out Vector2 bombStopPosition))
                {
                    MovePlayer(player, bombStopPosition);
                    current = bombStopPosition;
                    break;
                }

                if (IsBlockedAhead(
                        next,
                        currentDirection,
                        size,
                        player.gameObject,
                        out Vector2 safeTileCenter,
                        out bool hasSafeTileCenter))
                {
                    if (hasSafeTileCenter)
                    {
                        MovePlayer(player, safeTileCenter);
                        current = safeTileCenter;
                        RegisterObstacleBarrier(player, current, currentDirection, size);
                    }

                    break;
                }

                MovePlayer(player, next);
                current = next;

                if (!float.IsPositiveInfinity(remainingDistance))
                {
                    remainingDistance -= step;
                    if (remainingDistance <= 0.001f)
                        break;
                }

                yield return new WaitForFixedUpdate();
            }

        }
        finally { FinishPush(player); }
    }

    bool EnteredWithCurrent(MovementController player)
    {
        Vector2 currentDirection = ToVector(direction);
        if (player.Direction != Vector2.zero)
            return Vector2.Dot(player.Direction.normalized, currentDirection) > 0f;

        Vector2 fromCycleCenter = GetPlayerPosition(player) - (Vector2)transform.position;
        return Vector2.Dot(fromCycleCenter, currentDirection) < 0f;
    }

    bool IsBlockedAhead(
        Vector2 position,
        Vector2 currentDirection,
        float size,
        GameObject playerObject,
        out Vector2 safeTileCenter,
        out bool hasSafeTileCenter)
    {
        safeTileCenter = default;
        hasSafeTileCenter = false;

        ResolveReferences();
        Vector2 probe = position + currentDirection * (size * 0.5f);
        bool hasDestructible = HasTileAhead(
            destructibleTilemap,
            position,
            probe,
            out Vector3Int destructiblePositionCell,
            out _);
        bool hasIndestructible = HasTileAhead(
            indestructibleTilemap,
            position,
            probe,
            out Vector3Int indestructiblePositionCell,
            out _);

        if (hasDestructible || hasIndestructible)
        {
            Tilemap blockingTilemap = hasDestructible ? destructibleTilemap : indestructibleTilemap;
            Vector3Int safeCell = hasDestructible ? destructiblePositionCell : indestructiblePositionCell;
            if (blockingTilemap != null)
            {
                safeTileCenter = QuantizeToPixelGrid(blockingTilemap.GetCellCenterWorld(safeCell));
                hasSafeTileCenter = true;
            }

            return true;
        }

        Collider2D[] hits = Physics2D.OverlapBoxAll(probe, Vector2.one * (size * 0.55f), 0f, LayerMask.GetMask("Bomb"));
        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D hit = hits[i];
            if (hit == null || hit.isTrigger)
                continue;

            if (hit != null && hit.gameObject != playerObject && !hit.transform.IsChildOf(playerObject.transform))
                return true;
        }

        return false;
    }

    bool TryGetPassableBombStopPosition(
        Vector2 current,
        Vector2 next,
        Vector2 currentDirection,
        float size,
        GameObject playerObject,
        out Vector2 stopPosition)
    {
        stopPosition = default;
        float stepDistance = Vector2.Dot(next - current, currentDirection);
        if (stepDistance <= 0.0001f)
            return false;

        float nearestStopDistance = float.PositiveInfinity;
        Vector2 lateralDirection = new(-currentDirection.y, currentDirection.x);

        foreach (Bomb bomb in Bomb.ActiveBombs)
        {
            if (bomb == null || bomb.IsSolid || bomb.gameObject == playerObject || bomb.transform.IsChildOf(playerObject.transform))
                continue;

            Collider2D bombCollider = bomb.GetComponent<Collider2D>();
            if (bombCollider == null || !bombCollider.isTrigger)
                continue;

            Vector2 bombTile = SnapToGrid(bombCollider.bounds.center, size);
            Vector2 offset = bombTile - current;
            float forwardDistance = Vector2.Dot(offset, currentDirection);
            float lateralDistance = Mathf.Abs(Vector2.Dot(offset, lateralDirection));
            float safeStopDistance = forwardDistance - size;

            if (lateralDistance > size * 0.25f || safeStopDistance < -0.001f || safeStopDistance > stepDistance + 0.001f)
                continue;

            if (safeStopDistance < nearestStopDistance)
            {
                nearestStopDistance = safeStopDistance;
                stopPosition = QuantizeToPixelGrid(current + currentDirection * Mathf.Max(0f, safeStopDistance));
            }
        }

        return !float.IsPositiveInfinity(nearestStopDistance);
    }

    static bool HasTileAhead(
        Tilemap tilemap,
        Vector2 position,
        Vector2 probe,
        out Vector3Int positionCell,
        out Vector3Int probeCell)
    {
        positionCell = default;
        probeCell = default;

        if (tilemap == null)
            return false;

        positionCell = tilemap.WorldToCell(position);
        probeCell = tilemap.WorldToCell(probe);

        if (!tilemap.HasTile(probeCell))
            return false;

        // The player can enter a cycle directly after destroying a block.
        // With Unity's floor-based cell conversion, the half-tile probe can
        // still resolve to that tile. It is behind/under the player, not an
        // obstacle ahead, so it must not cancel the current.
        if (positionCell == probeCell)
            return false;

        return true;
    }

    static bool IsOpposingDirectionHeld(int playerId, Vector2 currentDirection)
    {
        PlayerInputManager input = PlayerInputManager.Instance;
        if (input == null)
            return false;

        if (currentDirection == Vector2.up) return input.Get(playerId, PlayerAction.MoveDown);
        if (currentDirection == Vector2.down) return input.Get(playerId, PlayerAction.MoveUp);
        if (currentDirection == Vector2.left) return input.Get(playerId, PlayerAction.MoveRight);
        return input.Get(playerId, PlayerAction.MoveLeft);
    }

    static void CancelActiveMountMovementAbilities(MovementController player)
    {
        if (player == null)
            return;

        if (player.TryGetComponent(out GreenLouieDashAbility greenDash) &&
            greenDash.DashActive)
        {
            greenDash.CancelDashForExternalInterruption();
        }

        if (player.TryGetComponent(out BlackLouieDashPushAbility blackDash) &&
            blackDash.DashActive)
        {
            blackDash.CancelDashForExternalInterruption();
        }
    }

    static void RegisterObstacleBarrier(MovementController player, Vector2 safePosition, Vector2 currentDirection, float size)
    {
        if (player == null)
            return;

        obstacleBarriers[player] = new ObstacleBarrier(safePosition, currentDirection, size);
    }

    /// <summary>
    /// Keeps a player from immediately walking through the blocked exit of a
    /// water cycle after control has been restored. Backtracking and lateral
    /// movement remain available; moving far enough back clears the barrier.
    /// </summary>
    public static bool BlocksPlayerForwardMovement(MovementController player, Vector2 targetPosition)
    {
        if (player == null) return false;
        if (player.UsesAcknowledgedWaterBarrier) return player.BlocksAcknowledgedWaterBarrier(targetPosition);
        var barrier = CaptureNetworkBarrier(player);
        bool blocked = BlocksNetworkBarrier(ref barrier, targetPosition);
        if (!barrier.active) obstacleBarriers.Remove(player);
        return blocked;
    }

    void ResolveReferences()
    {
        if (destructibleTilemap != null && indestructibleTilemap != null)
            return;

        GameManager manager = FrameObjectCache<GameManager>.Any();
        if (manager == null)
            return;

        destructibleTilemap = manager.destructibleTilemap;
        indestructibleTilemap = manager.indestructibleTilemap;
    }

    float GetTileSize(float candidate = 0f) => candidate > 0.0001f ? candidate : Mathf.Max(0.1f, tileSize);

    static Vector2 ToVector(CurrentDirection value) => value switch
    {
        CurrentDirection.Up => Vector2.up,
        CurrentDirection.Down => Vector2.down,
        CurrentDirection.Left => Vector2.left,
        _ => Vector2.right,
    };

    static Vector2 GetPlayerPosition(MovementController player)
        => player.Rigidbody != null ? player.Rigidbody.position : (Vector2)player.transform.position;

    static Vector2 SnapToGrid(Vector2 position, float size) => new(
        Mathf.Round(position.x / size) * size,
        Mathf.Round(position.y / size) * size);

    static Vector2 QuantizeToPixelGrid(Vector2 position) => new(
        Mathf.Round(position.x * 16f) / 16f,
        Mathf.Round(position.y * 16f) / 16f);

    static void MovePlayer(MovementController player, Vector2 position)
    {
        if (player.Rigidbody != null)
        {
            player.Rigidbody.linearVelocity = Vector2.zero;
            if (NetSync.IsServer && player.NetworkTickDriven) player.Rigidbody.position = position;
            else player.Rigidbody.MovePosition(position);
        }

        player.transform.position = position;
    }

    void PlayPushSfx(AudioSource source)
    {
        // Walking against a blocked current restarts the push every few frames.
        if (source == null || pushSfx == null || Time.time < nextSfxTime) return;
        nextSfxTime = Time.time + 0.4f;
        GameAudioSettings.PlaySfx(source, pushSfx, pushSfxVolume);
    }

}
