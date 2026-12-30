using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A tiny widget kit for the stage creator. Everything is placed in pixels of the 256x224
// screen of the game, measured from the top left, and follows the video settings like the
// other menus. Nothing is laid out again unless it changes, which keeps small handhelds fast.
public sealed class StageUi
{
    public const float Width = 256f, Height = 224f;

    // Dark glass, gold lines and cream letters, as in the other menus.
    public static readonly Color Dark = new Color32(10, 14, 36, 255), Panel = new Color32(18, 26, 62, 255), Glass = new Color32(10, 16, 42, 225),
        Button = new Color32(44, 70, 142, 255), Off = new Color32(30, 40, 78, 255), Selected = new Color32(214, 128, 24, 255),
        Focus = new Color32(255, 224, 61, 255), Text = new Color32(248, 240, 206, 255), Soft = new Color32(168, 186, 226, 255),
        Gold = new Color32(242, 184, 13, 255), Good = new Color32(40, 136, 62, 255), Bad = new Color32(178, 44, 52, 255),
        Shade = new Color(0.01f, 0.02f, 0.08f, 0.75f);

    public readonly RectTransform root;
    readonly TMP_FontAsset font, titleFont;
    static Sprite plate, outline, border;
    Rect screen;
    Vector3 scale = Vector3.one;

    public StageUi(Transform parent)
    {
        var go = new GameObject("Interface", typeof(Canvas));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        root = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(go.transform, false);
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.sizeDelta = new Vector2(Width, Height);
        font = Resources.Load<TMP_FontAsset>("Fonts/Retro Gaming SDF");
        titleFont = Resources.Load<TMP_FontAsset>("Fonts/PressStart2P-Regular SDF");
        Fit();
    }

    // Sharp pixels, proportional or stretched: whatever the video settings ask for.
    public void Fit()
    {
        var next = PixelPerfectViewport.ResolveFinalPixelRect(Camera.main);
        if (next == screen || next.width < 1f || next.height < 1f) return;
        screen = next;
        scale = PixelPerfectViewport.ResolveUiScale(next.size, SaveSystem.GetVideoSettings().displayMode);
        // Off the exact middle of the screen pixels, where a neighbour in the sheet could show through.
        root.anchoredPosition = next.center + Vector2.one * 0.02f;
        root.localScale = scale;
    }

    public Vector2 FromScreen(Vector2 point) =>
        new((point.x - screen.center.x) / scale.x + Width * 0.5f, Height * 0.5f - (point.y - screen.center.y) / scale.y);

    public static void Place(RectTransform rect, Rect area)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(area.x, -area.y);
        rect.sizeDelta = area.size;
    }

    public RectTransform Group(string name, Transform parent, Rect area)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Place(rect, area);
        return rect;
    }

    public Image Box(Transform parent, Rect area, Color color, bool flat = false)
    {
        var image = new GameObject("Box", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        Place(image.rectTransform, area);
        image.color = color;
        image.raycastTarget = false;
        if (flat) return image;
        image.sprite = Plate;
        image.type = Image.Type.Sliced;
        return image;
    }

    // A dark window with a gold line around it.
    public Image Window(Transform parent, Rect area, Color color)
    {
        var image = Box(parent, area, color, true);
        var line = Box(parent, area, Gold);
        line.sprite = Border;
        return image;
    }

    public Image Picture(Transform parent, Rect area, Sprite sprite)
    {
        var image = Box(parent, area, Color.white, true);
        image.sprite = sprite;
        image.preserveAspect = true;
        image.enabled = sprite;
        return image;
    }

    public TextMeshProUGUI Label(Transform parent, Rect area, string value, float size = 7f,
        TextAlignmentOptions align = TextAlignmentOptions.Left, Color? color = null, bool wrap = false, bool title = false)
    {
        var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        Place(text.rectTransform, area);
        text.font = title ? titleFont : font;
        text.fontSize = size;
        text.color = color ?? Text;
        text.alignment = align;
        text.raycastTarget = false;
        text.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Truncate;
        // Some languages need more letters. Shrink before cutting anything.
        text.enableAutoSizing = true;
        text.fontSizeMax = size;
        text.fontSizeMin = Mathf.Min(size, 4.5f);
        LocalizedTmpFontFallback.Apply(text);
        text.text = value;
        return text;
    }

    public static Sprite Plate => plate ? plate : plate = Slice(8, 3, (x, y, edge) =>
    {
        if ((x is 0 or 7) && (y is 0 or 7)) return default;
        byte light = edge > 0 ? (byte)215 : y >= x && y > 0 ? (byte)255 : (byte)120;
        return new Color32(light, light, light, 255);
    });

    public static Sprite Border => border ? border : border = Slice(4, 1, (_, _, edge) => edge == 0 ? White : default);

    // The corners that mark the chosen item in the other menus.
    public static Sprite Outline => outline ? outline : outline = Slice(12, 5, (x, y, edge) =>
        Mathf.Min(x, 11 - x) > 4 || Mathf.Min(y, 11 - y) > 4 || edge > 1 ? default : edge == 0 ? White : new Color32(0, 0, 0, 255));

    static readonly Color32 White = new(255, 255, 255, 255);

    static Sprite Slice(int size, float edges, Func<int, int, int, Color32> paint)
    {
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            pixels[y * size + x] = paint(x, y, Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y)));
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect, Vector4.one * edges);
        sprite.hideFlags = HideFlags.DontSave;
        return sprite;
    }
}

