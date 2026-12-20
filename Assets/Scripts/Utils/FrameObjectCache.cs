using System.Collections.Generic;
using UnityEngine;

// Every enemy, hazard and controller that looks for players called
// FindObjectsByType<MovementController>() on its own, often every frame: with many
// enemies those scans of the whole scene added up to milliseconds per frame on
// handheld devices. Objects are only destroyed at the end of a frame, so one scan per
// frame gives every caller the same array it would have found itself. Types that call
// Invalidate from OnEnable and OnDisable keep it exact when an object is created,
// activated, deactivated or destroyed during the frame. Callers must not modify the array.
// Outside Play Mode (edit-mode tests) Time.frameCount does not advance, so the scene
// is always searched directly there.
public static class FrameObjectCache<T> where T : Object
{
    static T[] active;
    static int activeFrame = -1;
    static T any;
    static int anyFrame = -1;
    // Types that Track every instance from Awake to OnDestroy skip the scene search:
    // FindObjectsByType returns the instances on active GameObjects, enabled or not,
    // which is the tracked set filtered by activeInHierarchy. Destroyed entries drop out
    // as they are met, so the set needs no reset between scenes or Play Mode sessions.
    static readonly List<T> tracked = new();
    static readonly List<T> scratch = new();
    static bool tracking;

    public static void Track(T item)
    {
        tracking = true;
        if (item != null && !tracked.Contains(item))
            tracked.Add(item);
        active = null;
    }

    public static void Untrack(T item)
    {
        tracked.Remove(item);
        active = null;
    }

    public static void Invalidate()
    {
        active = null;
        anyFrame = -1;
    }

    // FindAnyObjectByType<T>() with the same per-frame sharing.
    public static T Any()
    {
        if (!Application.isPlaying)
            return Object.FindAnyObjectByType<T>();

        int frame = Time.frameCount;
        if (anyFrame != frame)
        {
            any = Object.FindAnyObjectByType<T>();
            anyFrame = frame;
        }

        return any;
    }

    /// <summary>
    /// FindAnyObjectByType&lt;T&gt;() for a type that Tracks every instance from Awake to
    /// OnDestroy, without searching the scene: a type that is absent costs nothing.
    /// </summary>
    public static T AnyTracked()
    {
        if (!Application.isPlaying)
            return Object.FindAnyObjectByType<T>();

        for (int i = 0; i < tracked.Count; i++)
        {
            T item = tracked[i];
            if (item == null)
            {
                tracked.RemoveAt(i--);
                continue;
            }
            if (item is Component component && component.gameObject.activeInHierarchy)
                return item;
        }
        return null;
    }

    public static T[] Active()
    {
        if (!Application.isPlaying)
            return Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);

        int frame = Time.frameCount;
        if (active == null || activeFrame != frame)
        {
            active = tracking ? CollectTracked(active) : Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);
            activeFrame = frame;
        }

        return active;
    }

    static T[] CollectTracked(T[] previous)
    {
        scratch.Clear();
        for (int i = tracked.Count - 1; i >= 0; i--)
        {
            T item = tracked[i];
            if (item == null)
            {
                tracked.RemoveAt(i);
                continue;
            }
            if (item is Component component && component.gameObject.activeInHierarchy)
                scratch.Add(item);
        }
        scratch.Reverse();

        // Same members as last frame: hand out the same array instead of a new one.
        if (previous != null && previous.Length == scratch.Count)
        {
            bool same = true;
            for (int i = 0; i < previous.Length && same; i++)
                same = ReferenceEquals(previous[i], scratch[i]);
            if (same)
                return previous;
        }
        return scratch.ToArray();
    }
}
