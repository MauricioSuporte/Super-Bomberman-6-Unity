using System.Collections;
using UnityEngine;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(MovementController))]
[RequireComponent(typeof(AudioSource))]
public sealed class PlayerPushedOutOfInvalidTile : MonoBehaviour
{
    [Header("Bounce Sprites")]
    [SerializeField] private AnimatedSpriteRenderer bouncingUp;
    [SerializeField] private AnimatedSpriteRenderer bouncingDown;
    [SerializeField] private AnimatedSpriteRenderer bouncingLeft;

    [Header("Hole Detection")]
    [SerializeField] private LayerMask holeLayerMask;
    [SerializeField] private string holeTag = "Hole";

    [Header("Resolve When Stuck")]
    [SerializeField, Min(0.1f)] private float resolveTilesPerSecond = 12f;
    [SerializeField, Min(0f)] private float bounceArcHeightTiles = 0.35f;
    [SerializeField, Min(1)] private int maxResolveSteps = 80;
    [SerializeField] private bool disablePlayerColliderWhileResolving = true;
    [SerializeField] private bool snapToGridBeforeResolve = true;
    [SerializeField] private bool lockInputWhileResolving = true;

    [Header("Bounce SFX")]
    [SerializeField] private AudioClip bounceSfx;
    [SerializeField, Range(0f, 1f)] private float bounceSfxVolume = 1f;

    [Header("Stage Wrap")]
    [SerializeField] private Tilemap stageBoundsTilemap;

    private Rigidbody2D _rb;
    private Collider2D _col;
    private MovementController _move;
    private AbilitySystem _abilitySystem;
    private AudioSource _audio;
    private float _audioBaseVolume = 1f;
    private MountVisualController _mountVisual;
    private BattleSuddenDeathController _suddenDeathController;

    private Coroutine _resolveRoutine;
    private double nextSnapDiagnostic;
    private SpriteRenderer _bouncingLeftSpriteRenderer;
    private bool _bouncingLeftOriginalFlipX;
    private bool _usingMountBounceVisual;
    private bool _usingPusherBounceVisual;
    private bool _stageBoundsReady;
    private BoundsInt _stageCellBounds;
    private BoundsInt _resolveRoomCellBounds;
    private bool _resolveRoomCellBoundsReady;

    private static readonly WaitForFixedUpdate _waitFixed = new();

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _col = GetComponent<Collider2D>();
        _move = GetComponent<MovementController>();
        _abilitySystem = GetComponent<AbilitySystem>();
        _audio = GetComponent<AudioSource>();
        if (_audio != null)
            _audioBaseVolume = _audio.volume;
        _mountVisual = GetComponentInChildren<MountVisualController>(true);

        if (holeLayerMask.value == 0)
            holeLayerMask = LayerMask.GetMask("Stage");

        if (bouncingLeft != null)
        {
            _bouncingLeftSpriteRenderer = bouncingLeft.GetComponent<SpriteRenderer>();
            if (_bouncingLeftSpriteRenderer != null)
                _bouncingLeftOriginalFlipX = _bouncingLeftSpriteRenderer.flipX;
        }

