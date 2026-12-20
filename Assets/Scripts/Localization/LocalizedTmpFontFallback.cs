using System.Collections.Generic;
using TMPro;
using UnityEngine;

public static class LocalizedTmpFontFallback
{
    private const char JapaneseProbeCharacter = '日';
    private const int SamplingPointSize = 90;

    private static readonly string[] FallbackOsFontNames =
    {
        "Yu Gothic",
        "Meiryo",
        "MS Gothic",
        "Noto Sans CJK JP",
        "Noto Sans JP",
        "Segoe UI",
        "Arial",
        "Liberation Sans"
    };

    // OS font lookups are process-wide: every family is opened at most once per sampling size, and a
    // character no installed family covers is not searched again. Each miss scans the system font
    // list; on PortMaster the title repeated 52 of them in its first two seconds.
    private static readonly Dictionary<(string family, int size), TMP_FontAsset> OsFonts = new();
    private static readonly HashSet<(char probe, int size)> MissingOsProbes = new();
    private static Font runtimeLegacyJapaneseFont;
    private static bool legacyJapaneseFontMissing;
    private static bool warnedMissingFallback;

    public static void Apply(TMP_Text text, bool includeJapanese = false)
    {
        if (text == null || text.font == null)
            return;

        if (!includeJapanese && SaveSystem.GetLanguage() != GameLanguage.Japanese)
            return;

        if (text.font.HasCharacter(JapaneseProbeCharacter, true, true))
            return;

        TMP_FontAsset fallback = ResolveJapaneseFallback();
        if (fallback == null)
            return;

        List<TMP_FontAsset> fallbacks = text.font.fallbackFontAssetTable;
        if (fallbacks == null)
        {
            fallbacks = new List<TMP_FontAsset>();
            text.font.fallbackFontAssetTable = fallbacks;
        }

        if (!fallbacks.Contains(fallback))
            fallbacks.Add(fallback);
    }

    public static void Apply(UnityEngine.UI.Text text)
    {
        if (text == null || SaveSystem.GetLanguage() != GameLanguage.Japanese)
            return;

        Font fallback = ResolveLegacyJapaneseFallback();
        if (fallback != null)
            text.font = fallback;
    }

    /// <summary>True when every given font (or its fallbacks) already draws the character.</summary>
    public static bool AllDraw(char probe, TMP_FontAsset a, TMP_FontAsset b = null, TMP_FontAsset c = null,
        TMP_FontAsset d = null, TMP_FontAsset e = null)
    {
        bool any = false;
        foreach (TMP_FontAsset font in new[] { a, b, c, d, e })
        {
            if (font == null)
                continue;
            if (!font.HasCharacter(probe, true, true))
                return false;
            any = true;
        }

        return any;
    }

    /// <summary>
    /// First OS family in order that draws the probe character, shared by every caller. The returned
    /// asset belongs to this cache: callers must not destroy it.
    /// </summary>
    public static TMP_FontAsset FindOsFallback(IReadOnlyList<string> families, char probe, int samplingPointSize)
    {
        if (families == null || MissingOsProbes.Contains((probe, samplingPointSize)))
            return null;

        for (int i = 0; i < families.Count; i++)
        {
            string family = families[i];
            if (string.IsNullOrWhiteSpace(family))
                continue;

            if (!OsFonts.TryGetValue((family, samplingPointSize), out TMP_FontAsset font))
            {
                font = CreateOsFont(family, samplingPointSize);
                OsFonts[(family, samplingPointSize)] = font;
            }

            if (font != null && font.HasCharacter(probe, false, true))
                return font;
        }

        MissingOsProbes.Add((probe, samplingPointSize));
        return null;
    }

    private static TMP_FontAsset CreateOsFont(string family, int samplingPointSize)
    {
        try
        {
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(family, "Regular", samplingPointSize);
            if (fontAsset == null)
                return null;

            fontAsset.name = "Runtime OS Fallback - " + family;
            fontAsset.atlasPopulationMode = AtlasPopulationMode.DynamicOS;
            fontAsset.isMultiAtlasTexturesEnabled = true;
            return fontAsset;
        }
        catch (System.Exception)
        {
            return null;
        }
    }

    private static Font ResolveLegacyJapaneseFallback()
    {
        if (runtimeLegacyJapaneseFont != null && runtimeLegacyJapaneseFont.HasCharacter(JapaneseProbeCharacter))
            return runtimeLegacyJapaneseFont;

        if (legacyJapaneseFontMissing)
            return null;

        runtimeLegacyJapaneseFont = Font.CreateDynamicFontFromOSFont(FallbackOsFontNames, SamplingPointSize);
        if (runtimeLegacyJapaneseFont != null && runtimeLegacyJapaneseFont.HasCharacter(JapaneseProbeCharacter))
            return runtimeLegacyJapaneseFont;

        legacyJapaneseFontMissing = true;
        return null;
    }

    private static TMP_FontAsset ResolveJapaneseFallback()
    {
        TMP_FontAsset fallback = FindOsFallback(FallbackOsFontNames, JapaneseProbeCharacter, SamplingPointSize);
        if (fallback != null)
            return fallback;

        if (!warnedMissingFallback)
        {
            warnedMissingFallback = true;
            Debug.LogWarning("[Localization] Could not find a Japanese fallback font. Install Yu Gothic, Meiryo, MS Gothic, or Noto Sans CJK JP.");
        }

        return null;
    }
}
