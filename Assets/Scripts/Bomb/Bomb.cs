using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(AnimatedSpriteRenderer))]
public class Bomb : MonoBehaviour, IMagnetPullable
{
    [Header("SFX")]
    public AudioClip punchSfx;
    [Range(0f, 1f)] public float punchSfxVolume = 1f;
    public AudioClip bounceSfx;
    [Range(0f, 1f)] public float bounceSfxVolume = 1f;
    [Range(0f, 1f)] public float loseItemSfxVolume = 1f;
    private static AudioClip magnetPullSfx;
    [Range(0f, 1f)] public float magnetPullSfxVolume = 1f;
    private static float bombSfxBlockedUntil = 0f;
    private static readonly object bombSfxGate = new();
    private static readonly object kickSfxGate = new();
    private static AudioSource kickSfxCurrentSource;
    private const string RubberBounceClipResourcesPath = "Sounds/RubberBombBounce";
    private const string LoseItemClipResourcesPath = "Sounds/Lose Item";
    private static AudioClip cachedRubberBounceClip;
    private static AudioClip cachedLoseItemClip;

    [Header("Kick")]
    public float kickSpeed = 10f;

    [Header("Punch")]
    public float punchDuration = 0.22f;
    public float punchArcHeight = 0.9f;
    [SerializeField, Min(0.01f)] private float punchMinSegmentDuration = 0.28f;
    [SerializeField, Min(0f)] private float punchSecondsPerTile = 0.055f;
    [SerializeField, Min(0.01f)] private float punchLandingBounceSpeedMultiplier = 2f;
    [SerializeField, Min(1)] private int punchPixelsPerUnit = 16;

    [Header("Chain Explosion")]
    public float chainStepDelay = 0.1f;

    public float FuseSeconds = 2.3f;
    public bool IsFusePaused => fusePaused;

    [Header("Stage Wrap / Tilemaps")]
    [SerializeField] private Tilemap stageBoundsTilemap;
    [SerializeField] private Tilemap indestructibleTilemap;

    [SerializeField] private float magnetPullSpeed = 10f;

    private BombController owner;
    public BombController Owner => owner;

    uint networkMotionRevision, clientMotionRevision;
    bool hasClientMotionRevision;
    Assets.Scripts.Netcode.NetworkBombFx clientPresentationOwner, networkMotionPresenter;
    Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind networkMotionKind;
    bool networkMotionActive;
    public bool ClientMotionNonBlocking { get; set; }
    public uint ClientMotionRevision => clientMotionRevision;
    public uint RubberBounceSeed { get; private set; }
    public int RubberBounceIndex { get; private set; } = -1;
    public float RubberBounceDuration { get; private set; }
    public float RubberBounceHeight { get; private set; }
    public bool HasPendingPresentationOtherThan(Assets.Scripts.Netcode.NetworkBombFx presenter) =>
        clientPresentationOwner != null && clientPresentationOwner != presenter && clientPresentationOwner.HasUnconfirmedClientMotion(this);
    public Assets.Scripts.Netcode.NetworkBombFx ClientBombMotionPresenter => clientPresentationOwner;
    public uint NextNetworkMotionRevision() => ++networkMotionRevision;

    public bool ClaimClientPresentation(Assets.Scripts.Netcode.NetworkBombFx presenter, uint revision)
    {
        if (Assets.Scripts.Netcode.NetSync.Mode != Assets.Scripts.Netcode.NetSync.NetMode.Client || presenter == null) return false;
        if (hasClientMotionRevision && revision != clientMotionRevision &&
            !Assets.Scripts.Netcode.NetworkInputHistory.IsNewer(revision, clientMotionRevision)) return false;
        if (clientPresentationOwner != null && clientPresentationOwner != presenter) clientPresentationOwner.ForgetClientBomb(this);
        clientPresentationOwner = presenter; clientMotionRevision = revision; hasClientMotionRevision = true;
        return true;
    }

    public void BindNetworkBombMotion(Assets.Scripts.Netcode.NetworkBombFx presenter, Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind kind)
    {
        if (!Assets.Scripts.Netcode.NetSync.IsServer) return;
        var resolved = presenter != null ? presenter : owner != null ? owner.GetComponent<Assets.Scripts.Netcode.NetworkBombFx>() : null;
        if (networkMotionActive && networkMotionPresenter == resolved && networkMotionKind == kind) return;
        networkMotionPresenter = resolved;
        networkMotionKind = kind; networkMotionActive = false;
    }

    public void ReportNetworkBombMotion(Vector2 start, Vector2 end, float duration, float arcHeight = 0, float carryHeight = 0, float curveDuration = 0)
    {
        if (!Assets.Scripts.Netcode.NetSync.IsServer) return;
        if (networkMotionPresenter != null && networkMotionPresenter.isServer && networkMotionPresenter.netId != 0)
        {
            networkMotionPresenter.ServerEmitBombMotion(this, networkMotionKind, start, end, duration, arcHeight, carryHeight, true, !networkMotionActive, curveDuration);
            networkMotionActive = true;
        }
        else networkMotionActive = Assets.Scripts.Netcode.BombermanNetworkManager.SendWorldBombMotion(this, networkMotionKind,
            start, end, duration, true, !networkMotionActive, arcHeight, carryHeight, curveDuration);
    }

    public void EndNetworkBombMotion(Vector2 position)
    {
        if (Assets.Scripts.Netcode.NetSync.IsServer && networkMotionActive)
        {
            if (networkMotionPresenter != null && networkMotionPresenter.isServer && networkMotionPresenter.netId != 0) networkMotionPresenter.ServerEmitBombMotion(this, networkMotionKind, position, position, 0, 0, 0, false, false);
            else Assets.Scripts.Netcode.BombermanNetworkManager.SendWorldBombMotion(this, networkMotionKind, position, position, 0, false, false);
        }
        networkMotionActive = false;
    }

    public bool TryPreviewNetworkPunch(Vector2 origin, Vector2 direction, float tile, int distance, out Vector2 end, out float duration)
    {
        end = origin; duration = GetPunchSegmentDuration(punchDuration, distance);
        if (HasExploded || tile <= 0 || direction == Vector2.zero) return false;
        ResolveStageBoundsTilemapIfNeeded();
        // Wrapping/room seams are server decisions. Predict only a known interior arc.
        if (stageBoundsTilemap == null) return false;
        var room = StageAssets.World3RoomProgressionController.FindRoomBoundsContaining(origin);
        for (int i = 0; i < Mathf.Max(1, distance); i++)
        {
            end += direction.normalized * tile;
            if (!stageBoundsTilemap.cellBounds.Contains(stageBoundsTilemap.WorldToCell(end))) return false;
            if (room != null && !room.bounds.Contains(end)) return false;
        }
        return true;
    }

    public bool HasExploded { get; private set; }
    public float PlacedTime { get; private set; }
    public bool IsControlBomb { get; set; }

    public bool IsBeingKicked => isKicked || isBeingMovedByYellowLouie;

    /// <summary>
    /// Direção atual do chute (Vector2.zero quando a bomba não está sendo chutada).
    /// Usada pela IA para prever a trajetória de RubberBombs (que ricocheteiam).
    /// </summary>
    public Vector2 CurrentKickDirection => IsBeingKicked ? kickDirection : Vector2.zero;
    public bool IsBeingMovedByYellowLouie => isBeingMovedByYellowLouie;
    public bool IsBeingPunched => isPunched;
    public bool WasMovedByKickOrPunch { get; private set; }
    public bool IsBeingHeldByPowerGlove { get; private set; }

    public bool IsSolid => bombCollider != null && !bombCollider.isTrigger;
    public bool CanBeKickedEarly => !HasExploded && !IsBeingKicked && !isPunched && !IsBeingHeldByPowerGlove;
    public bool CanBeKicked => !HasExploded && !IsBeingKicked && !IsBeingHeldByPowerGlove && IsSolid && charactersInside.Count == 0;
    public bool CanBePunched => !HasExploded && !IsBeingKicked && !isPunched && !IsBeingHeldByPowerGlove && IsSolid && charactersInside.Count == 0;
    public bool CanSearchMove => !HasMagnetIncompatibleMovement && !IsBeingMagnetPulled;
    public bool CanBeMagnetPulled => CanSearchMove && !TryGetComponent<SearchBomb>(out _);
    public bool IsPierceBomb { get; set; }
    public bool IsPowerBomb { get; set; }
    public bool IsRubberBomb { get; set; }
    public bool IsCherryBomb { get; set; }
    public bool IsRevengeBomb { get; set; }
    public RogueBombs.Charge Rogue { get; set; } // Its powers and levels in the roguelike mode.
    public bool LineCounted { get; set; } // Its place in the chain of the line is settled.
    public List<Bomb> Line { get; private set; } // The bombs of the same cast. All of them go off with the first one.
    public bool IsExtra { get; set; }            // Never came out of the stock of its owner.
    public int ExplosionRadiusOverride { get; set; }

    public bool IsBeingMagnetPulled => magnetRoutine != null;

    public static readonly HashSet<Bomb> ActiveBombs = new();
    double diagnosticKickBeganAt, nextDiagnosticKickReject;

    public float ApproxRadius { get; private set; } = 0.5f;

    private Collider2D bombCollider;
    private Rigidbody2D rb;
    private AnimatedSpriteRenderer anim;
    private AudioSource audioSource;

    private bool stageBoundsReady;
    private BoundsInt stageCellBounds;
    private Collider2D punchRoomBounds;

    private bool isKicked;
    private bool isBeingMovedByYellowLouie;
    private bool isPunched;

    private Vector2 kickDirection;
    private float kickTileSize = 1f;
    private LayerMask kickObstacleMask;
    private Tilemap kickDestructibleTilemap;
    private IIndestructibleKickedBombHandler[] kickIndestructibleHandlers;

    private Coroutine kickRoutine;
    private Assets.Scripts.Netcode.NetworkBombFx networkKickPresenter;
    bool networkKickReported;
    private bool networkKickFirstSegment;
    private Coroutine punchRoutine;

    private Vector2 currentTileCenter;
    private Vector2 lastPos;

    private readonly HashSet<Collider2D> charactersInside = new();

    private bool fusePaused;
    private float fusePauseStartedAt;
    private Coroutine fuseRoutine;

    private bool lockWorldPosActive;
    private Vector2 lockWorldPos;

    private Coroutine magnetRoutine;
    private float magnetSpeedMultiplier = 1f;

    private static readonly WaitForFixedUpdate waitFixed = new();
    private static readonly Collider2D[] magnetBlockCheckBuffer = new Collider2D[16];

    private GameObject magnetOriginBlocker;

    private GameObject kickOriginBlocker;
    private LayerMask kickBlockMoveMask;
    private float kickOverlapBoxSize = 0.60f;
    private float kickOriginBlockerSize = 0.90f;
    private bool kickOriginBlockerUseTrigger = false;
    private readonly List<ItemPickup> kickPushedSkulls = new();

    private int stageLayer;
    private int stageMask;
    private const string TagDestructibles = "Destructibles";

    private void Awake()
    {
        EnsureWorld3WaterSubmersion();

        bombCollider = GetComponent<Collider2D>();
        rb = GetComponent<Rigidbody2D>();
        anim = GetComponent<AnimatedSpriteRenderer>();
        audioSource = GetComponent<AudioSource>();

        bombCollider.isTrigger = true;

        rb.gravityScale = 0f;
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.interpolation = Assets.Scripts.Netcode.NetSync.IsOnline && !Assets.Scripts.Netcode.NetSync.IsServer
            ? RigidbodyInterpolation2D.None : RigidbodyInterpolation2D.Interpolate;

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
        }

        if (magnetPullSfx == null)
            magnetPullSfx = Resources.Load<AudioClip>("Sounds/magnetbomb");

        if (cachedRubberBounceClip == null)
            cachedRubberBounceClip = Resources.Load<AudioClip>(RubberBounceClipResourcesPath);

        if (cachedLoseItemClip == null)
            cachedLoseItemClip = Resources.Load<AudioClip>(LoseItemClipResourcesPath);

        lastPos = rb.position;

        stageLayer = LayerMask.NameToLayer("Stage");
        stageMask = stageLayer >= 0 ? (1 << stageLayer) : 0;

        if (TryGetComponent<CircleCollider2D>(out var cc))
        {
            float sx = Mathf.Abs(transform.lossyScale.x);
            float sy = Mathf.Abs(transform.lossyScale.y);
            float s = Mathf.Max(sx, sy);
            ApproxRadius = Mathf.Max(0.01f, cc.radius * s);
        }
        else
        {
            ApproxRadius = 0.5f;
        }

