using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BombExplosion : MonoBehaviour
{
    private static readonly Dictionary<BombExplosion, Stack<BombExplosion>> Pools = new();
    // The pool size the armed bombs may need.
    private static readonly Dictionary<BombExplosion, int> Wanted = new();
    private static PoolGrower grower;
    // Inactive parent for new pool instances, one per scene.
    private static Transform idleHolder;
    // Instantiating costs ~1 ms per part on RK3326, so the fuse-time growth keeps to this.
    private const double GrowBudgetMilliseconds = 0.6;
    private const string SharedSheetSpritesPath = "Sprites/BombItems/Itens";
    private const int DefaultSortingOrder = 3;
    private static Sprite[] pierceStartSprites;
    private static Sprite[] pierceMiddleSprites;
    private static Sprite[] pierceEndSprites;
    private static Sprite[] cherryStartSprites;
    private static Sprite[] cherryMiddleSprites;
    private static Sprite[] cherryEndSprites;
    private static bool pierceSpritesPreloaded;

    public AnimatedSpriteRenderer start;
    public AnimatedSpriteRenderer middle;
    public AnimatedSpriteRenderer end;

    public enum ExplosionPart { Start, Middle, End }

    public ExplosionPart CurrentPart { get; private set; }
    public Vector2 Origin { get; private set; }
    public BombController Owner { get; private set; }
    public int OwnerPlayerId { get; private set; }
    public RogueBlast Blast { get; set; } // Only in the roguelike mode.
    public bool IsRevengeBomb { get; private set; }

    private Coroutine playRoutine;
    // Scaled time at which ReleaseClock returns this part to the pool; negative when idle.
    // A Full Fire blast plays ~150 parts at once and a coroutine per part was a measurable
    // share of the detonation frame on RK3326.
    private float releaseAt = -1f;
    // A released part stays active with its body out of the simulation and its renderers
    // off. Reactivating the GameObject rebuilt the physics body of every part of a blast,
    // the largest share of a Full Fire detonation frame on RK3326.
    private Rigidbody2D body;
    private bool parked;

    /// <summary>True while the part plays; false once released to the pool.</summary>
    public bool IsLive => !isReleased && isActiveAndEnabled;
    private bool onReleaseClock;
    private static readonly List<BombExplosion> Timed = new();
    private static ReleaseClock releaseClock;
    private BombExplosion poolPrefab;
    private bool pooledInstance;
    private bool isReleased;
    private bool usePierceSprites;
    private bool useCherrySprites;
    private bool defaultSpritesCaptured;
    private Sprite defaultStartIdle;
    private Sprite[] defaultStartAnimation;
    private Sprite defaultMiddleIdle;
    private Sprite[] defaultMiddleAnimation;
    private Sprite defaultEndIdle;
    private Sprite[] defaultEndAnimation;
    private SpriteRenderer[] cachedSpriteRenderers;
    private Collider2D[] cachedColliders;
    private bool[] defaultColliderEnabledStates;

    public static BombExplosion Spawn(BombExplosion prefab, Vector2 position, Quaternion rotation)
    {
        if (prefab == null)
            return null;

        if (!Pools.TryGetValue(prefab, out var pool))
        {
            pool = new Stack<BombExplosion>(32);
            Pools[prefab] = pool;
        }

        while (pool.Count > 0)
        {
            var instance = pool.Pop();
            if (instance == null)
                continue;

            instance.PrepareForSpawn(position, rotation);
            return instance;
        }

        var created = CreateIdle(prefab);
        created.PrepareForSpawn(position, rotation);
        return created;
    }

    /// <summary>
    /// Clones the prefab under an inactive parent and leaves it inactive: no Awake, no
    /// physics body and no renderer registration until its first spawn activates it.
    /// </summary>
    private static BombExplosion CreateIdle(BombExplosion prefab)
    {
        if (idleHolder == null)
        {
            var holder = new GameObject("BombExplosion idle");
            holder.SetActive(false);
            idleHolder = holder.transform;
        }

        var created = Instantiate(prefab, idleHolder, false);
        created.gameObject.SetActive(false);
        created.poolPrefab = prefab;
        created.pooledInstance = true;
        return created;
    }

    /// <summary>
    /// Runs the first activation (Awake, physics body) now and parks the part, so the blast
    /// frame that spawns it only switches its body and renderers on.
    /// </summary>
    private BombExplosion WakeParked()
    {
        if (body == null)
            TryGetComponent(out body);
        if (body == null)
            return this;

        transform.SetParent(null, false);
        isReleased = true;
        body.simulated = false;
        gameObject.SetActive(true);
        ResetRenderers();
        ComSceneObjects<BombExplosion>.Unregister(this);
        parked = true;
        return this;
    }

    private static void PushIdle(BombExplosion prefab, BombExplosion instance)
    {
        if (!Pools.TryGetValue(prefab, out var pool))
            Pools[prefab] = pool = new Stack<BombExplosion>(32);
        instance.isReleased = true;
        pool.Push(instance);
    }

    // Instances of a prefab still alive: idle in the pool or playing. Counted, not tracked,
    // because a clone that was never active gets no OnDestroy when its scene unloads.
    private static int CountAlive(BombExplosion prefab)
    {
        int alive = 0;
        if (Pools.TryGetValue(prefab, out var pool))
            foreach (var pooled in pool)
                if (pooled != null && pooled.isReleased) alive++;
        foreach (var playing in ComSceneObjects<BombExplosion>.Get())
            if (playing != null && playing.poolPrefab == prefab) alive++;
        return alive;
    }

    /// <summary>
    /// Grows the pool towards <paramref name="total"/> instances a few per frame. Bombs call
    /// this while their fuse burns: a Pierce + Full Fire blast spawns up to 37 parts in its
    /// own frame, and instantiating them there was a long hitch on weak handhelds.
    /// </summary>
    public static void ReserveWhileFusing(BombExplosion prefab, int total)
    {
        if (prefab == null || total <= 0)
            return;

        Wanted.TryGetValue(prefab, out int wanted);
        if (total <= wanted)
            return;

        Wanted[prefab] = total;
        if (grower == null)
            grower = new GameObject("BombExplosion pool").AddComponent<PoolGrower>();
    }

    private sealed class PoolGrower : MonoBehaviour
    {
        private readonly List<BombExplosion> done = new();

        private void Update()
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            long budget = (long)(GrowBudgetMilliseconds * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            bool outOfTime = false;
            foreach (var pair in Wanted)
            {
                int alive = pair.Key != null ? CountAlive(pair.Key) : 0;
                if (pair.Key == null || alive >= pair.Value)
                {
                    done.Add(pair.Key);
                    continue;
                }

                // At least one per frame, then only while the budget lasts.
                do
                {
                    PushIdle(pair.Key, CreateIdle(pair.Key).WakeParked());
                    alive++;
                    outOfTime = System.Diagnostics.Stopwatch.GetTimestamp() - started >= budget;
                }
                while (!outOfTime && alive < pair.Value);
                if (outOfTime)
                    break;
            }

            foreach (var prefab in done)
                Wanted.Remove(prefab);
            done.Clear();
        }

        private void OnDestroy()
        {
            // The scene that owned the pooled instances is unloading.
            if (grower == this)
            {
                grower = null;
                Wanted.Clear();
            }
        }
    }

    /// <summary>Fills the visual pool while the scene loads, so a chain reaction never instantiates.</summary>
    public static void Prewarm(BombExplosion prefab, int count)
    {
        if (prefab == null)
            return;

        // Drop the instances the previous scene destroyed.
        if (Pools.TryGetValue(prefab, out var pool) && pool.Count > 0)
        {
            var kept = new List<BombExplosion>(pool.Count);
            foreach (var pooled in pool)
                if (pooled != null) kept.Add(pooled);
            pool.Clear();
            for (int i = kept.Count - 1; i >= 0; i--)
                pool.Push(kept[i]);
        }

        for (int alive = CountAlive(prefab); alive < count; alive++)
            PushIdle(prefab, CreateIdle(prefab).WakeParked());
    }

    public static void PreloadPierceSprites()
    {
        if (pierceSpritesPreloaded)
            return;

        // One load of the shared sheet: it holds every item and explosion sprite.
        Sprite[] allSprites = Resources.LoadAll<Sprite>(SharedSheetSpritesPath);
        pierceStartSprites = LoadStrengths(allSprites, "PierceExplosionStart", BlastFrames);
        pierceMiddleSprites = LoadStrengths(allSprites, "PierceExplosionMiddle", BlastFrames);
        pierceEndSprites = LoadStrengths(allSprites, "PierceExplosionEnd", BlastFrames);
        cherryStartSprites = LoadStrengths(allSprites, "CherryExplosionStart", CherryFrames);
        cherryMiddleSprites = LoadStrengths(allSprites, "CherryExplosionMiddle", CherryFrames);
        cherryEndSprites = LoadStrengths(allSprites, "CherryExplosionEnd", CherryFrames);
        pierceSpritesPreloaded = true;
    }

    public void SetOrigin(Vector2 origin) => Origin = origin;
    public void SetSource(BombController owner, int ownerPlayerId, bool isRevengeBomb)
    {
        Owner = owner;
        OwnerPlayerId = ownerPlayerId;
        IsRevengeBomb = isRevengeBomb;
    }

    void OnEnable() => ComSceneObjects<BombExplosion>.Register(this);

    void OnDisable() => ComSceneObjects<BombExplosion>.Unregister(this);

    void Awake()
    {
        CaptureDefaultSprites();
    }

    private void SetPart(ExplosionPart part)
    {
        switch (part)
        {
            case ExplosionPart.Start: SetStart(); break;
            case ExplosionPart.Middle: SetMiddle(); break;
            case ExplosionPart.End: SetEnd(); break;
        }
    }

    public void SetStart() => SetRenderer(start, ExplosionPart.Start);
    public void SetMiddle() => SetRenderer(middle, ExplosionPart.Middle);
    public void SetEnd() => SetRenderer(end, ExplosionPart.End);

    public void UpgradeToMiddleIfNeeded()
    {
        if (CurrentPart == ExplosionPart.End) SetMiddle();
    }

    void SetRenderer(AnimatedSpriteRenderer renderer, ExplosionPart part)
    {
        ApplySpriteSet(renderer, part);

        if (start != null) start.enabled = renderer == start;
        if (middle != null) middle.enabled = renderer == middle;
        if (end != null) end.enabled = renderer == end;
        CurrentPart = part;
    }

    private void PrepareForSpawn(Vector2 position, Quaternion rotation)
    {
        Blast = RogueCombat.Hostile ? new RogueBlast { hostile = true } : null;
        transform.SetParent(null, true);
        transform.SetPositionAndRotation(position, rotation);
        Origin = position;
        Owner = null;
        OwnerPlayerId = 0;
        IsRevengeBomb = false;
        usePierceSprites = false;
        useCherrySprites = false;
        isReleased = false;
        RestoreDefaultSortingOrder();
        ResetRenderers();
        RestoreDefaultColliderStates();

        if (parked)
        {
            parked = false;
            // Queries in this same frame must find the part where it now is.
            body.position = position;
            body.rotation = rotation.eulerAngles.z;
            body.simulated = true;
            ComSceneObjects<BombExplosion>.Register(this);
        }
        else if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
    }

    private void ResetRenderers()
    {
        if (start != null) start.enabled = false;
        if (middle != null) middle.enabled = false;
        if (end != null) end.enabled = false;
    }

    private void RestoreDefaultSortingOrder()
    {
        if (cachedSpriteRenderers == null)
            cachedSpriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);

        for (int i = 0; i < cachedSpriteRenderers.Length; i++)
        {
            if (cachedSpriteRenderers[i] != null)
                cachedSpriteRenderers[i].sortingOrder = DefaultSortingOrder;
        }
    }

    private void Release()
    {
        if (isReleased)
            return;

        if (Owner != null) Owner.RecordExpiredSuitFlame(transform.position);
        isReleased = true;
        playRoutine = null;
        releaseAt = -1f;
        ResetRenderers();

        if (!pooledInstance || poolPrefab == null)
        {
            Destroy(gameObject);
            return;
        }

        if (!Pools.TryGetValue(poolPrefab, out var pool))
        {
            pool = new Stack<BombExplosion>(32);
            Pools[poolPrefab] = pool;
        }

        if (body == null)
            TryGetComponent(out body);
        if (body != null && gameObject.activeInHierarchy)
        {
            // What deactivating did, without destroying the physics body.
            StopAllCoroutines();
            body.simulated = false;
            ComSceneObjects<BombExplosion>.Unregister(this);
            parked = true;
        }
        else
        {
            gameObject.SetActive(false);
        }
        pool.Push(this);
    }

    public void SetDirection(Vector2 direction)
    {
        float angle = Mathf.Atan2(direction.y, direction.x);
        transform.rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.forward);
    }

    public void DestroyAfter(float seconds)
    {
        if (seconds <= 0f)
        {
            Release();
            return;
        }

        StopTimers();
        ReleaseAfter(seconds);
    }

    private void StopTimers()
    {
        if (playRoutine != null)
            StopCoroutine(playRoutine);
        playRoutine = null;
        releaseAt = -1f;
    }

    private void ReleaseAfter(float seconds)
    {
        releaseAt = Time.time + seconds;
        if (!onReleaseClock)
        {
            onReleaseClock = true;
            Timed.Add(this);
        }
        if (releaseClock == null)
            releaseClock = new GameObject("BombExplosion clock").AddComponent<ReleaseClock>();
    }

    // Releases due parts in one Update, as WaitForSeconds would have on the same clock.
    private sealed class ReleaseClock : MonoBehaviour
    {
        private void Update()
        {
            float now = Time.time;
            for (int i = Timed.Count - 1; i >= 0; i--)
            {
                BombExplosion part = Timed[i];
                bool keep = part != null && part.releaseAt >= 0f && !part.isReleased;
                if (keep && now < part.releaseAt)
                    continue;

                int last = Timed.Count - 1;
                Timed[i] = Timed[last];
                Timed.RemoveAt(last);
                if (part == null)
                    continue;
                part.onReleaseClock = false;
                if (keep)
                    part.Release();
            }
        }

        private void OnDestroy()
        {
            if (releaseClock != this)
                return;
            releaseClock = null;
            // Parts still listed belong to the scene being unloaded.
            foreach (BombExplosion part in Timed)
                if (part != null) part.onReleaseClock = false;
            Timed.Clear();
        }
    }

    public void Play(ExplosionPart part, Vector2 direction, float delay, float duration, Vector2 origin, bool usePierceSprites = false, bool useCherrySprites = false)
    {
        StopTimers();

        this.usePierceSprites = usePierceSprites;
        this.useCherrySprites = useCherrySprites;
        SetOrigin(origin);
        SetDirection(direction);
        if (delay > 0f)
        {
            playRoutine = StartCoroutine(PlayRoutine(part, delay, duration));
            return;
        }

        // What PlayRoutine does without a delay, minus the coroutine.
        ResetRenderers();
        SetPart(part);
        if (duration <= 0f)
            Release();
        else
            ReleaseAfter(duration);
    }

    public void SetCollisionEnabled(bool enabled)
    {
        EnsureColliderCache();

        if (cachedColliders == null)
            return;

        for (int i = 0; i < cachedColliders.Length; i++)
        {
            if (cachedColliders[i] != null)
                cachedColliders[i].enabled = enabled && defaultColliderEnabledStates[i];
        }
    }

    public void PlayDamageOnly(float duration, Vector2 origin)
    {
        StopTimers();

        SetOrigin(origin);
        CurrentPart = ExplosionPart.Middle;
        ResetRenderers();

        if (duration <= 0f)
        {
            Release();
            return;
        }

        ReleaseAfter(duration);
    }

    private void CaptureDefaultSprites()
    {
        if (defaultSpritesCaptured)
            return;

        defaultSpritesCaptured = true;
        CaptureRendererSprites(start, out defaultStartIdle, out defaultStartAnimation);
        CaptureRendererSprites(middle, out defaultMiddleIdle, out defaultMiddleAnimation);
        CaptureRendererSprites(end, out defaultEndIdle, out defaultEndAnimation);
    }

    private void EnsureColliderCache()
    {
        if (cachedColliders != null && defaultColliderEnabledStates != null)
            return;

        cachedColliders = GetComponentsInChildren<Collider2D>(true);
        defaultColliderEnabledStates = new bool[cachedColliders.Length];

        for (int i = 0; i < cachedColliders.Length; i++)
            defaultColliderEnabledStates[i] = cachedColliders[i] != null && cachedColliders[i].enabled;
    }

    private void RestoreDefaultColliderStates()
    {
        EnsureColliderCache();

        if (cachedColliders == null)
            return;

        for (int i = 0; i < cachedColliders.Length; i++)
        {
            if (cachedColliders[i] != null)
                cachedColliders[i].enabled = defaultColliderEnabledStates[i];
        }
    }

    private static void CaptureRendererSprites(AnimatedSpriteRenderer renderer, out Sprite idle, out Sprite[] animation)
    {
        idle = renderer != null ? renderer.idleSprite : null;
        animation = renderer != null ? renderer.animationSprite : null;
    }

    private void ApplySpriteSet(AnimatedSpriteRenderer renderer, ExplosionPart part)
    {
        if (renderer == null)
            return;

        CaptureDefaultSprites();

        Sprite idle;
        Sprite[] animation;

        if ((useCherrySprites || usePierceSprites) && TryGetSheetSprites(part, useCherrySprites, out var sheetSprites))
        {
            idle = sheetSprites[0];
            animation = sheetSprites;
        }
        else
        {
            GetDefaultSprites(part, out idle, out animation);
        }

        renderer.idleSprite = idle;
        renderer.animationSprite = animation;
        renderer.RefreshFrame();
    }

    private void GetDefaultSprites(ExplosionPart part, out Sprite idle, out Sprite[] animation)
    {
        switch (part)
        {
            case ExplosionPart.Start:
                idle = defaultStartIdle;
                animation = defaultStartAnimation;
                break;
            case ExplosionPart.Middle:
                idle = defaultMiddleIdle;
                animation = defaultMiddleAnimation;
                break;
            default:
                idle = defaultEndIdle;
                animation = defaultEndAnimation;
                break;
        }
    }

    private static bool TryGetSheetSprites(ExplosionPart part, bool cherry, out Sprite[] sprites)
    {
        PreloadPierceSprites();

        sprites = part switch
        {
            ExplosionPart.Start => cherry ? cherryStartSprites : pierceStartSprites,
            ExplosionPart.Middle => cherry ? cherryMiddleSprites : pierceMiddleSprites,
            ExplosionPart.End => cherry ? cherryEndSprites : pierceEndSprites,
            _ => null
        };

        return sprites != null && sprites.Length > 0;
    }

    // Weak, medium, strong and maximum fire, one after the other. The cherry fire lasts longer: it swells three times before it goes out.
    private static readonly int[] BlastFrames = { 0, 1, 2, 3, 3, 2, 1, 0 };
    private static readonly int[] CherryFrames = { 0, 1, 2, 3, 3, 2, 3, 3, 2, 3, 3, 2, 1, 0 };

    private static Sprite[] LoadStrengths(Sprite[] allSprites, string prefix, int[] order)
    {
        if (allSprites == null || allSprites.Length == 0)
            return null;

        Sprite[] strengths = new Sprite[4];
        for (int i = 0; i < strengths.Length; i++)
        {
            string spriteName = prefix + GetExplosionStrengthName(i);
            strengths[i] = Array.Find(allSprites, sprite => sprite != null && sprite.name == spriteName);
            if (strengths[i] == null)
                return null;
        }

        return Array.ConvertAll(order, strength => strengths[strength]);
    }

    private static string GetExplosionStrengthName(int index)
    {
        return index switch
        {
            0 => "Weak",
            1 => "Medium",
            2 => "Strong",
            3 => "Maximum",
            _ => string.Empty
        };
    }

    IEnumerator PlayRoutine(ExplosionPart part, float delay, float duration)
    {
        ResetRenderers();

        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        SetPart(part);

        if (duration <= 0f)
        {
            playRoutine = null;
            Release();
            yield break;
        }

        yield return new WaitForSeconds(duration);

        playRoutine = null;
        Release();
    }
}
