using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.MenuBackgrounds
{
    /// <summary>
    /// Describes a generated menu background built from layered Resources art: the shared checker background
    /// (recolored by the style's palette), a frame layout (translucent shade + border, without the title plate),
    /// the shared title plate sized to the localized title, and the title in a pixel font.
    /// Frame 0 paints Primary/Secondary on the checker squares and the alternate frame swaps them.
    /// </summary>
    public sealed class MenuBackgroundStyle
    {
        public const string CheckerResource = "MenuBackgrounds/MenuCheckerBackground";
        public const string PlateResource = "MenuBackgrounds/MenuTitlePlate";
        // Frame layouts: plate at the top (most menus), plate 4px lower (Normal Game / Boss Rush), small window (Single or Tag).
        public const string FrameTop = "MenuBackgrounds/MenuFrameTop";
        public const string FrameLow = "MenuBackgrounds/MenuFrameLow";
        public const string FrameWindow = "MenuBackgrounds/MenuFrameWindow";
        public const int PlateTopFrameTop = 6, PlateTopFrameLow = 10, PlateTopFrameWindow = 54;

        // Authored checker colors and remaining colors of MenuCheckerBackground (the purple Online Lobby art).
        public static readonly Color32 SourcePrimary = new(48, 40, 140, 255), SourceSecondary = new(75, 49, 165, 255);
        public static readonly Color32[] SourcePalette =
        {
            new(76, 65, 115, 255), new(82, 89, 132, 255), new(33, 7, 107, 255), new(112, 98, 198, 255),
            new(68, 50, 82, 255), new(60, 49, 99, 255), new(110, 108, 156, 255), new(118, 107, 173, 255),
            new(157, 141, 189, 255), new(109, 90, 140, 255), new(188, 182, 214, 255),
        };

        public string Id;
        public string FrameResource = FrameTop;
        public string FontResource = MenuBitmapFont.BlueResource;
        public Color32 Primary = SourcePrimary, Secondary = SourceSecondary;
        // Colors painted instead of SourcePalette (same order); null keeps the authored purple.
        public Color32[] Palette;
        // Alpha of the translucent black over the playfield (0 keeps the frame layer's own alpha).
        public byte ShadeAlpha;
        public int PlateTop = PlateTopFrameTop, TitleCenterX = 128, TitleSpaceWidth = 8;
        // The plate hugs the title: TitlePadding px between the text and each cap, clamped to MaxPlateWidth.
        public int TitlePadding = 4, MaxPlateWidth = 248;
        public float FrameSeconds = 2f;
        // Optional second line under the plate (e.g. Boss Rush's "CHOOSE YOUR DIFFICULTY"), always in the blue font.
        public int SubtitleTop = -1;
        public string SubtitleFontResource = MenuBitmapFont.BlueResource;

        public int TitleTop => PlateTop + 6;

        public MenuBackgroundStyle Clone(string id)
        {
            var copy = (MenuBackgroundStyle)MemberwiseClone();
            copy.Id = id;
            return copy;
        }

        /// <summary>Same layout and title, with only the background colors multiplied (frame and plate untouched).</summary>
        public MenuBackgroundStyle Darkened(string id, float factor)
        {
            var copy = Clone(id);
            copy.Primary = Scale(Primary, factor);
            copy.Secondary = Scale(Secondary, factor);
            var source = Palette ?? SourcePalette;
            copy.Palette = new Color32[source.Length];
            for (int i = 0; i < source.Length; i++) copy.Palette[i] = Scale(source[i], factor);
            return copy;
        }

        static Color32 Scale(Color32 color, float factor) => new(
            (byte)Mathf.RoundToInt(color.r * factor), (byte)Mathf.RoundToInt(color.g * factor), (byte)Mathf.RoundToInt(color.b * factor), color.a);

        static Color32[] Colors(params int[] rgb)
        {
            var colors = new Color32[rgb.Length / 3];
            for (int i = 0; i < colors.Length; i++) colors[i] = new Color32((byte)rgb[i * 3], (byte)rgb[i * 3 + 1], (byte)rgb[i * 3 + 2], 255);
            return colors;
        }

        // Themes recovered from the hand-made backgrounds they replace.
        public static readonly MenuBackgroundStyle OnlineLobby = new()
        {
            Id = "OnlineLobby", ShadeAlpha = 179, TitleSpaceWidth = MenuBitmapFont.SpaceAdvance,
        };

        public static readonly MenuBackgroundStyle SaveFile = new()
        {
            Id = "SaveFile", FrameResource = FrameLow, PlateTop = PlateTopFrameLow, ShadeAlpha = 191,
            // Clearly green, so nobody takes it for the blue stage creator.
            Primary = new Color32(28, 128, 52, 255), Secondary = new Color32(36, 152, 62, 255),
            Palette = Colors(38, 116, 54, 52, 160, 78, 18, 84, 34, 72, 178, 92, 8, 66, 24, 14, 80, 32,
                92, 200, 110, 120, 216, 136, 160, 234, 170, 72, 176, 92, 204, 248, 210),
        };

        public static readonly MenuBackgroundStyle BattleMode = new()
        {
            Id = "BattleMode", ShadeAlpha = 207,
            Primary = new Color32(146, 146, 146, 255), Secondary = new Color32(128, 128, 128, 255),
            Palette = Colors(123, 123, 123, 154, 154, 154, 98, 98, 98, 181, 181, 181, 80, 80, 80, 92, 92, 92,
                205, 205, 205, 229, 229, 229, 255, 255, 255, 181, 181, 181, 255, 255, 255),
        };

        public static readonly MenuBackgroundStyle BattleModeWindow = BattleMode.Clone("BattleModeWindow").WithFrame(FrameWindow, PlateTopFrameWindow);

        public static readonly MenuBackgroundStyle Achievements = new()
        {
            Id = "Achievements", ShadeAlpha = 207,
            Primary = new Color32(214, 183, 31, 255), Secondary = new Color32(253, 221, 40, 255),
            Palette = Colors(161, 133, 0, 214, 182, 19, 186, 155, 0, 255, 233, 56, 116, 89, 0, 155, 125, 0,
                247, 229, 69, 254, 242, 98, 247, 247, 101, 225, 194, 25, 248, 249, 173),
        };

        public static readonly MenuBackgroundStyle BossRush = new()
        {
            Id = "BossRush", FrameResource = FrameLow, PlateTop = PlateTopFrameLow, ShadeAlpha = 191,
            FontResource = MenuBitmapFont.PinkResource, SubtitleTop = 37,
            Primary = new Color32(113, 51, 52, 255), Secondary = new Color32(97, 55, 51, 255),
            Palette = Colors(90, 58, 67, 115, 65, 80, 74, 40, 49, 134, 90, 80, 66, 16, 29, 74, 24, 37,
                150, 96, 104, 166, 114, 123, 190, 140, 149, 134, 80, 88, 223, 189, 194),
        };

        // Hard bosses: same art, only the background a darker red (the old screen tinted the whole image by 222/255).
        public static readonly MenuBackgroundStyle BossRushHard = BossRush.Darkened("BossRushHard", 222f / 255f);

        public static readonly MenuBackgroundStyle SkinSelect = new()
        {
            Id = "SkinSelect", FrameResource = FrameLow, PlateTop = PlateTopFrameLow, ShadeAlpha = 166,
            Primary = new Color32(82, 113, 83, 255), Secondary = new Color32(74, 97, 77, 255),
            Palette = Colors(78, 90, 74, 96, 115, 90, 61, 74, 57, 107, 134, 114, 46, 66, 41, 54, 74, 49,
                126, 150, 123, 143, 166, 140, 168, 190, 165, 110, 134, 107, 208, 223, 206),
        };

        public static readonly MenuBackgroundStyle StageCreator = new()
        {
            Id = "StageCreator", ShadeAlpha = 204,
            Primary = new Color32(44, 88, 168, 255), Secondary = new Color32(54, 106, 196, 255),
            Palette = Colors(48, 84, 150, 74, 128, 206, 24, 52, 112, 108, 160, 232, 20, 44, 96, 30, 60, 122,
                120, 172, 236, 140, 190, 244, 176, 214, 250, 100, 148, 214, 214, 236, 254),
        };

        public static readonly MenuBackgroundStyle Roguelike = new()
        {
            Id = "Roguelike", ShadeAlpha = 199,
            Primary = new Color32(214, 104, 22, 255), Secondary = new Color32(238, 128, 34, 255),
            Palette = Colors(176, 84, 24, 236, 134, 48, 140, 58, 10, 250, 158, 72, 104, 40, 8, 124, 52, 12,
                252, 176, 96, 254, 192, 120, 255, 214, 160, 232, 146, 72, 255, 236, 206),
        };

        public static readonly MenuBackgroundStyle Endless = new()
        {
            Id = "Endless", ShadeAlpha = 199,
            Primary = new Color32(18, 128, 144, 255), Secondary = new Color32(30, 156, 168, 255),
            Palette = Colors(20, 104, 120, 44, 166, 178, 8, 70, 86, 78, 196, 200, 4, 48, 62, 8, 60, 74,
                104, 210, 212, 130, 222, 222, 170, 238, 234, 58, 178, 186, 210, 250, 246),
        };

        MenuBackgroundStyle WithFrame(string frame, int plateTop)
        {
            FrameResource = frame;
            PlateTop = plateTop;
            return this;
        }
    }

    /// <summary>
    /// Per-menu holder: returns the generated frames for the current style + localized title without allocating
    /// while neither changes, so menus can query it every frame.
    /// </summary>
    public sealed class MenuBackgroundFrames
    {
        MenuBackgroundStyle style;
        string title, subtitle;
        Sprite[] frames;

        public Sprite[] Get(MenuBackgroundStyle menuStyle, string localizedTitle, string englishTitle,
            string localizedSubtitle = null, string englishSubtitle = null)
        {
            if (frames != null && frames[0] != null && ReferenceEquals(style, menuStyle) && title == localizedTitle && subtitle == localizedSubtitle)
                return frames;
            style = menuStyle;
            title = localizedTitle;
            subtitle = localizedSubtitle;
            frames = MenuBackgroundGenerator.GetFrames(menuStyle, MenuBackgroundGenerator.RenderableTitle(localizedTitle, englishTitle),
                localizedSubtitle == null ? null : MenuBackgroundGenerator.RenderableTitle(localizedSubtitle, englishSubtitle));
            return frames;
        }

        /// <summary>"CHARACTER SELECT" in the current language, as Battle Mode titles its character screen.</summary>
        public Sprite[] CharacterSelect(MenuBackgroundStyle menuStyle) => Get(menuStyle,
            GameTextDatabase.BattleModeMenu.CharacterSelect, GameTextDatabase.GetBattleModeMenuText(GameLanguage.English).CharacterSelect);
    }

    /// <summary>Decoded source pixels (bottom-up, as GetPixels32 returns them).</summary>
    public sealed class MenuBackgroundLayer
    {
        public readonly Color32[] Pixels;
        public readonly int Width, Height;

        public MenuBackgroundLayer(Color32[] pixels, int width, int height)
        {
            Pixels = pixels;
            Width = width;
            Height = height;
        }

        public Color32 At(int x, int top) => Pixels[(Height - 1 - top) * Width + x];

        public static MenuBackgroundLayer Load(string resource)
        {
            if (string.IsNullOrEmpty(resource)) return null;
            var texture = Resources.Load<Texture2D>(resource);
            if (texture == null)
            {
                Debug.LogWarning($"[MenuBackground] Missing resource '{resource}'.");
                return null;
            }
            var layer = new MenuBackgroundLayer(texture.GetPixels32(), texture.width, texture.height);
            // The readable texture copy is only needed while decoding.
            Resources.UnloadAsset(texture);
            return layer;
        }
    }

    public static class MenuBackgroundGenerator
    {
        public const int FrameCount = 2;
        const float PixelsPerUnit = 16f;
        const int MaxCachedTitlesPerStyle = 16;

        static readonly Dictionary<string, Sprite[]> Cache = new();
        static readonly Dictionary<string, List<string>> CacheOrder = new();
        static readonly Dictionary<string, MenuBackgroundLayer> Layers = new();
        static readonly Dictionary<string, MenuBitmapFont> Fonts = new();

        public static MenuBitmapFont Font(string resource = MenuBitmapFont.BlueResource)
        {
            if (Fonts.TryGetValue(resource, out var font)) return font;
            font = MenuBitmapFont.Load(resource);
            if (font != null) Fonts[resource] = font;
            return font;
        }

        /// <summary>The title as drawn: <paramref name="title"/> when the pixel font can render it, otherwise <paramref name="fallback"/>.</summary>
        public static string RenderableTitle(string title, string fallback)
        {
            var titleFont = Font();
            return titleFont == null || titleFont.CanRender(title) ? title : fallback;
        }

        /// <summary>
        /// Frames for a style + title (cached; generated on first use with one CPU pass per frame).
        /// Callers that poll every frame should keep the returned array and only call again when the title changes.
        /// </summary>
        public static Sprite[] GetFrames(MenuBackgroundStyle style, string title, string subtitle = null)
        {
            if (style == null) return null;
            title ??= "";
            string key = style.Id + "\n" + title + "\n" + subtitle;
            if (Cache.TryGetValue(key, out var cached) && cached[0] != null) return cached;

            var background = Layer(MenuBackgroundStyle.CheckerResource);
            if (background == null) return null;
            var frame = Layer(style.FrameResource);
            if (frame != null && (frame.Width != background.Width || frame.Height != background.Height)) frame = null;
            var plate = Layer(MenuBackgroundStyle.PlateResource);
            var titleFont = Font(style.FontResource);

            var sprites = new Sprite[FrameCount];
            for (int index = 0; index < FrameCount; index++)
            {
                var pixels = Compose(background, frame, plate, style, title, index == 1, titleFont,
                    subtitle, string.IsNullOrEmpty(subtitle) ? null : Font(style.SubtitleFontResource));
                var texture = new Texture2D(background.Width, background.Height, TextureFormat.RGBA32, false)
                {
                    name = $"{style.Id}Background{index}",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave
                };
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                sprites[index] = Sprite.Create(texture, new Rect(0, 0, background.Width, background.Height), new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
                sprites[index].name = texture.name;
                sprites[index].hideFlags = HideFlags.DontSave;
            }
            Remember(style.Id, key, sprites);
            return sprites;
        }

        public static Sprite FrameAt(Sprite[] frames, MenuBackgroundStyle style, float unscaledTime)
        {
            if (frames == null || frames.Length == 0) return null;
            float seconds = style != null && style.FrameSeconds > 0 ? style.FrameSeconds : 2f;
            return frames[(int)(unscaledTime / seconds) % frames.Length];
        }

        /// <summary>
        /// Plate rectangle (top-down) for a title: as wide as the title plus padding and caps (clamped to MaxPlateWidth),
        /// and taller by the accent rise when the title draws accent marks above its letters.
        /// </summary>
        public static RectInt PlateRect(MenuBackgroundLayer plate, MenuBackgroundStyle style, string title, MenuBitmapFont titleFont)
        {
            if (plate == null) return default;
            GetPlateCaps(plate, out int leftCap, out int rightCap);
            int textWidth = titleFont != null ? titleFont.Measure(title, style.TitleSpaceWidth) : 0;
            int width = textWidth + 2 * style.TitlePadding + leftCap + rightCap;
            int left = titleFont != null
                ? titleFont.CenteredLeft(title, style.TitleCenterX, style.TitleSpaceWidth) - style.TitlePadding - leftCap
                : style.TitleCenterX - width / 2;
            if (width > style.MaxPlateWidth)
            {
                width = style.MaxPlateWidth;
                left = style.TitleCenterX - width / 2;
            }
            int extra = titleFont != null && titleFont.HasMarks(title) ? titleFont.MarkRise : 0;
            return new RectInt(left, style.PlateTop - extra, width, plate.Height + extra);
        }

        /// <summary>Pure composition into bottom-up pixels: recolor → frame layer → plate → title.</summary>
        public static Color32[] Compose(MenuBackgroundLayer background, MenuBackgroundLayer frame, MenuBackgroundLayer plate,
            MenuBackgroundStyle style, string title, bool alternate, MenuBitmapFont titleFont,
            string subtitle = null, MenuBitmapFont subtitleFont = null)
        {
            int width = background.Width, height = background.Height;
            var result = new Color32[background.Pixels.Length];
            Color32 primary = alternate ? style.Secondary : style.Primary;
            Color32 secondary = alternate ? style.Primary : style.Secondary;
            var palette = BuildPalette(style);
            for (int i = 0; i < result.Length; i++)
            {
                var pixel = background.Pixels[i];
                if (Same(pixel, MenuBackgroundStyle.SourcePrimary)) pixel = primary;
                else if (Same(pixel, MenuBackgroundStyle.SourceSecondary)) pixel = secondary;
                else if (palette != null && palette.TryGetValue(Key(pixel), out var mapped)) pixel = mapped;
                if (frame != null)
                {
                    var overlay = frame.Pixels[i];
                    if (style.ShadeAlpha > 0 && overlay.r == 0 && overlay.g == 0 && overlay.b == 0 && overlay.a > 0 && overlay.a < 255)
                        overlay.a = style.ShadeAlpha;
                    pixel = Over(pixel, overlay);
                }
                result[i] = pixel;
            }

            if (plate != null)
                DrawPlate(result, width, height, plate, PlateRect(plate, style, title, titleFont));
            if (titleFont != null && !string.IsNullOrEmpty(title))
                titleFont.DrawCentered(result, width, height, title, style.TitleCenterX, style.TitleTop, style.TitleSpaceWidth);
            if (subtitleFont != null && !string.IsNullOrEmpty(subtitle) && style.SubtitleTop >= 0)
                subtitleFont.DrawCentered(result, width, height, subtitle, style.TitleCenterX, style.SubtitleTop, style.TitleSpaceWidth);
            return result;
        }

        /// <summary>Normal blend matching Aseprite's flattening (truncated toward the destination).</summary>
        public static Color32 Over(Color32 destination, Color32 source)
        {
            if (source.a == 0) return destination;
            if (source.a == 255) return source;
            int a = source.a;
            return new Color32(
                (byte)(destination.r + (source.r - destination.r) * a / 255),
                (byte)(destination.g + (source.g - destination.g) * a / 255),
                (byte)(destination.b + (source.b - destination.b) * a / 255),
                (byte)(a + destination.a * (255 - a) / 255));
        }

        // 9-slice-like stretch: caps are the columns that differ from the centre column (which repeats horizontally);
        // extra height repeats the first interior row that equals the row above it.
        static void DrawPlate(Color32[] target, int width, int height, MenuBackgroundLayer plate, RectInt rect)
        {
            GetPlateCaps(plate, out int leftCap, out int rightCap);
            int middle = plate.Width / 2;
            int extra = rect.height - plate.Height;
            int stretchRow = StretchRow(plate);
            for (int x = 0; x < rect.width; x++)
            {
                int tx = rect.x + x;
                if (tx < 0 || tx >= width) continue;
                int sourceX = x < leftCap ? x : x >= rect.width - rightCap ? plate.Width - (rect.width - x) : middle;
                for (int y = 0; y < rect.height; y++)
                {
                    int ty = rect.y + y;
                    if (ty < 0 || ty >= height) continue;
                    int sourceY = y < stretchRow ? y : y < stretchRow + extra ? stretchRow : y - extra;
                    int index = (height - 1 - ty) * width + tx;
                    target[index] = Over(target[index], plate.At(sourceX, sourceY));
                }
            }
        }

        static int StretchRow(MenuBackgroundLayer plate)
        {
            for (int y = Mathf.Max(1, plate.Height / 3); y < plate.Height; y++)
                if (SameRow(plate, y, y - 1)) return y;
            return plate.Height / 2;
        }

        static void GetPlateCaps(MenuBackgroundLayer plate, out int leftCap, out int rightCap)
        {
            int middle = plate.Width / 2;
            leftCap = 0;
            while (leftCap < middle && !SameColumn(plate, leftCap, middle)) leftCap++;
            rightCap = 0;
            while (rightCap < plate.Width - middle - 1 && !SameColumn(plate, plate.Width - 1 - rightCap, middle)) rightCap++;
        }

        static bool SameColumn(MenuBackgroundLayer layer, int a, int b)
        {
            for (int y = 0; y < layer.Height; y++)
                if (!Same(layer.At(a, y), layer.At(b, y))) return false;
            return true;
        }

        static bool SameRow(MenuBackgroundLayer layer, int a, int b)
        {
            for (int x = 0; x < layer.Width; x++)
                if (!Same(layer.At(x, a), layer.At(x, b))) return false;
            return true;
        }

        static MenuBackgroundLayer Layer(string resource)
        {
            if (string.IsNullOrEmpty(resource)) return null;
            if (Layers.TryGetValue(resource, out var layer)) return layer;
            layer = MenuBackgroundLayer.Load(resource);
            if (layer != null) Layers[resource] = layer;
            return layer;
        }

        // Bounded per style so cycling languages does not keep every generated texture alive.
        static void Remember(string styleId, string key, Sprite[] sprites)
        {
            if (!CacheOrder.TryGetValue(styleId, out var order)) CacheOrder[styleId] = order = new List<string>();
            Cache[key] = sprites;
            order.Remove(key);
            order.Add(key);
            while (order.Count > MaxCachedTitlesPerStyle)
            {
                if (Cache.TryGetValue(order[0], out var old))
                    foreach (var sprite in old)
                    {
                        if (sprite == null) continue;
                        var texture = sprite.texture;
                        Release(sprite);
                        Release(texture);
                    }
                Cache.Remove(order[0]);
                order.RemoveAt(0);
            }
        }

        static void Release(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Object.Destroy(asset); else Object.DestroyImmediate(asset);
        }

        static Dictionary<int, Color32> BuildPalette(MenuBackgroundStyle style)
        {
            if (style.Palette == null) return null;
            var palette = new Dictionary<int, Color32>(style.Palette.Length);
            for (int i = 0; i < MenuBackgroundStyle.SourcePalette.Length && i < style.Palette.Length; i++)
                palette[Key(MenuBackgroundStyle.SourcePalette[i])] = style.Palette[i];
            return palette;
        }

        static int Key(Color32 c) => c.r << 24 | c.g << 16 | c.b << 8 | c.a;

        static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
    }
}
