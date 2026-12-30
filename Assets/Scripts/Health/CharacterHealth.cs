using System;
using System.Collections;
using System.Linq;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class CharacterHealth : MonoBehaviour
{
    [Header("Health")]
    public int life = 1;

    // How long nothing hurts a player after a hit, in every mode, on foot or on a Louie: 140 pictures of 1/60 s.
    public const float PlayerHitSeconds = 140f / 60f;

    [Header("Hit / Invulnerability")]
    public float hitInvulnerableDuration = 3f;
    public float hitBlinkInterval = 0.01f;

    [Header("Temporary Invulnerability Visual")]
    [Range(0f, 1f)]
    public float tempSlowdownStartNormalized = 0.7f;
    public float tempEndBlinkMultiplier = 4f;

    [Header("Damaged Animation Instead Of Blink")]
    public bool playDamagedLoopInsteadOfBlink;

    [Tooltip("If true, keeps blinking even when using the damaged loop. Default: false.")]
    public bool playDamagedLoopAndBlink = false;

    public event Action<int> Damaged;
    public event Action Died;

    public event Action<float> HitInvulnerabilityStarted;
    public event Action HitInvulnerabilityEnded;
    public Func<bool> CancelDeathRequest;

    bool isInvulnerable;
    bool isDead;

    SpriteRenderer[] spriteRenderers;
    Color[] originalColors;
    Coroutine hitRoutine;

    IKillable killable;

    public bool IsInvulnerable => isInvulnerable;
    public bool InvulnerabilityBlinks { get; private set; }
    float safeUntil;
    // Enemies, bosses and the bombers that play a boss keep their own time.
    bool BelongsToPlayer => GetComponentInParent<PlayerIdentity>() is { } who && who && !AdventureSession.IsBoss(who.playerId);
    public float HitSeconds => hitInvulnerableDuration > 0f && BelongsToPlayer ? PlayerHitSeconds : hitInvulnerableDuration;

    public float SafeSeconds => isInvulnerable ? Mathf.Max(0f, safeUntil - Time.time) : 0f;
    public bool IsDead => isDead;
    private bool externalInvulnerability;
    public bool HasExternalInvulnerability => externalInvulnerability;

    private int _blinkOverrideToken;
    private Coroutine _restoreBlinkIntervalRoutine;

    bool hasPersistentTint;
    Color persistentTintColor = Color.white;
    float persistentTintStrength = 1f;
    SpriteRenderer[] persistentTintExcluded = Array.Empty<SpriteRenderer>();

    bool lastDamageWasExplosion;
    float defaultHitBlinkInterval;

    void Awake()
    {
        killable = GetComponent<IKillable>();
        defaultHitBlinkInterval = hitBlinkInterval;
        EnsureRendererCache();
    }

    void EnsureRendererCache()
    {
        if (spriteRenderers != null)
            return;

        // Carried objectives and nested actors own their own visual lifetime.
        // Including them here also restores a stale alpha after they detach.
        spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true)
            .Where(renderer => renderer.GetComponentInParent<CharacterHealth>(true) == this &&
                (renderer.GetComponentInParent<AttachedCoreMechanismsController>(true) == null ||
                 renderer.GetComponentInParent<AttachedCoreMechanismsController>(true).transform == transform))
            .ToArray();
        originalColors = new Color[spriteRenderers.Length];

        for (int i = 0; i < spriteRenderers.Length; i++)
            originalColors[i] = spriteRenderers[i].color;
    }

    public Color GetOriginalRendererColor(SpriteRenderer renderer)
    {
        EnsureRendererCache();
        int index = Array.IndexOf(spriteRenderers, renderer);
        return index >= 0 ? originalColors[index] : renderer != null ? renderer.color : Color.white;
    }

    public void TakeDamage(int amount)
    {
        TakeDamage(amount, fromExplosion: false);
    }

    public void TakeDamage(int amount, bool fromExplosion)
    {
        // Online host-autoritativo: dano/morte só são decididos no host; no
        // cliente puro a vida chega replicada (NetworkPlayerState).
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return;

        if (isDead || isInvulnerable || externalInvulnerability)
            return;

        // Whoever rides something loses that first, whatever struck.
        if (!RogueCombat.Final && amount < 9999 && TryGetComponent<PlayerMountCompanion>(out var companion) && companion.TakesHit(amount, fromExplosion))
            return;

        lastDamageWasExplosion = fromExplosion;

        if (RogueRun.Active)
        {
            amount = RogueCombat.Filter(this, amount);
            if (amount <= 0) return;
        }

        life -= amount;

        Damaged?.Invoke(amount);

        if (life <= 0)
        {
            if (CancelDeathRequest != null)
            {
                bool cancel = false;
                foreach (Func<bool> h in CancelDeathRequest.GetInvocationList().Cast<Func<bool>>())
                {
                    try
                    {
                        if (h()) { cancel = true; break; }
                    }
                    catch { }
                }

                if (cancel)
                {
                    life = 1;
                    return;
                }
            }

            life = 0;
            Die();
            return;
        }

        if (hitInvulnerableDuration > 0f)
            StartHitInvulnerability();
    }

    public void AddLife(int amount)
    {
        life += amount;
        if (life < 0)
            life = 0;
    }

    public void StartTemporaryInvulnerability(float seconds)
        => StartTemporaryInvulnerability(seconds, withBlink: true);

    public void StartTemporaryInvulnerability(float seconds, bool withBlink)
    {
        if (seconds <= 0f)
            return;

        if (hitRoutine != null)
            StopCoroutine(hitRoutine);

        safeUntil = Time.time + seconds;
        InvulnerabilityBlinks = withBlink;
        if (withBlink)
            hitRoutine = StartCoroutine(TemporaryInvulnerabilityRoutine(seconds));
        else
            hitRoutine = StartCoroutine(TemporaryInvulnerabilityNoBlinkRoutine(seconds));
    }

    public void StartSpawnInvulnerability(float seconds, float blinkInterval)
    {
        if (seconds <= 0f)
            return;

        float previousInterval = hitBlinkInterval;

        _blinkOverrideToken++;
        int token = _blinkOverrideToken;

        if (blinkInterval > 0f)
            hitBlinkInterval = blinkInterval;

        StartTemporaryInvulnerability(seconds, withBlink: true);

        if (_restoreBlinkIntervalRoutine != null)
            StopCoroutine(_restoreBlinkIntervalRoutine);

        _restoreBlinkIntervalRoutine = StartCoroutine(RestoreBlinkIntervalAfter(seconds, token, previousInterval));
    }

    IEnumerator RestoreBlinkIntervalAfter(float seconds, int token, float previousInterval)
    {
        yield return new WaitForSeconds(seconds);

        if (token != _blinkOverrideToken)
            yield break;

        hitBlinkInterval = previousInterval;
        _restoreBlinkIntervalRoutine = null;
    }

    public void StopInvulnerability()
    {
        if (hitRoutine != null)
        {
            StopCoroutine(hitRoutine);
            hitRoutine = null;
        }

        isInvulnerable = false;

        for (int i = 0; i < spriteRenderers.Length; i++)
            if (spriteRenderers[i] != null)
                spriteRenderers[i].color = GetBaseColorForRendererIndex(i);
    }

    public void ResetForRespawn(int restoredLife)
    {
        if (hitRoutine != null)
        {
            StopCoroutine(hitRoutine);
            hitRoutine = null;
        }

        if (_restoreBlinkIntervalRoutine != null)
        {
            StopCoroutine(_restoreBlinkIntervalRoutine);
            _restoreBlinkIntervalRoutine = null;
        }

        _blinkOverrideToken++;
        isDead = false;
        isInvulnerable = false;
        externalInvulnerability = false;
        lastDamageWasExplosion = false;
        life = Mathf.Max(1, restoredLife);
        hitBlinkInterval = defaultHitBlinkInterval;

        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            if (spriteRenderers[i] == null)
                continue;

            spriteRenderers[i].color = GetBaseColorForRendererIndex(i);
        }
    }

    public void SetPersistentTint(Color tintColor, float strength = 1f, SpriteRenderer[] excludedRenderers = null)
    {
        hasPersistentTint = true;
        persistentTintColor = tintColor;
        persistentTintStrength = Mathf.Clamp01(strength);
        persistentTintExcluded = excludedRenderers ?? Array.Empty<SpriteRenderer>();

        RefreshVisualColors();
    }

    public void ClearPersistentTint()
    {
        hasPersistentTint = false;
        persistentTintExcluded = Array.Empty<SpriteRenderer>();
        RefreshVisualColors();
    }

    public void RefreshVisualColors()
    {
        if (spriteRenderers == null || originalColors == null)
            return;

        if (isInvulnerable && hitRoutine != null)
            return;

        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            if (spriteRenderers[i] == null)
                continue;

            spriteRenderers[i].color = GetBaseColorForRendererIndex(i);
        }
    }

    bool IsRendererExcludedFromTint(SpriteRenderer sr)
    {
        if (sr == null || persistentTintExcluded == null || persistentTintExcluded.Length == 0)
            return false;

        for (int i = 0; i < persistentTintExcluded.Length; i++)
        {
            if (persistentTintExcluded[i] == sr)
                return true;
        }

        return false;
    }

    Color GetBaseColorForRendererIndex(int index)
    {
        Color baseColor = originalColors[index];
        SpriteRenderer sr = spriteRenderers[index];

        if (!hasPersistentTint || sr == null || IsRendererExcludedFromTint(sr))
            return baseColor;

        Color tint = persistentTintColor;
        tint.a = baseColor.a;
        return Color.Lerp(baseColor, tint, persistentTintStrength);
    }

    IEnumerator TemporaryInvulnerabilityNoBlinkRoutine(float seconds)
    {
        isInvulnerable = true;

        for (int i = 0; i < spriteRenderers.Length; i++)
            if (spriteRenderers[i] != null)
                spriteRenderers[i].color = GetBaseColorForRendererIndex(i);

        yield return new WaitForSeconds(seconds);

        for (int i = 0; i < spriteRenderers.Length; i++)
            if (spriteRenderers[i] != null)
                spriteRenderers[i].color = GetBaseColorForRendererIndex(i);

        isInvulnerable = false;
        hitRoutine = null;
    }

    IEnumerator TemporaryInvulnerabilityRoutine(float seconds)
    {
        isInvulnerable = true;
        float elapsed = 0f;
        bool faded = false;

        float baseInterval = hitBlinkInterval > 0f ? hitBlinkInterval : 0.05f;
        float endInterval = baseInterval * Mathf.Max(1f, tempEndBlinkMultiplier);

        while (elapsed < seconds)
        {
            faded = !faded;

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (spriteRenderers[i] == null)
                    continue;

                Color baseColor = GetBaseColorForRendererIndex(i);

                if (faded)
                    spriteRenderers[i].color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.2f);
                else
                    spriteRenderers[i].color = baseColor;
            }

            float t = seconds > 0f ? Mathf.Clamp01(elapsed / seconds) : 1f;
            float slowT = Mathf.InverseLerp(tempSlowdownStartNormalized, 1f, t);
            float wait = Mathf.Lerp(baseInterval, endInterval, slowT);

            yield return new WaitForSeconds(wait);
            elapsed += wait;
        }

        for (int i = 0; i < spriteRenderers.Length; i++)
            if (spriteRenderers[i] != null)
                spriteRenderers[i].color = GetBaseColorForRendererIndex(i);

        isInvulnerable = false;
        hitRoutine = null;
    }

    void StartHitInvulnerability()
    {
        if (hitRoutine != null)
            StopCoroutine(hitRoutine);

        float seconds = HitSeconds;
        safeUntil = Time.time + seconds;
        HitInvulnerabilityStarted?.Invoke(seconds);
        hitRoutine = StartCoroutine(HitInvulnerabilityRoutine(seconds));
    }

    IEnumerator HitInvulnerabilityRoutine(float seconds)
    {
        isInvulnerable = true;

        bool shouldBlink = !playDamagedLoopInsteadOfBlink || playDamagedLoopAndBlink;
        InvulnerabilityBlinks = shouldBlink;

        if (shouldBlink)
        {
            bool exact = BelongsToPlayer || TryGetComponent<EnemyMovementController>(out _);
            float startedAt = Time.time;
            float elapsed = 0f;
            bool faded = false;

            while (elapsed < seconds)
            {
                faded = !faded;

                for (int i = 0; i < spriteRenderers.Length; i++)
                {
                    if (spriteRenderers[i] == null)
                        continue;

                    Color baseColor = GetBaseColorForRendererIndex(i);

                    if (faded)
                        spriteRenderers[i].color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.2f);
                    else
                        spriteRenderers[i].color = baseColor;
                }

                float wait = hitBlinkInterval > 0f ? hitBlinkInterval : 0.05f;
                yield return new WaitForSeconds(exact ? Mathf.Min(wait, seconds - elapsed) : wait);
                elapsed = exact ? Time.time - startedAt : elapsed + wait;
            }

            for (int i = 0; i < spriteRenderers.Length; i++)
                if (spriteRenderers[i] != null)
                    spriteRenderers[i].color = GetBaseColorForRendererIndex(i);
        }
        else
        {
            for (int i = 0; i < spriteRenderers.Length; i++)
                if (spriteRenderers[i] != null)
                    spriteRenderers[i].color = GetBaseColorForRendererIndex(i);

            yield return new WaitForSeconds(seconds);
        }

        isInvulnerable = false;
        hitRoutine = null;
        HitInvulnerabilityEnded?.Invoke();
    }

    void Die()
    {
        if (isDead)
            return;

        if (TryGetComponent<MountMovementController>(out var mmc) && mmc.enabled)
            return;

        isDead = true;

        if (hitRoutine != null)
        {
            StopCoroutine(hitRoutine);
            hitRoutine = null;
        }

        isInvulnerable = false;

        for (int i = 0; i < spriteRenderers.Length; i++)
            if (spriteRenderers[i] != null)
                spriteRenderers[i].color = GetBaseColorForRendererIndex(i);

        Died?.Invoke();

        if (killable != null)
        {
            if (lastDamageWasExplosion)
                killable.KillByExplosion();
            else
                killable.Kill();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public void SetExternalInvulnerability(bool value)
    {
        // Other components may request protection before this component's Awake.
        EnsureRendererCache();
        externalInvulnerability = value;
        InvulnerabilityBlinks = false;

        if (externalInvulnerability)
        {
            if (hitRoutine != null)
            {
                StopCoroutine(hitRoutine);
                hitRoutine = null;
            }

            isInvulnerable = true;

            for (int i = 0; i < spriteRenderers.Length; i++)
                if (spriteRenderers[i] != null)
                    spriteRenderers[i].color = GetBaseColorForRendererIndex(i);
        }
        else
        {
            isInvulnerable = false;

            for (int i = 0; i < spriteRenderers.Length; i++)
                if (spriteRenderers[i] != null)
                    spriteRenderers[i].color = GetBaseColorForRendererIndex(i);
        }
    }
}
