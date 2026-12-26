using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterHealth), typeof(Rigidbody2D), typeof(BoxCollider2D))]
public sealed class FreezerVenusBoss : MonoBehaviour, IKillable
{
    [Header("Sprites")]
    public SpriteRenderer body;
    public SpriteRenderer shadow;
    public Sprite[] closedFrames;
    public Sprite[] openingFrames;
    public Sprite[] idleFrames;
    public Sprite[] castFrames;
    public Sprite[] iceCastFrames;
    public Sprite[] dollCastFrames;
    public Sprite[] summonCastFrames;
    public Sprite[] summonEffectFrames;
    public Sprite[] hurtFrames;
    public Sprite[] tornadoFrames;
    public Sprite[] iceFrames;
    public Sprite[] dollFrames;
    public Sprite[] invocationDeathFrames;
    public Sprite[] invocationCollisionFrames;
    [Header("Combat")]
    [Min(0.1f)] public float moveSpeed = 2.1f;
    [Min(0.1f)] public float deathSeconds = 6f;
    [Header("Presentation")]
    public AudioClip tornadoCastSfx;
    [Min(0f)] public float tornadoCastSfxGain = 3f;
    public AudioClip iceCastSfx;
    [Min(0f)] public float iceCastSfxGain = 3f;
    public AudioClip iceSfx;
    [Min(0f)] public float iceSfxGain = 3f;
    public AudioClip summonCastSfx;
    [Min(0f)] public float summonCastSfxGain = 3f;
    public AudioClip deathSfx;
    public AudioClip endStageMusic;
    public GameObject explosionPrefab;

    private readonly List<FreezerVenusProjectile> projectiles = new();
    private readonly List<GameObject> deathEffects = new();
    private readonly List<GameObject> summonEffects = new();
    private CharacterHealth health;
    private int initialFightLife;
    private SpriteRenderer[] tintExcludedRenderers;
    private Rigidbody2D rb;
    private Collider2D hitbox;
    private AudioSource audioSource;
    private MovementController[] players;
    private float retargetTimer;
    private float animationTime;
    private float hurtTime;
    private Vector3 logicalGroundPosition;
    private Vector3 movementDestination;
    private bool moving;
    private int attackIndex;
    private bool attacking;
    private bool dead;
    private bool hardCampaign;
    private bool transforming;
    private QueenOyobeeController queen;
    public bool CombatActive { get; private set; }
    public int Life => health != null ? health.life : 10;
    public FreezerVenusArena Arena { get; private set; }
    public Vector3 GroundPosition => queen != null && queen.Active ? FreezerVenusArena.Snap(logicalGroundPosition) :
        FreezerVenusArena.Snap(transform.position + Vector3.down * 1.75f);
    public Vector3 CrownPosition => FreezerVenusArena.Snap(transform.position + Vector3.up * 0.875f);
    public Sprite[] SmallDollFrames => dollFrames;

    private void Awake()
    {
        health = GetComponent<CharacterHealth>();
        rb = GetComponent<Rigidbody2D>();
        hitbox = GetComponent<Collider2D>();
        audioSource = GetComponent<AudioSource>();
        queen = GetComponent<QueenOyobeeController>();
        health.life = 10;
        ApplyCampaignDifficultyModifiers();
        health.hitInvulnerableDuration = 0.85f;
        health.SetExternalInvulnerability(true);
        health.Damaged += OnDamaged;
        health.Died += Kill;
        hitbox.enabled = false;
        rb.gravityScale = 0f;
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation2D.None;
        Arena = new FreezerVenusArena(FrameObjectCache<GameManager>.Any());
        if (shadow != null) shadow.enabled = false;
        SetFrame(closedFrames, 0);
        Assets.Scripts.Netcode.BombermanNetworkManager.CoopTrackRenderer(body);
        Assets.Scripts.Netcode.BombermanNetworkManager.CoopTrackRenderer(shadow);
    }

