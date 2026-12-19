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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPools() => Pools.Clear();

    /// <summary>Shows the break animation of <paramref name="prefab"/> at a position, reusing a finished one.</summary>
    public static Destructible Spawn(Destructible prefab, Vector3 position, Transform parent)
    {
        if (prefab == null)
            return null;

        if (Pools.TryGetValue(prefab, out var pool))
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
                reused.gameObject.SetActive(true);
                return reused;
            }
        }

        Destructible created = parent != null
            ? Instantiate(prefab, position, Quaternion.identity, parent)
            : Instantiate(prefab, position, Quaternion.identity);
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
