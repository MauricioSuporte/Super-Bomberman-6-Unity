using Assets.Scripts.Interface;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(MovementController))]
[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(Rigidbody2D))]
public class RedLouiePunchStunAbility : MonoBehaviour, IPlayerAbility
{
    public const string AbilityId = "RedLouiePunchStun";

    [SerializeField] private bool enabledAbility = true;

    public float punchCooldownSeconds = 0.25f;
    public float punchRange = 0.75f;
    public Vector2 punchBoxSize = new(0.65f, 0.45f);

    public float stunSeconds = 1f;

    public float successCooldownSeconds = 2.25f;
    public float battlePlayerSuccessCooldownSeconds = 2f;

    public AudioClip punchSfx;
    [Range(0f, 1f)] public float punchSfxVolume = 1f;

    MovementController movement;
    Rigidbody2D rb;
    AudioSource audioSource;

    float nextAllowedTime;
    Coroutine routine;

    IRedLouiePunchExternalAnimator externalAnimator;

    bool deathCancelInProgress;

    public string Id => AbilityId;
    public bool IsEnabled => enabledAbility;

    void Awake()
    {
        movement = GetComponent<MovementController>();
        rb = movement != null ? movement.Rigidbody : GetComponent<Rigidbody2D>();
        audioSource = GetComponent<AudioSource>();
    }

    void OnDisable() => Cancel();
    void OnDestroy() => Cancel();

    public void SetExternalAnimator(IRedLouiePunchExternalAnimator animator)
    {
        externalAnimator = animator;
    }

    public void SetPunchSfx(AudioClip clip, float volume)
    {
        punchSfx = clip;
        punchSfxVolume = Mathf.Clamp01(volume);
    }