    private void ApplyCampaignDifficultyModifiers()
    {
        if (!BossRushSession.IsActive && !AdventureSession.Active &&
            !string.Equals(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                "Stage_World3Hall", System.StringComparison.Ordinal)) return;

        var difficulty = AdventureSession.Active
            ? (!AdventureSession.HardGiant ? Assets.Scripts.SaveSystem.NormalGameDifficulty.Normal
                : AdventureSession.Difficulty == Assets.Scripts.SaveSystem.NormalGameDifficulty.Hardcore ? AdventureSession.Difficulty : Assets.Scripts.SaveSystem.NormalGameDifficulty.Hard)
            : BossRushSession.IsActive
            ? (BossRushSession.HardBosses ? Assets.Scripts.SaveSystem.NormalGameDifficulty.Hard : Assets.Scripts.SaveSystem.NormalGameDifficulty.Normal)
            : SaveSystem.GetActiveNormalGameDifficulty();
        if (difficulty is Assets.Scripts.SaveSystem.NormalGameDifficulty.Easy or Assets.Scripts.SaveSystem.NormalGameDifficulty.Normal)
        {
            health.AddLife(1);
            return;
        }
        if (difficulty != Assets.Scripts.SaveSystem.NormalGameDifficulty.Hard &&
            difficulty != Assets.Scripts.SaveSystem.NormalGameDifficulty.Hardcore) return;

        hardCampaign = true;
        health.AddLife(difficulty == Assets.Scripts.SaveSystem.NormalGameDifficulty.Hard ? 4 : 2);
        moveSpeed *= 1.5f;
    }