        ResolveIndestructibleTilemapIfNeeded();
        ResolveStageBoundsTilemapIfNeeded();
    }

    private void EnsureWorld3WaterSubmersion()
    {
        if (!PlayersSpawner.IsWorld3WaterStage())
            return;

        if (!TryGetComponent<PlayerWaterSubmersionEffect>(out _))
            gameObject.AddComponent<PlayerWaterSubmersionEffect>();
    }

    private void OnEnable()
    {
        ActiveBombs.Add(this);
    }

    private void OnDisable()
    {
        EndNetworkKickPresentation(transform.position);
        EndNetworkBombMotion(transform.position);
        ActiveBombs.Remove(this);
    }

    private void OnDestroy()
    {
        ActiveBombs.Remove(this);
    }

    private void FixedUpdate()
    {
        using var frameTiming = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.BombPhysicsStep);
        // Online: cliente puro não simula a bomba (host-autoritativo).
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return;

        // Kick movement includes kick bounces, while punch movement includes
        // thrown/rubber-bomb bounces. Neither may coexist with magnet movement.
        if (magnetRoutine != null && HasMagnetIncompatibleMovement)
            StopMagnetMovement();

        if (!lockWorldPosActive)
            return;

        if (rb != null)
        {
            rb.position = lockWorldPos;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }

        transform.position = lockWorldPos;
    }

    public void BeginFuse()
    {
        if (HasExploded) return;
        if (IsControlBomb) return;

        if (fuseRoutine != null)
            StopCoroutine(fuseRoutine);

        fuseRoutine = StartCoroutine(FuseRoutine());
    }

    private IEnumerator FuseRoutine()
    {
        while (!HasExploded)
        {
            if (owner == null)
            {
                fuseRoutine = null;
                yield break;
            }

            float rem = RemainingFuseSeconds;

            if (fusePaused)
            {
                yield return null;
                continue;
            }

            if (rem <= 0f)
            {
                owner.ExplodeBomb(gameObject);
                fuseRoutine = null;
                yield break;
            }

            yield return null;
        }

        fuseRoutine = null;
    }

    public void SetFusePaused(bool pause)
    {
        if (HasExploded)
            return;

        if (pause)
            PauseFuse();
        else
            ResumeFuse();
    }

    private void PauseFuse()
    {
        if (fusePaused)
            return;

        fusePaused = true;
        fusePauseStartedAt = Time.time;
    }

    private void ResumeFuse()
    {
        if (!fusePaused)
            return;

        float paused = Time.time - fusePauseStartedAt;
        PlacedTime += paused;

        fusePaused = false;
        fusePauseStartedAt = 0f;
    }

    public void ForceStopExternalMovementAndSnap(Vector2 snapWorldPos)
    {
        StopKickPunchMagnetRoutines();

        isKicked = false;
        isPunched = false;

        snapWorldPos.x = Mathf.Round(snapWorldPos.x);
        snapWorldPos.y = Mathf.Round(snapWorldPos.y);

        currentTileCenter = snapWorldPos;
        lastPos = snapWorldPos;

        if (rb != null)
            rb.position = snapWorldPos;

        transform.position = snapWorldPos;
    }

    public void StopKickPunchMagnetRoutines()
    {
        EndNetworkKickPresentation(rb != null ? rb.position : (Vector2)transform.position);
        EndNetworkBombMotion(rb != null ? rb.position : (Vector2)transform.position);
        if (kickRoutine != null) TraceKickDiagnostic("kick_cancelled", "external_stop", kickDirection);
        SuspendSearchPursuit();
        if (kickRoutine != null)
        {
            StopCoroutine(kickRoutine);
            kickRoutine = null;
        }

        if (punchRoutine != null)
        {
            StopCoroutine(punchRoutine);
            punchRoutine = null;
        }

        if (magnetRoutine != null)
        {
            StopCoroutine(magnetRoutine);
            magnetRoutine = null;
        }

        RemoveMagnetOriginBlocker();
        RemoveKickOriginBlocker();
    }

    private bool HasMagnetIncompatibleMovement =>
        HasExploded || IsBeingKicked || IsBeingPunched || IsBeingHeldByPowerGlove;

    private bool IsBlockedFromMagnetMovement => HasMagnetIncompatibleMovement;

    private void StopMagnetMovement()
    {
        SuspendSearchPursuit();
        if (magnetRoutine == null)
            return;

        StopCoroutine(magnetRoutine);
        magnetRoutine = null;
        EndNetworkBombMotion(rb != null ? rb.position : (Vector2)transform.position);
        RemoveMagnetOriginBlocker();
    }

    public void SetPowerGloveHeld(bool held)
    {
        IsBeingHeldByPowerGlove = held;

        if (!held)
            return;

        StopMagnetMovement();

        charactersInside.Clear();

        if (bombCollider != null)
            bombCollider.isTrigger = true;
    }

    private void RecalculateCharactersInsideAt(Vector2 worldPos)
    {
        charactersInside.Clear();

        int charMask = LayerMask.GetMask("Player", "Enemy");

        float searchRadius = Mathf.Max(ApproxRadius + 0.35f, 0.75f);
        Collider2D[] cols = Physics2D.OverlapCircleAll(worldPos, searchRadius, charMask);

        if (cols == null || cols.Length == 0)
            return;

        for (int i = 0; i < cols.Length; i++)
        {
            var c = cols[i];
            if (c == null)
                continue;

            if (!IsCharacterLayer(c.gameObject.layer))
                continue;

            if (IsCharacterStillOccupyingBomb(c, worldPos))
                charactersInside.Add(c);
        }

        LogBombEscape(
            $"RecalculateCharactersInsideAt worldPos:{worldPos} " +
            $"searchRadius:{searchRadius:F3} count:{charactersInside.Count}",
            verbose: true);
    }

    private bool TileHasBomb(Vector2 pos)
    {
        int bombLayer = LayerMask.NameToLayer("Bomb");
        int bombMask = 1 << bombLayer;

        Collider2D hit = Physics2D.OverlapBox(pos, Vector2.one * 0.6f, 0f, bombMask);
        return hit != null && hit.gameObject != gameObject;
    }

    private bool TileHasCharacter(Vector2 pos, int charMask)
    {
        Collider2D hit = Physics2D.OverlapBox(pos, Vector2.one * (kickTileSize * 0.6f), 0f, charMask);
        return hit != null;
    }

    // For a search bomb the webs and shots of the enemies are no obstacle.
    private bool TileHasSomebody(Vector2 pos, bool besidesFoes)
    {
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(pos, Vector2.one * (kickTileSize * 0.6f), 0f, besidesFoes ? LayerMask.GetMask("Player") : LayerMask.GetMask("Player", "Enemy")))
            if (!SearchBomb.IsAttack(hit)) return true;
        return false;
    }

    private bool TileHasCharacter(Vector2 pos)
    {
        int charMask = LayerMask.GetMask("Player", "Enemy");
        return TileHasCharacter(pos, charMask);
    }

    // The common enemies and the rivals of a run take foeSeconds. Without it the enemies are left alone.
    private void StunMovementControllersAtTile(Vector2 tileCenter, float seconds, float foeSeconds = 0f)
    {
        int charMask = LayerMask.GetMask("Player", "Enemy");

        Collider2D[] hits = Physics2D.OverlapBoxAll(tileCenter, Vector2.one * (kickTileSize * 0.6f), 0f, charMask);
        if (hits == null || hits.Length == 0)
            return;

        HashSet<StunReceiver> stunned = null;

        for (int i = 0; i < hits.Length; i++)
        {
            var h = hits[i];
            if (h == null)
                continue;

            var mc = h.GetComponentInParent<MovementController>();
            if (mc == null && (foeSeconds <= 0f || h.GetComponentInParent<EnemyMovementController>() == null))
                continue;

            var sr = h.GetComponentInParent<StunReceiver>();
            if (sr == null)
                continue;

            if (!sr.CanReceiveStun)
                continue;

            if (mc == null)
            {
                sr.Stun(foeSeconds);
                continue;
            }

            if (mc.CompareTag("Player") && IsPlayerProtectedFromAirborneBombImpact(mc))
                continue;

            // In a run every bounce hurts. A rival gets a moment on its feet after each stun, or one bomb would hold it until the end.
            if (IsRubberBomb && RogueRun.Active && AdventureSession.IsBoss(mc.PlayerId) && mc.TryGetComponent<RogueFoeBody>(out var rival) && !rival.Staggers())
                continue;

            stunned ??= new HashSet<StunReceiver>();
            if (!stunned.Add(sr))
                continue;

            if (mc.CompareTag("Player") && sr.IsStunned)
                continue;

            sr.Stun(foeSeconds > 0f && AdventureSession.IsBoss(mc.PlayerId) ? foeSeconds : seconds);

            if (mc.CompareTag("Player") &&
                CanLoseItemFromStunInCurrentScene() &&
                PlayerPersistentStats.StageTryExpelRandomPersistentItem(
                    mc,
                    mc.GetComponent<BombController>(),
                    out var expelledType))
            {
                PlayLoseItemSfx(mc);
                SpawnExpelledPersistentItem(mc, expelledType);
            }
        }
    }

    // A second line that begins on a bomb of the first one makes one line of both.
    public static void JoinLine(List<Bomb> bombs)
    {
        if (bombs.Count < 2) return;
        foreach (var bomb in bombs.ToArray())
            if (bomb.Line != null)
                foreach (var other in bomb.Line)
                    if (other && !other.HasExploded && !bombs.Contains(other)) bombs.Add(other);
        foreach (var bomb in bombs) bomb.Line = bombs;
    }

    // In the air or in the hands of somebody a bomb leaves its line for good.
    public bool GoesOffWithLine => !HasExploded && !isPunched && !IsBeingHeldByPowerGlove;

    public void LeaveLine()
    {
        Line?.Remove(this);
        Line = null;
    }

    // In a run the enemies and the rivals stand still for a shorter moment than a player.
    public const float PowerKickStun = 0.5f, PowerKickFoeStun = 0.25f;

    // A Power Bomb parada por um personagem o atordoa, no chute comum e no da Yellow Louie.
    public void StunByPowerKick(Vector2 place)
    {
        if (IsPowerBomb && !IsRubberBomb && !HasExploded && !isPunched && !IsBeingHeldByPowerGlove)
            StunMovementControllersAtTile(place, PowerKickStun, RogueRun.Active ? PowerKickFoeStun : 0f);
    }

    private static bool CanLoseItemFromStunInCurrentScene()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        return sceneName != "BattleMode_10" && sceneName != "BattleMode_11";
    }

    private bool IsPlayerProtectedFromAirborneBombImpact(MovementController player)
    {
        if (player == null)
            return false;

        float tileSize = Mathf.Max(0.0001f, kickTileSize);
        Vector2 playerTileCenter = new(
            Mathf.Round(player.transform.position.x / tileSize) * tileSize,
            Mathf.Round(player.transform.position.y / tileSize) * tileSize);

        int mask = LayerMask.GetMask("Stage", "Bomb");
        Collider2D[] overlaps = Physics2D.OverlapBoxAll(
            playerTileCenter,
            Vector2.one * (tileSize * 0.55f),
            0f,
            mask);

        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider2D overlap = overlaps[i];
            if (overlap == null || overlap.gameObject == gameObject)
                continue;

            Bomb occupyingBomb =
                overlap.GetComponent<Bomb>() ??
                overlap.GetComponentInParent<Bomb>() ??
                overlap.GetComponentInChildren<Bomb>();

            if (occupyingBomb != null && occupyingBomb != this && !occupyingBomb.HasExploded)
                return true;

            if (overlap.CompareTag(TagDestructibles))
                return true;
        }

        return false;
    }

    private void PlayLoseItemSfx(MovementController movementController)
    {
        if (cachedLoseItemClip == null)
            cachedLoseItemClip = Resources.Load<AudioClip>(LoseItemClipResourcesPath);

        if (cachedLoseItemClip == null)
            return;

        AudioSource source = null;
        if (movementController != null)
        {
            source = movementController.GetComponent<AudioSource>();
            if (source == null)
                source = movementController.GetComponentInChildren<AudioSource>(true);
        }

        source ??= audioSource;

        if (source != null)
            GameAudioSettings.PlaySfx(source, cachedLoseItemClip, loseItemSfxVolume);
    }

    private void SpawnExpelledPersistentItem(MovementController movementController, ItemType itemType)
    {
        if (movementController == null)
            return;

        ItemPickup prefab = AutoItemDatabase.Get(itemType);
        if (prefab == null)
            return;

        Vector2 origin = movementController.transform.position;
        float tileSize = Mathf.Max(0.0001f, movementController.tileSize);
        Vector2 direction = RandomCardinalDir();

        var item = Instantiate(prefab, origin, Quaternion.identity);
        if (item == null)
            return;

        Collider2D ignoredCollider = movementController.GetComponent<Collider2D>();
        if (ignoredCollider == null)
            ignoredCollider = movementController.GetComponentInChildren<Collider2D>();

        Assets.Scripts.Netcode.NetSpawn.Server(item.gameObject);
        item.TryExpelItem(direction, tileSize, ignoredCollider, 3);
    }

    readonly Collider2D[] kickPredictionHits = new Collider2D[32];

    // Presentation only: never starts a kick, changes the fuse, destroys pickups,
    // invokes tile effects or applies damage. Unknown/occupied exits stop prediction.
    public bool CanPredictKickContinuation(Vector2 target, float tileSize)
    {
        if (HasExploded || IsBeingHeldByPowerGlove || tileSize <= 0 || HasIndestructibleAt(target)) return false;
        var destructibles = GameManager.Instance != null ? GameManager.Instance.destructibleTilemap : null;
        if (destructibles != null && destructibles.HasTile(destructibles.WorldToCell(target))) return false;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(LayerMask.GetMask("Stage", "Water", "Player", "Enemy", "Bomb", "Louie"));
        int count = Physics2D.OverlapBox(target, Vector2.one * (tileSize * 0.6f), 0, filter, kickPredictionHits);
        if (count == kickPredictionHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var hit = kickPredictionHits[i];
            if (hit != null && hit.transform != transform && !hit.transform.IsChildOf(transform)) return false;
        }
        return true;
    }

    // Client view of IsPunchLandingBlocked, from the replicated maps and colliders only.
    public bool PredictsOccupiedLanding(Vector2 target, float tileSize)
    {
        if (tileSize <= 0) return false;
        if (HasIndestructibleAt(target)) return true;
        var map = GameManager.Instance != null ? GameManager.Instance.destructibleTilemap : null;
        if (map != null && map.HasTile(map.WorldToCell(target))) return true;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(LayerMask.GetMask("Stage", "Player", "Enemy", "Bomb"));
        int count = Physics2D.OverlapBox(target, Vector2.one * (tileSize * 0.6f), 0, filter, kickPredictionHits);
        int characters = LayerMask.GetMask("Player", "Enemy", "Bomb");
        for (int i = 0; i < count; i++)
        {
            var hit = kickPredictionHits[i];
            if (hit == null || hit.transform == transform || hit.transform.IsChildOf(transform) || IsHoleCollider(hit)) continue;
            if (!hit.isTrigger || (characters & (1 << hit.gameObject.layer)) != 0) return true;
        }
        return false;
    }

    public bool CanPredictRubberWallBounce(Vector2 target, float tileSize)
    {
        if (HasIndestructibleAt(target)) return true;
        var map = GameManager.Instance != null ? GameManager.Instance.destructibleTilemap : null;
        if (map != null && map.HasTile(map.WorldToCell(target))) return true;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(LayerMask.GetMask("Stage"));
        int count = Physics2D.OverlapBox(target, Vector2.one * (tileSize * 0.6f), 0, filter, kickPredictionHits);
        for (int i = 0; i < count; i++)
            if (kickPredictionHits[i] != null && kickPredictionHits[i].transform != transform && !kickPredictionHits[i].transform.IsChildOf(transform)) return true;
        return false;
    }

    private bool IsKickBlocked(Vector2 target)
    {
        Vector2 size = Vector2.one * (kickTileSize * 0.6f);
        Collider2D[] hits = Physics2D.OverlapBoxAll(target, size, 0f, kickObstacleMask);

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        int bombLayer = LayerMask.NameToLayer("Bomb");

        foreach (var hit in hits)
        {
            if (hit == null || hit.gameObject == gameObject)
                continue;

            if (IsHoleCollider(hit))
                continue;

            if (hit.gameObject.layer == enemyLayer)
                return true;

            if (hit.gameObject.layer == bombLayer)
                return true;

            if (hit.isTrigger)
                continue;

            return true;
        }

        if (TileHasBomb(target))
            return true;

        if (kickDestructibleTilemap != null)
        {
            Vector3Int cell = kickDestructibleTilemap.WorldToCell(target);
            if (kickDestructibleTilemap.GetTile(cell) != null)
                return true;
        }

        if (HasIndestructibleAt(target))
            return true;

        return false;
    }

    private bool IsPunchLandingBlocked(Vector2 target)
    {
        Vector2 size = Vector2.one * (kickTileSize * 0.6f);
        Collider2D[] hits = Physics2D.OverlapBoxAll(target, size, 0f, kickObstacleMask);

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        int bombLayer = LayerMask.NameToLayer("Bomb");

        foreach (var hit in hits)
        {
            if (hit == null || hit.gameObject == gameObject)
                continue;

            if (IsHoleCollider(hit))
                continue;

            if (hit.gameObject.layer == enemyLayer)
                return true;

            if (hit.gameObject.layer == bombLayer)
                return true;

            if (hit.isTrigger)
                continue;

            return true;
        }

        if (TileHasBomb(target))
            return true;

        if (TileHasCharacter(target))
            return true;

        if (kickDestructibleTilemap != null)
        {
            Vector3Int cell = kickDestructibleTilemap.WorldToCell(target);
            if (kickDestructibleTilemap.GetTile(cell) != null)
                return true;
        }

        if (HasIndestructibleAt(target))
            return true;

        return false;
    }

    // A portal launches automatically. Avoid aiming the arc at another player.
    internal int ResolvePortalLandingDistance(Vector2 origin, Vector2 direction, float tileSize, int distance)
    {
        int players = LayerMask.GetMask("Player");
        Vector2 size = Vector2.one * (tileSize * 0.6f);
        if (Physics2D.OverlapBox(origin + direction * (distance * tileSize), size, 0f, players) == null)
            return distance;

        int obstacles = LayerMask.GetMask("Stage", "Player", "Enemy", "Bomb");
        for (int step = distance - 1; step > 0; step--)
        {
            Vector2 cell = origin + direction * (step * tileSize);
            if (Physics2D.OverlapBox(cell, size, 0f, obstacles) == null && !HasIndestructibleAt(cell) &&
                (owner == null || owner.destructibleTiles == null ||
                 !owner.destructibleTiles.HasTile(owner.destructibleTiles.WorldToCell(cell))))
                return step;
        }

        return distance;
    }

    public bool StartPunch(
        Vector2 direction,
        float tileSize,
        int distanceTiles,
        LayerMask obstacleMask,
        Tilemap destructibleTilemap,
        float visualStartYOffset = 0f,
        Vector2? logicalOriginOverride = null,
        float? arcHeightOverride = null,
        float? bounceArcHeightOverride = null,
        Assets.Scripts.Netcode.NetworkBombFx presenter = null,
        Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind motionKind = Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Punch)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
        bool canEarlyPunch = !HasExploded && !isKicked && !isPunched;

        bool willPunch = CanBePunched || canEarlyPunch;

        if (!willPunch || direction == Vector2.zero)
        {
            return false;
        }

        kickDirection = direction.normalized;
        kickTileSize = tileSize;

        kickObstacleMask = obstacleMask | LayerMask.GetMask("Enemy", "Player");
        kickDestructibleTilemap = destructibleTilemap;

        Vector2 logicalOrigin = logicalOriginOverride ?? (Vector2)transform.position;
        logicalOrigin = SnapToGrid(logicalOrigin, tileSize);

        punchRoomBounds = StageAssets.World3RoomProgressionController.FindRoomBoundsContaining(logicalOrigin);

        currentTileCenter = logicalOrigin;
        lastPos = logicalOrigin;

        float yOff = Mathf.Max(0f, visualStartYOffset);
        Vector2 visualStart = yOff > 0f ? (logicalOrigin + Vector2.up * yOff) : logicalOrigin;

        rb.position = visualStart;
        transform.position = visualStart;

        if (kickRoutine != null)
            StopCoroutine(kickRoutine);

        if (punchRoutine != null)
            StopCoroutine(punchRoutine);

        StopMagnetMovement();
        EndNetworkKickPresentation(rb.position);
        RemoveKickOriginBlocker();
        BindNetworkBombMotion(presenter, motionKind);

        WasMovedByKickOrPunch = true;
        isPunched = true;

        charactersInside.Clear();
        bombCollider.isTrigger = true;

        SetAirborneColliderSuppressed(true);
        PauseFuse();

        TryPlayBombSfx_NoOverlap(punchSfx, punchSfxVolume);

        float dur = Mathf.Max(punchDuration, Time.fixedDeltaTime);
        float arcHeight = arcHeightOverride.HasValue
            ? Mathf.Max(0f, arcHeightOverride.Value)
            : punchArcHeight;
        float bounceArcHeight = bounceArcHeightOverride.HasValue
            ? Mathf.Max(0f, bounceArcHeightOverride.Value)
            : arcHeight;

        RubberBounceSeed = RubberBombBounceSequence.Seed(logicalOrigin, tileSize, kickDirection, distanceTiles);
        RubberBounceIndex = -1;
        punchRoutine = StartCoroutine(PunchRoutineFixed_Hybrid(
            logicalOrigin,
            yOff,
            distanceTiles,
            80,
            dur,
            arcHeight,
            bounceArcHeight));

        return true;
    }

    private IEnumerator PunchRoutineFixed_Hybrid(
        Vector2 logicalOrigin,
        float visualStartYOffset,
        int forwardSteps,
        int maxExtraBounces,
        float duration,
        float arcHeight,
        float bounceArcHeight)
    {
        Vector2 cur = logicalOrigin;
        Vector2 lastPickupImpactDirection = kickDirection;
        int steps = Mathf.Max(1, forwardSteps);
        float forwardDuration = GetPunchSegmentDuration(duration, steps);
        float bounceDuration = GetPunchSegmentDuration(duration, 1);
        float landingBounceDuration = bounceDuration / Mathf.Max(0.01f, punchLandingBounceSpeedMultiplier);
        RubberBounceDuration = landingBounceDuration;
        RubberBounceHeight = bounceArcHeight;

        bool wrapsDuringForward = false;
        {
            Vector2 sim = cur;
            for (int i = 0; i < steps; i++)
            {
                if (!TryStepWithWrap(sim, out var n, out var didWrap))
                    break;

                if (didWrap)
                {
                    wrapsDuringForward = true;
                    break;
                }

                sim = n;
            }
        }

        bool applyYOffsetOnThisSegment = visualStartYOffset > 0f;

        Vector2 SegmentStart(Vector2 baseStart)
        {
            if (!applyYOffsetOnThisSegment)
                return baseStart;

            applyYOffsetOnThisSegment = false;
            return baseStart + Vector2.up * visualStartYOffset;
        }

        if (!wrapsDuringForward)
        {
            Vector2 target = cur;

            for (int i = 0; i < steps; i++)
            {
                if (!TryStepWithWrap(target, out var n, out var didWrap))
                    goto FINISH;

                if (didWrap)
                {
                    TeleportTo(n);
                    target = n;

                    if (NotifyOwnerAt(target))
                    {
                        cur = target;
                        goto FINISH;
                    }

                    continue;
                }

                target = n;
            }

            if (HasExploded)
                goto FINISH;

            yield return PunchArcSegmentFixed(SegmentStart(cur), target, forwardDuration, arcHeight);
            cur = target;

            if (NotifyOwnerAt(cur))
                goto FINISH;
        }
        else
        {
            for (int i = 0; i < steps; i++)
            {
                if (HasExploded)
                    goto FINISH;

                if (!TryStepWithWrap(cur, out var next, out var didWrap))
                    goto FINISH;

                if (didWrap)
                {
                    TeleportTo(next);
                    cur = next;

                    if (NotifyOwnerAt(cur))
                        goto FINISH;

                    continue;
                }

                yield return PunchArcSegmentFixed(SegmentStart(cur), next, bounceDuration, bounceArcHeight);
                cur = next;

                if (NotifyOwnerAt(cur))
                    goto FINISH;
            }
        }

        int extraLimit = Mathf.Max(0, maxExtraBounces);

        if (IsRubberBomb)
        {
            int minBounces = RubberBombBounceSequence.MinimumBounces(RubberBounceSeed);
            int bouncesDone = 0;
            int sequenceIndex = 0;
            Vector2 heading = kickDirection;
            RogueCombat.Bounce(Rogue?.blast, cur); // The first touch counts as well.

            for (int b = 0; b < extraLimit; b++)
            {
                if (HasExploded)
                    goto FINISH;

                bool safeNow = !IsPunchLandingBlocked(cur);

                if (bouncesDone >= minBounces && safeNow)
                    break;

                RubberBounceIndex = sequenceIndex++;
                Vector2 dir = heading = RubberBombBounceSequence.NextDirection(RubberBounceSeed, RubberBounceIndex, heading, !safeNow);

                if (!TryStepWithWrapDir(cur, dir, out var next, out var didWrap))
                    break;

                lastPickupImpactDirection = dir;

                if (didWrap)
                {
                    TeleportTo(next);
                    cur = next;

                    if (NotifyOwnerAt(cur))
                        goto FINISH;

                    b--;
                    continue;
                }

                StunMovementControllersAtTile(cur, 0.5f);
                TryPlayKickSfx_StopOthers(GetKickBounceClip(), bounceSfxVolume);

                yield return PunchArcSegmentFixed(cur, next, landingBounceDuration, bounceArcHeight);
                RogueCombat.Bounce(Rogue?.blast, next);
                // Where a fused rubber bomb touched the floor, a twin stays behind.
                if (safeNow && Rogue != null && owner) owner.LeaveRogueTwin(this, cur);
                cur = next;
                bouncesDone++;

                if (NotifyOwnerAt(cur))
                    goto FINISH;
            }
        }
        else
        {
            for (int b = 0; b < extraLimit; b++)
            {
                if (HasExploded)
                    goto FINISH;

                if (!IsPunchLandingBlocked(cur))
                    break;

                if (!TryStepWithWrap(cur, out var next, out var didWrap))
                    break;

                if (didWrap)
                {
                    TeleportTo(next);
                    cur = next;

                    if (NotifyOwnerAt(cur))
                        goto FINISH;

                    b--;
                    continue;
                }

                StunMovementControllersAtTile(cur, 0.5f);
                TryPlayKickSfx_StopOthers(GetKickBounceClip(), bounceSfxVolume);

                yield return PunchArcSegmentFixed(cur, next, landingBounceDuration, bounceArcHeight);
                cur = next;

                if (NotifyOwnerAt(cur))
                    goto FINISH;
            }
        }

    FINISH:
        TeleportTo(cur);
        DestroyPickupsAtWorld(cur, lastPickupImpactDirection);
        FinishKickPushedSkull(cur);

        EndNetworkBombMotion(cur);
        isPunched = false;
        punchRoutine = null;

        if (fusePaused)
            ResumeFuse();

        if (!HasExploded)
        {
            SetAirborneColliderSuppressed(false);

            RecalculateCharactersInsideAt(cur);
            bombCollider.isTrigger = charactersInside.Count > 0;
        }

        if (anim != null)
        {
            anim.SetFrozen(false);
            anim.RefreshFrame();
        }
    }

    // CompressBounds mutates the synchronized origin/size. A punch only needs
    // the occupied rectangle, never a resize of the live render/collision map.
    private static BoundsInt ReadPunchBounds(Tilemap map)
    {
        BoundsInt cells = map.cellBounds;
        Vector3Int min = cells.max, max = cells.min;
        foreach (Vector3Int cell in cells.allPositionsWithin)
        {
            if (!map.HasTile(cell)) continue;
            min = Vector3Int.Min(min, cell);
            max = Vector3Int.Max(max, cell + Vector3Int.one);
        }
        return max.x > min.x ? new BoundsInt(min, max - min) : cells;
    }

    private void EnsureStageBounds()
    {
        if (stageBoundsReady)
            return;

        if (stageBoundsTilemap != null)
        {
            stageCellBounds = ReadPunchBounds(stageBoundsTilemap);
            stageBoundsReady = true;
            return;
        }

        var tilemaps = FindObjectsByType<Tilemap>();
        Tilemap ground = null;
        Tilemap ind = null;

        for (int i = 0; i < tilemaps.Length; i++)
        {
            var tm = tilemaps[i];
            if (tm == null) continue;

            string n = tm.name.ToLowerInvariant();
            if (ground == null && n.Contains("ground")) ground = tm;
            if (ind == null && n.Contains("indestruct")) ind = tm;
        }

        if (ground != null && ind != null)
        {
            var a = ReadPunchBounds(ground);
            var b = ReadPunchBounds(ind);

            int xMin = Mathf.Min(a.xMin, b.xMin);
            int xMax = Mathf.Max(a.xMax, b.xMax);
            int yMin = Mathf.Min(a.yMin, b.yMin);
            int yMax = Mathf.Max(a.yMax, b.yMax);

            stageCellBounds = new BoundsInt(xMin, yMin, 0, xMax - xMin, yMax - yMin, 1);
            stageBoundsReady = true;

            stageBoundsTilemap = ground;
            if (indestructibleTilemap == null)
                indestructibleTilemap = ind;

            return;
        }

        var fallback = ground != null ? ground : (ind != null ? ind : null);
        if (fallback != null)
        {
            stageCellBounds = ReadPunchBounds(fallback);
            stageBoundsReady = true;
            stageBoundsTilemap = fallback;

            if (indestructibleTilemap == null && ind != null)
                indestructibleTilemap = ind;
        }
    }

    private bool TryStepWithWrap(Vector2 from, out Vector2 next, out bool didWrap)
    {
        didWrap = false;

        if (StageAssets.Stage32Room1VerticalWrap.TryWrapBombStep(
                from,
                kickDirection,
                out next))
        {
            didWrap = true;
            return true;
        }

        EnsureStageBounds();

        Vector2 raw = from + kickDirection * kickTileSize;

        if (TryWrapToPunchRoomBounds(raw, out next))
        {
            didWrap = true;
            return true;
        }

        if (!stageBoundsReady)
        {
            next = raw;
            return true;
        }

        Vector3Int cell = stageBoundsTilemap != null
            ? stageBoundsTilemap.WorldToCell(raw)
            : new Vector3Int(Mathf.RoundToInt(raw.x / kickTileSize), Mathf.RoundToInt(raw.y / kickTileSize), 0);

        int minX = stageCellBounds.xMin;
        int maxX = stageCellBounds.xMax - 1;
        int minY = stageCellBounds.yMin;
        int maxY = stageCellBounds.yMax - 1;

        if (cell.x < minX) { cell.x = maxX; didWrap = true; }
        else if (cell.x > maxX) { cell.x = minX; didWrap = true; }

        if (cell.y < minY) { cell.y = maxY; didWrap = true; }
        else if (cell.y > maxY) { cell.y = minY; didWrap = true; }

        if (!didWrap)
        {
            next = raw;
            return true;
        }

        if (stageBoundsTilemap != null)
        {
            Vector3 c = stageBoundsTilemap.GetCellCenterWorld(cell);
            c.z = transform.position.z;
            next = (Vector2)c;
        }
        else
        {
            next = new Vector2(cell.x * kickTileSize, cell.y * kickTileSize);
        }

        return true;
    }

    private bool TryWrapToPunchRoomBounds(Vector2 raw, out Vector2 next)
    {
        next = default;

        if (punchRoomBounds == null || stageBoundsTilemap == null)
            return false;

        Bounds bounds = punchRoomBounds.bounds;
        const float edgeInset = 0.001f;
        float safeTileSize = Mathf.Max(0.0001f, kickTileSize);
        float halfTile = safeTileSize * 0.5f;

        Vector3Int minCell = stageBoundsTilemap.WorldToCell(
            new Vector3(
                bounds.min.x + edgeInset,
                bounds.min.y + safeTileSize + edgeInset,
                0f));
        Vector3Int maxCell = stageBoundsTilemap.WorldToCell(
            new Vector3(
                bounds.max.x - halfTile - edgeInset,
                bounds.max.y - halfTile - safeTileSize - edgeInset,
                0f));
        Vector3Int rawCell = stageBoundsTilemap.WorldToCell(raw);

        bool wrapped = false;
        if (rawCell.x < minCell.x) { rawCell.x = maxCell.x; wrapped = true; }
        else if (rawCell.x > maxCell.x) { rawCell.x = minCell.x; wrapped = true; }

        if (rawCell.y < minCell.y) { rawCell.y = maxCell.y; wrapped = true; }
        else if (rawCell.y > maxCell.y) { rawCell.y = minCell.y; wrapped = true; }

        if (!wrapped)
            return false;

        Vector3 center = stageBoundsTilemap.GetCellCenterWorld(rawCell);
        center.z = transform.position.z;
        next = center;
        return true;
    }

    private bool TryStepWithWrapDir(Vector2 from, Vector2 dir, out Vector2 next, out bool didWrap)
    {
        Vector2 prev = kickDirection;
        kickDirection = dir;

        bool ok = TryStepWithWrap(from, out next, out didWrap);

        kickDirection = prev;
        return ok;
    }

    private static Vector2 RandomCardinalDir()
    {
        int r = Random.Range(0, 4);
        return r switch
        {
            0 => Vector2.up,
            1 => Vector2.down,
            2 => Vector2.left,
            _ => Vector2.right,
        };
    }

    private void TeleportTo(Vector2 pos)
    {
        rb.position = pos;
        transform.position = pos;
        SetLogicalTileCenter(pos);
    }

    private void SetLogicalTileCenter(Vector2 pos)
    {
        Vector2 snapped = SnapToGrid(pos, kickTileSize > 0f ? kickTileSize : 1f);
        currentTileCenter = snapped;
        lastPos = snapped;
    }

    private float GetPunchSegmentDuration(float baseDuration, int distanceTiles)
    {
        float distanceDuration = Mathf.Max(1, distanceTiles) * Mathf.Max(0f, punchSecondsPerTile);
        return Mathf.Max(baseDuration, punchMinSegmentDuration, distanceDuration, Time.fixedDeltaTime);
    }

    public Vector2 SnapNetworkPunchPosition(Vector2 position) => SnapPunchArcPositionToPixelGrid(position);

    private Vector2 SnapPunchArcPositionToPixelGrid(Vector2 pos)
    {
        int ppu = Mathf.Max(1, punchPixelsPerUnit);
        pos.x = Mathf.Round(pos.x * ppu) / ppu;
        pos.y = Mathf.Round(pos.y * ppu) / ppu;
        return pos;
    }

    private IEnumerator PunchArcSegmentFixed(Vector2 start, Vector2 end, float duration, float arcHeight)
    {
        duration = Mathf.Max(duration, Time.fixedDeltaTime);

        SetLogicalTileCenter(end);
        ReportNetworkBombMotion(start, end, Mathf.Ceil(duration / Time.fixedDeltaTime) * Time.fixedDeltaTime, arcHeight, curveDuration: duration);

        float t = 0f;
        float inv = 1f / Mathf.Max(0.0001f, duration);

        while (t < duration)
        {
            if (HasExploded)
                yield break;

            t += Time.fixedDeltaTime;
            float a = Mathf.Clamp01(t * inv);

            Vector2 pos = Vector2.Lerp(start, end, a);
            float arc = Mathf.Sin(a * Mathf.PI) * arcHeight;
            pos.y += arc;
            pos = SnapPunchArcPositionToPixelGrid(pos);

            rb.MovePosition(pos);

            yield return waitFixed;
        }

        rb.position = end;
        transform.position = end;
        SetLogicalTileCenter(end);
    }

    public void SetStageBoundsTilemap(Tilemap tilemap)
    {
        stageBoundsTilemap = tilemap;
        stageBoundsReady = false;
    }

    public void SetIndestructibleTilemap(Tilemap tilemap)
    {
        indestructibleTilemap = tilemap;
    }

    private void ResolveStageBoundsTilemapIfNeeded()
    {
        if (stageBoundsTilemap != null)
            return;

        var tilemaps = FindObjectsByType<Tilemap>();
        if (tilemaps == null || tilemaps.Length == 0)
            return;

        for (int i = 0; i < tilemaps.Length; i++)
        {
            var tm = tilemaps[i];
            if (tm == null)
                continue;

            string n = tm.name.ToLowerInvariant();
            if (n.Contains("ground"))
            {
                stageBoundsTilemap = tm;
                return;
            }
        }

        stageBoundsTilemap = tilemaps[0];
    }

    private void ResolveIndestructibleTilemapIfNeeded()
    {
        if (indestructibleTilemap != null)
            return;

        var tilemaps = FindObjectsByType<Tilemap>();
        if (tilemaps == null || tilemaps.Length == 0)
            return;

        for (int i = 0; i < tilemaps.Length; i++)
        {
            var tm = tilemaps[i];
            if (tm == null)
                continue;

            string n = tm.name.ToLowerInvariant();
            if (n.Contains("indestruct"))
            {
                indestructibleTilemap = tm;
                return;
            }
        }
    }

    public void Initialize(BombController owner)
    {
        ResolveStageBoundsTilemapIfNeeded();
        ResolveIndestructibleTilemapIfNeeded();

        this.owner = owner;
        PlacedTime = Time.time;
        WasMovedByKickOrPunch = false;

        lastPos = rb.position;

        RecalculateCharactersInsideAt(rb.position);
        bombCollider.isTrigger = charactersInside.Count > 0;

        if (owner != null)
            owner.PrepareForBlast(this);

        LogBombEscape(
            $"Initialize pos:{rb.position} logical:{lastPos} charactersInside:{charactersInside.Count} " +
            $"isTrigger:{bombCollider.isTrigger} approxRadius:{ApproxRadius:F3}");
    }

    public float SearchMovementSpeed => Mathf.Max(0.0001f, magnetPullSpeed);

    public Vector2 GetLogicalPosition() => Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally
        ? lastPos : (Vector2)transform.position;

    public void MarkMovedByKickOrPunch()
    {
        SuspendSearchPursuit();
        WasMovedByKickOrPunch = true;
    }

    public void SetYellowLouieKickMovement(bool moving)
    {
        isBeingMovedByYellowLouie = moving && !HasExploded;
        if (isBeingMovedByYellowLouie)
        {
            WasMovedByKickOrPunch = true;
            StopMagnetMovement();
        }
        else
        {
            RemoveKickOriginBlocker();
        }
    }

    public void BeginYellowLouieKickSegment(
        Vector2 direction,
        float tileSize,
        Vector2 segmentOrigin,
        float originBlockerSize,
        bool originBlockerUseTrigger)
    {
        if (HasExploded || direction == Vector2.zero)
            return;

        isBeingMovedByYellowLouie = true;
        WasMovedByKickOrPunch = true;
        StopMagnetMovement();

        kickDirection = direction.normalized;
        kickTileSize = Mathf.Max(0.0001f, tileSize);
        kickOriginBlockerSize = Mathf.Clamp(originBlockerSize, 0.2f, 1.2f);
        kickOriginBlockerUseTrigger = originBlockerUseTrigger;

        EnsureKickOriginBlocker(segmentOrigin, kickOriginBlockerSize, kickOriginBlockerUseTrigger);
    }

    public void EndYellowLouieKickSegment()
    {
        if (!isBeingMovedByYellowLouie)
            return;

        RemoveKickOriginBlocker();
    }

    public void ForceSetLogicalPosition(Vector2 worldPos)
    {
        worldPos.x = Mathf.Round(worldPos.x);
        worldPos.y = Mathf.Round(worldPos.y);

        lastPos = worldPos;

        if (rb != null)
        {
            rb.position = worldPos;
            // A MovePosition da frame anterior ainda pode estar pendente e levaria o corpo para fora do tile.
            rb.MovePosition(worldPos);
        }

        transform.position = worldPos;
    }

    // O chute da Yellow Louie pode parar no meio de um tile (ActionR, morte). A bomba assenta no tile mais
    // próximo, que passa a ser também a posição lógica: é dela que a explosão sai.
    public void StopYellowLouieKick()
    {
        if (isBeingMovedByYellowLouie && !HasExploded && !isPunched && !IsBeingHeldByPowerGlove)
        {
            ForceSetLogicalPosition(SnapToGrid(transform.position, kickTileSize));
            currentTileCenter = lastPos;
        }

        EndNetworkBombMotion(transform.position);
        SetYellowLouieKickMovement(false);
    }

    public bool TryRedirectKick(Vector2 direction)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
        if (HasExploded || !isKicked || direction == Vector2.zero)
            return false;

        Vector2 cardinalDirection = Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
            ? new Vector2(Mathf.Sign(direction.x), 0f)
            : new Vector2(0f, Mathf.Sign(direction.y));

        if (cardinalDirection == Vector2.zero)
            return false;

        kickDirection = cardinalDirection;
        return true;
    }

    public void PlayKickBounceSfx()
    {
        TryPlayKickSfx_StopOthers(GetKickBounceClip(), bounceSfxVolume);
    }

    public bool StartKick(Vector2 direction, float tileSize, LayerMask obstacleMask, Tilemap destructibleTilemap)
    {
        LayerMask defaultBlockMoveMask = LayerMask.GetMask("Player", "Bomb", "Enemy", "Louie");
        return StartKick(direction, tileSize, obstacleMask, destructibleTilemap,
            defaultBlockMoveMask, 0.60f, 0.90f, false);
    }

    public bool StartKick(
        Vector2 direction,
        float tileSize,
        LayerMask obstacleMask,
        Tilemap destructibleTilemap,
        LayerMask blockMoveMask,
        float overlapBoxSize,
        float originBlockerSize,
        bool originBlockerUseTrigger,
        Assets.Scripts.Netcode.NetworkBombFx kickPresenter = null)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
        if ((!CanBeKicked && !CanBeKickedEarly) || direction == Vector2.zero)
        {
            TraceKickDiagnostic("kick_rejected", "unavailable_or_zero_direction", direction);
            return false;
        }

        kickDirection = direction.normalized;
        kickTileSize = tileSize;

        kickObstacleMask = obstacleMask | LayerMask.GetMask("Enemy");
        kickDestructibleTilemap = destructibleTilemap;

        kickBlockMoveMask = blockMoveMask;
        kickOverlapBoxSize = Mathf.Clamp(overlapBoxSize, 0.1f, 1.5f);
        kickOriginBlockerSize = Mathf.Clamp(originBlockerSize, 0.2f, 1.2f);
        kickOriginBlockerUseTrigger = originBlockerUseTrigger;

        Vector2 origin = SnapToGrid(rb.position, tileSize);
        Vector2 next = origin + kickDirection * kickTileSize;


        if (IsKickBlocked(next))
        {
            TraceKickDiagnostic("kick_rejected", "destination_tile_blocked", direction);
            return false;
        }

        if (IsKickBlockedByCharacterOnImmediateExit(origin, next))
        {
            TraceKickDiagnostic("kick_rejected", "character_blocks_exit", direction);
            return false;
        }

        if (IsBlockedByMaskAtWorld(next, kickBlockMoveMask, kickOverlapBoxSize))
        {
            TraceKickDiagnostic("kick_rejected", "destination_overlap_blocked", direction);
            return false;
        }

        currentTileCenter = origin;
        lastPos = origin;

        rb.position = origin;
        transform.position = origin;

        if (kickRoutine != null)
            StopCoroutine(kickRoutine);

        StopMagnetMovement();

        isKicked = true;
        WasMovedByKickOrPunch = true;

        diagnosticKickBeganAt = Time.realtimeSinceStartupAsDouble;
        TraceKickDiagnostic("kick_accepted", "speed=" + kickSpeed, direction);
        networkKickPresenter = Assets.Scripts.Netcode.NetSync.IsServer && kickPresenter != null &&
            kickPresenter.isServer && kickPresenter.netId != 0 ? kickPresenter : null;
        networkKickFirstSegment = true; networkKickReported = false;
        kickRoutine = StartCoroutine(KickRoutineFixed());

        return true;
    }

    void EndNetworkKickPresentation(Vector2 position)
    {
        if (Assets.Scripts.Netcode.NetSync.IsServer && networkKickReported)
        {
            if (networkKickPresenter != null) networkKickPresenter.ServerEmitKickMotion(this, position, position, 0, false, false);
            else Assets.Scripts.Netcode.BombermanNetworkManager.SendWorldBombMotion(this,
                Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Kick, position, position, 0, false, false);
        }
        networkKickPresenter = null; networkKickReported = false;
    }

    void TraceKickDiagnostic(string kind, string reason, Vector2 direction)
    {
        if (!GameplayLatencyDiagnostics.Enabled) return;
        if (kind == "kick_rejected")
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextDiagnosticKickReject) return;
            nextDiagnosticKickReject = now + 0.25;
        }
        GameplayLatencyDiagnostics.Kick(this, kind, reason, direction);
    }

    private IEnumerator KickRoutineFixed()
    {
        bool diagnosticFirstMotion = false;
        Vector2 diagnosticOrigin = rb.position;
        Vector2? turnedAt = null; // Where a fused rubber bomb of a run leaves a twin once it is gone from there.
        while (true)
        {
            if (HasExploded || !isKicked)
                break;

            bool crossedRoom1Seam = StageAssets.Stage32Room1VerticalWrap.TryWrapBombStep(
                currentTileCenter,
                kickDirection,
                out Vector2 next);

            if (!crossedRoom1Seam)
                next = currentTileCenter + kickDirection * kickTileSize;

            if (TileHasCharacter(next, LayerMask.GetMask("Player", "Enemy")))
            {
                if (IsRubberBomb)
                {
                    RogueCombat.Bounce(Rogue?.blast, next);
                    kickDirection = -kickDirection;

                    Vector2 back = currentTileCenter + kickDirection * kickTileSize;

                    if (TileHasCharacter(back, LayerMask.GetMask("Player", "Enemy")))
                        break;

                    if (IsKickBlocked(back))
                        break;

                    TryPlayKickSfx_StopOthers(GetKickBounceClip(), bounceSfxVolume);
                    turnedAt = currentTileCenter;
                    continue;
                }

                StunByPowerKick(next);
                break;
            }

            if (IsKickBlocked(next))
            {
                bool handledByIndestructibleKickHandler = TryHandleIndestructibleKickBounce(
                    next,
                    out AudioClip handledBounceSfx,
                    out float handledBounceSfxVolume);

                if (handledByIndestructibleKickHandler || IsRubberBomb)
                {
                    kickDirection = -kickDirection;

                    Vector2 back = currentTileCenter + kickDirection * kickTileSize;

                    if (IsKickBlocked(back))
                        break;

                    if (TileHasCharacter(back, LayerMask.GetMask("Player", "Enemy")))
                        break;

                    if (handledByIndestructibleKickHandler && IsBlockedByMaskAtWorld(back, kickBlockMoveMask, kickOverlapBoxSize))
                        break;

                    AudioClip bounceClip = handledBounceSfx != null ? handledBounceSfx : GetKickBounceClip();
                    float bounceVolume = handledBounceSfx != null ? handledBounceSfxVolume : bounceSfxVolume;
                    TryPlayKickSfx_StopOthers(bounceClip, bounceVolume);
                    turnedAt = currentTileCenter;
                    continue;
                }

                break;
            }

            if (IsBlockedByMaskAtWorld(next, kickBlockMoveMask, kickOverlapBoxSize))
            {
                if (IsRubberBomb)
                {
                    kickDirection = -kickDirection;

                    Vector2 back = currentTileCenter + kickDirection * kickTileSize;

                    if (IsKickBlocked(back))
                        break;

                    if (TileHasCharacter(back, LayerMask.GetMask("Player", "Enemy")))
                        break;

                    if (IsBlockedByMaskAtWorld(back, kickBlockMoveMask, kickOverlapBoxSize))
                        break;

                    TryPlayKickSfx_StopOthers(GetKickBounceClip(), bounceSfxVolume);
                    turnedAt = currentTileCenter;
                    continue;
                }

                break;
            }

            if (crossedRoom1Seam)
            {
                TeleportTo(next);
                DestroyPickupsAtWorld(next);
                continue;
            }

            TryAttachKickPushedSkullAtWorld(next, kickDirection, currentTileCenter);

            EnsureKickOriginBlocker(currentTileCenter, kickOriginBlockerSize, kickOriginBlockerUseTrigger);

            float travelTime = kickTileSize / Mathf.Max(0.0001f, kickSpeed);
            float elapsed = 0f;
            Vector2 start = currentTileCenter;
            float networkDuration = Mathf.Ceil(travelTime / Time.fixedDeltaTime) * Time.fixedDeltaTime;
            if (networkKickPresenter != null)
            {
                networkKickPresenter.ServerEmitKickMotion(this, start, next, networkDuration, true, networkKickFirstSegment);
                networkKickReported = true;
            }
            else networkKickReported = Assets.Scripts.Netcode.BombermanNetworkManager.SendWorldBombMotion(this,
                Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Kick, start, next, networkDuration, true, networkKickFirstSegment);
            networkKickFirstSegment = false;
            StartKickPushedSkullSegment(start);

            bool cancelAndReturn = false;

            while (elapsed < travelTime)
            {
                if (HasExploded || !isKicked)
                {
                    RemoveKickOriginBlocker();
                    break;
                }

                if (IsBlockedByMaskAtWorld(next, kickBlockMoveMask, kickOverlapBoxSize))
                {
                    cancelAndReturn = true;
                    break;
                }

                elapsed += Time.fixedDeltaTime;

                float a = Mathf.Clamp01(elapsed / travelTime);
                Vector2 pos = Vector2.Lerp(start, next, a);

                lastPos = pos;
                rb.MovePosition(pos);
                UpdateKickPushedSkullSegment(start, a);
                DestroyPickupsAtWorld(pos);

                yield return waitFixed;
                if (!diagnosticFirstMotion && GameplayLatencyDiagnostics.Enabled && ((Vector2)rb.position - diagnosticOrigin).sqrMagnitude > 0.0001f)
                {
                    var entry = GameplayLatencyDiagnostics.For("kick_first_physics_motion", bomb: this);
                    entry.durationMs = (Time.realtimeSinceStartupAsDouble - diagnosticKickBeganAt) * 1000;
                    GameplayLatencyDiagnostics.Write(entry);
                    diagnosticFirstMotion = true;
                }
            }

            if (HasExploded || !isKicked)
                break;

            if (cancelAndReturn)
            {
                rb.position = start;
                transform.position = start;
                lastPos = start;
                currentTileCenter = start;
                FinishKickPushedSkull(start);

                RemoveKickOriginBlocker();

                if (IsRubberBomb)
                {
                    kickDirection = -kickDirection;
                    TryPlayKickSfx_StopOthers(GetKickBounceClip(), bounceSfxVolume);
                    turnedAt = start;
                    continue;
                }

                if (TileHasCharacter(next, LayerMask.GetMask("Player", "Enemy"))) StunByPowerKick(next);

                break;
            }

            if (IsBlockedByMaskAtWorld(next, kickBlockMoveMask, kickOverlapBoxSize))
            {
                rb.position = start;
                transform.position = start;
                lastPos = start;
                currentTileCenter = start;
                FinishKickPushedSkull(start);

                RemoveKickOriginBlocker();

                if (IsRubberBomb)
                {
                    kickDirection = -kickDirection;
                    TryPlayKickSfx_StopOthers(GetKickBounceClip(), bounceSfxVolume);
                    turnedAt = start;
                    continue;
                }

                if (TileHasCharacter(next, LayerMask.GetMask("Player", "Enemy"))) StunByPowerKick(next);

                break;
            }

            RemoveKickOriginBlocker();

            currentTileCenter = next;
            lastPos = next;

            rb.position = next;
            transform.position = next;
            UpdateKickPushedSkullSegment(start, 1f);

            DestroyPickupsAtWorld(next);

            if (turnedAt is { } place && IsRubberBomb && Rogue != null && owner && !HasExploded) owner.LeaveRogueTwin(this, place);
            turnedAt = null;

            if (owner != null)
                owner.NotifyBombAt(next, gameObject);
        }

        rb.position = currentTileCenter;
        transform.position = currentTileCenter;
        lastPos = currentTileCenter;
        FinishKickPushedSkull(currentTileCenter);

        bool stoppedByObstacle = isKicked && !HasExploded;
        EndNetworkKickPresentation(currentTileCenter);
        TraceKickDiagnostic("kick_stopped", "routine_end", kickDirection);
        isKicked = false;
        kickRoutine = null;

        if (anim != null)
        {
            anim.SetFrozen(false);
            anim.RefreshFrame();
        }

        if (stoppedByObstacle)
            TryDominoKick();
    }

    // Battle Mode Domino rule: this bomb stops where it hit a resting bomb and that bomb rolls on in the same
    // direction (and so on down a line). Runs only where kicks are simulated (offline/server); clients see the
    // chained bomb through its approved kick motion.
    public static bool DominoEnabled => SaveSystem.GetBattleModeDomino() &&
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("BattleMode_", System.StringComparison.OrdinalIgnoreCase);

    void TryDominoKick()
    {
        if (IsRubberBomb || kickDirection == Vector2.zero || kickTileSize <= 0f || !DominoEnabled)
            return;
        Bomb target = FindDominoTarget(currentTileCenter + kickDirection * kickTileSize, kickTileSize);
        if (target == null)
            return;
        target.StartKick(kickDirection, kickTileSize, kickObstacleMask, kickDestructibleTilemap, kickBlockMoveMask,
            kickOverlapBoxSize, kickOriginBlockerSize, kickOriginBlockerUseTrigger);
    }

    Bomb FindDominoTarget(Vector2 cell, float tileSize)
    {
        var hits = Physics2D.OverlapBoxAll(cell, Vector2.one * (tileSize * 0.6f), 0f, LayerMask.GetMask("Bomb"));
        foreach (var hit in hits)
        {
            if (hit == null) continue;
            var bomb = hit.GetComponentInParent<Bomb>();
            if (bomb == null || bomb == this || bomb.HasExploded || bomb.IsBeingKicked || bomb.IsBeingPunched ||
                bomb.IsBeingHeldByPowerGlove || bomb.IsBeingMagnetPulled)
                continue;
            if (Vector2.Distance(SnapToGrid(bomb.transform.position, tileSize), cell) > tileSize * 0.1f)
                continue;
            return bomb;
        }
        return null;
    }

    public void StopKickAndSnapToGrid(float tileSize, Vector2? snapWorldPosOverride = null)
    {
        if (HasExploded)
            return;

        if (!isKicked)
            return;

        TraceKickDiagnostic("kick_stopped", "stop_and_snap", kickDirection);
        tileSize = Mathf.Max(0.0001f, tileSize);

        if (kickRoutine != null)
        {
            StopCoroutine(kickRoutine);
            kickRoutine = null;
        }

        RemoveKickOriginBlocker();

        isKicked = false;

        Vector2 cur = snapWorldPosOverride ?? (rb != null ? rb.position : (Vector2)transform.position);
        Vector2 snapped = SnapToGrid(cur, tileSize);

        currentTileCenter = snapped;
        lastPos = snapped;

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.position = snapped;
        }

        transform.position = snapped;
        EndNetworkKickPresentation(snapped);
        FinishKickPushedSkull(snapped);

        if (anim != null)
        {
            anim.SetFrozen(false);
            anim.RefreshFrame();
        }

        RecalculateCharactersInsideAt(snapped);
        if (bombCollider != null)
            bombCollider.isTrigger = charactersInside.Count > 0;
    }

    private void StopKickAndSnapToExplosionTile(Collider2D explosionCollider, float tileSize)
    {
        Vector2 hitWorldPos = rb != null ? rb.position : (Vector2)transform.position;

        if (explosionCollider != null)
        {
            BombExplosion explosion =
                explosionCollider.GetComponent<BombExplosion>() ??
                explosionCollider.GetComponentInParent<BombExplosion>() ??
                explosionCollider.GetComponentInChildren<BombExplosion>();

            hitWorldPos = explosion != null
                ? (Vector2)explosion.transform.position
                : (Vector2)explosionCollider.bounds.center;
        }

        StopKickAndSnapToGrid(tileSize, hitWorldPos);
    }

    public bool SinkVisualActive { get; private set; }
    public void BeginSinkVisual() => SinkVisualActive = true;

    public void MarkAsExploded()
    {
        HasExploded = true;
        SetAirborneColliderSuppressed(false);
        StopKickPunchMagnetRoutines();

        isKicked = false;
        isPunched = false;

        if (fuseRoutine != null)
        {
            StopCoroutine(fuseRoutine);
            fuseRoutine = null;
        }

        RemoveMagnetOriginBlocker();
        RemoveKickOriginBlocker();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        // Online: só o host resolve colisões/chain reaction da bomba.
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return;

        if (HasExploded)
            return;

        int layer = other.gameObject.layer;

        if (layer == LayerMask.NameToLayer("Explosion"))
        {
            LogBombEscape(
                $"OnTriggerEnter EXPLOSION other:{other.name} " +
                $"isControlBomb:{IsControlBomb} isPunched:{isPunched} isKicked:{isKicked}");

            if (IsControlBomb && isPunched)
                return;

            if (isKicked)
                StopKickAndSnapToExplosionTile(other, kickTileSize);

            if (owner != null)
                owner.ExplodeBombChained(gameObject, other.transform.position);

            return;
        }

        if (!IsCharacterLayer(layer))
            return;

        int before = charactersInside.Count;
        bool wasTrigger = bombCollider != null && bombCollider.isTrigger;

        if (IsCharacterStillOccupyingBomb(other, rb != null ? rb.position : (Vector2)transform.position))
            charactersInside.Add(other);

        if (bombCollider != null && charactersInside.Count > 0)
            bombCollider.isTrigger = true;

        LogBombEscape(
            $"OnTriggerEnter CHAR other:{other.name} layer:{LayerMask.LayerToName(layer)} " +
            $"beforeCount:{before} afterCount:{charactersInside.Count} " +
            $"wasTrigger:{wasTrigger} nowTrigger:{(bombCollider != null && bombCollider.isTrigger)} " +
            $"bombPos:{transform.position} otherPos:{other.transform.position}");
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return;

        if (HasExploded || isKicked || isPunched)
            return;

        if (other == null)
            return;

        int layer = other.gameObject.layer;
        if (!IsCharacterLayer(layer))
            return;

        int before = charactersInside.Count;
        bool wasTrigger = bombCollider != null && bombCollider.isTrigger;

        charactersInside.Remove(other);

        Vector2 bombPos = rb != null ? rb.position : (Vector2)transform.position;

        RecalculateCharactersInsideAt(bombPos);

        bool stillOccupying = charactersInside.Contains(other);

        if (bombCollider != null)
            bombCollider.isTrigger = charactersInside.Count > 0;

        LogBombEscape(
            $"OnTriggerExit CHAR other:{other.name} layer:{LayerMask.LayerToName(layer)} " +
            $"beforeCount:{before} afterRecalcCount:{charactersInside.Count} " +
            $"wasTrigger:{wasTrigger} nowTrigger:{(bombCollider != null && bombCollider.isTrigger)} " +
            $"bombPos:{bombPos} otherPos:{other.transform.position} stillOccupying:{stillOccupying}");

        if (charactersInside.Count == 0)
        {
            LogBombEscape(
                $"Bomb became SOLID at bombPos:{bombPos}. " +
                $"This is only valid if no player/enemy is still physically overlapping the bomb.",
                verbose: false);
        }
    }

    public float RemainingFuseSeconds
    {
        get
        {
            if (HasExploded) return 0f;

            float now = fusePaused ? fusePauseStartedAt : Time.time;
            float elapsed = now - PlacedTime;
            return Mathf.Max(0f, FuseSeconds - elapsed);
        }
    }

    public void SetFuseSeconds(float fuseSeconds)
    {
        FuseSeconds = Mathf.Max(0.01f, fuseSeconds);
    }

    public bool StartMagnetPull(
        Vector2 directionToMagnet,
        float tileSize,
        int steps,
        LayerMask obstacleMask,
        Tilemap destructibleTilemap,
        float speedMultiplier)
    {
        LayerMask defaultBlockMoveMask = LayerMask.GetMask("Player", "Stage", "Bomb", "Enemy", "Louie");
        return StartMagnetPull(
            directionToMagnet,
            tileSize,
            steps,
            obstacleMask,
            destructibleTilemap,
            speedMultiplier,
            defaultBlockMoveMask,
            0.60f,
            0.90f,
            false);
    }

    public bool StartMagnetPull(
        Vector2 directionToMagnet,
        float tileSize,
        int steps,
        LayerMask obstacleMask,
        Tilemap destructibleTilemap,
        float speedMultiplier,
        LayerMask blockMoveMask,
        float overlapBoxSize,
        float originBlockerSize,
        bool originBlockerUseTrigger,
        bool searchMovement = false)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
        if (IsBlockedFromMagnetMovement || (!searchMovement && TryGetComponent<SearchBomb>(out _) && !TryGetComponent<MagnetBomb>(out _)))
            return false;

        if (!searchMovement)
            StopMagnetMovement();
        else if (magnetRoutine != null)
        {
            StopCoroutine(magnetRoutine);
            magnetRoutine = null;
        }
        RemoveMagnetOriginBlocker();
        BindNetworkBombMotion(null, searchMovement ? Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Search : Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Magnet);

        magnetSpeedMultiplier = Mathf.Max(0.05f, speedMultiplier);

        kickDirection = directionToMagnet.normalized;
        kickTileSize = tileSize;

        kickObstacleMask = obstacleMask | LayerMask.GetMask("Enemy", "Player", "Louie");
        kickDestructibleTilemap = destructibleTilemap;

        ResolveIndestructibleTilemapIfNeeded();

        Vector2 origin = SnapToGrid(rb.position, tileSize);
        Vector2 next = origin + kickDirection * kickTileSize;

        if (IsMagnetTileBlocked(next, blockMoveMask, overlapBoxSize))
            return false;

        currentTileCenter = origin;
        lastPos = origin;

        rb.position = origin;
        transform.position = origin;

        if (!searchMovement)
            TryPlayBombSfx_NoOverlap(magnetPullSfx, magnetPullSfxVolume);

        magnetRoutine = StartCoroutine(MagnetPullRoutineFixed(
            steps,
            magnetSpeedMultiplier,
            blockMoveMask,
            Mathf.Clamp(overlapBoxSize, 0.1f, 1.5f),
            Mathf.Clamp(originBlockerSize, 0.2f, 1.2f),
            originBlockerUseTrigger,
            searchMovement));

        return true;
    }

    private IEnumerator MagnetPullRoutineFixed(
        int steps,
        float speedMultiplier,
        LayerMask blockMoveMask,
        float overlapBoxSize,
        float originBlockerSize,
        bool originBlockerUseTrigger,
        bool searchMovement)
    {
        float mult = Mathf.Max(0.05f, speedMultiplier);
        int remainingSteps = Mathf.Max(0, steps);

        while (true)
        {
            if (HasExploded)
                break;

            if (IsBlockedFromMagnetMovement)
                break;

            if (searchMovement)
            {
                if (remainingSteps-- <= 0)
                    break;
            }
            else if (remainingSteps > 0 && remainingSteps-- == 0)
                break;

            Vector2 start = currentTileCenter;
            Vector2 next = currentTileCenter + kickDirection * kickTileSize;

            if (IsMagnetTileBlocked(next, blockMoveMask, overlapBoxSize))
                break;

            EnsureMagnetOriginBlocker(start, originBlockerSize, originBlockerUseTrigger);

            float baseSpeed = Mathf.Max(0.0001f, magnetPullSpeed);
            float speed = Mathf.Max(0.0001f, baseSpeed * mult);

            float travelTime = kickTileSize / speed;
            ReportNetworkBombMotion(start, next, Mathf.Ceil(travelTime / Time.fixedDeltaTime) * Time.fixedDeltaTime);
            float elapsed = 0f;
            bool cancelAndReturn = false;
            bool externalMovementInterrupted = false;

            while (elapsed < travelTime)
            {
                if (HasExploded)
                {
                    RemoveMagnetOriginBlocker();
                    yield break;
                }

                if (IsBlockedFromMagnetMovement)
                {
                    externalMovementInterrupted = true;
                    break;
                }

                // On its way to an enemy that comes closer it goes on. Jumping back to the last tile was the wrong way.
                if (IsMagnetTileBlocked(next, blockMoveMask, overlapBoxSize, searchMovement && !SearchBomb.FollowsTrail))
                {
                    cancelAndReturn = true;
                    break;
                }

                elapsed += Time.fixedDeltaTime;

                float a = Mathf.Clamp01(elapsed / travelTime);
                Vector2 pos = Vector2.Lerp(start, next, a);

                lastPos = pos;
                rb.MovePosition(pos);

                yield return waitFixed;
            }

            if (externalMovementInterrupted)
                break;

            if (cancelAndReturn)
            {
                rb.position = start;
                transform.position = start;
                lastPos = start;
                currentTileCenter = start;

                RemoveMagnetOriginBlocker();
                break;
            }

            if (IsMagnetTileBlocked(next, blockMoveMask, overlapBoxSize, searchMovement && !SearchBomb.FollowsTrail))
            {
                rb.position = start;
                transform.position = start;
                lastPos = start;
                currentTileCenter = start;

                RemoveMagnetOriginBlocker();
                break;
            }

            RemoveMagnetOriginBlocker();

            currentTileCenter = next;
            lastPos = next;

            rb.position = next;
            transform.position = next;

            if (owner != null)
                owner.NotifyBombAt(next, gameObject);
        }

        RemoveMagnetOriginBlocker();
        EndNetworkBombMotion(currentTileCenter);

        rb.position = currentTileCenter;
        transform.position = currentTileCenter;
        lastPos = currentTileCenter;

        if (anim != null)
        {
            anim.SetFrozen(false);
            anim.RefreshFrame();
        }

        magnetRoutine = null;
    }

    private void SuspendSearchPursuit()
    {
        if (TryGetComponent<SearchBomb>(out var searchBomb))
            searchBomb.SuspendPursuit();
    }

    public bool CanSearchMoveTo(Vector2 worldCenter, float tileSize)
    {
        kickTileSize = tileSize;
        kickDestructibleTilemap = owner != null ? owner.destructibleTiles : null;
        ResolveIndestructibleTilemapIfNeeded();
        // Bounds commonly come from the indestructible wall map. Its empty
        // interior cells are walkable; requiring a painted wall rejects them.
        if (stageBoundsTilemap != null && !stageBoundsTilemap.cellBounds.Contains(stageBoundsTilemap.WorldToCell(worldCenter)))
            return false;
        return !IsMagnetTileBlocked(worldCenter, LayerMask.GetMask("Stage", "Bomb", "Player", "Enemy", "Louie"), 0.6f);
    }

    private bool IsMagnetTileBlocked(Vector2 worldCenter, LayerMask mask, float boxSize, bool besidesFoes = false)
    {
        if (TryGetComponent<SearchBomb>(out _) ? TileHasSomebody(worldCenter, besidesFoes) : TileHasCharacter(worldCenter, LayerMask.GetMask("Player", "Enemy")))
            return true;
        if (besidesFoes)
            mask &= ~LayerMask.GetMask("Enemy");

        if (IsLouieAt(worldCenter, boxSize))
            return true;

        if (HasItemPickupAt(worldCenter, boxSize))
            return true;

        if (HasBlockingBombAtWorld(worldCenter, boxSize))
            return true;

        if (kickDestructibleTilemap != null)
        {
            Vector3Int cell = kickDestructibleTilemap.WorldToCell(worldCenter);
            if (kickDestructibleTilemap.GetTile(cell) != null)
                return true;
        }

        if (HasIndestructibleAt(worldCenter))
            return true;

        if (IsBlockedByMaskAtWorld(worldCenter, mask, boxSize))
            return true;

        return false;
    }

    private bool IsLouieAt(Vector2 worldCenter, float boxSize)
    {
        int louieMask = LayerMask.GetMask("Louie");
        if (louieMask == 0)
            return false;

        Vector2 size = Vector2.one * (kickTileSize * Mathf.Max(0.1f, boxSize));
        Collider2D[] hits = Physics2D.OverlapBoxAll(worldCenter, size, 0f, louieMask);

        if (hits == null || hits.Length == 0)
            return false;

        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit == null)
                continue;

            if (hit.gameObject == gameObject)
                continue;

            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;

            return true;
        }

        return false;
    }

    private bool HasItemPickupAt(Vector2 worldCenter, float boxSize)
    {
        Vector2 size = Vector2.one * (kickTileSize * Mathf.Max(0.1f, boxSize));
        Collider2D[] hits = Physics2D.OverlapBoxAll(worldCenter, size, 0f);

        if (hits == null || hits.Length == 0)
            return false;

        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit == null)
                continue;

            if (hit.gameObject == gameObject)
                continue;

            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;

            var pickup = hit.GetComponent<ItemPickup>() ?? hit.GetComponentInParent<ItemPickup>();
            if (pickup != null)
                return true;
        }

        return false;
    }

    private bool IsBlockedByMaskAtWorld(Vector2 worldCenter, LayerMask mask, float boxSize)
    {
        ResolveIndestructibleTilemapIfNeeded();

        Vector2 size = Vector2.one * (kickTileSize * Mathf.Max(0.1f, boxSize));

        Collider2D[] hits = Physics2D.OverlapBoxAll(worldCenter, size, 0f, mask);
        if (hits != null && hits.Length > 0)
        {
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h == null) continue;
                if (h.gameObject == gameObject) continue;

                if (h.transform.IsChildOf(transform))
                    continue;

                if (h.gameObject.name == "KickBombOriginBlocker" || h.gameObject.name == "MagnetBombOriginBlocker")
                    continue;

                Bomb blockingBomb = h.GetComponent<Bomb>() ?? h.GetComponentInParent<Bomb>();
                if (blockingBomb != null &&
                    blockingBomb != this &&
                    blockingBomb.IsBeingKicked)
                {
                    return true;
                }

                if (h.isTrigger) continue;

                return true;
            }
        }

        if (stageMask != 0)
        {
            Collider2D[] stageHits = Physics2D.OverlapBoxAll(worldCenter, size, 0f, stageMask);
            if (stageHits != null && stageHits.Length > 0)
            {
                for (int i = 0; i < stageHits.Length; i++)
                {
                    var h = stageHits[i];
                    if (h == null) continue;
                    if (h.gameObject == gameObject) continue;
                    if (h.isTrigger) continue;

                    bool isBlockTag = h.CompareTag(TagDestructibles);

                    if (isBlockTag)
                        return true;
                }
            }
        }

        if (kickDestructibleTilemap != null)
        {
            Vector3Int dCell = kickDestructibleTilemap.WorldToCell(worldCenter);
            if (kickDestructibleTilemap.GetTile(dCell) != null)
                return true;
        }

        if (HasIndestructibleAt(worldCenter))
            return true;

        return false;
    }

    private bool HasBlockingBombAtWorld(Vector2 worldCenter, float boxSize)
    {
        int bombLayer = LayerMask.NameToLayer("Bomb");
        if (bombLayer < 0)
            return false;

        Vector2 size = Vector2.one * (kickTileSize * Mathf.Max(0.1f, boxSize));

        var filter = new ContactFilter2D
        {
            useLayerMask = true,
            useTriggers = true
        };
        filter.SetLayerMask(1 << bombLayer);

        int count = Physics2D.OverlapBox(worldCenter, size, 0f, filter, magnetBlockCheckBuffer);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = magnetBlockCheckBuffer[i];
            magnetBlockCheckBuffer[i] = null;

            if (hit == null)
                continue;

            GameObject hitObject = hit.attachedRigidbody != null
                ? hit.attachedRigidbody.gameObject
                : hit.gameObject;

            if (hitObject == null || hitObject == gameObject)
                continue;

            if (hitObject.transform.IsChildOf(transform))
                continue;

            return true;
        }

        return false;
    }

    private void EnsureMagnetOriginBlocker(Vector2 worldCenter, float size, bool useTrigger)
    {
        if (magnetOriginBlocker == null)
        {
            magnetOriginBlocker = new GameObject("MagnetBombOriginBlocker");
            magnetOriginBlocker.transform.SetParent(transform, worldPositionStays: true);

            int sLayer = LayerMask.NameToLayer("Stage");
            if (sLayer >= 0)
                magnetOriginBlocker.layer = sLayer;

            var col = magnetOriginBlocker.AddComponent<BoxCollider2D>();
            col.isTrigger = useTrigger;
            col.size = Vector2.one * Mathf.Max(0.01f, size);
        }
        else
        {
            if (magnetOriginBlocker.TryGetComponent<BoxCollider2D>(out var col))
            {
                col.isTrigger = useTrigger;
                col.size = Vector2.one * Mathf.Max(0.01f, size);
            }
        }

        magnetOriginBlocker.transform.position = new Vector3(worldCenter.x, worldCenter.y, transform.position.z);
    }

    private void RemoveMagnetOriginBlocker()
    {
        if (magnetOriginBlocker == null)
            return;

        Destroy(magnetOriginBlocker);
        magnetOriginBlocker = null;
    }

    private void EnsureKickOriginBlocker(Vector2 worldCenter, float size, bool useTrigger)
    {
        if (kickOriginBlocker == null)
        {
            kickOriginBlocker = new GameObject("KickBombOriginBlocker");
            kickOriginBlocker.transform.SetParent(transform, worldPositionStays: true);

            int sLayer = LayerMask.NameToLayer("Stage");
            if (sLayer >= 0)
                kickOriginBlocker.layer = sLayer;

            var col = kickOriginBlocker.AddComponent<BoxCollider2D>();
            col.isTrigger = useTrigger;
            col.size = Vector2.one * Mathf.Max(0.01f, size);
        }
        else
        {
            if (kickOriginBlocker.TryGetComponent<BoxCollider2D>(out var col))
            {
                col.isTrigger = useTrigger;
                col.size = Vector2.one * Mathf.Max(0.01f, size);
            }
        }

        kickOriginBlocker.transform.position = new Vector3(worldCenter.x, worldCenter.y, transform.position.z);
    }

    private void RemoveKickOriginBlocker()
    {
        if (kickOriginBlocker == null)
            return;

        Destroy(kickOriginBlocker);
        kickOriginBlocker = null;
    }

    public void EnsureMinRemainingFuse(float minSeconds)
    {
        if (HasExploded)
            return;

        float min = Mathf.Max(0f, minSeconds);

        float remaining = RemainingFuseSeconds;
        if (remaining >= min)
            return;

        FuseSeconds += (min - remaining);
    }

    public void LockWorldPosition(Vector2 worldPos)
    {
        worldPos.x = Mathf.Round(worldPos.x);
        worldPos.y = Mathf.Round(worldPos.y);

        lockWorldPosActive = true;
        lockWorldPos = worldPos;

        currentTileCenter = worldPos;
        lastPos = worldPos;

        if (rb != null)
        {
            rb.position = worldPos;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }

        transform.position = worldPos;
    }

    private static Vector2 SnapToGrid(Vector2 worldPos, float tileSize)
    {
        worldPos.x = Mathf.Round(worldPos.x / tileSize) * tileSize;
        worldPos.y = Mathf.Round(worldPos.y / tileSize) * tileSize;
        return worldPos;
    }

    private bool HasIndestructibleAt(Vector2 worldPos)
    {
        ResolveIndestructibleTilemapIfNeeded();

        if (indestructibleTilemap == null)
            return false;

        Vector3Int cell = indestructibleTilemap.WorldToCell(worldPos);
        return indestructibleTilemap.GetTile(cell) != null;
    }

    private bool IsHoleCollider(Collider2D c)
    {
        return c != null && c.CompareTag("Hole");
    }

    private bool NotifyOwnerAt(Vector2 pos)
    {
        if (owner == null)
            return false;

        owner.NotifyBombAt(pos, gameObject);

        return HasExploded || this == null || gameObject == null;
    }

    private void TryPlayBombSfx_NoOverlap(AudioClip clip, float volume)
    {
        if (audioSource == null || clip == null)
            return;

        float clipLen = clip.length > 0.001f ? clip.length : 0.10f;

        bool canPlay;

        lock (bombSfxGate)
        {
            float now = Time.time;
            canPlay = now >= bombSfxBlockedUntil;

            if (canPlay)
                bombSfxBlockedUntil = now + clipLen;
        }

        if (!canPlay)
            return;

        GameAudioSettings.PlaySfx(audioSource, clip, volume);
    }

    private void TryPlayKickSfx_StopOthers(AudioClip clip, float volume)
    {
        if (audioSource == null || clip == null)
            return;

        lock (kickSfxGate)
        {
            if (kickSfxCurrentSource != null && kickSfxCurrentSource != audioSource)
                kickSfxCurrentSource.Stop();

            kickSfxCurrentSource = audioSource;
        }

        audioSource.Stop();
        GameAudioSettings.PlaySfx(audioSource, clip, volume);
    }

    private AudioClip GetKickBounceClip()
    {
        if (IsRubberBomb && cachedRubberBounceClip != null)
            return cachedRubberBounceClip;

        return bounceSfx;
    }

    private bool airborneColliderSuppressed;
    private bool airbornePrevColliderEnabled;

    private void SetAirborneColliderSuppressed(bool suppressed)
    {
        if (bombCollider == null)
            return;

        if (suppressed)
        {
            if (airborneColliderSuppressed)
                return;

            airbornePrevColliderEnabled = bombCollider.enabled;
            bombCollider.enabled = false;
            airborneColliderSuppressed = true;
            return;
        }

        if (!airborneColliderSuppressed)
            return;

        bombCollider.enabled = airbornePrevColliderEnabled;
        airborneColliderSuppressed = false;
    }

    private void DestroyPickupsAtWorld(Vector2 worldCenter)
    {
        DestroyPickupsAtWorld(worldCenter, kickDirection);
    }

    /// <summary>
    /// Applies the moving-bomb item impact rules at the current movement position.
    /// This is shared by kicked bombs and stage-driven movement such as conveyors.
    /// </summary>
    public void DestroyPickupsFromMovingBombImpact(Vector2 worldCenter, Vector2 impactDirection)
    {
        DestroyPickupsAtWorld(worldCenter, impactDirection);
    }

    private void DestroyPickupsAtWorld(Vector2 worldCenter, Vector2 impactDirection)
    {
        Vector2 size = Vector2.one * (kickTileSize * 0.45f);
        Collider2D[] hits = Physics2D.OverlapBoxAll(worldCenter, size, 0f);

        if (hits == null || hits.Length == 0)
            return;

        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit == null)
                continue;

            var pickup = hit.GetComponent<ItemPickup>();
            if (pickup == null)
                pickup = hit.GetComponentInParent<ItemPickup>();

            if (pickup == null)
                continue;

            if (TryAttachKickPushedSkull(pickup, impactDirection, worldCenter))
                continue;

            if (pickup.TryBounceSkull(impactDirection, kickTileSize, bombCollider))
                continue;

            pickup.DestroyFromMovingBombImpact();
        }
    }

    private bool TryHandleIndestructibleKickBounce(
        Vector2 blockedWorldPos,
        out AudioClip bounceSfx,
        out float bounceSfxVolume)
    {
        bounceSfx = null;
        bounceSfxVolume = 1f;

        ResolveIndestructibleTilemapIfNeeded();

        if (indestructibleTilemap == null)
            return false;

        Vector3Int blockedCell = indestructibleTilemap.WorldToCell(blockedWorldPos);
        TileBase blockedTile = indestructibleTilemap.GetTile(blockedCell);
        if (blockedTile == null)
            return false;

        EnsureKickedBombHandlers();
        if (kickIndestructibleHandlers == null || kickIndestructibleHandlers.Length == 0)
            return false;

        for (int i = 0; i < kickIndestructibleHandlers.Length; i++)
        {
            var handler = kickIndestructibleHandlers[i];
            if (handler == null)
                continue;

            if (handler.TryHandleKickedBombBlocked(
                    this,
                    currentTileCenter,
                    blockedWorldPos,
                    kickDirection,
                    indestructibleTilemap,
                    blockedCell,
                    blockedTile,
                    out AudioClip handledBounceSfx,
                    out float handledBounceSfxVolume))
            {
                bounceSfx = handledBounceSfx;
                bounceSfxVolume = Mathf.Clamp01(handledBounceSfxVolume);
                return true;
            }
        }

        return false;
    }

    private void EnsureKickedBombHandlers()
    {
        if (kickIndestructibleHandlers != null && kickIndestructibleHandlers.Length > 0)
            return;

        MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude);
        if (behaviours == null || behaviours.Length == 0)
        {
            kickIndestructibleHandlers = System.Array.Empty<IIndestructibleKickedBombHandler>();
            return;
        }

        var handlers = new System.Collections.Generic.List<IIndestructibleKickedBombHandler>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is IIndestructibleKickedBombHandler handler)
                handlers.Add(handler);
        }

        kickIndestructibleHandlers = handlers.Count > 0
            ? handlers.ToArray()
            : System.Array.Empty<IIndestructibleKickedBombHandler>();
    }

    private bool TryAttachKickPushedSkull(ItemPickup pickup, Vector2 impactDirection, Vector2 bombWorldCenter)
    {
        if (pickup == null || pickup.type != ItemType.Skull)
            return false;

        if (!kickPushedSkulls.Contains(pickup))
            kickPushedSkulls.Add(pickup);

        int pushDistanceTiles = GetKickPushedSkullDistanceTiles(pickup);
        return pickup.TryMoveSkullInFrontOfKickedBomb(
            impactDirection,
            kickTileSize,
            bombCollider,
            bombWorldCenter,
            pushDistanceTiles,
            finishPush: false);
    }

    private bool TryAttachKickPushedSkullAtWorld(Vector2 worldCenter, Vector2 impactDirection, Vector2 bombWorldCenter)
    {
        Vector2 size = Vector2.one * (kickTileSize * 0.45f);
        Collider2D[] hits = Physics2D.OverlapBoxAll(worldCenter, size, 0f);

        if (hits == null || hits.Length == 0)
            return false;

        bool attachedAny = false;

        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit == null)
                continue;

            var pickup = hit.GetComponent<ItemPickup>();
            if (pickup == null)
                pickup = hit.GetComponentInParent<ItemPickup>();

            if (TryAttachKickPushedSkull(pickup, impactDirection, bombWorldCenter))
                attachedAny = true;
        }

        return attachedAny;
    }

    private void StartKickPushedSkullSegment(Vector2 bombSegmentStart)
    {
        if (kickPushedSkulls.Count == 0)
            return;

        for (int i = kickPushedSkulls.Count - 1; i >= 0; i--)
        {
            var skull = kickPushedSkulls[i];
            if (skull == null)
            {
                kickPushedSkulls.RemoveAt(i);
                continue;
            }

            if (!skull.StartKickedBombPushSegment(
                    kickDirection,
                    kickTileSize,
                    bombCollider,
                    bombSegmentStart,
                    i + 1))
            {
                kickPushedSkulls.RemoveAt(i);
            }
        }
    }

    private void UpdateKickPushedSkullSegment(Vector2 bombSegmentStart, float progress)
    {
        if (kickPushedSkulls.Count == 0)
            return;

        for (int i = kickPushedSkulls.Count - 1; i >= 0; i--)
        {
            var skull = kickPushedSkulls[i];
            if (skull == null)
            {
                kickPushedSkulls.RemoveAt(i);
                continue;
            }

            if (!skull.UpdateKickedBombPushSegment(
                    kickDirection,
                    kickTileSize,
                    bombCollider,
                    bombSegmentStart,
                    progress,
                    i + 1))
            {
                kickPushedSkulls.RemoveAt(i);
            }
        }
    }

    private void FinishKickPushedSkull(Vector2 bombWorldCenter)
    {
        if (kickPushedSkulls.Count == 0)
            return;

        for (int i = kickPushedSkulls.Count - 1; i >= 0; i--)
        {
            var skull = kickPushedSkulls[i];
            if (skull == null)
                continue;

            skull.TryMoveSkullInFrontOfKickedBomb(
                kickDirection,
                kickTileSize,
                bombCollider,
                bombWorldCenter,
                i + 1,
                finishPush: true);
        }

        kickPushedSkulls.Clear();
    }

    private int GetKickPushedSkullDistanceTiles(ItemPickup pickup)
    {
        int index = kickPushedSkulls.IndexOf(pickup);
        return Mathf.Max(1, index + 1);
    }

    private bool IsKickBlockedByCharacterOnImmediateExit(Vector2 origin, Vector2 next)
    {
        int charMask = LayerMask.GetMask("Player", "Enemy", "Louie");
        Collider2D[] hits = Physics2D.OverlapBoxAll(next, Vector2.one * (kickTileSize * 0.6f), 0f, charMask);

        if (hits == null || hits.Length == 0)
            return false;

        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit == null)
                continue;

            if (hit.transform == transform || hit.transform.IsChildOf(transform))
                continue;

            Vector2 hitPos = hit.attachedRigidbody != null
                ? hit.attachedRigidbody.position
                : (Vector2)hit.transform.position;

            if (Vector2.Distance(hitPos, origin) <= kickTileSize * 0.2f)
                continue;

            return true;
        }

        return false;
    }

    [Header("Debug Bomb Escape")]
    [SerializeField] private bool debugBombEscape;
    [SerializeField] private bool debugBombEscapeVerbose;

    private void LogBombEscape(string message, bool verbose = false)
    {
        if (!debugBombEscape)
            return;

        if (verbose && !debugBombEscapeVerbose)
            return;

        Debug.Log($"[BombEscape][Bomb:{name}] {message}", this);
    }

    private static bool IsCharacterLayer(int layer)
    {
        int playerLayer = LayerMask.NameToLayer("Player");
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        return layer == playerLayer || layer == enemyLayer;
    }

    private static float GetColliderApproxRadius(Collider2D col)
    {
        if (col == null)
            return 0f;

        Bounds b = col.bounds;
        return Mathf.Max(b.extents.x, b.extents.y);
    }

    private bool IsCharacterStillOccupyingBomb(Collider2D col, Vector2 bombWorldPos)
    {
        if (col == null)
            return false;

        float charRadius = GetColliderApproxRadius(col);
        float allowedDistance = ApproxRadius + charRadius + 0.02f;

        Vector2 closest = col.ClosestPoint(bombWorldPos);
        float dist = Vector2.Distance(closest, bombWorldPos);

        return dist <= allowedDistance;
    }
}
