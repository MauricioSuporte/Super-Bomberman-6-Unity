using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(BombController))]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(AbilitySystem))]
[RequireComponent(typeof(StunReceiver))]
public partial class MovementController : MonoBehaviour, IKillable
{
    [Header("Debug Curva")]
    [SerializeField] private bool debugCurvas;
    [SerializeField] private bool debugCurvasVerbose;
    [SerializeField] private int debugCurvasPlayerId = 1;
    private int _debugLastFixedFrameLogged = -1;

    [Header("Debug Bomb Escape")]
    [SerializeField] private bool debugBombEscape;
    [SerializeField] private bool debugBombEscapeVerbose;

    public event Action<MovementController> Died;

    [Header("SFX")]
    public AudioClip deathSfx;

    [Header("Stats")]
    public float speed = 5f;
    public float tileSize = 1f;
    public LayerMask obstacleMask;
    private int abilitySystemVersion;

    [Header("Normal Game Difficulty")]
    [SerializeField, Min(0)] private int hardCampaignExtraLife;

    [Header("Speed (SB5 Internal)")]
    [SerializeField] private int speedInternal = PlayerPersistentStats.BaseSpeedNormal;
    public int SpeedInternal => speedInternal;
    public int LastingSpeedInternal => hasTemporarySpeedOverride ? temporarySpeedOverrideRestoreInternal : speedInternal;
    private const int ReferenceWalkAnimationFrameCount = 4;
    private const float BaseWalkAnimationFrameTime = 1f / 6f;
    private const float MinWalkAnimationFrameTime = 1f / 10f;
    private const float MaxWalkAnimationFrameTime = 1f / 3f;
    private Coroutine temporarySpeedOverrideRoutine;
    private bool hasTemporarySpeedOverride;
    private int temporarySpeedOverrideRestoreInternal;
    private Coroutine temporarySpeedBlinkRoutine;
    private readonly Dictionary<SpriteRenderer, Color> temporarySpeedBlinkOriginalColors = new();

    [Header("Player Id (only used if tagged Player)")]
    [SerializeField, Range(1, 6)] private int playerId = 1;
    public int PlayerId => playerId;

    [Header("Dual-Input (Zig-Zag / SB1 Style)")]
    [Tooltip("Enable the zig-zag behaviour when two directional buttons are held.")]
    [SerializeField] private bool enableDualInput = true;

    // How far from the middle of an open lane a turn still works, in tiles. What is left, about a fifth of a tile to
    // each side of the middle of a block, is where the player stays against the block instead of sliding around it.
    const float TurnAssistNear = 0.75f;
    // Extra speed used only to finish the lateral alignment while the requested movement keeps its normal speed.
    const float TurnAssistLateralSpeed = 1.75f;

    [Tooltip("Seconds to wait after a switch before the next switch can happen. Prevents rapid toggling on the same tile centre.")]
    [SerializeField, Range(0f, 0.5f)] private float dualInputSwitchCooldown = 0.08f;

    private Vector2 dualPrimary = Vector2.zero;
    private Vector2 dualSecondary = Vector2.zero;
    private float dualSwitchTimer = 0f;

    private Vector2 pendingTurnDirection = Vector2.zero;

    private Vector2 lockedMovementDirection = Vector2.zero;
    private Vector2 pendingSingleTurnDirection = Vector2.zero;

    private bool hasTurnAssistAlignmentTarget;
    private MoveAxis turnAssistTargetAxis = MoveAxis.None;
    private float turnAssistAlignmentCoordinate;

    [Header("Sprites")]
    public AnimatedSpriteRenderer spriteRendererUp;
    public AnimatedSpriteRenderer spriteRendererDown;
    public AnimatedSpriteRenderer spriteRendererLeft;
    public AnimatedSpriteRenderer spriteRendererRight;
    public AnimatedSpriteRenderer spriteRendererDeath;
    public AnimatedSpriteRenderer spriteRendererDeathByExplosion;
    public AnimatedSpriteRenderer spriteRendererEndStage;
    public AnimatedSpriteRenderer spriteRendererCheering;
    public AnimatedSpriteRenderer spriteRendererFall;
    public AnimatedSpriteRenderer spriteRendererCornered;
    public AnimatedSpriteRenderer spriteRendererTimeOver;
    public AnimatedSpriteRenderer spriteRendererBall;

    [Header("Mounted On Louie")]
    public AnimatedSpriteRenderer mountedSpriteUp;
    public AnimatedSpriteRenderer mountedSpriteDown;
    public AnimatedSpriteRenderer mountedSpriteLeft;
    public AnimatedSpriteRenderer mountedSpriteRight;

    [Header("Mounted On Louie - Head Only")]
    [SerializeField] private AnimatedSpriteRenderer headOnlyUp;
    [SerializeField] private AnimatedSpriteRenderer headOnlyDown;
    [SerializeField] private AnimatedSpriteRenderer headOnlyLeft;
    [SerializeField] private AnimatedSpriteRenderer headOnlyRight;

    [Header("Spring Launcher - Looking Up")]
    [SerializeField] private AnimatedSpriteRenderer springLookUpUp;
    [SerializeField] private AnimatedSpriteRenderer springLookUpDown;
    [SerializeField] private AnimatedSpriteRenderer springLookUpLeft;
    [SerializeField] private AnimatedSpriteRenderer springLookUpRight;

    public AnimatedSpriteRenderer SpringLookUpUp => springLookUpUp;
    public AnimatedSpriteRenderer SpringLookUpDown => springLookUpDown;
    public AnimatedSpriteRenderer SpringLookUpLeft => springLookUpLeft;
    public AnimatedSpriteRenderer SpringLookUpRight => springLookUpRight;

    [Header("Mounted On Louie - Use HeadOnly When Mounted (default)")]
    [SerializeField] private bool useHeadOnlyWhenMountedDefault = false;

    private bool useHeadOnlyWhenMountedRuntime;

    [Header("Mounted On Louie - Pink Y Override")]
    public float pinkMountedSpritesLocalY = 1.3f;

    [Header("Contact Damage")]
    public float contactDamageCooldownSeconds = 0.15f;

    [Header("Death Timing")]
    public float deathDisableSeconds = 2f;

    [Header("Death Behavior")]
    public bool checkWinStateOnDeath = true;

    [Header("Hole Death State")]
    [SerializeField] private bool holeDeathInProgress;
    public bool IsHoleDeathInProgress => holeDeathInProgress;

    [Header("Hole Death SFX")]
    [SerializeField] private AudioClip holeDeathSfx;
    [SerializeField, Range(0f, 1f)] private float holeDeathSfxVolume = 1f;

    [Header("Hole Death Visual (Sink + Black)")]
    [SerializeField] private bool useHoleDeathSinkVisual = true;
    [SerializeField, Min(0.05f)] private float holeDeathSinkSeconds = 0.55f;
    [SerializeField] private AnimationCurve holeDeathSinkCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private Coroutine _holeDeathVisualRoutine;
    private bool holeDeathRequestedByPusher;

    [Header("End Stage Animation")]
    public float endStageTotalTime = 1f;
    public int endStageFrameCount = 9;

    [Header("Visual Override (external)")]
    [SerializeField] private bool visualOverrideActive;
    public bool VisualOverrideActive => visualOverrideActive;

    [Header("Visual Suppress (external)")]
    [SerializeField] private bool externalVisualSuppressed;
    public bool ExternalVisualSuppressed => externalVisualSuppressed;
    private SpriteUpdateLock spriteLock;
    private bool IsSpriteLocked => spriteLock != null && spriteLock.IsLocked;

    [Header("Grid Alignment")]
    [SerializeField, Range(0.5f, 20f)] private float perpendicularAlignMultiplier = 8f;
    [SerializeField, Range(0.0001f, 0.05f)] private float alignEpsilon = 0.0015f;

    [Header("Axis Lock")]
    [SerializeField] private bool enableCorridorAxisLock = true;
    [SerializeField, Range(0.2f, 1.2f)] private float corridorSolidProbeSizeMul = 0.9f;

    [Header("Special Pass (by Tag)")]
    [SerializeField] private bool canPassTaggedObstacles;
    [SerializeField] private string passObstacleTag = "Water";

    [Header("Pixel Perfect Step (Option C)")]
    [SerializeField, Min(1)] private int pixelsPerUnit = 16;
    [SerializeField] private bool useIntegerPixelSteps = true;

    private float accPixelsX;
    private float accPixelsY;

    private Vector2 lastMoveDirCardinal = Vector2.zero;
    private float PixelWorldStep => (pixelsPerUnit > 0) ? (1f / pixelsPerUnit) : 0.0625f;

    [Header("Inactivity (external)")]
    [SerializeField] private bool suppressInactivityAnimation;

    [Header("Bomb Early Kick")]
    [Tooltip("Minimum axis distance from the bomb center before a non-solid bomb can kick or hard-block reentry.")]
    [SerializeField, Range(0.05f, 1f)] private float bombKickMinCenterOffset = 0.625f;
    // Whoever can kick does it on the way back already 6 pixels away from the middle of the bomb, still inside of its
    // tile. A bomb that cannot leave only holds the player back outside of the tile, from the ninth pixel on.
    internal const float KickTouchOffset = 0.375f;
    const float KickBlockOffset = 0.5625f;
    public float BombKickMinCenterOffset => CanKickBombs ? KickTouchOffset : bombKickMinCenterOffset;

    bool CanKickBombs
    {
        get
        {
            if (movementAbilities == null) return false;
            foreach (var ability in movementAbilities)
                if (ability is BombKickAbility && ability.IsEnabled) return true;
            return false;
        }
    }

    // How far a kick reaches along its axis. A step that would run into the bomb kicks it at once, so the player
    // is never cut short in front of it.
    float kickStep;
    public float KickReach => Mathf.Max(tileSize * 1.05f, tileSize + kickStep);

    private struct BombPlantTraversalState
    {
        public Vector2 PlantDirection;
        public bool DirectionChangedSincePlant;
    }

    private Bomb _lastAdjKickedBomb;
    private readonly Dictionary<Bomb, BombPlantTraversalState> _ownedBombPlantTraversal = new();
    public bool SuppressInactivityAnimation => suppressInactivityAnimation;

    public void SetPassTaggedObstacles(bool canPass, string tag)
    {
        canPassTaggedObstacles = canPass;
        passObstacleTag = string.IsNullOrWhiteSpace(tag) ? "Water" : tag;
    }

    public Rigidbody2D Rigidbody { get; private set; }
    public Vector2 Direction => direction;

    // Owner movement prediction is reconciled against server snapshots.
    private bool predictLocally;
    public bool PredictLocally => predictLocally;
    public void SetPredictLocally(bool value) => predictLocally = value;

    private bool ShouldSimulateLocallyOrPredict =>
        Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || predictLocally;

    // The server owns physics; the local owner replays the movement motor without world simulation.
    private bool ShouldMovePhysicsLocally =>
        Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || predictLocally;

    // Only network-owned humans use this path; offline and COM retain their loop.
    private bool networkTickDriven;
    public bool NetworkTickDriven => networkTickDriven;
    private bool insideNetworkTick;
    private bool replayingNetworkTick;
    private int networkHeldMask;
    private float predictedWorldSpeed;
    private float predictedBaseWorldSpeed, predictedSpeedMultiplier, predictedSpeedModifierRemaining;
    private bool hasSnapshotSpeedContext;
    private bool hasNetworkMovementContext;
    private byte networkMovementCapabilities;
    private MountedType networkMovementMount;
    private bool networkTaggedPass;
    private string networkPassTag;
    private BoatRideZone.NetworkRideState networkBoat;
    public bool HasBoatMovementContext => Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally
        ? BoatRideZone.IsRidingBoat(this) : !string.IsNullOrEmpty(networkBoat.path);
    private WaterCycleCurrent.NetworkBarrier networkWaterBarrier;
    public bool UsesAcknowledgedWaterBarrier => predictLocally && hasNetworkMovementContext;
    public bool BlocksAcknowledgedWaterBarrier(Vector2 target) => WaterCycleCurrent.BlocksNetworkBarrier(ref networkWaterBarrier, target);

    public struct NetworkMovementState
    {
        public double serverTime;
        public Vector2 position, direction, facing, dualPrimary, dualSecondary;
        public Vector2 pendingTurn, lockedDirection, pendingSingle, lastMove;
        public Vector2 reentryStart, reentryTarget;
        public float dualTimer, alignCoordinate, accX, accY, reentryElapsed, worldSpeed;
        public float baseWorldSpeed, speedMultiplier, speedModifierRemaining;
        public BattleMode5ConveyorController.NetworkMotorState conveyor;
        public WaterCycleCurrent.NetworkBarrier waterBarrier;
        public BoatRideZone.NetworkRideState boat;
        public PusherPatrolAndPush.NetworkPushState pusher;
        public NetworkEnemyForceState enemyForce;
        public bool taggedPass;
        public string passTag;
        public byte axis, alignAxis, movementCapabilities;
        public MountedType mount;
        public int animationSpeed;
        public bool hasInput, alignTarget, reentryActive, canPredict, continuousPresentation;
    }

    bool networkCartPresentation;
    public void SetNetworkCartPresentation(bool active) => networkCartPresentation = active;
    public bool CanPredictNetworkMovement => NetworkPredictionBlockReason == null;
    public bool AcknowledgedDestructiblePass => hasNetworkMovementContext ? (networkMovementCapabilities & 2) != 0 :
        (CurrentMovementCapabilities & 2) != 0;
    private bool NetworkPlatformControlsPose => Assets.Scripts.Netcode.NetSync.IsOnline &&
        FloatingPlatform.TryGetPlatformForRider(this, out var platform) && platform.RequiresAuthorityRiderPose;
    public string NetworkPredictionBlockReason => isDead ? "dead" : inputLocked ? "input_locked" : isEndingStage ? "stage_ending" :
        NetworkPlatformControlsPose ? "platform_transport" : networkCartPresentation ? "cart_transport" : inactivityMountedDownOverride ? "inactivity_pose" : externalMovementOverride ? "external_motion" : visualOverrideActive ? "visual_override" :
        !Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally && !string.IsNullOrEmpty(networkBoat.path) && !CanPredictBoatRide ? "boat_context_pending" :
        externalVisualSuppressed && !CanPredictGloveCarry && !CanPredictBoatRide ? "visual_suppressed" : IsSpriteLocked ? "sprite_lock" :
        IsRidingPlaying() ? "mount_transition" : stunReceiver != null && stunReceiver.IsStunned ? "stunned" :
        !MountedPredictionContextReady ? "mount_context_pending" : !Assets.Scripts.Netcode.BombermanNetworkManager.ClientPredictionGeometryReady ? "scene_geometry_pending" :
        !NetworkConveyorContextReady ? "conveyor_context_pending" : null;

    private bool MountedPredictionContextReady
    {
        get
        {
            if (!isMounted) return true;
            if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return true;
            return hasNetworkMovementContext && networkMovementMount != MountedType.None &&
                TryGetComponent<PlayerMountCompanion>(out var mount) && mount.GetMountedLouieType() == networkMovementMount;
        }
    }

    private byte CurrentMovementCapabilities => (byte)(
        ((abilitySystem != null && abilitySystem.IsEnabled(BombPassAbility.AbilityId)) ? 1 : 0) |
        ((abilitySystem != null && abilitySystem.IsEnabled(DestructiblePassAbility.AbilityId)) ? 2 : 0));
    private bool UseSnapshotMovementCapabilities => predictLocally && insideNetworkTick && hasNetworkMovementContext;
    private bool MovementCanPassBombs => UseSnapshotMovementCapabilities ? (networkMovementCapabilities & 1) != 0 :
        abilitySystem != null && abilitySystem.IsEnabled(BombPassAbility.AbilityId);
    private bool MovementCanPassDestructibles => UseSnapshotMovementCapabilities ? (networkMovementCapabilities & 2) != 0 :
        abilitySystem != null && abilitySystem.IsEnabled(DestructiblePassAbility.AbilityId);

