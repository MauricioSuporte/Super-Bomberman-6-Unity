using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Destructible : MonoBehaviour
{
    public float destructionTime = 0.5f;

    // A Pierce + Full Fire blast breaks dozens of blocks in one frame. Instantiating and
    // later destroying each break animation was a visible hitch on weak handhelds, so the
    // instances are reused per prefab. OnEnable restarts AnimatedSpriteRenderer from frame 0.
    static readonly Dictionary<Destructible, Stack<Destructible>> Pools = new();
    Destructible poolPrefab;
    AnimatedSpriteRenderer breakAnimation;

    // Inactive parent for break animations cloned ahead of time, one per scene.
    static Transform idleHolder;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPools() => Pools.Clear();

    /// <summary>
    /// Clones break animations while a stage loads, inactive, so the first wide blast reuses
    /// them instead of instantiating one per broken block (~1 ms each on RK3326).
    /// </summary>
    public static void Prewarm(Destructible prefab, int count)
    {
        if (prefab == null || Assets.Scripts.Netcode.NetSync.IsOnline)
            return;

        if (!Pools.TryGetValue(prefab, out var pool))
            Pools[prefab] = pool = new Stack<Destructible>(count);

        // Drop the instances the previous scene destroyed.
        var kept = new List<Destructible>(pool.Count);
        foreach (var pooled in pool)
            if (pooled != null) kept.Add(pooled);
        pool.Clear();
        for (int i = kept.Count - 1; i >= 0; i--)
            pool.Push(kept[i]);

        if (idleHolder == null)
        {
            var holder = new GameObject("Destructible idle");
            holder.SetActive(false);
            idleHolder = holder.transform;
        }

        while (pool.Count < count)
        {
            Destructible created = Instantiate(prefab, idleHolder, false);
            created.gameObject.SetActive(false);
            created.poolPrefab = prefab;
            pool.Push(created);
        }
    }

    /// <summary>Shows the break animation of <paramref name="prefab"/> at a position, reusing a finished one.</summary>
    public static Destructible Spawn(Destructible prefab, Vector3 position, Transform parent)
    {
        if (prefab == null)
            return null;

        // Online, co-op presentation replicates each break renderer by identity; a reused
        // instance coming back with the same identity was not shown again on clients, so
        // online sessions keep one new instance per break, as before pooling.
        bool online = Assets.Scripts.Netcode.NetSync.IsOnline;
        if (!online && Pools.TryGetValue(prefab, out var pool))
        {
            while (pool.Count > 0)
            {
                Destructible reused = pool.Pop();
                // Destroyed with its scene, or by sudden death while it played.
                if (reused == null)
                    continue;

                Transform target = reused.transform;
                if (target.parent != parent)
                    target.SetParent(parent, false);
                target.SetPositionAndRotation(position, Quaternion.identity);
                // The animation keeps the position it first played at as its base; without
                // this the break showed up again over a block broken earlier.
                if (reused.breakAnimation != null || reused.TryGetComponent(out reused.breakAnimation))
                    reused.breakAnimation.RebaseVisualPosition();
                reused.gameObject.SetActive(true);
                return reused;
            }
        }

        Destructible created = parent != null
            ? Instantiate(prefab, position, Quaternion.identity, parent)
            : Instantiate(prefab, position, Quaternion.identity);
        if (!online)
            created.poolPrefab = prefab;
        return created;
    }

    void OnEnable()
    {
        ComSceneObjects<Destructible>.Register(this);
        // A new instance gets its prefab after Instantiate returns; Start schedules that one.
        if (poolPrefab != null)
            ScheduleRelease();
    }

    void OnDisable()
    {
        releaseScheduled = false;
        ComSceneObjects<Destructible>.Unregister(this);
    }

    private void Start()
    {
        // Placed in a scene or instantiated directly: keep the original lifetime.
        if (poolPrefab == null)
            Destroy(gameObject, destructionTime);
        else
            ScheduleRelease();
    }

    bool releaseScheduled;

    void ScheduleRelease()
    {
        if (releaseScheduled)
            return;
        releaseScheduled = true;
        StartCoroutine(ReleaseAfterAnimation());
    }

    IEnumerator ReleaseAfterAnimation()
    {
        // Same scaled clock as Destroy(gameObject, destructionTime).
        yield return new WaitForSeconds(destructionTime);
        gameObject.SetActive(false);
        if (!Pools.TryGetValue(poolPrefab, out var pool))
            Pools[poolPrefab] = pool = new Stack<Destructible>(16);
        pool.Push(this);
    }
}