        ClearActiveBounceVisual(Vector2.zero);
    }

    private void Start()
    {
        if (_move && MazeJumpAbility.InArena && Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            gameObject.AddComponent<MazeJumpAbility>();
    }

    internal bool MazeJumpActive { get; private set; }
    // Nothing hits whoever is in the air, so every landing leaves them on the floor for about as long as a fire burns.
    internal const float MazeJumpRestSeconds = 0.5f;
    float mazeJumpRestUntil;
    internal bool MazeJumpResting => Time.time < mazeJumpRestUntil;

    internal bool TryMazeJump(Vector2 direction, bool crossObstacleOnly)
    {
        if (_resolveRoutine != null || MazeJumpResting || !isActiveAndEnabled || !_col.enabled ||
            !Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || !MazeJumpAbility.InArena ||
            _move.isDead || _move.InputLocked || _move.IsEndingStage || GamePauseController.IsPaused)
            return false;

        direction = NormalizeCardinal(direction);
        if (direction == Vector2.zero) return false;
        float size = _move.tileSize;
        Vector2 start = SnapToGrid(_rb.position, size);
        if (!crossObstacleOnly)
        {
            // Bombs, blocks, walls and the frame only make the hop bounce again.
            // Coming down on a block of the sudden death is fatal, so the jump is a risk of the player.
            _resolveRoutine = StartCoroutine(MazeJump(start, direction, size, true));
            return true;
        }
        for (int i = 1; i <= 12; i++)
        {
            Vector2 point = start + direction * (i * size);
            if (!MazeJumpAbility.InBounds(point) || IsActiveSuddenDeathIndestructibleAt(point))
                return false;
            if (IsBlockedAtPosition(point, direction, landing: true)) continue;
            if (i == 1) return false;
            _resolveRoutine = StartCoroutine(MazeJump(start, direction, size, false));
            return true;
        }
        return false;
    }

    private IEnumerator MazeJump(Vector2 origin, Vector2 direction, float size, bool leaveArena)
    {
        MazeJumpActive = true;
        _move.SetInputLocked(true, true);
        _move.ForceFacingDirection(direction);
        _col.enabled = false;
        _move.SetAllSpritesVisible(false);
        Vector2 cell = origin;
        // Recheck every landing. A bomb or sudden death can close the route mid-flight.
        bool landed = false;
        for (int step = 0; step < 48 && !_move.isDead; step++)
        {
            Vector2 next = cell + direction * size;
            if (leaveArena && !MazeJumpAbility.InFrame(next))
            {
                cell = MazeJumpAbility.OppositeFrame(cell, direction);
                TeleportWrappedBounce(cell, direction);
                continue;
            }
            if (!leaveArena && !MazeJumpAbility.InBounds(next))
            {
                direction = -direction;
                continue;
            }

            PlayBounceSfx();
            yield return MoveOneTile(cell, next, step == 0 ? 0.34f : 0.17f, direction, size, step == 0 ? 2f : 1f);
            cell = next;
            landed = MazeJumpAbility.InBounds(cell) && !IsBlockedAtPosition(cell, direction, landing: true);
            if (landed || IsActiveSuddenDeathIndestructibleAt(cell)) break;
        }

        // Crushed on a sudden death block, or bouncing for too long with nowhere to land.
        ResetResolveState();
        mazeJumpRestUntil = Time.time + MazeJumpRestSeconds;
        if (_move.isDead) yield break;
        _move.ForceFacingDirection(direction);
        if (!landed) _move.Kill();
    }

    // Whoever gets off a mount in the air is still being carried, and the carrier settles the landing.
    public void NotifyDismounted(Vector2 direction)
    {
        if (_col.enabled) NotifyExternalPushed(direction);
    }

    // Springs and geysers: whoever comes down bounces on bombs too, dies on a sudden death block
    // and does not bounce forever.
    public void NotifyLanded(Vector2 direction) => NotifyExternalPushed(direction, true);

    public void NotifyExternalPushed(Vector2 pushDir) => NotifyExternalPushed(pushDir, false);

    private void NotifyExternalPushed(Vector2 pushDir, bool landing)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        pushDir = NormalizeCardinal(pushDir);
        if (pushDir == Vector2.zero)
            return;

        if (_resolveRoutine != null)
        {
            StopCoroutine(_resolveRoutine);
            ResetResolveState();
        }

        _resolveRoomCellBoundsReady = false;
        _resolveRoutine = StartCoroutine(ResolveIfStuckRoutine(pushDir, landing));
    }

    private void OnDisable()
    {
        ResetResolveState();
    }

    private void ResetResolveState()
    {
        MazeJumpActive = false;
        _resolveRoomCellBoundsReady = false;
        _resolveRoutine = null;
        EmitNetworkBounce(transform.position, transform.position, 0, 0, false);
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;

        ClearActiveBounceVisual(Vector2.zero);

        if (_col != null)
            _col.enabled = true;

        if (_move != null && !_move.isDead)
        {
            _move.EnableExclusiveFromState();
            _move.SetInputLocked(false, true);
        }
    }

    private IEnumerator ResolveIfStuckRoutine(Vector2 pushDir, bool landing)
    {
        try
        {
        yield return null;

        if (_move.isDead)
        {
            _resolveRoutine = null;
            yield break;
        }

        float tileSize = Mathf.Max(0.0001f, _move.tileSize);
        Vector2 pos = _rb.position;

        if (snapToGridBeforeResolve)
            pos = SnapToGrid(pos, tileSize);

        if (GameplayLatencyDiagnostics.Enabled && (pos - _rb.position).sqrMagnitude > 0.000001f &&
            Time.realtimeSinceStartupAsDouble >= nextSnapDiagnostic)
        {
            nextSnapDiagnostic = Time.realtimeSinceStartupAsDouble + 0.1;
            var entry = GameplayLatencyDiagnostics.For("pusher_resolve_grid_snap", _move,
                detail: "native_grid_snap_before_hole_and_blocked_checks");
            entry.position = _rb.position; entry.delta = pos - _rb.position;
            GameplayLatencyDiagnostics.Write(entry);
        }
        _rb.position = pos;
        transform.position = pos;

        if (IsOnHole(pos))
        {
            _move.KillByHoleFromPusher();
            _resolveRoutine = null;
            yield break;
        }

        if (IsActiveSuddenDeathIndestructibleAt(pos))
        {
            _resolveRoutine = null;
            if (landing) _move.Kill();
            yield break;
        }

        if (!IsBlockedAtPosition(pos, pushDir, landing))
        {
            _resolveRoutine = null;
            yield break;
        }

        EnsureStageBounds();
        var game = GameManager.Instance;
        _resolveRoomCellBoundsReady = TryReadRecoveryRoomBounds(stageBoundsTilemap,
            game != null ? game.groundTilemap : stageBoundsTilemap,
            game != null ? game.indestructibleTilemap : null,
            StageAssets.World3RoomProgressionController.FindRoomBoundsContaining(_rb.position),
            out _resolveRoomCellBounds);

        if (lockInputWhileResolving)
            _move.SetInputLocked(true, true);

        _move.ForceFacingDirection(pushDir);

        if (disablePlayerColliderWhileResolving)
            _col.enabled = false;

        _move.SetAllSpritesVisible(false);

        float speedTilesPerSec = Mathf.Max(0.1f, resolveTilesPerSecond);
        float travelTime = 1f / speedTilesPerSec;

        Vector2 cur = pos;
        bool fatal = landing;

        for (int step = 0; step < maxResolveSteps; step++)
        {
            if (IsOnHole(cur))
            {
                ClearActiveBounceVisual(Vector2.zero);
                _col.enabled = true;
                _move.KillByHoleFromPusher();
                _resolveRoutine = null;
                yield break;
            }

            if (IsActiveSuddenDeathIndestructibleAt(cur))
            {
                break;
            }

            if (!IsBlockedAtPosition(cur, pushDir, landing))
            {
                fatal = false;
                break;
            }

            PlayBounceSfx();

            if (!TryStepWithWrap(cur, pushDir, tileSize, out Vector2 next, out bool didWrap))
            {
                fatal = false;
                break;
            }

            if (didWrap)
            {
                TeleportWrappedBounce(next, pushDir);
                cur = next;
                continue;
            }

            if (IsOnHole(next))
            {
                yield return MoveOneTile(cur, next, travelTime, pushDir, tileSize);
                ClearActiveBounceVisual(pushDir);
                _col.enabled = true;
                _move.KillByHoleFromPusher();
                _resolveRoutine = null;
                yield break;
            }

            yield return MoveOneTile(cur, next, travelTime, pushDir, tileSize);
            cur = next;
        }

        cur = SnapToGrid(cur, tileSize);
        _rb.position = cur;
        transform.position = cur;

        ClearActiveBounceVisual(pushDir);
        _col.enabled = true;
        _move.EnableExclusiveFromState();

        if (lockInputWhileResolving && !_move.isDead)
            _move.SetInputLocked(false, true);

        _resolveRoutine = null;
        if (fatal && !_move.isDead) _move.Kill();
        }
        finally { EmitNetworkBounce(transform.position, transform.position, 0, 0, false); }
    }

    private IEnumerator MoveOneTile(Vector2 start, Vector2 end, float travelTime, Vector2 direction, float tileSize, float heightScale = 1f)
    {
        float t = 0f;
        float arcHeight = heightScale * Mathf.Max(0f, bounceArcHeightTiles) * Mathf.Max(0.0001f, tileSize);
        SetActiveBounceVisual(direction);
        EmitNetworkBounce(start, end, travelTime, arcHeight, true);

        while (t < travelTime)
        {
            t += Time.fixedDeltaTime;
            float a = Mathf.Clamp01(t / travelTime);

            Vector2 p = Vector2.Lerp(start, end, a);
            p.y += 4f * arcHeight * a * (1f - a);

            _rb.MovePosition(p);
            transform.position = p;

            yield return _waitFixed;
        }

        _rb.position = end;
        transform.position = end;
    }

    private void TeleportWrappedBounce(Vector2 position, Vector2 direction)
    {
        EmitNetworkBounce(position, position, 0, 0, true);
        SetActiveBounceVisual(direction);
        _rb.position = position;
        transform.position = position;
    }

    private void EmitNetworkBounce(Vector2 start, Vector2 end, float duration, float height, bool moving)
    {
        if (Assets.Scripts.Netcode.NetSync.IsServer && TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx) && fx.isServer)
            fx.ServerPlayerBounce(start, end, duration, height, moving);
    }

    public void PresentNetworkBounce(Vector2 direction, bool active)
    {
        if (Assets.Scripts.Netcode.NetSync.Mode != Assets.Scripts.Netcode.NetSync.NetMode.Client) return;
        if (active) SetActiveBounceVisual(direction); else ClearActiveBounceVisual(direction);
    }

    private void SetActiveBounceVisual(Vector2 direction)
    {
        if (TryUseMountedBounceVisual(direction))
            return;

        SetMountBounceRenderer(false, direction);

        if (_move != null && _move.ShowPusherBounceVisual(direction))
        {
            SetBounceRenderer(null, Vector2.zero);
            _usingPusherBounceVisual = true;
            return;
        }

        ClearPusherBounceVisual();
        SetBounceRenderer(PickBounceRenderer(direction), direction);
    }

    private void ClearActiveBounceVisual(Vector2 direction)
    {
        SetBounceRenderer(null, Vector2.zero);
        ClearPusherBounceVisual();
        SetMountBounceRenderer(false, direction);
    }

    private void ClearPusherBounceVisual()
    {
        if (!_usingPusherBounceVisual || _move == null)
        {
            _usingPusherBounceVisual = false;
            return;
        }

        _move.ClearPusherBounceVisual();
        _usingPusherBounceVisual = false;
    }

    private bool TryUseMountedBounceVisual(Vector2 direction)
    {
        if (_move == null || !_move.ShowsMountedBody)
            return false;

        MountVisualController mountVisual = GetMountVisual();
        if (mountVisual == null)
            return false;

        SetBounceRenderer(null, Vector2.zero);

        if (mountVisual.HasJumpDescendVisuals())
            SetMountBounceRenderer(true, direction);
        else
            SetMountBounceRenderer(false, direction);

        _move.ApplyMountedBounceVisual(direction, mountVisual.useHeadOnlyPlayerVisual);
        return true;
    }

    private MountVisualController GetMountVisual()
    {
        if (_mountVisual != null && _mountVisual.isActiveAndEnabled)
            return _mountVisual;

        _mountVisual = GetComponentInChildren<MountVisualController>(true);
        return _mountVisual;
    }

    private void SetMountBounceRenderer(bool active, Vector2 direction)
    {
        MountVisualController mountVisual = GetMountVisual();
        if (mountVisual == null)
        {
            _usingMountBounceVisual = false;
            return;
        }

        if (active)
        {
            _usingMountBounceVisual = true;
            mountVisual.SetJumpVisual(true, direction, descending: true);
            return;
        }

        if (_usingMountBounceVisual)
        {
            mountVisual.SetJumpVisual(false, direction, descending: true);
            _move.ClearMountedBounceVisual();
        }

        _usingMountBounceVisual = false;
    }

    private string GetActiveBounceVisualName(Vector2 direction)
    {
        if (_usingMountBounceVisual)
            return "MountVisualController.JumpDescend";

        AnimatedSpriteRenderer renderer = PickBounceRenderer(direction);
        return renderer != null ? renderer.name : "null";
    }

    private AnimatedSpriteRenderer PickBounceRenderer(Vector2 dir)
    {
        dir = NormalizeCardinal(dir);

        if (dir == Vector2.up)
            return bouncingUp;

        if (dir == Vector2.down)
            return bouncingDown;

        return bouncingLeft;
    }

    private void SetBounceRenderer(AnimatedSpriteRenderer active, Vector2 dir)
    {
        SetAnimEnabled(bouncingUp, active == bouncingUp);
        SetAnimEnabled(bouncingDown, active == bouncingDown);
        SetAnimEnabled(bouncingLeft, active == bouncingLeft);

        if (_bouncingLeftSpriteRenderer != null)
            _bouncingLeftSpriteRenderer.flipX = dir == Vector2.right
                ? !_bouncingLeftOriginalFlipX
                : _bouncingLeftOriginalFlipX;

        if (active != null)
        {
            active.idle = false;
            active.loop = true;
            active.RestartAnimation();
            active.RefreshFrame();
        }
    }

    private static void SetAnimEnabled(AnimatedSpriteRenderer renderer, bool enabled)
    {
        if (renderer == null)
            return;

        renderer.enabled = enabled;

        if (renderer.TryGetComponent<SpriteRenderer>(out var sr))
            sr.enabled = enabled;
    }

    public bool CanProjectNetworkPushCell(Vector2 worldPosition, Vector2 pushDirection)
    {
        // Read-only authority approval; never starts recovery, grants protection or
        // lets a client run the native resolver to obtain prediction geometry.
        return Assets.Scripts.Netcode.NetSync.IsServer && _move != null && !_move.isDead &&
            !IsOnHole(worldPosition) && !IsActiveSuddenDeathIndestructibleAt(worldPosition) &&
            !IsBlockedAtPosition(worldPosition, pushDirection);
    }

    private bool IsOnHole(Vector2 worldPos)
    {
        Collider2D hit = Physics2D.OverlapBox(worldPos, Vector2.one * 0.45f, 0f, holeLayerMask);
        if (hit == null)
            return false;

        return hit.CompareTag(holeTag);
    }

    // A bomb stops whoever lands on it, even one that still lets its owner walk out.
    private static bool HasBombAt(Vector2 position, float tileSize)
    {
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (!bomb || bomb.HasExploded || bomb.IsBeingHeldByPowerGlove || bomb.IsBeingPunched) continue;
            Vector2 offset = bomb.GetLogicalPosition() - position;
            if (Mathf.Abs(offset.x) < tileSize * 0.5f && Mathf.Abs(offset.y) < tileSize * 0.5f) return true;
        }
        return false;
    }

    private bool IsBlockedAtPosition(Vector2 targetPosition, Vector2 dirForSize, bool landing = false)
    {
        float tileSize = Mathf.Max(0.0001f, _move.tileSize);
        if (landing && HasBombAt(targetPosition, tileSize)) return true;

        Vector2 size =
            Mathf.Abs(dirForSize.x) > 0f
                ? new Vector2(tileSize * 0.6f, tileSize * 0.2f)
                : new Vector2(tileSize * 0.2f, tileSize * 0.6f);

        LayerMask blockMask = _move.obstacleMask | LayerMask.GetMask("Bomb");
        Collider2D[] hits = Physics2D.OverlapBoxAll(targetPosition, size, 0f, blockMask);
        if (hits == null || hits.Length == 0)
            return false;

        bool canPassDestructibles =
            _abilitySystem != null &&
            _abilitySystem.IsEnabled(DestructiblePassAbility.AbilityId);

        bool canPassBombs =
            _abilitySystem != null &&
            _abilitySystem.IsEnabled(BombPassAbility.AbilityId);

        foreach (var hit in hits)
        {
            if (hit == null) continue;
            if (hit.gameObject == gameObject) continue;

            if (IsBombCollider(hit, out Bomb bomb))
            {
                if (bomb != null && bomb.HasExploded)
                    continue;

                if (bomb != null && !bomb.IsSolid)
                    continue;

                if (canPassBombs)
                    continue;

                return true;
            }

            if (hit.isTrigger) continue;

            if (canPassDestructibles && hit.CompareTag("Destructibles"))
                continue;

            return true;
        }

        return false;
    }

    private bool IsActiveSuddenDeathIndestructibleAt(Vector2 worldPosition)
    {
        BattleSuddenDeathController controller = GetSuddenDeathController();
        return controller != null && controller.IsActiveSuddenDeathWorldPosition(worldPosition);
    }

    private BattleSuddenDeathController GetSuddenDeathController()
    {
        if (_suddenDeathController != null && _suddenDeathController.isActiveAndEnabled)
            return _suddenDeathController;

        _suddenDeathController = FindAnyObjectByType<BattleSuddenDeathController>();
        return _suddenDeathController;
    }

    private void EnsureStageBounds()
    {
        if (_stageBoundsReady && stageBoundsTilemap != null)
            return;

        _stageBoundsReady = false;

        if (stageBoundsTilemap != null)
        {
            stageBoundsTilemap.CompressBounds();
            _stageCellBounds = stageBoundsTilemap.cellBounds;
            _stageBoundsReady = true;
            return;
        }

        var tilemaps = FindObjectsByType<Tilemap>();
        Tilemap ground = null;
        Tilemap indestructible = null;

        for (int i = 0; i < tilemaps.Length; i++)
        {
            Tilemap tm = tilemaps[i];
            if (tm == null)
                continue;

            string n = tm.name.ToLowerInvariant();
            if (ground == null && n.Contains("ground"))
                ground = tm;

            if (indestructible == null && n.Contains("indestruct"))
                indestructible = tm;
        }

        if (ground != null)
            ground.CompressBounds();

        if (indestructible != null)
            indestructible.CompressBounds();

        if (ground != null && indestructible != null)
        {
            BoundsInt a = ground.cellBounds;
            BoundsInt b = indestructible.cellBounds;

            int xMin = Mathf.Min(a.xMin, b.xMin);
            int xMax = Mathf.Max(a.xMax, b.xMax);
            int yMin = Mathf.Min(a.yMin, b.yMin);
            int yMax = Mathf.Max(a.yMax, b.yMax);

            _stageCellBounds = new BoundsInt(xMin, yMin, 0, xMax - xMin, yMax - yMin, 1);
            stageBoundsTilemap = ground;
            _stageBoundsReady = true;
            return;
        }

        Tilemap fallback = ground != null ? ground : indestructible;
        if (fallback == null)
            return;

        _stageCellBounds = fallback.cellBounds;
        stageBoundsTilemap = fallback;
        _stageBoundsReady = true;
    }

    private static bool TryReadRecoveryRoomBounds(Tilemap reference, Tilemap ground, Tilemap solid, Collider2D room, out BoundsInt result)
    {
        result = default;
        if (reference == null || room == null) return false;
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        // Presence/camera colliders include a margin around the board. Restrict
        // recovery to the painted terrain inside this room, including its walls;
        // otherwise a bounce can stop in the empty gap between World 3 rooms.
        foreach (var map in new[] { ground, solid })
        {
            if (map == null) continue;
            foreach (var cell in map.cellBounds.allPositionsWithin)
            {
                if (!map.HasTile(cell)) continue;
                Vector3 center = map.GetCellCenterWorld(cell);
                if (!room.OverlapPoint(center)) continue;
                Vector3Int local = reference.WorldToCell(center);
                minX = Mathf.Min(minX, local.x); maxX = Mathf.Max(maxX, local.x);
                minY = Mathf.Min(minY, local.y); maxY = Mathf.Max(maxY, local.y);
            }
        }
        if (minX > maxX || minY > maxY) return false;
        result = new BoundsInt(minX, minY, 0, maxX - minX + 1, maxY - minY + 1, 1);
        return true;
    }

    private bool TryStepWithWrap(Vector2 from, Vector2 direction, float tileSize, out Vector2 next, out bool didWrap)
    {
        EnsureStageBounds();

        direction = NormalizeCardinal(direction);
        if (direction == Vector2.zero)
        {
            next = from;
            didWrap = false;
            return false;
        }

        Vector2 raw = from + direction * tileSize;
        didWrap = false;

        if (!_stageBoundsReady)
        {
            next = raw;
            return true;
        }

        Vector3Int cell = stageBoundsTilemap != null
            ? stageBoundsTilemap.WorldToCell(raw)
            : new Vector3Int(Mathf.RoundToInt(raw.x / tileSize), Mathf.RoundToInt(raw.y / tileSize), 0);

        int minX = _stageCellBounds.xMin;
        int maxX = _stageCellBounds.xMax - 1;
        int minY = _stageCellBounds.yMin;
        int maxY = _stageCellBounds.yMax - 1;

        if (_resolveRoomCellBoundsReady)
        {
            minX = Mathf.Max(minX, _resolveRoomCellBounds.xMin);
            maxX = Mathf.Min(maxX, _resolveRoomCellBounds.xMax - 1);
            minY = Mathf.Max(minY, _resolveRoomCellBounds.yMin);
            maxY = Mathf.Min(maxY, _resolveRoomCellBounds.yMax - 1);
        }

        if (cell.x < minX)
        {
            cell.x = maxX;
            didWrap = true;
        }
        else if (cell.x > maxX)
        {
            cell.x = minX;
            didWrap = true;
        }

        if (cell.y < minY)
        {
            cell.y = maxY;
            didWrap = true;
        }
        else if (cell.y > maxY)
        {
            cell.y = minY;
            didWrap = true;
        }

        if (!didWrap)
        {
            next = raw;
            return true;
        }

        if (stageBoundsTilemap != null)
        {
            Vector3 center = stageBoundsTilemap.GetCellCenterWorld(cell);
            center.z = transform.position.z;
            next = (Vector2)center;
        }
        else
        {
            next = new Vector2(cell.x * tileSize, cell.y * tileSize);
        }

        return true;
    }

    private static bool IsBombCollider(Collider2D hit, out Bomb bomb)
    {
        bomb = null;

        if (hit == null)
            return false;

        if (hit.gameObject.layer == LayerMask.NameToLayer("Bomb"))
        {
            bomb =
                hit.GetComponent<Bomb>() ??
                hit.GetComponentInParent<Bomb>() ??
                hit.GetComponentInChildren<Bomb>();

            return true;
        }

        bomb =
            hit.GetComponent<Bomb>() ??
            hit.GetComponentInParent<Bomb>() ??
            hit.GetComponentInChildren<Bomb>();

        return bomb != null;
    }

    private static Vector2 NormalizeCardinal(Vector2 dir)
    {
        if (dir.sqrMagnitude <= 0.01f)
            return Vector2.zero;

        if (Mathf.Abs(dir.x) > Mathf.Abs(dir.y))
            return new Vector2(Mathf.Sign(dir.x), 0f);

        return new Vector2(0f, Mathf.Sign(dir.y));
    }

    private static Vector2 SnapToGrid(Vector2 worldPos, float tileSize)
    {
        worldPos.x = Mathf.Round(worldPos.x / tileSize) * tileSize;
        worldPos.y = Mathf.Round(worldPos.y / tileSize) * tileSize;
        return worldPos;
    }

    private void PlayBounceSfx()
    {
        if (_audio == null || bounceSfx == null)
            return;

        // Bomb placement and voice lines share this AudioSource. PlaySfxClip
        // permanently changes its volume, which made all later player SFX quiet.
        _audio.volume = _audioBaseVolume;
        GameAudioSettings.PlaySfx(_audio, bounceSfx, bounceSfxVolume);
    }
}