// Anything on a page that can be pressed.
public sealed class StageWidget
{
    public Rect area;
    public RectTransform rect;
    public Image back, icon;
    public TextMeshProUGUI label;
    public Action press;
    public Action<int> adjust;       // Left and right change a value instead of moving away.
    public Action focused;
    public Func<Vector2Int, StageWidget> next; // Where a direction leads. Nothing leaves it to the page, itself stays.
    public Func<string> hint;
    public Action<StageWidget> refresh;
    public bool enabled = true, scrolls;
    public bool mouseOnly;           // B does the same on a pad.
    public bool grab, grabbed;       // Press first, then the directions change the value.
    public Color color = StageUi.Button;

    public void Show(bool on, bool selected = false)
    {
        enabled = on;
        if (back) back.color = selected || grabbed ? StageUi.Selected : on ? color : StageUi.Off;
        var tint = on ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        if (icon) icon.color = tint;
        if (label) label.color = on ? StageUi.Text : StageUi.Soft;
    }
}

// One screen or dialog. Pages stack, and only the one on top listens.
public sealed class StagePage
{
    public readonly StageUi ui;
    public readonly RectTransform root;
    public readonly List<StageWidget> widgets = new();
    public Action back;                 // B, Escape or the right mouse button.
    public Action closed;
    public Action<float> animate;
    public Func<bool> tick;             // True when the page used this frame's input itself.
    public Func<Vector2Int, bool> leave; // Asked when no widget lies in a direction.
    public bool dismissible;            // A click outside closes it.
    public Rect window;
    readonly Image frame;

    Rect scrollArea;
    float scroll, contentHeight, rowHeight;
    Image bar;

    public StageWidget Focus { get; private set; }

    public StagePage(StageUi ui, string name, bool dim = false)
    {
        this.ui = ui;
        window = new Rect(0, 0, StageUi.Width, StageUi.Height);
        root = ui.Group(name, ui.root, window);
        if (dim) ui.Box(root, window, StageUi.Shade, true);
        frame = ui.Box(root, default, Color.white);
        frame.sprite = StageUi.Outline;
        frame.enabled = false;
    }

    public StageWidget Add(Rect area, string text = null, Sprite icon = null, Action press = null, Color? color = null,
        Action<StageWidget> refresh = null, Func<string> hint = null, float size = 7f, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var widget = new StageWidget { area = area, press = press, refresh = refresh, hint = hint, color = color ?? StageUi.Button };
        widget.rect = ui.Group("Widget", root, area);
        widget.back = ui.Box(widget.rect, new Rect(0, 0, area.width, area.height), widget.color);
        float left = 0f;
        if (icon != null)
        {
            float side = Mathf.Min(area.width, area.height) >= 34f ? 32f : Mathf.Min(area.height, 16f);
            left = text == null ? (area.width - side) * 0.5f : 2f;
            widget.icon = ui.Picture(widget.rect, new Rect(left, (area.height - side) * 0.5f, side, side), icon);
            left += side + 2f;
        }
        if (text != null)
        {
            if (icon == null) left = 2f;
            widget.label = ui.Label(widget.rect, new Rect(left, 0f, area.width - left - 2f, area.height), text, size, align);
        }
        widgets.Add(widget);
        refresh?.Invoke(widget);
        frame.transform.SetAsLastSibling();
        return widget;
    }

