using Assets.Scripts.Interface;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(MovementController))]
[RequireComponent(typeof(CharacterHealth))]
[RequireComponent(typeof(PlayerRidingController))]
public class PlayerMountCompanion : MonoBehaviour
{
    [Header("Mounts Prefabs")]
    public GameObject blueLouiePrefab;
    public GameObject blackLouiePrefab;
    public GameObject purpleLouiePrefab;
    public GameObject greenLouiePrefab;
    public GameObject yellowLouiePrefab;
    public GameObject pinkLouiePrefab;
    public GameObject redLouiePrefab;
    public GameObject molePrefab;
    public GameObject tankPrefab;

    [Header("Local Offset")]
    public Vector2 localOffset = new(0f, -0.15f);

    [Header("Player Invulnerability After Losing Louie")]
    public float playerInvulnerabilityAfterLoseLouieSeconds = 0.8f;

    [Header("Visual Sync")]
    public bool blinkPlayerTogetherWithLouie = true;

    [Header("Louie Mount SFX")]
    public AudioClip mountLouieSfx;
    [Range(0f, 1f)] public float mountLouieVolume = 1f;
    [SerializeField] string blueLouieMountSfxName = "MountBlueLouie";
    [SerializeField] string blackLouieMountSfxName = "MountBlackLouie";
    [SerializeField] string purpleLouieMountSfxName = "MountPurpleLouie";
    [SerializeField] string greenLouieMountSfxName = "MountGreenLouie";
    [SerializeField] string yellowLouieMountSfxName = "MountYellowLouie";
    [SerializeField] string pinkLouieMountSfxName = "MountPinkLouie";
    [SerializeField] string redLouieMountSfxName = "MountRedLouie";

    readonly Dictionary<MountedType, AudioClip> _worldMountSfxCache = new();

    AudioClip pendingMountSfx;
    float pendingMountVolume = 1f;

    MovementController movement;
    CharacterHealth playerHealth;

    const float RidingTransitionInvulnerabilityBufferSeconds = 0.05f;

    GameObject currentLouie;
    MountedType mountedType = MountedType.None;

    CharacterHealth mountedLouieHealth;
    int mountedLouieHp;

    AbilitySystem abilitySystem;
    BombPunchAbility punchAbility;
    bool punchOwned;

    bool louieAbilitiesLocked;
    bool louieAbilitiesLockApplied;

    float dashInvulRemainingPlayer;
    float dashInvulRemainingLouie;

    float playerOriginalBlinkInterval;
    float playerOriginalTempSlowdownStartNormalized;
    float playerOriginalTempEndBlinkMultiplier;
    Coroutine restorePlayerBlinkRoutine;

    readonly Dictionary<MountedType, GameObject> prefabByType = new();
    readonly Dictionary<ItemType, MountedType> mountedByEggType = new();

    readonly Dictionary<MountedType, Action> applyMountedAbility = new();
    MountAbilitySfxConfig currentAbilityCfg;

    Coroutine autoRemountRoutine;
    bool autoRemountRequested;
    bool killDetachedLouieByExplosion;

    GameObject pendingWorldMountLouie;
    MountedType pendingWorldMountType = MountedType.None;
    MountEggQueue pendingWorldMountQueue;
    public uint MountDeathRevision { get; private set; }
    GameObject detachedPresentation;
    MountedType detachedPresentationType;

    void Awake()
    {
        movement = GetComponent<MovementController>();

        playerHealth = GetComponent<CharacterHealth>();
        if (playerHealth != null)
        {
            playerOriginalBlinkInterval = playerHealth.hitBlinkInterval;
            playerOriginalTempSlowdownStartNormalized = playerHealth.tempSlowdownStartNormalized;
            playerOriginalTempEndBlinkMultiplier = playerHealth.tempEndBlinkMultiplier;
        }

        if (!TryGetComponent(out abilitySystem))
            abilitySystem = gameObject.AddComponent<AbilitySystem>();

        BuildTypeMaps();
        BuildAbilityStrategy();

        abilitySystem.RebuildCache();
        punchAbility = abilitySystem.Get<BombPunchAbility>(BombPunchAbility.AbilityId);
        if (punchAbility != null)
            punchAbility.SetLockedByLouie(false);

        punchOwned = PlayerPersistentStats.GetRuntime(GetPlayerId()).CanPunchBombs;
    }

    void Update()
    {
        using var performanceSample = BattleModePerformanceMarkers.MountCompanionUpdate.Auto();

        punchOwned = PlayerPersistentStats.GetRuntime(GetPlayerId()).CanPunchBombs;

        bool shouldLock =
            MechaBossSequence.MechaIntroRunning ||
            (StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning);

        if (shouldLock != louieAbilitiesLocked)
            SetLouieAbilitiesLocked(shouldLock, affectVisuals: false);

        TickDashInvulnerability();
        var presentationRider = GetComponent<PlayerRidingController>();
        if (presentationRider == null || !presentationRider.IsPlaying) { detachedPresentation = null; detachedPresentationType = MountedType.None; }

        if (currentLouie != null && mountedType != MountedType.Blue)
            EnforceNoPunchWhileMountedNonBlue();

        DropDeadMount();
    }