    public void BeginCombat()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (dead || CombatActive) return;
        CombatActive = true;
        initialFightLife = health.life;
        tintExcludedRenderers = shadow != null ? new[] { shadow } : null;
        RefreshLowHealthTint();
        health.SetExternalInvulnerability(false);
        hitbox.enabled = true;
        RefreshPlayers();
        if (shadow != null) shadow.enabled = false;
        logicalGroundPosition = GroundPosition;
        SetWorldPosition(logicalGroundPosition + Vector3.up * 1.75f);
        ChooseMovementDestination();
    }

    public void SetWorldPosition(Vector3 position)
    {
        position = FreezerVenusArena.Snap(position);
        transform.position = position;
        if (rb != null) rb.position = position;
    }

    public void SetFrame(Sprite[] frames, int index)
    {
        if (body != null && frames != null && frames.Length > 0)
            body.sprite = frames[Mathf.Clamp(index, 0, frames.Length - 1)];
    }

    private void Update()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!CombatActive || dead || transforming || GamePauseController.IsPaused) return;
        RefreshLowHealthTint();
        animationTime += Time.deltaTime;
        hurtTime = Mathf.Max(0f, hurtTime - Time.deltaTime);
        retargetTimer -= Time.deltaTime;
        if (retargetTimer <= 0f) RefreshPlayers();
        Sprite[] currentHurt = queen != null && queen.Active ? queen.hurtFrames : hurtFrames;
        Sprite[] currentIdle = queen != null && queen.Active ? queen.CurrentIdleFrames : idleFrames;
        if (!attacking && hurtTime > 0f) SetFrame(currentHurt, (int)(animationTime * 8f) % Mathf.Max(1, currentHurt.Length));
        else if (!attacking || (queen != null && queen.Active)) SetFrame(currentIdle, (int)(animationTime * 5f) % Mathf.Max(1, currentIdle.Length));
        if (attacking) return;
        if (TryChasePlayerAbove() || moving) return;
        if (FindTarget(transform.position) != null)
            StartCoroutine(AttackRoutine());
    }

    private void FixedUpdate()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!CombatActive || dead || GamePauseController.IsPaused) return;
        float floatOffset = 0f;
        if (queen != null && queen.Active)
        {
            queen.AdvanceFloat(Time.fixedDeltaTime);
            floatOffset = queen.FloatOffset;
            SetWorldPosition(logicalGroundPosition + Vector3.up * (1.75f + floatOffset));
        }
        if (attacking || !moving) return;
        // Fly diagonally until one axis reaches its destination, then finish cardinally.
        // Floor obstacles and bombs only constrain grounded projectiles, not the boss.
        Vector3 delta = movementDestination - logicalGroundPosition;
        Vector3 direction = new(Mathf.Sign(delta.x), Mathf.Sign(delta.y), 0f);
        if (Mathf.Abs(delta.x) < 0.0001f) direction.x = 0f;
        if (Mathf.Abs(delta.y) < 0.0001f) direction.y = 0f;
        Vector3 travel = direction.normalized * (moveSpeed * (queen != null && queen.Active ? 1.4f : 1f) * Time.fixedDeltaTime);
        logicalGroundPosition += new Vector3(
            Mathf.Clamp(travel.x, -Mathf.Abs(delta.x), Mathf.Abs(delta.x)),
            Mathf.Clamp(travel.y, -Mathf.Abs(delta.y), Mathf.Abs(delta.y)), 0f);
        SetWorldPosition(logicalGroundPosition + Vector3.up * (1.75f + floatOffset));
        if ((logicalGroundPosition - movementDestination).sqrMagnitude < 0.000001f)
        {
            // Update checks for players above before choosing the next attack.
            moving = false;
        }
    }

    private bool TryChasePlayerAbove()
    {
        var target = FindTarget(GroundPosition, aboveOnly: true);
        if (target == null || Arena.Ground == null) return false;

        // The body floats above its ground position, so reaching the player's
        // floor cell puts the boss above them and makes downward attacks useful.
        Vector3 destination = Arena.Center(Arena.NearestFloor(target.transform.position));
        if ((destination - logicalGroundPosition).sqrMagnitude < 0.000001f) return false;
        movementDestination = destination;
        moving = true;
        return true;
    }

    private void ChooseMovementDestination()
    {
        if (TryChasePlayerAbove()) return;
        var target = FindTarget(GroundPosition);
        if (target == null || Arena.Ground == null) { moving = false; return; }
        Vector3Int origin = Arena.Cell(GroundPosition);
        BoundsInt bounds = Arena.Bounds;
        int upperHalf = bounds.yMin + bounds.size.y / 2;
        // Only destinations need clear floor; flight can still cross pillars and bombs.
        // Four of every five trips stay above the midpoint, keeping downward attacks useful.
        bool preferUpperHalf = attackIndex % 5 != 4;
        var candidates = new List<Vector3Int>();
        foreach (var cell in bounds.allPositionsWithin)
        {
            int distance = Mathf.Max(Mathf.Abs(cell.x - origin.x), Mathf.Abs(cell.y - origin.y));
            if (distance >= 2 && distance <= 5 && cell.y <= bounds.yMax - 3 &&
                (!preferUpperHalf || cell.y >= upperHalf) && Arena.IsStaticWalkable(cell)) candidates.Add(cell);
        }
        if (candidates.Count == 0) { moving = false; return; }
        if (attackIndex % 3 == 1)
        {
            candidates.Sort((a, b) => (Arena.Center(a) - target.transform.position).sqrMagnitude.CompareTo(
                (Arena.Center(b) - target.transform.position).sqrMagnitude));
            movementDestination = Arena.Center(candidates[0]);
        }
        else movementDestination = Arena.Center(candidates[Random.Range(0, candidates.Count)]);
        moving = true;
    }

    private IEnumerator AttackRoutine()
    {
        attacking = true;
        // Alternate attacks so all patterns remain available even if players camp a corner.
        if (queen != null && queen.Active)
        {
            yield return queen.AttackRoutine(attackIndex++);
            attacking = false;
            ChooseMovementDestination();
            yield break;
        }
        int attack = attackIndex++ % 3;
        Sprite[] preparation = attack == 1 ? iceCastFrames : attack == 2 ? dollCastFrames : castFrames;
        if (attack == 1)
        {
            // Use one clock so frame rounding does not extend the 1.1-second preparation.
            float elapsed = 0f;
            float frameSeconds = 1.1f / Mathf.Max(1, preparation.Length);
            while (elapsed < 1.1f)
            {
                SetFrame(preparation, Mathf.FloorToInt(elapsed / frameSeconds));
                yield return null;
                if (!GamePauseController.IsPaused) elapsed += Time.deltaTime;
            }
        }
        else if (attack == 2)
        {
            float elapsed = 0f;
            while (elapsed < 0.15f)
            {
                SetFrame(summonCastFrames, Mathf.FloorToInt(elapsed / 0.075f));
                yield return null;
                if (!GamePauseController.IsPaused) elapsed += Time.deltaTime;
            }
            SetFrame(summonCastFrames, summonCastFrames.Length - 1);
        }
        else
        {
            yield return PlayTornadoCast();
        }
        if (attack == 0)
        {
            SetFrame(castFrames, 0);
            SpawnProjectile(FreezerVenusProjectile.AttackKind.Tornado, Vector2.down,
                Arena.Center(Arena.NearestFloor(GroundPosition)));
            PlayAttackSfx(tornadoCastSfx, tornadoCastSfxGain);
        }
        else if (attack == 1)
        {
            SetFrame(dollCastFrames, 4);
            PlayAttackSfx(iceCastSfx, iceCastSfxGain);
            PlayAttackSfx(iceSfx, iceSfxGain);
            for (int i = 0; i < 6; i++)
            {
                Vector2 direction = Quaternion.Euler(0f, 0f, Mathf.Lerp(-65f, 65f, i / 5f)) * Vector2.down;
                SpawnProjectile(FreezerVenusProjectile.AttackKind.Ice, direction, GroundPosition);
            }
        }
        else
        {
            var pendingSummonCells = Arena.DollSpawnCells(GroundPosition);
            yield return PlaySummonEffects(pendingSummonCells);
            PlayAttackSfx(summonCastSfx, summonCastSfxGain);
            foreach (var cell in pendingSummonCells)
            {
                SpawnProjectile(FreezerVenusProjectile.AttackKind.Doll, Vector2.down, Arena.Center(cell));
            }
        }
        if (attack == 1)
        {
            // Keep DollCast4 through firing, then return to DollCast0 before moving.
            yield return WaitUnpaused(1.1f - 0.16f);
            SetFrame(dollCastFrames, 0);
            yield return WaitUnpaused(0.16f);
        }
        else if (attack == 0)
        {
            float elapsed = 0f;
            while (elapsed < 2.5f)
            {
                SetFrame(idleFrames, Mathf.FloorToInt(elapsed / 0.2f) % Mathf.Max(1, idleFrames.Length));
                yield return null;
                if (!GamePauseController.IsPaused) elapsed += Time.deltaTime;
            }
        }
        else
            yield return WaitUnpaused(0.45f);
        attacking = false;
        ChooseMovementDestination();
    }

    private IEnumerator PlayTornadoCast()
    {
        float elapsed = 0f;
        while (elapsed < 2.5f)
        {
            if (elapsed < 0.3f)
            {
                bool opening = Mathf.FloorToInt(elapsed / 0.05f) % 2 == 1;
                SetFrame(opening ? openingFrames : castFrames, opening ? 4 : 0);
            }
            else if (elapsed < 1.3f)
                SetFrame(castFrames, Mathf.FloorToInt((elapsed - 0.3f) / 0.1f) % 2);
            else if (elapsed < 1.8f)
                SetFrame(castFrames, 2 + Mathf.FloorToInt((elapsed - 1.3f) / 0.05f) % 2);
            else if (elapsed < 2.3f)
                SetFrame(castFrames, Mathf.FloorToInt((elapsed - 1.8f) / 0.05f) % 2 == 0 ? 3 : 0);
            else
                SetFrame(castFrames, 4);
            yield return null;
            if (!GamePauseController.IsPaused) elapsed += Time.deltaTime;
        }
    }

    private IEnumerator PlaySummonEffects(List<Vector3Int> cells)
    {
        // Hand anchors in the 58x66 SummonCast2 sprite, measured from its bottom-left.
        var leftHand = CreateSummonEffect(SummonHandPosition(new Vector2(5f, 30f)));
        var rightHand = CreateSummonEffect(SummonHandPosition(new Vector2(53f, 30f)));
        for (int i = 0; i < 2; i++)
        {
            SetSummonEffectFrame(leftHand, i);
            SetSummonEffectFrame(rightHand, i);
            yield return WaitUnpaused(0.1f);
        }
        ClearSummonEffects();
        var destinations = new List<SpriteRenderer>();
        foreach (var cell in cells) destinations.Add(CreateSummonEffect(Arena.Center(cell)));
        for (int i = 0; i < 3; i++)
        {
            foreach (var destination in destinations) SetSummonEffectFrame(destination, i);
            yield return WaitUnpaused(0.1f);
        }
        ClearSummonEffects();
    }

    private Vector3 SummonHandPosition(Vector2 pixelPosition)
    {
        Sprite castSprite = body.sprite;
        Vector2 offset = (pixelPosition - castSprite.pivot) / castSprite.pixelsPerUnit;
        if (body.flipX) offset.x = -offset.x;
        if (body.flipY) offset.y = -offset.y;
        return body.transform.TransformPoint(offset);
    }

    private SpriteRenderer CreateSummonEffect(Vector3 position)
    {
        var effect = new GameObject("FreezerVenus summon effect");
        effect.transform.position = FreezerVenusArena.Snap(position);
        var renderer = effect.AddComponent<SpriteRenderer>();
        renderer.sortingLayerID = body.sortingLayerID;
        renderer.sortingOrder = body.sortingOrder + 1;
        summonEffects.Add(effect);
        return renderer;
    }

    private void SetSummonEffectFrame(SpriteRenderer renderer, int index)
    {
        if (summonEffectFrames != null && index < summonEffectFrames.Length)
            renderer.sprite = summonEffectFrames[index];
    }

    private void ClearSummonEffects()
    {
        foreach (var effect in summonEffects) if (effect != null) Destroy(effect);
        summonEffects.Clear();
    }

    public void PlayInvocationKickSfx()
    {
        PlayAttackSfx(Resources.Load<AudioClip>("Sounds/KickBomb"));
    }

    public void PlayAttackSfx(AudioClip clip, float gain = 1f)
    {
        if (clip == null || audioSource == null || !audioSource.isActiveAndEnabled) return;
        float effectiveVolume = Mathf.Max(0f, gain) * Mathf.Clamp01(GameAudioSettings.SfxVolume);
        // One-shot gain can exceed one while respecting the player's SFX setting.
        Assets.Scripts.Netcode.BombermanNetworkManager.CoopPlaySound(clip, Mathf.Max(0f, gain), audioSource.pitch);
        audioSource.PlayOneShot(clip, effectiveVolume);
    }

    private void SpawnProjectile(FreezerVenusProjectile.AttackKind kind, Vector2 direction, Vector3 position)
    {
        projectiles.RemoveAll(p => p == null);
        Sprite[] frames = kind == FreezerVenusProjectile.AttackKind.Tornado ? tornadoFrames :
            kind == FreezerVenusProjectile.AttackKind.Ice ? iceFrames : dollFrames;
        var projectile = FreezerVenusProjectile.Create(this, kind, frames,
            position, direction);
        projectiles.Add(projectile);
    }

    private void RefreshPlayers()
    {
        players = FrameObjectCache<MovementController>.Active();
        retargetTimer = 0.3f;
    }

    public MovementController FindTarget(Vector2 origin, bool aboveOnly = false)
    {
        MovementController closest = null;
        float distance = float.PositiveInfinity;
        if (players == null) return null;
        foreach (var player in players)
        {
            if (player == null || !player.isActiveAndEnabled || !player.CompareTag("Player") ||
                player.isDead || player.IsEndingStage) continue;
            if (aboveOnly && player.transform.position.y <= transform.position.y) continue;
            float candidate = ((Vector2)player.transform.position - origin).sqrMagnitude;
            if (candidate >= distance) continue;
            closest = player;
            distance = candidate;
        }
        return closest;
    }

    private void RefreshLowHealthTint()
    {
        if (hardCampaign && queen != null)
        {
            health.ClearPersistentTint();
            return;
        }
        if (dead || (CombatActive && health.life < initialFightLife * 0.5f))
            health.SetPersistentTint(new Color(1.35f, 0.45f, 0.45f, 1f), 0.4f, tintExcludedRenderers);
        else
            health.ClearPersistentTint();
    }

    private void OnDamaged(int amount)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (dead) return;
        RefreshLowHealthTint();
        if (hardCampaign && queen != null && !queen.Active && !transforming &&
            health.life > 0 && health.life < initialFightLife * 0.5f)
        {
            StopAllCoroutines();
            ClearProjectiles();
            ClearSummonEffects();
            StartCoroutine(TransformToQueen());
            return;
        }
        if (queen != null && queen.Active) return;
        // Damage still counts, but casting owns the sprite until the attack finishes.
        if (!attacking)
        {
            hurtTime = 0.45f;
            SetFrame(queen != null && queen.Active ? queen.hurtFrames : hurtFrames, 0);
        }
    }

    private IEnumerator TransformToQueen()
    {
        transforming = true;
        attacking = true;
        moving = false;
        hurtTime = 0f;
        health.SetExternalInvulnerability(true);
        hitbox.enabled = false;
        yield return queen.TransformRoutine();
        if (dead) yield break;
        health.hitInvulnerableDuration = 3f;
        health.SetExternalInvulnerability(false);
        hitbox.enabled = true;
        transforming = false;
        attacking = false;
        attackIndex = 0;
        ChooseMovementDestination();
    }

    private void OnTriggerEnter2D(Collider2D other) => HandleContact(other);
    private void OnTriggerStay2D(Collider2D other) => HandleContact(other);

    private void HandleContact(Collider2D other)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!CombatActive || dead || GamePauseController.IsPaused) return;
        if (other.gameObject.layer == LayerMask.NameToLayer("Explosion"))
            health.TakeDamage(1, fromExplosion: true);
        else
            TryHitPlayer(other);
    }

    public static bool TryHitPlayer(Collider2D other)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
        var player = other.GetComponentInParent<MovementController>();
        if (player == null || !player.CompareTag("Player") || player.isDead || player.IsEndingStage ||
            player.InputLocked || player.explosionInvulnerable) return false;
        var playerHealth = player.GetComponent<CharacterHealth>();
        if (playerHealth != null && playerHealth.IsInvulnerable) return false;
        if (player.IsMounted && player.TryGetComponent<PlayerMountCompanion>(out var mount))
            mount.OnMountedLouieHit(1, false);
        else if (playerHealth != null) playerHealth.TakeDamage(1);
        else player.Kill();
        return true;
    }

    public void KillByExplosion() => Kill();

    public void Kill()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (dead) return;
        dead = true;
        CombatActive = false;
        RefreshLowHealthTint();
        hitbox.enabled = false;
        StopAllCoroutines();
        ClearProjectiles();
        ClearSummonEffects();
        if (queen != null) queen.ClearProjectiles();
        var duel = FindAnyObjectByType<StageAssets.World3HallStageSevenSequence>();
        if (duel != null) duel.FinishDuel();
        StartCoroutine(DeathRoutine());
    }

    private IEnumerator DeathRoutine()
    {
        Sprite[] deathFrames = queen != null && queen.Active ? queen.hurtFrames : hurtFrames;
        SetFrame(deathFrames, deathFrames.Length - 1);
        int bursts = Mathf.CeilToInt(deathSeconds / 0.15f);
        float lastEffectDuration = 0f;
        float deathElapsed = 0f;
        float blinkPhase = 0f;
        body.enabled = true;
        if (queen != null && queen.Active) queen.SyncVisibility();
        for (int i = 0; i < bursts; i++)
        {
            if (shadow != null && (queen == null || !queen.Active)) shadow.enabled = false;
            if (explosionPrefab != null)
                lastEffectDuration = SpawnDeathExplosion();
            if (i % 3 == 0 && audioSource != null && deathSfx != null)
                PlayAttackSfx(deathSfx, 3f);
            float burstElapsed = 0f;
            while (burstElapsed < 0.15f)
            {
                yield return null;
                if (GamePauseController.IsPaused) continue;
                float delta = Time.deltaTime;
                burstElapsed += delta;
                deathElapsed += delta;
                float progress = Mathf.Clamp01(deathElapsed / deathSeconds);
                // Short hidden flashes accelerate from 2 to 10 blinks per second.
                blinkPhase = Mathf.Repeat(blinkPhase + delta * Mathf.Lerp(2f, 10f, progress), 1f);
                body.enabled = blinkPhase < Mathf.Lerp(0.85f, 0.65f, progress);
                if (queen != null && queen.Active) queen.SyncVisibility();
            }
        }
        body.enabled = false;
        if (queen != null && queen.Active) queen.SyncVisibility();
        yield return WaitUnpaused(lastEffectDuration);
        if (shadow != null) shadow.enabled = false;
        if (AdventureStage.GiantFell())
        {
            Destroy(gameObject);
            yield break;
        }
        var manager = FrameObjectCache<GameManager>.Any();
        // 3-8 is the current campaign's final stage, hosted in World3Hall.
        if (manager != null) manager.nextStageSceneName = string.Empty;
        var ending = gameObject.AddComponent<BossEndStageSequence>();
        ending.completedStageSceneName = "Stage_3-8";
        ending.endStageMusic = endStageMusic;
        ending.StartBossDefeatedSequence();
        Destroy(gameObject);
    }

    private void ClearProjectiles()
    {
        foreach (var projectile in projectiles)
            if (projectile != null) Destroy(projectile.gameObject);
        projectiles.Clear();
    }

    private float SpawnDeathExplosion()
    {
        Vector3 position = FreezerVenusArena.Snap(transform.position + (Vector3)(Random.insideUnitCircle * 1.1f));
        var effect = Instantiate(explosionPrefab, position, Quaternion.identity);
        deathEffects.RemoveAll(e => e == null);
        deathEffects.Add(effect);
        float duration = 0.5f;
        var animation = effect.GetComponentInChildren<AnimatedSpriteRenderer>(true);
        if (animation != null)
        {
            animation.idle = false;
            animation.loop = false;
            animation.pingPong = false;
            animation.SetManualAnimationUpdate(true);
            animation.RestartAnimation();
            duration = animation.useSequenceDuration ? animation.sequenceDuration :
                animation.animationTime * (animation.animationSprite != null ? animation.animationSprite.Length : 1);
            if (animation.frameDurations != null && animation.animationSprite != null &&
                animation.frameDurations.Length == animation.animationSprite.Length)
            {
                duration = 0f;
                foreach (float seconds in animation.frameDurations) duration += Mathf.Max(0.01f, seconds);
            }
        }
        duration = Mathf.Max(0.05f, duration) + 0.05f;
        StartCoroutine(PlayDeathEffect(effect, animation, duration));
        return duration;
    }

    private static IEnumerator PlayDeathEffect(GameObject effect, AnimatedSpriteRenderer animation, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration && effect != null)
        {
            yield return null;
            if (GamePauseController.IsPaused) continue;
            elapsed += Time.deltaTime;
            if (animation != null) animation.AdvanceAnimation(Time.deltaTime, Time.deltaTime);
        }
        if (effect != null) Destroy(effect);
    }

    private void OnDisable()
    {
        if (health != null) health.ClearPersistentTint();
        StopAllCoroutines();
        ClearProjectiles();
        ClearSummonEffects();
        if (queen != null) queen.ClearProjectiles();
        foreach (var effect in deathEffects) if (effect != null) Destroy(effect);
        deathEffects.Clear();
    }

    private void OnDestroy()
    {
        if (health == null) return;
        health.Damaged -= OnDamaged;
        health.Died -= Kill;
    }

    public static IEnumerator WaitUnpaused(float seconds)
    {
        float elapsed = 0f;
        while (elapsed < seconds)
        {
            yield return null;
            if (!GamePauseController.IsPaused) elapsed += Time.deltaTime;
        }
    }
}
