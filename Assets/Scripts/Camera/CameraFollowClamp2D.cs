using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;
#if UNITY_2022_2_OR_NEWER
using UnityEngine.U2D;
#endif

[DefaultExecutionOrder(1150)] // Follow the cart after its order-1100 presentation.
[RequireComponent(typeof(Camera))]
[RequireComponent(typeof(PixelPerfectCamera))]
public sealed class CameraFollowClamp2D : MonoBehaviour
{
    [Header("Targets")]
    [SerializeField] private bool followAllPlayers = true;

    [Header("Bounds")]
    [SerializeField] private Collider2D boundsCollider;

    [Header("Follow")]
    [SerializeField] private Vector2 followOffset;

    [Header("Speed (SB5 Internal)")]
    [SerializeField] private bool useTrackedPlayersSpeed = true;
    [SerializeField] private int speedInternal = PlayerPersistentStats.BaseSpeedNormal;
    public int SpeedInternal => speedInternal;

    [Header("Pixel Perfect Step (igual ao MovementController)")]
    [SerializeField, Min(1)] private int pixelsPerUnit = 16;
    [SerializeField] private bool useIntegerPixelSteps = true;

    [Header("Player Search")]
    [SerializeField] private float refreshPlayersEverySeconds = 0.1f;

    private Camera cam;

    private Transform followTarget;
    private readonly List<PlayerIdentity> cachedPlayers = new(8);
    private float refreshTimer;
    private BattleMode9MinecartController[] minecarts;
    private bool trackingMinecartRider;

    private Vector3 rawPos;
    private int cameraOperator, focusId;
    private readonly MovementController[] knownPlayers = new MovementController[5];
    private Vector3 freePosition;

    private float accPixelsX;
    private float accPixelsY;
    private Vector2 lastMoveDirCardinal = Vector2.zero;

    private float PixelWorldStep => (pixelsPerUnit > 0) ? (1f / pixelsPerUnit) : 0.0625f;

    internal static Bounds ReadFollowBounds(Collider2D area)
    {
        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || area is not BoxCollider2D box || box.enabled && box.gameObject.activeInHierarchy)
            return area.bounds;
        Vector2 half=box.size*.5f;
        Bounds bounds=new(box.transform.TransformPoint(box.offset-half),Vector3.zero);
        bounds.Encapsulate(box.transform.TransformPoint(box.offset+half));
        bounds.Encapsulate(box.transform.TransformPoint(box.offset+new Vector2(half.x,-half.y)));
        bounds.Encapsulate(box.transform.TransformPoint(box.offset+new Vector2(-half.x,half.y)));
        return bounds;
    }

#if SB6_PORTMASTER_FPS
    internal bool BenchmarkPan;

    internal Vector3 PanTarget()
    {
        if (!boundsCollider) return transform.position;
        var bounds = ReadFollowBounds(boundsCollider);
        var low = ClampToBounds(bounds.min, bounds);
        var high = ClampToBounds(bounds.max, bounds);
        var here = transform.position;
        var end = (Vector2.Distance(here, low) > Vector2.Distance(here, high)) ? low : high;
        end.z = here.z;
        return end;
    }