    // Whatever killed the mount without telling its rider, nobody keeps riding nothing.
    void DropDeadMount()
    {
        if (movement == null || !movement.IsMounted || movement.isDead || movement.IsEndingStage ||
            movement.IsRidingPlaying() || !Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (currentLouie == null)
        {
            currentLouie = null;
            ClearDashInvulnerabilityNow();
            ResetMountedStateAndAbilities();
            FinishLoseMountAfterRidingWithoutLouie(movement.FacingDirection);
        }
        else if (IsDead(currentLouie)) LoseMount();
    }

    // Arena damage to a player: the jump on or off a mount is safe, and a mount takes the hit for its rider.
    public static void HurtPlayer(MovementController player, int damage)
    {
        if (player == null || player.isDead || player.IsEndingStage || !player.TryGetComponent<CharacterHealth>(out var health) || health.IsInvulnerable) return;
        if (player.TryGetComponent<PlayerMountCompanion>(out var companion))
        {
            if (player.IsRidingPlaying()) { companion.HandleDamageWhileMounting(damage); return; }
            if (player.IsMounted) { companion.OnMountedLouieHit(damage, false); return; }
        }
        health.TakeDamage(damage);
    }

    // Every damage of a player arrives here before it reaches a heart.
    public bool TakesHit(int damage, bool fromExplosion)
    {
        if (movement == null || movement.isDead) return false;
        if (HandleDamageWhileMounting(damage)) return true;
        if (!movement.IsMounted || currentLouie == null) return false;
        OnMountedLouieHit(damage, fromExplosion);
        return true;
    }

    // A mount below a player is hurt only through that player.
    public static bool IsRidden(MovementController mount) =>
        mount is MountMovementController && mount.GetComponentInParent<PlayerMountCompanion>() != null;

    void OnDestroy()
    {
        if (movement != null)
            movement.Died -= OnPlayerDied;
    }

    #region Mount API (Public)

    public void MountBlueLouie() => Mount(MountedType.Blue);
    public void MountBlackLouie() => Mount(MountedType.Black);
    public void MountPurpleLouie() => Mount(MountedType.Purple);
    public void MountGreenLouie() => Mount(MountedType.Green);
    public void MountYellowLouie() => Mount(MountedType.Yellow);
    public void MountPinkLouie() => Mount(MountedType.Pink);
    public void MountRedLouie() => Mount(MountedType.Red);

    public void MountBlueLouie(Vector2 facingDirection) => Mount(MountedType.Blue, facingDirection);
    public void MountBlackLouie(Vector2 facingDirection) => Mount(MountedType.Black, facingDirection);
    public void MountPurpleLouie(Vector2 facingDirection) => Mount(MountedType.Purple, facingDirection);
    public void MountGreenLouie(Vector2 facingDirection) => Mount(MountedType.Green, facingDirection);
    public void MountYellowLouie(Vector2 facingDirection) => Mount(MountedType.Yellow, facingDirection);
    public void MountPinkLouie(Vector2 facingDirection) => Mount(MountedType.Pink, facingDirection);
    public void MountRedLouie(Vector2 facingDirection) => Mount(MountedType.Red, facingDirection);

    public void RestoreMountedBlueLouie() => RestoreMounted(MountedType.Blue);
    public void RestoreMountedBlackLouie() => RestoreMounted(MountedType.Black);
    public void RestoreMountedPurpleLouie() => RestoreMounted(MountedType.Purple);
    public void RestoreMountedGreenLouie() => RestoreMounted(MountedType.Green);
    public void RestoreMountedYellowLouie() => RestoreMounted(MountedType.Yellow);
    public void RestoreMountedPinkLouie() => RestoreMounted(MountedType.Pink);
    public void RestoreMountedRedLouie() => RestoreMounted(MountedType.Red);
    public void RestoreMountedMole() => RestoreMounted(MountedType.Mole);
    public void RestoreMountedTank() => RestoreMounted(MountedType.Tank);

    public MountedType GetMountedLouieType() => currentLouie == null ? MountedType.None : mountedType;

    // F6 — mostra/esconde o Louie no CLIENTE (SÓ visual), a partir do tipo replicado
    // pelo NetworkPlayerState. O gameplay (montar/habilidades/dano) é host-autoritativo,
    // e o sprite "montado" do player já replica via NetworkPlayerAnimation; aqui só
    // anexamos o objeto do Louie ao player (sem FinalizeMount/ApplyRules).
    public void ShowMountVisualClient(MountedType type)
    {
        if (mountedType == type && currentLouie != null)
            return;

        HideMountVisualClient();

        if (type == MountedType.None || movement == null)
            return;

        var prefab = GetPrefab(type);
        if (prefab == null)
            return;

        mountedType = type;
        currentLouie = Instantiate(prefab, transform);
        EnsureWorld3WaterSubmersionEffect(currentLouie, type);
        SetupLouieAsChildMounted(currentLouie);
        DisableLouieComponentsForMount(currentLouie);
        SetMountedLouieVisible(true);
    }

    public void HideMountVisualClient()
    {
        if (currentLouie != null)
        {
            currentLouie.SetActive(false);
            Destroy(currentLouie);
            currentLouie = null;
        }
        mountedType = MountedType.None;
    }
    public CharacterHealth GetMountedLouieHealth() => mountedLouieHealth;
    public bool HasMountedLouie() => currentLouie != null;
    public GameObject GetMountedLouieObject() => currentLouie;
    public GameObject GetMountPresentationObject()
    {
        if (pendingWorldMountLouie != null) return pendingWorldMountLouie;
        if (currentLouie != null) return currentLouie;
        var rider = GetComponent<PlayerRidingController>();
        return rider != null && rider.IsPlaying ? detachedPresentation : null;
    }
    public MountedType GetMountPresentationType() => currentLouie != null || pendingWorldMountLouie != null ? mountedType : detachedPresentationType;
    public Vector3 GetDismountLandingPosition() => GetPlayerTileCenter();


    public void ClearMountedStateForForcedArenaRemoval()
    {
        if (currentLouie != null)
            Destroy(currentLouie);

        currentLouie = null;
        ClearDashInvulnerabilityNow();
        ResetMountedStateAndAbilities();
    }

    public void RestoreMountedFromPersistent()
    {
        if (currentLouie != null)
            return;

        var state = PlayerPersistentStats.Get(GetPlayerId());
        RestoreMounted(state.MountedLouie);
    }

    public bool TryPlayMountedLouieEndStage(float totalTime, int frameCount)
    {
        var visual = GetLouieRidingVisual(currentLouie);
        if (visual == null)
            return false;

        return visual.TryPlayEndStage(totalTime, frameCount);
    }

    public bool CancelRidingTransitionForEndStage()
    {
        var rider = GetComponent<PlayerRidingController>();
        if (rider == null || !rider.IsPlaying)
            return false;

        rider.CancelRiding();

        if (autoRemountRoutine != null)
        {
            StopCoroutine(autoRemountRoutine);
            autoRemountRoutine = null;
        }

        autoRemountRequested = false;

        if (movement != null && !movement.IsMounted)
        {
            if (currentLouie != null)
                Destroy(currentLouie);

            currentLouie = null;
            pendingMountSfx = null;
            pendingMountVolume = 1f;
            ClearDashInvulnerabilityNow();
            ResetMountedStateAndAbilities();
        }

        return true;
    }

    public void Mount(MountedType type)
    {
        if (type == MountedType.None)
            return;

        Vector2 facing = ResolveFacingForMount(Vector2.zero);
        TryMount(GetPrefab(type), type, facing);
    }

    public void Mount(MountedType type, Vector2 facingDirection)
    {
        if (type == MountedType.None)
            return;

        Vector2 facing = ResolveFacingForMount(facingDirection);
        TryMount(GetPrefab(type), type, facing);
    }

    public void RestoreMounted(MountedType type)
    {
        RestoreMountedImmediate(type);
    }

    #endregion

    #region Core Mount Flow

    Vector2 ResolveFacingForMount(Vector2 requestedFacing)
    {
        Vector2 facing = requestedFacing;

        if (facing == Vector2.zero && movement != null)
        {
            if (movement.Direction != Vector2.zero)
                facing = movement.Direction;
            else
                facing = movement.FacingDirection;
        }

        if (facing == Vector2.zero)
            facing = Vector2.down;

        if (Mathf.Abs(facing.x) >= Mathf.Abs(facing.y))
            return facing.x >= 0f ? Vector2.right : Vector2.left;

        return facing.y >= 0f ? Vector2.up : Vector2.down;
    }

    void ApplyMountFacing(Vector2 facingDirection)
    {
        Vector2 facing = ResolveFacingForMount(facingDirection);

        if (movement != null)
            movement.ForceFacingDirection(facing);

        if (currentLouie != null)
        {
            if (currentLouie.TryGetComponent<MountMovementController>(out var lm) && lm != null)
                lm.ForceFacingDirection(facing);
            else if (currentLouie.TryGetComponent<MovementController>(out var mc) && mc != null)
                mc.ForceFacingDirection(facing);
        }
    }

    void RestoreMountedImmediate(MountedType type)
    {
        if (currentLouie != null || movement == null || type == MountedType.None)
            return;

        var prefab = GetPrefab(type);
        if (prefab == null)
            return;

        mountedType = type;

        currentLouie = Instantiate(prefab, transform);
        EnsureWorld3WaterSubmersionEffect(currentLouie, type);
        SetupLouieAsChildMounted(currentLouie);

        CacheMountedLouieHealth(currentLouie);
        DisableLouieComponentsForMount(currentLouie);

        FinalizeMount(type, movement.FacingDirection);
    }

    void TryMount(GameObject prefab, MountedType type, Vector2 facingDirection)
    {
        if (prefab == null || movement == null || currentLouie != null)
            return;

        Vector2 resolvedFacing = ResolveFacingForMount(facingDirection);

        var rider = GetComponent<PlayerRidingController>();
        if (rider != null && rider.TryPlayMount(
            resolvedFacing,
            onComplete: () => FinalizeMount(type, resolvedFacing),
            onStart: () =>
            {
                MarkRidingUninterruptible(rider.ridingSeconds, blink: false);
                SpawnLouieForMount(prefab, type, duringRiding: true, resolvedFacing);
            }))
            return;

        SpawnLouieForMount(prefab, type, duringRiding: false, resolvedFacing);
        FinalizeMount(type, resolvedFacing);
    }

    void SpawnLouieForMount(GameObject prefab, MountedType type, bool duringRiding, Vector2 facingDirection)
    {
        if (prefab == null || currentLouie != null)
            return;

        mountedType = type;

        currentLouie = Instantiate(prefab, transform);
        EnsureWorld3WaterSubmersionEffect(currentLouie, type);
        SetupLouieAsChildMounted(currentLouie);

        CacheMountedLouieHealth(currentLouie);
        DisableLouieComponentsForMount(currentLouie);

        ApplyMountFacing(facingDirection);

        if (duringRiding)
            SetMountedLouieVisible(true);

        PlayMountSfxIfAny();
    }

    void FinalizeMount(MountedType type, Vector2 facingDirection)
    {
        if (currentLouie == null || movement == null)
            return;

        mountedType = type;

        movement.SetMountedOnLouie(true);

        var ridingVisual = GetLouieRidingVisual(currentLouie);
        bool useHeadOnly = ridingVisual != null && ridingVisual.useHeadOnlyPlayerVisual;

        movement.SetUseHeadOnlyWhenMounted(useHeadOnly);

        bool isPink = mountedType == MountedType.Pink;
        movement.SetMountedSpritesLocalYOverride(isPink, movement.pinkMountedSpritesLocalY);

        EnableAndBindLouieRidingVisual(currentLouie);
        ApplyMountFacing(facingDirection);

        SetMountedLouieVisible(true);

        ApplyRulesForCurrentMount();

        movement.Died -= OnPlayerDied;
        movement.Died += OnPlayerDied;
    }

    void SetupLouieAsChildMounted(GameObject louie)
    {
        louie.transform.SetLocalPositionAndRotation(localOffset, Quaternion.identity);
        louie.transform.localScale = Vector3.one;
    }

    void CacheMountedLouieHealth(GameObject louie)
    {
        mountedLouieHealth = louie.GetComponentInChildren<CharacterHealth>(true);
        mountedLouieHp = 1;

        if (mountedLouieHealth != null)
            mountedLouieHp = Mathf.Max(1, mountedLouieHealth.life);
    }

    void DisableLouieComponentsForMount(GameObject louie)
    {
        if (louie == null)
            return;

        if (louie.TryGetComponent<MountMovementController>(out var lm))
        {
            lm.BindOwner(movement, localOffset);
            lm.enabled = false;
        }

        if (louie.TryGetComponent<Rigidbody2D>(out var rb))
            rb.simulated = false;

        if (louie.TryGetComponent<Collider2D>(out var col))
            col.enabled = false;

        if (louie.TryGetComponent<BombController>(out var bc))
            bc.enabled = false;

        EnableAndBindLouieRidingVisual(louie);
    }

    #endregion

    #region Damage / Lose / Unmount

    bool skipQueueRemountOnce;

    public void OnMountedLouieHit(int damage, bool fromExplosion)
    {
        if (currentLouie == null || mountedLouieHealth != null &&
            (mountedLouieHealth.IsInvulnerable || mountedLouieHealth.HasExternalInvulnerability))
            return;

        int dmg = Mathf.Max(1, damage);

        if (fromExplosion)
        {
            bool willDie = mountedLouieHealth != null
                ? (mountedLouieHealth.life - dmg) <= 0
                : (mountedLouieHp - dmg) <= 0;

            if (willDie)
            {
                if (TryGetComponent<MountEggQueue>(out var q) && q != null)
                    q.AllowEggExplosionDamageForFrames(2);
            }
        }

        if (mountedLouieHealth != null)
        {
            if (mountedLouieHealth.IsInvulnerable)
                return;

            mountedLouieHealth.TakeDamage(dmg, fromExplosion);
            mountedLouieHp = Mathf.Max(0, mountedLouieHealth.life);

            if (mountedLouieHealth.life > 0)
                SyncPlayerBlinkWithLouie();

            if (mountedLouieHealth.life <= 0)
            {
                skipQueueRemountOnce = fromExplosion;
                killDetachedLouieByExplosion = fromExplosion;
                LoseMount();
            }

            return;
        }

        mountedLouieHp -= dmg;

        if (mountedLouieHp <= 0)
        {
            if (fromExplosion)
            {
                skipQueueRemountOnce = true;
                killDetachedLouieByExplosion = true;
            }

            LoseMount();
        }
    }

    public void LoseMount()
    {
        if (currentLouie == null)
            return;

        bool destroyByExplosion = killDetachedLouieByExplosion;
        killDetachedLouieByExplosion = false;

        bool allowQueue = !skipQueueRemountOnce;
        skipQueueRemountOnce = false;

        bool hasQueuedEgg = false;
        GameObject queuedPrefab = null;
        MountedType queuedMountedType = MountedType.None;
        AudioClip queuedSfx = null;
        float queuedVol = 1f;

        if (allowQueue)
            hasQueuedEgg = TryPopQueuedEgg(out queuedPrefab, out queuedMountedType, out queuedSfx, out queuedVol);

        var rider = GetComponent<PlayerRidingController>();

        if (rider != null && movement != null)
        {
            Vector2 facing = movement.Direction != Vector2.zero
                ? movement.Direction
                : movement.FacingDirection;

            DetachCurrentLouieBeforeRiding();

            if (hasQueuedEgg)
            {
                if (rider.TryPlayMount(
                    facing,
                    onComplete: () => FinalizeMount(queuedMountedType, facing),
                    onStart: () =>
                    {
                        MarkRidingUninterruptible(rider.ridingSeconds, blink: false);
                        DetachAndKillCurrentLouieOnly(destroyByExplosion);
                        SetNextMountSfx(queuedSfx, queuedVol);
                        SpawnLouieForMount(queuedPrefab, queuedMountedType, true, facing);
                    }))
                    return;

                DetachAndKillCurrentLouieOnly(destroyByExplosion);
                SetNextMountSfx(queuedSfx, queuedVol);
                TryMount(queuedPrefab, queuedMountedType, facing);
                return;
            }

            if (rider.TryPlayDismount(
                facing,
                onComplete: () => FinishLoseMountAfterRidingWithoutLouie(facing),
                onStart: () =>
                {
                    MarkRidingUninterruptible(rider.ridingSeconds, blink: false);
                    DetachAndKillCurrentLouieOnly(destroyByExplosion);
                }))
                return;

            DetachAndKillCurrentLouieOnly(destroyByExplosion);
            FinishLoseMountAfterRidingWithoutLouie(facing);
            return;
        }

        DetachAndKillCurrentLouieOnly(destroyByExplosion);
        FinishLoseMountAfterRidingWithoutLouie(Vector2.zero);
    }

    void OnPlayerDied(MovementController _) => UnmountLouie();

    void UnmountLouie()
    {
        var rider = GetComponent<PlayerRidingController>();
        if (rider != null && movement != null && rider.TryPlayDismount(
            movement.FacingDirection,
            onComplete: UnmountLouie_AfterRiding,
            onStart: () => MarkRidingUninterruptible(rider.ridingSeconds, blink: true)))
            return;

        UnmountLouie_AfterRiding();
    }

    void UnmountLouie_AfterRiding()
    {
        ClearDashInvulnerabilityNow();

        if (currentLouie != null)
            Destroy(currentLouie);

        currentLouie = null;
        ResetMountedStateAndAbilities();
    }

    void DetachAndKillCurrentLouieOnly(bool byExplosion = false)
    {
        if (currentLouie == null)
            return;

        var louie = currentLouie;
        var dyingType = mountedType;
        ++MountDeathRevision;
        currentLouie = null;

        Vector3 snappedWorldPos = GetPlayerTileCenter();
        Quaternion worldRot = Quaternion.identity;

        transform.position = snappedWorldPos;

        ClearDashInvulnerabilityNow();
        ResetMountedStateAndAbilities();

        if (movement.TryGetComponent<CharacterHealth>(out var health))
            health.StartTemporaryInvulnerability(playerInvulnerabilityAfterLoseLouieSeconds);

        DetachLouieToWorld(louie, snappedWorldPos, worldRot, disableRidingVisual: false);

        KillDetachedLouieGuaranteed(louie, byExplosion);
        Assets.Scripts.Netcode.NetworkWorldMount.SpawnDeathPresentation(louie, dyingType);
        // Co-op uses its existing scene renderer transport instead of a proxy.
        if (louie.TryGetComponent<MovementController>(out var dyingMovement))
            Assets.Scripts.Netcode.BombermanNetworkManager.CoopTrackAnimation(
                byExplosion && dyingMovement.spriteRendererDeathByExplosion != null
                    ? dyingMovement.spriteRendererDeathByExplosion : dyingMovement.spriteRendererDeath);
    }

    #endregion

    #region World Detach / Mount Existing

    public bool TryDetachMountedLouieToWorldStationary(out GameObject detachedLouie, out MountedType detachedType)
    {
        detachedLouie = null;
        detachedType = MountedType.None;

        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || currentLouie == null || movement == null)
            return false;

        var louie = currentLouie;
        var typeBeforeReset = mountedType;

        currentLouie = null;

        Vector3 snappedWorldPos = GetPlayerTileCenter();
        Quaternion worldRot = Quaternion.identity;

        ClearDashInvulnerabilityNow();
        ResetMountedStateAndAbilities();

        louie.transform.SetParent(null, true);
        louie.transform.SetPositionAndRotation(snappedWorldPos, worldRot);

        DisableLouieRidingVisualForWorld(louie);
        RestoreDetachedLouieWorldVisual(louie, movement.FacingDirection);

        if (louie.TryGetComponent<MountMovementController>(out var lm))
            lm.enabled = false;

        if (louie.TryGetComponent<Rigidbody2D>(out var rb))
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = true;
        }

