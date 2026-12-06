using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Assets.Scripts.MenuBackgrounds
{
    /// <summary>
    /// Proportional pixel font used for menu titles baked into generated backgrounds.
    /// The atlas is a fixed grid of 8x16 cells; each glyph's width is measured from its opaque columns and glyphs are
    /// laid out with 1px spacing. Accented capitals are drawn as the full-height base letter plus a 2-row accent mark
    /// placed <see cref="MarkGap"/> px above it (the title plate grows to make room); Ç has its own glyph.
    /// </summary>
    public sealed class MenuBitmapFont
    {
        public const string BlueResource = "MenuBackgrounds/MenuTitleFont";
        public const string PinkResource = "MenuBackgrounds/MenuTitleFontPink";
        public const int CellWidth = 8, CellHeight = 16, Spacing = 1, SpaceAdvance = 5, MarkGap = 1;

        // Row order of the atlas. Row 4 holds Ç and the combining accent marks (acute, grave, circumflex, tilde, diaeresis).
        static readonly string[] Rows =
        {
            "ABCDEFGHIJKLMNOP", "QRSTUVWXYZ&(_-~", "0123456789:/¿?¡!", "◆.,",
            "Ḉ̀̂̃̈"
        };

        readonly Color32[] pixels;
        readonly int width, height;
        readonly Dictionary<char, RectInt> glyphs = new();
        readonly List<(char Glyph, char Mark)> items = new();

        public MenuBitmapFont(Color32[] atlasPixels, int atlasWidth, int atlasHeight)
        {
            pixels = atlasPixels;
            width = atlasWidth;
            height = atlasHeight;
            for (int row = 0; row < Rows.Length && (row + 1) * CellHeight <= atlasHeight; row++)
            for (int column = 0; column < Rows[row].Length; column++)
            {
                int cellX = column * CellWidth, cellTop = row * CellHeight;
                int first = -1, last = -1, bottom = 0;
                for (int x = 0; x < CellWidth; x++)
                for (int y = 0; y < CellHeight; y++)
                {
                    if (Pixel(cellX + x, cellTop + y).a == 0) continue;
                    if (first < 0) first = x;
                    last = x;
                    bottom = Mathf.Max(bottom, y + 1);
                }
                // Marks keep only their drawn rows; letters keep the whole cell so they share a baseline.
                if (first >= 0)
                    glyphs[Rows[row][column]] = new RectInt(cellX + first, cellTop, last - first + 1, IsMark(Rows[row][column]) ? bottom : CellHeight);
            }
        }

        public static MenuBitmapFont Load(string resource = BlueResource)
        {
            var texture = Resources.Load<Texture2D>(resource);
            if (texture == null) return null;
            var font = new MenuBitmapFont(texture.GetPixels32(), texture.width, texture.height);
            Resources.UnloadAsset(texture);
            return font;
        }

        /// <summary>Rows an accent mark adds above the cell top (mark height + gap).</summary>
        public int MarkRise
        {
            get
            {
                int rise = 0;
                foreach (var pair in glyphs)
                    if (IsMark(pair.Key)) rise = Mathf.Max(rise, pair.Value.height + MarkGap);
                return rise;
            }
        }

        public bool Supports(char character) => character == ' ' || glyphs.ContainsKey(character);

        /// <summary>True when every character maps to a glyph, directly or as letter + accent (false for kana, kanji, etc.).</summary>
        public bool CanRender(string text)
        {
            if (text == null) return true;
            foreach (char character in text.ToUpperInvariant().Normalize(NormalizationForm.FormC))
            {
                if (Supports(character)) continue;
                string decomposed = character.ToString().Normalize(NormalizationForm.FormD);
                if (decomposed.Length == 0 || !glyphs.ContainsKey(decomposed[0])) return false;
            }
            return true;
        }

        /// <summary>True when the text draws any accent mark above a letter.</summary>
        public bool HasMarks(string text)
        {
            foreach (var item in Layout(text))
                if (item.Mark != '\0') return true;
            return false;
        }

        /// <summary>Uppercase letters, mapped to atlas glyphs; unsupported accents fall back to the bare letter.</summary>
        public static string Normalize(string text) => string.IsNullOrEmpty(text) ? "" : text.ToUpperInvariant().Normalize(NormalizationForm.FormC);

        public int Measure(string text, int spaceAdvance = SpaceAdvance)
        {
            int total = 0;
            foreach (var item in Layout(text))
                total += item.Glyph == ' ' ? spaceAdvance : glyphs[item.Glyph].width + Spacing;
            return Mathf.Max(0, total - Spacing);
        }

        /// <summary>Left edge of a centered title; odd widths lean one pixel left, as in the authored art.</summary>
        public int CenteredLeft(string text, int centerX, int spaceAdvance = SpaceAdvance) => centerX - (Measure(text, spaceAdvance) + 1) / 2;

        /// <summary>Draws text centered on <paramref name="centerX"/> with its cell top at <paramref name="top"/> (top-down rows).</summary>
        public void DrawCentered(Color32[] target, int targetWidth, int targetHeight, string text, int centerX, int top, int spaceAdvance = SpaceAdvance)
        {
            int x = CenteredLeft(text, centerX, spaceAdvance);
            foreach (var item in Layout(text))
            {
                if (item.Glyph == ' ') { x += spaceAdvance; continue; }
                var glyph = glyphs[item.Glyph];
                Blit(target, targetWidth, targetHeight, glyph, x, top);
                if (item.Mark != '\0')
                {
                    var mark = glyphs[item.Mark];
                    Blit(target, targetWidth, targetHeight, mark, x + (glyph.width - mark.width) / 2, top - mark.height - MarkGap);
                }
                x += glyph.width + Spacing;
            }
        }

        List<(char Glyph, char Mark)> Layout(string text)
        {
            items.Clear();
            foreach (char character in Normalize(text))
            {
                if (Supports(character)) { items.Add((character, '\0')); continue; }
                string decomposed = character.ToString().Normalize(NormalizationForm.FormD);
                if (decomposed.Length == 0 || !glyphs.ContainsKey(decomposed[0])) continue;
                char mark = '\0';
                for (int i = 1; i < decomposed.Length && mark == '\0'; i++)
                    if (glyphs.ContainsKey(decomposed[i])) mark = decomposed[i];
                items.Add((decomposed[0], mark));
            }
            return items;
        }

        void Blit(Color32[] target, int targetWidth, int targetHeight, RectInt glyph, int x, int top)
        {
            for (int gy = 0; gy < glyph.height; gy++)
            {
                int ty = top + gy;
                if (ty < 0 || ty >= targetHeight) continue;
                for (int gx = 0; gx < glyph.width; gx++)
                {
                    int tx = x + gx;
                    if (tx < 0 || tx >= targetWidth) continue;
                    int index = (targetHeight - 1 - ty) * targetWidth + tx;
                    target[index] = MenuBackgroundGenerator.Over(target[index], Pixel(glyph.x + gx, glyph.y + gy));
                }
            }
        }

        static bool IsMark(char character) => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.NonSpacingMark;

        Color32 Pixel(int x, int top) => pixels[(height - 1 - top) * width + x];
    }
}