    public void Refresh()
    {
        foreach (var widget in widgets) widget.refresh?.Invoke(widget);
    }

    public void Remove(Predicate<StageWidget> match)
    {
        for (int i = widgets.Count - 1; i >= 0; i--)
        {
            if (!match(widgets[i])) continue;
            if (Focus == widgets[i]) SetFocus(null);
            UnityEngine.Object.Destroy(widgets[i].rect.gameObject);
            widgets.RemoveAt(i);
        }
    }

    public void Close()
    {
        if (root) UnityEngine.Object.Destroy(root.gameObject);
        closed?.Invoke();
    }

    // ----- Scrolling -----
    // Rows snap to the area, so no mask is needed.

    public void Scrollable(Rect area, float content, float row, float start = 0f)
    {
        scrollArea = area;
        contentHeight = content;
        rowHeight = row;
        if (bar) UnityEngine.Object.Destroy(bar.gameObject);
        bar = content > area.height ? ui.Box(root, default, StageUi.Gold, true) : null;
        scroll = 0f;
        ScrollTo(start);
    }

    public float ScrollValue => scroll;
    public bool CanScroll => bar;
    public bool OverScroll(Vector2 point) => bar && new Rect(scrollArea.x, scrollArea.y, scrollArea.width + 6f, scrollArea.height).Contains(point);
    public void ScrollRows(int rows) => ScrollTo(scroll + rows * rowHeight);

    // The bar is thin, so a finger may also land beside it.
    public bool OverBar(Vector2 point) => bar && new Rect(scrollArea.xMax, scrollArea.y - 4f, 11f, scrollArea.height + 8f).Contains(point);

    // Follows a finger. The list still moves by whole rows.
    public void DragTo(float value)
    {
        if (Mathf.Abs(value - scroll) >= rowHeight * 0.5f) ScrollTo(value);
    }

    // Puts the middle of the bar at this height.
    public void DragBar(float y)
    {
        float size = bar.rectTransform.sizeDelta.y, way = scrollArea.height - size;
        if (way > 0f) DragTo(Mathf.Clamp01((y - scrollArea.y - size * 0.5f) / way) * MaxScroll);
    }

    float MaxScroll => Mathf.Max(0f, Mathf.Ceil((contentHeight - scrollArea.height) / Mathf.Max(1f, rowHeight)) * rowHeight);

    void ScrollTo(float value)
    {
        float max = MaxScroll;
        scroll = Mathf.Clamp(Mathf.Round(value / Mathf.Max(1f, rowHeight)) * rowHeight, 0f, max);
        foreach (var widget in widgets)
        {
            if (!widget.scrolls) continue;
            var area = Seen(widget);
            bool visible = Inside(area);
            if (widget.rect.gameObject.activeSelf != visible) widget.rect.gameObject.SetActive(visible);
            if (visible) StageUi.Place(widget.rect, area);
        }
        if (bar)
        {
            float size = scrollArea.height * scrollArea.height / (max + scrollArea.height);
            StageUi.Place(bar.rectTransform, new Rect(scrollArea.xMax + 1f, scrollArea.y + (scrollArea.height - size) * (max > 0 ? scroll / max : 0f), 4f, size));
        }
        PlaceFrame();
        ShowMore();
    }

    // Arrows that blink where the list goes on.
    void ShowMore()
    {
        if (!bar) { if (above) above.gameObject.SetActive(false); if (below) below.gameObject.SetActive(false); return; }
        above ??= More(StageIcon.Up);
        below ??= More(StageIcon.Down);
        StageUi.Place(above, new Rect(scrollArea.xMax - 34f, scrollArea.y - 7f, 28f, 12f));
        StageUi.Place(below, new Rect(scrollArea.xMax - 34f, scrollArea.yMax - 6f, 28f, 12f));
        above.gameObject.SetActive(blink && scroll > 0.5f);
        below.gameObject.SetActive(blink && scroll + scrollArea.height < contentHeight - 0.5f);
        above.SetAsLastSibling();
        below.SetAsLastSibling();
    }

