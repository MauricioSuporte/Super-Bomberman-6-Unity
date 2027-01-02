using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(BombController))]
[RequireComponent(typeof(MovementController))]
public sealed class PowerGloveAbility : MonoBehaviour, IPlayerAbility
{
    public const string AbilityId = "PowerGlove";

    [SerializeField] private bool enabledAbility;

    [Header("State (read-only)")]
    [SerializeField] private bool isHoldingBomb;
    public bool IsHoldingBomb => isHoldingBomb;
    public bool IsProtectingFromStun => enabledAbility && (animLocking || holding || isHoldingBomb);

    [Header("Timings")]
    private readonly float pickupLockTime = 0.1f;
    private readonly float releaseLockTime = 0.1f;
    private const float MinimumBombAgeForPickupSeconds = 0.05f;

    [Header("Throw Settings")]
    [SerializeField, Min(1)] private int throwDistanceTiles = 3;
    // Battle Mode's Throw Range rule (room settings online) replaces the native 3 tiles; owner prediction,
    // COM planning and the authoritative throw all read this value.
    public int ThrowDistanceTiles => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("BattleMode_", System.StringComparison.OrdinalIgnoreCase)
        ? SaveSystem.GetBattleModeThrowRange()
        : Mathf.Max(1, throwDistanceTiles);

    [Header("Pickup Sprites (PLAYER)")]
    [SerializeField] private AnimatedSpriteRenderer pickupUp;
    [SerializeField] private AnimatedSpriteRenderer pickupDown;
    [SerializeField] private AnimatedSpriteRenderer pickupLeft;
    [SerializeField] private AnimatedSpriteRenderer pickupRight;

    [Header("Carry Walk Sprites (PLAYER)")]
    [SerializeField] private AnimatedSpriteRenderer carryUp;
    [SerializeField] private AnimatedSpriteRenderer carryDown;
    [SerializeField] private AnimatedSpriteRenderer carryLeft;
    [SerializeField] private AnimatedSpriteRenderer carryRight;

    [Header("Throw SFX (Resources/Sounds)")]
    [SerializeField, Range(0f, 1f)] private float throwSfxVolume = 1f;

    private static readonly string[] ThrowSfxPaths =
    {
        "Sounds/throw",
        "Sounds/throw2",
        "Sounds/throw3"
    };

    private AudioClip[] throwSfxClips;

    private AnimatedSpriteRenderer activeCarryRenderer;

    private AudioSource audioSource;
    private BombController bombController;
    private MovementController movement;

    private Vector2 lastFacingDir = Vector2.down;

    private bool holding;
    private bool animLocking;

    private Bomb heldBomb;
    private Collider2D heldBombCollider;
    private AnimatedSpriteRenderer heldBombAnim;
    private Rigidbody2D heldBombRb;
    private BombAtGroundTileNotifier heldBombNotifier;
    private SpriteRenderer heldBombSpriteRenderer;
    private bool externalTeleportVisualSuppressed;

    private Transform heldBombOriginalParent;
    private Vector3 heldBombOriginalLocalPos;
    private Quaternion heldBombOriginalLocalRot;
    private Vector3 heldBombOriginalLocalScale;

    private Coroutine pickupRoutine;
    private Coroutine releaseRoutine;
    private Coroutine landWatchRoutine;

    private bool prevBombControllerUseAIInput;
    private bool bombControllerUseAIInputOverridden;

    private bool prevMovementLocked;
    private bool movementLockCaptured;

    // Rede (client-auth): visual-only da luva no DONO (cliente). O gameplay da
    // luva (pegar/carregar/arremessar a bomba networked) é host-autoritativo;
    // aqui o dono apenas REPRODUZ a pose (carregar + arremesso) para que o
    // NetworkPlayerAnimation a replique aos demais. Não toca no heldBomb — a
    // bomba carregada já replica pela sua própria NetworkTransform.
    private bool netVisualCarrying;
    private AnimatedSpriteRenderer netActiveCarry;
    private Coroutine netThrowRoutine;

    // Estado host-autoritativo que o NetworkPlayerState replica ao cliente.
    public bool IsHoldingForNet => enabledAbility && holding && isHoldingBomb;
    public float PickupDuration => Mathf.Max(0.01f, pickupLockTime);

    public string Id => AbilityId;
    public bool IsEnabled => enabledAbility;
    public bool CanPickupBombNow(Bomb bomb)
        => bomb != null &&
           !bomb.HasExploded &&
           !bomb.IsBeingKicked &&
           !bomb.IsBeingMagnetPulled &&
           Time.time - bomb.PlacedTime >= MinimumBombAgeForPickupSeconds;

    public bool CanPickupBombAtCurrentPosition()
    {
        if (!enabledAbility || animLocking || holding || isHoldingBomb || movement == null)
            return false;

        if (movement.IsMounted || movement.IsRidingPlaying() || movement.InputLocked)
            return false;

        int bombLayer = LayerMask.NameToLayer("Bomb");
        if (bombLayer < 0)
            return false;

        Vector2 origin = movement.Rigidbody != null ? movement.Rigidbody.position : (Vector2)transform.position;
        origin.x = Mathf.Round(origin.x / movement.tileSize) * movement.tileSize;
        origin.y = Mathf.Round(origin.y / movement.tileSize) * movement.tileSize;

        Collider2D hit = Physics2D.OverlapBox(origin, Vector2.one * (movement.tileSize * 0.6f), 0f, 1 << bombLayer);
        return hit != null &&
               hit.GetComponent<BoilerCapturedBomb>() == null &&
               hit.TryGetComponent<Bomb>(out var bomb) &&
               CanPickupBombNow(bomb) &&
               bomb.GetComponent<BoilerCapturedBomb>() == null;
    }