    private bool CanPredictGloveCarry =>
        (TryGetComponent<PowerGloveAbility>(out var glove) && glove.IsHoldingForNet) ||
        (TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx) && fx.CarryingBombLocally);

    private bool CanPredictBoatRide => Assets.Scripts.Netcode.NetSync.IsOnline &&
        (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally
            ? Assets.Scripts.Netcode.BombermanNetworkManager.IsCoopStage && BoatRideZone.TryGetBoatForRider(this, out var boat) && boat.CanProjectNetworkRide
            : TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx) && fx.OwnerBoatPredictionReady);

    private bool MovementPassesTaggedObstacle(Collider2D hit) => hit != null &&
        (UseSnapshotMovementCapabilities ? networkTaggedPass && !string.IsNullOrEmpty(networkPassTag) && hit.CompareTag(networkPassTag)
            : canPassTaggedObstacles && hit.CompareTag(passObstacleTag));

    public void SetNetworkTickDriven(bool value)
    {
        networkTickDriven = value;
        if (!value) { ClearNetworkPusher(); ClearNetworkEnemyForce(); }
    }

    public NetworkMovementState CaptureNetworkMovementState() => new()
    {
        position = Rigidbody.position, direction = direction, facing = facingDirection,
        dualPrimary = dualPrimary, dualSecondary = dualSecondary, dualTimer = dualSwitchTimer,
        pendingTurn = pendingTurnDirection, lockedDirection = lockedMovementDirection,
        pendingSingle = pendingSingleTurnDirection, lastMove = lastMoveDirCardinal,
        axis = (byte)currentAxis, alignAxis = (byte)turnAssistTargetAxis,
        alignTarget = hasTurnAssistAlignmentTarget, alignCoordinate = turnAssistAlignmentCoordinate,
        hasInput = hasInput, accX = accPixelsX, accY = accPixelsY,
        reentryActive = bombReentryCenteringActive, reentryStart = bombReentryCenterStart,
        reentryTarget = bombReentryCenterTarget, reentryElapsed = bombReentryCenterElapsed,
        worldSpeed = SnapshotBaseWorldSpeed * SnapshotSpeedMultiplier,
        baseWorldSpeed = SnapshotBaseWorldSpeed, speedMultiplier = SnapshotSpeedMultiplier,
        speedModifierRemaining = predictLocally ? predictedSpeedModifierRemaining : ExternalSpeedModifierRemaining,
        conveyor = CaptureConveyorState(),
        pusher = CapturePusherState(),
        enemyForce = CaptureEnemyForceState(),
        waterBarrier = UsesAcknowledgedWaterBarrier ? networkWaterBarrier : WaterCycleCurrent.CaptureNetworkBarrier(this),
        boat = predictLocally && hasNetworkMovementContext ? networkBoat : BoatRideZone.CaptureNetworkRide(this),
        taggedPass = predictLocally && hasNetworkMovementContext ? networkTaggedPass : canPassTaggedObstacles,
        passTag = predictLocally && hasNetworkMovementContext ? networkPassTag : passObstacleTag,
        animationSpeed = speedInternal, canPredict = CanPredictNetworkMovement,
        movementCapabilities = predictLocally && hasNetworkMovementContext ? networkMovementCapabilities : CurrentMovementCapabilities,
        mount = predictLocally && hasNetworkMovementContext ? networkMovementMount :
            isMounted && TryGetComponent<PlayerMountCompanion>(out var mount) ? mount.GetMountedLouieType() : MountedType.None
    };

    public void RestoreNetworkMovementState(NetworkMovementState state)
    {
        SetNetworkPosition(state.position);
        networkWaterBarrier = state.waterBarrier;
        networkBoat = state.boat; networkTaggedPass = state.taggedPass; networkPassTag = state.passTag;
        hasNetworkMovementContext = true; networkMovementCapabilities = state.movementCapabilities; networkMovementMount = state.mount;
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally && isMounted != (state.mount != MountedType.None))
            SetMountedOnLouie(state.mount != MountedType.None);
        if (speedInternal != state.animationSpeed) ApplySpeedInternalUnclamped(state.animationSpeed);
        direction = state.direction; facingDirection = state.facing;
        dualPrimary = state.dualPrimary; dualSecondary = state.dualSecondary;
        dualSwitchTimer = state.dualTimer; pendingTurnDirection = state.pendingTurn;
        lockedMovementDirection = state.lockedDirection; pendingSingleTurnDirection = state.pendingSingle;
        lastMoveDirCardinal = state.lastMove; currentAxis = (MoveAxis)state.axis;
        turnAssistTargetAxis = (MoveAxis)state.alignAxis;
        hasTurnAssistAlignmentTarget = state.alignTarget;
        turnAssistAlignmentCoordinate = state.alignCoordinate;
        hasInput = state.hasInput; accPixelsX = state.accX; accPixelsY = state.accY;
        bombReentryCenteringActive = state.reentryActive;
        bombReentryCenterStart = state.reentryStart; bombReentryCenterTarget = state.reentryTarget;
        bombReentryCenterElapsed = state.reentryElapsed; predictedWorldSpeed = state.worldSpeed;
        hasSnapshotSpeedContext = state.baseWorldSpeed > 0;
        predictedBaseWorldSpeed = state.baseWorldSpeed;
        predictedSpeedMultiplier = state.speedMultiplier;
        predictedSpeedModifierRemaining = state.speedModifierRemaining;
        RestoreConveyorState(state.conveyor);
        RestorePusherState(state.pusher, state.serverTime);
        RestoreEnemyForceState(state.enemyForce, state.serverTime);
        // Object references and traversal ownership are authoritative, never replayed.
        _lastAdjKickedBomb = null;
        _ownedBombPlantTraversal.Clear();
    }

    public void RestorePredictedKickReference(Bomb movingBomb)
    {
        if (predictLocally) _lastAdjKickedBomb = movingBomb;
    }

    private bool IsKickMovingForMotor(Bomb movingBomb) => movingBomb != null &&
        (movingBomb.IsBeingKicked || (predictLocally &&
            TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var kickFx) &&
            TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerInput>(out var input) &&
            kickFx.IsKickMovingForTick(movingBomb, input.CurrentMovementTick)));

    private void SetNetworkPosition(Vector2 position)
    {
        Rigidbody.linearVelocity = Vector2.zero;
        Rigidbody.position = position;
        InvalidateObstacleProbes();
        transform.position = new Vector3(position.x, position.y, transform.position.z);
    }

    public void SimulateNetworkMovementTick(int heldMask, bool replay = false)
    {
        if (Rigidbody == null || !isActiveAndEnabled) return;
        networkHeldMask = heldMask;
        replayingNetworkTick = replay;
        insideNetworkTick = true;
        try
        {
            Update();
            FixedUpdate();
            if (predictLocally) predictedSpeedModifierRemaining = Mathf.Max(0, predictedSpeedModifierRemaining - Time.fixedDeltaTime);
            else externalSpeedModifierTickRemaining = Mathf.Max(0, externalSpeedModifierTickRemaining - Time.fixedDeltaTime);
            SimulateConveyorTick();
            SimulatePusherTick();
            SimulateEnemyForceTick();
        }
        finally { insideNetworkTick = false; replayingNetworkTick = false; }
    }

    protected Vector2 facingDirection = Vector2.down;
    public Vector2 FacingDirection => facingDirection;

    private bool isMounted;
    public bool IsMounted => isMounted;

    protected bool deathRequestedByExplosion;
    // Rede (client-auth): o host expõe se a morte foi por explosão para o
    // cliente escolher o mesmo renderer de morte ao tocar a animação localmente.
    public bool DeathWasByExplosion => deathRequestedByExplosion;
    public bool isDead;
    protected bool inputLocked;
    public bool InputLocked => inputLocked;

    private bool isEndingStage;
    private bool resultPoseActive;
    public bool IsEndingStage => isEndingStage;

    protected Vector2 direction = Vector2.zero;
    protected bool hasInput;
    public bool explosionInvulnerable;

    private bool mountedSpritesYOverridden;
    private float nextContactDamageTime;

    private readonly HashSet<Collider2D> touchingHazards = new();

    private const float CenterEpsilon = 0.01f;
    private float SlideDeadZone => tileSize * 0.25f;

    private bool battleRevengeSwapDeathPending;
    private Action battleRevengeSwapDeathCompleted;

    private enum MoveAxis
    {
        None = 0,
        Horizontal = 1,
        Vertical = 2
    }

    private MoveAxis currentAxis = MoveAxis.None;

    protected AudioSource audioSource;
    protected BombController bombController;
    protected AbilitySystem abilitySystem;
    private StunReceiver stunReceiver;

    private CharacterHealth cachedHealth;
    private bool hardCampaignExtraLifeApplied;
    private PlayerMountCompanion cachedCompanion;
    private PlayerRidingController cachedRiding;

    protected AnimatedSpriteRenderer activeSpriteRenderer;
    public AnimatedSpriteRenderer ActiveSpriteRenderer => activeSpriteRenderer;

    private IMovementAbility[] movementAbilities = Array.Empty<IMovementAbility>();
    private int explosionLayer;
    private int enemyLayer;
    private int bombLayer;
    private ContactFilter2D obstacleContactFilter;
    private readonly Collider2D[] obstacleOverlapBuffer = new Collider2D[16];
    private BattleSuddenDeathController suddenDeathController;

    private bool inactivityMountedDownOverride;

    [SerializeField] private bool externalMovementOverride;
    public bool ExternalMovementOverride => externalMovementOverride;
    private bool externalMovementAllowsHazardDamage;
    public bool ExternalMovementAllowsHazardDamage => externalMovementAllowsHazardDamage;
    private float externalMovementSpeedMultiplier = 1f;
    private float externalMovementSpeedMultiplierUntil;
    private float externalSpeedModifierTickRemaining;

    private void SetFacingDirection(Vector2 newFace, string reason)
    {
        facingDirection = newFace;
    }

    public void SetPlayerId(int id)
    {
        playerId = Mathf.Clamp(id, 1, 6);

        if (!IsPlayer())
            return;

        if (bombController != null)
            bombController.SetPlayerId(playerId);

        var skin = GetComponentInChildren<PlayerBomberSkinController>(true);
        if (skin != null)
        {
            var state = PlayerPersistentStats.Get(playerId);
            skin.Apply(state.Character, state.Skin);
        }

        SyncMountedFromPersistent();
        ApplySpeedInternal(speedInternal);
        EnableExclusiveFromState();
    }

    private Vector2 normalGameRespawnPosition;

    public void SetNormalGameRespawnPosition(Vector2 worldPosition)
    {
        normalGameRespawnPosition = worldPosition;
    }

    public bool HasEasyNormalGameRespawn => IsPlayer() &&
        !BossRushSession.IsActive &&
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("Stage_", StringComparison.Ordinal) &&
        SaveSystem.GetActiveNormalGameDifficulty() == Assets.Scripts.SaveSystem.NormalGameDifficulty.Easy &&
        !AdventureSession.IsBoss(playerId);

    protected virtual void Awake()
    {
        FrameObjectCache<MovementController>.Track(this);
        normalGameRespawnPosition = transform.position;
        if (IsPlayer() && TryGetComponent<PlayerIdentity>(out var identity))
            playerId = Mathf.Clamp(identity.playerId, 1, 6);

        Rigidbody = GetComponent<Rigidbody2D>();
        stunReceiver = GetComponent<StunReceiver>();
        bombController = GetComponent<BombController>();
        abilitySystem = GetComponent<AbilitySystem>();
        abilitySystemVersion = abilitySystem != null ? abilitySystem.Version : 0;

        audioSource = GetComponent<AudioSource>();
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.clip = null;
        }

        cachedHealth = GetComponent<CharacterHealth>();
        ApplyHardCampaignExtraLife();
        TryGetComponent(out cachedCompanion);
        TryGetComponent(out cachedRiding);
        TryGetComponent(out spriteLock);

        if (obstacleMask.value == 0)
            obstacleMask = LayerMask.GetMask("Stage", "Bomb");

        explosionLayer = LayerMask.NameToLayer("Explosion");
        enemyLayer = LayerMask.NameToLayer("Enemy");
        bombLayer = LayerMask.NameToLayer("Bomb");
        RebuildObstacleContactFilter();

        CacheMovementAbilities();
        InitRuntimeState(loadPersistent: true);
    }

    private void ApplyHardCampaignExtraLife()
    {
        if (hardCampaignExtraLifeApplied ||
            hardCampaignExtraLife <= 0 ||
            cachedHealth == null ||
            !CompareTag("BossBomber") ||
            gameObject.layer != LayerMask.NameToLayer("Enemy") ||
            BossRushSession.IsActive)
        {
            return;
        }

        if (!UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("Stage_", StringComparison.Ordinal))
            return;

        var difficulty = SaveSystem.GetActiveNormalGameDifficulty();
        if (difficulty != Assets.Scripts.SaveSystem.NormalGameDifficulty.Hard &&
            difficulty != Assets.Scripts.SaveSystem.NormalGameDifficulty.Hardcore)
        {
            return;
        }

        hardCampaignExtraLifeApplied = true;
        cachedHealth.AddLife(hardCampaignExtraLife);
    }

    protected virtual void OnDestroy() => FrameObjectCache<MovementController>.Untrack(this);

    protected virtual void OnEnable()
    {
        FrameObjectCache<MovementController>.Invalidate();
        InitRuntimeState(loadPersistent: true);
    }

    protected virtual void OnDisable()
    {
        FrameObjectCache<MovementController>.Invalidate();
        ClearTemporarySpeedOverride(restoreSpeed: true);
        StopTemporarySpeedBlink(restoreColors: true);
        touchingHazards.Clear();
    }

    private void OnValidate()
    {
        RebuildObstacleContactFilter();

        if (!Application.isPlaying)
            return;
    }

    private void InitRuntimeState(bool loadPersistent)
    {
        direction = Vector2.zero;
        hasInput = false;
        touchingHazards.Clear();
        currentAxis = MoveAxis.None;

        ResetDualInputAxes();
        ResetSingleInputTurnState();

        if (bombController != null)
            bombController.SetPlayerId(playerId);

        if (loadPersistent && IsPlayer())
            PlayerPersistentStats.LoadInto(playerId, this, bombController);

        CacheMovementAbilities();
        SyncMountedFromPersistent();

        useHeadOnlyWhenMountedRuntime = useHeadOnlyWhenMountedDefault;

        if (IsPlayer() && isMounted)
        {
            if (cachedCompanion == null)
                TryGetComponent(out cachedCompanion);

            if (cachedCompanion != null)
                useHeadOnlyWhenMountedRuntime = cachedCompanion.GetUseHeadOnlyPlayerVisual();
        }

        if (activeSpriteRenderer == null)
            activeSpriteRenderer = spriteRendererDown;

        ApplySpeedInternal(speedInternal);

        if (!IsSpriteLocked)
            EnableExclusiveFromState();
    }

    private void CacheMovementAbilities()
    {
        var monos = GetComponents<MonoBehaviour>();
        if (monos == null || monos.Length == 0)
        {
            movementAbilities = Array.Empty<IMovementAbility>();
            return;
        }

        var list = new List<IMovementAbility>(4);
        for (int i = 0; i < monos.Length; i++)
        {
            if (monos[i] is IMovementAbility a)
                list.Add(a);
        }

        movementAbilities = list.Count > 0 ? list.ToArray() : Array.Empty<IMovementAbility>();
    }

    public void SyncMountedFromPersistent()
    {
        if (!IsPlayer())
            return;

        var st = PlayerPersistentStats.Get(playerId);
        isMounted = st.MountedLouie != MountedType.None;

        if (facingDirection == Vector2.zero)
            SetFacingDirection(Vector2.down, "SyncMountedFromPersistent");
    }

    private bool IsPlayer() => CompareTag("Player");

    private static bool IsBattleModeScene()
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        return sceneName.StartsWith("BattleMode_", StringComparison.OrdinalIgnoreCase);
    }

    public bool IsRidingPlaying()
    {
        if (cachedRiding == null)
            TryGetComponent(out cachedRiding);

        return cachedRiding != null && cachedRiding.IsPresentingArc;
    }

    private void SetAnimEnabled(AnimatedSpriteRenderer r, bool on)
    {
        if (r == null) return;

        if (r.enabled != on)
            r.enabled = on;

        // The sprite may have been hidden independently of its animation.
        if (r.TryGetOwnSpriteRenderer(out SpriteRenderer sr) && sr.enabled != on)
            sr.enabled = on;
    }

    private void SetMany(bool enabled, params AnimatedSpriteRenderer[] arr)
    {
        for (int i = 0; i < arr.Length; i++)
            SetAnimEnabled(arr[i], enabled);
    }

    // R01: lets an observer know that the plain on-foot body (not a mounted / head-only / special pose) is what is on screen.
    public bool IsPlainFootBodyVisible()
    {
        return IsVisibleFoot(spriteRendererUp) || IsVisibleFoot(spriteRendererDown) || IsVisibleFoot(spriteRendererLeft) ||
            IsVisibleFoot(spriteRendererRight) || IsVisibleFoot(spriteRendererBall);
    }

    static bool IsVisibleFoot(AnimatedSpriteRenderer r) =>
        r != null && r.enabled && r.TryGetOwnSpriteRenderer(out var s) && s.enabled && s.gameObject.activeInHierarchy;

    private void DisableAllFootSprites()
    {
        SetAnimEnabled(spriteRendererUp, false);
        SetAnimEnabled(spriteRendererDown, false);
        SetAnimEnabled(spriteRendererLeft, false);
        SetAnimEnabled(spriteRendererRight, false);
        SetAnimEnabled(spriteRendererBall, false);
    }

    private void DisableAllMountedSprites()
    {
        SetAnimEnabled(mountedSpriteUp, false);
        SetAnimEnabled(mountedSpriteDown, false);
        SetAnimEnabled(mountedSpriteLeft, false);
        SetAnimEnabled(mountedSpriteRight, false);
        SetAnimEnabled(headOnlyUp, false);
        SetAnimEnabled(headOnlyDown, false);
        SetAnimEnabled(headOnlyLeft, false);
        SetAnimEnabled(headOnlyRight, false);
    }

    private void EnableOnlyPlayerSpriteOutsideMountVisual(AnimatedSpriteRenderer keep)
    {
        AnimatedSpriteRenderer[] anims = GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        for (int i = 0; i < anims.Length; i++)
        {
            AnimatedSpriteRenderer anim = anims[i];
            if (anim == null)
                continue;

            if (anim.GetComponentInParent<MountVisualController>(true) != null)
                continue;

            bool enabled = anim == keep;
            anim.enabled = enabled;

            if (anim.TryGetComponent<SpriteRenderer>(out var sr) && sr != null)
                sr.enabled = enabled;

            SpriteRenderer[] childSprites = anim.GetComponentsInChildren<SpriteRenderer>(true);
            for (int s = 0; s < childSprites.Length; s++)
                if (childSprites[s] != null)
                    childSprites[s].enabled = enabled;
        }
    }

    public void SetAllSpritesVisible(bool visible)
    {
        SetMany(visible,
            spriteRendererUp, spriteRendererDown, spriteRendererLeft, spriteRendererRight,
            spriteRendererDeath, spriteRendererDeathByExplosion, spriteRendererEndStage, spriteRendererCheering, spriteRendererFall, spriteRendererCornered, spriteRendererTimeOver, spriteRendererBall,
            mountedSpriteUp, mountedSpriteDown, mountedSpriteLeft, mountedSpriteRight,
            headOnlyUp, headOnlyDown, headOnlyLeft, headOnlyRight);

        var rider = GetComponentInChildren<MountVisualController>(true);
        if (rider != null)
        {
            var srs = rider.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < srs.Length; i++)
                if (srs[i] != null)
                    srs[i].enabled = visible;

            var anims = rider.GetComponentsInChildren<AnimatedSpriteRenderer>(true);
            for (int i = 0; i < anims.Length; i++)
                if (anims[i] != null)
                    anims[i].enabled = visible;
        }
    }

    public void EnableExclusiveFromState()
    {
        if (visualOverrideActive || inactivityMountedDownOverride || IsSpriteLocked)
            return;

        if (IsRidingPlaying())
        {
            DisableAllFootSprites();
            DisableAllMountedSprites();
            return;
        }

        SetAllSpritesVisible(false);
        ForceExclusiveSpriteFromState();
    }

    protected virtual void Update()
    {
        if (networkTickDriven && !insideNetworkTick) return;
        // Online host-autoritativo: clientes puros não simulam; a posição
        // e a animação chegam replicadas do servidor (ver NetSync). Exceção: o
        // player LOCAL predito (Etapa 1) simula localmente.
        if (!ShouldSimulateLocallyOrPredict)
            return;

        using var obstacleProbeCache = BeginObstacleProbeCache();
        using var performanceSample = BattleModePerformanceMarkers.PlayerUpdate.Auto();
        using var timing = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.PlayerMovement);

        if (resultPoseActive && !inputLocked && !isEndingStage && !GamePauseController.IsPaused &&
            InactivityAnimation.HasPoseCancelInput(PlayerId))
            CancelResultPose();

        if (inputLocked || GamePauseController.IsPaused || isDead)
            return;

        SyncMovementAbilitiesFromAbilitySystemIfChanged();

        if (stunReceiver != null && stunReceiver.IsStunned)
        {
            hasInput = false;
            direction = Vector2.zero;
            return;
        }

        hasInput = false;
        HandleInput();
    }

    protected virtual void HandleInput()
    {
        if (!IsPlayer())
        {
            ApplyDirectionFromVector(Vector2.zero);
            ResetDualInputAxes();
            return;
        }

        var input = PlayerInputManager.Instance;
        bool emoteModifierHeld = insideNetworkTick
            ? (networkHeldMask & Assets.Scripts.Netcode.NetworkPlayerInput.EmoteModifierMask) != 0
            : input != null && input.Get(playerId, PlayerAction.ActionL);
        // A network motor tick can run before the emote Update consumes this direction.
        if ((input == null && !insideNetworkTick) ||
            (TryGetComponent<InactivityAnimation>(out var inactivity) &&
             (inactivity.SuppressMovementInput || (emoteModifierHeld && inactivity.CanUseManualEmoteDirection()))))
        {
            ApplyDirectionFromVector(Vector2.zero);
            ResetDualInputAxes();
            return;
        }

        bool holdUp = insideNetworkTick ? (networkHeldMask & 1) != 0 : input.Get(playerId, PlayerAction.MoveUp);
        bool holdDown = insideNetworkTick ? (networkHeldMask & 2) != 0 : input.Get(playerId, PlayerAction.MoveDown);
        bool holdLeft = insideNetworkTick ? (networkHeldMask & 4) != 0 : input.Get(playerId, PlayerAction.MoveLeft);
        bool holdRight = insideNetworkTick ? (networkHeldMask & 8) != 0 : input.Get(playerId, PlayerAction.MoveRight);

        Vector2 vertDir = Vector2.zero;
        Vector2 horizDir = Vector2.zero;

        if (holdUp && !holdDown) vertDir = Vector2.up;
        if (holdDown && !holdUp) vertDir = Vector2.down;
        if (holdLeft && !holdRight) horizDir = Vector2.left;
        if (holdRight && !holdLeft) horizDir = Vector2.right;

        heldVertical = vertDir;
        heldHorizontal = horizDir;
        int axisCount = (vertDir != Vector2.zero ? 1 : 0) + (horizDir != Vector2.zero ? 1 : 0);

        LogCurve(
            $"HandleInput input U:{holdUp} D:{holdDown} L:{holdLeft} R:{holdRight} " +
            $"vert:{vertDir} horiz:{horizDir} axisCount:{axisCount} " +
            $"dirAtual:{direction} face:{facingDirection} dualPrimary:{dualPrimary} dualSecondary:{dualSecondary} " +
            $"pendingTurn:{pendingTurnDirection} pendingSingle:{pendingSingleTurnDirection}",
            verbose: true);

        if (!enableDualInput || axisCount <= 1)
        {
            Vector2 singleDir = vertDir != Vector2.zero ? vertDir : horizDir;
            Vector2 currentCardinalDirection = NormalizeCardinal(direction);
            bool currentDirectionStillHeld =
                currentCardinalDirection != Vector2.zero &&
                (currentCardinalDirection == vertDir || currentCardinalDirection == horizDir);
            bool wasUsingDualInput = HasDualInputState();

            ResetDualInputAxes();

            if (wasUsingDualInput)
            {
                LogCurve(
                    $"DualInput exit -> SingleAxis requested:{singleDir} " +
                    $"currentDir:{direction} pendingSingle:{pendingSingleTurnDirection}");
            }
            else
            {
                LogCurve($"SingleAxis requested:{singleDir} enableDualInput:{enableDualInput}");
            }

            HandleSingleAxisTurn(singleDir, currentDirectionStillHeld, wasUsingDualInput);
            return;
        }

        if (pendingSingleTurnDirection != Vector2.zero || lockedMovementDirection != Vector2.zero)
        {
            LogCurve(
                $"DualInput takeover -> clear pendingSingle:{pendingSingleTurnDirection} " +
                $"lockedDir:{lockedMovementDirection}",
                verbose: true);
            ResetSingleInputTurnState();
        }

        if (dualPrimary == Vector2.zero)
        {
            bool vertFree = !IsMoveBlocked(vertDir);
            bool horizFree = !IsMoveBlocked(horizDir);

            if (horizFree && !vertFree)
            {
                dualPrimary = horizDir;
                dualSecondary = vertDir;
            }
            else
            {
                dualPrimary = vertDir;
                dualSecondary = horizDir;
            }

            dualSwitchTimer = 0f;

            LogCurve(
                $"DualInput init vertFree:{vertFree} horizFree:{horizFree} " +
                $"dualPrimary:{dualPrimary} dualSecondary:{dualSecondary}");
        }
        else
        {
            bool primaryStillHeld = (dualPrimary == vertDir || dualPrimary == horizDir);
            if (!primaryStillHeld)
            {
                Vector2 oldPrimary = dualPrimary;
                Vector2 oldSecondary = dualSecondary;

                dualPrimary = (dualSecondary == vertDir || dualSecondary == horizDir)
                    ? dualSecondary
                    : (vertDir != Vector2.zero ? vertDir : horizDir);

                dualSecondary = (dualPrimary == vertDir) ? horizDir : vertDir;
                dualSwitchTimer = 0f;

                LogCurve(
                    $"DualInput rebind oldPrimary:{oldPrimary} oldSecondary:{oldSecondary} " +
                    $"newPrimary:{dualPrimary} newSecondary:{dualSecondary}");
            }
            else
            {
                dualSecondary = (dualPrimary == vertDir) ? horizDir : vertDir;
            }
        }

        if (dualSwitchTimer > 0f)
            dualSwitchTimer -= insideNetworkTick ? Time.fixedDeltaTime : Time.deltaTime;

        Vector2 chosenDir = ResolveDualInputZigZag();

        LogCurve(
            $"DualInput resolve chosen:{chosenDir} primary:{dualPrimary} secondary:{dualSecondary} " +
            $"timer:{dualSwitchTimer:F4} pendingTurn:{pendingTurnDirection}");

        ApplyDirectionFromVector(chosenDir);
    }

    private Vector2 ResolveDualInputZigZag()
    {
        if (dualPrimary == Vector2.zero)
            return dualSecondary;

        if (IsFinishingTurnInto(dualPrimary))
        {
            pendingTurnDirection = Vector2.zero;
            return dualPrimary;
        }

        if (CanCutCorner(dualPrimary, dualSecondary))
        {
            DoAxisSwitch();
            pendingTurnDirection = Vector2.zero;
            return dualPrimary;
        }

        bool primaryBlocked = IsMoveBlocked(dualPrimary);
        bool secondaryBlocked = dualSecondary != Vector2.zero && IsMoveBlocked(dualSecondary);

        bool nearCentre = dualSecondary != Vector2.zero && IsAtTileCentreOnPerpendicularAxis(dualSecondary);
        bool exactlyAligned = dualSecondary != Vector2.zero && IsExactlyAlignedForAxisSwap(dualSecondary);
        bool willCrossCentreNextStep = dualSecondary != Vector2.zero && WillCrossTileCentreOnPerpendicularAxisNextStep(dualSecondary, dualPrimary);

        LogCurve(
            $"ResolveDualInputZigZag " +
            $"primary:{dualPrimary} secondary:{dualSecondary} " +
            $"primaryBlocked:{primaryBlocked} secondaryBlocked:{secondaryBlocked} " +
            $"nearCentre:{nearCentre} exactlyAligned:{exactlyAligned} willCrossNext:{willCrossCentreNextStep} " +
            $"pendingTurnBefore:{pendingTurnDirection} dualSwitchTimer:{dualSwitchTimer:F4}");

        if (primaryBlocked && secondaryBlocked)
        {
            if (IsAtTileCenterForBlockedMovement(dualPrimary))
            {
                pendingTurnDirection = Vector2.zero;
                return dualPrimary;
            }

            if (ShouldDelayDualAxisSwitchForBlockedDirection(dualPrimary))
            {
                pendingTurnDirection = Vector2.zero;
                return dualPrimary;
            }

            if (ShouldDelayDualAxisSwitchForBlockedDirection(dualSecondary))
            {
                pendingTurnDirection = Vector2.zero;
                return dualSecondary;
            }

            pendingTurnDirection = Vector2.zero;
            return Vector2.zero;
        }

        if (primaryBlocked && !secondaryBlocked)
        {
            if (ShouldDelayDualAxisSwitchForBlockedDirection(dualPrimary))
            {
                pendingTurnDirection = Vector2.zero;
                return dualPrimary;
            }

            LogCurve("ResolveDualInputZigZag -> primary blocked, forcing axis switch");
            DoAxisSwitch();
            pendingTurnDirection = Vector2.zero;
            return dualPrimary;
        }

        if (dualSecondary == Vector2.zero || secondaryBlocked)
        {
            if (secondaryBlocked && ShouldDelayDualAxisSwitchForBlockedDirection(dualSecondary))
            {
                pendingTurnDirection = Vector2.zero;
                return dualSecondary;
            }

            pendingTurnDirection = Vector2.zero;
            return dualPrimary;
        }

        if (dualSwitchTimer > 0f)
        {
            pendingTurnDirection = Vector2.zero;
            return dualPrimary;
        }

        if ((nearCentre || willCrossCentreNextStep || exactlyAligned) && pendingTurnDirection == Vector2.zero)
        {
            pendingTurnDirection = dualSecondary;

            LogCurve(
                $"ResolveDualInputZigZag -> arm pending turn:{pendingTurnDirection} " +
                $"nearCentre:{nearCentre} exactlyAligned:{exactlyAligned} willCrossNext:{willCrossCentreNextStep}");
        }

        if (pendingTurnDirection != Vector2.zero)
        {
            bool shouldSwitchNow = exactlyAligned || willCrossCentreNextStep;

            LogCurve(
                $"ResolveDualInputZigZag pending active:{pendingTurnDirection} " +
                $"shouldSwitchNow:{shouldSwitchNow} exactlyAligned:{exactlyAligned} willCrossNext:{willCrossCentreNextStep}");

            if (shouldSwitchNow)
            {
                DoAxisSwitch();
                pendingTurnDirection = Vector2.zero;
                return dualPrimary;
            }

            return dualPrimary;
        }

        return dualPrimary;
    }

    // Two directions held round a corner from the same distance, and at the same speed, as one.
    // The block beside the player ends at the next lane, and the player is close enough to round it.
    private bool CanCutCorner(Vector2 moving, Vector2 turn)
    {
        if (tileSize <= 0.0001f || turn == Vector2.zero || NormalizeCardinal(direction) != moving)
            return false;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;
        bool turningToHorizontal = Mathf.Abs(turn.x) > 0.01f;
        Vector2 lane = turningToHorizontal
            ? new Vector2(pos.x, GetApproachTileCentre(pos.y, moving.y))
            : new Vector2(GetApproachTileCentre(pos.x, moving.x), pos.y);

        float distance = Vector2.Distance(pos, lane);
        return distance > alignEpsilon && IsWithinTurnAssistTolerance(distance) &&
               IsLaneOpen(lane, turn) &&
               IsBlockedAtPosition(lane + (turn - moving) * tileSize, turn, false);
    }

    private bool IsFinishingTurnInto(Vector2 turn)
    {
        bool horizontal = Mathf.Abs(turn.x) > 0.01f;
        if (!hasTurnAssistAlignmentTarget || NormalizeCardinal(direction) != turn ||
            turnAssistTargetAxis != (horizontal ? MoveAxis.Horizontal : MoveAxis.Vertical))
            return false;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;
        Vector2 lane = horizontal
            ? new Vector2(pos.x, turnAssistAlignmentCoordinate)
            : new Vector2(turnAssistAlignmentCoordinate, pos.y);
        return IsWithinTurnAssistTolerance(Vector2.Distance(pos, lane)) && IsLaneOpen(lane, turn);
    }

    // Only looks: a bomb around the corner must not be kicked from here.
    private bool IsLaneOpen(Vector2 lane, Vector2 turn) =>
        !IsBlockedAtPosition(lane, turn, false) &&
        !IsBlockedAtPosition(lane + turn * (tileSize * 0.5f), turn, false);

    private bool ShouldDelayDualAxisSwitchForBlockedDirection(Vector2 blockedDirection)
    {
        if (tileSize <= 0.0001f)
            return false;

        Vector2 dir = NormalizeCardinal(blockedDirection);
        if (dir == Vector2.zero)
            return false;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;
        Vector2 center = GetNearestTileCenter(pos);
        float offsetFromCenter = Mathf.Abs(dir.x) > 0.01f
            ? Mathf.Abs(pos.x - center.x)
            : Mathf.Abs(pos.y - center.y);

        return offsetFromCenter > alignEpsilon &&
               offsetFromCenter <= TurnAssistNear * tileSize + alignEpsilon;
    }

    private bool IsAtTileCenterForBlockedMovement(Vector2 moveDir)
    {
        if (tileSize <= 0.0001f || NormalizeCardinal(moveDir) == Vector2.zero)
            return false;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;
        Vector2 center = GetNearestTileCenter(pos);

        return Mathf.Abs(pos.x - center.x) <= alignEpsilon &&
               Mathf.Abs(pos.y - center.y) <= alignEpsilon;
    }

    private bool IsAtTileCentreOnPerpendicularAxis(Vector2 newDir)
    {
        if (tileSize <= 0.0001f)
            return true;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

        Vector2 approachDir = direction != Vector2.zero ? direction : facingDirection;
        float coordinate;
        float targetCoordinate;

        if (Mathf.Abs(newDir.x) > 0.01f)
        {
            coordinate = pos.y;
            targetCoordinate = GetApproachTileCentre(coordinate, approachDir.y);
        }
        else
        {
            coordinate = pos.x;
            targetCoordinate = GetApproachTileCentre(coordinate, approachDir.x);
        }

        float distance = Mathf.Abs(coordinate - targetCoordinate);
        bool withinTolerance = IsWithinTurnAssistTolerance(distance);

        return withinTolerance;
    }

    private bool IsWithinTurnAssistTolerance(float distance)
    {
        return distance <= TurnAssistNear * tileSize + alignEpsilon;
    }

    private float GetApproachTileCentre(float coordinate, float approachDirection)
    {
        if (approachDirection < -0.01f)
            return Mathf.Floor(coordinate / tileSize) * tileSize;

        if (approachDirection > 0.01f)
            return Mathf.Ceil(coordinate / tileSize) * tileSize;

        return Mathf.Round(coordinate / tileSize) * tileSize;
    }

    private bool CaptureTurnAssistAlignmentTarget(Vector2 previousDir, Vector2 newDir)
    {
        if (tileSize <= 0.0001f)
            return false;

        previousDir = NormalizeCardinal(previousDir);
        newDir = NormalizeCardinal(newDir);

        if (newDir == Vector2.zero)
            return false;

        // A standing player rounds the block whatever way the character faces.
        bool standing = previousDir == Vector2.zero;
        if (standing)
            previousDir = NormalizeCardinal(facingDirection);

        bool turningToHorizontal = Mathf.Abs(newDir.x) > 0.01f && (standing || Mathf.Abs(previousDir.y) > 0.01f);
        bool turningToVertical = Mathf.Abs(newDir.y) > 0.01f && (standing || Mathf.Abs(previousDir.x) > 0.01f);

        if (!turningToHorizontal && !turningToVertical)
            return false;

        hasTurnAssistAlignmentTarget = false;
        turnAssistTargetAxis = MoveAxis.None;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;
        float coordinate = turningToHorizontal ? pos.y : pos.x;
        float approachDirection = turningToHorizontal ? previousDir.y : previousDir.x;
        float preferredCoordinate = GetApproachTileCentre(coordinate, approachDirection);
        float lowerCoordinate = Mathf.Floor(coordinate / tileSize) * tileSize;
        float upperCoordinate = Mathf.Ceil(coordinate / tileSize) * tileSize;
        float alternateCoordinate = Mathf.Approximately(preferredCoordinate, lowerCoordinate)
            ? upperCoordinate
            : lowerCoordinate;

        bool hasDistinctAlternate = !Mathf.Approximately(alternateCoordinate, preferredCoordinate);
        bool preferredValid = EvaluateTurnAssistCandidate(pos, newDir, turningToHorizontal, coordinate, preferredCoordinate);
        bool alternateValid = !preferredValid && hasDistinctAlternate &&
            EvaluateTurnAssistCandidate(pos, newDir, turningToHorizontal, coordinate, alternateCoordinate);

        if (!preferredValid && !alternateValid)
            return false;

        float targetCoordinate = preferredValid ? preferredCoordinate : alternateCoordinate;

        hasTurnAssistAlignmentTarget = true;
        turnAssistTargetAxis = turningToHorizontal ? MoveAxis.Horizontal : MoveAxis.Vertical;
        turnAssistAlignmentCoordinate = targetCoordinate;
        return true;
    }

    private bool EvaluateTurnAssistCandidate(
        Vector2 position,
        Vector2 requestedDirection,
        bool turningToHorizontal,
        float coordinate,
        float targetCoordinate)
    {
        float distance = Mathf.Abs(coordinate - targetCoordinate);
        if (!IsWithinTurnAssistTolerance(distance))
            return false;

        Vector2 targetPosition = turningToHorizontal
            ? new Vector2(position.x, targetCoordinate)
            : new Vector2(targetCoordinate, position.y);

        if (IsBlockedAtPosition(targetPosition, requestedDirection, true))
            return false;

        return IsForwardOpen(targetPosition, requestedDirection);
    }

    private float GetPerpendicularAlignmentTarget(Vector2 position, bool axisIsHorizontal)
    {
        MoveAxis moveAxis = axisIsHorizontal ? MoveAxis.Horizontal : MoveAxis.Vertical;

        if (hasTurnAssistAlignmentTarget && turnAssistTargetAxis == moveAxis)
        {
            float coordinate = axisIsHorizontal ? position.y : position.x;
            if (Mathf.Abs(coordinate - turnAssistAlignmentCoordinate) <= TurnAssistNear * tileSize + alignEpsilon)
                return turnAssistAlignmentCoordinate;

            hasTurnAssistAlignmentTarget = false;
            turnAssistTargetAxis = MoveAxis.None;
        }

        return axisIsHorizontal
            ? Mathf.Round(position.y / tileSize) * tileSize
            : Mathf.Round(position.x / tileSize) * tileSize;
    }

    private void ClearTurnAssistAlignmentTargetIfReached(Vector2 position, bool axisIsHorizontal)
    {
        if (!hasTurnAssistAlignmentTarget)
            return;

        MoveAxis moveAxis = axisIsHorizontal ? MoveAxis.Horizontal : MoveAxis.Vertical;
        if (turnAssistTargetAxis != moveAxis)
            return;

        float coordinate = axisIsHorizontal ? position.y : position.x;
        if (Mathf.Abs(coordinate - turnAssistAlignmentCoordinate) > alignEpsilon)
            return;

        hasTurnAssistAlignmentTarget = false;
        turnAssistTargetAxis = MoveAxis.None;
    }

    private bool WillCrossTileCentreOnPerpendicularAxisNextStep(Vector2 requestedTurnDir, Vector2 movementDir)
    {
        if (tileSize <= 0.0001f)
            return false;

        requestedTurnDir = NormalizeCardinal(requestedTurnDir);
        movementDir = NormalizeCardinal(movementDir);

        if (requestedTurnDir == Vector2.zero || movementDir == Vector2.zero)
            return false;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

        float rawMoveWorld = GetRawMoveWorldPerFixedFrame();
        // This is only a turn preview.  It must not consume the fractional
        // pixel progress that FixedUpdate will use for the actual movement.
        float moveWorld = PeekQuantizedMoveWorldPerFixedFrame(movementDir, rawMoveWorld);

        if (moveWorld <= 0f)
            return false;

        Vector2 nextPos = QuantizeToPixelGrid(pos + movementDir * moveWorld);

        if (Mathf.Abs(requestedTurnDir.x) > 0.01f)
        {
            float nearest = Mathf.Round(pos.y / tileSize) * tileSize;

            float currentDelta = pos.y - nearest;
            float nextDelta = nextPos.y - nearest;

            bool crosses =
                Mathf.Abs(currentDelta) <= alignEpsilon ||
                Mathf.Abs(nextDelta) <= alignEpsilon ||
                (currentDelta < 0f && nextDelta > 0f) ||
                (currentDelta > 0f && nextDelta < 0f);

            LogCurve(
                $"WillCrossCentreNextStep turn:{requestedTurnDir} move:{movementDir} " +
                $"axis:Y pos:{pos} nextPos:{nextPos} nearest:{nearest:F4} " +
                $"currentDelta:{currentDelta:F4} nextDelta:{nextDelta:F4} crosses:{crosses}",
                verbose: true);

            return crosses;
        }
        else
        {
            float nearest = Mathf.Round(pos.x / tileSize) * tileSize;

            float currentDelta = pos.x - nearest;
            float nextDelta = nextPos.x - nearest;

            bool crosses =
                Mathf.Abs(currentDelta) <= alignEpsilon ||
                Mathf.Abs(nextDelta) <= alignEpsilon ||
                (currentDelta < 0f && nextDelta > 0f) ||
                (currentDelta > 0f && nextDelta < 0f);

            LogCurve(
                $"WillCrossCentreNextStep turn:{requestedTurnDir} move:{movementDir} " +
                $"axis:X pos:{pos} nextPos:{nextPos} nearest:{nearest:F4} " +
                $"currentDelta:{currentDelta:F4} nextDelta:{nextDelta:F4} crosses:{crosses}",
                verbose: true);

            return crosses;
        }
    }

    private void DoAxisSwitch()
    {
        Vector2 oldPrimary = dualPrimary;
        Vector2 oldSecondary = dualSecondary;
        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

        (dualPrimary, dualSecondary) = (dualSecondary, dualPrimary);
        dualSwitchTimer = dualInputSwitchCooldown;

        LogCurve(
            $"DoAxisSwitch pos:{pos} oldPrimary:{oldPrimary} oldSecondary:{oldSecondary} " +
            $"newPrimary:{dualPrimary} newSecondary:{dualSecondary} cooldown:{dualSwitchTimer:F4}");
    }

    private void ResetDualInputAxes()
    {
        dualPrimary = Vector2.zero;
        dualSecondary = Vector2.zero;
        dualSwitchTimer = 0f;
        pendingTurnDirection = Vector2.zero;
    }

    private void ResetSingleInputTurnState()
    {
        pendingSingleTurnDirection = Vector2.zero;
        lockedMovementDirection = Vector2.zero;
    }

    private bool HasDualInputState()
    {
        return dualPrimary != Vector2.zero ||
               dualSecondary != Vector2.zero ||
               pendingTurnDirection != Vector2.zero ||
               dualSwitchTimer > 0f;
    }

    BombKickAbility cachedKickAbility;

    public void ApplyDirectionFromVector(Vector2 dir)
    {
        if (IsRidingPlaying())
            return;

        if (inactivityMountedDownOverride)
            return;

        Vector2 previousDirection = direction;
        CaptureTurnAssistAlignmentTarget(previousDirection, dir);

        hasInput = dir != Vector2.zero;

        direction = dir;
        if (dir != Vector2.zero)
            SetFacingDirection(dir, "ApplyDirectionFromVector");

        // Called every frame while walking: keep the kick ability instead of asking for it.
        if (!predictLocally && dir != Vector2.zero &&
            (cachedKickAbility != null || TryGetComponent(out cachedKickAbility)))
            cachedKickAbility.NotifyOwnerDirectionChanged(dir);

        if (externalVisualSuppressed || visualOverrideActive)
            return;

        if (IsSpriteLocked)
            return;

        if (isMounted)
        {
            DisableAllFootSprites();
            DisableAllMountedSprites();

            var target = PickMountedRenderer(dir);
            if (target == null)
                target = mountedSpriteDown;

            SetDirection(dir, target);
            return;
        }

        var foot = PickFootRenderer(dir);
        SetDirection(dir == Vector2.zero ? Vector2.zero : dir, foot);
    }

    private void ApplyBlockedMovementFacing(Vector2 faceDir)
    {
        faceDir = NormalizeCardinal(faceDir);
        direction = Vector2.zero;
        hasInput = false;

        if (faceDir == Vector2.zero || IsRidingPlaying() || inactivityMountedDownOverride)
            return;

        SetFacingDirection(faceDir, "BlockedMovementInput");

        if (externalVisualSuppressed || visualOverrideActive || IsSpriteLocked)
            return;

        AnimatedSpriteRenderer target;

        if (isMounted)
        {
            DisableAllFootSprites();
            DisableAllMountedSprites();
            target = PickMountedRenderer(faceDir);
            if (target == null)
                target = mountedSpriteDown;
        }
        else
        {
            target = PickFootRenderer(faceDir);
        }

        SetDirection(faceDir, target);

        // Keep the walking-facing visual while preventing logical movement.
        direction = Vector2.zero;
        hasInput = false;
    }

    private Vector2 GetFacing(Vector2 dir)
    {
        Vector2 face = dir != Vector2.zero ? dir : facingDirection;
        if (face == Vector2.zero) face = Vector2.down;
        return face;
    }

    private AnimatedSpriteRenderer PickFootRenderer(Vector2 dir)
    {
        Vector2 face = GetFacing(dir);

        if (face == Vector2.up) return spriteRendererUp;
        if (face == Vector2.down) return spriteRendererDown;
        if (face == Vector2.left) return spriteRendererLeft;
        if (face == Vector2.right) return spriteRendererRight;

        return spriteRendererDown != null ? spriteRendererDown : activeSpriteRenderer;
    }

    private AnimatedSpriteRenderer PickMountedRenderer(Vector2 dir, bool? preferHead = null)
    {
        Vector2 face = GetFacing(dir);

        bool useHead =
            (preferHead ?? useHeadOnlyWhenMountedRuntime) &&
            (headOnlyUp != null || headOnlyDown != null || headOnlyLeft != null || headOnlyRight != null);

        if (useHead)
        {
            if (face == Vector2.up) return headOnlyUp != null ? headOnlyUp : (mountedSpriteUp != null ? mountedSpriteUp : spriteRendererUp);
            if (face == Vector2.down) return headOnlyDown != null ? headOnlyDown : (mountedSpriteDown != null ? mountedSpriteDown : spriteRendererDown);
            if (face == Vector2.left) return headOnlyLeft != null ? headOnlyLeft : (mountedSpriteLeft != null ? mountedSpriteLeft : spriteRendererLeft);
            if (face == Vector2.right) return headOnlyRight != null ? headOnlyRight : (mountedSpriteRight != null ? mountedSpriteRight : spriteRendererRight);

            return headOnlyDown != null ? headOnlyDown : (mountedSpriteDown != null ? mountedSpriteDown : spriteRendererDown);
        }

        if (face == Vector2.up) return mountedSpriteUp != null ? mountedSpriteUp : spriteRendererUp;
        if (face == Vector2.down) return mountedSpriteDown != null ? mountedSpriteDown : spriteRendererDown;
        if (face == Vector2.left) return mountedSpriteLeft != null ? mountedSpriteLeft : spriteRendererLeft;
        if (face == Vector2.right) return mountedSpriteRight != null ? mountedSpriteRight : spriteRendererRight;

        return mountedSpriteDown != null ? mountedSpriteDown : spriteRendererDown;
    }

    public bool TryGetRidingVisualAnchor(bool mounted, Vector2 facing, MountVisualController definition, MountedType type, out Vector2 offset)
    {
        bool head = definition != null && definition.useHeadOnlyPlayerVisual;
        var renderer = mounted ? PickMountedRenderer(facing, head) : PickFootRenderer(facing);
        offset = Vector2.zero;
        if (renderer == null) return false;
        Vector3 local = renderer.RestingLocalPosition;
        bool headRenderer = renderer == headOnlyUp || renderer == headOnlyDown || renderer == headOnlyLeft || renderer == headOnlyRight;
        if (mounted && head && headRenderer)
        {
            Vector2 seat = definition.GetPlayerSeatOffset(facing);
            local.x = seat.x; local.y = seat.y;
        }
        else if (mounted && type == MountedType.Pink) local.y = pinkMountedSpritesLocalY;
        Vector3 world = renderer.transform.parent != null ? renderer.transform.parent.TransformPoint(local) : local;
        offset = world - transform.position;
        return true;
    }

    // Remote players keep isMounted off on a client; their replicated mount still says who is riding.
    public bool ShowsMountedBody
    {
        get
        {
            if (isMounted || Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return isMounted;
            if (cachedCompanion == null) TryGetComponent(out cachedCompanion);
            return cachedCompanion != null && cachedCompanion.HasMountedLouie();
        }
    }

    public void ApplyMountedBounceVisual(Vector2 faceDir, bool preferHeadOnly)
    {
        if (!ShowsMountedBody)
            return;

        DisableAllFootSprites();
        DisableAllMountedSprites();

        AnimatedSpriteRenderer target = preferHeadOnly
            ? PickMountedHeadOnlyRenderer(faceDir)
            : PickMountedRenderer(faceDir);

        if (target == null)
            target = PickMountedRenderer(faceDir);

        if (target == null)
            return;

        Vector2 face = GetFacing(faceDir);
        if (face != Vector2.zero)
            SetFacingDirection(face, "ApplyMountedBounceVisual");

        target.idle = true;
        target.loop = false;
        target.pingPong = false;
        SetAnimEnabled(target, true);
        activeSpriteRenderer = target;
        target.RefreshFrame();
        ApplyFlipForHorizontal(facingDirection);
    }

    public void ClearMountedBounceVisual()
    {
        DisableAllMountedSprites();
    }

    private AnimatedSpriteRenderer PickMountedHeadOnlyRenderer(Vector2 dir)
    {
        Vector2 face = GetFacing(dir);
        bool hasHead =
            headOnlyUp != null ||
            headOnlyDown != null ||
            headOnlyLeft != null ||
            headOnlyRight != null;

        if (!hasHead)
            return null;

        if (face == Vector2.up) return headOnlyUp ?? headOnlyDown ?? headOnlyLeft ?? headOnlyRight;
        if (face == Vector2.down) return headOnlyDown ?? headOnlyUp ?? headOnlyLeft ?? headOnlyRight;
        if (face == Vector2.left) return headOnlyLeft ?? headOnlyDown ?? headOnlyUp ?? headOnlyRight;
        if (face == Vector2.right) return headOnlyRight ?? headOnlyLeft ?? headOnlyDown ?? headOnlyUp;

        return headOnlyDown ?? headOnlyUp ?? headOnlyLeft ?? headOnlyRight;
    }

    public AnimatedSpriteRenderer GetMountedDownRendererForExternalStun(bool preferHeadOnly)
    {
        if (preferHeadOnly && useHeadOnlyWhenMountedRuntime && headOnlyDown != null)
            return headOnlyDown;

        if (mountedSpriteDown != null)
            return mountedSpriteDown;

        if (headOnlyDown != null)
            return headOnlyDown;

        return spriteRendererDown;
    }

    // The rider's seated body renderers (mounted body and head-only poses); one of them is the visible seated pose.
    public void CollectMountedBodyRenderers(List<AnimatedSpriteRenderer> into)
    {
        into.Clear();
        AddDistinct(into, mountedSpriteUp); AddDistinct(into, mountedSpriteDown);
        AddDistinct(into, mountedSpriteLeft); AddDistinct(into, mountedSpriteRight);
        AddDistinct(into, headOnlyUp); AddDistinct(into, headOnlyDown);
        AddDistinct(into, headOnlyLeft); AddDistinct(into, headOnlyRight);
    }

    static void AddDistinct(List<AnimatedSpriteRenderer> into, AnimatedSpriteRenderer renderer)
    {
        if (renderer != null && !into.Contains(renderer)) into.Add(renderer);
    }

    public void CopyHeadOnlyVisualsTo(
        AnimatedSpriteRenderer targetUp,
        AnimatedSpriteRenderer targetDown,
        AnimatedSpriteRenderer targetLeft,
        AnimatedSpriteRenderer targetRight)
    {
        CopyAnimatedSpriteRenderer(headOnlyUp != null ? headOnlyUp : spriteRendererUp, targetUp);
        CopyAnimatedSpriteRenderer(headOnlyDown != null ? headOnlyDown : spriteRendererDown, targetDown);
        CopyAnimatedSpriteRenderer(headOnlyLeft != null ? headOnlyLeft : spriteRendererLeft, targetLeft);
        CopyAnimatedSpriteRenderer(headOnlyRight != null ? headOnlyRight : spriteRendererRight, targetRight);

        LogAnimatedRendererState("CopiedTarget-Up", targetUp);
        LogAnimatedRendererState("CopiedTarget-Down", targetDown);
        LogAnimatedRendererState("CopiedTarget-Left", targetLeft);
        LogAnimatedRendererState("CopiedTarget-Right", targetRight);
    }

    private static void LogAnimatedRendererState(string label, AnimatedSpriteRenderer renderer)
    {
        renderer.TryGetComponent(out SpriteRenderer sr);

        int animCount = renderer.animationSprite != null ? renderer.animationSprite.Length : -1;
        string idleName = renderer.idleSprite != null ? renderer.idleSprite.name : "null";
        string shownName = sr != null && sr.sprite != null ? sr.sprite.name : "null";
    }

    static void CopyAnimatedSpriteRenderer(AnimatedSpriteRenderer source, AnimatedSpriteRenderer target)
    {
        if (source == null || target == null)
            return;

        target.idleSprite = source.idleSprite;
        target.animationSprite = source.animationSprite != null
            ? (Sprite[])source.animationSprite.Clone()
            : Array.Empty<Sprite>();
        target.allowFlipX = source.allowFlipX;
        target.animationTime = source.animationTime;
        target.useSequenceDuration = source.useSequenceDuration;
        target.sequenceDuration = source.sequenceDuration;
        target.loop = source.loop;
        target.idle = source.idle;
        target.frameOffsets = source.frameOffsets != null
            ? (Vector2[])source.frameOffsets.Clone()
            : Array.Empty<Vector2>();
        target.pingPong = source.pingPong;
        target.disableOffsetsIfThisObjectHasRigidbody2D = source.disableOffsetsIfThisObjectHasRigidbody2D;

        if (source.TryGetComponent<SpriteRenderer>(out var sourceRenderer) &&
            target.TryGetComponent<SpriteRenderer>(out var targetRenderer))
        {
            targetRenderer.flipX = sourceRenderer.flipX;
            targetRenderer.flipY = sourceRenderer.flipY;
            targetRenderer.color = sourceRenderer.color;
        }

        target.RefreshFrame();
    }

    public void ApplySpeedInternal(int newInternal)
    {
        speedInternal = PlayerPersistentStats.ClampSpeedInternal(newInternal);
        speed = PlayerPersistentStats.InternalSpeedToTilesPerSecond(speedInternal);

        if (IsPlayer())
            ApplyWalkAnimationTimingToMovementSprites();
    }

    public void ApplyTemporarySpeedOverride(int newInternal, float durationSeconds)
    {
        if (temporarySpeedOverrideRoutine != null)
        {
            StopCoroutine(temporarySpeedOverrideRoutine);
            temporarySpeedOverrideRoutine = null;
        }

        if (!hasTemporarySpeedOverride)
            temporarySpeedOverrideRestoreInternal = speedInternal;

        hasTemporarySpeedOverride = true;
        ApplySpeedInternalUnclamped(newInternal);
        StartTemporarySpeedBlink(durationSeconds);
        temporarySpeedOverrideRoutine = StartCoroutine(TemporarySpeedOverride(durationSeconds));
    }

    public void ApplyTemporarySkullVisual(float durationSeconds)
    {
        StartTemporarySpeedBlink(durationSeconds);
    }

    public void ClearTemporarySpeedOverride()
    {
        ClearTemporarySpeedOverride(restoreSpeed: true);
    }

    public void ClearTemporarySkullVisual()
    {
        StopTemporarySpeedBlink(restoreColors: true);
    }

    IEnumerator TemporarySpeedOverride(float durationSeconds)
    {
        yield return new WaitForSeconds(Mathf.Max(0f, durationSeconds));
        temporarySpeedOverrideRoutine = null;
        ClearTemporarySpeedOverride(restoreSpeed: true);
    }

    void ClearTemporarySpeedOverride(bool restoreSpeed)
    {
        if (temporarySpeedOverrideRoutine != null)
        {
            StopCoroutine(temporarySpeedOverrideRoutine);
            temporarySpeedOverrideRoutine = null;
        }

        if (!hasTemporarySpeedOverride)
            return;

        hasTemporarySpeedOverride = false;

        if (restoreSpeed)
            ApplySpeedInternal(temporarySpeedOverrideRestoreInternal);

        StopTemporarySpeedBlink(restoreColors: true);
    }

    void ApplySpeedInternalUnclamped(int newInternal)
    {
        speedInternal = Mathf.Max(0, newInternal);
        speed = PlayerPersistentStats.InternalSpeedToTilesPerSecond(speedInternal);

        if (IsPlayer())
            ApplyWalkAnimationTimingToMovementSprites();
    }

    public float GetWalkAnimationFrameTime()
    {
        float speedScale = Mathf.Sqrt(speedInternal / (float)PlayerPersistentStats.BaseSpeedNormal);
        float frameTime = BaseWalkAnimationFrameTime / Mathf.Max(0.01f, speedScale);

        return Mathf.Clamp(frameTime, MinWalkAnimationFrameTime, MaxWalkAnimationFrameTime);
    }

    public float GetWalkAnimationFrameTimeForFrameCount(int animationFrameCount)
    {
        int frameCount = Mathf.Max(1, animationFrameCount);
        return GetWalkAnimationFrameTime() * ReferenceWalkAnimationFrameCount / frameCount;
    }

    public bool AnimateFootstepsAtRest { get; set; }

    public float WalkAnimationDurationMultiplier { get; private set; } = 1f;

    public void SetWalkAnimationDurationMultiplier(float multiplier)
    {
        WalkAnimationDurationMultiplier = Mathf.Max(0.01f, multiplier);
        ApplyWalkAnimationTimingToMovementSprites();
    }

    void ApplyWalkAnimationTiming(AnimatedSpriteRenderer renderer)
    {
        if (renderer == null)
            return;

        renderer.useSequenceDuration = false;
        renderer.animationTime = GetWalkAnimationFrameTimeForFrameCount(GetAnimationFrameCount(renderer)) * WalkAnimationDurationMultiplier;
    }

    static int GetAnimationFrameCount(AnimatedSpriteRenderer renderer)
    {
        return renderer != null && renderer.animationSprite != null && renderer.animationSprite.Length > 0
            ? renderer.animationSprite.Length
            : ReferenceWalkAnimationFrameCount;
    }

    void ApplyWalkAnimationTimingToMovementSprites()
    {
        ApplyWalkAnimationTiming(spriteRendererUp);
        ApplyWalkAnimationTiming(spriteRendererDown);
        ApplyWalkAnimationTiming(spriteRendererLeft);
        ApplyWalkAnimationTiming(spriteRendererRight);
        ApplyWalkAnimationTiming(mountedSpriteUp);
        ApplyWalkAnimationTiming(mountedSpriteDown);
        ApplyWalkAnimationTiming(mountedSpriteLeft);
        ApplyWalkAnimationTiming(mountedSpriteRight);
        ApplyWalkAnimationTiming(headOnlyUp);
        ApplyWalkAnimationTiming(headOnlyDown);
        ApplyWalkAnimationTiming(headOnlyLeft);
        ApplyWalkAnimationTiming(headOnlyRight);
    }

    void StartTemporarySpeedBlink(float durationSeconds)
    {
        StopTemporarySpeedBlink(restoreColors: true);
        temporarySpeedBlinkRoutine = StartCoroutine(TemporarySpeedBlink(durationSeconds));
    }

    IEnumerator TemporarySpeedBlink(float durationSeconds)
    {
        float duration = Mathf.Max(0f, durationSeconds);
        float elapsed = 0f;
        const float blinkInterval = 0.1f;
        bool blackFrame = true;

        while (elapsed < duration)
        {
            ApplyTemporarySpeedBlinkColor(blackFrame);
            blackFrame = !blackFrame;

            float step = Mathf.Min(blinkInterval, duration - elapsed);
            if (step <= 0f)
                break;

            elapsed += step;
            yield return new WaitForSeconds(step);
        }

        temporarySpeedBlinkRoutine = null;
        StopTemporarySpeedBlink(restoreColors: true);
    }

    void ApplyTemporarySpeedBlinkColor(bool useBlack)
    {
        if (cachedHealth == null)
            cachedHealth = GetComponent<CharacterHealth>();

        var renderers = GetComponentsInChildren<SpriteRenderer>(true);
        if (renderers != null)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null)
                    continue;

                if (!temporarySpeedBlinkOriginalColors.ContainsKey(sr))
                    temporarySpeedBlinkOriginalColors.Add(sr, sr.color);
            }
        }

        if (cachedHealth != null)
        {
            if (useBlack)
                cachedHealth.SetPersistentTint(Color.black);
            else
                cachedHealth.ClearPersistentTint();
        }
        else if (renderers != null)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null)
                    continue;

                Color original = temporarySpeedBlinkOriginalColors[sr];
                float currentAlpha = sr.color.a;
                sr.color = useBlack
                    ? new Color(0f, 0f, 0f, currentAlpha)
                    : new Color(original.r, original.g, original.b, currentAlpha);
            }
        }

        ApplyMountedVisualBlinkColor(useBlack);
        ApplyHudPortraitBlinkColor(useBlack);
    }

    void StopTemporarySpeedBlink(bool restoreColors)
    {
        if (temporarySpeedBlinkRoutine != null)
        {
            StopCoroutine(temporarySpeedBlinkRoutine);
            temporarySpeedBlinkRoutine = null;
        }

        if (restoreColors)
        {
            if (cachedHealth == null)
                cachedHealth = GetComponent<CharacterHealth>();

            cachedHealth?.ClearPersistentTint();

            foreach (var kv in temporarySpeedBlinkOriginalColors)
            {
                if (kv.Key != null)
                {
                    Color current = kv.Key.color;
                    Color original = kv.Value;
                    kv.Key.color = new Color(original.r, original.g, original.b, current.a);
                }
            }
        }

        temporarySpeedBlinkOriginalColors.Clear();

        if (restoreColors)
        {
            ClearMountedVisualBlinkColor();
            ClearHudPortraitBlinkColor();
        }
    }

    void ApplyMountedVisualBlinkColor(bool useBlack)
    {
        var mountVisuals = GetComponentsInChildren<MountVisualController>(true);
        if (mountVisuals == null || mountVisuals.Length == 0)
            return;

        for (int i = 0; i < mountVisuals.Length; i++)
        {
            MountVisualController visual = mountVisuals[i];
            if (visual == null)
                continue;

            if (useBlack)
                visual.SetPlayerEffectTint(true, Color.black, 0f);
            else
                visual.SetPlayerEffectTint(false, Color.white, 1f);
        }
    }

    void ClearMountedVisualBlinkColor()
    {
        var mountVisuals = GetComponentsInChildren<MountVisualController>(true);
        if (mountVisuals == null || mountVisuals.Length == 0)
            return;

        for (int i = 0; i < mountVisuals.Length; i++)
        {
            MountVisualController visual = mountVisuals[i];
            if (visual != null)
                visual.SetPlayerEffectTint(false, Color.white, 1f);
        }
    }

    void ApplyHudPortraitBlinkColor(bool useBlack)
    {
        Color color = useBlack ? Color.black : Color.white;

        var hudPortrait = FrameObjectCache<HudPortraitInGridLayout>.AnyTracked();
        if (hudPortrait != null)
            hudPortrait.SetPlayerPortraitTint(playerId, color);

        var battleHud = FrameObjectCache<BattleModeHud>.AnyTracked();
        if (battleHud != null)
            battleHud.SetPlayerPortraitTint(playerId, color);
    }

    void ClearHudPortraitBlinkColor()
    {
        var hudPortrait = FrameObjectCache<HudPortraitInGridLayout>.AnyTracked();
        if (hudPortrait != null)
            hudPortrait.ClearPlayerPortraitTint(playerId);

        var battleHud = FrameObjectCache<BattleModeHud>.AnyTracked();
        if (battleHud != null)
            battleHud.ClearPlayerPortraitTint(playerId);
    }

    public bool TryAddSpeedUp(int speedStep = PlayerPersistentStats.SpeedStep)
    {
        int before = hasTemporarySpeedOverride
            ? temporarySpeedOverrideRestoreInternal
            : speedInternal;

        if (hasTemporarySpeedOverride)
        {
            temporarySpeedOverrideRestoreInternal = PlayerPersistentStats.ClampSpeedInternal(
                temporarySpeedOverrideRestoreInternal + speedStep);
            return temporarySpeedOverrideRestoreInternal != before;
        }

        ApplySpeedInternal(speedInternal + speedStep);
        return speedInternal != before;
    }

    private void RebuildObstacleContactFilter()
    {
        InvalidateObstacleProbes();
        obstacleContactFilter = new ContactFilter2D { useLayerMask = true };
        obstacleContactFilter.SetLayerMask(obstacleMask);
        obstacleContactFilter.useTriggers = true;
    }

    public void RefreshObstacleContactFilter()
    {
        RebuildObstacleContactFilter();
    }

    // One movement step asks the same boxes several times (IsSolidAt, IsBlockedAtPosition,
    // alignment, centering, corridor lock). While a step runs, each box is asked to Box2D once and
    // its colliders are reused; the filters after the query still read bombs and abilities live.
    // Anything that can move a collider mid-step (an ability handling a blocked hit, a teleport of
    // the body, a new contact filter) drops the stored boxes.
    struct ObstacleProbe
    {
        public Vector2 position, size;
        public int count;
        public Collider2D[] hits;
    }

    readonly ObstacleProbe[] obstacleProbes = new ObstacleProbe[16];
    int obstacleProbeCount;
    int obstacleProbeDepth;
    static bool obstacleProbeCacheDisabled; // Tests and the FPS harness compare both paths.

    readonly struct ObstacleProbeScope : IDisposable
    {
        readonly MovementController owner;
        public ObstacleProbeScope(MovementController owner) => this.owner = owner;
        public void Dispose()
        {
            if (owner != null && --owner.obstacleProbeDepth <= 0)
            {
                owner.obstacleProbeDepth = 0;
                owner.obstacleProbeCount = 0;
            }
        }
    }

    ObstacleProbeScope BeginObstacleProbeCache()
    {
        if (obstacleProbeDepth++ == 0)
            obstacleProbeCount = 0;
        return new ObstacleProbeScope(this);
    }

    void InvalidateObstacleProbes() => obstacleProbeCount = 0;

    bool HandleBlockedHit(IMovementAbility ability, Collider2D hit, Vector2 dir)
    {
        if (hit != null && hit.TryGetComponent<Bomb>(out var fresh) && !fresh.IsSolid && !CameBackTo(fresh, dir)) return false;
        // A kick or push moves bombs and syncs transforms: the stored boxes are stale either way.
        InvalidateObstacleProbes();
        bool handled = ability.TryHandleBlockedHit(hit, dir, tileSize, obstacleMask);
        InvalidateObstacleProbes();
        return handled;
    }

    // A bomb just planted is still open, and the player stands somewhere over it. Where that was, and how far they
    // have been from its middle on each side since then.
    private struct FreshBombTrail { public Vector2 start, least, most; }
    private readonly Dictionary<Bomb, FreshBombTrail> freshBombTrails = new();
    private readonly List<Bomb> endedBombTrails = new();
    private Vector2 heldVertical, heldHorizontal;

    private void FollowFreshBombs(Vector2 position)
    {
        if (predictLocally && replayingNetworkTick) return;
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (!bomb || bomb.HasExploded || bomb.IsSolid || bomb.IsBeingPunched || bomb.IsBeingHeldByPowerGlove) continue;
            Vector2 away = position - bomb.GetLogicalPosition();
            if (!freshBombTrails.TryGetValue(bomb, out var trail)) trail = new FreshBombTrail { start = away, least = away, most = away };
            trail.least = Vector2.Min(trail.least, away);
            trail.most = Vector2.Max(trail.most, away);
            freshBombTrails[bomb] = trail;
        }
        endedBombTrails.Clear();
        foreach (var bomb in freshBombTrails.Keys) if (!bomb || bomb.HasExploded || bomb.IsSolid) endedBombTrails.Add(bomb);
        foreach (var bomb in endedBombTrails) freshBombTrails.Remove(bomb);
    }

    // An open bomb is kicked only by a direction the player holds, never by the sideways help of a corner. Inside of
    // its tile the player must have gone away from it first: whoever still walks to its middle only passes over it.
    private bool CameBackTo(Bomb bomb, Vector2 dir)
    {
        dir = NormalizeCardinal(dir);
        if (IsPlayer() && dir != heldVertical && dir != heldHorizontal) return false;
        Vector2 position = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;
        float behind = -Vector2.Dot(position - bomb.GetLogicalPosition(), dir);
        if (behind >= KickBlockOffset * tileSize - 0.001f) return true;
        if (!freshBombTrails.TryGetValue(bomb, out var trail)) return false;
        bool positive = dir.x + dir.y > 0f;
        float began = -Vector2.Dot(trail.start, dir), farthest = -Vector2.Dot(positive ? trail.least : trail.most, new Vector2(Mathf.Abs(dir.x), Mathf.Abs(dir.y)) * (positive ? 1f : -1f));
        return farthest > began + PixelWorldStep * 0.5f && behind < farthest + 0.001f;
    }

    private int GetObstacleHitCount(Vector2 worldPosition, Vector2 size)
    {
        if (obstacleProbeDepth == 0 || obstacleProbeCacheDisabled)
            return Physics2D.OverlapBox(worldPosition, size, 0f, obstacleContactFilter, obstacleOverlapBuffer);

        for (int i = 0; i < obstacleProbeCount; i++)
        {
            ref ObstacleProbe probe = ref obstacleProbes[i];
            // Exact match: Vector2 == tolerates 1e-5, and a probe must see exactly its own box.
            if (probe.position.x == worldPosition.x && probe.position.y == worldPosition.y &&
                probe.size.x == size.x && probe.size.y == size.y)
            {
                Array.Copy(probe.hits, obstacleOverlapBuffer, probe.count);
#if SB6_PORTMASTER_FPS
                if (ObstacleProbeStats.Verify)
                    ObstacleProbeStats.Check(
                        Physics2D.OverlapBox(worldPosition, size, 0f, obstacleContactFilter, ObstacleProbeStats.Fresh),
                        probe.hits, probe.count, name, worldPosition);
                else
                    ObstacleProbeStats.Hit();
#endif
                return probe.count;
            }
        }

        int count = Physics2D.OverlapBox(worldPosition, size, 0f, obstacleContactFilter, obstacleOverlapBuffer);
#if SB6_PORTMASTER_FPS
        ObstacleProbeStats.Miss();
#endif
        if (obstacleProbeCount < obstacleProbes.Length)
        {
            ref ObstacleProbe stored = ref obstacleProbes[obstacleProbeCount++];
            stored.position = worldPosition;
            stored.size = size;
            stored.count = count;
            stored.hits ??= new Collider2D[obstacleOverlapBuffer.Length];
            Array.Copy(obstacleOverlapBuffer, stored.hits, count);
        }
        return count;
    }

    private bool IsSolidAtCustom(Vector2 worldPosition, float sizeMul)
    {
        Vector2 size = Vector2.one * (tileSize * sizeMul);

        int hitCount = GetObstacleHitCount(worldPosition, size);
        if (hitCount <= 0)
            return false;

        bool canPassDestructibles = MovementCanPassDestructibles;

        for (int i = 0; i < hitCount; i++)
        {
            var hit = obstacleOverlapBuffer[i];
            obstacleOverlapBuffer[i] = null;
            if (hit == null) continue;
            if (hit.gameObject == gameObject) continue;

            var hitBombEarly = hit.GetComponent<Bomb>();
            if (hitBombEarly != null && !hitBombEarly.IsSolid)
                continue;

            if (hit.isTrigger) continue;

            if (MovementPassesTaggedObstacle(hit))
                continue;

            if (canPassDestructibles && hit.CompareTag("Destructibles"))
                continue;

            if (_lastAdjKickedBomb != null && IsKickMovingForMotor(_lastAdjKickedBomb)
                && hit.transform.IsChildOf(_lastAdjKickedBomb.transform))
                continue;

            if (CanMoveAwayFromSuddenDeathTile(hit, worldPosition))
                continue;

            if (hit.gameObject.layer == bombLayer)
            {
                var bomb = hitBombEarly != null ? hitBombEarly : hit.GetComponent<Bomb>();
                if (bomb != null)
                {
                    if (!bomb.IsSolid)
                        continue;

                    if (bomb.Owner == bombController)
                    {
                        var bombCollider = bomb.GetComponent<Collider2D>();
                        if (bombCollider != null && bombCollider.isTrigger)
                            continue;
                    }
                }
            }

            return true;
        }

        return false;
    }

    protected virtual void FixedUpdate()
    {
        if (networkTickDriven && !insideNetworkTick) return;
        // Offline/server simulate physics; only the owning client predicts movement.
        if (!ShouldMovePhysicsLocally)
            return;

        MotionDiagnosticProbe.SimulationTick(this);
        using var obstacleProbeCache = BeginObstacleProbeCache();
        using var performanceSample = BattleModePerformanceMarkers.PlayerFixedUpdate.Auto();
        using var timing = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.PlayerPhysicsStep);

        if (UpdateBombReentryCentering())
            return;

        if (ShouldSkipFixedUpdate())
            return;

        if (_lastAdjKickedBomb != null && !IsKickMovingForMotor(_lastAdjKickedBomb))
            _lastAdjKickedBomb = null;

        Vector2 position = Rigidbody.position;
        position = QuantizeToPixelGrid(position);

        if (pendingSingleTurnDirection != Vector2.zero)
        {
            bool canTurnNow =
                !IsMoveBlocked(pendingSingleTurnDirection) &&
                (IsAtTileCentreOnPerpendicularAxis(pendingSingleTurnDirection) ||
                 IsExactlyAlignedForAxisSwap(pendingSingleTurnDirection));

            LogCurve(
                $"FixedUpdate pendingSingle check pending:{pendingSingleTurnDirection} " +
                $"currentDir:{direction} pos:{position} canTurnNow:{canTurnNow}");

            if (canTurnNow)
            {
                CaptureTurnAssistAlignmentTarget(direction, pendingSingleTurnDirection);
                direction = pendingSingleTurnDirection;
                hasInput = true;
                pendingSingleTurnDirection = Vector2.zero;
                lockedMovementDirection = Vector2.zero;

                currentAxis = Mathf.Abs(direction.x) > 0.01f
                    ? MoveAxis.Horizontal
                    : MoveAxis.Vertical;

                SetFacingDirection(direction, "FixedUpdatePendingSingleTurn");
                LogCurve($"FixedUpdate pendingSingle -> APPLY turn:{direction}");
            }
        }

        float rawMoveWorld = GetRawMoveWorldPerFixedFrame();
        float moveWorld = GetQuantizedMoveWorldPerFixedFrame(direction, rawMoveWorld);

        bool movingVertical = Mathf.Abs(direction.y) > 0.01f;
        bool movingHorizontal = Mathf.Abs(direction.x) > 0.01f;

        UpdateCurrentAxis(movingHorizontal, movingVertical);
        UpdateOwnedBombPlantTraversal(direction);
        FollowFreshBombs(position);

        if (_debugLastFixedFrameLogged != Time.frameCount)
        {
            _debugLastFixedFrameLogged = Time.frameCount;
            LogCurve(
                $"FixedUpdate pos:{position} dir:{direction} face:{facingDirection} axis:{currentAxis} " +
                $"speed:{speed:F3} speedInternal:{speedInternal} rawMove:{rawMoveWorld:F4} move:{moveWorld:F4} " +
                $"accX:{accPixelsX:F4} accY:{accPixelsY:F4}");
        }

        // The bomb leaves at the touch and the player keeps walking in the same step. There is no pause for a kick.
        kickStep = moveWorld;
        TryKickAdjacentBombFromCurrentTile(position, direction);
        kickStep = 0f;

        if (ShouldHardBlockForwardFromTileCenter(position))
        {
            LogCurve($"FixedUpdate ShouldHardBlockForwardFromTileCenter -> hold position:{position}");
            MovePositionPixelPerfect(position);
            return;
        }

        bool wasApplyingTurnAssist =
            hasTurnAssistAlignmentTarget &&
            turnAssistTargetAxis == currentAxis;

        // A slow player does not advance a whole pixel in every step. Without this the empty steps left the turn, and the
        // centering below pulled the player back to the pillar.
        if (wasApplyingTurnAssist && moveWorld <= 0f)
        {
            MovePositionPixelPerfect(position);
            return;
        }

        Vector2 beforeAlign = position;
        float alignmentBudget = wasApplyingTurnAssist
            ? moveWorld * TurnAssistLateralSpeed
            : moveWorld;

        AlignPerpendicularForCurrentAxis(ref position, alignmentBudget);
        if (beforeAlign != position)
            LogCurve($"FixedUpdate AlignPerpendicular moved {beforeAlign} -> {position}");

        if (beforeAlign != position && wasApplyingTurnAssist)
        {
            Vector2 lateralTarget = QuantizeToPixelGrid(position);
            Vector2 forwardTarget = QuantizeToPixelGrid(lateralTarget + direction * moveWorld);
            if (TryClampStepAgainstBlockedTile(lateralTarget, forwardTarget, moveWorld, out Vector2 clampedForwardTarget))
            {
                MovePositionPixelPerfect(clampedForwardTarget);
                return;
            }

            bool forwardBlocked = IsBlocked(forwardTarget);
            Vector2 committedTarget = forwardBlocked ? lateralTarget : forwardTarget;

            MovePositionPixelPerfect(committedTarget);
            return;
        }

        if (enableCorridorAxisLock && tileSize > 0.0001f)
        {
            if (TryApplyCorridorAxisLock(position, movingHorizontal, movingVertical, rawMoveWorld))
            {
                LogCurve("FixedUpdate corridor axis lock consumed movement");
                return;
            }
        }

        Vector2 beforeCentering = position;
        ApplyCenteringWhenSqueezed(ref position, rawMoveWorld, movingHorizontal, movingVertical);
        if (beforeCentering != position)
            LogCurve($"FixedUpdate ApplyCenteringWhenSqueezed moved {beforeCentering} -> {position}");

        if (pendingSingleTurnDirection != Vector2.zero)
        {
            bool canTurnAfterAlign =
                !IsMoveBlocked(pendingSingleTurnDirection) &&
                (IsAtTileCentreOnPerpendicularAxis(pendingSingleTurnDirection) ||
                 IsExactlyAlignedForAxisSwap(pendingSingleTurnDirection));

            LogCurve(
                $"FixedUpdate pendingSingle post-align pending:{pendingSingleTurnDirection} " +
                $"pos:{position} canTurnAfterAlign:{canTurnAfterAlign}",
                verbose: true);

            if (canTurnAfterAlign)
            {
                CaptureTurnAssistAlignmentTarget(direction, pendingSingleTurnDirection);
                direction = pendingSingleTurnDirection;
                hasInput = true;
                pendingSingleTurnDirection = Vector2.zero;
                lockedMovementDirection = Vector2.zero;

                currentAxis = Mathf.Abs(direction.x) > 0.01f
                    ? MoveAxis.Horizontal
                    : MoveAxis.Vertical;

                SetFacingDirection(direction, "FixedUpdatePendingSinglePostAlign");
                LogCurve($"FixedUpdate pendingSingle post-align -> APPLY turn:{direction}");

                rawMoveWorld = GetRawMoveWorldPerFixedFrame();
                moveWorld = GetQuantizedMoveWorldPerFixedFrame(direction, rawMoveWorld);

                movingVertical = Mathf.Abs(direction.y) > 0.01f;
                movingHorizontal = Mathf.Abs(direction.x) > 0.01f;
            }
        }

        if (TryClampBlockedAxisAndCenter(ref position, rawMoveWorld, movingHorizontal, movingVertical))
        {
            MovePositionPixelPerfect(position);
            return;
        }

        if (moveWorld <= 0f)
        {
            LogCurve($"FixedUpdate moveWorld <= 0 -> hold {position}", verbose: true);
            MovePositionPixelPerfect(position);
            return;
        }

        Vector2 targetPosition = position + direction * moveWorld;
        targetPosition = QuantizeToPixelGrid(targetPosition);

        if (TryClampStepAgainstBlockedTile(position, targetPosition, moveWorld, out Vector2 clampedTargetPosition))
        {
            MovePositionPixelPerfect(clampedTargetPosition);
            return;
        }

        bool blocked = IsBlocked(targetPosition);

        LogCurve($"FixedUpdate target:{targetPosition} blocked:{blocked}");

        if (!blocked)
        {
            MovePositionPixelPerfect(targetPosition);
            return;
        }

        LogCurve("FixedUpdate target blocked -> TrySlideIfBlocked");
        TrySlideIfBlocked(position, moveWorld, movingHorizontal, movingVertical);
    }

    private bool TryClampStepAgainstBlockedTile(
        Vector2 position,
        Vector2 targetPosition,
        float moveWorld,
        out Vector2 clampedTargetPosition)
    {
        clampedTargetPosition = targetPosition;

        Vector2 dir = NormalizeCardinal(direction);
        if (dir == Vector2.zero || tileSize <= 0.0001f)
            return false;

        Vector2 currentTileCenter = GetNearestTileCenter(position);
        bool movingHorizontal = Mathf.Abs(dir.x) > 0.01f;
        if (movingHorizontal)
        {
            if (Mathf.Abs(position.y - currentTileCenter.y) > alignEpsilon)
                return false;
        }
        else if (Mathf.Abs(position.x - currentTileCenter.x) > alignEpsilon)
        {
            return false;
        }

        Vector2 blockedTileCenter = currentTileCenter + dir * tileSize;
        bool nextBlocked = IsBlockedAtPosition(blockedTileCenter, dir, true);

        if (nextBlocked && _lastAdjKickedBomb != null && IsKickMovingForMotor(_lastAdjKickedBomb))
            nextBlocked = IsBlockedAtPositionIgnoringBomb(blockedTileCenter, dir, _lastAdjKickedBomb);

        if (!nextBlocked)
            return false;

        float currentAxisPosition = movingHorizontal ? position.x : position.y;
        float targetAxisPosition = movingHorizontal ? targetPosition.x : targetPosition.y;
        float centerAxisPosition = movingHorizontal ? currentTileCenter.x : currentTileCenter.y;
        float directionSign = movingHorizontal ? Mathf.Sign(dir.x) : Mathf.Sign(dir.y);

        bool targetCrossesCenter = directionSign > 0f
            ? currentAxisPosition <= centerAxisPosition + alignEpsilon &&
              targetAxisPosition >= centerAxisPosition - alignEpsilon
            : currentAxisPosition >= centerAxisPosition - alignEpsilon &&
              targetAxisPosition <= centerAxisPosition + alignEpsilon;

        bool alreadyPastCenter = directionSign > 0f
            ? currentAxisPosition > centerAxisPosition + alignEpsilon
            : currentAxisPosition < centerAxisPosition - alignEpsilon;

        if (!targetCrossesCenter && !alreadyPastCenter)
            return false;

        clampedTargetPosition = movingHorizontal
            ? QuantizeToPixelGrid(new Vector2(currentTileCenter.x, position.y))
            : QuantizeToPixelGrid(new Vector2(position.x, currentTileCenter.y));

        LogCurve(
            $"TryClampStepAgainstBlockedTile dir:{dir} nextBlocked:{nextBlocked} blockedTile:{blockedTileCenter} " +
            $"position:{position} target:{targetPosition} clamped:{clampedTargetPosition} move:{moveWorld:F4}");
        return true;
    }

    private bool TryClampBlockedAxisAndCenter(ref Vector2 position, float moveSpeed, bool movingHorizontal, bool movingVertical)
    {
        float half = tileSize * 0.5f;

        bool blockLeft = IsSolidAt(position + Vector2.left * half);
        bool blockRight = IsSolidAt(position + Vector2.right * half);
        bool blockUp = IsSolidAt(position + Vector2.up * half);
        bool blockDown = IsSolidAt(position + Vector2.down * half);

        bool horizontalAxisClosed = blockLeft && blockRight;
        bool verticalAxisClosed = blockUp && blockDown;

        float snapStep = moveSpeed * Mathf.Max(1f, perpendicularAlignMultiplier);

        if (movingVertical && verticalAxisClosed)
        {
            float targetY = Mathf.Round(position.y / tileSize) * tileSize;
            float newY = Mathf.MoveTowards(position.y, targetY, snapStep);

            LogCurve(
                $"TryClampBlockedAxisAndCenter vertical CLOSED " +
                $"pos:{position} targetY:{targetY:F3} newY:{newY:F3} " +
                $"blockUp:{blockUp} blockDown:{blockDown}");

            position.y = newY;
            position = QuantizeToPixelGrid(position);

            direction = Vector2.zero;
            hasInput = false;
            currentAxis = MoveAxis.None;

            return true;
        }

        if (movingHorizontal && horizontalAxisClosed)
        {
            float targetX = Mathf.Round(position.x / tileSize) * tileSize;
            float newX = Mathf.MoveTowards(position.x, targetX, snapStep);

            LogCurve(
                $"TryClampBlockedAxisAndCenter horizontal CLOSED " +
                $"pos:{position} targetX:{targetX:F3} newX:{newX:F3} " +
                $"blockLeft:{blockLeft} blockRight:{blockRight}");

            position.x = newX;
            position = QuantizeToPixelGrid(position);

            direction = Vector2.zero;
            hasInput = false;
            currentAxis = MoveAxis.None;

            return true;
        }

        return false;
    }

    private bool ShouldSkipFixedUpdate()
    {
        if (externalMovementOverride)
        {
            if (Rigidbody != null)
                Rigidbody.linearVelocity = Vector2.zero;

            currentAxis = MoveAxis.None;
            return true;
        }

        if (inputLocked || GamePauseController.IsPaused || isDead)
            return true;

        SyncMovementAbilitiesFromAbilitySystemIfChanged();

        if (direction == Vector2.zero && TryCenterBlockedPendingMoveBeforeSkip())
            return true;

        if (!hasInput || direction == Vector2.zero)
        {
            currentAxis = MoveAxis.None;
            return true;
        }

        if (stunReceiver != null && stunReceiver.IsStunned)
        {
            if (Rigidbody != null)
                Rigidbody.linearVelocity = Vector2.zero;

            currentAxis = MoveAxis.None;
            return true;
        }

        return false;
    }

    private bool TryCenterBlockedPendingMoveBeforeSkip()
    {
        if (pendingSingleTurnDirection == Vector2.zero || tileSize <= 0.0001f || Rigidbody == null)
            return false;

        Vector2 pendingDir = NormalizeCardinal(pendingSingleTurnDirection);
        if (pendingDir == Vector2.zero)
            return false;

        Vector2 position = QuantizeToPixelGrid(Rigidbody.position);
        float centerX = Mathf.Round(position.x / tileSize) * tileSize;
        float centerY = Mathf.Round(position.y / tileSize) * tileSize;
        Vector2 currentTileCenter = new(centerX, centerY);
        Vector2 nextTileCenter = currentTileCenter + pendingDir * tileSize;

        bool pendingHorizontal = Mathf.Abs(pendingDir.x) > 0.01f;
        if (pendingHorizontal)
        {
            if (Mathf.Abs(position.y - centerY) > alignEpsilon)
                return false;
        }
        else if (Mathf.Abs(position.x - centerX) > alignEpsilon)
        {
            return false;
        }

        bool nextBlocked = IsBlockedAtPosition(nextTileCenter, pendingDir, true);

        if (nextBlocked && _lastAdjKickedBomb != null && IsKickMovingForMotor(_lastAdjKickedBomb))
            nextBlocked = IsBlockedAtPositionIgnoringBomb(nextTileCenter, pendingDir, _lastAdjKickedBomb);

        if (!nextBlocked)
            return false;

        float moveWorld = GetQuantizedMoveWorldPerFixedFrame(pendingDir, GetRawMoveWorldPerFixedFrame());
        if (moveWorld <= 0f)
        {
            currentAxis = MoveAxis.None;
            return true;
        }

        Vector2 centeredPosition = position;
        if (pendingHorizontal)
            centeredPosition.x = Mathf.MoveTowards(position.x, centerX, moveWorld);
        else
            centeredPosition.y = Mathf.MoveTowards(position.y, centerY, moveWorld);

        centeredPosition = QuantizeToPixelGrid(centeredPosition);

        MovePositionPixelPerfect(centeredPosition);
        currentAxis = MoveAxis.None;

        return true;
    }

    private void UpdateCurrentAxis(bool movingHorizontal, bool movingVertical)
    {
        MoveAxis newAxis = movingHorizontal
            ? MoveAxis.Horizontal
            : (movingVertical ? MoveAxis.Vertical : MoveAxis.None);

        currentAxis = newAxis;
    }

    private void AlignPerpendicularForCurrentAxis(ref Vector2 position, float moveSpeed)
    {
        if (currentAxis == MoveAxis.Horizontal)
        {
            AlignPerpendicular(ref position, axisIsHorizontal: true, moveSpeed: moveSpeed);
        }
        else if (currentAxis == MoveAxis.Vertical)
        {
            AlignPerpendicular(ref position, axisIsHorizontal: false, moveSpeed: moveSpeed);
        }
    }

    private bool TryApplyCorridorAxisLock(Vector2 position, bool movingHorizontal, bool movingVertical, float moveSpeed)
    {
        float x0 = TileFloor(position.x, tileSize);
        float x1 = TileCeil(position.x, tileSize);
        float y0 = TileFloor(position.y, tileSize);
        float y1 = TileCeil(position.y, tileSize);

        float cx = movingVertical
            ? GetPerpendicularAlignmentTarget(position, axisIsHorizontal: false)
            : Mathf.Round(position.x / tileSize) * tileSize;
        float cy = movingHorizontal
            ? GetPerpendicularAlignmentTarget(position, axisIsHorizontal: true)
            : Mathf.Round(position.y / tileSize) * tileSize;

        if (movingHorizontal)
        {
            bool lrRow0 = SolidLRAt(cx, y0);
            bool lrRow1 = !lrRow0 && SolidLRAt(cx, y1);
            bool corridorVertical = (lrRow0 || lrRow1);

            LogCurve(
                $"AxisLock horizontal pos:{position} cx:{cx:F3} cy:{cy:F3} y0:{y0:F3} y1:{y1:F3} " +
                $"lrRow0:{lrRow0} lrRow1:{lrRow1} corridorVertical:{corridorVertical}",
                verbose: true);

            if (!corridorVertical)
                return false;

            LogCurve($"AxisLock horizontal -> SnapAndStop Y toward {cy:F3}");
            SnapAndStop(axisX: false, position, new Vector2(position.x, cy), moveSpeed);
            return true;
        }

        if (movingVertical)
        {
            bool udCol0 = SolidUDAt(x0, cy);
            bool udCol1 = !udCol0 && SolidUDAt(x1, cy);
            bool corridorHorizontal = (udCol0 || udCol1);

            LogCurve(
                $"AxisLock vertical pos:{position} cx:{cx:F3} cy:{cy:F3} x0:{x0:F3} x1:{x1:F3} " +
                $"udCol0:{udCol0} udCol1:{udCol1} corridorHorizontal:{corridorHorizontal}",
                verbose: true);

            if (!corridorHorizontal)
                return false;

            LogCurve($"AxisLock vertical -> SnapAndStop X toward {cx:F3}");
            SnapAndStop(axisX: true, position, new Vector2(cx, position.y), moveSpeed);
            return true;
        }

        return false;
    }

    private void SnapAndStop(bool axisX, Vector2 currentPos, Vector2 snapTarget, float moveSpeed)
    {
        if (Rigidbody != null)
            Rigidbody.linearVelocity = Vector2.zero;

        LogCurve(
            $"SnapAndStop axisX:{axisX} current:{currentPos} snapTarget:{snapTarget} " +
            $"moveSpeed:{moveSpeed:F4} dirBefore:{direction} hasInputBefore:{hasInput} axisBefore:{currentAxis}");

        direction = Vector2.zero;
        hasInput = false;
        currentAxis = MoveAxis.None;

        float snapStep = moveSpeed * Mathf.Max(1f, perpendicularAlignMultiplier);

        Vector2 snappedPos;
        if (axisX)
        {
            float newX = Mathf.MoveTowards(currentPos.x, snapTarget.x, snapStep);
            snappedPos = new Vector2(newX, currentPos.y);
        }
        else
        {
            float newY = Mathf.MoveTowards(currentPos.y, snapTarget.y, snapStep);
            snappedPos = new Vector2(currentPos.x, newY);
        }

        LogCurve($"SnapAndStop snappedPos:{snappedPos} snapStep:{snapStep:F4}");
        MovePositionPixelPerfect(snappedPos);
    }

    private void ApplyCenteringWhenSqueezed(ref Vector2 position, float moveSpeed, bool movingHorizontal, bool movingVertical)
    {
        float half = tileSize * 0.5f;

        bool squeezedX = movingVertical &&
            IsSolidAt(position + Vector2.left * half) && IsSolidAt(position + Vector2.right * half);
        bool squeezedY = movingHorizontal &&
            IsSolidAt(position + Vector2.up * half) && IsSolidAt(position + Vector2.down * half);

        if (squeezedX)
        {
            float targetX = GetPerpendicularAlignmentTarget(position, axisIsHorizontal: false);
            position.x = Mathf.MoveTowards(position.x, targetX, moveSpeed);
        }

        if (squeezedY)
        {
            float targetY = GetPerpendicularAlignmentTarget(position, axisIsHorizontal: true);
            position.y = Mathf.MoveTowards(position.y, targetY, moveSpeed);
        }
    }

    private void TrySlideIfBlocked(Vector2 position, float moveSpeed, bool movingHorizontal, bool movingVertical)
    {
        if (movingVertical)
        {
            float centerX = Mathf.Round(position.x / tileSize) * tileSize;
            float offsetX = Mathf.Abs(position.x - centerX);

            if (offsetX > SlideDeadZone)
                TrySlideHorizontally(position, moveSpeed);

            return;
        }

        if (movingHorizontal)
        {
            float centerY = Mathf.Round(position.y / tileSize) * tileSize;
            float offsetY = Mathf.Abs(position.y - centerY);

            if (offsetY > SlideDeadZone)
                TrySlideVertically(position, moveSpeed);
        }
    }

    private void AlignPerpendicular(ref Vector2 position, bool axisIsHorizontal, float moveSpeed)
    {
        if (tileSize <= 0.0001f)
            return;

        float alignStep = moveSpeed;
        Vector2 moveDir = direction;

        if (axisIsHorizontal)
        {
            float targetY = GetPerpendicularAlignmentTarget(position, axisIsHorizontal: true);
            float deltaY = position.y - targetY;

            if (Mathf.Abs(deltaY) <= alignEpsilon)
            {
                Vector2 snapped = new(position.x, targetY);
                bool canSnap = CanMovePerpendicularlyForTurnAssist(
                    position,
                    snapped,
                    moveDir,
                    axisIsHorizontal: true);

                LogCurve(
                    $"AlignPerpendicular H snapCheck pos:{position} targetY:{targetY:F3} deltaY:{deltaY:F4} " +
                    $"alignStep:{alignStep:F4} canSnap:{canSnap}",
                    verbose: true);

                if (canSnap)
                {
                    position.y = targetY;
                    ClearTurnAssistAlignmentTargetIfReached(position, axisIsHorizontal: true);
                }

                return;
            }

            float newY = Mathf.MoveTowards(position.y, targetY, alignStep);
            Vector2 nextCandidate = new(position.x, newY);
            bool canMove = CanMovePerpendicularlyForTurnAssist(
                position,
                nextCandidate,
                moveDir,
                axisIsHorizontal: true);

            LogCurve(
                $"AlignPerpendicular H pos:{position} targetY:{targetY:F3} deltaY:{deltaY:F4} " +
                $"newY:{newY:F3} alignStep:{alignStep:F4} canMove:{canMove}",
                verbose: true);

            if (canMove)
            {
                position.y = newY;
                ClearTurnAssistAlignmentTargetIfReached(position, axisIsHorizontal: true);
            }

            return;
        }

        float targetX = GetPerpendicularAlignmentTarget(position, axisIsHorizontal: false);
        float deltaX = position.x - targetX;

        if (Mathf.Abs(deltaX) <= alignEpsilon)
        {
            Vector2 snapped = new(targetX, position.y);
            bool canSnap = CanMovePerpendicularlyForTurnAssist(
                position,
                snapped,
                moveDir,
                axisIsHorizontal: false);

            LogCurve(
                $"AlignPerpendicular V snapCheck pos:{position} targetX:{targetX:F3} deltaX:{deltaX:F4} " +
                $"alignStep:{alignStep:F4} canSnap:{canSnap}",
                verbose: true);

            if (canSnap)
            {
                position.x = targetX;
                ClearTurnAssistAlignmentTargetIfReached(position, axisIsHorizontal: false);
            }

            return;
        }

        float newX = Mathf.MoveTowards(position.x, targetX, alignStep);
        Vector2 nextCandidate2 = new(newX, position.y);
        bool canMove2 = CanMovePerpendicularlyForTurnAssist(
            position,
            nextCandidate2,
            moveDir,
            axisIsHorizontal: false);

        LogCurve(
            $"AlignPerpendicular V pos:{position} targetX:{targetX:F3} deltaX:{deltaX:F4} " +
            $"newX:{newX:F3} alignStep:{alignStep:F4} canMove:{canMove2}",
            verbose: true);

        if (canMove2)
        {
            position.x = newX;
            ClearTurnAssistAlignmentTargetIfReached(position, axisIsHorizontal: false);
        }
    }

    private void TrySlideHorizontally(Vector2 position, float moveSpeed)
    {
        float leftCenter = Mathf.Floor(position.x / tileSize) * tileSize;
        float rightCenter = Mathf.Ceil(position.x / tileSize) * tileSize;

        Vector2 verticalStep = new(0f, direction.y * moveSpeed);

        bool leftFree = !IsBlocked(new Vector2(leftCenter, position.y) + verticalStep);
        bool rightFree = !IsBlocked(new Vector2(rightCenter, position.y) + verticalStep);

        LogCurve(
            $"TrySlideHorizontally pos:{position} moveSpeed:{moveSpeed:F4} leftCenter:{leftCenter:F3} rightCenter:{rightCenter:F3} " +
            $"leftFree:{leftFree} rightFree:{rightFree}");

        if (!leftFree && !rightFree)
            return;

        float targetX;

        if (leftFree && !rightFree) targetX = leftCenter;
        else if (rightFree && !leftFree) targetX = rightCenter;
        else targetX = Mathf.Abs(position.x - leftCenter) <= Mathf.Abs(position.x - rightCenter) ? leftCenter : rightCenter;

        LogCurve($"TrySlideHorizontally targetX:{targetX:F3}");

        if (Mathf.Abs(position.x - targetX) > CenterEpsilon)
        {
            float newX = Mathf.MoveTowards(position.x, targetX, moveSpeed);
            LogCurve($"TrySlideHorizontally centering X {position.x:F3} -> {newX:F3}");
            MovePositionPixelPerfect(new Vector2(newX, position.y));
        }
        else
        {
            Vector2 newPos = new Vector2(targetX, position.y) + verticalStep;
            bool blocked = IsBlocked(newPos);
            LogCurve($"TrySlideHorizontally advance newPos:{newPos} blocked:{blocked}");
            if (!blocked)
                MovePositionPixelPerfect(newPos);
        }
    }

    private void TrySlideVertically(Vector2 position, float moveSpeed)
    {
        float bottomCenter = Mathf.Floor(position.y / tileSize) * tileSize;
        float topCenter = Mathf.Ceil(position.y / tileSize) * tileSize;

        Vector2 horizontalStep = new(direction.x * moveSpeed, 0f);

        bool bottomFree = !IsBlocked(new Vector2(position.x, bottomCenter) + horizontalStep);
        bool topFree = !IsBlocked(new Vector2(position.x, topCenter) + horizontalStep);

        LogCurve(
            $"TrySlideVertically pos:{position} moveSpeed:{moveSpeed:F4} bottomCenter:{bottomCenter:F3} topCenter:{topCenter:F3} " +
            $"bottomFree:{bottomFree} topFree:{topFree}");

        if (!bottomFree && !topFree)
            return;

        float targetY;

        if (bottomFree && !topFree) targetY = bottomCenter;
        else if (topFree && !bottomFree) targetY = topCenter;
        else targetY = Mathf.Abs(position.y - bottomCenter) <= Mathf.Abs(position.y - topCenter) ? bottomCenter : topCenter;

        LogCurve($"TrySlideVertically targetY:{targetY:F3}");

        if (Mathf.Abs(position.y - targetY) > CenterEpsilon)
        {
            float newY = Mathf.MoveTowards(position.y, targetY, moveSpeed);
            LogCurve($"TrySlideVertically centering Y {position.y:F3} -> {newY:F3}");
            MovePositionPixelPerfect(new Vector2(position.x, newY));
        }
        else
        {
            Vector2 newPos = new Vector2(position.x, targetY) + horizontalStep;
            bool blocked = IsBlocked(newPos);
            LogCurve($"TrySlideVertically advance newPos:{newPos} blocked:{blocked}");
            if (!blocked)
                MovePositionPixelPerfect(newPos);
        }
    }

    protected bool IsSolidAt(Vector2 worldPosition)
    {
        Vector2 size = Vector2.one * (tileSize * 0.6f);

        int hitCount = GetObstacleHitCount(worldPosition, size);
        if (hitCount <= 0)
            return false;

        bool canPassDestructibles = MovementCanPassDestructibles;

        for (int i = 0; i < hitCount; i++)
        {
            var hit = obstacleOverlapBuffer[i];
            obstacleOverlapBuffer[i] = null;
            if (hit == null) continue;
            if (hit.gameObject == gameObject) continue;

            var hitBombEarly = hit.GetComponent<Bomb>();
            if (hitBombEarly != null && !hitBombEarly.IsSolid)
            {
                LogBombEscape(
                    $"IsSolidAt IGNORE trigger/non-solid bomb probe world:{worldPosition} bomb:{hitBombEarly.name} " +
                    $"bombPos:{hitBombEarly.GetLogicalPosition()} bombIsSolid:{hitBombEarly.IsSolid}",
                    verbose: true);

                continue;
            }

            if (hit.isTrigger) continue;

            if (MovementPassesTaggedObstacle(hit))
                continue;

            if (canPassDestructibles && hit.CompareTag("Destructibles"))
                continue;

            // The bomb just kicked is on its way. With a wall behind the player it would close the corridor and stop them.
            if (_lastAdjKickedBomb != null && IsKickMovingForMotor(_lastAdjKickedBomb)
                && hit.transform.IsChildOf(_lastAdjKickedBomb.transform))
                continue;

            if (CanMoveAwayFromSuddenDeathTile(hit, worldPosition))
                continue;

            if (hit.gameObject.layer == bombLayer)
            {
                var bomb = hitBombEarly != null ? hitBombEarly : hit.GetComponent<Bomb>();
                if (bomb != null)
                {
                    bool bombStillTrigger = !bomb.IsSolid;

                    LogBombEscape(
                        $"IsSolidAt bomb probe world:{worldPosition} bomb:{bomb.name} " +
                        $"bombPos:{bomb.GetLogicalPosition()} bombIsSolid:{bomb.IsSolid} " +
                        $"bombColliderIsTrigger:{bombStillTrigger} ownerIsMe:{(bomb.Owner == bombController)}",
                        verbose: true);

                    if (!bomb.IsSolid)
                        continue;
                }
            }

            return true;
        }

        return false;
    }

    protected bool IsBlocked(Vector2 targetPosition)
    {
        return IsBlockedAtPosition(targetPosition, direction, true);
    }

    private bool IsBlockedAtPosition(Vector2 targetPosition, Vector2 dirForSize, bool allowMovementAbilities = true)
    {
        // Replays may query collisions, but must never kick or mutate world objects.
        bool allowKickPrediction = allowMovementAbilities && predictLocally && !replayingNetworkTick;
        allowMovementAbilities &= !predictLocally;
        if (WaterCycleCurrent.BlocksPlayerForwardMovement(this, targetPosition))
            return true;

        Vector2 size = GetBlockProbeSize(dirForSize);

        int hitCount = GetObstacleHitCount(targetPosition, size);
        if (hitCount > 0)
        {
            bool canPassDestructibles = MovementCanPassDestructibles;

            for (int h = 0; h < hitCount; h++)
            {
                var hit = obstacleOverlapBuffer[h];
                obstacleOverlapBuffer[h] = null;
                if (hit == null) continue;
                if (hit.gameObject == gameObject) continue;

                var hitBombEarly = hit.GetComponent<Bomb>();
                if (hitBombEarly != null && !hitBombEarly.IsSolid)
                {
                    LogBombEscape(
                        $"IGNORE overlap non-solid bomb:{hitBombEarly.name} " +
                        $"target:{targetPosition} dir:{dirForSize} playerPos:{(Rigidbody != null ? Rigidbody.position : (Vector2)transform.position)} " +
                        $"bombPos:{hitBombEarly.GetLogicalPosition()}",
                        verbose: true);

                    continue;
                }

                if (hit.isTrigger) continue;

                if (MovementPassesTaggedObstacle(hit))
                    continue;

                if (canPassDestructibles && hit.CompareTag("Destructibles"))
                    continue;

                if (_lastAdjKickedBomb != null && IsKickMovingForMotor(_lastAdjKickedBomb)
                    && hit.transform.IsChildOf(_lastAdjKickedBomb.transform))
                    continue;

                if (CanMoveAwayFromSuddenDeathTile(hit, targetPosition))
                    continue;

                var hitBomb = hitBombEarly != null ? hitBombEarly : hit.GetComponent<Bomb>();
                if (hitBomb != null && !hitBomb.IsSolid)
                {
                    continue;
                }

                if (allowMovementAbilities || allowKickPrediction)
                {
                    for (int i = 0; i < movementAbilities.Length; i++)
                    {
                        var ability = movementAbilities[i];
                        if (ability != null && ability.IsEnabled && (!predictLocally || ability is BombKickAbility))
                        {
                            if (HandleBlockedHit(ability, hit, dirForSize))
                            {
                                if (IsKickMovingForMotor(hitBomb))
                                    _lastAdjKickedBomb = hitBomb;

                                return IsBlockedAtPosition(targetPosition, dirForSize, false);
                            }
                        }
                    }
                }

                if (hitBomb != null)
                {
                    LogBombEscape(
                        $"BLOCKED by SOLID collider bomb:{hitBomb.name} " +
                        $"target:{targetPosition} dir:{dirForSize} " +
                        $"playerPos:{(Rigidbody != null ? Rigidbody.position : (Vector2)transform.position)} " +
                        $"bombPos:{hitBomb.GetLogicalPosition()} " +
                        $"bombIsSolid:{hitBomb.IsSolid} " +
                        $"bombOwnerIsMe:{(hitBomb.Owner == bombController)}");
                }

                return true;
            }
        }

        bool hasBombPass = MovementCanPassBombs;
        if (!hasBombPass)
        {
            Vector2 myPos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

            if (predictLocally && insideNetworkTick && TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var placementFx) &&
                TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerInput>(out var placementInput) &&
                placementFx.BlocksPredictedPlacement(myPos, targetPosition, tileSize, placementInput.CurrentMovementTick)) return true;

            foreach (var bomb in Bomb.ActiveBombs)
            {
                if (bomb == null || bomb.HasExploded || bomb.IsBeingHeldByPowerGlove || bomb.ClientMotionNonBlocking)
                    continue;

                if (bomb.IsSolid || bomb.IsBeingPunched)
                    continue;

                Vector2 bombPos = bomb.GetLogicalPosition();

                bool overlapsTarget = IsInsideBombTileFootprint(targetPosition, bombPos);
                if (!overlapsTarget)
                    continue;

                bool overlapsCurrent = IsInsideBombTileFootprint(myPos, bombPos);
                bool physicallyStillInside = IsPhysicallyStillInsideTriggerBomb(bomb, myPos, targetPosition);

                var bombCollider = bomb.GetComponent<Collider2D>();

                LogBombEscape(
                    $"TriggerBombCheck bomb:{bomb.name} " +
                    $"myPos:{myPos} target:{targetPosition} dir:{dirForSize} bombPos:{bombPos} " +
                    $"overlapsCurrent:{overlapsCurrent} overlapsTarget:{overlapsTarget} " +
                    $"physicallyStillInside:{physicallyStillInside} " +
                    $"bombIsSolid:{bomb.IsSolid} bombColliderIsTrigger:{(bombCollider != null && bombCollider.isTrigger)} " +
                    $"bombOwnerIsMe:{(bomb.Owner == bombController)}",
                    verbose: true);

                if (overlapsCurrent)
                {
                    bool nearEdgeForKick = IsNearBombEdgeForEarlyKick(myPos, bombPos, dirForSize);

                    LogBombEscape(
                        $"InsideOwnOrSharedBomb bomb:{bomb.name} overlapsCurrent:true overlapsTarget:true " +
                        $"nearEdgeForKick:{nearEdgeForKick}",
                        verbose: true);

                    if ((allowMovementAbilities || allowKickPrediction) && nearEdgeForKick && bombCollider != null)
                    {
                        for (int i = 0; i < movementAbilities.Length; i++)
                        {
                            var ability = movementAbilities[i];
                            if (ability != null && ability.IsEnabled && (!predictLocally || ability is BombKickAbility))
                            {
                                if (HandleBlockedHit(ability, bombCollider, dirForSize))
                                {
                                    if (IsKickMovingForMotor(bomb))
                                        _lastAdjKickedBomb = bomb;

                                    return IsBlockedAtPosition(targetPosition, dirForSize, false);
                                }
                            }
                        }
                    }

                    continue;
                }

                if (bomb == _lastAdjKickedBomb && IsKickMovingForMotor(bomb))
                    continue;

                if (ShouldAllowForwardTraversalThroughOwnTriggerBomb(
                        bomb,
                        myPos,
                        dirForSize,
                        physicallyStillInside,
                        out Vector2 plantDir))
                {
                    CancelBombReentryCentering();

                    LogBombEscape(
                        $"ALLOW same-direction trigger bomb traversal bomb:{bomb.name} " +
                        $"myPos:{myPos} target:{targetPosition} bombPos:{bombPos} " +
                        $"currentDir:{NormalizeCardinal(dirForSize)} plantDir:{plantDir} " +
                        $"physicallyStillInside:{physicallyStillInside}",
                        verbose: false);

                    continue;
                }

                bool nearReentryKickEdge = IsNearBombReentryKickEdge(myPos, bombPos, dirForSize, BombKickMinCenterOffset);

                LogBombEscape(
                    $"REENTRY CHECK bomb:{bomb.name} " +
                    $"myPos:{myPos} target:{targetPosition} bombPos:{bombPos} " +
                    $"overlapsCurrent:{overlapsCurrent} overlapsTarget:{overlapsTarget} " +
                    $"physicallyStillInside:{physicallyStillInside} " +
                    $"nearReentryKickEdge:{nearReentryKickEdge}",
                    verbose: false);

                if (!nearReentryKickEdge)
                {
                    LogBombEscape(
                        $"ALLOW reentry trigger bomb traversal below kick threshold bomb:{bomb.name} " +
                        $"myPos:{myPos} target:{targetPosition} bombPos:{bombPos} " +
                        $"minCenterOffset:{BombKickMinCenterOffset:F3}",
                        verbose: false);

                    continue;
                }

                if ((allowMovementAbilities || allowKickPrediction) && bombCollider != null)
                {
                    for (int i = 0; i < movementAbilities.Length; i++)
                    {
                        var ability = movementAbilities[i];
                        if (ability != null && ability.IsEnabled && (!predictLocally || ability is BombKickAbility))
                        {
                            if (HandleBlockedHit(ability, bombCollider, dirForSize))
                            {
                                if (IsKickMovingForMotor(bomb))
                                    _lastAdjKickedBomb = bomb;

                                if (!nearReentryKickEdge)
                                {
                                    LogBombEscape(
                                        $"REENTRY kick handled before centering bomb:{bomb.name} " +
                                        $"myPos:{myPos} target:{targetPosition} bombPos:{bombPos} " +
                                        $"nearReentryKickEdge:{nearReentryKickEdge}",
                                        verbose: false);
                                }

                                CancelBombReentryCentering();
                                return IsBlockedAtPosition(targetPosition, dirForSize, false);
                            }
                        }
                    }
                }

                // Nothing left: the player is still inside of the tile and walks on as before.
                if (!IsNearBombReentryKickEdge(myPos, bombPos, dirForSize, Mathf.Max(BombKickMinCenterOffset, KickBlockOffset)))
                    continue;

                if (bombReentryCenteringActive)
                    bombReentryCenteringActive = false;

                Vector2 reentryCenterTarget = GetBombReentryCenterTarget(bombPos, dirForSize);

                LogBombEscape(
                    $"REENTRY CENTER START bomb:{bomb.name} " +
                    $"myPos:{myPos} targetCenter:{reentryCenterTarget} " +
                    $"hasBombKick:{(abilitySystem != null && abilitySystem.IsEnabled(BombKickAbility.AbilityId))}",
                    verbose: false);

                StartBombReentryCentering(myPos, reentryCenterTarget);

                LogBombEscape(
                    $"BLOCKED by REENTRY logic bomb:{bomb.name} " +
                    $"myPos:{myPos} target:{targetPosition} bombPos:{bombPos} " +
                    $"reason:cannot re-enter trigger bomb tile even with kick ability",
                    verbose: false);

                return true;
            }
        }

        return false;
    }

    private bool CanMoveAwayFromSuddenDeathTile(
        Collider2D obstacle,
        Vector2 targetPosition)
    {
        if (obstacle == null)
            return false;

        if (suddenDeathController == null ||
            !suddenDeathController.isActiveAndEnabled)
        {
            suddenDeathController = ComSceneObjects<BattleSuddenDeathController>.First();
        }

        if (suddenDeathController == null ||
            !suddenDeathController.SuddenDeathStarted)
        {
            return false;
        }

        Vector2 currentPosition = Rigidbody != null
            ? Rigidbody.position
            : (Vector2)transform.position;

        return suddenDeathController.CanMoveAwayFromActiveTile(
            obstacle,
            currentPosition,
            targetPosition);
    }

    public void NotifyBombPlanted(Bomb bomb, Vector2 movementDirectionAtPlant)
    {
        if (bomb == null)
            return;

        Vector2 storedDir = NormalizeCardinal(movementDirectionAtPlant);
        if (storedDir == Vector2.zero)
            storedDir = NormalizeCardinal(facingDirection);

        if (storedDir == Vector2.zero)
            storedDir = Vector2.down;

        _ownedBombPlantTraversal[bomb] = new BombPlantTraversalState
        {
            PlantDirection = storedDir,
            DirectionChangedSincePlant = false
        };

        LogBombEscape(
            $"Track planted bomb traversal bomb:{bomb.name} bombPos:{bomb.GetLogicalPosition()} " +
            $"storedDir:{storedDir}",
            verbose: true);
    }

    private void UpdateOwnedBombPlantTraversal(Vector2 currentDirection)
    {
        if (_ownedBombPlantTraversal.Count == 0)
            return;

        Vector2 normalizedCurrentDirection = NormalizeCardinal(currentDirection);
        List<Bomb> bombsToRemove = null;
        List<Bomb> bombsToLock = null;

        foreach (var kv in _ownedBombPlantTraversal)
        {
            Bomb bomb = kv.Key;
            BombPlantTraversalState state = kv.Value;

            if (bomb == null || bomb.HasExploded || bomb.IsBeingHeldByPowerGlove || bomb.ClientMotionNonBlocking || bomb.IsSolid || IsKickMovingForMotor(bomb) || bomb.Owner != bombController)
            {
                bombsToRemove ??= new List<Bomb>();
                bombsToRemove.Add(bomb);
                continue;
            }

            if (state.DirectionChangedSincePlant || normalizedCurrentDirection == Vector2.zero)
                continue;

            Vector2 plantDir = NormalizeCardinal(state.PlantDirection);
            if (plantDir == Vector2.zero)
                continue;

            float directionDot = Vector2.Dot(plantDir, normalizedCurrentDirection);
            if (directionDot > 0.1f)
                continue;

            bombsToLock ??= new List<Bomb>();
            bombsToLock.Add(bomb);
        }

        if (bombsToRemove != null)
        {
            for (int i = 0; i < bombsToRemove.Count; i++)
                _ownedBombPlantTraversal.Remove(bombsToRemove[i]);
        }

        if (bombsToLock == null)
            return;

        for (int i = 0; i < bombsToLock.Count; i++)
        {
            Bomb bomb = bombsToLock[i];
            if (bomb == null)
                continue;

            if (!_ownedBombPlantTraversal.TryGetValue(bomb, out BombPlantTraversalState state))
                continue;

            Vector2 plantDir = NormalizeCardinal(state.PlantDirection);
            state.DirectionChangedSincePlant = true;
            _ownedBombPlantTraversal[bomb] = state;

            LogBombEscape(
                $"Track planted bomb traversal LOCKED bomb:{bomb.name} bombPos:{bomb.GetLogicalPosition()} " +
                $"plantDir:{plantDir} currentDir:{normalizedCurrentDirection}",
                verbose: false);
        }
    }

    private bool ShouldAllowForwardTraversalThroughOwnTriggerBomb(
        Bomb bomb,
        Vector2 playerPos,
        Vector2 moveDir,
        bool physicallyStillInside,
        out Vector2 plantDir)
    {
        plantDir = Vector2.zero;

        if (!physicallyStillInside || bomb == null || bomb.Owner != bombController)
            return false;

        if (!_ownedBombPlantTraversal.TryGetValue(bomb, out BombPlantTraversalState state))
            return false;

        if (state.DirectionChangedSincePlant)
            return false;

        moveDir = NormalizeCardinal(moveDir);
        plantDir = NormalizeCardinal(state.PlantDirection);

        if (moveDir == Vector2.zero || plantDir == Vector2.zero)
            return false;

        float directionDot = Vector2.Dot(plantDir, moveDir);
        if (directionDot <= 0.1f)
            return false;

        Vector2 delta = playerPos - bomb.GetLogicalPosition();
        float signedAxisOffset =
            Mathf.Abs(moveDir.x) > 0.01f
                ? delta.x * Mathf.Sign(moveDir.x)
                : delta.y * Mathf.Sign(moveDir.y);

        return signedAxisOffset <= alignEpsilon;
    }

    private bool IsBlockedAtPositionIgnoringBomb(Vector2 targetPosition, Vector2 dirForSize, Bomb ignoreBomb)
    {
        Vector2 size = GetBlockProbeSize(dirForSize);

        int hitCount = GetObstacleHitCount(targetPosition, size);
        if (hitCount > 0)
        {
            bool canPassDestructibles = MovementCanPassDestructibles;

            for (int h = 0; h < hitCount; h++)
            {
                var hit = obstacleOverlapBuffer[h];
                obstacleOverlapBuffer[h] = null;
                if (hit == null) continue;
                if (hit.gameObject == gameObject) continue;

                var hitBombEarly = hit.GetComponent<Bomb>();
                if (hitBombEarly != null && !hitBombEarly.IsSolid)
                    continue;

                if (hit.isTrigger) continue;

                if (MovementPassesTaggedObstacle(hit))
                    continue;

                if (canPassDestructibles && hit.CompareTag("Destructibles"))
                    continue;

                if (ignoreBomb != null && hit.transform.IsChildOf(ignoreBomb.transform))
                    continue;

                var hitBomb = hitBombEarly != null ? hitBombEarly : hit.GetComponent<Bomb>();
                if (hitBomb != null && !hitBomb.IsSolid)
                    continue;

                return true;
            }
        }

        bool hasBombPass = MovementCanPassBombs;
        if (!hasBombPass)
        {
            Vector2 myPos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

            foreach (var bomb in Bomb.ActiveBombs)
            {
                if (bomb == null || bomb.HasExploded)
                    continue;

                if (bomb == ignoreBomb)
                    continue;

                if (bomb.IsSolid || bomb.IsBeingPunched)
                    continue;

                Vector2 bombPos = bomb.GetLogicalPosition();

                if (!IsInsideBombTileFootprint(targetPosition, bombPos))
                    continue;

                bool overlapsCurrent = IsInsideBombTileFootprint(myPos, bombPos);
                if (overlapsCurrent)
                    continue;

                return true;
            }
        }

        return false;
    }

    protected void SetDirection(Vector2 newDirection, AnimatedSpriteRenderer spriteRenderer)
    {
        if (visualOverrideActive || inactivityMountedDownOverride)
            return;

        if (IsRidingPlaying())
            return;

        direction = newDirection;
        if (newDirection != Vector2.zero)
            SetFacingDirection(newDirection, "SetDirection");

        if (IsSpriteLocked)
            return;

        var target = spriteRenderer != null ? spriteRenderer : activeSpriteRenderer;
        bool isIdle = direction == Vector2.zero;
        if (isIdle && AnimateFootstepsAtRest && !isMounted && target != null &&
            (target == spriteRendererDown || target == spriteRendererUp ||
             target == spriteRendererLeft || target == spriteRendererRight))
            isIdle = false;

        if (spriteRenderer == null)
        {
            if (activeSpriteRenderer != null)
            {
                activeSpriteRenderer.idle = isIdle;
                activeSpriteRenderer.RefreshFrame();
            }
            return;
        }

        if (IsPlayer())
            ApplyWalkAnimationTiming(spriteRenderer);

        if (activeSpriteRenderer != spriteRenderer)
        {
            if (activeSpriteRenderer != null)
                SetAnimEnabled(activeSpriteRenderer, false);

            spriteRenderer.idle = isIdle;
            SetAnimEnabled(spriteRenderer, true);
            activeSpriteRenderer = spriteRenderer;
        }
        else
        {
            activeSpriteRenderer.idle = isIdle;
            SetAnimEnabled(activeSpriteRenderer, true);
        }

        activeSpriteRenderer.RefreshFrame();
        ApplyFlipForHorizontal(facingDirection);
    }

    protected virtual void OnTriggerEnter2D(Collider2D other)
    {
        RegisterHazard(other);
        TryApplyHazardDamage(other);
    }

    protected virtual void OnTriggerStay2D(Collider2D other)
    {
        RegisterHazard(other);
        TryApplyHazardDamage(other);
    }

    protected virtual void OnTriggerExit2D(Collider2D other)
    {
        if (other == null)
            return;

        touchingHazards.Remove(other);
    }

    private void RegisterHazard(Collider2D other)
    {
        if (other == null)
            return;

        int layer = other.gameObject.layer;
        if (layer != explosionLayer && layer != enemyLayer)
            return;

        touchingHazards.Add(other);
    }

    private void TryApplyHazardDamage(Collider2D other)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (externalMovementOverride && !externalMovementAllowsHazardDamage)
            return;

        if (isDead || isEndingStage)
            return;

        if (other == null)
            return;

        int layer = other.gameObject.layer;
        if (layer != explosionLayer && layer != enemyLayer)
            return;

        if (layer == enemyLayer && other.GetComponentInParent<EnemyMovementController>() is { IsSubmerged: true })
            return;

        // The rival of an adventure and the enemies around it are on the same side.
        if (layer == enemyLayer && AdventureSession.IsBoss(playerId) && IsPlayer())
            return;

        if (layer == enemyLayer && ShelteredByBomb(other))
            return;

        if (Time.time < nextContactDamageTime)
            return;

        if (layer == explosionLayer && explosionInvulnerable)
        {
            return;
        }

        if (cachedHealth == null)
            cachedHealth = GetComponent<CharacterHealth>();

        if (cachedHealth != null && cachedHealth.IsInvulnerable)
        {
            return;
        }

        float cd = Mathf.Max(0.01f, contactDamageCooldownSeconds);

        if (IsPlayer() && IsRidingPlaying())
        {
            if (cachedCompanion == null)
                TryGetComponent(out cachedCompanion);

            if (cachedCompanion != null)
            {
                cachedCompanion.HandleDamageWhileMounting(1);
                nextContactDamageTime = Time.time + cd;
                return;
            }
        }

        if (IsPlayer() && isMounted)
        {
            var mountedHealth = GetMountedLouieHealth();
            if (mountedHealth != null && mountedHealth.IsInvulnerable)
                return;

            if (cachedCompanion == null)
                TryGetComponent(out cachedCompanion);

            if (cachedCompanion != null)
            {
                bool fromExplosion = (layer == explosionLayer);
                cachedCompanion.OnMountedLouieHit(1, fromExplosion);
                nextContactDamageTime = Time.time + cd;
                return;
            }

            if (cachedHealth != null)
            {
                cachedHealth.TakeDamage(1);
                nextContactDamageTime = Time.time + cd;
                return;
            }

            Kill();
            nextContactDamageTime = Time.time + cd;
            return;
        }

        if (cachedHealth != null)
        {
            bool fromExplosion = (layer == explosionLayer);

            if (fromExplosion &&
                cachedHealth.life <= 1 &&
                BattleRevengeSystem.Instance != null &&
                BattleRevengeSystem.Instance.TryHandleLethalRevengeHit(this, other))
            {
                nextContactDamageTime = Time.time + cd;
                return;
            }

            cachedHealth.TakeDamage(1, fromExplosion);
            nextContactDamageTime = Time.time + cd;
            return;
        }

        DeathSequence();
        nextContactDamageTime = Time.time + cd;
    }

    const float ShelterReach = 0.75f, ShelterSize = 1.3f;

    // Whoever stands on a bomb is out of reach for an enemy on the next tile, which can not enter this one.
    // Online the place of the player reaches the server a little late, so close to the bomb counts too.
    bool ShelteredByBomb(Collider2D enemy)
    {
        if (!QuickRooms.Active || !IsPlayer()) return false;
        var size = enemy.bounds.size;
        if (size.x > ShelterSize * tileSize || size.y > ShelterSize * tileSize) return false; // A giant does not care.
        var walker = enemy.GetComponentInParent<EnemyMovementController>();
        if (!walker) return false;
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (!bomb || bomb.HasExploded || bomb.IsBeingPunched || bomb.IsBeingKicked || bomb.IsBeingHeldByPowerGlove) continue;
            if (Shelters(bomb.GetLogicalPosition(), transform.position, walker.transform.position, tileSize)) return true;
        }
        return false;
    }

    public static bool Shelters(Vector2 bomb, Vector2 player, Vector2 enemy, float tile)
    {
        static float Gap(Vector2 way) => Mathf.Max(Mathf.Abs(way.x), Mathf.Abs(way.y));
        return Gap(player - bomb) <= ShelterReach * tile && Gap(enemy - bomb) > 0.5f * tile && Gap(enemy - bomb) > Gap(player - bomb);
    }

    private CharacterHealth GetMountedLouieHealth()
    {
        var louieMove = GetComponentInChildren<MountMovementController>(true);
        if (louieMove == null)
            return null;

        return louieMove.GetComponent<CharacterHealth>();
    }

    public virtual void Kill()
    {
        if (isEndingStage)
            return;

        deathRequestedByExplosion = false;

        if (!isDead)
            DeathSequence();
    }

    public virtual void KillByExplosion()
    {
        if (isEndingStage)
            return;

        deathRequestedByExplosion = true;

        if (!isDead)
            DeathSequence();
    }

    public void KillByHole()
    {
        if (isEndingStage)
            return;

        if (!isDead)
        {
            var glove = GetComponent<PowerGloveAbility>();
            if (glove != null && glove.IsEnabled)
                glove.TryDestroyHeldBombByHoleUsingBombController();

            HoleDeathSequence();
        }
    }

    public void KillByHoleFromPusher()
    {
        holeDeathRequestedByPusher = true;
        KillByHole();
    }

    private void BeginArenaRemovalCommon(bool notifyGameManagerDeath, bool resetStagePowerups)
    {
        isDead = true;
        inputLocked = true;
        inactivityMountedDownOverride = false;

        ResetDualInputAxes();

        if (spriteLock != null && spriteLock.IsLocked)
            spriteLock.EndLock();

        if (stunReceiver != null)
            stunReceiver.CancelStunForDeath();

        if (TryGetComponent<SkullDebuffController>(out var skullDebuff) && skullDebuff != null)
            skullDebuff.ClearForArenaRemoval();
        else
            ClearTemporarySkullVisual();

        if (cachedHealth == null)
            cachedHealth = GetComponent<CharacterHealth>();

        if (cachedHealth != null)
        {
            cachedHealth.SetExternalInvulnerability(false);
            cachedHealth.StopInvulnerability();
        }

        if (TryGetComponent<PowerGloveAbility>(out var glove) && glove != null)
            glove.DestroyHeldBombIfHolding();

        if (IsPlayer() &&
            notifyGameManagerDeath &&
            checkWinStateOnDeath &&
            !Rising &&
            !battleRevengeSwapDeathPending)
        {
            if (!BossRushSession.IsActive &&
                !IsBattleModeScene() &&
                !AdventureSession.IsBoss(playerId) &&
                SaveSystem.GetActiveNormalGameDifficulty() == Assets.Scripts.SaveSystem.NormalGameDifficulty.Hardcore)
            {
                GameSession.Instance?.MarkHardcorePlayerEliminated(playerId);
            }

            var gm = FrameObjectCache<GameManager>.Any();
            if (gm != null)
                gm.NotifyPlayerDeathStarted(this);
        }

        touchingHazards.Clear();

        if (IsPlayer())
        {
            if (TryGetComponent<MountEggQueue>(out var q) && q != null)
                q.ClearQueueNow(resetHistoryToOwner: true, animateShift: false);

            if (resetStagePowerups)
                PlayerPersistentStats.StageResetTemporaryPowerupsOnDeath(playerId);
        }

        if (abilitySystem != null)
            abilitySystem.DisableAll();

        if (bombController != null)
            bombController.enabled = false;

        if (Rigidbody != null)
        {
            Rigidbody.linearVelocity = Vector2.zero;
            Rigidbody.simulated = false;
        }

        if (TryGetComponent(out Collider2D col) && col != null)
            col.enabled = false;
    }

    // Has fallen in a run of the Roguelike mode and stands up again when the animation is over.
    public bool Rising { get; private set; }

    public void RiseAgain(Vector2 place)
    {
        Rising = false;
        RespawnFromBattleRevenge(place, 3f, 0.1f);
        ForceIdleFacing(Vector2.down, "RiseAgain");
        if (Assets.Scripts.Netcode.NetSync.IsServer &&
            TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerState>(out var state) && state.isServer)
            state.ServerFinishRevengeReturn(forceRespawn: true);
    }

    private void BeginDeathCommon()
    {
        Rising = IsPlayer() && RogueCombat.Rises(this, bombController);
        BeginArenaRemovalCommon(notifyGameManagerDeath: true, resetStagePowerups: true);
    }

    protected virtual void DeathSequence()
    {
        if (isDead || isEndingStage)
            return;

        NotifyHudPortraitDeathIfPlayer();

        holeDeathInProgress = false;

        BeginDeathCommon();

        if (audioSource != null && deathSfx != null)
            GameAudioSettings.PlaySfx(audioSource, deathSfx);

        DisableAllFootSprites();
        DisableAllMountedSprites();

        SetAnimEnabled(spriteRendererCheering, false);
        SetAnimEnabled(spriteRendererEndStage, false);
        SetAnimEnabled(spriteRendererDeath, false);
        SetAnimEnabled(spriteRendererDeathByExplosion, false);
        SetAnimEnabled(spriteRendererFall, false);

        AnimatedSpriteRenderer deathRendererToUse =
            deathRequestedByExplosion && spriteRendererDeathByExplosion != null
                ? spriteRendererDeathByExplosion
                : spriteRendererDeath;

        if (deathRendererToUse != null)
        {
            SetAnimEnabled(deathRendererToUse, true);
            deathRendererToUse.idle = false;
            deathRendererToUse.loop = false;
            deathRendererToUse.pingPong = false;
            deathRendererToUse.CurrentFrame = 0;
            activeSpriteRenderer = deathRendererToUse;
            deathRendererToUse.RefreshFrame();
        }
        else if (activeSpriteRenderer != null)
        {
            SetAnimEnabled(activeSpriteRenderer, true);
            activeSpriteRenderer.idle = true;
            activeSpriteRenderer.loop = false;
            activeSpriteRenderer.RefreshFrame();
        }

        Invoke(nameof(OnDeathSequenceEnded), deathDisableSeconds);
    }

    // Rede (client-auth): o DONO toca a PRÓPRIA animação de morte localmente ao
    // saber que morreu (life==0 replicado pelo host). Só o VISUAL — o gameplay
    // da morte (teardown, GameManager, eliminação/desativação) segue host-
    // autoritativo. O renderer ligado aqui auto-avança no dono e o
    // NetworkPlayerAnimation o amostra e replica aos demais clientes.
    // Rede: som da morte no cliente (era host-only no DeathSequence). Tocado por
    // TODOS os clientes na transição life==0, para todos ouvirem a eliminação.
    public void PlayDeathSfxLocal()
    {
        if (audioSource != null && deathSfx != null)
            GameAudioSettings.PlaySfx(audioSource, deathSfx);
    }

    public void PlayDeathVisualLocal(bool byExplosion)
    {
        // Desliga TODOS os renderers (incl. movimento/cornered/timeOver/montaria)
        // para que só o de morte fique habilitado — o NetworkPlayerAnimation
        // amostra o primeiro renderer ligado, então não pode sobrar outro.
        SetAllSpritesVisible(false);
        DisableAllFootSprites();
        DisableAllMountedSprites();

        AnimatedSpriteRenderer deathRendererToUse =
            byExplosion && spriteRendererDeathByExplosion != null
                ? spriteRendererDeathByExplosion
                : spriteRendererDeath;

        if (deathRendererToUse != null)
        {
            SetAnimEnabled(deathRendererToUse, true);
            deathRendererToUse.idle = false;
            deathRendererToUse.loop = false;
            deathRendererToUse.pingPong = false;
            deathRendererToUse.CurrentFrame = 0;
            activeSpriteRenderer = deathRendererToUse;
            deathRendererToUse.RefreshFrame();
        }
    }

    protected virtual void OnDeathSequenceEnded()
    {
        deathRequestedByExplosion = false;

        if (battleRevengeSwapDeathPending)
        {
            battleRevengeSwapDeathPending = false;

            Action callback = battleRevengeSwapDeathCompleted;
            battleRevengeSwapDeathCompleted = null;

            callback?.Invoke();
            return;
        }

        if (Rising && RogueDirector.Instance)
        {
            RogueDirector.Instance.Raise(this);
            return;
        }

        if (HasEasyNormalGameRespawn)
        {
            RespawnFromBattleRevenge(normalGameRespawnPosition, 2.5f, 0.1f);
            var spawner = FindAnyObjectByType<PlayersSpawner>();
            bool faceUp = StageMechaIntroController.Instance != null ||
                (spawner != null && spawner.IsBossStage);
            ForceIdleFacing(faceUp ? Vector2.up : Vector2.down, "EasyNormalGameRespawn");
            // Easy revival has no Revenge arc/elimination phase, but clients still
            // need the approved reset of death, loadout, position and input history.
            if (Assets.Scripts.Netcode.NetSync.IsServer &&
                TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerState>(out var state) && state.isServer)
                state.ServerFinishRevengeReturn(forceRespawn: true);
            return;
        }

        BattleRevengeSystem.Instance?.HandlePlayerDeathCompleted(this);
        Died?.Invoke(this);

        // F5a — online: replica a eliminação para o cliente desativar o clone
        // (o Mirror não sincroniza SetActive). Só na morte "real" (o retorno
        // antecipado do revenge-swap acima não passa por aqui).
        if (Assets.Scripts.Netcode.NetSync.IsServer &&
            TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerState>(out var netState) &&
            netState != null)
        {
            netState.ServerMarkEliminated();
        }

        gameObject.SetActive(false);

        if (CompareTag("BossBomber"))
            return;

        if (!checkWinStateOnDeath)
            return;
    }

    public void RemoveForBattleRevengeSwap()
    {
        if (isEndingStage)
            return;

        CancelInvoke(nameof(OnDeathSequenceEnded));
        holeDeathInProgress = false;
        deathRequestedByExplosion = false;

        if (_holeDeathVisualRoutine != null)
        {
            StopCoroutine(_holeDeathVisualRoutine);
            _holeDeathVisualRoutine = null;
        }

        NotifyHudPortraitDeathIfPlayer();
        BeginArenaRemovalCommon(notifyGameManagerDeath: false, resetStagePowerups: false);

        if (cachedCompanion == null)
            TryGetComponent(out cachedCompanion);

        if (cachedCompanion != null)
            cachedCompanion.ClearMountedStateForForcedArenaRemoval();

        transform.localScale = Vector3.one;
        SetAllSpritesVisible(false);
        if (Assets.Scripts.Netcode.NetSync.IsServer && TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerState>(out var networkState) && networkState.isServer)
            networkState.ServerMarkEliminated();
        gameObject.SetActive(false);
    }

    public void RespawnFromBattleRevenge(Vector2 worldPosition, float invulnerabilitySeconds, float blinkInterval, bool confirmedNetworkPresentation = false)
    {
        CancelInvoke(nameof(OnDeathSequenceEnded));
        holeDeathInProgress = false;
        deathRequestedByExplosion = false;
        isEndingStage = false;
        isDead = false;
        inputLocked = false;
        inactivityMountedDownOverride = false;
        nextContactDamageTime = 0f;
        direction = Vector2.zero;
        hasInput = false;

        if (_holeDeathVisualRoutine != null)
        {
            StopCoroutine(_holeDeathVisualRoutine);
            _holeDeathVisualRoutine = null;
        }

        ResetDualInputAxes();
        ResetSingleInputTurnState();
        touchingHazards.Clear();

        if (spriteLock != null && spriteLock.IsLocked)
            spriteLock.EndLock();

        if (cachedCompanion == null)
            TryGetComponent(out cachedCompanion);

        if (cachedCompanion != null)
        {
            if (confirmedNetworkPresentation) { cachedCompanion.HideMountVisualClient(); SetMountedOnLouie(false); }
            else cachedCompanion.ClearMountedStateForForcedArenaRemoval();
        }

        if (TryGetComponent<PowerGloveAbility>(out var glove) && glove != null)
        {
            if (confirmedNetworkPresentation) glove.NetVisualHardStop();
            else glove.DestroyHeldBombIfHolding();
        }

        if (Rigidbody != null)
        {
            Rigidbody.simulated = true;
            Rigidbody.linearVelocity = Vector2.zero;
            Rigidbody.angularVelocity = 0f;
            Rigidbody.position = worldPosition;
            InvalidateObstacleProbes();
        }

        transform.position = new Vector3(worldPosition.x, worldPosition.y, transform.position.z);
        transform.localScale = Vector3.one;

        if (TryGetComponent(out Collider2D col) && col != null)
            col.enabled = true;

        if (cachedHealth == null)
            cachedHealth = GetComponent<CharacterHealth>();

        int respawnLife = cachedHealth != null ? Mathf.Max(1, cachedHealth.life) : 1;
        cachedHealth?.ResetForRespawn(respawnLife);

        if (bombController != null)
        {
            bombController.enabled = true;
            if (!confirmedNetworkPresentation) PlayerPersistentStats.LoadInto(playerId, this, bombController);
            bombController.ResetRuntimeStateAfterRespawn();
        }

        CacheMovementAbilities();
        if (!confirmedNetworkPresentation) SyncMountedFromPersistent();
        ApplySpeedInternal(speedInternal);
        SetExplosionInvulnerable(false);
        SetExternalVisualSuppressed(false);
        EnableExclusiveFromState();

        if (cachedHealth != null && invulnerabilitySeconds > 0f)
            cachedHealth.StartSpawnInvulnerability(invulnerabilitySeconds, blinkInterval);

        PortraitStates = 0;
        NotifyHudPortraitRespawnIfPlayer();
        if (Assets.Scripts.Netcode.NetSync.IsServer && TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerState>(out var networkState) && networkState.isServer)
            networkState.ServerFinishRevengeReturn();
    }

    public void SetBattleRevengeJumpInvulnerabilityNoBlink(bool enabled)
    {
        if (cachedHealth == null)
            cachedHealth = GetComponent<CharacterHealth>();

        cachedHealth?.SetExternalInvulnerability(enabled);
    }

    private void HoleDeathSequence()
    {
        if (isDead || isEndingStage)
            return;

        NotifyHudPortraitDeathIfPlayer();

        holeDeathInProgress = true;
        bool usePusherHoleDeathVisual = holeDeathRequestedByPusher;
        holeDeathRequestedByPusher = false;

        BeginDeathCommon();

        PlayHoleDeathSfx();

        DisableAllFootSprites();
        DisableAllMountedSprites();

        SetAnimEnabled(spriteRendererCheering, false);
        SetAnimEnabled(spriteRendererEndStage, false);
        SetAnimEnabled(spriteRendererDeath, false);
        SetAnimEnabled(spriteRendererDeathByExplosion, false);
        SetAnimEnabled(spriteRendererFall, false);

        var r = PickRendererForHoleDeathVisual(usePusherHoleDeathVisual);
        activeSpriteRenderer = r;

        if (useHoleDeathSinkVisual && r != null)
        {
            if (_holeDeathVisualRoutine != null)
                StopCoroutine(_holeDeathVisualRoutine);

            _holeDeathVisualRoutine = StartCoroutine(HoleDeathSinkVisualRoutine(r));
        }
        else if (r != null)
        {
            SetAnimEnabled(r, true);
            r.idle = false;
            r.loop = true;
            r.pingPong = false;
            r.CurrentFrame = 0;
            r.RefreshFrame();
        }

        Invoke(nameof(OnDeathSequenceEnded), deathDisableSeconds);
    }

    private void PlayHoleDeathSfx()
    {
        if (audioSource == null || holeDeathSfx == null)
            return;

        if (audioSource.isPlaying)
            audioSource.Stop();

        audioSource.loop = false;
        GameAudioSettings.PlaySfxClip(audioSource, holeDeathSfx, holeDeathSfxVolume);
    }

    private AnimatedSpriteRenderer PickRendererForHoleDeathVisual(bool preferPusherHoleDeathVisual)
    {
        if (preferPusherHoleDeathVisual && spriteRendererFall != null)
            return spriteRendererFall;

        if (spriteRendererFall != null)
            return spriteRendererFall;

        if (activeSpriteRenderer != null)
            return activeSpriteRenderer;

        if (isMounted)
        {
            var r = PickMountedRenderer(facingDirection);
            if (r != null)
                return r;
        }

        return spriteRendererDown != null ? spriteRendererDown : null;
    }

    private IEnumerator HoleDeathSinkVisualRoutine(AnimatedSpriteRenderer r)
    {
        if (r == null)
            yield break;

        SetAnimEnabled(r, true);
        r.idle = false;
        r.loop = true;
        r.pingPong = false;
        r.CurrentFrame = 0;
        r.RefreshFrame();

        var srs = GetComponentsInChildren<SpriteRenderer>(true);
        if (srs == null || srs.Length == 0)
            yield break;

        var startColors = new Color[srs.Length];
        for (int i = 0; i < srs.Length; i++)
            startColors[i] = srs[i] != null ? srs[i].color : Color.white;

        Transform root = transform;
        Vector3 startScale = root.localScale;

        float dur = Mathf.Max(0.05f, holeDeathSinkSeconds);
        float t = 0f;

        while (t < dur)
        {
            t += Time.deltaTime;
            float a = Mathf.Clamp01(t / dur);
            float eased = holeDeathSinkCurve != null ? holeDeathSinkCurve.Evaluate(a) : a;

            root.localScale = Vector3.LerpUnclamped(startScale, Vector3.zero, eased);

            for (int i = 0; i < srs.Length; i++)
            {
                var sr = srs[i];
                if (sr == null) continue;

                Color sc = startColors[i];
                Color endColor = new Color(0f, 0f, 0f, sc.a);

                sr.color = Color.LerpUnclamped(sc, endColor, eased);
            }

            yield return null;
        }

        root.localScale = Vector3.zero;

        for (int i = 0; i < srs.Length; i++)
        {
            var sr = srs[i];
            if (sr == null) continue;

            Color sc = startColors[i];
            sr.color = new Color(0f, 0f, 0f, sc.a);
        }
    }

    internal byte PortraitStates { get; set; }

    internal void NotifyHudPortraitDeathIfPlayer()
    {
        if (!IsPlayer())
            return;

        var hud = FrameObjectCache<HudPortraitInGridLayout>.AnyTracked();
        if (hud != null)
            hud.OnPlayerDied(PlayerId);

        var battleHud = FrameObjectCache<BattleModeHud>.AnyTracked();
        if (battleHud != null)
            battleHud.OnPlayerDied(PlayerId);
    }

    private void NotifyHudPortraitRespawnIfPlayer()
    {
        if (!IsPlayer())
            return;

        var hud = FrameObjectCache<HudPortraitInGridLayout>.AnyTracked();
        if (hud != null)
            hud.OnPlayerRespawn(PlayerId);

        var battleHud = FrameObjectCache<BattleModeHud>.AnyTracked();
        if (battleHud != null)
            battleHud.OnPlayerRespawn(PlayerId);
    }

    public void CancelPlayerPoses()
    {
        if (TryGetComponent<CorneredAnimation>(out var cornered))
            cornered.CancelForExternalOverride();
        if (TryGetComponent<InactivityAnimation>(out var inactivity))
            inactivity.CancelForExternalOverride();
        CancelResultPose();
    }

    private void CancelResultPose()
    {
        if (!resultPoseActive)
            return;

        resultPoseActive = false;
        SetAnimEnabled(spriteRendererEndStage, false);
        SetAnimEnabled(spriteRendererCheering, false);
        SetAnimEnabled(spriteRendererTimeOver, false);
        SetAnimEnabled(spriteRendererCornered, false);
        if (isMounted)
        {
            var mount = GetComponentInChildren<MountVisualController>(true);
            if (mount != null)
                mount.CancelResultPose();
        }
        // Keep the round/portal flow locked; only release its presentation.
        ForceIdleFacing(Vector2.down);
    }

    public void PlayEndStageSequence(Vector2 portalCenter, bool snapToPortalCenter)
    {
        CancelPlayerPoses();
        resultPoseActive = true;
        SetSuppressInactivityAnimation(true);
        if (IsPlayer())
            HudPortraitStateNotifier.Set(this, HudPortraitState.Victory, true);

        if (cachedCompanion == null)
            TryGetComponent(out cachedCompanion);

        bool canceledRidingTransition = cachedCompanion != null
            && cachedCompanion.CancelRidingTransitionForEndStage();

        if (cachedRiding == null)
            TryGetComponent(out cachedRiding);

        if (!canceledRidingTransition && cachedRiding != null && cachedRiding.IsPlaying)
            cachedRiding.CancelRiding();

        isEndingStage = true;
        SetExternalVisualSuppressed(false);
        SetVisualOverrideActive(false);
        SetExternalMovementOverride(false);
        SetExplosionInvulnerable(true);

        if (abilitySystem != null)
            abilitySystem.DisableAll();

        inputLocked = true;
        inactivityMountedDownOverride = false;
        ResetDualInputAxes();

        if (spriteLock != null && spriteLock.IsLocked)
            spriteLock.EndLock();

        if (bombController != null)
            bombController.enabled = false;

        if (Rigidbody != null)
        {
            Rigidbody.linearVelocity = Vector2.zero;

            if (snapToPortalCenter)
                Rigidbody.position = portalCenter;
                InvalidateObstacleProbes();
        }

        if (snapToPortalCenter)
        {
            Vector3 snappedPosition = transform.position;
            snappedPosition.x = portalCenter.x;
            snappedPosition.y = portalCenter.y;
            transform.position = snappedPosition;
        }

        direction = Vector2.zero;
        hasInput = false;

        DisableAllFootSprites();
        DisableAllMountedSprites();

        SetAnimEnabled(spriteRendererDeath, false);
        SetAnimEnabled(spriteRendererDeathByExplosion, false);
        SetAnimEnabled(spriteRendererCheering, false);
        SetAnimEnabled(spriteRendererEndStage, false);
        SetAnimEnabled(spriteRendererFall, false);

        if (isMounted)
        {
            SetFacingDirection(Vector2.down, "PlayEndStageSequence");

            var r = PickMountedRenderer(Vector2.down);
            if (r == null)
                r = mountedSpriteDown != null ? mountedSpriteDown : spriteRendererDown;

            if (r != null)
            {
                SetAnimEnabled(r, true);
                r.idle = true;
                r.loop = false;
                r.pingPong = false;
                r.RefreshFrame();
                activeSpriteRenderer = r;
            }

            if (cachedCompanion == null)
                TryGetComponent(out cachedCompanion);

            if (cachedCompanion != null)
                cachedCompanion.TryPlayMountedLouieEndStage(endStageTotalTime, endStageFrameCount);

            return;
        }

        var endSprite = spriteRendererEndStage != null ? spriteRendererEndStage : spriteRendererDown;

        if (endSprite != null)
        {
            SetAnimEnabled(endSprite, true);
            endSprite.idle = false;
            endSprite.loop = false;
            endSprite.pingPong = false;
            endSprite.CurrentFrame = 0;
            endSprite.RefreshFrame();

            if (endStageFrameCount > 0)
                endSprite.animationTime = endStageTotalTime / endStageFrameCount;

            activeSpriteRenderer = endSprite;
        }
    }

    public void PlayBattleTimeUpSequence()
    {
        CancelPlayerPoses();
        resultPoseActive = true;
        SetSuppressInactivityAnimation(true);
        if (IsPlayer())
            HudPortraitStateNotifier.Set(this, HudPortraitState.TimeUp, true);

        if (cachedCompanion == null)
            TryGetComponent(out cachedCompanion);

        bool canceledRidingTransition = cachedCompanion != null
            && cachedCompanion.CancelRidingTransitionForEndStage();

        if (cachedRiding == null)
            TryGetComponent(out cachedRiding);

        if (!canceledRidingTransition && cachedRiding != null && cachedRiding.IsPlaying)
            cachedRiding.CancelRiding();

        SetExternalVisualSuppressed(false);
        SetVisualOverrideActive(false);
        SetExternalMovementOverride(false);

        isEndingStage = true;
        SetExplosionInvulnerable(true);

        CharacterHealth[] healths = GetComponentsInChildren<CharacterHealth>(true);
        for (int i = 0; i < healths.Length; i++)
            healths[i]?.SetExternalInvulnerability(true);

        if (abilitySystem != null)
            abilitySystem.DisableAll();

        inputLocked = true;
        inactivityMountedDownOverride = false;
        ResetDualInputAxes();

        if (spriteLock != null && spriteLock.IsLocked)
            spriteLock.EndLock();

        if (bombController != null)
            bombController.enabled = false;

        if (Rigidbody != null)
            Rigidbody.linearVelocity = Vector2.zero;

        direction = Vector2.zero;
        hasInput = false;

        if (TryGetComponent<InactivityAnimation>(out var inactivity) && inactivity != null)
            inactivity.CancelForExternalOverride();

        SetSuppressInactivityAnimation(true);
        PlayBattleTimeUpDefeatVisual();
    }

    private void PlayBattleTimeUpDefeatVisual()
    {
        DisableAllFootSprites();
        DisableAllMountedSprites();

        SetAnimEnabled(spriteRendererDeath, false);
        SetAnimEnabled(spriteRendererDeathByExplosion, false);
        SetAnimEnabled(spriteRendererCheering, false);
        SetAnimEnabled(spriteRendererEndStage, false);
        SetAnimEnabled(spriteRendererFall, false);
        SetAnimEnabled(spriteRendererBall, false);
        SetAnimEnabled(spriteRendererCornered, false);
        SetAnimEnabled(spriteRendererTimeOver, false);

        SetFacingDirection(Vector2.down, "PlayBattleTimeUpDefeatVisual");

        if (isMounted)
        {
            var r = PickMountedRenderer(Vector2.down);
            if (r == null)
                r = mountedSpriteDown != null ? mountedSpriteDown : spriteRendererDown;

            if (r != null)
            {
                SetAnimEnabled(r, true);
                r.idle = true;
                r.loop = false;
                r.pingPong = false;
                r.RefreshFrame();
                activeSpriteRenderer = r;
            }

            var mountVisual = GetComponentInChildren<MountVisualController>(true);
            if (mountVisual != null)
                mountVisual.SetCornered(true);

            return;
        }

        AnimatedSpriteRenderer defeatRenderer = ResolveTimeOverRenderer();
        if (defeatRenderer == null)
            defeatRenderer = spriteRendererDown;

        if (defeatRenderer == null)
            return;

        SetAnimEnabled(defeatRenderer, true);
        bool hasTimeOverAnimation =
            defeatRenderer.animationSprite != null &&
            defeatRenderer.animationSprite.Length > 0;

        defeatRenderer.idle = !hasTimeOverAnimation;
        defeatRenderer.loop = true;
        defeatRenderer.CurrentFrame = 0;
        defeatRenderer.RefreshFrame();
        activeSpriteRenderer = defeatRenderer;
    }

    private AnimatedSpriteRenderer ResolveTimeOverRenderer()
    {
        if (spriteRendererTimeOver != null)
            return spriteRendererTimeOver;

        AnimatedSpriteRenderer[] renderers = GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            AnimatedSpriteRenderer renderer = renderers[i];
            if (renderer != null && renderer.gameObject.name == "TimeOver")
            {
                spriteRendererTimeOver = renderer;
                return spriteRendererTimeOver;
            }
        }

        return null;
    }

    public void SetSuppressInactivityAnimation(bool suppress)
    {
        suppressInactivityAnimation = suppress;

        if (suppressInactivityAnimation)
        {
            SetInactivityMountedDownOverride(false);
            SetVisualOverrideActive(false);
        }
    }

    public void SetInputLocked(bool locked, bool forceIdle, Vector2 idleFacing)
    {
        inputLocked = locked;
        if (locked) ResetDualInputAxes();

        if (locked && forceIdle)
            ForceIdleFacing(idleFacing, "SetInputLockedFacing");
    }

    public void SetInputLocked(bool locked, bool forceIdle)
    {
        inputLocked = locked;
        if (locked) ResetDualInputAxes();

        if (locked && forceIdle)
            ForceIdleUp();
    }

    public void SetInputLocked(bool locked)
    {
        SetInputLocked(locked, true);
    }

    public void ForceIdleFacing(Vector2 faceDir, string reason = "ForceIdleFacing")
    {
        direction = Vector2.zero;
        hasInput = false;
        ResetDualInputAxes();

        faceDir = NormalizeCardinal(faceDir);
        if (faceDir == Vector2.zero)
            faceDir = Vector2.down;

        SetFacingDirection(faceDir, reason);

        DisableAllFootSprites();
        DisableAllMountedSprites();

        AnimatedSpriteRenderer target = isMounted ? PickMountedRenderer(faceDir) : PickFootRenderer(faceDir);
        if (target == null)
            target = isMounted ? mountedSpriteDown : spriteRendererDown;

        SetDirection(Vector2.zero, target);
    }

    public void ForceIdleUp()
    {
        direction = Vector2.zero;
        hasInput = false;
        ResetDualInputAxes();

        SetFacingDirection(Vector2.up, "ForceIdleUp");

        DisableAllFootSprites();
        DisableAllMountedSprites();

        if (spriteRendererUp != null)
            SetDirection(Vector2.zero, spriteRendererUp);
        else
            SetDirection(Vector2.zero, activeSpriteRenderer);
    }

    public void ForceIdleUpConsideringMount()
    {
        ForceMountedUpExclusive();
    }

    public void ForceMountedUpExclusive()
    {
        direction = Vector2.zero;
        hasInput = false;
        ResetDualInputAxes();

        SetFacingDirection(Vector2.up, "ForceMountedUpExclusive");

        if (!isMounted)
        {
            ForceIdleUp();
            return;
        }

        DisableAllFootSprites();
        DisableAllMountedSprites();

        var up = PickMountedRenderer(Vector2.up);
        if (up == null)
            up = mountedSpriteUp != null ? mountedSpriteUp : spriteRendererUp;

        if (up != null)
        {
            EnableOnlyPlayerSpriteOutsideMountVisual(up);
            SetAnimEnabled(up, true);
            up.idle = true;
            up.loop = false;
            up.RefreshFrame();
            activeSpriteRenderer = up;
        }

        var rider = GetComponentInChildren<MountVisualController>(true);
        if (rider != null)
            rider.ForceOnlyUpEnabled();
    }

    public void SetExplosionInvulnerable(bool value)
    {
        explosionInvulnerable = value;
    }

    protected void ApplyFlipForHorizontal(Vector2 dir)
    {
        if (activeSpriteRenderer == null)
            return;

        if (!activeSpriteRenderer.TryGetComponent(out SpriteRenderer sr) || sr == null)
            return;

        if (!activeSpriteRenderer.allowFlipX)
        {
            sr.flipX = false;
            return;
        }

        if (dir == Vector2.right) sr.flipX = true;
        else if (dir == Vector2.left) sr.flipX = false;
    }

    public void SetVisualOverrideActive(bool active)
    {
        if (inactivityMountedDownOverride && !active)
            return;

        visualOverrideActive = active;

        if (visualOverrideActive)
        {
            SetAllSpritesVisible(false);
            return;
        }

        if (isDead || isEndingStage || IsRidingPlaying())
            return;

        EnableExclusiveFromState();
    }

    public void SetInactivityMountedDownOverride(bool on)
    {
        if (inactivityMountedDownOverride == on)
            return;

        inactivityMountedDownOverride = on;

        if (on)
        {
            if (!isMounted)
            {
                inactivityMountedDownOverride = false;
                return;
            }

            visualOverrideActive = true;

            SetAllSpritesVisible(false);
            DisableAllFootSprites();
            DisableAllMountedSprites();

            var r = PickMountedRenderer(Vector2.down);
            if (r == null)
                r = mountedSpriteDown != null ? mountedSpriteDown : spriteRendererDown;

            if (r != null)
            {
                SetAnimEnabled(r, true);
                r.idle = true;
                r.loop = false;
                r.pingPong = false;
                activeSpriteRenderer = r;
                r.RefreshFrame();
            }

            return;
        }

        visualOverrideActive = false;

        if (isDead || isEndingStage || IsRidingPlaying())
            return;

        EnableExclusiveFromState();
    }

    public void SetMountedOnLouie(bool mounted)
    {
        isMounted = mounted;

        if (IsRidingPlaying())
        {
            DisableAllFootSprites();
            DisableAllMountedSprites();
            return;
        }

        if (mounted)
        {
            DisableAllFootSprites();
            DisableAllMountedSprites();

            if (facingDirection == Vector2.zero)
                SetFacingDirection(Vector2.down, "SetMountedOnLouie");

            direction = Vector2.zero;
            hasInput = false;
            ResetDualInputAxes();

            activeSpriteRenderer = null;
            ForceExclusiveSpriteFromState();

            DisableAllFootSprites();
            return;
        }

        if (mountedSpritesYOverridden)
            SetMountedSpritesLocalYOverride(false, 0f);

        DisableAllMountedSprites();
        ApplyDirectionFromVector(direction);
    }

    public void SetMountedSpritesLocalYOverride(bool enable, float localY)
    {
        if (enable)
        {
            ApplyMountedSpritesLocalY(localY);
            mountedSpritesYOverridden = true;
            return;
        }

        ClearMountedSpritesLocalYOverride();
        mountedSpritesYOverridden = false;
    }

    private void ApplyMountedSpritesLocalY(float localY)
    {
        if (mountedSpriteUp != null) mountedSpriteUp.SetRuntimeBaseLocalY(localY);
        if (mountedSpriteDown != null) mountedSpriteDown.SetRuntimeBaseLocalY(localY);
        if (mountedSpriteLeft != null) mountedSpriteLeft.SetRuntimeBaseLocalY(localY);
        if (mountedSpriteRight != null) mountedSpriteRight.SetRuntimeBaseLocalY(localY);
    }

    private void ClearMountedSpritesLocalYOverride()
    {
        if (mountedSpriteUp != null) mountedSpriteUp.ClearRuntimeBaseOffset();
        if (mountedSpriteDown != null) mountedSpriteDown.ClearRuntimeBaseOffset();
        if (mountedSpriteLeft != null) mountedSpriteLeft.ClearRuntimeBaseOffset();
        if (mountedSpriteRight != null) mountedSpriteRight.ClearRuntimeBaseOffset();
    }

    private void ForceExclusiveSpriteFromState()
    {
        if (isDead)
            return;

        if (IsRidingPlaying())
        {
            DisableAllFootSprites();
            DisableAllMountedSprites();
            return;
        }

        if (IsSpriteLocked)
            return;

        DisableAllFootSprites();
        DisableAllMountedSprites();

        Vector2 face = facingDirection;
        if (face == Vector2.zero)
            face = Vector2.down;

        AnimatedSpriteRenderer target = isMounted ? PickMountedRenderer(face) : PickFootRenderer(face);

        activeSpriteRenderer = null;
        SetDirection(Vector2.zero, target);
    }

    public void ForceFacingDirection(Vector2 faceDir)
    {
        faceDir = NormalizeCardinal(faceDir);
        if (faceDir == Vector2.zero)
            faceDir = Vector2.down;

        SetFacingDirection(faceDir, "ForceFacingDirection");

        if (isDead || isEndingStage) return;
        if (IsRidingPlaying()) return;
        if (externalVisualSuppressed || visualOverrideActive || IsSpriteLocked) return;

        EnableExclusiveFromState();
    }

    private bool IsForwardOpen(Vector2 pos, Vector2 moveDir)
    {
        if (moveDir == Vector2.zero)
            return true;

        Vector2 ahead = pos + moveDir.normalized * (tileSize * 0.5f);
        return !IsBlockedAtPosition(ahead, moveDir, true);
    }

    protected bool CanAlignToPerpendicularTarget(Vector2 candidatePos, Vector2 moveDir)
    {
        if (IsBlockedAtPosition(candidatePos, moveDir, true))
            return false;

        if (!IsForwardOpen(candidatePos, moveDir))
            return false;

        return true;
    }

    private bool CanMovePerpendicularlyForTurnAssist(
        Vector2 currentPos,
        Vector2 candidatePos,
        Vector2 moveDir,
        bool axisIsHorizontal)
    {
        MoveAxis moveAxis = axisIsHorizontal ? MoveAxis.Horizontal : MoveAxis.Vertical;
        bool hasMatchingAssist = hasTurnAssistAlignmentTarget && turnAssistTargetAxis == moveAxis;

        if (!hasMatchingAssist)
            return CanAlignToPerpendicularTarget(candidatePos, moveDir);

        Vector2 lateralDir = NormalizeCardinal(candidatePos - currentPos);
        if (lateralDir == Vector2.zero)
            lateralDir = axisIsHorizontal ? Vector2.up : Vector2.right;

        bool lateralBlocked = IsBlockedAtPosition(candidatePos, lateralDir, true);

        return !lateralBlocked;
    }

    protected bool IsMoveBlocked(Vector2 dir)
    {
        dir = NormalizeCardinal(dir);
        if (dir == Vector2.zero)
            return false;

        Vector2 pos = (Rigidbody != null) ? Rigidbody.position : (Vector2)transform.position;

        float halfStep = tileSize * 0.5f;
        Vector2 probe = pos + dir * halfStep;

        return IsBlockedAtPosition(probe, dir, true) && !WalksUpToKick(pos, probe, dir);
    }

    // A bomb that waits for a kick is no wall. The player walks up to it from where they stand, at full speed.
    private bool WalksUpToKick(Vector2 pos, Vector2 probe, Vector2 dir)
    {
        if (!CanKickBombs) return false;
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (bomb == null || !bomb.CanBeKicked) continue;
            Vector2 way = bomb.GetLogicalPosition() - pos;
            float ahead = Vector2.Dot(way, dir), aside = Mathf.Abs(dir.x) > 0.01f ? Mathf.Abs(way.y) : Mathf.Abs(way.x);
            if (ahead > KickReach && ahead < tileSize * 1.5f && aside <= alignEpsilon)
                return !IsBlockedAtPositionIgnoringBomb(probe, dir, bomb);
        }
        return false;
    }

    protected bool IsMoveOpen(Vector2 dir) => !IsMoveBlocked(dir);

    protected static Vector2 NormalizeCardinal(Vector2 dir)
    {
        if (dir.sqrMagnitude <= 0.01f)
            return Vector2.zero;

        if (Mathf.Abs(dir.x) > Mathf.Abs(dir.y))
            return new Vector2(Mathf.Sign(dir.x), 0f);

        return new Vector2(0f, Mathf.Sign(dir.y));
    }

    public void SnapToWorldPoint(Vector2 worldPos, bool roundToGrid = false)
    {
        if (roundToGrid && tileSize > 0.0001f)
        {
            worldPos = new Vector2(
                Mathf.Round(worldPos.x / tileSize) * tileSize,
                Mathf.Round(worldPos.y / tileSize) * tileSize
            );
        }

        worldPos = QuantizeToPixelGrid(worldPos);

        if (Rigidbody != null)
        {
            Rigidbody.linearVelocity = Vector2.zero;
            Rigidbody.position = worldPos;
            InvalidateObstacleProbes();
        }
        else
        {
            transform.position = worldPos;
        }
    }

    public void SnapToColliderCenter(Collider2D col, bool roundToGrid = false)
    {
        if (col == null)
            return;

        Vector2 center = col.bounds.center;
        SnapToWorldPoint(center, roundToGrid);
    }

    private void SyncMovementAbilitiesFromAbilitySystemIfChanged()
    {
        if (abilitySystem == null)
            return;

        int v = abilitySystem.Version;
        if (v == abilitySystemVersion)
            return;

        abilitySystemVersion = v;
        CacheMovementAbilities();
    }

    public void SetExternalVisualSuppressed(bool suppressed)
    {
        externalVisualSuppressed = suppressed;

        if (externalVisualSuppressed)
        {
            SetAllSpritesVisible(false);
        }
        else
        {
            if (isDead || isEndingStage || IsRidingPlaying())
                return;

            EnableExclusiveFromState();
        }
    }

    public void SetUseHeadOnlyWhenMounted(bool useHeadOnly)
    {
        useHeadOnlyWhenMountedRuntime = useHeadOnly;

        if (isDead || isEndingStage) return;
        if (IsRidingPlaying()) return;
        if (externalVisualSuppressed || visualOverrideActive || IsSpriteLocked) return;

        EnableExclusiveFromState();
    }

    public void SetHeadOnlyMountedOffsets(Vector2 up, Vector2 down, Vector2 left, Vector2 right)
    {
        ApplyHeadOnlyOffset(headOnlyUp, up);
        ApplyHeadOnlyOffset(headOnlyDown, down);
        ApplyHeadOnlyOffset(headOnlyLeft, left);
        ApplyHeadOnlyOffset(headOnlyRight, right);

        if (isDead || isEndingStage) return;
        if (IsRidingPlaying()) return;
        if (externalVisualSuppressed || visualOverrideActive || IsSpriteLocked) return;

        EnableExclusiveFromState();
    }

    public void ClearHeadOnlyMountedOffsets()
    {
        ClearHeadOnlyOffset(headOnlyUp);
        ClearHeadOnlyOffset(headOnlyDown);
        ClearHeadOnlyOffset(headOnlyLeft);
        ClearHeadOnlyOffset(headOnlyRight);

        if (isDead || isEndingStage) return;
        if (IsRidingPlaying()) return;
        if (externalVisualSuppressed || visualOverrideActive || IsSpriteLocked) return;

        EnableExclusiveFromState();
    }

    private void ApplyHeadOnlyOffset(AnimatedSpriteRenderer r, Vector2 localOffset)
    {
        if (r == null) return;

        r.SetRuntimeBaseLocalX(localOffset.x);
        r.SetRuntimeBaseLocalY(localOffset.y);
    }

    private void ClearHeadOnlyOffset(AnimatedSpriteRenderer r)
    {
        if (r == null) return;

        r.ClearRuntimeBaseOffset();
    }

    private static float TileFloor(float v, float t) => Mathf.Floor(v / t) * t;
    private static float TileCeil(float v, float t) => Mathf.Ceil(v / t) * t;

    private bool SolidUDAt(float xCenter, float yCenter)
    {
        Vector2 c = new(xCenter, yCenter);
        return IsSolidAtCustom(c + Vector2.up * tileSize, corridorSolidProbeSizeMul) &&
               IsSolidAtCustom(c + Vector2.down * tileSize, corridorSolidProbeSizeMul);
    }

    private bool SolidLRAt(float xCenter, float yCenter)
    {
        Vector2 c = new(xCenter, yCenter);
        return IsSolidAtCustom(c + Vector2.left * tileSize, corridorSolidProbeSizeMul) &&
               IsSolidAtCustom(c + Vector2.right * tileSize, corridorSolidProbeSizeMul);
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
        float speedWorldPerSecond = predictLocally && insideNetworkTick
            ? hasSnapshotSpeedContext ? predictedBaseWorldSpeed * SnapshotSpeedMultiplier : predictedWorldSpeed
            : speed * tileSize * GetExternalMovementSpeedMultiplier();
        return speedWorldPerSecond * dt;
    }

    public void ApplyExternalMovementSpeedMultiplier(float multiplier, float durationSeconds)
    {
        if (predictLocally && insideNetworkTick)
        {
            if (!hasSnapshotSpeedContext) predictedBaseWorldSpeed = predictedWorldSpeed;
            hasSnapshotSpeedContext = true;
            predictedSpeedMultiplier = Mathf.Max(0, multiplier);
            predictedSpeedModifierRemaining = Mathf.Max(0, durationSeconds);
            return;
        }
        externalMovementSpeedMultiplier = Mathf.Max(0f, multiplier);
        externalMovementSpeedMultiplierUntil = Time.time + Mathf.Max(0f, durationSeconds);
        externalSpeedModifierTickRemaining = Mathf.Max(0f, durationSeconds);
    }

    private float GetExternalMovementSpeedMultiplier()
    {
        if (ExternalSpeedModifierRemaining <= 0)
            return 1f;

        return Mathf.Max(0f, externalMovementSpeedMultiplier);
    }

    private float ExternalSpeedModifierRemaining => networkTickDriven
        ? Mathf.Min(externalSpeedModifierTickRemaining, Mathf.Max(0, externalMovementSpeedMultiplierUntil - Time.time))
        : Mathf.Max(0, externalMovementSpeedMultiplierUntil - Time.time);

    private float SnapshotBaseWorldSpeed => predictLocally
        ? hasSnapshotSpeedContext ? predictedBaseWorldSpeed : predictedWorldSpeed
        : speed * tileSize;
    private float SnapshotSpeedMultiplier => predictLocally
        ? hasSnapshotSpeedContext && predictedSpeedModifierRemaining > 0 ? predictedSpeedMultiplier : 1
        : GetExternalMovementSpeedMultiplier();

    private float GetQuantizedMoveWorldPerFixedFrame(Vector2 moveDir, float rawWorldStep)
    {
        if (!useIntegerPixelSteps || pixelsPerUnit <= 0)
            return rawWorldStep;

        moveDir = NormalizeCardinal(moveDir);
        if (moveDir == Vector2.zero)
            return 0f;

        if (moveDir != lastMoveDirCardinal)
        {
            LogCurve(
                $"QuantizedStep direction changed {lastMoveDirCardinal} -> {moveDir}. " +
                $"ResetPixelAccumulators accX:{accPixelsX:F4} accY:{accPixelsY:F4}");
            lastMoveDirCardinal = moveDir;
            ResetPixelAccumulators();
        }

        float rawPixels = rawWorldStep * pixelsPerUnit;

        if (Mathf.Abs(moveDir.x) > 0.01f)
        {
            accPixelsX += rawPixels * Mathf.Sign(moveDir.x);

            int whole = (int)accPixelsX;
            accPixelsX -= whole;

            float result = Mathf.Abs(whole) * PixelWorldStep;

            LogCurve(
                $"QuantizedStep X rawWorld:{rawWorldStep:F4} rawPixels:{rawPixels:F4} whole:{whole} " +
                $"accXRest:{accPixelsX:F4} result:{result:F4}",
                verbose: true);

            return result;
        }
        else
        {
            accPixelsY += rawPixels * Mathf.Sign(moveDir.y);

            int whole = (int)accPixelsY;
            accPixelsY -= whole;

            float result = Mathf.Abs(whole) * PixelWorldStep;

            LogCurve(
                $"QuantizedStep Y rawWorld:{rawWorldStep:F4} rawPixels:{rawPixels:F4} whole:{whole} " +
                $"accYRest:{accPixelsY:F4} result:{result:F4}",
                verbose: true);

            return result;
        }
    }

    private void MovePositionPixelPerfect(Vector2 worldPos)
    {
        if (Rigidbody == null)
            return;

        Vector2 quantized = QuantizeToPixelGrid(worldPos);

        if (insideNetworkTick) SetNetworkPosition(quantized);
        else Rigidbody.MovePosition(quantized);
    }

    public void SetExternalMovementOverride(bool active)
    {
        externalMovementOverride = active;
        externalMovementSpeedMultiplier = 1f;
        externalMovementSpeedMultiplierUntil = 0f;
        externalSpeedModifierTickRemaining = 0f;

        if (active)
        {
            externalMovementAllowsHazardDamage = false;
            direction = Vector2.zero;
            hasInput = false;
            currentAxis = MoveAxis.None;
            lastMoveDirCardinal = Vector2.zero;
            ResetPixelAccumulators();
            ResetDualInputAxes();

            if (Rigidbody != null)
                Rigidbody.linearVelocity = Vector2.zero;
        }
        else
        {
            externalMovementAllowsHazardDamage = false;
            direction = Vector2.zero;
            hasInput = false;
            currentAxis = MoveAxis.None;

            if (Rigidbody != null)
                Rigidbody.linearVelocity = Vector2.zero;
        }
    }

    public void SetExternalMovementAllowsHazardDamage(bool allowed)
    {
        externalMovementAllowsHazardDamage = allowed;
    }

    public void ShowSpringLauncherLookUp(Vector2 faceDir)
    {
        if (isDead || isEndingStage || IsRidingPlaying())
            return;

        faceDir = NormalizeCardinal(faceDir);
        if (faceDir == Vector2.zero)
            faceDir = facingDirection != Vector2.zero ? facingDirection : Vector2.down;

        SetFacingDirection(faceDir, "ShowSpringLauncherLookUp");

        SetVisualOverrideActive(true);

        DisableAllFootSprites();
        DisableAllMountedSprites();

        SetAnimEnabled(spriteRendererDeath, false);
        SetAnimEnabled(spriteRendererDeathByExplosion, false);
        SetAnimEnabled(spriteRendererEndStage, false);
        SetAnimEnabled(spriteRendererCheering, false);
        SetAnimEnabled(spriteRendererFall, false);

        SetAnimEnabled(springLookUpUp, false);
        SetAnimEnabled(springLookUpDown, false);
        SetAnimEnabled(springLookUpLeft, false);
        SetAnimEnabled(springLookUpRight, false);

        AnimatedSpriteRenderer target = PickSpringLauncherLookUpRenderer(faceDir);
        if (target == null)
        {
            ForceIdleFacing(faceDir, "ShowSpringLauncherLookUpFallback");
            return;
        }

        SetAnimEnabled(target, true);
        target.idle = false;
        target.loop = false;
        target.pingPong = false;
        target.CurrentFrame = GetSpringLauncherLookUpFrame(target);
        target.RefreshFrame();

        activeSpriteRenderer = target;
        ApplyFlipForHorizontal(faceDir);
    }

    public bool ShowPusherBounceVisual(Vector2 faceDir)
    {
        if (isDead || isEndingStage || IsRidingPlaying() || isMounted)
            return false;

        faceDir = NormalizeCardinal(faceDir);
        if (faceDir == Vector2.zero)
            faceDir = facingDirection != Vector2.zero ? facingDirection : Vector2.down;

        SetFacingDirection(faceDir, "ShowPusherBounceVisual");
        SetVisualOverrideActive(true);

        DisableAllFootSprites();
        DisableAllMountedSprites();

        SetAnimEnabled(spriteRendererDeath, false);
        SetAnimEnabled(spriteRendererDeathByExplosion, false);
        SetAnimEnabled(spriteRendererEndStage, false);
        SetAnimEnabled(spriteRendererCheering, false);
        SetAnimEnabled(spriteRendererFall, false);

        SetAnimEnabled(springLookUpUp, false);
        SetAnimEnabled(springLookUpDown, false);
        SetAnimEnabled(springLookUpLeft, false);
        SetAnimEnabled(springLookUpRight, false);

        AnimatedSpriteRenderer target = PickSpringLauncherLookUpRenderer(faceDir);
        if (target == null || target.animationSprite == null || target.animationSprite.Length == 0)
        {
            SetVisualOverrideActive(false);
            return false;
        }

        SetAnimEnabled(target, true);
        target.idle = false;
        target.loop = false;
        target.pingPong = false;
        target.CurrentFrame = 0;
        target.RefreshFrame();

        activeSpriteRenderer = target;
        ApplyFlipForHorizontal(faceDir);
        return true;
    }

    public void ClearPusherBounceVisual()
    {
        SetAnimEnabled(springLookUpUp, false);
        SetAnimEnabled(springLookUpDown, false);
        SetAnimEnabled(springLookUpLeft, false);
        SetAnimEnabled(springLookUpRight, false);

        if (isDead || isEndingStage || IsRidingPlaying())
            return;

        SetVisualOverrideActive(false);
    }

    public void ClearSpringLauncherLookUp()
    {
        SetAnimEnabled(springLookUpUp, false);
        SetAnimEnabled(springLookUpDown, false);
        SetAnimEnabled(springLookUpLeft, false);
        SetAnimEnabled(springLookUpRight, false);

        if (isDead || isEndingStage || IsRidingPlaying())
            return;

        SetVisualOverrideActive(false);
    }

    public void SetExternalArcVisual(Vector2 direction, bool descending)
    {
        string phase = descending ? "MountDescend" : "MountAscend";
        Vector2 face = NormalizeCardinal(direction);
        string suffix = face == Vector2.up ? "Up" : face == Vector2.down ? "Down" : face == Vector2.left ? "Left" : "Right";
        AnimatedSpriteRenderer[] renderers = GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        AnimatedSpriteRenderer target = null;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null &&
                (renderers[i].gameObject.name.StartsWith("MountAscend") ||
                 renderers[i].gameObject.name.StartsWith("MountDescend")))
                SetAnimEnabled(renderers[i], false);

            if (renderers[i] != null && renderers[i].gameObject.name == phase + suffix)
                target = renderers[i];
        }

        if (target != null)
        {
            SetAllSpritesVisible(false);
            SetAnimEnabled(target, true);
            target.idle = false;
            target.loop = true;
            target.CurrentFrame = 0;
            target.RefreshFrame();
        }

    }

    public void ClearExternalArcVisual()
    {
        AnimatedSpriteRenderer[] renderers = GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            AnimatedSpriteRenderer renderer = renderers[i];
            if (renderer != null &&
                (renderer.gameObject.name.StartsWith("MountAscend") || renderer.gameObject.name.StartsWith("MountDescend")))
                SetAnimEnabled(renderer, false);
        }

    }

    private AnimatedSpriteRenderer PickSpringLauncherLookUpRenderer(Vector2 dir)
    {
        Vector2 face = NormalizeCardinal(dir);
        if (face == Vector2.zero)
            face = Vector2.up;

        if (face == Vector2.up)
            return springLookUpUp;

        if (face == Vector2.down)
            return springLookUpDown;

        if (face == Vector2.left)
            return springLookUpLeft;

        if (face == Vector2.right)
            return springLookUpRight;

        return springLookUpUp;
    }

    private static int GetSpringLauncherLookUpFrame(AnimatedSpriteRenderer renderer)
    {
        if (renderer == null || renderer.animationSprite == null || renderer.animationSprite.Length == 0)
            return 0;

        return renderer.animationSprite.Length - 1;
    }

    private Vector2 GetBlockProbeSize(Vector2 dirForSize)
    {
        return Mathf.Abs(dirForSize.x) > 0.01f
            ? new Vector2(tileSize * 0.6f, tileSize * 0.2f)
            : new Vector2(tileSize * 0.2f, tileSize * 0.6f);
    }

    private bool IsInsideBombTileFootprint(Vector2 worldPos, Vector2 bombPos)
    {
        float halfFootprint = tileSize * 0.35f;

        return Mathf.Abs(worldPos.x - bombPos.x) <= halfFootprint
            && Mathf.Abs(worldPos.y - bombPos.y) <= halfFootprint;
    }

    private bool IsExactlyAlignedForAxisSwap(Vector2 newDir)
    {
        if (tileSize <= 0.0001f)
            return true;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

        if (Mathf.Abs(newDir.x) > 0.01f)
        {
            float nearestY = Mathf.Round(pos.y / tileSize) * tileSize;
            return Mathf.Abs(pos.y - nearestY) <= alignEpsilon;
        }
        else
        {
            float nearestX = Mathf.Round(pos.x / tileSize) * tileSize;
            return Mathf.Abs(pos.x - nearestX) <= alignEpsilon;
        }
    }

    private void HandleSingleAxisTurn(
        Vector2 singleDir,
        bool currentDirectionStillHeld,
        bool exitedDualInput = false)
    {
        singleDir = NormalizeCardinal(singleDir);

        LogCurve(
            $"HandleSingleAxisTurn requested:{singleDir} " +
            $"currentDir:{direction} currentAxis:{currentAxis} " +
            $"pendingSingleBefore:{pendingSingleTurnDirection} " +
            $"exitedDual:{exitedDualInput}",
            verbose: true);

        if (singleDir == Vector2.zero)
        {
            pendingSingleTurnDirection = Vector2.zero;
            lockedMovementDirection = Vector2.zero;
            ApplyDirectionFromVector(Vector2.zero);
            return;
        }

        if (direction == Vector2.zero)
        {
            bool requestedBlockedFromIdle = IsMoveBlocked(singleDir);
            bool hasValidTurnAssistTarget =
                requestedBlockedFromIdle &&
                CaptureTurnAssistAlignmentTarget(Vector2.zero, singleDir);

            if (requestedBlockedFromIdle && !hasValidTurnAssistTarget)
            {
                pendingSingleTurnDirection = singleDir;
                lockedMovementDirection = Vector2.zero;

                if (IsAtTileCenterForBlockedMovement(singleDir))
                {
                    LogCurve($"HandleSingleAxisTurn -> blocked at center, animate:{singleDir}");
                    pendingSingleTurnDirection = Vector2.zero;
                    ApplyDirectionFromVector(singleDir);
                    return;
                }

                ApplyBlockedMovementFacing(singleDir);
                return;
            }

            pendingSingleTurnDirection = Vector2.zero;
            lockedMovementDirection = Vector2.zero;

            LogCurve($"HandleSingleAxisTurn -> immediate apply from idle:{singleDir}");
            ApplyDirectionFromVector(singleDir);
            return;
        }

        bool sameAxis =
            (Mathf.Abs(direction.x) > 0.01f && Mathf.Abs(singleDir.x) > 0.01f) ||
            (Mathf.Abs(direction.y) > 0.01f && Mathf.Abs(singleDir.y) > 0.01f);

        if (sameAxis)
        {
            pendingSingleTurnDirection = Vector2.zero;
            lockedMovementDirection = Vector2.zero;

            LogCurve($"HandleSingleAxisTurn -> same axis apply:{singleDir}");
            ApplyDirectionFromVector(singleDir);
            return;
        }

        bool moveBlocked = IsMoveBlocked(singleDir);
        bool nearCentre = IsAtTileCentreOnPerpendicularAxis(singleDir);
        bool exactlyAligned = IsExactlyAlignedForAxisSwap(singleDir);

        LogCurve(
            $"HandleSingleAxisTurn requested:{singleDir} " +
            $"moveBlocked:{moveBlocked} nearCentre:{nearCentre} exactlyAligned:{exactlyAligned} " +
            $"currentDir:{direction} pendingSingleBefore:{pendingSingleTurnDirection} " +
            $"exitedDual:{exitedDualInput}");

        if (!moveBlocked && (nearCentre || exactlyAligned))
        {
            pendingSingleTurnDirection = Vector2.zero;
            lockedMovementDirection = Vector2.zero;

            LogCurve($"HandleSingleAxisTurn -> APPLY turn to:{singleDir}");
            ApplyDirectionFromVector(singleDir);
            return;
        }

        if (exitedDualInput)
        {
            Vector2 alignmentDirection = GetSingleTurnAlignmentDirection(direction, singleDir);
            bool canUseAlignmentDirection =
                alignmentDirection != Vector2.zero &&
                !IsSingleTurnAlignmentBlocked(alignmentDirection, singleDir);

            pendingSingleTurnDirection = singleDir;

            if (canUseAlignmentDirection)
            {
                lockedMovementDirection = alignmentDirection;

                LogCurve(
                    $"HandleSingleAxisTurn -> dual-exit align pendingSingle:{pendingSingleTurnDirection} " +
                    $"alignDir:{alignmentDirection}");

                ApplyDirectionFromVector(alignmentDirection);
                return;
            }

            lockedMovementDirection = Vector2.zero;

            LogCurve(
                $"HandleSingleAxisTurn -> dual-exit stop pendingSingle:{pendingSingleTurnDirection} " +
                $"moveBlocked:{moveBlocked} alignDir:{alignmentDirection}");

            ApplyDirectionFromVector(Vector2.zero);
            return;
        }

        pendingSingleTurnDirection = singleDir;

        if (!currentDirectionStillHeld)
        {
            lockedMovementDirection = Vector2.zero;

            ApplyDirectionFromVector(Vector2.zero);
            return;
        }

        lockedMovementDirection = direction;

        LogCurve($"HandleSingleAxisTurn -> arm pendingSingle:{pendingSingleTurnDirection} keep current:{direction}");
        ApplyDirectionFromVector(direction);
    }

    private bool IsSingleTurnAlignmentBlocked(Vector2 alignDir, Vector2 requestedTurnDir)
    {
        alignDir = NormalizeCardinal(alignDir);
        requestedTurnDir = NormalizeCardinal(requestedTurnDir);

        if (alignDir == Vector2.zero || tileSize <= 0.0001f)
            return false;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

        float centerX = Mathf.Abs(alignDir.x) > 0.01f
            ? GetApproachTileCentre(pos.x, alignDir.x)
            : Mathf.Round(pos.x / tileSize) * tileSize;
        float centerY = Mathf.Abs(alignDir.y) > 0.01f
            ? GetApproachTileCentre(pos.y, alignDir.y)
            : Mathf.Round(pos.y / tileSize) * tileSize;

        Vector2 alignTarget =
            Mathf.Abs(alignDir.x) > 0.01f
                ? new Vector2(centerX, pos.y)
                : new Vector2(pos.x, centerY);

        alignTarget = QuantizeToPixelGrid(alignTarget);

        if (IsMoveBlocked(alignDir))
            return true;

        if (IsBlockedAtPosition(alignTarget, alignDir, true))
            return true;

        if (!CanAlignToPerpendicularTarget(alignTarget, requestedTurnDir))
            return true;

        return false;
    }

    private Vector2 GetSingleTurnAlignmentDirection(Vector2 currentMove, Vector2 requestedDir)
    {
        if (tileSize <= 0.0001f)
            return currentMove;

        Vector2 pos = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;

        bool turningToHorizontal = Mathf.Abs(requestedDir.x) > 0.01f;
        bool turningToVertical = Mathf.Abs(requestedDir.y) > 0.01f;

        if (turningToVertical)
        {
            float centerX = GetApproachTileCentre(pos.x, currentMove.x);
            float deltaX = centerX - pos.x;

            if (Mathf.Abs(deltaX) <= alignEpsilon)
                return Vector2.zero;

            return deltaX > 0f ? Vector2.right : Vector2.left;
        }

        if (turningToHorizontal)
        {
            float centerY = GetApproachTileCentre(pos.y, currentMove.y);
            float deltaY = centerY - pos.y;

            if (Mathf.Abs(deltaY) <= alignEpsilon)
                return Vector2.zero;

            return deltaY > 0f ? Vector2.up : Vector2.down;
        }

        return currentMove;
    }

    private bool ShouldHardBlockForwardFromTileCenter(Vector2 position)
    {
        if (direction == Vector2.zero || tileSize <= 0.0001f)
            return false;

        Vector2 dir = NormalizeCardinal(direction);
        if (dir == Vector2.zero)
            return false;

        bool movingHorizontal = Mathf.Abs(dir.x) > 0.01f;

        float centeredX = Mathf.Round(position.x / tileSize) * tileSize;
        float centeredY = Mathf.Round(position.y / tileSize) * tileSize;

        bool alignedOnPerpendicular =
            movingHorizontal
                ? Mathf.Abs(position.y - centeredY) <= alignEpsilon
                : Mathf.Abs(position.x - centeredX) <= alignEpsilon;

        if (!alignedOnPerpendicular)
            return false;

        bool alreadyAtCurrentTileCenterOnMoveAxis =
            movingHorizontal
                ? Mathf.Abs(position.x - centeredX) <= alignEpsilon
                : Mathf.Abs(position.y - centeredY) <= alignEpsilon;

        if (!alreadyAtCurrentTileCenterOnMoveAxis)
            return false;

        Vector2 currentTileCenter = new(centeredX, centeredY);
        Vector2 nextTileCenter = currentTileCenter + dir * tileSize;

        bool nextBlocked = IsBlockedAtPosition(nextTileCenter, dir, true);

        if (nextBlocked && _lastAdjKickedBomb != null && IsKickMovingForMotor(_lastAdjKickedBomb))
            nextBlocked = IsBlockedAtPositionIgnoringBomb(nextTileCenter, dir, _lastAdjKickedBomb);

        if (!nextBlocked)
            return false;

        if (pendingSingleTurnDirection != Vector2.zero &&
            IsExactlyAlignedForAxisSwap(pendingSingleTurnDirection) &&
            !IsMoveBlocked(pendingSingleTurnDirection))
        {
            lockedMovementDirection = pendingSingleTurnDirection;
            Vector2 turnDir = pendingSingleTurnDirection;
            pendingSingleTurnDirection = Vector2.zero;
            ApplyDirectionFromVector(turnDir);

            return false;
        }

        return true;
    }

    private bool IsNearBombEdgeForEarlyKick(Vector2 playerPos, Vector2 bombPos, Vector2 moveDir)
    {
        moveDir = moveDir.normalized;
        if (moveDir == Vector2.zero)
            return false;

        Vector2 delta = playerPos - bombPos;

        if (Mathf.Abs(moveDir.x) > 0.01f)
        {
            float signedOffsetX = delta.x * Mathf.Sign(moveDir.x);
            return signedOffsetX >= BombKickMinCenterOffset;
        }

        if (Mathf.Abs(moveDir.y) > 0.01f)
        {
            float signedOffsetY = delta.y * Mathf.Sign(moveDir.y);
            return signedOffsetY >= BombKickMinCenterOffset;
        }

        return false;
    }

    private bool IsNearBombReentryKickEdge(Vector2 playerPos, Vector2 bombPos, Vector2 moveDir, float minOffset)
    {
        moveDir = moveDir.normalized;
        if (moveDir == Vector2.zero)
            return false;

        Vector2 delta = playerPos - bombPos;

        if (Mathf.Abs(moveDir.x) > 0.01f)
        {
            float signedOffsetX = -delta.x * Mathf.Sign(moveDir.x);
            return signedOffsetX >= minOffset;
        }

        if (Mathf.Abs(moveDir.y) > 0.01f)
        {
            float signedOffsetY = -delta.y * Mathf.Sign(moveDir.y);
            return signedOffsetY >= minOffset;
        }

        return false;
    }

    private bool TryKickAdjacentBombFromCurrentTile(Vector2 position, Vector2 moveDir)
    {
        // A replay never creates a new prediction, command, sound or gameplay effect. The bomb kicked in this
        // step is already the one of RestorePredictedKickReference, so the player walks after it again.
        if (predictLocally && replayingNetworkTick)
            return false;
        if (moveDir == Vector2.zero)
        {
            LogBombEscape($"[KickAdj] skip moveDir zero pos:{position}", verbose: true);
            return false;
        }

        if (movementAbilities == null || movementAbilities.Length == 0)
        {
            LogBombEscape($"[KickAdj] skip no movementAbilities pos:{position}", verbose: true);
            return false;
        }

        Vector2 dir = NormalizeCardinal(moveDir);
        if (dir == Vector2.zero)
        {
            LogBombEscape($"[KickAdj] skip normalized dir zero moveDir:{moveDir} pos:{position}", verbose: true);
            return false;
        }

        for (int i = 0; i < movementAbilities.Length; i++)
        {
            if (!predictLocally && movementAbilities[i] is BombKickAbility kickAbility && kickAbility.IsEnabled)
                kickAbility.NotifyOwnerDirectionChanged(dir);
        }

        Vector2 snappedCurrentTile = new Vector2(
            Mathf.Round(position.x / tileSize) * tileSize,
            Mathf.Round(position.y / tileSize) * tileSize
        );

        Vector2 targetTileCenter = snappedCurrentTile + dir * tileSize;

        LogBombEscape(
            $"[KickAdj] START pos:{position} dir:{dir} snappedCurrentTile:{snappedCurrentTile} " +
            $"targetTileCenter:{targetTileCenter} tileSize:{tileSize:F3}",
            verbose: true);

        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (bomb == null)
            {
                LogBombEscape("[KickAdj] skip null bomb", verbose: true);
                continue;
            }

            if (bomb.HasExploded)
            {
                LogBombEscape($"[KickAdj] skip exploded bomb:{bomb.name}", verbose: true);
                continue;
            }

            if (bomb.IsBeingHeldByPowerGlove)
            {
                LogBombEscape($"[KickAdj] skip held bomb:{bomb.name}", verbose: true);
                continue;
            }

            if (IsKickMovingForMotor(bomb) || bomb.IsBeingPunched)
            {
                LogBombEscape(
                    $"[KickAdj] skip moving bomb:{bomb.name} kicked:{bomb.IsBeingKicked} punched:{bomb.IsBeingPunched}",
                    verbose: true);
                continue;
            }

            Vector2 bombPos = bomb.GetLogicalPosition();
            float bombToTargetTileDist = Vector2.Distance(bombPos, targetTileCenter);
            float playerToBombDist = Vector2.Distance(position, bombPos);
            Vector2 playerMinusBomb = position - bombPos;

            float signedAxisOffset =
                Mathf.Abs(dir.x) > 0.01f
                    ? playerMinusBomb.x * Mathf.Sign(dir.x)
                    : playerMinusBomb.y * Mathf.Sign(dir.y);

            float perpendicularOffset =
                Mathf.Abs(dir.x) > 0.01f
                    ? Mathf.Abs(playerMinusBomb.y)
                    : Mathf.Abs(playerMinusBomb.x);

            bool bombMatchesTargetTile = bombToTargetTileDist <= 0.05f;

            LogBombEscape(
                $"[KickAdj] inspect bomb:{bomb.name} bombPos:{bombPos} bombMatchesTargetTile:{bombMatchesTargetTile} " +
                $"bombToTargetTileDist:{bombToTargetTileDist:F3} playerToBombDist:{playerToBombDist:F3} " +
                $"signedAxisOffset:{signedAxisOffset:F3} perpendicularOffset:{perpendicularOffset:F3} " +
                $"bombIsSolid:{bomb.IsSolid} canBeKicked:{bomb.CanBeKicked} canBeKickedEarly:{bomb.CanBeKickedEarly} " +
                $"isTrigger:{(bomb.GetComponent<Collider2D>() != null ? bomb.GetComponent<Collider2D>().isTrigger : false)}",
                verbose: true);

            if (!bombMatchesTargetTile)
                continue;

            var bombCollider = bomb.GetComponent<Collider2D>();
            if (bombCollider == null)
            {
                LogBombEscape($"[KickAdj] skip bomb without collider bomb:{bomb.name}", verbose: true);
                continue;
            }

            for (int i = 0; i < movementAbilities.Length; i++)
            {
                var ability = movementAbilities[i];
                if (ability == null)
                {
                    LogBombEscape($"[KickAdj] skip null ability idx:{i} bomb:{bomb.name}", verbose: true);
                    continue;
                }

                if (!ability.IsEnabled)
                {
                    LogBombEscape(
                        $"[KickAdj] skip disabled ability:{ability.GetType().Name} idx:{i} bomb:{bomb.name}",
                        verbose: true);
                    continue;
                }

                LogBombEscape(
                    $"[KickAdj] TRY ability:{ability.GetType().Name} bomb:{bomb.name} pos:{position} " +
                    $"bombPos:{bombPos} playerToBombDist:{playerToBombDist:F3} signedAxisOffset:{signedAxisOffset:F3} " +
                    $"perpendicularOffset:{perpendicularOffset:F3}",
                    verbose: true);

                if (predictLocally)
                {
                    if (ability is BombKickAbility && signedAxisOffset < 0 && -signedAxisOffset <= KickReach &&
                        perpendicularOffset <= tileSize * 0.25f)
                    {
                        MotionDiagnosticProbe.KickContact(this, bomb, dir, playerToBombDist);
                        if (HandleBlockedHit(ability, bombCollider, dir))
                        {
                            _lastAdjKickedBomb = bomb;
                            return true;
                        }
                    }
                    continue;
                }
                bool handled = HandleBlockedHit(ability, bombCollider, dir);

                LogBombEscape(
                    $"[KickAdj] RESULT ability:{ability.GetType().Name} bomb:{bomb.name} handled:{handled} " +
                    $"playerPos:{position} bombPos:{bombPos}",
                    verbose: true);

                if (handled)
                {
                    _lastAdjKickedBomb = bomb;

                    LogBombEscape(
                        $"[KickAdj] SUCCESS bomb:{bomb.name} pos:{position} snappedCurrentTile:{snappedCurrentTile} " +
                        $"targetTileCenter:{targetTileCenter} playerToBombDist:{playerToBombDist:F3} " +
                        $"signedAxisOffset:{signedAxisOffset:F3} perpendicularOffset:{perpendicularOffset:F3}",
                        verbose: false);

                    return true;
                }
            }

            LogBombEscape(
                $"[KickAdj] FAIL bomb matched target tile but no ability handled it bomb:{bomb.name}",
                verbose: true);

            return false;
        }

        LogBombEscape(
            $"[KickAdj] END no adjacent bomb matched pos:{position} dir:{dir} targetTileCenter:{targetTileCenter}",
            verbose: true);

        return false;
    }

    private bool ShouldLogCurve()
    {
        return debugCurvas && (!IsPlayer() || playerId == debugCurvasPlayerId);
    }

    [System.Diagnostics.Conditional("ENABLE_MOVEMENT_DIAGNOSTICS")]
    private void LogCurve(string msg, bool verbose = false)
    {
        if (!ShouldLogCurve())
            return;

        if (verbose && !debugCurvasVerbose)
            return;

        Debug.Log($"[MovementCurve][P{playerId}][f:{Time.frameCount}] {msg}", this);
    }

    private Vector2 GetNearestTileCenter(Vector2 position)
    {
        if (tileSize <= 0.0001f)
            return position;

        return new Vector2(
            Mathf.Round(position.x / tileSize) * tileSize,
            Mathf.Round(position.y / tileSize) * tileSize);
    }

    [System.Diagnostics.Conditional("ENABLE_MOVEMENT_DIAGNOSTICS")]
    private void LogBombEscape(string message, bool verbose = false)
    {
        if (!debugBombEscape)
            return;

        if (verbose && !debugBombEscapeVerbose)
            return;

        Debug.Log($"[BombEscape][Player:{name}] {message}", this);
    }

    private float PeekQuantizedMoveWorldPerFixedFrame(Vector2 moveDir, float rawWorldStep)
    {
        if (!useIntegerPixelSteps || pixelsPerUnit <= 0)
            return rawWorldStep;

        moveDir = NormalizeCardinal(moveDir);
        if (moveDir == Vector2.zero)
            return 0f;

        float rawPixels = rawWorldStep * pixelsPerUnit;
        bool movingHorizontal = Mathf.Abs(moveDir.x) > 0.01f;

        // A direction change resets the live accumulator before its movement
        // step, so preview it from zero as well without changing live state.
        float accumulator = moveDir == lastMoveDirCardinal
            ? (movingHorizontal ? accPixelsX : accPixelsY)
            : 0f;

        accumulator += rawPixels * (movingHorizontal ? Mathf.Sign(moveDir.x) : Mathf.Sign(moveDir.y));
        return Mathf.Abs((int)accumulator) * PixelWorldStep;
    }

    private float GetOwnApproxRadius()
    {
        var col = GetComponent<Collider2D>();
        if (col == null)
            return 0.2f;

        Bounds b = col.bounds;
        return Mathf.Max(b.extents.x, b.extents.y);
    }

    private bool IsPhysicallyStillInsideTriggerBomb(Bomb bomb, Vector2 playerPos)
    {
        if (bomb == null || bomb.IsSolid || bomb.IsBeingPunched)
            return false;

        float playerRadius = GetOwnApproxRadius();
        float allowedDistance = bomb.ApproxRadius + playerRadius + 0.02f;

        Vector2 bombPos = bomb.GetLogicalPosition();
        float dist = Vector2.Distance(playerPos, bombPos);

        return dist <= allowedDistance;
    }

    private bool IsPhysicallyStillInsideTriggerBomb(Bomb bomb, Vector2 currentPos, Vector2 targetPos)
    {
        return IsPhysicallyStillInsideTriggerBomb(bomb, currentPos) ||
               IsPhysicallyStillInsideTriggerBomb(bomb, targetPos);
    }

    [Header("Bomb Reentry Centering")]
    [SerializeField, Range(0.01f, 0.25f)] private float bombReentryCenterDuration = 0.1f;

    private bool bombReentryCenteringActive;
    private Vector2 bombReentryCenterStart;
    private Vector2 bombReentryCenterTarget;
    private float bombReentryCenterElapsed;

    private void StartBombReentryCentering(Vector2 currentPosition, Vector2 targetPosition)
    {
        Vector2 quantizedCurrent = QuantizeToPixelGrid(currentPosition);
        Vector2 quantizedTarget = QuantizeToPixelGrid(targetPosition);

        if (Vector2.Distance(quantizedCurrent, quantizedTarget) <= PixelWorldStep * 0.5f)
        {
            bombReentryCenteringActive = false;

            if (Rigidbody != null)
                MovePositionPixelPerfect(quantizedTarget);

            return;
        }

        bombReentryCenteringActive = true;
        bombReentryCenterStart = quantizedCurrent;
        bombReentryCenterTarget = quantizedTarget;
        bombReentryCenterElapsed = 0f;
    }

    public void CancelBombReentryCentering()
    {
        bombReentryCenteringActive = false;
        bombReentryCenterElapsed = 0f;

        Vector2 current = Rigidbody != null ? Rigidbody.position : (Vector2)transform.position;
        current = QuantizeToPixelGrid(current);
        bombReentryCenterStart = current;
        bombReentryCenterTarget = current;
    }

    private bool UpdateBombReentryCentering()
    {
        if (!bombReentryCenteringActive)
            return false;

        if (Rigidbody == null)
        {
            bombReentryCenteringActive = false;
            return false;
        }

        if (bombReentryCenterDuration <= 0.0001f)
        {
            bombReentryCenteringActive = false;
            MovePositionPixelPerfect(bombReentryCenterTarget);
            return true;
        }

        bombReentryCenterElapsed += Time.fixedDeltaTime;

        float t = Mathf.Clamp01(bombReentryCenterElapsed / bombReentryCenterDuration);
        Vector2 next = Vector2.Lerp(bombReentryCenterStart, bombReentryCenterTarget, t);
        next = QuantizeToPixelGrid(next);

        Rigidbody.linearVelocity = Vector2.zero;
        MovePositionPixelPerfect(next);

        if (t >= 1f || Vector2.Distance(next, bombReentryCenterTarget) <= PixelWorldStep * 0.5f)
        {
            bombReentryCenteringActive = false;
            MovePositionPixelPerfect(bombReentryCenterTarget);
        }

        return true;
    }

    private Vector2 GetBombReentryCenterTarget(Vector2 bombPos, Vector2 dirForSize)
    {
        Vector2 dir = NormalizeCardinal(dirForSize);
        if (dir == Vector2.zero)
            dir = NormalizeCardinal(facingDirection);

        if (dir == Vector2.zero)
            dir = Vector2.down;

        Vector2 target = bombPos - dir * tileSize;

        target.x = Mathf.Round(target.x / tileSize) * tileSize;
        target.y = Mathf.Round(target.y / tileSize) * tileSize;

        return target;
    }

    public void PlayBattleRevengeSwapDeathSequence(Action onCompleted)
    {
        if (isEndingStage)
            return;

        battleRevengeSwapDeathPending = true;
        battleRevengeSwapDeathCompleted = onCompleted;
        deathRequestedByExplosion = true;

        if (!isDead)
            DeathSequence();
    }
}
