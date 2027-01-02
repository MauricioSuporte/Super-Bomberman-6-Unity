using Assets.Scripts.SaveSystem;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(CharacterHealth))]
[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(StunReceiver))]
public class EnemyMovementController : MonoBehaviour, IKillable
{
    const int HardExtraLife = 1;
    const float HardSpeedMultiplier = 1.5f;
    const float EnemyHitBlinkSeconds = 1f;

    [Header("Stats")]
    public float speed = 2f;
    public float tileSize = 1f;

    [Header("Sprites")]
    public AnimatedSpriteRenderer spriteUp;
    public AnimatedSpriteRenderer spriteDown;
    public AnimatedSpriteRenderer spriteLeft;
    [Tooltip("Optional. When assigned, this animation is used while the enemy moves right instead of mirroring Sprite Left.")]
    public AnimatedSpriteRenderer spriteRight;
    public AnimatedSpriteRenderer spriteDeath;
    public AnimatedSpriteRenderer spriteDamaged;

    [Header("Death")]
    [Tooltip("Waits for every Death animation frame before destroying this enemy.")]
    public bool waitForFullDeathAnimation;

    [Header("Layers")]
    public LayerMask obstacleMask;
    public LayerMask bombLayerMask;
    public LayerMask enemyLayerMask;

    [Header("SFX")]
    public AudioClip deathSfx;

    [Header("Stuck Behavior")]
    public float recheckStuckEverySeconds = 0.25f;

    protected AnimatedSpriteRenderer activeSprite;
    protected Rigidbody2D rb;
    protected Vector2 direction;
    protected Vector2 targetTile;
    public virtual bool IsSubmerged => false;
    protected bool isDead;
    protected float campaignDifficultySpeedMultiplier = 1f;

    CharacterHealth health;
    AudioSource audioSource;
    bool campaignDifficultyModifiersApplied;

    protected bool isInDamagedLoop;

    protected bool isStuck;
    protected float stuckTimer;