    private const int CarryOrderInLayer = 6;
    private const int GroundOrderInLayer = 3;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        bombController = GetComponent<BombController>();
        movement = GetComponent<MovementController>();
        LoadThrowSfxClipsIfNeeded();
    }

    private void OnDisable()
    {
        SetAllPickupSprites(false);
        SetAllCarrySprites(false);
        activeCarryRenderer = null;
        isHoldingBomb = false;

        holding = false;
        animLocking = false;
        externalTeleportVisualSuppressed = false;

        movementLockCaptured = false;
        bombControllerUseAIInputOverridden = false;
    }

    private bool IsHeldBombValid()
        => heldBomb != null && !heldBomb.HasExploded;

    public Bomb HeldBombForExternalTransition
        => IsHeldBombValid() ? heldBomb : null;

    public void SetTeleportVisualSuppressed(bool suppressed)
    {
        externalTeleportVisualSuppressed = suppressed;

        if (suppressed)
        {
            SetAllPickupSprites(false);
            SetAllCarrySprites(false);
            activeCarryRenderer = null;
            return;
        }

        if (holding && IsHeldBombValid() && movement != null && !movement.isDead && !movement.IsEndingStage)
            UpdateCarryVisual();
    }

    private void LateUpdate()
    {
        using var performanceSample = BattleModePerformanceMarkers.AbilityUpdate.Auto();

        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!enabledAbility) return;
        if (!CompareTag("Player")) return;
        if (movement == null) return;

        if (movementLockCaptured && !IsGlobalLockActive() && !animLocking && !holding && !isHoldingBomb)
            movementLockCaptured = false;

        if ((animLocking || holding || isHoldingBomb) && !IsHeldBombValid())
            EmergencyUnlockAndReset("LateUpdate_InvalidBomb");

        if (externalTeleportVisualSuppressed)
        {
            SetAllPickupSprites(false);
            SetAllCarrySprites(false);
            activeCarryRenderer = null;
        }
    }

    private void Update()
    {
        using var performanceSample = BattleModePerformanceMarkers.AbilityUpdate.Auto();

        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!enabledAbility) return;
        if (!CompareTag("Player")) return;
        if (GamePauseController.IsPaused) return;
        if (movement == null || movement.isDead) return;

        if (StageIntroTransition.Instance != null &&
            (StageIntroTransition.Instance.IntroRunning || StageIntroTransition.Instance.EndingRunning))
            return;

        if (externalTeleportVisualSuppressed)
        {
            SetAllPickupSprites(false);
            SetAllCarrySprites(false);
            activeCarryRenderer = null;
            return;
        }

        if (IsExternalBlockingDismount())
        {
            ApplyExternalBlockAndCancel("Update_ExternalBlock");
            return;
        }

        if (movement.InputLocked) return;

        Vector2 currentFacingDir = GetCurrentFacingDirection();
        if (currentFacingDir != Vector2.zero)
        {
            lastFacingDir = currentFacingDir;
        }

        if (!holding)
        {
            TryPickupInput();
            return;
        }

        if (!IsHeldBombValid())
        {
            EmergencyUnlockAndReset("Update_InvalidBomb");
            return;
        }

        var input = PlayerInputManager.Instance;
        if (input == null) return;

        int pid = movement.PlayerId;

        if (bombController != null)
        {
            if (!bombControllerUseAIInputOverridden)
            {
                prevBombControllerUseAIInput = bombController.useAIInput;
                bombControllerUseAIInputOverridden = true;
            }

            bombController.useAIInput = true;
        }

        if (!input.Get(pid, PlayerAction.ActionA))
        {
            Vector2 releaseDir = GetCurrentFacingDirection();
            if (GameplayLatencyDiagnostics.Enabled)
                GameplayLatencyDiagnostics.Write(GameplayLatencyDiagnostics.For("power_glove_release", movement, heldBomb));
            BeginRelease(releaseDir);
            return;
        }

        UpdateCarryVisual();
    }

    static bool IsExternalBlockingDismount()
    {
        if (MechaBossSequence.MechaIntroRunning) return true;
        if (BossIntroFlowBase.BossIntroRunning) return true;
        if (BossEscapeOnLastLife.AnyBossEscapeRunning) return true;

        var mechaIntro = StageMechaIntroController.Instance;
        if (mechaIntro != null && (mechaIntro.IntroRunning || mechaIntro.FlashRunning))
            return true;

        return false;
    }

    private void ApplyExternalBlockAndCancel(string reason)
    {
        if (movement == null)
            return;

        movement.SetInputLocked(true, false);

        if (animLocking || holding || isHoldingBomb || heldBomb != null)
            CancelPowerGloveAndDestroyHeldBomb("ExternalBlockCancel");

        if (!holding && !animLocking && movement.ExternalVisualSuppressed)
            movement.SetExternalVisualSuppressed(false);

        RestoreBombControllerInputModeIfNeeded("ExternalBlockCancel");
    }

    public void DestroyHeldBombIfHolding()
    {
        if (!holding && !isHoldingBomb)
            return;

        holding = false;
        isHoldingBomb = false;
        animLocking = false;
        activeCarryRenderer = null;

        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        if (releaseRoutine != null) StopCoroutine(releaseRoutine);
        if (landWatchRoutine != null) StopCoroutine(landWatchRoutine);

        pickupRoutine = null;
        releaseRoutine = null;
        landWatchRoutine = null;

        SetAllPickupSprites(false);
        SetAllCarrySprites(false);

        if (movement != null)
        {
            movement.SetExternalVisualSuppressed(false);
            SetMoveSprites(true);

            if (!movement.isDead && !movement.IsEndingStage && !movement.IsRidingPlaying())
                movement.EnableExclusiveFromState();
        }

        if (heldBomb != null)
        {
            var go = heldBomb.gameObject;

            heldBomb = null;
            heldBombCollider = null;
            heldBombAnim = null;
            heldBombRb = null;
            heldBombNotifier = null;
            heldBombSpriteRenderer = null;

            if (go != null)
                Destroy(go);
        }
        else
        {
            heldBomb = null;
            heldBombCollider = null;
            heldBombAnim = null;
            heldBombRb = null;
            heldBombNotifier = null;
            heldBombSpriteRenderer = null;
        }

        RestoreMovementLockToBaseline(IsGlobalLockActive(), "DestroyHeldBombIfHolding");
        RestoreBombControllerInputModeIfNeeded("DestroyHeldBombIfHolding");
    }

    public bool ThrowHeldBombForExternalTransition()
    {
        if (!holding || !isHoldingBomb || !IsHeldBombValid())
            return false;

        LetGoOfHeldBomb();
        return true;
    }

    // Whatever the glove was doing ends here. A bomb that is still in the hands flies to where the player looks.
    public void LoseHeldBombWhenCrushed()
    {
        if (!enabledAbility || !animLocking && !holding && !isHoldingBomb)
            return;

        if (IsHeldBombValid())
            LetGoOfHeldBomb();
        else
            EmergencyUnlockAndReset("Crushed");
    }

    private void LetGoOfHeldBomb()
    {
        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        if (releaseRoutine != null) StopCoroutine(releaseRoutine);
        if (landWatchRoutine != null) StopCoroutine(landWatchRoutine);

        pickupRoutine = null;
        releaseRoutine = null;
        landWatchRoutine = null;

        Vector2 throwDirection = GetCurrentFacingDirection();
        Bomb thrownBomb = heldBomb;

        holding = false;
        isHoldingBomb = false;
        animLocking = false;
        activeCarryRenderer = null;

        SetAllPickupSprites(false);
        SetAllCarrySprites(false);

        // The last moments of a common throw: the bomb already left.
        if (thrownBomb.IsBeingHeldByPowerGlove)
        {
            SnapHeldBombToPlayerGround();
            DetachBombFromPlayerKeepWorld();
            SetBombSorting(GroundOrderInLayer);

            if (heldBombCollider != null)
                heldBombCollider.enabled = true;

            SetHeldBombPowerGloveHeld(false);
            ThrowHeldBomb(throwDirection);
        }

        if (movement != null)
        {
            movement.SetExternalVisualSuppressed(false);
            SetMoveSprites(true);

            if (!movement.isDead && !movement.IsEndingStage && !movement.IsRidingPlaying())
                movement.EnableExclusiveFromState();
        }

        RestoreMovementLockToBaseline(IsGlobalLockActive(), "ExternalTransitionThrow");
        RestoreBombControllerInputModeIfNeeded("ExternalTransitionThrow");

        if (thrownBomb != null && !thrownBomb.HasExploded)
            landWatchRoutine = StartCoroutine(WatchBombLandingThenResume(thrownBomb));
    }

    private void EmergencyUnlockAndReset(string reason)
    {
        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        if (releaseRoutine != null) StopCoroutine(releaseRoutine);
        if (landWatchRoutine != null) StopCoroutine(landWatchRoutine);

        pickupRoutine = null;
        releaseRoutine = null;
        landWatchRoutine = null;

        holding = false;
        isHoldingBomb = false;
        animLocking = false;
        activeCarryRenderer = null;

        SetAllPickupSprites(false);
        SetAllCarrySprites(false);

        if (movement != null)
        {
            movement.SetExternalVisualSuppressed(false);
            SetMoveSprites(true);

            if (!movement.isDead && !movement.IsEndingStage && !movement.IsRidingPlaying())
                movement.EnableExclusiveFromState();
        }

        RestoreMovementLockToBaseline(IsGlobalLockActive(), $"Emergency:{reason}");

        heldBomb = null;
        heldBombCollider = null;
        heldBombAnim = null;
        heldBombRb = null;
        heldBombNotifier = null;
        heldBombSpriteRenderer = null;

        RestoreBombControllerInputModeIfNeeded($"Emergency:{reason}");
    }

    private void LoadThrowSfxClipsIfNeeded()
    {
        if (throwSfxClips != null && throwSfxClips.Length == ThrowSfxPaths.Length)
            return;

        throwSfxClips = new AudioClip[ThrowSfxPaths.Length];
        for (int i = 0; i < ThrowSfxPaths.Length; i++)
            throwSfxClips[i] = Resources.Load<AudioClip>(ThrowSfxPaths[i]);
    }

    private void PlayRandomThrowSfx()
    {
        if (!GameAudioSettings.VoicesEnabled && !Assets.Scripts.Netcode.NetSync.IsServer)
            return;

        if (audioSource == null)
            return;

        LoadThrowSfxClipsIfNeeded();

        if (throwSfxClips == null || throwSfxClips.Length == 0)
            return;

        int tries = throwSfxClips.Length;
        while (tries-- > 0)
        {
            int idx = Random.Range(0, throwSfxClips.Length);
            var clip = throwSfxClips[idx];
            if (clip != null)
            {
                GameAudioSettings.PlayVoiceSfx(audioSource, clip, throwSfxVolume);
                return;
            }
        }
    }

    public Bomb FindNetworkPickupCandidate()
    {
        if (!CanPickupBombAtCurrentPosition()) return null;
        Vector2 origin = movement.Rigidbody != null ? movement.Rigidbody.position : (Vector2)transform.position;
        origin.x = Mathf.Round(origin.x / movement.tileSize) * movement.tileSize;
        origin.y = Mathf.Round(origin.y / movement.tileSize) * movement.tileSize;
        var hit = Physics2D.OverlapBox(origin, Vector2.one * movement.tileSize * 0.6f, 0, LayerMask.GetMask("Bomb"));
        return hit != null ? hit.GetComponent<Bomb>() : null;
    }

    public void PresentNetworkGlove(Vector2 direction, float progress, bool carry, bool throwing)
    {
        if (Assets.Scripts.Netcode.NetSync.Mode != Assets.Scripts.Netcode.NetSync.NetMode.Client || movement == null) return;
        SetAllPickupSprites(false); SetAllCarrySprites(false);
        if (!carry && !throwing) { if (!movement.isDead && !movement.IsEndingStage) movement.EnableExclusiveFromState(); return; }
        if (movement.isDead || movement.IsEndingStage) return;
        SetMoveSprites(false);
        var sprite = carry && progress >= 1 ? GetCarrySprite(direction) : GetPickupSprite(direction);
        if (sprite == null) return;
        sprite.enabled = true; sprite.loop = carry && progress >= 1; sprite.idle = carry && movement.Direction == Vector2.zero;
        int frames = GetAnimFrames(sprite);
        if (!sprite.loop) sprite.CurrentFrame = ClampFrame(sprite, Mathf.RoundToInt(Mathf.Clamp01(throwing ? 1 - progress : progress) * Mathf.Max(0, frames - 1)));
        sprite.RefreshFrame();
    }

    private void TryPickupInput()
    {
        if (animLocking) return;
        if (movement == null) return;

        if (movement.IsMounted) return;
        if (movement.IsRidingPlaying()) return;

        if (IsExternalBlockingDismount())
        {
            ApplyExternalBlockAndCancel("TryPickupInput_ExternalBlock");
            return;
        }

        var input = PlayerInputManager.Instance;
        if (input == null) return;

        int pid = movement.PlayerId;

        if (!input.GetDown(pid, PlayerAction.ActionA))
            return;

        Vector2 origin = movement.Rigidbody != null ? movement.Rigidbody.position : (Vector2)transform.position;
        origin.x = Mathf.Round(origin.x / movement.tileSize) * movement.tileSize;
        origin.y = Mathf.Round(origin.y / movement.tileSize) * movement.tileSize;

        int bombLayer = LayerMask.NameToLayer("Bomb");
        int bombMask = 1 << bombLayer;

        Collider2D hit = Physics2D.OverlapBox(origin, Vector2.one * (movement.tileSize * 0.6f), 0f, bombMask);
        if (hit == null) return;

        if (hit.GetComponent<BoilerCapturedBomb>() != null) return;

        if (!hit.TryGetComponent<Bomb>(out var bomb)) return;
        if (bomb == null) return;
        if (!CanPickupBombNow(bomb)) return;

        if (bomb.GetComponent<BoilerCapturedBomb>() != null) return;

        Vector2 pickupDir = GetCurrentFacingDirection();

        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        if (GameplayLatencyDiagnostics.Enabled)
            GameplayLatencyDiagnostics.Write(GameplayLatencyDiagnostics.For("power_glove_pickup", movement, bomb));
        pickupRoutine = StartCoroutine(PickupRoutine(bomb, pickupDir));
    }

    private IEnumerator PickupRoutine(Bomb bomb, Vector2 dir)
    {
        animLocking = true;

        dir = NormalizeCardinalOrDown(dir);

        CaptureMovementLockBaselineIfNeeded("PickupRoutine_Start");
        movement.SetInputLocked(true, false);

        CacheBombRefs(bomb);
        SetHeldBombPowerGloveHeld(true);

        if (IsExternalBlockingDismount())
        {
            ApplyExternalBlockAndCancel("PickupRoutine_ExternalBlock");
            yield break;
        }

        if (!IsHeldBombValid())
        {
            EmergencyUnlockAndReset("PickupRoutine_InvalidBombEarly");
            yield break;
        }

        PauseBombFuse(bomb, true);

        if (heldBombNotifier != null)
            heldBombNotifier.enabled = false;

        if (heldBombCollider != null)
            heldBombCollider.enabled = false;

        movement.SetExternalVisualSuppressed(true);
        SetMoveSprites(false);
        SetAllCarrySprites(false);
        SetAllPickupSprites(false);

        var pick = GetPickupSprite(dir);
        if (pick != null)
        {
            pick.enabled = true;
            pick.idle = false;
            pick.loop = false;
            pick.pingPong = false;
            pick.CurrentFrame = 0;
            pick.RefreshFrame();
        }

        AttachBombToPlayerAtGround();
        bomb.BindNetworkBombMotion(GetComponent<Assets.Scripts.Netcode.NetworkBombFx>(), Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Lift);
        bomb.ReportNetworkBombMotion(bomb.transform.position, (Vector2)transform.position + Vector2.up * movement.tileSize, PickupDuration, carryHeight: movement.tileSize);

        if (!IsHeldBombValid())
        {
            if (pick != null) pick.enabled = false;
            EmergencyUnlockAndReset("PickupRoutine_BombInvalidAfterAttach");
            yield break;
        }

        if (dir == Vector2.down)
            SetBombSorting(CarryOrderInLayer);
        else
            SetBombSorting(GroundOrderInLayer);

        float dur = Mathf.Max(0.01f, pickupLockTime);
        float t = 0f;

        Vector3 p = transform.position;
        p.x = Mathf.Round(p.x / movement.tileSize) * movement.tileSize;
        p.y = Mathf.Round(p.y / movement.tileSize) * movement.tileSize;

        float z = heldBomb != null ? heldBomb.transform.position.z : 0f;

        while (t < dur)
        {
            if (IsExternalBlockingDismount())
            {
                if (pick != null) pick.enabled = false;
                ApplyExternalBlockAndCancel("PickupRoutine_ExternalBlock_Loop");
                yield break;
            }

            if (!IsHeldBombValid())
            {
                if (pick != null) pick.enabled = false;
                EmergencyUnlockAndReset("PickupRoutine_BombInvalid_Loop");
                yield break;
            }

            t += Time.deltaTime;
            float a = Mathf.Clamp01(t / dur);

            float y = Mathf.Lerp(0f, movement.tileSize, a);
            heldBomb.transform.position = new Vector3(p.x, p.y + y, z);

            yield return null;
        }

        if (IsExternalBlockingDismount())
        {
            if (pick != null) pick.enabled = false;
            ApplyExternalBlockAndCancel("PickupRoutine_ExternalBlock_End");
            yield break;
        }

        if (!IsHeldBombValid())
        {
            if (pick != null) pick.enabled = false;
            EmergencyUnlockAndReset("PickupRoutine_BombInvalid_End");
            yield break;
        }

        heldBomb.transform.position = new Vector3(p.x, p.y + movement.tileSize, z);

        if (pick != null)
            pick.enabled = false;

        holding = true;
        isHoldingBomb = true;
        bomb.BindNetworkBombMotion(GetComponent<Assets.Scripts.Netcode.NetworkBombFx>(), Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Carry);
        bomb.ReportNetworkBombMotion(bomb.transform.position, bomb.transform.position, 0, carryHeight: movement.tileSize);

        SetBombSorting(CarryOrderInLayer);

        if (bombController != null)
        {
            if (!bombControllerUseAIInputOverridden)
            {
                prevBombControllerUseAIInput = bombController.useAIInput;
                bombControllerUseAIInputOverridden = true;
            }

            bombController.useAIInput = true;
        }

        RestoreMovementLockToBaseline(IsGlobalLockActive(), "PickupRoutine_End");

        animLocking = false;
        pickupRoutine = null;

        var input = PlayerInputManager.Instance;
        if (input == null || !input.Get(movement.PlayerId, PlayerAction.ActionA))
            yield break;
    }

    private void BeginRelease(Vector2 dir)
    {
        if (!holding) return;
        if (animLocking) return;

        if (IsExternalBlockingDismount())
        {
            ApplyExternalBlockAndCancel("BeginRelease_ExternalBlock");
            return;
        }

        if (!IsHeldBombValid())
        {
            EmergencyUnlockAndReset("BeginRelease_InvalidBomb");
            return;
        }

        if (releaseRoutine != null) StopCoroutine(releaseRoutine);
        releaseRoutine = StartCoroutine(ReleaseRoutine(dir));
    }

    private IEnumerator ReleaseRoutine(Vector2 dir)
    {
        animLocking = true;

        dir = NormalizeCardinalOrDown(dir);

        CaptureMovementLockBaselineIfNeeded("ReleaseRoutine_Start");
        movement.SetInputLocked(true, false);

        if (IsExternalBlockingDismount())
        {
            ApplyExternalBlockAndCancel("ReleaseRoutine_ExternalBlock");
            yield break;
        }

        SetAllPickupSprites(false);
        SetAllCarrySprites(false);

        var pick = GetPickupSprite(dir);
        if (pick != null)
        {
            pick.enabled = true;
            pick.idle = false;
            pick.loop = false;
            pick.pingPong = false;

            int frames = GetAnimFrames(pick);
            int last = Mathf.Max(0, frames - 1);
            pick.CurrentFrame = ClampFrame(pick, last);
            pick.RefreshFrame();
        }

        if (!IsHeldBombValid())
        {
            if (pick != null) pick.enabled = false;
            EmergencyUnlockAndReset("ReleaseRoutine_InvalidBombEarly");
            yield break;
        }

        SnapHeldBombToPlayerGround();
        DetachBombFromPlayerKeepWorld();

        SetBombSorting(GroundOrderInLayer);

        if (heldBombCollider != null)
            heldBombCollider.enabled = true;

        if (!IsHeldBombValid())
        {
            if (pick != null) pick.enabled = false;
            EmergencyUnlockAndReset("ReleaseRoutine_InvalidBombAfterDetach");
            yield break;
        }

        PlayRandomThrowSfx();
        SetHeldBombPowerGloveHeld(false);
        ThrowHeldBomb(dir);

        float t = 0f;
        float dur = Mathf.Max(0.01f, releaseLockTime);

        while (t < dur)
        {
            if (IsExternalBlockingDismount())
            {
                if (pick != null) pick.enabled = false;
                ApplyExternalBlockAndCancel("ReleaseRoutine_ExternalBlock_Loop");
                yield break;
            }

            if (!IsHeldBombValid())
            {
                if (pick != null) pick.enabled = false;
                EmergencyUnlockAndReset("ReleaseRoutine_InvalidBomb_Loop");
                yield break;
            }

            t += Time.deltaTime;

            if (pick != null)
            {
                int frames = GetAnimFrames(pick);
                if (frames > 1)
                {
                    float a = Mathf.Clamp01(t / dur);
                    int frame = Mathf.RoundToInt(Mathf.Lerp(frames - 1, 0, a));
                    pick.CurrentFrame = ClampFrame(pick, frame);
                    pick.RefreshFrame();
                }
            }

            yield return null;
        }

        if (pick != null)
            pick.enabled = false;

        holding = false;
        isHoldingBomb = false;
        activeCarryRenderer = null;

        movement.SetExternalVisualSuppressed(false);
        movement.EnableExclusiveFromState();

        RestoreMovementLockToBaseline(IsGlobalLockActive(), "ReleaseRoutine_End");
        RestoreBombControllerInputModeIfNeeded("ReleaseRoutine_End");

        animLocking = false;
        releaseRoutine = null;

        if (landWatchRoutine != null)
            StopCoroutine(landWatchRoutine);

        if (heldBomb != null && !heldBomb.HasExploded)
            landWatchRoutine = StartCoroutine(WatchBombLandingThenResume(heldBomb));
        else
            RestoreBombControllerInputModeIfNeeded("ReleaseRoutine_End_NoWatch");
    }

    private void UpdateCarryVisual()
    {
        if (!holding) return;

        if (IsExternalBlockingDismount())
        {
            ApplyExternalBlockAndCancel("UpdateCarryVisual_ExternalBlock");
            return;
        }

        if (!IsHeldBombValid())
        {
            EmergencyUnlockAndReset("UpdateCarryVisual_InvalidBomb");
            return;
        }

        Vector2 face = movement.Direction != Vector2.zero ? movement.Direction : movement.FacingDirection;
        face = NormalizeCardinalOrDown(face);

        bool isIdle = (movement.Direction == Vector2.zero);

        SetAllPickupSprites(false);

        var desired = GetCarrySprite(face);
        if (desired == null)
            return;

        if (activeCarryRenderer != desired)
        {
            if (activeCarryRenderer != null)
                activeCarryRenderer.enabled = false;

            SetAllCarrySprites(false);

            desired.enabled = true;
            desired.loop = true;
            desired.pingPong = false;

            activeCarryRenderer = desired;

            if (!desired.idle)
                desired.CurrentFrame = 0;

            desired.idle = isIdle;
            desired.RefreshFrame();
        }
        else
        {
            activeCarryRenderer.idle = isIdle;
            activeCarryRenderer.loop = true;
            activeCarryRenderer.pingPong = false;
            activeCarryRenderer.RefreshFrame();
        }

        if (IsHeldBombValid())
        {
            var p = heldBomb.transform.localPosition;
            p.x = 0f;
            p.y = movement.tileSize;
            heldBomb.transform.localPosition = p;
        }
    }

    // ---- Rede: visual-only da luva no DONO (cliente) ---------------------------
    // Chamado pelo NetworkPlayerState (só no dono) quando o estado replicado de
    // "segurando bomba" muda. Não mexe na bomba nem em colisão/física.

    public void NetVisualSetCarrying(bool carrying)
    {
        if (carrying == netVisualCarrying)
            return;

        if (carrying)
        {
            if (netThrowRoutine != null) { StopCoroutine(netThrowRoutine); netThrowRoutine = null; }
            netVisualCarrying = true;

            if (movement != null)
            {
                movement.SetExternalVisualSuppressed(true);
                SetMoveSprites(false);
            }
            SetAllPickupSprites(false);
            SetAllCarrySprites(false);
            netActiveCarry = null;

            NetVisualTickCarry(); // liga o carry no mesmo frame
        }
        else
        {
            netVisualCarrying = false;

            // Arremesso: pose de pickup em REVERSO (mesma sensação do single-player),
            // curta, na direção atual do dono. Se estiver morrendo, não toca.
            if (isActiveAndEnabled && netThrowRoutine == null &&
                movement != null && !movement.isDead)
                netThrowRoutine = StartCoroutine(NetVisualThrowRoutine(GetCurrentFacingDirection()));
            else
                NetVisualRestore();
        }
    }

    // Chamado a cada frame (pelo net layer) enquanto carrega, para seguir o facing.
    public void NetVisualTickCarry()
    {
        if (!netVisualCarrying || movement == null)
            return;

        Vector2 face = movement.Direction != Vector2.zero ? movement.Direction : movement.FacingDirection;
        face = NormalizeCardinalOrDown(face);
        bool isIdle = (movement.Direction == Vector2.zero);

        SetAllPickupSprites(false);

        var desired = GetCarrySprite(face);
        if (desired == null)
            return;

        if (netActiveCarry != desired)
        {
            if (netActiveCarry != null) netActiveCarry.enabled = false;
            SetAllCarrySprites(false);

            desired.enabled = true;
            desired.loop = true;
            desired.pingPong = false;
            if (!desired.idle) desired.CurrentFrame = 0;
            desired.idle = isIdle;
            desired.RefreshFrame();

            netActiveCarry = desired;
        }
        else
        {
            netActiveCarry.idle = isIdle;
            netActiveCarry.loop = true;
            netActiveCarry.pingPong = false;
            netActiveCarry.RefreshFrame();
        }
    }

    private IEnumerator NetVisualThrowRoutine(Vector2 dir)
    {
        dir = NormalizeCardinalOrDown(dir);
        SetAllCarrySprites(false);
        netActiveCarry = null;

        var pick = GetPickupSprite(dir);
        if (pick != null)
        {
            pick.enabled = true;
            pick.idle = false;
            pick.loop = false;
            pick.pingPong = false;
            int frames = GetAnimFrames(pick);
            pick.CurrentFrame = ClampFrame(pick, Mathf.Max(0, frames - 1));
            pick.RefreshFrame();
        }

        float t = 0f;
        float dur = Mathf.Max(0.01f, releaseLockTime);
        while (t < dur)
        {
            if (movement == null || movement.isDead)
                break;

            t += Time.deltaTime;
            if (pick != null)
            {
                int frames = GetAnimFrames(pick);
                if (frames > 1)
                {
                    float a = Mathf.Clamp01(t / dur);
                    int frame = Mathf.RoundToInt(Mathf.Lerp(frames - 1, 0, a));
                    pick.CurrentFrame = ClampFrame(pick, frame);
                    pick.RefreshFrame();
                }
            }
            yield return null;
        }

        if (pick != null) pick.enabled = false;
        netThrowRoutine = null;
        NetVisualRestore();
    }

    private void NetVisualRestore()
    {
        SetAllPickupSprites(false);
        SetAllCarrySprites(false);
        netActiveCarry = null;

        if (movement != null && !movement.isDead)
        {
            movement.SetExternalVisualSuppressed(false);
            movement.EnableExclusiveFromState();
        }
    }

    // Parada dura (morte): some com a pose SEM tocar o arremesso e SEM restaurar
    // os sprites de movimento — a animação de morte assume o visual.
    public void NetVisualHardStop()
    {
        if (netThrowRoutine != null) { StopCoroutine(netThrowRoutine); netThrowRoutine = null; }
        netVisualCarrying = false;
        netActiveCarry = null;
        SetAllPickupSprites(false);
        SetAllCarrySprites(false);
    }

    private IEnumerator WatchBombLandingThenResume(Bomb bomb)
    {
        if (bomb == null || bomb.HasExploded)
        {
            landWatchRoutine = null;
            yield break;
        }

        float timeout = 6f;
        float t = 0f;

        Rigidbody2D rb = bomb.GetComponent<Rigidbody2D>();
        Collider2D col = bomb.GetComponent<Collider2D>();
        BombAtGroundTileNotifier notifier = bomb.GetComponent<BombAtGroundTileNotifier>();

        while (t < timeout)
        {
            if (IsExternalBlockingDismount())
            {
                ApplyExternalBlockAndCancel("WatchLanding_ExternalBlock");
                landWatchRoutine = null;
                yield break;
            }

            t += Time.deltaTime;

            if (bomb == null || bomb.HasExploded)
                break;

            Vector2 pos = rb != null ? rb.position : (Vector2)bomb.transform.position;
            Vector2 vel = rb != null ? rb.linearVelocity : Vector2.zero;

            bool slow = vel.sqrMagnitude <= 0.04f;
            bool aligned =
                Mathf.Abs(pos.x - Mathf.Round(pos.x / movement.tileSize) * movement.tileSize) <= 0.02f &&
                Mathf.Abs(pos.y - Mathf.Round(pos.y / movement.tileSize) * movement.tileSize) <= 0.02f;

            if (bomb.IsBeingPunched || bomb.IsBeingKicked)
            {
                yield return null;
                continue;
            }

            if (slow && aligned)
            {
                if (col != null)
                    col.enabled = true;

                if (notifier != null)
                    notifier.enabled = true;

                RestoreBombAnimation();

                if (bomb.IsFusePaused)
                    PauseBombFuse(bomb, false);

                landWatchRoutine = null;
                RestoreBombControllerInputModeIfNeeded("WatchLanding_Aligned");
                yield break;
            }

            yield return null;
        }

        if (bomb != null && !bomb.HasExploded)
        {
            if (col != null)
                col.enabled = true;

            if (notifier != null)
                notifier.enabled = true;

            RestoreBombAnimation();

            if (bomb.IsFusePaused)
                PauseBombFuse(bomb, false);
        }

        landWatchRoutine = null;
        RestoreBombControllerInputModeIfNeeded("WatchLanding_Timeout");
    }

    private void ThrowHeldBomb(Vector2 dir)
    {
        if (!IsHeldBombValid())
            return;

        LayerMask obstacles = movement.obstacleMask | LayerMask.GetMask("Enemy", "Bomb", "Player");

        Vector2 logicalOrigin = movement.Rigidbody != null ? movement.Rigidbody.position : (Vector2)transform.position;
        logicalOrigin.x = Mathf.Round(logicalOrigin.x / movement.tileSize) * movement.tileSize;
        logicalOrigin.y = Mathf.Round(logicalOrigin.y / movement.tileSize) * movement.tileSize;

        heldBomb.StartPunch(
            dir,
            movement.tileSize,
            ThrowDistanceTiles,
            obstacles,
            bombController != null ? bombController.destructibleTiles : null,
            visualStartYOffset: movement.tileSize,
            logicalOriginOverride: logicalOrigin,
            presenter: GetComponent<Assets.Scripts.Netcode.NetworkBombFx>(),
            motionKind: Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Throw
        );
    }

    private void CacheBombRefs(Bomb bomb)
    {
        heldBomb = bomb;
        heldBombCollider = bomb != null ? bomb.GetComponent<Collider2D>() : null;
        heldBombAnim = bomb != null ? bomb.GetComponentInChildren<AnimatedSpriteRenderer>(true) : null;
        heldBombRb = bomb != null ? bomb.GetComponent<Rigidbody2D>() : null;
        heldBombNotifier = bomb != null ? bomb.GetComponent<BombAtGroundTileNotifier>() : null;
        heldBombSpriteRenderer = bomb != null ? bomb.GetComponent<SpriteRenderer>() : null;
    }

    private void AttachBombToPlayerAtGround()
    {
        if (!IsHeldBombValid())
            return;

        heldBombOriginalParent = heldBomb.transform.parent;
        heldBombOriginalLocalPos = heldBomb.transform.localPosition;
        heldBombOriginalLocalRot = heldBomb.transform.localRotation;
        heldBombOriginalLocalScale = heldBomb.transform.localScale;

        heldBomb.transform.SetParent(transform, true);

        Vector3 p = transform.position;
        p.x = Mathf.Round(p.x / movement.tileSize) * movement.tileSize;
        p.y = Mathf.Round(p.y / movement.tileSize) * movement.tileSize;

        float z = heldBomb.transform.position.z;

        heldBomb.transform.position = new Vector3(p.x, p.y, z);
        heldBomb.transform.localRotation = Quaternion.identity;

        SetBombSorting(CarryOrderInLayer);
    }

    private void DetachBombFromPlayerKeepWorld()
    {
        if (heldBomb == null)
            return;

        Vector3 worldPos = heldBomb.transform.position;
        Quaternion worldRot = heldBomb.transform.rotation;

        heldBomb.transform.SetParent(heldBombOriginalParent, true);
        heldBomb.transform.SetPositionAndRotation(worldPos, worldRot);
        heldBomb.transform.localScale = heldBombOriginalLocalScale;
    }

    private void SnapHeldBombToPlayerGround()
    {
        if (heldBomb == null)
            return;

        Vector3 p = transform.position;
        p.x = Mathf.Round(p.x / movement.tileSize) * movement.tileSize;
        p.y = Mathf.Round(p.y / movement.tileSize) * movement.tileSize;

        heldBomb.transform.position = new Vector3(p.x, p.y, heldBomb.transform.position.z);
    }

    private void SetBombSorting(int orderInLayer)
    {
        if (heldBombSpriteRenderer != null)
            heldBombSpriteRenderer.sortingOrder = orderInLayer;
    }

    private void RestoreBombAnimation()
    {
        if (heldBombAnim == null)
            return;

        heldBombAnim.idle = false;
        heldBombAnim.loop = true;
        heldBombAnim.pingPong = false;
        heldBombAnim.SetFrozen(false);
        heldBombAnim.RefreshFrame();
    }

    private void PauseBombFuse(Bomb bomb, bool pause)
    {
        if (bomb == null)
            return;

        bomb.SetFusePaused(pause);
    }

    private void SetHeldBombPowerGloveHeld(bool held)
    {
        if (heldBomb != null)
        {
            if (!held) heldBomb.EndNetworkBombMotion(heldBomb.transform.position);
            heldBomb.SetPowerGloveHeld(held);
        }
    }

    private void RestoreBombControllerInputModeIfNeeded(string reason)
    {
        if (bombController == null)
            return;

        if (!bombControllerUseAIInputOverridden)
            return;

        bombController.useAIInput = prevBombControllerUseAIInput;
        bombControllerUseAIInputOverridden = false;
    }

    private void CaptureMovementLockBaselineIfNeeded(string reason)
    {
        if (movementLockCaptured) return;
        if (movement == null) return;

        prevMovementLocked = movement.InputLocked;
        movementLockCaptured = true;
    }

    private void RestoreMovementLockToBaseline(bool globalLock, string reason)
    {
        if (movement == null)
        {
            movementLockCaptured = false;
            return;
        }

        if (!movementLockCaptured)
            return;

        // Pause gates gameplay globally; it does not own movement.InputLocked.
        // A coroutine can finish its final yield on the frame pause begins. Do
        // not turn that temporary pause into a permanent movement lock after resume.
        if (globalLock && (!GamePauseController.IsPaused || IsNonPauseGlobalLockActive()))
        {
            movement.SetInputLocked(true, false);
            movementLockCaptured = false;
            return;
        }

        bool baseline = prevMovementLocked;
        movement.SetInputLocked(baseline, false);

        movementLockCaptured = false;
    }

    private void CancelPowerGloveAndDestroyHeldBomb(string reason)
    {
        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        if (releaseRoutine != null) StopCoroutine(releaseRoutine);
        if (landWatchRoutine != null) StopCoroutine(landWatchRoutine);

        pickupRoutine = null;
        releaseRoutine = null;
        landWatchRoutine = null;

        holding = false;
        isHoldingBomb = false;
        animLocking = false;
        activeCarryRenderer = null;

        SetAllPickupSprites(false);
        SetAllCarrySprites(false);

        if (movement != null)
        {
            movement.SetExternalVisualSuppressed(false);
            SetMoveSprites(true);

            if (!movement.isDead && !movement.IsEndingStage && !movement.IsRidingPlaying())
                movement.EnableExclusiveFromState();
        }

        if (heldBomb != null)
        {
            var go = heldBomb.gameObject;

            heldBomb = null;
            heldBombCollider = null;
            heldBombAnim = null;
            heldBombRb = null;
            heldBombNotifier = null;
            heldBombSpriteRenderer = null;

            if (go != null)
                Destroy(go);
        }
        else
        {
            heldBomb = null;
            heldBombCollider = null;
            heldBombAnim = null;
            heldBombRb = null;
            heldBombNotifier = null;
            heldBombSpriteRenderer = null;
        }

        RestoreMovementLockToBaseline(IsGlobalLockActive(), $"Cancel:{reason}");
        RestoreBombControllerInputModeIfNeeded($"Cancel:{reason}");
    }

    private void ForceDropIfHolding()
    {
        if (!holding)
        {
            RestoreBombControllerInputModeIfNeeded("ForceDrop_NotHolding");
            isHoldingBomb = false;

            RestoreMovementLockToBaseline(false, "ForceDrop_NotHolding");
            return;
        }

        holding = false;
        isHoldingBomb = false;
        activeCarryRenderer = null;
        animLocking = false;

        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        if (releaseRoutine != null) StopCoroutine(releaseRoutine);
        if (landWatchRoutine != null) StopCoroutine(landWatchRoutine);

        pickupRoutine = null;
        releaseRoutine = null;
        landWatchRoutine = null;

        if (heldBomb != null && !heldBomb.HasExploded)
        {
            SetHeldBombPowerGloveHeld(false);
            DetachBombFromPlayerKeepWorld();

            SetBombSorting(GroundOrderInLayer);

            if (heldBombCollider != null)
                heldBombCollider.enabled = true;

            if (heldBombNotifier != null)
                heldBombNotifier.enabled = true;

            RestoreBombAnimation();
            PauseBombFuse(heldBomb, false);
        }

        if (movement != null)
        {
            movement.SetExternalVisualSuppressed(false);
            movement.EnableExclusiveFromState();
        }

        heldBomb = null;
        heldBombCollider = null;
        heldBombAnim = null;
        heldBombRb = null;
        heldBombNotifier = null;
        heldBombSpriteRenderer = null;

        RestoreMovementLockToBaseline(IsGlobalLockActive(), "ForceDropIfHolding");
        RestoreBombControllerInputModeIfNeeded("ForceDropIfHolding");
    }

    private bool IsGlobalLockActive() => GamePauseController.IsPaused || IsNonPauseGlobalLockActive();

    private bool IsNonPauseGlobalLockActive()
    {
        if (ClownMaskBoss.BossIntroRunning) return true;
        if (IsExternalBlockingDismount()) return true;

        if (StageIntroTransition.Instance != null &&
            (StageIntroTransition.Instance.IntroRunning || StageIntroTransition.Instance.EndingRunning))
            return true;

        return false;
    }

    private AnimatedSpriteRenderer GetPickupSprite(Vector2 dir)
    {
        if (dir == Vector2.up) return pickupUp;
        if (dir == Vector2.down) return pickupDown;
        if (dir == Vector2.left) return pickupLeft;
        if (dir == Vector2.right) return pickupRight;
        return pickupDown;
    }

    private AnimatedSpriteRenderer GetCarrySprite(Vector2 dir)
    {
        if (dir == Vector2.up) return carryUp;
        if (dir == Vector2.down) return carryDown;
        if (dir == Vector2.left) return carryLeft;
        if (dir == Vector2.right) return carryRight;
        return carryDown;
    }

    private void SetAllPickupSprites(bool enabled)
    {
        if (pickupUp != null) pickupUp.enabled = enabled;
        if (pickupDown != null) pickupDown.enabled = enabled;
        if (pickupLeft != null) pickupLeft.enabled = enabled;
        if (pickupRight != null) pickupRight.enabled = enabled;
    }

    private void SetAllCarrySprites(bool enabled)
    {
        if (carryUp != null) carryUp.enabled = enabled;
        if (carryDown != null) carryDown.enabled = enabled;
        if (carryLeft != null) carryLeft.enabled = enabled;
        if (carryRight != null) carryRight.enabled = enabled;
    }

    private void SetMoveSprites(bool enabled)
    {
        if (movement == null) return;

        if (movement.spriteRendererUp != null) movement.spriteRendererUp.enabled = enabled;
        if (movement.spriteRendererDown != null) movement.spriteRendererDown.enabled = enabled;
        if (movement.spriteRendererLeft != null) movement.spriteRendererLeft.enabled = enabled;
        if (movement.spriteRendererRight != null) movement.spriteRendererRight.enabled = enabled;
    }

    private Vector2 GetCurrentFacingDirection()
    {
        if (movement == null)
            return NormalizeCardinalOrDown(lastFacingDir);

        if (movement.FacingDirection.sqrMagnitude > 0.01f)
            return NormalizeCardinalOrDown(movement.FacingDirection);

        if (movement.Direction.sqrMagnitude > 0.01f)
            return NormalizeCardinalOrDown(movement.Direction);

        return NormalizeCardinalOrDown(lastFacingDir);
    }

    private static Vector2 NormalizeCardinalOrDown(Vector2 dir)
    {
        if (dir.sqrMagnitude <= 0.01f)
            return Vector2.down;

        if (Mathf.Abs(dir.x) > Mathf.Abs(dir.y))
            return new Vector2(Mathf.Sign(dir.x), 0f);

        return new Vector2(0f, Mathf.Sign(dir.y));
    }

    private static int GetAnimFrames(AnimatedSpriteRenderer r)
    {
        if (r == null) return 0;
        return r.animationSprite != null ? r.animationSprite.Length : 0;
    }

    private static int ClampFrame(AnimatedSpriteRenderer r, int frame)
    {
        int n = GetAnimFrames(r);
        if (n <= 0) return 0;
        if (frame < 0) return 0;
        if (frame >= n) return n - 1;
        return frame;
    }

    public void TryDestroyHeldBombByHoleUsingBombController()
    {
        if (bombController == null) return;
        if (movement == null) return;
        if (heldBomb == null) return;

        var bombGo = heldBomb.gameObject;
        if (bombGo == null) return;

        if (heldBomb.HasExploded)
        {
            EmergencyUnlockAndReset("Hole_Destroy_AlreadyExploded");
            return;
        }

        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        if (releaseRoutine != null) StopCoroutine(releaseRoutine);
        if (landWatchRoutine != null) StopCoroutine(landWatchRoutine);

        pickupRoutine = null;
        releaseRoutine = null;
        landWatchRoutine = null;

        holding = false;
        isHoldingBomb = false;
        animLocking = false;
        activeCarryRenderer = null;

        SetAllPickupSprites(false);
        SetAllCarrySprites(false);

        movement.SetExternalVisualSuppressed(false);

        Vector2 ground = movement.Rigidbody != null ? movement.Rigidbody.position : (Vector2)transform.position;
        ground.x = Mathf.Round(ground.x / movement.tileSize) * movement.tileSize;
        ground.y = Mathf.Round(ground.y / movement.tileSize) * movement.tileSize;

        Vector2 visual = ground + Vector2.up * movement.tileSize;

        if (heldBombRb != null)
        {
            heldBombRb.linearVelocity = Vector2.zero;
            heldBombRb.angularVelocity = 0f;
        }

        if (heldBombNotifier != null)
            heldBombNotifier.enabled = false;

        if (heldBombCollider != null)
            heldBombCollider.enabled = false;

        if (heldBombSpriteRenderer != null)
            heldBombSpriteRenderer.sortingOrder = CarryOrderInLayer;

        SetHeldBombPowerGloveHeld(false);
        DetachBombFromPlayerKeepWorld();
        bombGo.transform.position = new Vector3(visual.x, visual.y, bombGo.transform.position.z);

        heldBomb = null;
        heldBombCollider = null;
        heldBombAnim = null;
        heldBombRb = null;
        heldBombNotifier = null;
        heldBombSpriteRenderer = null;

        RestoreBombControllerInputModeIfNeeded("Hole_Destroy");
        RestoreMovementLockToBaseline(IsGlobalLockActive(), "Hole_Destroy");

        bombController.NotifyBombAtHoleWithVisualOffset(ground, bombGo, 1f, refund: true);
    }

    public void Enable() => enabledAbility = true;

    public void Disable()
    {
        enabledAbility = false;
        activeCarryRenderer = null;
        ForceDropIfHolding();
        SetAllPickupSprites(false);
        SetAllCarrySprites(false);
        isHoldingBomb = false;
    }
}
