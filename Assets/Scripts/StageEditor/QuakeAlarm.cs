using System.Collections.Generic;
using UnityEngine;

// While the ground shakes every bomb on the floor blinks red, faster and faster, because the quake will set off all of them.
// The server blinks its own bombs. Their colour already travels with their animation, so the clients see the same.
public sealed class QuakeAlarm : MonoBehaviour
{
    const float SlowBlinks = 2.5f, FastBlinks = 6f; // Per second, at the beginning and at the end.

    readonly Dictionary<Bomb, (SpriteRenderer body, Color usual)> tinted = new();
    float left, total;

    public static void Ring(float seconds)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        var alarm = new GameObject("Quake alarm").AddComponent<QuakeAlarm>();
        alarm.left = alarm.total = seconds;
    }

    // It begins and ends red, so the last thing to see is the warning.
    public static bool Red(float left, float total)
    {
        left = Mathf.Clamp(left, 0f, total);
        float blinks = FastBlinks * left - (FastBlinks - SlowBlinks) * left * left / (2f * total);
        return Mathf.Repeat(blinks, 1f) < 0.5f;
    }

    void LateUpdate()
    {
        left -= Time.deltaTime;
        if (left <= 0f) { Destroy(gameObject); return; }
        bool red = Red(left, total);
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (!bomb || bomb.HasExploded || bomb.SinkVisualActive) continue;
            if (!tinted.TryGetValue(bomb, out var kept))
            {
                if (!bomb.TryGetComponent<SpriteRenderer>(out var body)) continue;
                tinted[bomb] = kept = (body, body.color);
            }
            kept.body.color = red ? RogueBombs.Blush : kept.usual;
        }
    }

    void OnDestroy()
    {
        foreach (var (bomb, kept) in tinted) if (bomb && kept.body && !bomb.SinkVisualActive) kept.body.color = kept.usual;
    }
}
