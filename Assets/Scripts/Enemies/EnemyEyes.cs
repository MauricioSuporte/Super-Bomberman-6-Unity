using System;
using System.Collections.Generic;
using UnityEngine;

// In the dark of a drawn stage every enemy shows its eyes, as the ones of stage 3-4 do.
// The colors of each one are in Eyes.json. Enemies with a mask of their own keep it.
public static class EnemyEyes
{
    [Serializable] sealed class Entry { public string prefab = ""; public string[] colors = Array.Empty<string>(); }
    [Serializable] sealed class Book { public Entry[] enemies = Array.Empty<Entry>(); }

    static readonly Color[] usual = { Color.white, new Color32(248, 248, 248, 255), new Color32(248, 248, 0, 255) };
    static Dictionary<string, Color[]> known;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => known = null;

    public static Color[] Of(string prefab)
    {
        if (known == null)
        {
            known = new Dictionary<string, Color[]>();
            var book = JsonUtility.FromJson<Book>(Resources.Load<TextAsset>("StageEditor/Eyes").text);
            foreach (var entry in book.enemies)
                known[entry.prefab] = Array.ConvertAll(entry.colors, code => ColorUtility.TryParseHtmlString("#" + code, out var color) ? color : Color.white);
        }
        return known.TryGetValue(prefab, out var colors) ? colors : usual;
    }

    public static void Show(EnemyMovementController enemy)
    {
        if (AdventureSession.Stage is not { } stage || !stage.Has(CustomStage.Effect.Night) || enemy.TryGetComponent<BlackoutVisibleParts>(out _)) return;
        var art = StageGimmickArt.Get();
        if (art && art.eyes) BlackoutVisibleParts.Reveal(enemy.gameObject, art.eyes, Of(enemy.name.Replace("(Clone)", "")));
    }
}
