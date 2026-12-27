using System;
using System.Collections.Generic;
using UnityEngine;

public static class BomberSkinResourceCatalog
{
    const string BombersResourcesPath = "Sprites/Bombers";
    public const int CossackPalettesPerForm = 51;
    const int DynamicCharacterIdOffset = 1000;
    public const string MetadataResourcePath = "BomberSkinCatalog";
    public const string MetadataHeader = "SB6-SKIN-CATALOG-1";

    public const string BombermanGeneratedResourcesPath = "Sprites/Bombers/Bomberman/Generated/Bomberman";
    public const string LadyBomberGeneratedResourcesPath = "Sprites/Bombers/LadyBomber/Generated/LadyBomber";
    public const string TinyBomberGeneratedResourcesPath = "Sprites/Bombers/TinyBomber/Generated/TinyBomber";

    static readonly BomberCharacter[] BuiltInCharacters =
    {
        BomberCharacter.Bomberman,
        BomberCharacter.LadyBomber,
        BomberCharacter.TinyBomber
    };

    static readonly Dictionary<BomberCharacter, string> characterFolders = new();
    static BomberCharacter[] availableCharacters;
    static readonly HashSet<string> generatedSheets = new(StringComparer.Ordinal);
    static readonly Dictionary<int, string> sheetLayoutText = new();
    static readonly Dictionary<int, SheetLayout> sheetLayouts = new();
    static readonly Dictionary<string, int> sheetLayoutIds = new(StringComparer.Ordinal);

    public readonly struct SheetFrame
    {
        public readonly int Index;
        public readonly Rect Rect;
        public readonly Vector2 Pivot;

        public SheetFrame(int index, Rect rect, Vector2 pivot)
        {
            Index = index;
            Rect = rect;
            Pivot = pivot;
        }
    }

    public sealed class SheetLayout
    {
        public float PixelsPerUnit;
        public SheetFrame[] Frames;
    }

    /// <summary>Frame rectangles that the Editor generator recorded for a full-rect sprite sheet.</summary>
    public static bool TryGetSheetLayout(string sheetPath, out SheetLayout layout)
    {
        EnsureCharacterCatalog();
        layout = null;
        if (!sheetLayoutIds.TryGetValue(sheetPath, out int id))
            return false;
        if (sheetLayouts.TryGetValue(id, out layout))
            return layout != null;

        layout = ParseSheetLayout(sheetLayoutText.TryGetValue(id, out string text) ? text : null);
        sheetLayouts[id] = layout;
        return layout != null;
    }

