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

    public static T[] Active()
    {
        if (!Application.isPlaying)
            return Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);

        int frame = Time.frameCount;
        if (active == null || activeFrame != frame)
        {
            active = Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);
            activeFrame = frame;
        }

        return active;
    }
}