#endif

    void Awake()
    {
        cam = GetComponent<Camera>();

        followTarget = new GameObject("CameraTarget").transform;
        followTarget.hideFlags = HideFlags.HideInHierarchy;

        rawPos = transform.position;

        ApplySpeedInternal(speedInternal);
    }

    void OnDestroy()
    {
        if (followTarget != null)
            Destroy(followTarget.gameObject);
    }

    void FixedUpdate()
    {
        if (cam == null || !cam.orthographic || boundsCollider == null ||
            (!cam.enabled && StageAssets.World3RoomProgressionController.HasActiveRooms))
            return;

        refreshTimer -= Time.fixedDeltaTime;
        if (refreshTimer <= 0f)
        {
            RefreshPlayers();
            refreshTimer = Mathf.Max(0.05f, refreshPlayersEverySeconds);
        }

        if (cameraOperator != 0 || !TryUpdateFollowTargetPosition(out var targetPos))
            return;

        if (trackingMinecartRider)
            return;

        Vector3 desired = new Vector3(
            targetPos.x + followOffset.x,
            targetPos.y + followOffset.y,
            transform.position.z
        );

#if SB6_PORTMASTER_FPS
        if (BenchmarkPan) desired = PanTarget();
#endif
        desired = ClampToBounds(desired, ReadFollowBounds(boundsCollider));

        Vector2 current = new Vector2(rawPos.x, rawPos.y);
        current = QuantizeToPixelGrid(current);

        Vector2 delta = new Vector2(desired.x - current.x, desired.y - current.y);
        Vector2 dir = NormalizeDominantCardinal(delta);

        float rawMoveWorld = GetRawMoveWorldPerFixedFrame();
        float moveWorld = GetQuantizedMoveWorldPerFixedFrame(dir, rawMoveWorld);

        if (moveWorld <= 0f || dir == Vector2.zero)
        {
            rawPos = ClampToBounds(new Vector3(current.x, current.y, rawPos.z), ReadFollowBounds(boundsCollider));
            transform.position = rawPos;
            return;
        }

        Vector2 next = current + dir * moveWorld;

        if (dir.x != 0f)
        {
            float remainingX = desired.x - current.x;
            if (Mathf.Abs(next.x - current.x) > Mathf.Abs(remainingX))
                next.x = desired.x;

            next.y = current.y;
        }
        else
        {
            float remainingY = desired.y - current.y;
            if (Mathf.Abs(next.y - current.y) > Mathf.Abs(remainingY))
                next.y = desired.y;

            next.x = current.x;
        }

        next = QuantizeToPixelGrid(next);

        rawPos = new Vector3(next.x, next.y, transform.position.z);
        rawPos = ClampToBounds(rawPos, ReadFollowBounds(boundsCollider));

        transform.position = rawPos;
    }

    void LateUpdate()
    {
        if (cam == null || !cam.orthographic || boundsCollider == null ||
            (!cam.enabled && StageAssets.World3RoomProgressionController.HasActiveRooms))
            return;

        if (UpdateSpectatorCamera()) return;

        // Rail coroutines move the rider after FixedUpdate. Follow the final
        // position without the walking-speed cap, including both axes at turns.
        if (TryUpdateFollowTargetPosition(out _) && trackingMinecartRider)
            ForceSnapNow(refreshPlayersNow: false);
    }

    void OnEnable()
    {
        // Dead avatars are inactive and won't be in PlayerIdentity.ActivePlayers
        // when a room switch enables a new camera.
        if (!gameObject.scene.name.StartsWith("Stage_", System.StringComparison.Ordinal)) return;
        foreach (var identity in FindObjectsByType<PlayerIdentity>(FindObjectsInactive.Include))
            if (identity.gameObject.scene == gameObject.scene && identity.CompareTag("Player") &&
                identity.playerId is >= 1 and <= 4)
                knownPlayers[identity.playerId] = identity.GetComponent<MovementController>();
    }

    void OnDisable()
    {
        cameraOperator = focusId = 0;
    }

    bool UpdateSpectatorCamera()
    {
        if (!NetSync.IsOnline)
        {
            if (cameraOperator != 0)
            {
                cameraOperator = focusId = 0;
                ForceSnapNow();
            }
            return false;
        }
        if ((Mirror.NetworkServer.active && !Mirror.NetworkClient.active) || !cam.isActiveAndEnabled ||
            !gameObject.scene.name.StartsWith("Stage_", System.StringComparison.Ordinal)) return false;
        if (GamePauseController.IsPaused || Time.timeScale == 0f ||
            StageIntroTransition.Instance is { IntroRunning: true } or { EndingRunning: true }) return cameraOperator != 0;
        var input = PlayerInputManager.Instance;
        if (input == null) return false;
        foreach (var identity in PlayerIdentity.ActivePlayers)
            if (identity != null && identity.playerId is >= 1 and <= 4 && identity.CompareTag("Player") &&
                (knownPlayers[identity.playerId] == null || knownPlayers[identity.playerId].gameObject != identity.gameObject))
                knownPlayers[identity.playerId] = identity.GetComponent<MovementController>();

        bool spectator = OnlineVersionAuthenticator.RequestSpectator;
        int localId = BombermanNetworkManager.LocalRoomPlayerId;
        bool retained = false;
        for (int id = 1; id <= 4; id++)
        {
            if (id != (spectator ? 1 : localId)) continue;
            var player = knownPlayers[id];
            if (!spectator && (player == null || !IsConfiguredPlayerActive(id) ||
                !(player.isDead || (player.TryGetComponent<NetworkPlayerState>(out var state) && state.IsDeadForCamera)))) continue;

            const int slot = 1;
            if (cameraOperator == id) retained = true;
            if (OnlineChatOverlay.BlocksLocalInput) continue;
            Vector2 pan = new(
                (input.Get(slot, PlayerAction.MoveRight) ? 1 : 0) - (input.Get(slot, PlayerAction.MoveLeft) ? 1 : 0),
                (input.Get(slot, PlayerAction.MoveUp) ? 1 : 0) - (input.Get(slot, PlayerAction.MoveDown) ? 1 : 0));
            int selected = input.GetDown(slot, PlayerAction.ActionA) ? 1 :
                input.GetDown(slot, PlayerAction.ActionB) ? 2 :
                input.GetDown(slot, PlayerAction.ActionC) ? 3 :
                input.GetDown(slot, PlayerAction.ActionL) ? 4 : 0;
            if (selected != 0 && IsCameraTarget(knownPlayers[selected]))
            {
                focusId = selected;
                cameraOperator = id;
                retained = true;
                break;
            }
            if (pan == Vector2.zero) continue;
            if (cameraOperator == 0 || focusId != 0) freePosition = transform.position;
            cameraOperator = id;
            retained = true;
            focusId = 0;
            freePosition += (Vector3)pan.normalized * (9f * Time.unscaledDeltaTime);
            break;
        }
        if (!retained || (focusId != 0 && !IsCameraTarget(knownPlayers[focusId])))
        {
            if (cameraOperator != 0)
            {
                cameraOperator = focusId = 0;
                ForceSnapNow();
            }
            return false;
        }

        var desired = focusId == 0 ? freePosition : knownPlayers[focusId].transform.position + (Vector3)followOffset;
        desired.z = transform.position.z;
        freePosition = ClampToBounds(desired, ReadFollowBounds(boundsCollider));
        Vector2 point = QuantizeToPixelGrid(freePosition);
        transform.position = rawPos = new Vector3(point.x, point.y, freePosition.z);
        return true;
    }

    internal static bool IsCameraTarget(MovementController movement) =>
        movement != null && movement.gameObject.activeInHierarchy && !movement.isDead &&
        (!NetSync.IsOnline || !movement.TryGetComponent<NetworkPlayerState>(out var state) || !state.IsDeadForCamera);

    bool IsMinecartRider(Transform player)
    {
        if (player.TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerInput>(out var input) && input.ApprovedCartActive)
            return true;
        if (minecarts == null)
            return false;

        for (int i = 0; i < minecarts.Length; i++)
        {
            var cart = minecarts[i];
            if (cart != null && cart.isActiveAndEnabled &&
                cart.CurrentRider != null && cart.CurrentRider.transform == player)
                return true;
        }

        return false;
    }

    void RefreshPlayers()
    {
        PlayerIdentity.GetActivePlayers(cachedPlayers);
        // Minecarts invalidate this snapshot when enabled or disabled, so it holds in every
        // scene; a scene-wide search here cost 2-3 ms each refresh on the R36H.
        minecarts = ComSceneObjects<BattleMode9MinecartController>.Get();
    }

    bool IsConfiguredPlayerActive(int playerId)
    {
        playerId = Mathf.Clamp(playerId, GameSession.MinPlayerId, GameSession.MaxPlayerId);

        if (BossRushSession.IsActive)
            return BossRushSession.IsRunPlayer(playerId);

        if (GameSession.Instance != null)
            return GameSession.Instance.IsPlayerActive(playerId);

        return playerId == GameSession.MinPlayerId;
    }

    bool TryUpdateFollowTargetPosition(out Vector3 position)
    {
        position = default;
        trackingMinecartRider = false;

        var localPlayer = Mirror.NetworkClient.localPlayer;
        if (localPlayer != null && localPlayer.gameObject.activeInHierarchy &&
            localPlayer.TryGetComponent<MovementController>(out var localMovement) && !localMovement.isDead)
        {
            trackingMinecartRider = IsMinecartRider(localPlayer.transform);
            position = localPlayer.transform.position;
            followTarget.position = position;
            return true;
        }

        if (cachedPlayers.Count == 0)
            return false;

        if (!followAllPlayers)
        {
            for (int desiredPlayerId = GameSession.MinPlayerId; desiredPlayerId <= GameSession.MaxPlayerId; desiredPlayerId++)
            {
                if (!IsConfiguredPlayerActive(desiredPlayerId))
                    continue;

                for (int i = 0; i < cachedPlayers.Count; i++)
                {
                    var p = cachedPlayers[i];
                    if (p == null || p.playerId != desiredPlayerId)
                        continue;

                    trackingMinecartRider = IsMinecartRider(p.transform);
                    position = p.transform.position;
                    followTarget.position = position;
                    return true;
                }
            }

            if (cachedPlayers[0] == null)
                return false;

            trackingMinecartRider = IsMinecartRider(cachedPlayers[0].transform);
            position = cachedPlayers[0].transform.position;
            followTarget.position = position;
            return true;
        }

        Vector3 sum = Vector3.zero;
        int count = 0;

        for (int i = 0; i < cachedPlayers.Count; i++)
        {
            var p = cachedPlayers[i];
            if (p == null)
                continue;

            if (!IsConfiguredPlayerActive(p.playerId))
                continue;

            trackingMinecartRider |= IsMinecartRider(p.transform);
            sum += p.transform.position;
            count++;
        }

        if (count == 0)
            return false;

        position = sum / count;
        followTarget.position = position;
        return true;
    }

    Vector3 ClampToBounds(Vector3 desired, Bounds bounds)
    {
        float vertExtent = cam.orthographicSize;
        float horzExtent = vertExtent * cam.aspect;

        float minX = bounds.min.x + horzExtent;
        float maxX = bounds.max.x - horzExtent;
        float minY = bounds.min.y + vertExtent;
        float maxY = bounds.max.y - vertExtent;

        float x = desired.x;
        float y = desired.y;

        if (minX > maxX) x = bounds.center.x;
        else x = Mathf.Clamp(x, minX, maxX);

        if (minY > maxY) y = bounds.center.y;
        else y = Mathf.Clamp(y, minY, maxY);

        return new Vector3(x, y, desired.z);
    }

    private Vector2 QuantizeToPixelGrid(Vector2 world)
    {
        if (!useIntegerPixelSteps || pixelsPerUnit <= 0)
            return world;

        float ppu = pixelsPerUnit;
        return new Vector2(
            Mathf.Round(world.x * ppu) / ppu,
            Mathf.Round(world.y * ppu) / ppu
        );
    }

    private void ResetPixelAccumulators()
    {
        accPixelsX = 0f;
        accPixelsY = 0f;
    }

    private float GetRawMoveWorldPerFixedFrame()
    {
        float dt = Time.fixedDeltaTime;
        float speedWorldPerSecond = GetFollowTilesPerSecond();
        return speedWorldPerSecond * dt;
    }

    private float GetQuantizedMoveWorldPerFixedFrame(Vector2 moveDir, float rawWorldStep)
    {
        if (!useIntegerPixelSteps || pixelsPerUnit <= 0)
            return rawWorldStep;

        moveDir = NormalizeCardinal(moveDir);
        if (moveDir == Vector2.zero)
            return 0f;

        if (moveDir != lastMoveDirCardinal)
        {
            lastMoveDirCardinal = moveDir;
            ResetPixelAccumulators();
        }

        float rawPixels = rawWorldStep * pixelsPerUnit;

        if (Mathf.Abs(moveDir.x) > 0.01f)
        {
            accPixelsX += rawPixels * Mathf.Sign(moveDir.x);

            int whole = (int)accPixelsX;
            accPixelsX -= whole;

            return Mathf.Abs(whole) * PixelWorldStep;
        }
        else
        {
            accPixelsY += rawPixels * Mathf.Sign(moveDir.y);

            int whole = (int)accPixelsY;
            accPixelsY -= whole;

            return Mathf.Abs(whole) * PixelWorldStep;
        }
    }

    private float GetFollowTilesPerSecond()
    {
        if (!useTrackedPlayersSpeed || cachedPlayers.Count == 0)
            return PlayerPersistentStats.InternalSpeedToTilesPerSecond(speedInternal);

        int highestInternal = speedInternal;
        float highestRuntimeSpeed = PlayerPersistentStats.InternalSpeedToTilesPerSecond(speedInternal);
        bool foundAny = false;

        for (int i = 0; i < cachedPlayers.Count; i++)
        {
            var p = cachedPlayers[i];
            if (p == null)
                continue;

            if (!IsConfiguredPlayerActive(p.playerId))
                continue;

            if (!p.TryGetComponent<MovementController>(out var movement) || movement == null)
                continue;

            highestInternal = Mathf.Max(highestInternal, movement.SpeedInternal);
            highestRuntimeSpeed = Mathf.Max(
                highestRuntimeSpeed,
                GetDashAwareRuntimeSpeed(p, movement));
            foundAny = true;
        }

        if (!foundAny)
            return PlayerPersistentStats.InternalSpeedToTilesPerSecond(speedInternal);

        return Mathf.Max(
            PlayerPersistentStats.InternalSpeedToTilesPerSecond(highestInternal),
            highestRuntimeSpeed);
    }

    private static float GetDashAwareRuntimeSpeed(
        PlayerIdentity player,
        MovementController movement)
    {
        if (player == null || movement == null)
            return 0f;

        if (!player.TryGetComponent<GreenLouieDashAbility>(out var dash) ||
            dash == null ||
            !dash.DashActive)
        {
            return 0f;
        }

        // Durante o dash, MovementController.speed recebe o mesmo multiplicador
        // usado pelo deslocamento do Green Louie. A camera ainda quantiza esse
        // valor em pixels inteiros pelo acumulador existente acima.
        return Mathf.Max(0f, movement.speed);
    }

    private static Vector2 NormalizeCardinal(Vector2 dir)
    {
        if (Mathf.Abs(dir.x) > Mathf.Abs(dir.y))
            return new Vector2(Mathf.Sign(dir.x), 0f);

        if (Mathf.Abs(dir.y) > 0f)
            return new Vector2(0f, Mathf.Sign(dir.y));

        return Vector2.zero;
    }

    private static Vector2 NormalizeDominantCardinal(Vector2 dir)
    {
        if (dir == Vector2.zero)
            return Vector2.zero;

        if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.y))
            return new Vector2(Mathf.Sign(dir.x), 0f);

        return new Vector2(0f, Mathf.Sign(dir.y));
    }

    public void ApplySpeedInternal(int newInternal)
    {
        speedInternal = PlayerPersistentStats.ClampSpeedInternal(newInternal);
    }

    public void SetBounds(Collider2D newBounds)
    {
        boundsCollider = newBounds;
    }

    public void ForceSnapNow(bool refreshPlayersNow = true)
    {
        if (cam == null || !cam.orthographic || boundsCollider == null)
            return;

        if (refreshPlayersNow)
            RefreshPlayers();

        if (!TryUpdateFollowTargetPosition(out var targetPos))
            return;

        Vector3 desired = new Vector3(
            targetPos.x + followOffset.x,
            targetPos.y + followOffset.y,
            transform.position.z
        );

        desired = ClampToBounds(desired, ReadFollowBounds(boundsCollider));

        rawPos = desired;
        lastMoveDirCardinal = Vector2.zero;
        ResetPixelAccumulators();

        Vector2 quantized = QuantizeToPixelGrid(new Vector2(rawPos.x, rawPos.y));
        rawPos = new Vector3(quantized.x, quantized.y, rawPos.z);
        rawPos = ClampToBounds(rawPos, ReadFollowBounds(boundsCollider));

        transform.position = rawPos;
        if (refreshPlayersNow)
            refreshTimer = Mathf.Max(0.05f, refreshPlayersEverySeconds);
    }
}
