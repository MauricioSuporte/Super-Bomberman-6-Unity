using UnityEngine;
using UnityEngine.UI;

// Animated 8x8 selection corners around the fixed portrait frame, with L / R and player id.
public sealed class BomberPortraitSelectionCursor : MonoBehaviour
{
    const string ResourcesRoot = "Sprites/CharacterSelect/";
    const float FrameSeconds = 0.5f;
    static readonly int[] ExpansionFrames = { 0, 1, 2, 1 };
    // Visible glyph widths are 5, 4 and 5 pixels inside the 8x8 tiles.
    // These centers leave one transparent pixel between glyphs and center the group.
    static readonly float[] ControlOffsets = { -4f, 2f, 7f };
    readonly Image[] corners = new Image[4];
    readonly Image[] controls = new Image[3];
    Image number;
    Image suffix;
    Texture2D palette;
    Texture2D kamikazePalette;
    Texture2D cossackPalette;
    float animationTime;

    // For a page that already marks the chosen face in its own way: only L / R.
    public bool OnlyControls
    {
        set
        {
            foreach (var corner in corners) corner.enabled = !value;
            number.enabled = suffix.enabled = !value;
        }
    }

    public void Initialize(int playerId)
    {
        string[] names = { "TopLeft", "TopRight", "BottomLeft", "BottomRight" };
        for (int i = 0; i < corners.Length; i++)
            corners[i] = CreatePart(names[i]);
        number = CreatePart(Mathf.Clamp(playerId, 1, GameSession.MaxPlayerId).ToString());
        suffix = CreatePart("P");
        controls[0] = CreatePart("L");
        controls[1] = CreatePart("Slash");
        controls[2] = CreatePart("R");
        cossackPalette = Resources.Load<Texture2D>("Sprites/Bombers/CossackBomber/CossackBomberPallete");
        palette = Resources.Load<Texture2D>(ResourcesRoot + "SelectionPalette");
        kamikazePalette = Resources.Load<Texture2D>(ResourcesRoot + "KamikazeSelectionPalette");
    }

    Image CreatePart(string name)
    {
        GameObject part = new(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        part.transform.SetParent(transform, false);
        Image image = part.GetComponent<Image>();
        image.sprite = Resources.Load<Sprite>(ResourcesRoot + "Cursor/" + name);
        image.raycastTarget = false;
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        return image;
    }

    void OnEnable() => animationTime = 0f;

    public void Refresh(BomberCharacter character, BomberSkin skin, Vector2 portraitSize)
    {
        if (number == null) return;
        animationTime = (animationTime + Time.unscaledDeltaTime) % (FrameSeconds * ExpansionFrames.Length);
        int expansion = ExpansionFrames[Mathf.FloorToInt(animationTime / FrameSeconds)];
        Vector2 pixel = portraitSize / 32f;
        Color tint = Color.white;
        string characterFolder = BomberSkinResourceCatalog.GetCharacterFolderName(character);
        bool usesKamikazePalette = BomberSkinResourceCatalog.UsesKamikazePalette(characterFolder);
        Texture2D selectedPalette = usesKamikazePalette ? kamikazePalette : palette;
        if (characterFolder == "CossackBomber")
            selectedPalette = cossackPalette;
        if (selectedPalette != null)
        {
            int column = BomberSkinResourceCatalog.GetPaletteNumber(skin);
            // These characters share white helmets across many skins; the suit carries their main color.
            int rowFromTop = characterFolder == "CossackBomber" ? 7 : (usesKamikazePalette ? 8 : 0);
            int row = selectedPalette.height - 1 - rowFromTop;
            tint = column < selectedPalette.width ? selectedPalette.GetPixel(column, row) : Color.clear;
            if (tint.a == 0) tint = selectedPalette.GetPixel(0, row);
        }
        for (int i = 0; i < corners.Length; i++)
        {
            float x = i % 2 == 0 ? -1f : 1f;
            float y = i < 2 ? 1f : -1f;
            SetPart(corners[i], new Vector2(x * (16 + expansion), y * (16 + expansion)), pixel, tint);
        }
        for (int i = 0; i < controls.Length; i++)
            SetPart(controls[i], new Vector2(ControlOffsets[i], 20f), pixel, tint);
        SetPart(number, new Vector2(-4f, -16f), pixel, tint);
        SetPart(suffix, new Vector2(4f, -16f), pixel, tint);
    }

    static void SetPart(Image image, Vector2 position, Vector2 pixelSize, Color tint)
    {
        image.rectTransform.sizeDelta = pixelSize * 8f;
        image.rectTransform.anchoredPosition = Vector2.Scale(position, pixelSize);
        image.color = tint;
    }
}