        if (louie.TryGetComponent<Collider2D>(out var col))
            col.enabled = true;

        if (louie.TryGetComponent<BombController>(out var bc))
            bc.enabled = false;

        if (louie.TryGetComponent<MovementController>(out var mc) && mc != null)
            mc.SetExplosionInvulnerable(false);

        transform.position = snappedWorldPos;

        detachedPresentation = detachedLouie = louie;
        detachedPresentationType = detachedType = typeBeforeReset;
        return true;
    }

    public bool TryMountExistingLouieFromWorldWithArc(
        GameObject louieWorldInstance,
        MountedType louieType,
        MountEggQueue worldQueueToAdopt,
        Vector3 startWorldPos,
        Vector3 targetWorldPos)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || louieWorldInstance == null || movement == null || currentLouie != null)
            return false;

        PrepareWorldRemountSfxIfNone(louieType);

        var rider = GetComponent<PlayerRidingController>();

        void AdoptWorldQueueIfAny()
        {
            if (worldQueueToAdopt == null)
                return;

            if (!TryGetComponent<MountEggQueue>(out var playerQueue) || playerQueue == null)
                playerQueue = gameObject.AddComponent<MountEggQueue>();

            playerQueue.AbsorbAllEggsFromWorldQueue(worldQueueToAdopt, movement);
            Destroy(worldQueueToAdopt);
        }

        Vector2 facing = ResolveFacingForMount(movement.FacingDirection);

        Vector3 exactTargetWorldPos = targetWorldPos;
        exactTargetWorldPos.z = 0f;

        PrepareWorldLouieForStationaryMount(louieWorldInstance, louieType, exactTargetWorldPos, facing);

        pendingWorldMountLouie = louieWorldInstance;
        pendingWorldMountType = louieType;
        pendingWorldMountQueue = worldQueueToAdopt;

        if (rider != null && rider.TryPlayMountArc(
            facing,
            startWorldPos,
            exactTargetWorldPos,
            onComplete: () =>
            {
                Vector3 finalPlayerPos = exactTargetWorldPos;
                finalPlayerPos.z = transform.position.z;
                transform.position = finalPlayerPos;

                bool alive = IsMountAlive(louieWorldInstance);
                if (alive)
                {
                    AttachExistingLouieForMountAtLanding(louieWorldInstance, louieType, facing);
                    FinalizeMount(louieType, facing);
                }
                AdoptWorldQueueIfAny();

                pendingWorldMountLouie = null;
                pendingWorldMountType = MountedType.None;
                pendingWorldMountQueue = null;

                if (alive) return;
                // The mount died during the jump: land on foot instead of riding nothing.
                mountedType = MountedType.None;
                FinishLoseMountAfterRidingWithoutLouie(facing);
            },
            onStart: () =>
            {
                MarkRidingUninterruptible(rider.ridingSeconds, blink: false);
                PlayMountSfxIfAny();
            }))
            return true;

        PlayMountSfxIfAny();

        Vector3 finalPos = exactTargetWorldPos;
        finalPos.z = transform.position.z;
        transform.position = finalPos;

        AttachExistingLouieForMountAtLanding(louieWorldInstance, louieType, facing);
        FinalizeMount(louieType, facing);
        AdoptWorldQueueIfAny();

        pendingWorldMountLouie = null;
        pendingWorldMountType = MountedType.None;
        pendingWorldMountQueue = null;

        return true;
    }


    static bool IsMountAlive(GameObject louie) => louie != null && louie.activeSelf && !IsDead(louie);

    static bool IsDead(GameObject louie) =>
        louie.TryGetComponent<MovementController>(out var mover) && mover.isDead ||
        louie.TryGetComponent<CharacterHealth>(out var health) && health.life <= 0;

    void PrepareWorldLouieForStationaryMount(
            GameObject louieWorldInstance,
            MountedType type,
            Vector3 worldPos,
            Vector2 facingDirection)
    {
        if (louieWorldInstance == null)
            return;

        mountedType = type;

        Vector3 pos = worldPos;
        pos.z = 0f;

        louieWorldInstance.transform.SetParent(null, true);
        louieWorldInstance.transform.position = pos;

        // Destroy only happens at the end of the frame. Until then nothing may hit it as a loose mount.
        var pickup = louieWorldInstance.GetComponent<MountWorldPickup>();
        if (pickup != null)
        {
            pickup.enabled = false;
            Destroy(pickup);
        }

        DisableLouieRidingVisualForWorld(louieWorldInstance);
        RestoreDetachedLouieWorldVisual(louieWorldInstance, facingDirection);

        if (louieWorldInstance.TryGetComponent<MountMovementController>(out var lm) && lm != null)
            lm.enabled = false;

        if (louieWorldInstance.TryGetComponent<Rigidbody2D>(out var rb) && rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = true;
        }

        if (louieWorldInstance.TryGetComponent<Collider2D>(out var col) && col != null)
            col.enabled = true;

        if (louieWorldInstance.TryGetComponent<BombController>(out var bc) && bc != null)
            bc.enabled = false;

        if (louieWorldInstance.TryGetComponent<MovementController>(out var mc) && mc != null)
        {
            mc.SetExplosionInvulnerable(false);
            mc.ForceIdleFacing(ResolveFacingForMount(facingDirection), "PrepareWorldLouieForStationaryMount");
            mc.EnableExclusiveFromState();
        }
    }

    void AttachExistingLouieForMountAtLanding(GameObject louieWorldInstance, MountedType type, Vector2 facingDirection)
    {
        if (louieWorldInstance == null || currentLouie != null)
            return;

        mountedType = type;
        currentLouie = louieWorldInstance;

        var pickup = currentLouie.GetComponent<MountWorldPickup>();
        if (pickup != null)
            Destroy(pickup);

        currentLouie.transform.SetParent(transform, true);
        SetupLouieAsChildMounted(currentLouie);

        RestoreLouieVisualAfterWorldDetach(currentLouie);
        EnableAndBindLouieRidingVisual(currentLouie);

        CacheMountedLouieHealth(currentLouie);
        DisableLouieComponentsForMount(currentLouie);

        ApplyMountFacing(facingDirection);
        SetMountedLouieVisible(true);

        pendingWorldMountLouie = null;
        pendingWorldMountType = MountedType.None;
        pendingWorldMountQueue = null;
    }

    void RestoreDetachedLouieWorldVisual(GameObject louie, Vector2 facingDirection)
    {
        if (louie == null)
            return;

        if (louie.TryGetComponent<MovementController>(out var mc) && mc != null)
        {
            mc.ForceIdleFacing(ResolveFacingForMount(facingDirection), "RestoreDetachedLouieWorldVisual");
            mc.EnableExclusiveFromState();
        }

        var visual = louie.GetComponentInChildren<MountVisualController>(true);
        if (visual != null)
        {
            var selfMovement = louie.GetComponentInChildren<MovementController>(true);
            if (selfMovement != null)
            {
                visual.localOffset = (Vector2)visual.transform.localPosition;
                visual.Bind(selfMovement);
                visual.enabled = true;
                visual.SetInactivityEmote(false);
            }
        }
    }

    void RestoreLouieVisualAfterWorldDetach(GameObject louie)
    {
        if (louie == null)
            return;

        var visual = louie.GetComponentInChildren<MountVisualController>(true);
        if (visual != null)
            visual.enabled = false;
    }

    void DetachCurrentLouieBeforeRiding()
    {
        if (currentLouie == null)
            return;

        Vector3 snappedWorldPos = GetPlayerTileCenter();
        Quaternion worldRot = Quaternion.identity;

        transform.position = snappedWorldPos;

        DetachLouieToWorld(currentLouie, snappedWorldPos, worldRot, disableRidingVisual: true);
    }

    void DetachLouieToWorld(GameObject louie, Vector3 worldPos, Quaternion worldRot, bool disableRidingVisual)
    {
        if (louie == null)
            return;

        louie.transform.SetParent(null, true);
        louie.transform.SetPositionAndRotation(worldPos, worldRot);

        if (disableRidingVisual)
            DisableLouieRidingVisualForWorld(louie);
        else
        {
            var rv = GetLouieRidingVisual(louie);
            if (rv != null)
                Destroy(rv);
        }
    }

    #endregion

    #region Riding / Damage While Mounting

    float GetRidingTransitionInvulnerabilitySeconds(float seconds)
        => Mathf.Max(0.01f, seconds) + RidingTransitionInvulnerabilityBufferSeconds;

    void MarkRidingUninterruptible(float seconds, bool blink)
    {
        float s = GetRidingTransitionInvulnerabilitySeconds(seconds);

        ApplyTemporaryInvulnerabilityToPlayer(s, blink);
        ApplyTemporaryInvulnerabilityToTransitionLouie(s, blink);
    }

    void ApplyTemporaryInvulnerabilityToPlayer(float seconds, bool blink)
    {
        if (playerHealth == null)
            return;

        // StartTemporaryInvulnerability replaces the current health routine.
        // Preserve protection that was already active before mounting instead
        // of shortening it to the duration of the riding animation.
        if (playerHealth.IsInvulnerable)
            return;

        playerHealth.StartTemporaryInvulnerability(seconds, withBlink: blink);
    }

    void ApplyTemporaryInvulnerabilityToTransitionLouie(float seconds, bool blink)
    {
        GameObject louie = GetTransitionLouieObject();
        if (louie == null)
            return;

        ApplyTemporaryInvulnerabilityToLouieObject(louie, seconds, blink);
    }

    GameObject GetTransitionLouieObject()
    {
        if (pendingWorldMountLouie != null)
            return pendingWorldMountLouie;

        if (currentLouie != null)
            return currentLouie;

        return null;
    }

    void ApplyTemporaryInvulnerabilityToLouieObject(GameObject louie, float seconds, bool blink)
    {
        if (louie == null)
            return;

        if (louie.TryGetComponent<CharacterHealth>(out var louieHealth) && louieHealth != null)
            louieHealth.StartTemporaryInvulnerability(seconds, withBlink: blink);

        if (louie.TryGetComponent<MovementController>(out var louieMovement) && louieMovement != null)
            louieMovement.SetExplosionInvulnerable(true);

        StartCoroutine(ClearLouieExplosionInvulnerabilityAfter(louie, seconds));
    }

    IEnumerator ClearLouieExplosionInvulnerabilityAfter(GameObject louie, float seconds)
    {
        if (seconds > 0f)
            yield return new WaitForSeconds(seconds);

        if (louie == null)
            yield break;

        if (louie.TryGetComponent<MovementController>(out var louieMovement) && louieMovement != null)
            louieMovement.SetExplosionInvulnerable(false);
    }

    public void ApplyRidingTransitionInvulnerability(float seconds, bool blink, GameObject detachedLouie = null)
    {
        float s = GetRidingTransitionInvulnerabilitySeconds(seconds);

        ApplyTemporaryInvulnerabilityToPlayer(s, blink);

        if (detachedLouie != null)
            ApplyTemporaryInvulnerabilityToLouieObject(detachedLouie, s, blink);
        else
            ApplyTemporaryInvulnerabilityToTransitionLouie(s, blink);
    }

    public bool HandleDamageWhileMounting(int damage)
    {
        var rider = GetComponent<PlayerRidingController>();
        if (rider == null || !rider.IsPlaying)
            return false;

        if (movement != null && movement.isDead)
            return true;

        // Riding transitions are resolved by their completion callback: mounting
        // becomes mounted, and dismounting becomes vulnerable only afterward.
        return true;
    }

    void RestorePendingWorldMountAsPickup()
    {
        if (pendingWorldMountLouie == null)
            return;

        Vector2 facing =
            movement != null
                ? ResolveFacingForMount(movement.FacingDirection)
                : Vector2.down;

        var louie = pendingWorldMountLouie;
        var type = pendingWorldMountType;

        louie.transform.SetParent(null, true);

        if (!louie.TryGetComponent<MountWorldPickup>(out var pickup) || pickup == null)
            pickup = louie.AddComponent<MountWorldPickup>();

        pickup.Init(type);

        DisableLouieRidingVisualForWorld(louie);
        RestoreDetachedLouieWorldVisual(louie, facing);

        if (louie.TryGetComponent<MountMovementController>(out var lm) && lm != null)
            lm.enabled = false;

        if (louie.TryGetComponent<Rigidbody2D>(out var rb) && rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = true;
        }

        if (louie.TryGetComponent<Collider2D>(out var col) && col != null)
            col.enabled = true;

        if (louie.TryGetComponent<BombController>(out var bc) && bc != null)
            bc.enabled = false;

        if (louie.TryGetComponent<MovementController>(out var mc) && mc != null)
        {
            mc.SetExplosionInvulnerable(false);
            mc.ForceIdleFacing(facing, "RestorePendingWorldMountAsPickup");
            mc.EnableExclusiveFromState();
        }

        StartDetachedLouieInactivityLoopFromInterruptedMount(louie, movement);

        pendingWorldMountLouie = null;
        pendingWorldMountType = MountedType.None;
        pendingWorldMountQueue = null;
    }

    void StartDetachedLouieInactivityLoopFromInterruptedMount(
        GameObject detachedLouie,
        MovementController playerMovement)
    {
        if (detachedLouie == null)
            return;

        if (detachedLouie.TryGetComponent<MovementController>(out var mc) && mc != null && mc.isDead)
            return;

        var visual = detachedLouie.GetComponentInChildren<MountVisualController>(true);
        if (visual == null)
            return;

        visual.localOffset = (Vector2)visual.transform.localPosition;

        var selfMovement = detachedLouie.GetComponentInChildren<MovementController>(true);
        if (selfMovement == null || selfMovement.isDead)
            return;

        visual.Bind(selfMovement);
        visual.enabled = true;

        float chanceAlt = 0f;
        bool refreshFrameOnEnter = true;

        if (playerMovement != null &&
            playerMovement.TryGetComponent<InactivityAnimation>(out var inactivity) &&
            inactivity != null)
        {
            chanceAlt = inactivity.ChanceAltAnimation;
            refreshFrameOnEnter = inactivity.RefreshFrameOnEnter;
        }

        var loop = detachedLouie.GetComponent<DetachedLouieWorldInactivityLoop>();
        if (loop == null)
            loop = detachedLouie.AddComponent<DetachedLouieWorldInactivityLoop>();

        loop.Init(
            visual,
            selfMovement,
            chanceAlt,
            refreshFrameOnEnter,
            15f);
    }

    #endregion

    #region Invulnerability (Dash)

    void TickDashInvulnerability()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        if (dashInvulRemainingPlayer > 0f)
            dashInvulRemainingPlayer = Mathf.Max(0f, dashInvulRemainingPlayer - dt);

        if (dashInvulRemainingLouie > 0f)
            dashInvulRemainingLouie = Mathf.Max(0f, dashInvulRemainingLouie - dt);
    }

    public void StartOrExtendDashInvulnerability(float seconds)
    {
        float s = Mathf.Max(0.01f, seconds);

        if (playerHealth != null)
        {
            dashInvulRemainingPlayer = Mathf.Max(dashInvulRemainingPlayer, s);
            playerHealth.StartTemporaryInvulnerability(dashInvulRemainingPlayer, withBlink: false);
        }

        if (mountedLouieHealth != null)
        {
            dashInvulRemainingLouie = Mathf.Max(dashInvulRemainingLouie, s);
            mountedLouieHealth.StartTemporaryInvulnerability(dashInvulRemainingLouie, withBlink: false);
        }
    }

    void ClearDashInvulnerabilityNow()
    {
        if (playerHealth != null && dashInvulRemainingPlayer > 0f)
            playerHealth.StopInvulnerability();

        if (mountedLouieHealth != null && dashInvulRemainingLouie > 0f)
            mountedLouieHealth.StopInvulnerability();

        dashInvulRemainingPlayer = 0f;
        dashInvulRemainingLouie = 0f;
    }

    #endregion

    #region Blink Sync

    void SyncPlayerBlinkWithLouie()
    {
        if (!blinkPlayerTogetherWithLouie || playerHealth == null || mountedLouieHealth == null)
            return;

        float seconds = mountedLouieHealth.HitSeconds;
        if (seconds <= 0f)
            return;

        playerHealth.hitBlinkInterval = mountedLouieHealth.hitBlinkInterval;
        playerHealth.tempSlowdownStartNormalized = mountedLouieHealth.tempSlowdownStartNormalized;
        playerHealth.tempEndBlinkMultiplier = mountedLouieHealth.tempEndBlinkMultiplier;

        playerHealth.StartTemporaryInvulnerability(seconds);

        if (restorePlayerBlinkRoutine != null)
            StopCoroutine(restorePlayerBlinkRoutine);

        restorePlayerBlinkRoutine = StartCoroutine(RestorePlayerBlinkDefaultsAfter(seconds));
    }

    IEnumerator RestorePlayerBlinkDefaultsAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);

        if (playerHealth != null)
        {
            playerHealth.hitBlinkInterval = playerOriginalBlinkInterval;
            playerHealth.tempSlowdownStartNormalized = playerOriginalTempSlowdownStartNormalized;
            playerHealth.tempEndBlinkMultiplier = playerOriginalTempEndBlinkMultiplier;
        }

        restorePlayerBlinkRoutine = null;
    }

    #endregion

    #region Abilities

    public void SetLouieAbilitiesLocked(bool locked)
    {
        SetLouieAbilitiesLocked(locked, affectVisuals: true);
    }

    public void SetLouieAbilitiesLocked(bool locked, bool affectVisuals)
    {
        louieAbilitiesLocked = locked;

        if (!affectVisuals)
        {
            ApplyLouieAbilitiesLockState_NoVisuals();
            return;
        }

        ApplyLouieAbilitiesLockState();
    }

    void ApplyLouieAbilitiesLockState_NoVisuals()
    {
        if (abilitySystem == null)
            return;

        abilitySystem.RebuildCache();
        EnsurePunchAbilityCached();

        if (louieAbilitiesLocked)
        {
            if (louieAbilitiesLockApplied)
                return;

            louieAbilitiesLockApplied = true;

            if (punchAbility != null)
            {
                punchAbility.SetLockedByLouie(true, resetVisuals: false);
            }

            return;
        }

        if (!louieAbilitiesLockApplied)
            return;

        louieAbilitiesLockApplied = false;

        if (punchAbility != null)
            punchAbility.SetLockedByLouie(false, resetVisuals: false);
    }

    void ApplyLouieAbilitiesLockState()
    {
        if (abilitySystem == null)
            return;

        abilitySystem.RebuildCache();
        EnsurePunchAbilityCached();

        if (louieAbilitiesLocked)
        {
            if (louieAbilitiesLockApplied)
                return;

            louieAbilitiesLockApplied = true;

            if (punchAbility != null)
            {
                punchAbility.SetLockedByLouie(true);
                punchAbility.SetExternalAnimator(null);
            }

            ResetLouieAbilitiesExternalState();
            return;
        }

        if (!louieAbilitiesLockApplied)
            return;

        louieAbilitiesLockApplied = false;

        if (punchAbility != null)
            punchAbility.SetLockedByLouie(false);

        ApplyRulesForCurrentMount();
    }

    void ApplyRulesForCurrentMount()
    {
        if (abilitySystem == null)
            return;

        abilitySystem.RebuildCache();
        EnsurePunchAbilityCached();

        if (currentLouie == null || mountedType == MountedType.None)
        {
            if (punchAbility != null)
            {
                punchAbility.SetExternalAnimator(null);
                punchAbility.SetLockedByLouie(louieAbilitiesLocked);
            }

            RestorePunchAfterUnmount();
            return;
        }

        ResetLouieAbilitiesExternalState();

        currentAbilityCfg = currentLouie.GetComponentInChildren<MountAbilitySfxConfig>(true);

        if (mountedType == MountedType.Blue)
        {
            abilitySystem.Enable(BombPunchAbility.AbilityId);

            var external = currentLouie.GetComponentInChildren<IBombPunchExternalAnimator>(true);

            EnsurePunchAbilityCached();
            if (punchAbility != null)
            {
                punchAbility.SetExternalAnimator(external);
                punchAbility.SetLockedByLouie(louieAbilitiesLocked);
            }

            return;
        }

        if (punchAbility != null)
        {
            punchAbility.SetExternalAnimator(null);

            if (punchOwned)
            {
                abilitySystem.Enable(BombPunchAbility.AbilityId);
                punchAbility.SetLockedByLouie(true);
            }
            else
            {
                abilitySystem.Disable(BombPunchAbility.AbilityId);
                punchAbility.SetLockedByLouie(false);
            }
        }
        else
        {
            if (punchOwned) abilitySystem.Enable(BombPunchAbility.AbilityId);
            else abilitySystem.Disable(BombPunchAbility.AbilityId);
        }

        if (applyMountedAbility.TryGetValue(mountedType, out var applier) && applier != null)
            applier();

        if (mountedType == MountedType.Mole)
        {
            abilitySystem.Enable(MoleMountDrillAbility.AbilityId);
            var drill = abilitySystem.Get<MoleMountDrillAbility>(MoleMountDrillAbility.AbilityId);
            if (drill != null)
            {
                var anim = currentLouie.GetComponentInChildren<IMoleMountDrillExternalAnimator>(true);
                drill.SetExternalAnimator(anim);

                var tm = ResolveGroundTilemapNear(transform.position);
                if (tm != null)
                    drill.SetGroundTilemap(tm);

                if (currentAbilityCfg != null)
                    drill.SetDrillSfx(currentAbilityCfg.abilitySfx, currentAbilityCfg.abilityVolume);
                else
                    drill.SetDrillSfx(null, 1f);
            }
        }

        if (mountedType == MountedType.Tank)
        {
            abilitySystem.Enable(TankMountShootAbility.AbilityId);

            var shoot = abilitySystem.Get<TankMountShootAbility>(TankMountShootAbility.AbilityId);
            if (shoot != null)
            {
                var anim = currentLouie.GetComponentInChildren<ITankMountShootExternalAnimator>(true);
                shoot.SetExternalAnimator(anim);

                if (currentAbilityCfg != null)
                    shoot.SetShotSfx(currentAbilityCfg.abilitySfx, currentAbilityCfg.abilityVolume);
                else
                    shoot.SetShotSfx(null, 1f);
            }
        }

        currentAbilityCfg = null;
    }

    static Tilemap ResolveGroundTilemapNear(Vector3 worldPos)
    {
        var tilemaps = FindObjectsByType<Tilemap>(FindObjectsInactive.Exclude);
        if (tilemaps == null || tilemaps.Length == 0)
            return null;

        for (int i = 0; i < tilemaps.Length; i++)
        {
            var tm = tilemaps[i];
            if (tm == null)
                continue;

            var cell = tm.WorldToCell(worldPos);
            if (tm.GetTile(cell) != null)
                return tm;
        }

        return null;
    }

    void ResetLouieAbilitiesExternalState()
    {
        if (abilitySystem == null)
            return;

        abilitySystem.Disable(PurpleLouieBombLineAbility.AbilityId);
        abilitySystem.Disable(GreenLouieDashAbility.AbilityId);
        abilitySystem.Disable(YellowLouieKickAbility.AbilityId);
        abilitySystem.Disable(PinkLouieJumpAbility.AbilityId);
        abilitySystem.Disable(RedLouiePunchStunAbility.AbilityId);
        abilitySystem.Disable(BlackLouieDashPushAbility.AbilityId);
        abilitySystem.Disable(MoleMountDrillAbility.AbilityId);
        abilitySystem.Disable(TankMountShootAbility.AbilityId);

        var kick = abilitySystem.Get<YellowLouieKickAbility>(YellowLouieKickAbility.AbilityId);
        if (kick != null) { kick.SetExternalAnimator(null); kick.SetKickSfx(null, 1f); }

        var dash = abilitySystem.Get<GreenLouieDashAbility>(GreenLouieDashAbility.AbilityId);
        if (dash != null) { dash.SetExternalAnimator(null); dash.SetDashSfx(null, 1f); }

        var jump = abilitySystem.Get<PinkLouieJumpAbility>(PinkLouieJumpAbility.AbilityId);
        if (jump != null) { jump.SetExternalAnimator(null); jump.SetJumpSfx(null, 1f); }

        var stun = abilitySystem.Get<RedLouiePunchStunAbility>(RedLouiePunchStunAbility.AbilityId);
        if (stun != null) { stun.SetExternalAnimator(null); stun.SetPunchSfx(null, 1f); }

        var blackDash = abilitySystem.Get<BlackLouieDashPushAbility>(BlackLouieDashPushAbility.AbilityId);
        if (blackDash != null) { blackDash.SetExternalAnimator(null); blackDash.SetDashSfx(null, 1f); }

        var purple = abilitySystem.Get<PurpleLouieBombLineAbility>(PurpleLouieBombLineAbility.AbilityId);
        if (purple != null) purple.SetExternalAnimator(null);
    }

    void EnforceNoPunchWhileMountedNonBlue()
    {
        if (abilitySystem == null)
            return;

        EnsurePunchAbilityCached();

        if (punchOwned)
        {
            if (!abilitySystem.IsEnabled(BombPunchAbility.AbilityId))
                abilitySystem.Enable(BombPunchAbility.AbilityId);

            if (punchAbility != null)
            {
                punchAbility.SetExternalAnimator(null);
                punchAbility.SetLockedByLouie(true);
            }
        }
        else
        {
            if (abilitySystem.IsEnabled(BombPunchAbility.AbilityId))
                abilitySystem.Disable(BombPunchAbility.AbilityId);
        }
    }

    void RestorePunchAfterUnmount()
    {
        if (abilitySystem == null)
            return;

        abilitySystem.RebuildCache();
        EnsurePunchAbilityCached();

        if (punchAbility != null)
        {
            punchAbility.SetExternalAnimator(null);
            punchAbility.SetLockedByLouie(false);
        }

        if (punchOwned) abilitySystem.Enable(BombPunchAbility.AbilityId);
        else abilitySystem.Disable(BombPunchAbility.AbilityId);
    }

    void EnsurePunchAbilityCached()
    {
        if (abilitySystem == null)
            return;

        if (punchAbility == null)
            punchAbility = abilitySystem.Get<BombPunchAbility>(BombPunchAbility.AbilityId);
    }

    void ApplyGreen()
    {
        abilitySystem.Enable(GreenLouieDashAbility.AbilityId);
        var dash = abilitySystem.Get<GreenLouieDashAbility>(GreenLouieDashAbility.AbilityId);
        if (dash == null) return;

        var anim = currentLouie.GetComponentInChildren<IGreenLouieDashExternalAnimator>(true);
        dash.SetExternalAnimator(anim);

        if (currentAbilityCfg != null) dash.SetDashSfx(currentAbilityCfg.abilitySfx, currentAbilityCfg.abilityVolume);
        else dash.SetDashSfx(null, 1f);
    }

    void ApplyYellow()
    {
        abilitySystem.Enable(YellowLouieKickAbility.AbilityId);
        var kick = abilitySystem.Get<YellowLouieKickAbility>(YellowLouieKickAbility.AbilityId);
        if (kick == null) return;

        var anim = currentLouie.GetComponentInChildren<IYellowLouieDestructibleKickExternalAnimator>(true);
        kick.SetExternalAnimator(anim);

        if (currentAbilityCfg != null) kick.SetKickSfx(currentAbilityCfg.abilitySfx, currentAbilityCfg.abilityVolume);
        else kick.SetKickSfx(null, 1f);
    }

    void ApplyPink()
    {
        abilitySystem.Enable(PinkLouieJumpAbility.AbilityId);
        var jump = abilitySystem.Get<PinkLouieJumpAbility>(PinkLouieJumpAbility.AbilityId);
        if (jump == null) return;

        var anim = currentLouie.GetComponentInChildren<IPinkLouieJumpExternalAnimator>(true);
        jump.SetExternalAnimator(anim);

        if (currentAbilityCfg != null) jump.SetJumpSfx(currentAbilityCfg.abilitySfx, currentAbilityCfg.abilityVolume);
        else jump.SetJumpSfx(null, 1f);
    }

    void ApplyRed()
    {
        abilitySystem.Enable(RedLouiePunchStunAbility.AbilityId);
        var stun = abilitySystem.Get<RedLouiePunchStunAbility>(RedLouiePunchStunAbility.AbilityId);
        if (stun == null) return;

        var anim = currentLouie.GetComponentInChildren<IRedLouiePunchExternalAnimator>(true);
        stun.SetExternalAnimator(anim);

        if (currentAbilityCfg != null) stun.SetPunchSfx(currentAbilityCfg.abilitySfx, currentAbilityCfg.abilityVolume);
        else stun.SetPunchSfx(null, 1f);
    }

    void ApplyBlack()
    {
        abilitySystem.Enable(BlackLouieDashPushAbility.AbilityId);
        var blackDash = abilitySystem.Get<BlackLouieDashPushAbility>(BlackLouieDashPushAbility.AbilityId);
        if (blackDash == null) return;

        var anim = currentLouie.GetComponentInChildren<IBlackLouieDashExternalAnimator>(true);
        blackDash.SetExternalAnimator(anim);

        if (currentAbilityCfg != null) blackDash.SetDashSfx(currentAbilityCfg.abilitySfx, currentAbilityCfg.abilityVolume);
        else blackDash.SetDashSfx(null, 1f);
    }

    void ApplyPurple()
    {
        abilitySystem.Enable(PurpleLouieBombLineAbility.AbilityId);
        var purple = abilitySystem.Get<PurpleLouieBombLineAbility>(PurpleLouieBombLineAbility.AbilityId);
        if (purple == null) return;

        var anim = currentLouie.GetComponentInChildren<IPurpleLouieBombLineExternalAnimator>(true);
        purple.SetExternalAnimator(anim);
    }

    #endregion

    #region Reset State

    void ResetMountedStateAndAbilities()
    {
        mountedLouieHp = 0;
        mountedLouieHealth = null;

        movement.SetMountedSpritesLocalYOverride(false, 0f);
        movement.SetMountedOnLouie(false);
        movement.SetUseHeadOnlyWhenMounted(false);

        mountedType = MountedType.None;

        ResetLouieAbilitiesExternalState();
        RestorePunchAfterUnmount();
    }

    #endregion

    #region Queue Mount

    bool TryPopQueuedEgg(out GameObject prefab, out MountedType type, out AudioClip sfx, out float vol)
    {
        prefab = null;
        type = MountedType.None;
        sfx = null;
        vol = 1f;

        if (!TryGetComponent<MountEggQueue>(out var q) || q == null || q.Count <= 0)
            return false;

        if (!q.TryDequeue(out var queuedEggType, out sfx, out vol))
            return false;

        type = EggToMountedType(queuedEggType);
        prefab = GetPrefab(type);

        return type != MountedType.None && prefab != null;
    }

    bool TryMountFromQueuedEgg()
    {
        if (currentLouie != null)
            return false;

        if (!TryGetComponent<MountEggQueue>(out var q) || q == null)
            return false;

        if (!q.TryDequeue(out var eggType, out var sfx, out var vol))
            return false;

        SetNextMountSfx(sfx, vol);

        var type = EggToMountedType(eggType);
        if (type == MountedType.None)
            return false;

        var prefab = GetPrefab(type);
        if (prefab == null)
            return false;

        TryMount(prefab, type, movement != null ? movement.FacingDirection : Vector2.down);
        return true;
    }

    void RequestAutoRemountFromQueue()
    {
        autoRemountRequested = true;

        if (autoRemountRoutine != null)
            return;

        autoRemountRoutine = StartCoroutine(AutoRemountFromQueueRoutine());
    }

    IEnumerator AutoRemountFromQueueRoutine()
    {
        yield return null;

        int safetyFrames = 240;
        while (safetyFrames-- > 0)
        {
            autoRemountRequested = false;

            if (!gameObject.activeInHierarchy)
                break;

            if (currentLouie != null)
                break;

            var rider = GetComponent<PlayerRidingController>();
            if (rider != null && rider.IsPlaying)
            {
                yield return null;
                continue;
            }

            if (!TryGetComponent<MountEggQueue>(out var q) || q == null || q.Count <= 0)
                break;

            bool mounted = TryMountFromQueuedEgg();
            if (mounted)
                break;

            yield return null;

            if (autoRemountRequested)
                continue;
        }

        autoRemountRoutine = null;
        autoRemountRequested = false;
    }

    #endregion

    #region SFX

    AudioClip LoadWorldMountSfx(MountedType type)
    {
        if (type == MountedType.None)
            return null;

        if (_worldMountSfxCache.TryGetValue(type, out var cached))
            return cached;

        string name = type switch
        {
            MountedType.Blue => blueLouieMountSfxName,
            MountedType.Black => blackLouieMountSfxName,
            MountedType.Purple => purpleLouieMountSfxName,
            MountedType.Green => greenLouieMountSfxName,
            MountedType.Yellow => yellowLouieMountSfxName,
            MountedType.Pink => pinkLouieMountSfxName,
            MountedType.Red => redLouieMountSfxName,
            _ => null
        };

        if (string.IsNullOrWhiteSpace(name))
        {
            _worldMountSfxCache[type] = null;
            return null;
        }

        var clip = Resources.Load<AudioClip>($"Sounds/{name}");
        _worldMountSfxCache[type] = clip;
        return clip;
    }

    void PrepareWorldRemountSfxIfNone(MountedType type)
    {
        if (pendingMountSfx != null)
            return;

        var clip = LoadWorldMountSfx(type);
        if (clip == null)
            return;

        SetNextMountSfx(clip, mountLouieVolume);
    }

    public void SetNextMountSfx(AudioClip clip, float volume)
    {
        pendingMountSfx = clip;
        pendingMountVolume = Mathf.Clamp01(volume);
    }

    void PlayMountSfxIfAny()
    {
        var clip = pendingMountSfx != null ? pendingMountSfx : mountLouieSfx;
        var vol = pendingMountSfx != null ? pendingMountVolume : mountLouieVolume;

        pendingMountSfx = null;
        pendingMountVolume = 1f;

        var audio = FindAudioSource();
        if (audio != null && clip != null)
            GameAudioSettings.PlaySfx(audio, clip, Mathf.Clamp01(vol));
    }

    AudioSource FindAudioSource()
    {
        var a = GetComponent<AudioSource>();
        if (a != null) return a;

        a = GetComponentInChildren<AudioSource>(true);
        if (a != null) return a;

        return GetComponentInParent<AudioSource>(true);
    }

    #endregion

    #region Visibility

    public void SetMountedLouieVisible(bool visible)
    {
        if (currentLouie == null)
            return;

        currentLouie.SetActive(visible);
    }

    public void SetPlayerAndLouieVisible(bool visible)
    {
        if (movement != null)
            movement.SetAllSpritesVisible(visible);

        SetMountedLouieVisible(visible);
    }

    #endregion

    #region Visual Binding (LouieRidingVisual)

    static MountVisualController GetLouieRidingVisual(GameObject louie)
    {
        if (louie == null)
            return null;

        if (louie.TryGetComponent<MountVisualController>(out var visual) && visual != null)
            return visual;

        return louie.GetComponentInChildren<MountVisualController>(true);
    }

    void DisableLouieRidingVisualForWorld(GameObject louie)
    {
        var visual = GetLouieRidingVisual(louie);
        if (visual != null)
            visual.enabled = false;
    }

    void EnableAndBindLouieRidingVisual(GameObject louie)
    {
        if (louie == null || movement == null)
            return;

        var visual = GetLouieRidingVisual(louie);
        if (visual == null)
            return;

        visual.localOffset = localOffset;
        visual.Bind(movement);
        visual.enabled = true;
    }

    #endregion

    #region Kill Detached (Guaranteed Death)

    void PrepareDetachedLouieForGuaranteedDeath(GameObject louie, bool byExplosion)
    {
        if (louie == null)
            return;

        if (!louie.TryGetComponent<MovementController>(out var mc) || mc == null)
            return;

        var riderVisual = louie.GetComponentInChildren<MountVisualController>(true);
        if (riderVisual != null)
            Destroy(riderVisual);

        AnimatedSpriteRenderer rendererToUse =
            byExplosion && mc.spriteRendererDeathByExplosion != null
                ? mc.spriteRendererDeathByExplosion
                : mc.spriteRendererDeath;

        var allAnimated = louie.GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        for (int i = 0; i < allAnimated.Length; i++)
        {
            var a = allAnimated[i];
            if (a == null)
                continue;

            bool keep = rendererToUse != null && a == rendererToUse;
            a.enabled = keep;

            if (a.TryGetComponent<SpriteRenderer>(out var sr) && sr != null)
                sr.enabled = keep;

            var childSrs = a.GetComponentsInChildren<SpriteRenderer>(true);
            for (int s = 0; s < childSrs.Length; s++)
                if (childSrs[s] != null)
                    childSrs[s].enabled = keep;
        }

        if (rendererToUse != null)
        {
            rendererToUse.enabled = true;

            if (rendererToUse.TryGetComponent<SpriteRenderer>(out var deathSr) && deathSr != null)
                deathSr.enabled = true;

            var deathChildSrs = rendererToUse.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < deathChildSrs.Length; i++)
                if (deathChildSrs[i] != null)
                    deathChildSrs[i].enabled = true;

            rendererToUse.idle = false;
            rendererToUse.loop = false;
            rendererToUse.pingPong = false;
            rendererToUse.CurrentFrame = 0;
            rendererToUse.RefreshFrame();
        }
    }

    void KillDetachedLouieGuaranteed(GameObject louie, bool byExplosion = false)
    {
        if (louie == null)
            return;

        PrepareDetachedLouieForGuaranteedDeath(louie, byExplosion);

        if (louie.TryGetComponent<MountMovementController>(out var lm) && lm != null)
        {
            lm.enabled = true;

            if (byExplosion)
                lm.KillByExplosion();
            else
                lm.Kill();

            var rendererToUse =
                byExplosion && lm.spriteRendererDeathByExplosion != null
                    ? lm.spriteRendererDeathByExplosion
                    : lm.spriteRendererDeath;

            if (rendererToUse != null)
            {
                rendererToUse.enabled = true;
                rendererToUse.idle = false;
                rendererToUse.loop = false;
                rendererToUse.CurrentFrame = 0;
                rendererToUse.RefreshFrame();
            }

            return;
        }

        if (louie.TryGetComponent<MovementController>(out var mc) && mc != null)
        {
            mc.enabled = true;

            if (byExplosion)
                mc.KillByExplosion();
            else
                mc.Kill();

            var rendererToUse =
                byExplosion && mc.spriteRendererDeathByExplosion != null
                    ? mc.spriteRendererDeathByExplosion
                    : mc.spriteRendererDeath;

            if (rendererToUse != null)
            {
                rendererToUse.enabled = true;
                rendererToUse.idle = false;
                rendererToUse.loop = false;
                rendererToUse.CurrentFrame = 0;
                rendererToUse.RefreshFrame();
            }

            return;
        }

        Destroy(louie);
    }

    void FinishLoseMountAfterRidingWithoutLouie(Vector2 facingDirection)
    {
        if (movement != null)
        {
            Vector2 facing = facingDirection != Vector2.zero
                ? facingDirection
                : movement.FacingDirection;

            movement.ForceIdleFacing(facing, "FinishLoseMountAfterRidingWithoutLouie");
            TryResolveDismountBounce(movement, facing);
        }

        if (movement != null && movement.TryGetComponent<CharacterHealth>(out var health))
            health.StartTemporaryInvulnerability(Mathf.Max(health.HitSeconds, playerInvulnerabilityAfterLoseLouieSeconds));

        if (currentLouie == null)
            RequestAutoRemountFromQueue();
    }

    static void TryResolveDismountBounce(MovementController movement, Vector2 facing)
    {
        if (movement == null)
            return;

        if (movement.TryGetComponent<PlayerPushedOutOfInvalidTile>(out var resolver) && resolver != null)
            resolver.NotifyDismounted(facing);
    }

    #endregion

    #region Helpers (Prefab / Egg / PlayerId / Maps)

    void BuildTypeMaps()
    {
        prefabByType.Clear();
        prefabByType[MountedType.Blue] = blueLouiePrefab;
        prefabByType[MountedType.Black] = blackLouiePrefab;
        prefabByType[MountedType.Purple] = purpleLouiePrefab;
        prefabByType[MountedType.Green] = greenLouiePrefab;
        prefabByType[MountedType.Yellow] = yellowLouiePrefab;
        prefabByType[MountedType.Pink] = pinkLouiePrefab;
        prefabByType[MountedType.Red] = redLouiePrefab;
        prefabByType[MountedType.Mole] = molePrefab;
        prefabByType[MountedType.Tank] = tankPrefab;

        mountedByEggType.Clear();
        mountedByEggType[ItemType.BlueLouieEgg] = MountedType.Blue;
        mountedByEggType[ItemType.BlackLouieEgg] = MountedType.Black;
        mountedByEggType[ItemType.PurpleLouieEgg] = MountedType.Purple;
        mountedByEggType[ItemType.GreenLouieEgg] = MountedType.Green;
        mountedByEggType[ItemType.YellowLouieEgg] = MountedType.Yellow;
        mountedByEggType[ItemType.PinkLouieEgg] = MountedType.Pink;
        mountedByEggType[ItemType.RedLouieEgg] = MountedType.Red;
    }

    void BuildAbilityStrategy()
    {
        applyMountedAbility.Clear();
        applyMountedAbility[MountedType.Purple] = ApplyPurple;
        applyMountedAbility[MountedType.Green] = ApplyGreen;
        applyMountedAbility[MountedType.Yellow] = ApplyYellow;
        applyMountedAbility[MountedType.Pink] = ApplyPink;
        applyMountedAbility[MountedType.Red] = ApplyRed;
        applyMountedAbility[MountedType.Black] = ApplyBlack;
    }

    int GetPlayerId()
    {
        if (TryGetComponent<PlayerIdentity>(out var id) && id != null)
            return Mathf.Clamp(id.playerId, 1, 6);

        var parentId = GetComponentInParent<PlayerIdentity>(true);
        if (parentId != null)
            return Mathf.Clamp(parentId.playerId, 1, 6);

        return 1;
    }

    MountedType EggToMountedType(ItemType eggType)
    {
        return mountedByEggType.TryGetValue(eggType, out var t) ? t : MountedType.None;
    }

    GameObject GetPrefab(MountedType type)
    {
        return prefabByType.TryGetValue(type, out var p) ? p : null;
    }

    static void EnsureWorld3WaterSubmersionEffect(GameObject mount, MountedType type)
    {
        if (mount == null || !QuickRooms.Swamp &&
            !string.Equals(
                SceneManager.GetActiveScene().name,
                "Stage_3-1",
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!mount.TryGetComponent(out PlayerWaterSubmersionEffect waterEffect))
            waterEffect = mount.AddComponent<PlayerWaterSubmersionEffect>();

        if (type >= MountedType.Blue && type <= MountedType.Red)
            waterEffect.SetWaterSurfaceYOffset(QuickRooms.Swamp ? QuickRooms.MountKnees : 0.125f);
    }

    #endregion

    #region Louie Visual Utils (World Idle Facing)

    static class LouieVisualUtils
    {
        static Vector2 Cardinalize(Vector2 f)
        {
            if (f == Vector2.zero)
                return Vector2.down;

            if (Mathf.Abs(f.x) >= Mathf.Abs(f.y))
                return f.x >= 0f ? Vector2.right : Vector2.left;

            return f.y >= 0f ? Vector2.up : Vector2.down;
        }

        static bool IsUnderRidingVisual(AnimatedSpriteRenderer a)
        {
            if (a == null) return false;
            return a.GetComponentInParent<MountVisualController>(true) != null;
        }

        static void SetSpriteRenderersEnabled(Component root, bool enabled)
        {
            if (root == null) return;

            if (root.TryGetComponent<SpriteRenderer>(out var sr) && sr != null)
                sr.enabled = enabled;

            var childSrs = root.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < childSrs.Length; i++)
                if (childSrs[i] != null)
                    childSrs[i].enabled = enabled;
        }

        static void ApplyFlipIfNeeded(AnimatedSpriteRenderer anim, Vector2 facing, bool forceFlipX)
        {
            if (anim == null) return;
            if (!anim.TryGetComponent<SpriteRenderer>(out var sr) || sr == null)
                return;

            var face = Cardinalize(facing);

            if (forceFlipX)
            {
                sr.flipX = (face == Vector2.right);
                return;
            }

            if (!anim.allowFlipX)
            {
                sr.flipX = false;
                return;
            }

            if (face == Vector2.right) sr.flipX = true;
            else if (face == Vector2.left) sr.flipX = false;
            else sr.flipX = false;
        }

        static AnimatedSpriteRenderer PickDirectionalFromController(MovementController mc, Vector2 facing, out bool forceFlipX)
        {
            forceFlipX = false;
            if (mc == null) return null;

            var face = Cardinalize(facing);

            if (face == Vector2.up) return mc.spriteRendererUp;
            if (face == Vector2.down) return mc.spriteRendererDown;

            if (face == Vector2.left)
            {
                if (mc.spriteRendererLeft != null) return mc.spriteRendererLeft;

                if (mc.spriteRendererRight != null)
                {
                    forceFlipX = true;
                    return mc.spriteRendererRight;
                }
                return null;
            }

            if (mc.spriteRendererRight != null) return mc.spriteRendererRight;

            if (mc.spriteRendererLeft != null)
            {
                forceFlipX = true;
                return mc.spriteRendererLeft;
            }

            return null;
        }

        public static void ForceDetachedLouieIdleFacing(GameObject louie, Vector2 facing)
        {
            if (louie == null)
                return;

            facing = Cardinalize(facing);

            var anims = louie.GetComponentsInChildren<AnimatedSpriteRenderer>(true);
            if (anims == null || anims.Length == 0)
                return;

            for (int i = 0; i < anims.Length; i++)
            {
                var a = anims[i];
                if (a == null || IsUnderRidingVisual(a))
                    continue;

                a.enabled = false;
                SetSpriteRenderersEnabled(a, false);
            }

            MovementController mc = louie.GetComponentInChildren<MountMovementController>(true);
            if (mc == null)
                mc = louie.GetComponentInChildren<MovementController>(true);

            AnimatedSpriteRenderer chosen = PickDirectionalFromController(mc, facing, out bool forceFlipX);

            if (chosen == null)
            {
                for (int i = 0; i < anims.Length; i++)
                {
                    if (anims[i] != null && !IsUnderRidingVisual(anims[i]))
                    {
                        chosen = anims[i];
                        forceFlipX = false;
                        break;
                    }
                }
            }

            if (chosen == null)
                return;

            if (!chosen.gameObject.activeSelf)
                chosen.gameObject.SetActive(true);

            chosen.enabled = true;
            SetSpriteRenderersEnabled(chosen, true);

            chosen.idle = true;
            chosen.loop = false;
            chosen.pingPong = false;
            chosen.CurrentFrame = 0;

            ApplyFlipIfNeeded(chosen, facing, forceFlipX);
            chosen.RefreshFrame();
        }

        public static void RestoreLouieVisualAfterWorldDetach(GameObject louie)
        {
            if (louie == null)
                return;

            var anims = louie.GetComponentsInChildren<AnimatedSpriteRenderer>(true);
            if (anims == null || anims.Length == 0)
                return;

            for (int i = 0; i < anims.Length; i++)
            {
                var a = anims[i];
                if (a == null)
                    continue;

                if (!a.gameObject.activeSelf)
                    a.gameObject.SetActive(true);

                a.SetFrozen(false);
                a.ClearRuntimeBaseOffset();
                a.ClearRuntimeBaseLocalX();
            }
        }
    }

    public bool GetUseHeadOnlyPlayerVisual()
    {
        var v = GetLouieRidingVisual(currentLouie);
        return v != null && v.useHeadOnlyPlayerVisual;
    }

    public GameObject GetMountPrefabForType(MountedType type)
    {
        // Prefab catalogs are also read without instantiating a player/Awake.
        if (prefabByType.Count == 0) BuildTypeMaps();
        return GetPrefab(type);
    }

    Vector3 SnapWorldToTileCenter(Vector3 worldPos)
    {
        var tm = ResolveGroundTilemapNear(worldPos);
        if (tm != null)
        {
            Vector3Int cell = tm.WorldToCell(worldPos);
            Vector3 center = tm.GetCellCenterWorld(cell);
            center.z = 0f;
            return center;
        }

        Vector3 p = worldPos;
        p.z = 0f;
        return p;
    }

    Vector3 GetPlayerTileCenter()
    {
        return SnapWorldToTileCenter(transform.position);
    }

    #endregion
}