    static SheetLayout ParseSheetLayout(string text)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        int separator = text == null ? -1 : text.IndexOf(':');
        if (separator <= 0 || !float.TryParse(text.Substring(0, separator), System.Globalization.NumberStyles.Float, invariant, out float pixelsPerUnit) || pixelsPerUnit <= 0f)
            return null;
        string[] entries = text.Substring(separator + 1).Split(';');
        var frames = new SheetFrame[entries.Length];
        var values = new float[6];
        for (int i = 0; i < entries.Length; i++)
        {
            string[] parts = entries[i].Split(',');
            if (parts.Length != 7 || !int.TryParse(parts[0], System.Globalization.NumberStyles.Integer, invariant, out int index))
                return null;
            for (int v = 0; v < values.Length; v++)
                if (!float.TryParse(parts[v + 1], System.Globalization.NumberStyles.Float, invariant, out values[v]))
                    return null;
            frames[i] = new SheetFrame(index, new Rect(values[0], values[1], values[2], values[3]), new Vector2(values[4], values[5]));
        }
        return new SheetLayout { PixelsPerUnit = pixelsPerUnit, Frames = frames };
    }

    public static readonly BomberSkin[] BombermanSkins =
    {
        BomberSkin.Palette1,
        BomberSkin.Palette2,
        BomberSkin.Palette3,
        BomberSkin.Palette4,
        BomberSkin.Palette5,
        BomberSkin.Palette6,
        BomberSkin.Palette7,
        BomberSkin.Palette8,
        BomberSkin.Palette9,
        BomberSkin.Palette10,
        BomberSkin.Palette11,
        BomberSkin.Palette12,
        BomberSkin.Palette13,
        BomberSkin.Palette14,
        BomberSkin.Palette15,
        BomberSkin.Palette16,
        BomberSkin.Palette17,
        BomberSkin.Palette18,
        BomberSkin.Palette19,
        BomberSkin.Palette20,
        BomberSkin.Palette21,
        BomberSkin.Palette22,
        BomberSkin.Palette23,
        BomberSkin.Palette24,
        BomberSkin.Palette25,
        BomberSkin.Palette26,
        BomberSkin.Palette27,
        BomberSkin.Palette28,
        BomberSkin.Palette29,
        BomberSkin.Palette30,
        BomberSkin.Palette31,
        BomberSkin.Palette32,
        BomberSkin.Palette33,
        BomberSkin.Palette34,
        BomberSkin.Palette35,
        BomberSkin.Palette36,
        BomberSkin.Palette37,
        BomberSkin.Palette38,
        BomberSkin.Palette39,
        BomberSkin.Palette40,
        BomberSkin.Palette41,
        BomberSkin.Palette42,
        BomberSkin.Palette43
    };

    public static BomberCharacter[] GetAvailableCharacters()
    {
        EnsureCharacterCatalog();
        return availableCharacters;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCharacterCatalog()
    {
        availableCharacters = null;
        characterFolders.Clear();
        generatedSheets.Clear();
        sheetLayoutText.Clear();
        sheetLayouts.Clear();
        sheetLayoutIds.Clear();
    }

    public static bool IsAvailableCharacter(BomberCharacter character)
    {
        EnsureCharacterCatalog();
        return characterFolders.ContainsKey(character);
    }

    public static string GetGeneratedResourcesPath(BomberCharacter character)
    {
        if (character == BomberCharacter.Bomberman)
            return BombermanGeneratedResourcesPath;

        if (character == BomberCharacter.LadyBomber)
            return LadyBomberGeneratedResourcesPath;

        if (character == BomberCharacter.TinyBomber)
            return TinyBomberGeneratedResourcesPath;

        string folderName = GetCharacterFolderName(character);
        return $"{BombersResourcesPath}/{folderName}/Generated/{folderName}";
    }

    public static string GetSheetName(BomberCharacter character, BomberSkin skin)
    {
        return GetSheetName(GetCharacterFolderName(character), skin);
    }

    public static string GetSheetName(string characterFolderName, BomberSkin skin)
    {
        return characterFolderName + Mathf.Max(1, (int)skin);
    }

    public static bool UsesKamikazePalette(string characterFolderName) =>
        characterFolderName is "KamikazeBomber" or "Bookworm" or "BonsaberBomber";

    public static int GetPaletteNumber(BomberSkin skin)
    {
        int value = (int)skin;
        if (value > CossackPalettesPerForm && value <= 2 * CossackPalettesPerForm)
            return value - CossackPalettesPerForm;

        return Mathf.Max(value, 1);
    }

    public static string GetCharacterFolderName(BomberCharacter character)
    {
        EnsureCharacterCatalog();
        return characterFolders.TryGetValue(character, out string folderName)
            ? folderName
            : "Bomberman";
    }

    public static bool IsGeneratedSkin(BomberCharacter character, BomberSkin skin)
    {
        if ((int)skin < 1 || !IsAvailableCharacter(character))
            return false;

        string sheetPath = $"{GetGeneratedResourcesPath(character)}/{GetSheetName(character, skin)}";
        return generatedSheets.Contains(sheetPath);
    }

    public static BomberSkin NormalizeGeneratedSkin(BomberCharacter character, BomberSkin skin)
    {
        if (IsGeneratedSkin(character, skin))
            return skin;

        for (int i = 0; i < BombermanSkins.Length; i++)
        {
            if (IsGeneratedSkin(character, BombermanSkins[i]))
                return BombermanSkins[i];
        }

        return BomberSkin.Palette1;
    }

    static void EnsureCharacterCatalog()
    {
        if (availableCharacters != null)
            return;

        characterFolders.Clear();
        AddCharacter(BomberCharacter.Bomberman, "Bomberman");
        AddCharacter(BomberCharacter.LadyBomber, "LadyBomber");
        AddCharacter(BomberCharacter.TinyBomber, "TinyBomber");

        // Discovering the roster must not decode/upload every generated palette sheet.
        // The existing Editor skin generator writes the same names and sprite presence.
        TextAsset metadata = Resources.Load<TextAsset>(MetadataResourcePath);
        if (metadata == null)
            throw new InvalidOperationException("Missing bomber skin catalog. Run Generate Missing Bomber Skin Sheets before building.");
        string[] lines = metadata.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || lines[0] != MetadataHeader)
            throw new InvalidOperationException("Invalid bomber skin catalog header.");

        List<string> dynamicFolderNames = new();
        generatedSheets.Clear();
        sheetLayoutText.Clear();
        sheetLayouts.Clear();
        sheetLayoutIds.Clear();
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("skin:", StringComparison.Ordinal))
                generatedSheets.Add(lines[i].Substring(5));
            else if (lines[i].StartsWith("layout:", StringComparison.Ordinal) || lines[i].StartsWith("frames:", StringComparison.Ordinal))
            {
                int start = lines[i].IndexOf(':') + 1;
                int separator = lines[i].IndexOf(':', start);
                if (separator > start && int.TryParse(lines[i].Substring(start, separator - start), out int layoutId))
                {
                    string value = lines[i].Substring(separator + 1);
                    if (lines[i][0] == 'l')
                        sheetLayoutText[layoutId] = value;
                    else
                        sheetLayoutIds[value] = layoutId;
                }
            }
            else if (lines[i].StartsWith("character:", StringComparison.Ordinal))
            {
                string name = lines[i].Substring(10);
                if (name != "Bomberman" && name != "LadyBomber" && name != "TinyBomber" &&
                    !dynamicFolderNames.Contains(name))
                    dynamicFolderNames.Add(name);
            }
        }

        dynamicFolderNames.Sort(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < dynamicFolderNames.Count; i++)
        {
            string folderName = dynamicFolderNames[i];
            BomberCharacter character = (BomberCharacter)ComputeDynamicCharacterId(folderName);

            if (characterFolders.ContainsKey(character))
            {
                Debug.LogWarning($"[BomberSkinResourceCatalog] Character id collision for '{folderName}'. Rename the folder to make its id unique.");
                continue;
            }

            AddCharacter(character, folderName);
        }

        List<BomberCharacter> characters = new(BuiltInCharacters);
        for (int i = 0; i < dynamicFolderNames.Count; i++)
        {
            BomberCharacter character = (BomberCharacter)ComputeDynamicCharacterId(dynamicFolderNames[i]);
            if (characterFolders.ContainsKey(character))
                characters.Add(character);
        }

        availableCharacters = characters.ToArray();
    }

    static void AddCharacter(BomberCharacter character, string folderName)
    {
        characterFolders[character] = folderName;
    }

    static int ComputeDynamicCharacterId(string folderName)
    {
        unchecked
        {
            uint hash = 2166136261;
            for (int i = 0; i < folderName.Length; i++)
            {
                hash ^= char.ToUpperInvariant(folderName[i]);
                hash *= 16777619;
            }

            return DynamicCharacterIdOffset + (int)(hash & 0x3fffffff);
        }
    }
}