    void Update()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!enabledAbility)
            return;

        if (!CompareTag("Player"))
            return;

        if (movement == null || movement.isDead || movement.InputLocked)
            return;

        if (Time.time < nextAllowedTime)
            return;

        if (GamePauseController.IsPaused ||
            ClownMaskBoss.BossIntroRunning ||
            MechaBossSequence.MechaIntroRunning ||
            (StageIntroTransition.Instance != null &&
             (StageIntroTransition.Instance.IntroRunning || StageIntroTransition.Instance.EndingRunning)))
            return;

        var input = PlayerInputManager.Instance;
        int pid = movement.PlayerId;
        if (input == null || !input.GetDown(pid, PlayerAction.ActionC))
            return;

        if (routine != null)
            return;

        routine = StartCoroutine(PunchRoutine());
    }

    IEnumerator PunchRoutine()
    {
        if (movement == null)
        {
            routine = null;
            yield break;
        }

        Vector2 dir = movement.Direction != Vector2.zero ? movement.Direction : movement.FacingDirection;
        if (dir == Vector2.zero)
            dir = Vector2.down;

        externalAnimator?.Play(dir);

        movement.SetInputLocked(true, false);

        bool stunnedSomeone = TryHitTarget(dir, out bool stunnedBattlePlayer);
        var networkFx = Assets.Scripts.Netcode.NetSync.IsServer ? GetComponent<Assets.Scripts.Netcode.NetworkBombFx>() : null;
        bool publishPunch = networkFx != null && networkFx.isServer && networkFx.netId != 0;

        if (stunnedSomeone)
        {
            if (audioSource != null && punchSfx != null)
            {
                if (publishPunch) audioSource.PlayOneShot(punchSfx, GameAudioSettings.ApplySfxVolume(punchSfxVolume));
                else GameAudioSettings.PlaySfx(audioSource, punchSfx, punchSfxVolume);
            }

            float cooldownSeconds = stunnedBattlePlayer
                ? battlePlayerSuccessCooldownSeconds
                : successCooldownSeconds;

            float extra = Mathf.Max(0.01f, cooldownSeconds);
            nextAllowedTime = Mathf.Max(nextAllowedTime, Time.time + extra);
        }
        else
        {
            float baseCd = Mathf.Max(0.01f, punchCooldownSeconds);
            nextAllowedTime = Mathf.Max(nextAllowedTime, Time.time + baseCd);
        }

        if (publishPunch)
            networkFx.ServerRedPunch(dir, Mathf.Max(0.01f, punchCooldownSeconds), Mathf.Max(0, nextAllowedTime - Time.time), stunnedSomeone);

        float end = Time.time + Mathf.Max(0.01f, punchCooldownSeconds);
        while (Time.time < end)
        {
            if (!enabledAbility || movement == null || movement.isDead)
                break;

            yield return null;
        }

        if (!deathCancelInProgress)
        {
            externalAnimator?.Stop();

            if (movement != null)
                movement.SetInputLocked(false);
        }

        routine = null;
        deathCancelInProgress = false;
    }

    public void CancelPunchForDeath()
    {
        deathCancelInProgress = true;

        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }

        if (externalAnimator is RedLouiePunchAnimator anim && anim != null)
        {
            anim.CancelForDeath();
        }
        else if (externalAnimator is MonoBehaviour mb && mb != null)
        {
            mb.enabled = false;
        }

        externalAnimator = null;
    }

    bool TryHitTarget(Vector2 dir, out bool stunnedBattlePlayer)
    {
        stunnedBattlePlayer = false;

        int enemyMask = LayerMask.GetMask("Enemy");
        bool isBattleMode = IsBattleModeScene();
        int playerMask = isBattleMode || AdventureSession.HasBomberBoss ? LayerMask.GetMask("Player") : 0;
        int targetMask = enemyMask | playerMask;

        if (targetMask == 0)
            return false;

        Vector2 origin = rb != null ? rb.position : (Vector2)transform.position;
        Vector2 ndir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.down;

        Vector2 center = origin + ndir * Mathf.Max(0.01f, punchRange);

        float w = Mathf.Max(0.05f, punchBoxSize.x);
        float h = Mathf.Max(0.05f, punchBoxSize.y);

        if (Mathf.Abs(ndir.x) > 0.01f)
            (w, h) = (Mathf.Max(w, h), Mathf.Min(w, h));
        else
            (w, h) = (Mathf.Min(w, h), Mathf.Max(w, h));

        var filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = targetMask,
            useTriggers = true
        };

        Collider2D[] results = new Collider2D[8];
        int count = Physics2D.OverlapBox(center, new Vector2(w, h), 0f, filter, results);

        if (count <= 0)
            return false;

        bool stunnedAny = false;
        HashSet<StunReceiver> stunnedReceivers = null;

        for (int i = 0; i < count; i++)
        {
            var hit = results[i];
            if (hit == null)
                continue;

            var targetMovement = hit.GetComponentInParent<MovementController>();
            if (targetMovement != null)
            {
                if (targetMovement == movement)
                    continue;

                // In an adventure only the bomber boss and the players hit each other. Companions are left alone.
                if (targetMovement.CompareTag("Player") && !isBattleMode && !AdventureSession.AreRivals(targetMovement.PlayerId, movement.PlayerId))
                    continue;
            }

            bool isBattlePlayerTarget =
                targetMovement != null &&
                targetMovement.CompareTag("Player");

            var receiver = hit.GetComponentInParent<StunReceiver>();
            if (receiver == null)
                receiver = hit.GetComponent<StunReceiver>();

            if (receiver != null)
            {
                if (!receiver.CanReceiveStun)
                    continue;

                stunnedReceivers ??= new HashSet<StunReceiver>();
                if (!stunnedReceivers.Add(receiver))
                    continue;

                receiver.Stun(stunSeconds);
                stunnedAny = true;

                if (isBattlePlayerTarget)
                    stunnedBattlePlayer = true;
            }
        }

        return stunnedAny;
    }

    static bool IsBattleModeScene()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        return sceneName.StartsWith("BattleMode_", System.StringComparison.OrdinalIgnoreCase);
    }

    void Cancel()
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }

        externalAnimator?.Stop();

        if (movement != null)
            movement.SetInputLocked(false);
    }

    public void Enable() => enabledAbility = true;

    public void Disable()
    {
        enabledAbility = false;
        Cancel();
    }
}