    protected Vector2[] Dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };

    protected virtual void Awake()
    {
        StageAssets.StageEdgePassages.TrackSpawn(this);
        rb = GetComponent<Rigidbody2D>();
        activeSprite = spriteDown;

        if (obstacleMask.value == 0)
            obstacleMask = LayerMask.GetMask("Bomb", "Stage", "Enemy");

        if (bombLayerMask.value == 0)
            bombLayerMask = LayerMask.GetMask("Bomb");

        if (enemyLayerMask.value == 0)
            enemyLayerMask = LayerMask.GetMask("Enemy");

        health = GetComponent<CharacterHealth>();

        ApplyCampaignDifficultyModifiers(health);

        if (health != null)
        {
            if (health.playDamagedLoopInsteadOfBlink && spriteDamaged == null)
                health.playDamagedLoopAndBlink = true;

            bool blinksOnHit = !health.playDamagedLoopInsteadOfBlink || health.playDamagedLoopAndBlink;
            health.hitInvulnerableDuration = blinksOnHit ? EnemyHitBlinkSeconds :
                Mathf.Max(EnemyHitBlinkSeconds, health.hitInvulnerableDuration);

            health.HitInvulnerabilityStarted += OnHitInvulnerabilityStarted;
            health.HitInvulnerabilityEnded += OnHitInvulnerabilityEnded;
            health.Died += OnHealthDied;
        }

        audioSource = GetComponent<AudioSource>();
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
        }

        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            StartCoroutine(CheckFirstStep());
    }

    // The game is over. One that is falling still finishes its fall.
    public void Rest()
    {
        if (isDead) return;
        StopAllCoroutines();
        if (rb) rb.linearVelocity = Vector2.zero;
        enabled = false;
    }

    protected void ApplyCampaignDifficultyModifiers(CharacterHealth targetHealth)
    {
        RogueFoeBody.Adopt(this);
        QuickRooms.Wade(this);
        EnemyEyes.Show(this);
        if (!campaignDifficultyModifiersApplied && EnemyTemper.Hurries(this))
        {
            campaignDifficultyModifiersApplied = true;
            campaignDifficultySpeedMultiplier = EnemyTemper.PaceOf(this);
            speed *= campaignDifficultySpeedMultiplier;
        }

        if (campaignDifficultyModifiersApplied || !UsesHardCampaignModifiers())
            return;

        campaignDifficultyModifiersApplied = true;
        campaignDifficultySpeedMultiplier = HardSpeedMultiplier;
        speed *= campaignDifficultySpeedMultiplier;

        if (targetHealth != null)
            targetHealth.AddLife(HardExtraLife);
    }

    bool UsesHardCampaignModifiers()
    {
        if (gameObject.layer != LayerMask.NameToLayer("Enemy") || BossRushSession.IsActive)
            return false;

        if (!SceneManager.GetActiveScene().name.StartsWith("Stage_", System.StringComparison.Ordinal))
            return false;

        return SaveSystem.GetActiveNormalGameDifficulty() is NormalGameDifficulty.Hard or NormalGameDifficulty.Hardcore;
    }

    protected virtual void OnDestroy()
    {
        if (health != null)
        {
            health.HitInvulnerabilityStarted -= OnHitInvulnerabilityStarted;
            health.HitInvulnerabilityEnded -= OnHitInvulnerabilityEnded;
            health.Died -= OnHealthDied;
        }
    }

    protected virtual void Start()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        SnapToGrid();
        ChooseInitialDirection();
        UpdateSpriteDirection(direction);
        DecideNextTile();
    }

    /// <summary>
    /// Rebuilds this enemy's immediate navigation target after an external
    /// position change, such as a stage-wrap teleport.
    /// </summary>
    public void RefreshPathAfterExternalTeleport()
    {
        if (isDead || rb == null)
            return;

        isStuck = false;
        stuckTimer = 0f;
        targetTile = rb.position + direction * tileSize;
    }

    // High above the floor, where nothing reaches it.
    public virtual bool Airborne => false;

    // Puts it on a tile and lets it choose its way from there. Going on as before could lead into a wall.
    public void SettleAt(Vector2 place)
    {
        if (isDead || rb == null)
            return;

        transform.position = place;
        rb.position = targetTile = place;
        isStuck = false;
        stuckTimer = 0f;
        Physics2D.SyncTransforms();
        DecideNextTile();
        Hunt();
    }

    // A barrel flattens whoever is on the floor. Some have a picture of their own for it.
    public virtual bool TryBarrelCrushStun(float seconds) =>
        !isDead && !Airborne && !IsSubmerged && TryGetComponent<Collider2D>(out var body) && body.enabled &&
        TryGetComponent<StunReceiver>(out var stun) && stun.TryCrushStun(seconds);

    protected virtual void FixedUpdate()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (isDead)
            return;

        if (TryGetComponent<StunReceiver>(out var stun) && stun != null && stun.IsStunned)
        {
            if (rb != null)
                rb.linearVelocity = Vector2.zero;

            return;
        }

        if (isInDamagedLoop)
        {
            if (rb != null)
                rb.linearVelocity = Vector2.zero;

            return;
        }

        // Not even a wall at its side makes it turn while it takes aim.
        if (TakesAim)
        {
            if (rb != null)
                rb.linearVelocity = Vector2.zero;

            return;
        }

        if (isStuck)
        {
            HandleStuck();
            return;
        }

        if (HasBombAt(targetTile))
            HandleBombAhead();

        MoveTowardsTile();

        if (ReachedTile())
        {
            SnapToGrid();
            DecideNextTile();
            Hunt();
        }
    }

    // ----- Aim -----

    // Whoever shoots stands still this long first, so that a player sees it coming.
    public const float AimSeconds = 0.5f;
    float aimUntil = -1f;
    bool aimWaits;
    Vector2 aimWay;

    public bool TakesAim => Time.time < aimUntil;

    public void TakeAim(Vector2 way)
    {
        aimWay = way;
        aimWaits = true;
        aimUntil = Time.time + AimSeconds;
        if (rb != null) rb.linearVelocity = Vector2.zero;
        UpdateSpriteDirection(way);
    }

    // True once, at the moment of the shot. A blow or a stun before that spoils it.
    public bool AimIsOver(out Vector2 way)
    {
        way = aimWay;
        if (!aimWaits) return false;
        if (isDead || isInDamagedLoop || (TryGetComponent<StunReceiver>(out var stun) && stun.IsStunned))
        {
            aimWaits = false;
            aimUntil = -1f;
            return false;
        }
        if (TakesAim) return false;
        aimWaits = false;
        UpdateSpriteDirection(direction);
        return true;
    }

    static int tilesReadyAt = -1;

    // Start picks the first tile while the stage may still be placing its blocks, whose colliders only exist
    // after the tilemaps apply their changes. Without a second look the enemy walks into a wall.
    // A routine and not FixedUpdate, because many enemies have a FixedUpdate of their own.
    System.Collections.IEnumerator CheckFirstStep()
    {
        yield return new WaitForFixedUpdate();
        if (isDead || rb == null) yield break;
        if (tilesReadyAt != Time.frameCount)
        {
            tilesReadyAt = Time.frameCount;
            foreach (var tiles in FindObjectsByType<UnityEngine.Tilemaps.TilemapCollider2D>())
                if (tiles.hasTilemapChanges) tiles.ProcessTilemapChanges();
            Physics2D.SyncTransforms();
        }
        // Only the ones that walk from tile to tile, on their way to the next one.
        float left = (targetTile - rb.position).magnitude;
        if (left < 0.1f || left > tileSize * 1.1f || !IsTileBlocked(targetTile)) yield break;
        SnapToGrid();
        DecideNextTile();
    }

    // An elite of the Roguelike mode looks for the closest player instead of wandering, and so does everybody
    // close to one in the last world. A charge keeps its line.
    protected virtual bool CanHunt => true;
    static readonly Queue<Vector2> huntQueue = new();
    static readonly Dictionary<Vector2Int, Vector2> huntSteps = new();
    float huntedAt = -1f;

    protected void Hunt()
    {
        if (huntedAt == Time.fixedTime || !CanHunt || (targetTile - rb.position).sqrMagnitude < 0.25f) return;
        int reach = EnemyTemper.Reach(this, rb.position);
        if (reach == 0) return;
        huntedAt = Time.fixedTime;
        Vector2 step = HuntStep(reach);
        if (step == Vector2.zero) return;
        direction = step;
        UpdateSpriteDirection(direction);
        targetTile = rb.position + direction * tileSize;
    }

    // For the ones that fight from afar: goes to the closest place that many tiles from the player, best in line, and never
    // through a closer one. Stands there and looks at the player. False when nobody is there.
    protected bool KeepAway(int tiles, out bool stands)
    {
        stands = false;
        var prey = EnemyTemper.Prey(rb.position);
        if (!prey) return false;
        Vector2 step = HuntStep(int.MaxValue, tiles);
        stands = step == Vector2.zero;
        isStuck = false;
        direction = stands ? Facing(prey) : step;
        UpdateSpriteDirection(direction);
        targetTile = rb.position + step * tileSize;
        return true;
    }

    protected Vector2 Facing(MovementController prey)
    {
        Vector2 way = (Vector2)prey.transform.position - rb.position;
        return Mathf.Abs(way.x) >= Mathf.Abs(way.y) ? way.x >= 0f ? Vector2.right : Vector2.left : way.y >= 0f ? Vector2.up : Vector2.down;
    }

    static float Steps(Vector2 way) => Mathf.Abs(way.x) + Mathf.Abs(way.y);

    // How far a place is from what this enemy wants. Out of line counts as half a tile.
    static float Miss(Vector2 way, int away) => away == 0 ? way.sqrMagnitude : Mathf.Abs(Steps(way) - away) + (Mathf.Min(Mathf.Abs(way.x), Mathf.Abs(way.y)) > 0.5f ? 0.5f : 0f);

    // First step of the shortest way. When blocks or bombs close every way, of the one that ends closest to the player.
    Vector2 HuntStep(int reach, int away = 0)
    {
        var prey = EnemyTemper.Prey(rb.position);
        if (!prey) return Vector2.zero;
        Vector2 goal = prey.transform.position;
        // Somebody between two tiles counts for the closest one, or the best place would never be good enough.
        if (away > 0) goal = rb.position + (Vector2)Vector2Int.RoundToInt(goal - rb.position);
        huntQueue.Clear();
        huntSteps.Clear();
        huntQueue.Enqueue(rb.position);
        huntSteps[Vector2Int.RoundToInt(rb.position)] = Vector2.zero;
        Vector2 best = Vector2.zero;
        int obstacles = obstacleMask.value;
        float bestGap = Miss(goal - rb.position, away);
        while (huntQueue.Count > 0)
        {
            Vector2 here = huntQueue.Dequeue();
            Vector2 first = huntSteps[Vector2Int.RoundToInt(here)];
            // Another enemy only matters on the next tile. Further away it will have moved.
            if (first != Vector2.zero) obstacleMask = obstacles & ~enemyLayerMask.value;
            float gap = Miss(goal - here, away);
            if (gap < bestGap - 0.01f) { bestGap = gap; best = first; }
            if (gap < 0.3f) break;
            var gone = here - rb.position;
            if (Mathf.Abs(gone.x) + Mathf.Abs(gone.y) >= reach) continue;
            foreach (var dir in Dirs)
            {
                Vector2 next = here + dir * tileSize;
                var key = Vector2Int.RoundToInt(next);
                if (huntSteps.ContainsKey(key) || !RogueDirector.Inside(next) || IsTileBlocked(next)) continue;
                if (away > 0 && Steps(goal - next) < away - 0.1f && Steps(goal - next) < Steps(goal - here)) continue;
                huntSteps[key] = first == Vector2.zero ? dir : first;
                huntQueue.Enqueue(next);
            }
        }
        obstacleMask = obstacles;
        return best;
    }

    protected virtual void OnTriggerEnter2D(Collider2D other)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (isDead)
            return;

        int layer = other.gameObject.layer;

        if (layer == LayerMask.NameToLayer("Explosion"))
        {
            if (health != null)
                health.TakeDamage(1);
            return;
        }

        if (layer == LayerMask.NameToLayer("Bomb"))
        {
            HandleBombCollisionOnContact();
            return;
        }

        if (layer == LayerMask.NameToLayer("Enemy"))
        {
            var otherEnemy = other.GetComponent<EnemyMovementController>();
            HandleEnemyCollision(otherEnemy);
            return;
        }
    }

    public void Kill()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        foreach (var attachment in GetComponentsInChildren<AttachedCoreMechanismsController>())
            attachment.Detach();
        Die();
    }

    protected virtual void OnHitInvulnerabilityStarted(float seconds)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (health == null || !health.playDamagedLoopInsteadOfBlink)
            return;

        if (spriteDamaged == null)
            return;

        isInDamagedLoop = true;
        isStuck = false;

        if (rb != null)
            rb.linearVelocity = Vector2.zero;

        DisableAllDirectionalSprites();

        activeSprite = spriteDamaged;
        spriteDamaged.enabled = true;
        spriteDamaged.idle = false;
        spriteDamaged.loop = true;
    }

    protected virtual void OnHitInvulnerabilityEnded()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!isInDamagedLoop)
            return;

        isInDamagedLoop = false;

        if (spriteDamaged != null)
            spriteDamaged.enabled = false;

        UpdateSpriteDirection(direction);
        DecideNextTile();
    }

    void OnHealthDied()
    {
        isInDamagedLoop = false;
        isStuck = false;

        if (spriteDamaged != null)
            spriteDamaged.enabled = false;
    }

    protected virtual void Die()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (isDead)
            return;

        isDead = true;
        isStuck = false;

        if (TryGetComponent<StunReceiver>(out var stun))
            stun.CancelStunForDeath();

        bool smoke = RogueFoeBody.GoUpInSmoke(this, audioSource);
        if (!smoke && audioSource != null && deathSfx != null)
            GameAudioSettings.PlaySfx(audioSource, deathSfx);

        if (rb != null)
            rb.linearVelocity = Vector2.zero;

        if (TryGetComponent<Collider2D>(out var col))
            col.enabled = false;

        DisableAllDirectionalSprites();

        if (!smoke && spriteDeath != null)
        {
            activeSprite = spriteDeath;
            spriteDeath.enabled = true;
            spriteDeath.idle = false;
            spriteDeath.animationTime = 0.1f;
            spriteDeath.loop = false;

            if (spriteDeath.TryGetComponent<SpriteRenderer>(out var sr))
                sr.flipX = false;
        }

        var gameManager = FrameObjectCache<GameManager>.Any();
        if (gameManager != null)
            gameManager.NotifyEnemyDied();

        Invoke(nameof(OnDeathAnimationEnded), smoke ? RogueFoeBody.SmokeSeconds : GetDeathAnimationDuration());
    }

    // The ones that leave small ones behind: only the core explodes, then the small ones come out, safe for a moment.
    protected const float SplitDeathSeconds = 0.5f;
    protected const float SplitSafeSeconds = 0.5f;
    public virtual bool SplitsOnDeath => false;
    public virtual GameObject Pieces => null; // What it falls into.

    protected virtual float GetDeathAnimationDuration()
    {
        if (!waitForFullDeathAnimation ||
            spriteDeath == null ||
            spriteDeath.animationSprite == null ||
            spriteDeath.animationSprite.Length == 0)
        {
            return 0.7f;
        }

        if (spriteDeath.useSequenceDuration)
            return Mathf.Max(0.01f, spriteDeath.sequenceDuration);

        float[] frameDurations = spriteDeath.frameDurations;
        if (frameDurations != null && frameDurations.Length == spriteDeath.animationSprite.Length)
        {
            float duration = 0f;
            for (int i = 0; i < frameDurations.Length; i++)
                duration += Mathf.Max(0.0001f, frameDurations[i]);

            return duration;
        }

        return Mathf.Max(0.01f, spriteDeath.animationSprite.Length * spriteDeath.animationTime);
    }

    void DisableAllDirectionalSprites()
    {
        if (spriteUp != null) spriteUp.enabled = false;
        if (spriteDown != null) spriteDown.enabled = false;
        if (spriteLeft != null) spriteLeft.enabled = false;
        if (spriteRight != null) spriteRight.enabled = false;

        if (spriteDamaged != null) spriteDamaged.enabled = false;

        if (spriteDeath != null && spriteDeath != activeSprite)
            spriteDeath.enabled = false;
    }

    protected virtual void OnDeathAnimationEnded()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (audioSource != null && audioSource.isPlaying)
        {
            Destroy(gameObject, 0.05f);
            return;
        }

        Destroy(gameObject);
    }

    protected void SnapToGrid()
    {
        Vector2 pos = rb.position;
        pos.x = Mathf.Round(pos.x / tileSize) * tileSize;
        pos.y = Mathf.Round(pos.y / tileSize) * tileSize;
        rb.position = pos;
    }

    protected void MoveTowardsTile()
    {
        rb.MovePosition(Vector2.MoveTowards(rb.position, targetTile, speed * Time.fixedDeltaTime));
    }

    protected bool ReachedTile()
    {
        return Vector2.Distance(rb.position, targetTile) < 0.01f;
    }

    protected void ChooseInitialDirection()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        direction = Dirs[Random.Range(0, Dirs.Length)];
    }

    protected virtual void UpdateSpriteDirection(Vector2 dir)
    {
        if (isInDamagedLoop)
            return;

        // Some junction-turning enemies use one animated renderer for every
        // direction, while others (such as Banbo) intentionally share their
        // Down renderer for both horizontal directions. Keep shared renderers
        // in their authored orientation instead of treating right as a
        // mirrored version of left.
        bool usesSingleDirectionalSprite =
            spriteUp != null &&
            spriteUp == spriteDown &&
            spriteDown == spriteLeft;
        bool usesDownSpriteForHorizontalDirections =
            spriteDown != null &&
            spriteDown == spriteLeft;
        bool preservesAuthoredHorizontalOrientation =
            usesSingleDirectionalSprite || usesDownSpriteForHorizontalDirections;

        if (activeSprite != null)
        {
            bool sameDirSprite =
                (dir == Vector2.up && activeSprite == spriteUp) ||
                (dir == Vector2.down && activeSprite == spriteDown) ||
                (dir == Vector2.left && activeSprite == spriteLeft) ||
                (dir == Vector2.right && activeSprite == (spriteRight != null ? spriteRight : spriteLeft));

            if (sameDirSprite && activeSprite.enabled)
            {
                activeSprite.idle = false;

                if (activeSprite.TryGetComponent<SpriteRenderer>(out var srSame))
                    srSame.flipX = ShouldFlipHorizontalSprite(dir, preservesAuthoredHorizontalOrientation);

                return;
            }
        }

        AnimatedSpriteRenderer previousSprite = activeSprite;
        int previousFrame = previousSprite != null ? previousSprite.CurrentFrame : 0;

        if (spriteUp != null) spriteUp.enabled = false;
        if (spriteDown != null) spriteDown.enabled = false;
        if (spriteLeft != null) spriteLeft.enabled = false;
        if (spriteRight != null) spriteRight.enabled = false;

        if (spriteDamaged != null)
            spriteDamaged.enabled = false;

        if (spriteDeath != null && spriteDeath != activeSprite)
            spriteDeath.enabled = false;

        if (dir == Vector2.up)
            activeSprite = spriteUp;
        else if (dir == Vector2.down)
            activeSprite = spriteDown;
        else if (dir == Vector2.left)
            activeSprite = spriteLeft;
        else if (dir == Vector2.right)
            activeSprite = spriteRight != null ? spriteRight : spriteLeft;

        if (activeSprite == null)
            activeSprite = spriteDown != null ? spriteDown :
                          spriteLeft != null ? spriteLeft :
                          spriteUp != null ? spriteUp :
                          activeSprite;

        if (activeSprite == null)
        {
            Debug.LogError($"{name}: Any sprite renderer configured (Up/Down/Left).", this);
            return;
        }

        activeSprite.enabled = true;

        if (previousSprite != null && previousSprite != activeSprite)
        {
            int frame = previousFrame;

            if (activeSprite.animationSprite != null && activeSprite.animationSprite.Length > 0)
            {
                if (frame >= activeSprite.animationSprite.Length)
                    frame = frame % activeSprite.animationSprite.Length;
            }

            activeSprite.CurrentFrame = frame;
        }

        activeSprite.idle = false;
        activeSprite.RefreshFrame();

        if (activeSprite.TryGetComponent<SpriteRenderer>(out var sr))
            sr.flipX = ShouldFlipHorizontalSprite(dir, preservesAuthoredHorizontalOrientation);
    }

    bool ShouldFlipHorizontalSprite(Vector2 dir, bool preservesAuthoredHorizontalOrientation)
    {
        return dir == Vector2.right &&
               spriteRight == null &&
               !preservesAuthoredHorizontalOrientation;
    }

    protected virtual void DecideNextTile()
    {
        isStuck = false;

        if (EnemyTemper.Turns(this) && TurnAtCrossing())
            return;

        Vector2 forwardTile = rb.position + direction * tileSize;

        if (!IsTileBlocked(forwardTile))
        {
            targetTile = forwardTile;
            return;
        }

        var freeDirs = new List<Vector2>();

        foreach (var dir in Dirs)
        {
            if (dir == direction)
                continue;

            Vector2 checkTile = rb.position + dir * tileSize;
            if (!IsTileBlocked(checkTile))
                freeDirs.Add(dir);
        }

        if (freeDirs.Count == 0)
        {
            if (TryPickAnyFreeDirection(out var anyDir))
            {
                direction = anyDir;
                UpdateSpriteDirection(direction);
                targetTile = rb.position + direction * tileSize;
                return;
            }

            targetTile = rb.position;

            if (activeSprite != null)
            {
                activeSprite.enabled = true;
                activeSprite.idle = false;
            }

            isStuck = true;
            stuckTimer = recheckStuckEverySeconds;
            return;
        }

        direction = freeDirs[Random.Range(0, freeDirs.Count)];
        UpdateSpriteDirection(direction);
        targetTile = rb.position + direction * tileSize;
    }

    // For the ones that only know how to walk ahead. Three open ways make a crossing.
    bool TurnAtCrossing()
    {
        int open = 0, ahead = 0;
        Vector2 pick = Vector2.zero;
        foreach (var dir in Dirs)
        {
            if (IsTileBlocked(rb.position + dir * tileSize)) continue;
            open++;
            // Not back, and every other way with the same chance.
            if (dir != -direction && Random.Range(0, ++ahead) == 0) pick = dir;
        }
        if (open < 3 || pick == Vector2.zero) return false;
        direction = pick;
        UpdateSpriteDirection(direction);
        targetTile = rb.position + direction * tileSize;
        return true;
    }

    protected virtual bool IsTileBlocked(Vector2 tileCenter)
    {
        Vector2 size = Vector2.one * (tileSize * 0.8f);
        Collider2D[] hits = Physics2D.OverlapBoxAll(tileCenter, size, 0f, obstacleMask);

        if (hits == null || hits.Length == 0)
            return false;

        foreach (var hit in hits)
        {
            if (hit == null)
                continue;

            if (hit.gameObject == gameObject)
                continue;

            // IgluRoof keeps a trigger collider on the Stage layer solely so
            // explosions can target it. It is a visual stage prop, not a
            // navigation obstacle for any enemy derived from this controller.
            if (hit.GetComponentInParent<StageAssets.IgluRoofController>() != null)
                continue;

            return true;
        }

        return false;
    }

    protected bool HasBombAt(Vector2 tileCenter)
    {
        Vector2 size = Vector2.one * (tileSize * 0.8f);
        var hit = Physics2D.OverlapBox(tileCenter, size, 0f, bombLayerMask);
        return hit != null;
    }

    // Somebody put a bomb on the tile that this one was already entering: it walks back to where it came from.
    // To the closest tile it would jump onto the bomb, and into whoever stands there.
    bool BacksOff()
    {
        if (!QuickRooms.Active || direction == Vector2.zero || !HasBombAt(targetTile)) return false;
        Vector2 from = targetTile - direction * tileSize, gone = rb.position - from;
        float along = Vector2.Dot(gone, direction);
        if (along < 0.01f || along > tileSize || (gone - direction * along).sqrMagnitude > 0.01f || IsTileBlocked(from)) return false;
        isStuck = false;
        direction = -direction;
        UpdateSpriteDirection(direction);
        targetTile = from;
        return true;
    }

    protected void HandleBombAhead()
    {
        if (BacksOff()) return;
        SnapToGrid();

        Vector2 backwardDir = -direction;
        Vector2 backwardTile = rb.position + backwardDir * tileSize;

        if (!IsTileBlocked(backwardTile))
        {
            isStuck = false;
            direction = backwardDir;
            UpdateSpriteDirection(direction);
            targetTile = backwardTile;
            return;
        }

        var freeDirs = new List<Vector2>();

        foreach (var dir in Dirs)
        {
            if (dir == direction || dir == -direction)
                continue;

            Vector2 checkTile = rb.position + dir * tileSize;
            if (!IsTileBlocked(checkTile))
                freeDirs.Add(dir);
        }

        if (freeDirs.Count > 0)
        {
            isStuck = false;
            direction = freeDirs[Random.Range(0, freeDirs.Count)];
            UpdateSpriteDirection(direction);
            targetTile = rb.position + direction * tileSize;
        }
        else
        {
            targetTile = rb.position;

            if (activeSprite != null)
            {
                activeSprite.enabled = true;
                activeSprite.idle = false;
            }

            isStuck = true;
            stuckTimer = recheckStuckEverySeconds;
        }
    }

    protected void HandleBombCollisionOnContact()
    {
        HandleBombAhead();
    }

    protected void HandleEnemyCollision(EnemyMovementController otherEnemy)
    {
        if (otherEnemy == null)
            return;

        if (ShouldYieldEnemyCollision(otherEnemy))
            return;

        SnapToGrid();

        if (TryPickAnyFreeDirection(out var dir))
        {
            isStuck = false;
            direction = dir;
            UpdateSpriteDirection(direction);
            targetTile = rb.position + direction * tileSize;
        }
    }

    // Only one enemy should resolve the collision response for the pair.
    private bool ShouldYieldEnemyCollision(EnemyMovementController otherEnemy)
    {
        if (ReferenceEquals(this, otherEnemy))
            return true;

        int thisOrder = RuntimeHelpers.GetHashCode(this);
        int otherOrder = RuntimeHelpers.GetHashCode(otherEnemy);
        if (thisOrder != otherOrder)
            return thisOrder < otherOrder;

        return RuntimeHelpers.GetHashCode(gameObject) < RuntimeHelpers.GetHashCode(otherEnemy.gameObject);
    }

    protected virtual void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying || rb == null)
            return;

        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(
            rb.position + direction * tileSize,
            Vector2.one * (tileSize * 0.8f)
        );
    }

    protected void HandleStuck()
    {
        if (isDead || isInDamagedLoop)
        {
            isStuck = false;
            return;
        }

        if (activeSprite != null)
        {
            activeSprite.enabled = true;
            activeSprite.idle = false;
        }

        stuckTimer += Time.fixedDeltaTime;

        if (stuckTimer < recheckStuckEverySeconds)
            return;

        stuckTimer = 0f;

        if (TryPickAnyFreeDirection(out var newDir))
        {
            isStuck = false;
            direction = newDir;
            UpdateSpriteDirection(direction);
            targetTile = rb.position + direction * tileSize;
        }
        else
        {
            targetTile = rb.position;

            if (activeSprite != null)
            {
                activeSprite.enabled = true;
                activeSprite.idle = false;
            }
        }
    }

    protected bool TryPickAnyFreeDirection(out Vector2 chosenDir)
    {
        var freeDirs = new List<Vector2>();

        foreach (var dir in Dirs)
        {
            Vector2 checkTile = rb.position + dir * tileSize;
            if (!IsTileBlocked(checkTile))
                freeDirs.Add(dir);
        }

        if (freeDirs.Count == 0)
        {
            chosenDir = Vector2.zero;
            return false;
        }

        chosenDir = freeDirs[Random.Range(0, freeDirs.Count)];
        return true;
    }

    public void KillByExplosion()
    {
        Kill();
    }

    public bool IsDamagedVisualActive => isInDamagedLoop;
}