    RectTransform More(StageIcon icon)
    {
        var sign = ui.Group("More", root, new Rect(0f, 0f, 28f, 12f));
        ui.Box(sign, new Rect(0f, 0f, 28f, 12f), StageUi.Gold, true).raycastTarget = false;
        ui.Box(sign, new Rect(1f, 1f, 26f, 10f), StageUi.Dark, true).raycastTarget = false;
        var picture = ui.Picture(sign, new Rect(6f, -2f, 16f, 16f), StageIcons.Get(icon));
        picture.color = StageUi.Gold;
        picture.raycastTarget = false;
        return sign;
    }

    Rect Seen(StageWidget widget)
    {
        var area = widget.area;
        if (widget.scrolls) area.y -= scroll;
        return area;
    }

    bool Inside(Rect area) => area.yMin >= scrollArea.yMin - 0.5f && area.yMax <= scrollArea.yMax + 0.5f;

    // ----- Focus -----

    public void SetFocus(StageWidget widget)
    {
        if (Focus == widget) return;
        Focus = widget;
        if (widget != null && widget.scrolls && !Inside(Seen(widget)))
            ScrollTo(widget.area.y < scrollArea.y + scroll ? widget.area.y - scrollArea.y : widget.area.yMax - scrollArea.yMax + rowHeight * 0.49f);
        PlaceFrame();
        widget?.focused?.Invoke();
    }

    public void FocusFirst() => SetFocus(widgets.Find(widget => widget.enabled && !widget.mouseOnly));

    float grow = 1f;
    bool blink = true;
    RectTransform above, below;

    // The corners breathe, so the eye finds them at once.
    public void Pulse(float time)
    {
        bool lit = (int)(time * 2.5f) % 2 == 0;
        if (lit != blink) { blink = lit; ShowMore(); }
        float next = Focus == null || (int)(time * 3f) % 2 == 0 ? 1f : 0f;
        if (next == grow) return;
        grow = next;
        PlaceFrame();
    }

    void PlaceFrame()
    {
        if (!frame) return;
        frame.enabled = Focus != null && (!Focus.scrolls || Inside(Seen(Focus)));
        if (!frame.enabled) return;
        var area = Seen(Focus);
        StageUi.Place(frame.rectTransform, new Rect(area.x - grow, area.y - grow, area.width + 2f * grow, area.height + 2f * grow));
        frame.transform.SetAsLastSibling();
    }

    public StageWidget At(Vector2 point)
    {
        for (int i = widgets.Count - 1; i >= 0; i--)
        {
            var widget = widgets[i];
            if (widget.press == null && widget.adjust == null) continue;
            var area = Seen(widget);
            if (area.Contains(point) && (!widget.scrolls || Inside(area))) return widget;
        }
        return null;
    }

    // Moves to the closest widget in a direction.
    public bool Move(Vector2Int step)
    {
        var chosen = Focus?.next?.Invoke(step);
        if (chosen == null) return Closest(step);
        bool moves = chosen != Focus;
        SetFocus(chosen);
        return moves;
    }

    bool Closest(Vector2Int step) => Move(step, Focus != null ? Seen(Focus) : new Rect(window.center, Vector2.zero), Focus);

    public bool Move(Vector2Int step, Rect from, StageWidget source = null)
    {
        StageWidget best = null;
        float bestScore = float.MaxValue;
        foreach (var widget in widgets)
        {
            if (widget == source || widget.mouseOnly || !widget.enabled && widget.hint == null) continue;
            var to = Seen(widget);
            bool sameList = source != null && source.scrolls && widget.scrolls;
            if (widget.scrolls && !Inside(to) && !sameList) continue;
            float along = step.x > 0 ? to.xMin - from.xMax : step.x < 0 ? from.xMin - to.xMax
                : step.y > 0 ? to.yMin - from.yMax : from.yMin - to.yMax;
            if (along < -2f) continue;
            float across = step.x != 0
                ? Mathf.Max(0f, Mathf.Max(to.yMin - from.yMax, from.yMin - to.yMax))
                : Mathf.Max(0f, Mathf.Max(to.xMin - from.xMax, from.xMin - to.xMax));
            float drift = step.x != 0 ? Mathf.Abs(to.center.y - from.center.y) : Mathf.Abs(to.center.x - from.center.x);
            float score = Mathf.Max(0f, along) + across * 4f + drift * 0.3f - (sameList ? 6f : 0f);
            if (score >= bestScore) continue;
            bestScore = score;
            best = widget;
        }
        if (best == null) return leave != null && leave(step);
        SetFocus(best);
        return true;
    }
}
