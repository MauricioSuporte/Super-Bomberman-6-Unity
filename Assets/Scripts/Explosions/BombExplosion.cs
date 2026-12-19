using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BombExplosion : MonoBehaviour
{
    private static readonly Dictionary<BombExplosion, Stack<BombExplosion>> Pools = new();
    // Live pooled instances (in use or idle) and the size the armed bombs may need.
    private static readonly Dictionary<BombExplosion, int> Created = new();
    private static readonly Dictionary<BombExplosion, int> Wanted = new();
    private static PoolGrower grower;
    private const int GrowPerFrame = 3;
    private const string SharedSheetSpritesPath = "Sprites/BombItems/Itens";
    private const int DefaultSortingOrder = 3;
    private static Sprite[] pierceStartSprites;
    private static Sprite[] pierceMiddleSprites;
    private static Sprite[] pierceEndSprites;
    private static bool pierceSpritesPreloaded;

    public AnimatedSpriteRenderer start;
    public AnimatedSpriteRenderer middle;
    public AnimatedSpriteRenderer end;

    public enum ExplosionPart { Start, Middle, End }

    public ExplosionPart CurrentPart { get; private set; }
    public Vector2 Origin { get; private set; }
    public BombController Owner { get; private set; }
    public int OwnerPlayerId { get; private set; }
    public bool IsRevengeBomb { get; private set; }

    private Coroutine playRoutine;
    private BombExplosion poolPrefab;
    private bool pooledInstance;
    private bool isReleased;
    private bool usePierceSprites;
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

        var created = CreatePooled(prefab, position, rotation);
        created.PrepareForSpawn(position, rotation);
        return created;
    }

    private static BombExplosion CreatePooled(BombExplosion prefab, Vector3 position, Quaternion rotation)
    {
        var created = Instantiate(prefab, position, rotation);
        created.poolPrefab = prefab;
        created.pooledInstance = true;
        Created.TryGetValue(prefab, out int count);
        Created[prefab] = count + 1;
        return created;
    }

    private void OnDestroy()
    {
        if (pooledInstance && poolPrefab != null && Created.TryGetValue(poolPrefab, out int count))
            Created[poolPrefab] = Mathf.Max(0, count - 1);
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
            int budget = GrowPerFrame;
            foreach (var pair in Wanted)
            {
                Created.TryGetValue(pair.Key, out int created);
                if (pair.Key == null || created >= pair.Value)
                {
                    done.Add(pair.Key);
                    continue;
                }

                for (; budget > 0 && created < pair.Value; budget--, created++)
                {
                    var instance = CreatePooled(pair.Key, new Vector3(0f, -1000f, 0f), Quaternion.identity);
                    instance.PrepareForSpawn(new Vector2(0f, -1000f), Quaternion.identity);
                    instance.Release();
                }
                if (budget == 0)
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

        if (!Pools.TryGetValue(prefab, out var pool))
            Pools[prefab] = pool = new Stack<BombExplosion>(count);

        // Pooled instances of the previous scene were destroyed with it.
        int alive = 0;
        foreach (var pooled in pool)
            if (pooled != null) alive++;
        if (alive == 0)
            pool.Clear();

        for (; alive < count; alive++)
        {
            var created = CreatePooled(prefab, new Vector3(0f, -1000f, 0f), Quaternion.identity);
            created.PrepareForSpawn(new Vector2(0f, -1000f), Quaternion.identity);
            created.Release();
        }
    }

    public static void PreloadPierceSprites()
    {
        if (pierceSpritesPreloaded)
            return;

        // One load of the shared sheet: it holds every item and explosion sprite.
        Sprite[] allSprites = Resources.LoadAll<Sprite>(SharedSheetSpritesPath);
        pierceStartSprites = LoadPierceSprites(allSprites, "Start");
        pierceMiddleSprites = LoadPierceSprites(allSprites, "Middle");
        pierceEndSprites = LoadPierceSprites(allSprites, "End");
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

    public void SetStart() => SetRenderer(start, ExplosionPart.Start);
    public void SetMiddle() => SetRenderer(middle, ExplosionPart.Middle);
    public void SetEnd() => SetRenderer(end, ExplosionPart.End);

    public void UpgradeToMiddleIfNeeded()
    {
        if (CurrentPart == ExplosionPart.End) SetMiddle();
    }

    void SetRenderer(AnimatedSpriteRenderer renderer, ExplosionPart part)
    {
        ApplySpriteSet(renderer, part, usePierceSprites);

        if (start != null) start.enabled = renderer == start;
        if (middle != null) middle.enabled = renderer == middle;
        if (end != null) end.enabled = renderer == end;
        CurrentPart = part;
    }

    private void PrepareForSpawn(Vector2 position, Quaternion rotation)
    {
        transform.SetParent(null, true);
        transform.SetPositionAndRotation(position, rotation);
        Origin = position;
        Owner = null;
        OwnerPlayerId = 0;
        IsRevengeBomb = false;
        usePierceSprites = false;
        isReleased = false;
        RestoreDefaultSortingOrder();
        ResetRenderers();
        RestoreDefaultColliderStates();

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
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

        gameObject.SetActive(false);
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

        if (playRoutine != null)
            StopCoroutine(playRoutine);

        playRoutine = StartCoroutine(DestroyRoutine(seconds));
    }

    public void Play(ExplosionPart part, Vector2 direction, float delay, float duration, Vector2 origin, bool usePierceSprites = false)
    {
        if (playRoutine != null)
            StopCoroutine(playRoutine);

        this.usePierceSprites = usePierceSprites;
        SetOrigin(origin);
        SetDirection(direction);
        playRoutine = StartCoroutine(PlayRoutine(part, delay, duration));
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
        if (playRoutine != null)
            StopCoroutine(playRoutine);

        SetOrigin(origin);
        CurrentPart = ExplosionPart.Middle;
        ResetRenderers();

        if (duration <= 0f)
        {
            playRoutine = null;
            Release();
            return;
        }

        playRoutine = StartCoroutine(DestroyRoutine(duration));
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

    private void ApplySpriteSet(AnimatedSpriteRenderer renderer, ExplosionPart part, bool pierce)
    {
        if (renderer == null)
            return;

        CaptureDefaultSprites();

        Sprite idle;
        Sprite[] animation;

        if (pierce && TryGetPierceSprites(part, out var pierceSprites))
        {
            idle = pierceSprites[0];
            animation = pierceSprites;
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

    private static bool TryGetPierceSprites(ExplosionPart part, out Sprite[] sprites)
    {
        PreloadPierceSprites();

        sprites = part switch
        {
            ExplosionPart.Start => pierceStartSprites,
            ExplosionPart.Middle => pierceMiddleSprites,
            ExplosionPart.End => pierceEndSprites,
            _ => null
        };

        return sprites != null && sprites.Length > 0;
    }

    private static Sprite[] LoadPierceSprites(Sprite[] allSprites, string partName)
    {
        if (allSprites == null || allSprites.Length == 0)
            return null;

        Sprite[] strengths = new Sprite[4];
        for (int i = 0; i < strengths.Length; i++)
        {
            string spriteName = $"PierceExplosion{partName}{GetExplosionStrengthName(i)}";
            strengths[i] = Array.Find(allSprites, sprite => sprite != null && sprite.name == spriteName);
            if (strengths[i] == null)
                return null;
        }

        return new[]
        {
            strengths[0], strengths[1], strengths[2], strengths[3],
            strengths[3], strengths[2], strengths[1], strengths[0]
        };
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

        switch (part)
        {
            case ExplosionPart.Start: SetStart(); break;
            case ExplosionPart.Middle: SetMiddle(); break;
            case ExplosionPart.End: SetEnd(); break;
        }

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

    private IEnumerator DestroyRoutine(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        playRoutine = null;
        Release();
    }
}
