using System.Collections.Generic;
using UnityEngine;

// A light sketch of the chosen effects over the board. The real ones only exist in the arena.
public sealed class StageWeather
{
    const int W = CustomStage.Width, H = CustomStage.Height, Amount = 30;

    static readonly (CustomStage.Effect effect, Color tint)[] shades =
    {
        (CustomStage.Effect.Darkness, new Color(0f, 0f, 0.06f, 0.55f)), (CustomStage.Effect.Night, new Color(0f, 0f, 0.04f, 0.6f)),
        (CustomStage.Effect.Thunder, new Color(0.08f, 0.08f, 0.2f, 0.3f)), (CustomStage.Effect.Underwater, new Color(0.1f, 0.4f, 0.9f, 0.24f)),
        (CustomStage.Effect.Heat, new Color(1f, 0.42f, 0.1f, 0.16f)), (CustomStage.Effect.Sandstorm, new Color(0.85f, 0.65f, 0.3f, 0.2f)),
        (CustomStage.Effect.Rain, new Color(0.1f, 0.15f, 0.4f, 0.22f)), (CustomStage.Effect.Snow, new Color(0.8f, 0.9f, 1f, 0.1f))
    };
    static readonly CustomStage.Effect[] moving =
        { CustomStage.Effect.Rain, CustomStage.Effect.Snow, CustomStage.Effect.Sandstorm, CustomStage.Effect.Underwater, CustomStage.Effect.Fish, CustomStage.Effect.Wind };

    readonly GameObject root;
    readonly SpriteRenderer[] layers = new SpriteRenderer[shades.Length], bits = new SpriteRenderer[Amount];
    readonly List<CustomStage.Effect> active = new();
    readonly Sprite dot;

    public StageWeather(Transform parent, Sprite dot)
    {
        this.dot = dot;
        root = new GameObject("Weather");
        root.transform.SetParent(parent, false);
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i] = Add(8);
            layers[i].transform.localPosition = new Vector3(W * 0.5f, 1f - H * 0.5f);
            layers[i].transform.localScale = new Vector3(W, H, 1f);
        }
        for (int i = 0; i < Amount; i++) bits[i] = Add(9);
        root.SetActive(false);
    }

    SpriteRenderer Add(int order)
    {
        var item = new GameObject("Bit").AddComponent<SpriteRenderer>();
        item.transform.SetParent(root.transform, false);
        item.sprite = dot;
        item.sortingOrder = order;
        return item;
    }

    public void Draw(CustomStage stage, bool on)
    {
        on &= stage.effects != 0;
        if (root.activeSelf != on) root.SetActive(on);
        if (!on) return;
        float time = Time.unscaledTime;
        for (int i = 0; i < shades.Length; i++)
        {
            layers[i].enabled = stage.Has(shades[i].effect);
            var tint = shades[i].tint;
            if (shades[i].effect == CustomStage.Effect.Thunder && Mathf.Repeat(time, 4f) < 0.25f) tint = new Color(0.85f, 0.92f, 1f, 0.25f);
            if (shades[i].effect == CustomStage.Effect.Heat) tint.a *= 1f + 0.5f * Mathf.Sin(time * 4f);
            layers[i].color = tint;
        }
        active.Clear();
        foreach (var effect in moving) if (stage.Has(effect)) active.Add(effect);
        for (int i = 0; i < Amount; i++)
        {
            var bit = bits[i];
            bit.enabled = active.Count > 0;
            if (!bit.enabled) continue;
            var effect = active[i % active.Count];
            // Fixed but uneven starting points.
            float x = i * 5.37f % W, y = i * 3.71f % H, speed = 0.8f + i % 5 * 0.12f;
            Vector2 size;
            Color color = Color.white;
            var picture = dot;
            switch (effect)
            {
                case CustomStage.Effect.Rain: y += time * 13f * speed; size = new Vector2(0.0625f, 0.5f); color = new Color(0.7f, 0.85f, 1f, 0.8f); break;
                case CustomStage.Effect.Snow: y += time * 1.6f * speed; x += Mathf.Sin(time + i) * 0.4f; size = Vector2.one * 0.125f; break;
                case CustomStage.Effect.Sandstorm: x += time * 11f * speed; size = new Vector2(0.625f, 0.0625f); color = new Color(1f, 0.85f, 0.5f, 0.8f); break;
                case CustomStage.Effect.Underwater: y -= time * 1.4f * speed; size = Vector2.one * 0.125f; color = new Color(0.8f, 0.95f, 1f, 0.7f); break;
                case CustomStage.Effect.Wind: x += time * 8f * speed; size = new Vector2(0.75f, 0.0625f); color = new Color(1f, 1f, 1f, 0.5f); break;
                default: x += time * 1.8f * speed; size = Vector2.one; picture = StageIcons.Get(StageIcon.Fish); bit.enabled = i < 12; break;
            }
            bit.sprite = picture;
            bit.color = color;
            bit.transform.localScale = new Vector3(size.x, size.y, 1f);
            bit.transform.localPosition = new Vector3(Mathf.Clamp(Mathf.Repeat(x, W), size.x * 0.5f, W - size.x * 0.5f),
                1f - Mathf.Clamp(Mathf.Repeat(y, H), size.y * 0.5f, H - size.y * 0.5f));
        }
    }
}
