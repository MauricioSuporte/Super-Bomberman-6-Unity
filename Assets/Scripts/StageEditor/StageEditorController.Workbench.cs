using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The page where a stage is built: the board, one row of tools below it and the piece in hand on the right.
// All pieces live in a window of their own, one press of Select away.
public sealed partial class StageEditorController
{
    enum Tool { Brush, Eraser, Bucket, Rectangle, Select, Pick, Swap }
    enum Tab { Ground, Walls, Blocks, Gimmicks, Starts, Stage, Enemies, Boss }
    enum Stroke { None, Paint, Erase, Rectangle, Marquee, Move }

    const float Side = 212f, ToolsTop = 194f, Tile = 24f;
    const int Recent = 10;
    static readonly Tab[] battleTabs = { Tab.Ground, Tab.Walls, Tab.Blocks, Tab.Gimmicks, Tab.Starts, Tab.Stage };
    static readonly Tab[] adventureTabs = { Tab.Ground, Tab.Walls, Tab.Blocks, Tab.Gimmicks, Tab.Enemies, Tab.Starts, Tab.Boss, Tab.Stage };
    Tab[] Tabs => draft.Stage.InAdventure ? adventureTabs : battleTabs;
    // Two more kinds of pieces take the place of two that were used before.
    int RecentShown => draft.Stage.InAdventure ? 8 : Recent;
    const string Arrow = "#8FA8E0", Value = "#FFE03D";

    StagePage workbench, palette;
    StageWidget boardWidget, handWidget;
    TextMeshProUGUI status, titleText, handName, infoTitle, infoText;
    Image infoPicture;
    readonly List<StageWidget> side = new();

    // These outlive a test round, like the draft itself.
    static Tool tool;
    static Tab tab;
    static StageBrush brush = StageBrush.Of(StageLayer.Block);
    static readonly StageBrush[] tabBrush = new StageBrush[8];
    static readonly StageBrush[] recent = new StageBrush[Recent];
    static readonly int[] recentUse = new int[Recent];
    static bool brushesReady, adventureBrushes;
    static int hidden, seed = 1, uses;
    static bool lines = true, randomBlocks = true, weather;

    static Vector2Int hover = new(CustomStage.Width / 2, CustomStage.Height / 2);
    Stroke stroke;
    Vector2Int strokeStart, strokeLast;
    bool refused, turnOnPress, latched;
    RectInt? selection;
    StageArea stamp, clipboard;
    Vector2Int stampOffset;
    bool cutting;
    int statusVersion = -1;
    Vector2Int statusCell;

    bool ShownLayer(StageLayer layer) => (hidden & 1 << (int)layer) == 0;

    static void ReadyBrushes(bool adventure)
    {
        if (brushesReady && adventureBrushes == adventure) return;
        brushesReady = true;
        adventureBrushes = adventure;
        tabBrush[0] = StageBrush.Of(StageLayer.Ground);
        tabBrush[1] = StageBrush.Of(StageLayer.Wall);
        tabBrush[2] = StageBrush.Of(StageLayer.Block);
        tabBrush[3] = StageBrush.Of(StageGimmick.Spring);
        tabBrush[4] = new StageBrush { layer = StageLayer.Start, turn = '0' };
        tabBrush[(int)Tab.Enemies] = StageBrush.Of(StageLayer.Enemy, "RedRobot");
        // The pieces beside the board begin with one of each kind.
        var first = new[]
        {
            tabBrush[1], tabBrush[2], new StageBrush { layer = StageLayer.Block, symbol = CustomStage.Clear, turn = '0' }, tabBrush[0],
            tabBrush[3], StageBrush.Of(StageGimmick.Belts[1]), StageBrush.Of(StageGimmick.PortalBlue), StageBrush.Of(StageGimmick.Powder),
            StageBrush.Of(StageGimmick.Dynamite), StageBrush.Of(StageGimmick.Geyser)
        };
        if (adventure)
        {
            first[4] = tabBrush[(int)Tab.Enemies];
            first[5] = StageBrush.Of(StageLayer.Enemy, "CrazyCup");
            first[6] = StageBrush.Of(StageLayer.Enemy, "Chameleon");
            first[7] = tabBrush[3];
        }
        for (int i = 0; i < Recent; i++) { recent[i] = first[i]; recentUse[i] = -i; }
        tab = Tab.Walls;
        brush = tabBrush[1];
    }

    void OpenWorkbench()
    {
        ReadyBrushes(draft.Stage.InAdventure);
        if (Array.IndexOf(Tabs, tab) < 0) tab = Tab.Walls;
        selection = null;
        stamp = null;
        stroke = Stroke.None;
        var page = workbench = Open("Workbench");
        page.back = () =>
        {
            // B first drops whatever is in hand, then returns to the board.
            if (stamp != null || selection.HasValue) DropSelection();
            else if (page.Focus != boardWidget) page.SetFocus(boardWidget);
            else OpenStageMenu();
        };
        page.closed = () => { workbench = null; board.Visible = false; };
        page.tick = TickWorkbench;
        board.Visible = true;

        var area = StageBoard.Area;
        ui.Box(page.root, new Rect(0f, 0f, StageUi.Width, area.y), StageUi.Dark, true);
        ui.Box(page.root, new Rect(0f, area.y, area.x, area.height), StageUi.Dark, true);
        ui.Box(page.root, new Rect(0f, area.yMax, StageUi.Width, StageUi.Height - area.yMax), StageUi.Dark, true);
        ui.Box(page.root, new Rect(area.xMax, area.y, StageUi.Width - area.xMax, area.height), StageUi.Panel, true);
        var line = ui.Box(page.root, new Rect(area.x - 1f, area.y - 1f, area.width + 2f, area.height + 2f), StageUi.Gold);
        line.sprite = StageUi.Border;

        boardWidget = page.Add(area, null, null, () => { }, Color.clear);
        BuildTopBar(page);
        BuildTools(page);
        BuildSide(page);
        page.SetFocus(boardWidget);
        ShowInfo();
        statusVersion = -1;
    }

    static StageIcon TabIcon(Tab item) => item switch
    {
        Tab.Ground => StageIcon.Ground, Tab.Walls => StageIcon.Wall, Tab.Blocks => StageIcon.Block,
        Tab.Gimmicks => StageIcon.Gimmick, Tab.Starts => StageIcon.Start,
        Tab.Enemies => StageIcon.Enemy, Tab.Boss => StageIcon.Boss, _ => StageIcon.Settings
    };

    void BuildTopBar(StagePage page)
    {
        page.Add(new Rect(0f, 0f, 16f, 16f), null, StageIcons.Get(StageIcon.Menu), OpenStageMenu, hint: () => StageText.Get("Menu"));
        titleText = ui.Label(page.root, new Rect(18f, 0f, 58f, 16f), "", 7f, color: StageUi.Focus);
        float x = 77f;
        void Next(StageIcon icon, Action press, string hint, Action<StageWidget> refresh = null)
        {
            page.Add(new Rect(x, 0f, 16f, 16f), null, StageIcons.Get(icon), press, null, refresh, () => StageText.Get(hint));
            x += 16f;
        }
        Next(StageIcon.Undo, Undo, "Undo", w => w.Show(draft.CanUndo));
        Next(StageIcon.Redo, Redo, "Redo", w => w.Show(draft.CanRedo));
        x += 3f;
        foreach (var layer in new[] { StageLayer.Ground, StageLayer.Wall, StageLayer.Block, StageLayer.Gimmick })
        {
            var one = layer;
            var icon = StageIcons.Get(TabIcon(LayerTab(layer)));
            Next(StageIcon.Eye, () => { hidden ^= 1 << (int)one; }, "Show" + layer, w =>
            {
                bool on = ShownLayer(one);
                w.Show(true);
                w.back.color = on ? StageUi.Button : StageUi.Off;
                w.icon.sprite = on ? icon : StageIcons.Get(StageIcon.EyeOff);
            });
        }
        page.Add(new Rect(177f, 0f, 24f, 16f), "0", StageIcons.Get(StageIcon.Warn), OpenIssues, refresh: w =>
        {
            int count = draft.Layout.Issues.Count;
            w.Show(count > 0);
            w.icon.sprite = StageIcons.Get(count > 0 ? StageIcon.Warn : StageIcon.Check);
            w.icon.color = Color.white;
            w.label.text = count > 0 ? Mathf.Min(count, 9).ToString() : "";
        }, hint: () => StageText.Get(draft.Layout.Issues.Count > 0 ? "Issues" : "IssuesNone"));
        page.Add(new Rect(201f, 0f, 16f, 16f), null, StageIcons.Get(StageIcon.Save), () => Save(), refresh: w => w.Show(draft.Dirty), hint: () => StageText.Get("Save"));
        page.Add(new Rect(217f, 0f, 39f, 16f), StageText.Get("Test"), null, TestPlay, StageUi.Good, hint: () => StageText.Get("TestHint"));
    }

    void BuildTools(StagePage page)
    {
        const float size = 16f;
        float x = 2f;
        void Next(StageIcon icon, Action press, string hint, Action<StageWidget> refresh = null)
        {
            page.Add(new Rect(x, ToolsTop, size, size), null, StageIcons.Get(icon), press, null, refresh, () => StageText.Get(hint));
            x += size + 1f;
        }
        void Mode(Tool mode, StageIcon icon) => Next(icon, () => SetTool(mode), "Tool" + mode, w => w.Show(true, tool == mode));
        Mode(Tool.Brush, StageIcon.Brush);
        Mode(Tool.Eraser, StageIcon.Eraser);
        Mode(Tool.Bucket, StageIcon.Bucket);
        Mode(Tool.Rectangle, StageIcon.Rectangle);
        Mode(Tool.Select, StageIcon.Select);
        Mode(Tool.Pick, StageIcon.Pick);
        Mode(Tool.Swap, StageIcon.Swap);
        x += 5f;
        Next(StageIcon.Turn, () => TurnHand(1), "Turn");
        Next(StageIcon.FlipX, () => FlipHand(true), "FlipX");
        Next(StageIcon.FlipY, () => FlipHand(false), "FlipY");
        x += 5f;
        Next(StageIcon.MirrorNone, () =>
        {
            draft.Mirror = (StageMirror)(((int)draft.Mirror + 1) % 4);
            Toast(StageText.Get("Mirror" + draft.Mirror));
        }, "Mirror", w =>
        {
            w.Show(true, draft.Mirror != StageMirror.None);
            w.icon.sprite = StageIcons.Get(StageIcon.MirrorNone + (int)draft.Mirror);
        });
        Next(StageIcon.Dice, () => { seed++; randomBlocks = true; }, "Reroll");
        Next(StageIcon.Grid, () => lines = !lines, "Grid", w => w.Show(true, lines));
        Next(StageIcon.Help, () => OpenHelp(), "Help");
        status = ui.Label(page.root, new Rect(3f, 210f, 250f, 14f), "", 6f, TextAlignmentOptions.Left, StageUi.Text, true);
    }

    void SetTool(Tool mode)
    {
        tool = mode;
        stamp = null;
        if (mode != Tool.Select) selection = null;
        ShowInfo();
        statusVersion = -1;
        if (!pointing) workbench.SetFocus(boardWidget);
    }

    // ----- The column on the right: kinds of pieces, the one in hand and the last ones used -----

    void BuildSide(StagePage page)
    {
        side.Clear();
        sideMode = -1;
        var tabs = Tabs;
        for (int i = 0; i < tabs.Length; i++)
        {
            var item = tabs[i];
            page.Add(new Rect(Side + i % 2 * 22f, 17f + i / 2 * 17f, 21f, 16f), null, StageIcons.Get(TabIcon(item)), () => OpenPalette(item),
                refresh: w => w.Show(true, item == LayerTab(brush.layer)), hint: () => StageText.Get("Tab" + item));
        }
        float y = 18f + tabs.Length / 2 * 17f;
        sideTop = y + 39f;
        handWidget = page.Add(new Rect(Side, y, 25f, 25f), null, StageIcons.Get(StageIcon.Block), () => OpenPalette(LayerTab(brush.layer)), StageUi.Selected,
            hint: () => $"{HandName()}: {StageText.Get("HandHint")}");
        page.Add(new Rect(Side + 26f, y, 17f, 25f), null, StageIcons.Get(StageIcon.Star), () => UseEverywhere(brush),
            refresh: w => w.Show(CanUseEverywhere(brush)), hint: () => StageText.Get("UseEverywhereHint"));
        handName = ui.Label(page.root, new Rect(Side, y + 26f, 43f, 12f), "", 6f, TextAlignmentOptions.Center, StageUi.Focus, true);
    }

    int sideMode = -1;
    float sideTop;

    // The last pieces, or what can be done with the selected part.
    void ShowInfo()
    {
        if (workbench == null) return;
        int mode = stamp != null ? 2 : selection.HasValue ? 1 : 0;
        Describe(brush, out _, out _, out var picture);
        handWidget.icon.sprite = mode > 0 ? StageIcons.Get(StageIcon.Select) : picture;
        handWidget.icon.enabled = true;
        TurnPicture(handWidget.icon.rectTransform, mode == 0 && brush.layer is StageLayer.Ground or StageLayer.Wall ? brush.turn - '0' : 0);
        handName.text = mode > 0 ? StageText.Get("Selection") : HandName();
        if (mode != sideMode) BuildSideMode(mode);
        workbench.Refresh();
    }

    void BuildSideMode(int mode)
    {
        sideMode = mode;
        var page = workbench;
        bool held = side.Contains(page.Focus);
        page.Remove(side.Contains);
        side.Clear();
        if (held) page.SetFocus(boardWidget);
        float top = sideTop;
        void Button(int index, StageIcon icon, string key, Action press, Color? color = null) =>
            side.Add(page.Add(new Rect(Side, top + index * 17f, 43f, 16f), StageText.Get(key), StageIcons.Get(icon), press, color, hint: () => StageText.Get(key), size: 6f));
        switch (mode)
        {
            case 1:
                Button(0, StageIcon.Copy, "Copy", () => CopySelection(false));
                Button(1, StageIcon.Select, "Move", () => CopySelection(true));
                Button(2, StageIcon.Trash, "Delete", DeleteSelection, StageUi.Bad);
                Button(3, StageIcon.Cross, "Drop", DropSelection);
                break;
            case 2:
                Button(0, StageIcon.Cross, "Drop", DropSelection);
                break;
            default:
                for (int i = 0; i < RecentShown; i++)
                {
                    int index = i;
                    var widget = page.Add(new Rect(Side + i % 2 * 22f, top + i / 2 * 17f, 21f, 16f), null, StageIcons.Get(StageIcon.Block), () => Choose(recent[index]),
                        refresh: w =>
                        {
                            var item = recent[index];
                            w.color = item.layer == StageLayer.Gimmick ? GroupColor(StageGimmick.Find(item.symbol).group) : StageUi.Button;
                            w.Show(true, Alike(item, brush));
                            Describe(item, out _, out _, out var picture);
                            w.icon.sprite = picture;
                            w.icon.enabled = picture;
                        }, hint: () => { Describe(recent[index], out string name, out string text, out _); return $"{name}: {text}"; });
                    side.Add(widget);
                }
                break;
        }
    }

    string HandName()
    {
        Describe(brush, out string name, out _, out _);
        return name;
    }

    // The same piece, whatever side it faces.
    bool Alike(StageBrush a, StageBrush b)
    {
        if (a.layer != b.layer) return false;
        if (a.layer == StageLayer.Gimmick) return StageGimmick.Find(a.symbol).key == StageGimmick.Find(b.symbol)?.key;
        return a.symbol == b.symbol && a.start == b.start && SameTile(a, b);
    }

    void Remember(StageBrush item)
    {
        if (item.layer == StageLayer.Start) return;
        int slot = 0;
        for (int i = 0; i < RecentShown; i++)
        {
            if (Alike(recent[i], item)) { slot = i; break; }
            if (recentUse[i] < recentUse[slot]) slot = i;
        }
        // Pieces keep their place, so the hand learns where they are.
        recent[slot] = item;
        recentUse[slot] = ++uses;
    }

    void Choose(StageBrush next)
    {
        brush = next;
        tab = LayerTab(next.layer);
        tabBrush[(int)tab] = next;
        Remember(next);
        weather = false;
        hidden &= ~(1 << (int)next.layer);
        if (tool is Tool.Select or Tool.Pick or Tool.Eraser) tool = Tool.Brush;
        stamp = null;
        selection = null;
        ShowInfo();
        statusVersion = -1;
        // With a pad the next thing to do is to place it.
        if (!pointing) workbench.SetFocus(boardWidget);
    }

    bool CanUseEverywhere(StageBrush item) =>
        item.layer is StageLayer.Ground or StageLayer.Wall or StageLayer.Block && item.symbol != CustomStage.Clear && item.tile != null && draft.Default(item.layer) != item.tile;

    void UseEverywhere(StageBrush item)
    {
        if (!CanUseEverywhere(item)) { Play(deniedSound, 0.6f); return; }
        draft.SetDefault(item.layer, item.tile);
        Toast(StageText.Get("UseEverywhereDone"));
        ShowInfo();
    }

    bool SameTile(StageBrush a, StageBrush b)
    {
        if (a.layer is StageLayer.Start || a.symbol == CustomStage.Clear) return true;
        return (a.tile ?? draft.Default(a.layer)) == (b.tile ?? draft.Default(b.layer));
    }

    // Powder, fuses and rails are dark. Light cells make them stand out.
    static Color GroupColor(StageGimmick.Group group) => group switch
    {
        StageGimmick.Group.Movement => new Color32(112, 140, 214, 255),
        StageGimmick.Group.Explosive => new Color32(204, 128, 112, 255),
        StageGimmick.Group.Solid => new Color32(142, 146, 160, 255),
        StageGimmick.Group.Light => new Color32(116, 172, 122, 255),
        _ => new Color32(166, 122, 196, 255)
    };

    void Describe(StageBrush item, out string name, out string text, out Sprite picture)
    {
        if (item.layer == StageLayer.Enemy)
        {
            name = StageFoes.Title(item.tile).ToUpperInvariant();
            text = StageText.Get("EnemyInfo");
            picture = StageFoes.Icon(item.tile) ?? StageIcons.Get(StageIcon.Enemy);
        }
        else if (item.layer == StageLayer.Start && item.start == StageDraft.Portal)
        {
            name = StageText.Get("PortalPlace");
            text = StageText.Get("PortalPlaceInfo");
            picture = StageIcons.Get(StageIcon.Portal);
        }
        else if (item.layer == StageLayer.Start && item.start == CustomStage.BossStart && draft.Stage.InAdventure)
        {
            name = StageText.Get("BossPlace");
            text = StageText.Get("BossPlaceInfo");
            picture = StageIcons.Get(StageIcon.Boss);
        }
        else if (item.layer == StageLayer.Start)
        {
            name = string.Format(StageText.Get("StartName"), item.start + 1);
            text = StageText.Get("StartInfo");
            picture = StageIcons.Get(StageIcon.Start1 + item.start);
        }
        else if (item.layer == StageLayer.Gimmick)
        {
            string key = StageGimmick.Find(item.symbol).key;
            name = StageText.Get(key);
            text = StageText.Get(key + "Info");
            picture = StagePainter.Icon(item.symbol);
        }
        else if (item.symbol == CustomStage.Clear)
        {
            name = StageText.Get("Clear");
            text = StageText.Get("ClearInfo");
            picture = StageIcons.Get(StageIcon.Clear);
        }
        else
        {
            string id = item.tile ?? draft.Default(item.layer);
            name = TileName(id);
            text = StageText.Get(item.layer + "Info");
            picture = StagePainter.Picture(item.layer switch { StageLayer.Ground => StageTiles.Ground(id), StageLayer.Wall => StageTiles.Wall(id), _ => StageTiles.Block(id) });
        }
    }

    // Pictures hang from their top left corner, so turning one also needs a new corner.
    static void TurnPicture(RectTransform rect, int turn)
    {
        if (rect.pivot != Vector2.one * 0.5f)
        {
            rect.pivot = Vector2.one * 0.5f;
            rect.anchoredPosition += new Vector2(rect.sizeDelta.x, -rect.sizeDelta.y) * 0.5f;
        }
        rect.localRotation = Quaternion.Euler(0f, 0f, -90f * (turn & 3));
        rect.localScale = new Vector3(turn >= 4 ? -1f : 1f, 1f, 1f);
    }

    static string TileName(string id) => id.StartsWith(StageTiles.UserPrefix) ? id.Substring(1) : StageText.Look(id);

    // ----- The window with every piece -----

    void OpenPalette(Tab next)
    {
        FinishHand();
        tab = next;
        var page = palette = Open("Palette", true);
        page.window = new Rect(4f, 3f, 248f, 218f);
        page.dismissible = true;
        page.closed = () => { palette = null; statusVersion = -1; if (workbench != null) ShowInfo(); };
        StageBrush? shown = null;
        page.tick = () =>
        {
            if (Shortcuts(true)) return true;
            if (page.Focus is { grabbed: true }) return false;
            if (undoDown || pickDown) { Play(moveSound); var tabs = Tabs; Switch(tabs[(Array.IndexOf(tabs, tab) + (pickDown ? 1 : tabs.Length - 1)) % tabs.Length]); return true; }
            if (turnDown) { if (shown is { } item) { UseEverywhere(item); page.Refresh(); } return true; }
            if (selectDown || startDown) { Back(page); return true; }
            return false;
        };
        ui.Window(page.root, page.window, StageUi.Panel);
        const float left = 8f, width = 238f, top = 37f, height = 5f * Tile;
        ui.Label(page.root, new Rect(left, 6f, 12f, 16f), Controls("{L}"), 6.5f, TextAlignmentOptions.Center, StageUi.Soft);
        ui.Label(page.root, new Rect(left + 212f, 6f, 12f, 16f), Controls("{R}"), 6.5f, TextAlignmentOptions.Center, StageUi.Soft);
        float pitch = 198f / Tabs.Length;
        for (int i = 0; i < Tabs.Length; i++)
        {
            var item = Tabs[i];
            page.Add(new Rect(left + 13f + i * pitch, 6f, pitch - 1f, 16f), null, StageIcons.Get(TabIcon(item)), () => Switch(item), refresh: w => w.Show(true, tab == item)).mouseOnly = true;
        }
        page.Add(new Rect(233f, 6f, 16f, 16f), null, StageIcons.Get(StageIcon.Cross), Close, StageUi.Bad).mouseOnly = true;
        ui.Label(page.root, new Rect(left, 24f, width, 11f), StageText.Get("Tab" + tab), 8.5f, TextAlignmentOptions.Center, StageUi.Focus);
        ui.Box(page.root, new Rect(5f, 159f, 246f, 1f), StageUi.Gold, true);
        ui.Box(page.root, new Rect(5f, 160f, 246f, 60f), StageUi.Dark, true);
        infoPicture = ui.Picture(page.root, new Rect(left + 1f, 164f, 32f, 32f), null);
        infoTitle = ui.Label(page.root, new Rect(left + 38f, 162f, 200f, 9f), "", 7f, TextAlignmentOptions.Left, StageUi.Focus);
        infoText = ui.Label(page.root, new Rect(left + 38f, 172f, 200f, 29f), "", 6.5f, TextAlignmentOptions.TopLeft, null, true);
        float y = top, start = 0f;
        StageWidget first = null;

        StageWidget Add(Rect area, string text, Sprite icon, Action press, Action<StageWidget> refresh = null, Color? color = null, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var widget = page.Add(area, text, icon, press, color, refresh, null, 7f, align);
            widget.scrolls = true;
            return widget;
        }
        void Info(string title, string text, Sprite picture)
        {
            infoTitle.text = title;
            infoText.text = text;
            infoPicture.sprite = picture;
            infoPicture.enabled = picture;
        }
        void Explain(string key, StageIcon icon) { shown = null; Info(StageText.Get(key), StageText.Get(key + "Info"), StageIcons.Get(icon)); }
        const int columns = 9;
        const float step = 26f;
        int slot = 0;
        void Cell(Sprite picture, StageBrush item, bool starred = false)
        {
            var area = new Rect(left + slot % columns * step, y + slot / columns * Tile, step - 1f, Tile - 1f);
            slot++;
            // A piece that was turned comes back the way it was left.
            var chosen = Alike(item, tabBrush[(int)tab]) ? tabBrush[(int)tab] : item;
            var widget = Add(area, null, picture, () => { Close(); Choose(chosen); }, w => w.Show(true, Alike(item, brush)),
                item.layer == StageLayer.Gimmick ? GroupColor(StageGimmick.Find(item.symbol).group) : null);
            if (starred || item.layer is StageLayer.Ground or StageLayer.Wall or StageLayer.Block && item.tile != null)
            {
                // A star marks the tile that empty cells and random blocks use.
                var star = ui.Picture(widget.rect, new Rect(step - 10f, 0f, 9f, 9f), StageIcons.Get(StageIcon.Star));
                var refresh = widget.refresh;
                widget.refresh = w => { refresh(w); star.enabled = draft.Default(item.layer) == item.tile; };
                widget.refresh(widget);
            }
            widget.focused = () =>
            {
                shown = item;
                Describe(item, out string name, out string text, out _);
                Info(name, text, picture);
            };
            if (Alike(item, tabBrush[(int)tab])) { first = widget; start = area.y - top; }
        }
        void NewRow()
        {
            y += Mathf.Ceil(slot / (float)columns) * Tile;
            slot = 0;
        }

        switch (tab)
        {
            case Tab.Ground: Tiles(StageLayer.Ground, StageUserTiles.Kind.Ground, StageTiles.HasGround, StageTiles.Ground); break;
            case Tab.Walls: Tiles(StageLayer.Wall, StageUserTiles.Kind.Walls, StageTiles.HasWall, StageTiles.Wall); break;
            case Tab.Blocks:
                var density = Add(new Rect(left, y, 9f * step - 1f, Tile - 5f), "", StageIcons.Get(StageIcon.Random), null, w =>
                    w.label.text = $"{StageText.Get("Density")}  <color={Arrow}><</color> <color={Value}>{draft.Stage.density}%</color> <color={Arrow}>></color>");
                density.adjust = amount => { draft.Change(stage => stage.density = Mathf.Clamp((stage.density / 5 + amount) * 5, 0, 100)); };
                density.focused = () => Explain("Density", StageIcon.Random);
                y += Tile;
                Cell(StageIcons.Get(StageIcon.Clear), new StageBrush { layer = StageLayer.Block, symbol = CustomStage.Clear, turn = '0' });
                Tiles(StageLayer.Block, StageUserTiles.Kind.Blocks, StageTiles.HasBlock, StageTiles.Block);
                break;
            case Tab.Gimmicks:
                var seen = new HashSet<string>();
                var group = StageGimmick.Group.Movement;
                foreach (var item in StageGimmick.All)
                {
                    if (!seen.Add(item.key)) continue;
                    // Every kind of piece has its own rows and color.
                    if (item.group != group) { NewRow(); group = item.group; }
                    Cell(item.key == "Current" ? StagePainter.Picture(StageGimmickArt.Get().wheels[0]) : StagePainter.Icon(item.symbol), StageBrush.Of(item.symbol));
                    // Pieces that share a drawing in the arena get a small sign.
                    var sign = item.key switch
                    {
                        "BeltReverse" => StageIcons.Get(StageIcon.Swap), "RailButton" => StagePainter.Icon(StageGimmick.Rail),
                        "Switch" => StageIcons.Get(StageIcon.Darkness), "Current" => StageIcons.Get(StageIcon.Up), _ => null
                    };
                    if (sign) ui.Picture(page.widgets[^1].rect, new Rect(step - 11f, Tile - 11f, 10f, 10f), sign);
                }
                NewRow();
                break;
            case Tab.Starts:
                bool adventure = draft.Stage.InAdventure;
                for (int i = 0; i < draft.Stage.Starts; i++) Cell(StageIcons.Get(adventure && i == CustomStage.BossStart ? StageIcon.Boss : StageIcon.Start1 + i), new StageBrush { layer = StageLayer.Start, start = i, turn = '0' });
                if (adventure) Cell(StageIcons.Get(StageIcon.Portal), new StageBrush { layer = StageLayer.Start, start = StageDraft.Portal, turn = '0' });
                NewRow();
                foreach (string preset in adventure ? new[] { "Corners", "Bottom", "Shuffle" } : new[] { "Corners", "Ring", "Shuffle" })
                {
                    string one = preset;
                    Add(new Rect(left, y, 9f * step - 1f, Tile - 5f), StageText.Get("Starts" + one), StageIcons.Get(one == "Shuffle" ? StageIcon.Dice : StageIcon.Start),
                        () => { Close(); ArrangeStarts(one); Choose(tabBrush[(int)Tab.Starts]); }).focused = () => Explain("Presets", StageIcon.Start);
                    y += Tile;
                }
                break;
            case Tab.Enemies:
                int world = 0;
                foreach (var foe in StageFoes.All ? StageFoes.All.entries : Array.Empty<StageFoes.Entry>())
                {
                    if (foe.world != world)
                    {
                        NewRow();
                        world = foe.world;
                    }
                    Cell(foe.icon, StageBrush.Of(StageLayer.Enemy, foe.id));
                }
                NewRow();
                break;
            case Tab.Boss:
                BossRows(page, left, 9f * step, (area, text, icon, press, refresh) => Add(area, text, icon, press, refresh), (title, text, picture) => { shown = null; Info(title, text, picture); }, ref y);
                break;
            case Tab.Stage: StageRows(); break;
        }
        page.Scrollable(new Rect(left, top, 9f * step, height), y - top, Tile, start > height - Tile ? start : 0f);
        page.Add(new Rect(left, 203f, 60f, 15f), StageText.Get("Back"), StageIcons.Get(StageIcon.Left), Close, size: 6.5f).mouseOnly = true;
        ui.Label(page.root, new Rect(left + 63f, 203f, 175f, 15f), Controls(StageText.Get(tab is Tab.Stage or Tab.Boss ? "PaletteStage" : tab is Tab.Ground or Tab.Walls or Tab.Blocks ? "PaletteTiles" : "PalettePieces")),
            6f, TextAlignmentOptions.Right, StageUi.Soft, true);
        first ??= page.widgets.Find(widget => widget.scrolls);
        page.SetFocus(first);

        void Switch(Tab to) { page.Close(); pages.Remove(page); OpenPalette(to); }

        void Tiles(StageLayer layer, StageUserTiles.Kind kind, Predicate<string> has, Func<string, UnityEngine.Tilemaps.TileBase> tile)
        {
            foreach (string id in StageTiles.Themes) if (has(id)) Cell(StagePainter.Picture(tile(id)), StageBrush.Of(layer, id));
            foreach (var own in StageUserTiles.All(kind)) Cell(own.frames[0], StageBrush.Of(layer, StageTiles.UserPrefix + own.name));
            NewRow();
            if (Application.isMobilePlatform) return;
            Add(new Rect(left, y, 9f * step - 1f, Tile - 5f), StageText.Get("OwnTiles"), StageIcons.Get(StageIcon.Plus), () => OpenOwnTiles(kind)).focused = () =>
            {
                shown = null;
                Info(StageText.Get("OwnTiles"), StageText.Get("OwnTilesInfo"), StageIcons.Get(StageIcon.Plus));
            };
            y += Tile;
        }

        void StageRows()
        {
            const float cell = 117f;
            int column = 0;
            void Row(string text, StageIcon icon, Action press, Action<StageWidget> refresh, string info, Action<int> adjust = null)
            {
                var widget = Add(new Rect(left + column * cell, y, cell - 1f, 16f), text, StageIcons.Get(icon), press, refresh, align: TextAlignmentOptions.Left);
                widget.focused = () =>
                {
                    Explain(info, icon);
                    if (info is not ("Frame" or "Look")) return;
                    infoTitle.text = $"{StageText.Get(info)}: {TileName(info == "Frame" ? draft.Stage.frame : draft.Stage.ground)}";
                };
                // Two values stand side by side, so a press comes before the change, as with the items.
                widget.grab = adjust != null;
                if (adjust != null) widget.adjust = amount => { adjust(amount); widget.focused(); };
                if (++column < 2) return;
                column = 0;
                y += 17f;
            }
            var frames = new List<string>();
            foreach (string id in StageTiles.Themes) if (StageTiles.HasFrame(id)) frames.Add(id);
            void Wheel(string key, StageIcon icon, Func<string> value, Action<int> adjust) => Row("", icon, null,
                w =>
            {
                w.Show(true);
                w.label.text = $"{StageText.Get(key)} <color={Arrow}><</color><color={Value}>{value()}</color><color={Arrow}>></color>";
            }, key, adjust);
            string Next(string current, int amount) => frames[(frames.IndexOf(current) + amount + frames.Count) % frames.Count];
            Wheel("Look", StageIcon.Star, () => draft.Stage.ground.StartsWith(StageTiles.UserPrefix) ? "*" : draft.Stage.ground, amount => draft.SetTheme(Next(draft.Stage.ground, amount)));
            Wheel("Frame", StageIcon.Rectangle, () => draft.Stage.frame, amount => draft.Change(stage => stage.frame = Next(stage.frame, amount)));
            foreach (CustomStage.Effect effect in Enum.GetValues(typeof(CustomStage.Effect)))
            {
                var one = effect;
                Row(StageText.Get(one.ToString()), Enum.Parse<StageIcon>(one.ToString()), () => { draft.Change(stage => stage.effects ^= (int)one); weather = true; },
                    w => w.Show(true, draft.Stage.Has(one)), one.ToString());
            }
            Row(StageText.Get("Items"), StageIcon.Item, OpenItems, w => w.label.text = StageText.Get("Items") +
                $" <color={Value}>{StageText.Get(draft.Stage.customItems ? "Custom" : "Normal")}</color>", "Items");
            Row(StageText.Get("StartItems"), StageIcon.Start1, () => OpenStartItems(draft.Stage, change => draft.Change(change)), w => w.label.text = StageText.Get("StartItems") +
                $" <color={Value}>{StageText.Get(draft.Stage.customStart ? "Custom" : "Normal")}</color>", "StartItems");
            if (draft.Stage.InAdventure)
            {
                var songs = new List<string> { "" };
                foreach (string song in StageMusic.Campaign) songs.Add(StageMusic.CampaignPrefix + song);
                Wheel("StageSong", StageIcon.Music, () => draft.Stage.song.Length == 0 ? StageText.Get("Automatic") : draft.Stage.song.Substring(StageMusic.CampaignPrefix.Length), amount =>
                {
                    draft.Change(stage => stage.song = songs[(Mathf.Max(0, songs.IndexOf(stage.song)) + amount + songs.Count) % songs.Count]);
                    StartCoroutine(StageMusic.Play(draft.Stage.song.Length == 0 ? StageMusic.Chosen : draft.Stage.song));
                });
            }
            foreach (CustomStage.Rule rule in Enum.GetValues(typeof(CustomStage.Rule)))
            {
                var one = rule;
                Row(StageText.Get(one.ToString()), Enum.Parse<StageIcon>(one.ToString()), () => draft.Change(stage => stage.rules ^= (int)one),
                    w => w.Show(true, draft.Stage.Has(one)), one.ToString());
            }
        }
    }

    void OpenOwnTiles(StageUserTiles.Kind kind)
    {
        string folder = Path.Combine(StageUserTiles.Root, kind.ToString());
        OpenMenu(StageText.Get("OwnTiles"), new[]
        {
            Choice("OpenFolder", StageIcon.Exit, () =>
            {
                if (StageUserTiles.EnsureFolders()) Application.OpenURL("file:///" + folder.Replace('\\', '/'));
                else Refuse(StageText.Get("FolderFailed"));
            }),
            Choice("ReloadTiles", StageIcon.Turn, RefreshOwnTiles)
        }, StageText.Get("OwnTilesHelp"), 232f);
    }

    void RefreshOwnTiles()
    {
        bool open = palette != null;
        while (Top != workbench) Close();
        StageUserTiles.Reload();
        ownTilesStamp = StageUserTiles.Stamp();
        draft.Change(_ => { });
        if (open) OpenPalette(tab);
        int count = 0;
        foreach (StageUserTiles.Kind kind in Enum.GetValues(typeof(StageUserTiles.Kind))) count += StageUserTiles.All(kind).Count;
        string text = string.Format(StageText.Get("TilesFound"), count);
        if (StageUserTiles.Ignored.Count > 0) text += "\n" + string.Format(StageText.Get("TilesIgnored"), string.Join(", ", StageUserTiles.Ignored));
        Toast(text);
    }

    // Coming back from the folder with new pictures is enough to see them.
    void OnApplicationFocus(bool focused)
    {
        if (!focused) { ownTilesStamp = StageUserTiles.Stamp(); return; }
        if (ownTilesStamp == StageUserTiles.Stamp()) return;
        if (workbench == null) { StageUserTiles.Reload(); return; }
        RefreshOwnTiles();
    }

    long ownTilesStamp;

    // ----- Every frame -----

    void DrawBoard()
    {
        var page = workbench;
        board.Draw(draft, hidden, lines, randomBlocks && brush.layer != StageLayer.Start, seed, brush.layer == StageLayer.Start);
        board.ShowWeather(draft.Stage, weather);
        bool active = Top == page && page.Focus == boardWidget;
        bool working = tool is Tool.Brush or Tool.Bucket or Tool.Rectangle or Tool.Swap;
        if (stamp != null)
        {
            var corner = hover - stampOffset;
            if (active) board.ShowGhost(stamp, corner, draft);
            board.ShowArea(new RectInt(corner.x, corner.y, stamp.Width, stamp.Height));
            board.ShowCursor(hover, StageUi.Focus, false);
        }
        else
        {
            board.ShowGhost(brush, hover, draft, active && working && stroke != Stroke.Erase &&
                (stroke != Stroke.Paint || brush.layer == StageLayer.Start) && stroke != Stroke.Rectangle);
            board.ShowArea(stroke is Stroke.Rectangle or Stroke.Marquee ? Between(strokeStart, strokeLast) : selection);
            board.ShowCursor(hover, tool == Tool.Eraser || stroke == Stroke.Erase ? StageUi.Bad : active ? StageUi.Focus : StageUi.Soft, Top == page && (!pointing || active));
        }
        if (titleText) ShowTitle();
        ShowStatus(active);
    }

    string shownTitle;
    void ShowTitle()
    {
        string name = (draft.Dirty ? "* " : "") + draft.Stage.name;
        if (shownTitle == name && titleText.text == name) return;
        titleText.text = shownTitle = name;
    }

    void ShowStatus(bool active)
    {
        string text;
        if (Top != workbench) return;
        if (!active && workbench.Focus?.hint != null) text = workbench.Focus.hint();
        else
        {
            if (statusVersion == draft.Version && statusCell == hover && shownPointing == pointing && shownActive == active && shownTool == tool) return;
            int cell = CustomStage.Index(hover.x, hover.y);
            text = null;
            foreach (var issue in draft.Layout.Issues)
                if (issue.cell == cell) { text = $"<color=#FFB040>! {IssueText(issue)}</color>"; break; }
            text ??= Controls(StageText.Get(latched ? "OtherCorner" : stamp != null ? pointing ? "StampMouse" : "StampPad"
                : !active && !pointing ? "HintPanel"
                : tool != Tool.Brush ? "Tool" + tool + (!pointing && tool is (Tool.Select or Tool.Rectangle) ? "Pad" : "")
                : pointing ? touching ? "HintTouch" : "HintMouse" : "HintPad"));
        }
        statusVersion = active ? draft.Version : -1;
        statusCell = hover;
        shownPointing = pointing;
        shownActive = active;
        shownTool = tool;
        if (status.text != text) status.text = text;
    }

    bool shownPointing, shownActive;
    Tool shownTool;

    static string IssueText(StageIssue issue) => string.Format(StageText.Get("Issue" + issue.key),
        issue.key is "NoRoom" or "TooMany" ? StageText.Get(issue.detail) : issue.detail);

    bool TickWorkbench()
    {
        if (Shortcuts()) return true;
        bool over = StageBoard.Pick(pointer, out var cell);
        if (stroke != Stroke.None)
        {
            // On a pad one press marks a corner and the next one the other. Holding the button works too.
            if (latched)
            {
                if (backDown || rightDown) { latched = false; stroke = Stroke.None; Play(backSound); ShowInfo(); statusVersion = -1; return true; }
                if (acceptDown || pointerDown || startDown) { latched = false; StrokeEnd(); return true; }
                if (pointing && over && pointerMoved) hover = cell;
                else MoveHover();
                strokeLast = hover;
                return true;
            }
            if (acceptUp && !pointing && stroke is (Stroke.Rectangle or Stroke.Marquee) && strokeLast == strokeStart)
            {
                latched = true;
                statusVersion = -1;
                return true;
            }
            if (pointing && pointerMoved || pointerHeld || rightHeld)
                hover = new Vector2Int(Mathf.Clamp(cell.x, 0, CustomStage.Width - 1), Mathf.Clamp(cell.y, 0, CustomStage.Height - 1));
            else MoveHover();
            StrokeMove(hover);
            bool erasing = stroke == Stroke.Erase;
            if (pointerUp || rightUp || acceptUp || backUp && erasing) StrokeEnd();
            return true;
        }
        if (pointing && over && (pointerMoved || pointerDown || rightDown || middleDown || wheel != 0))
        {
            workbench.SetFocus(boardWidget);
            hover = cell;
        }
        if (workbench.Focus != boardWidget)
        {
            if (undoDown) { Undo(); return true; }
            if (selectDown) { OpenPalette(LayerTab(brush.layer)); return true; }
            if (startDown) { OpenStageMenu(); return true; }
            return false;
        }

        if (pointing)
        {
            if (over && pointerDown) { StrokeBegin(cell, false); return true; }
            if (over && rightDown) { StrokeBegin(cell, true); return true; }
            if (over && middleDown) { PickUp(); return true; }
            if (over && wheel != 0) { StepBrush(-wheel); return true; }
            if (pointerDown || rightDown && !over) return !pointerDown;
        }
        if (step != Vector2Int.zero && !MoveHover())
        {
            if (repeated) return true; // A held direction stops at the edge.

            // Walking off the board enters the panel, the tools or the bar above.
            if (workbench.Move(step, new Rect(StageBoard.Left + hover.x * StageBoard.CellPixels, StageBoard.Top + hover.y * StageBoard.CellPixels, 16f, 16f), boardWidget)) Play(moveSound, 0.6f);
            return true;
        }
        if (acceptDown) StrokeBegin(hover, false);
        else if (backDown) { if (Key(UnityEngine.InputSystem.Key.Escape)) workbench.back(); else StrokeBegin(hover, true); }
        else if (turnDown) TurnHand(1);
        else if (undoDown) Undo();
        else if (pickDown) PickUp();
        else if (selectDown) OpenPalette(LayerTab(brush.layer));
        else if (startDown) OpenStageMenu();
        return true;
    }

    bool MoveHover()
    {
        if (step == Vector2Int.zero) return true;
        var next = hover + step;
        if (!CustomStage.InBounds(next.x, next.y)) return false;
        hover = next;
        return true;
    }

    // The window with the pieces only listens to the digits.
    bool Shortcuts(bool digits = false)
    {
        if (digits)
        {
            for (int i = 0; i < Tabs.Length; i++)
                if (Key(UnityEngine.InputSystem.Key.Digit1 + i)) { Close(); OpenPalette(Tabs[i]); return true; }
            return false;
        }
        if (control)
        {
            if (Key(UnityEngine.InputSystem.Key.Z)) { if (shift) Redo(); else Undo(); }
            else if (Key(UnityEngine.InputSystem.Key.Y)) Redo();
            else if (Key(UnityEngine.InputSystem.Key.S)) Save();
            else if (Key(UnityEngine.InputSystem.Key.C)) CopySelection(false);
            else if (Key(UnityEngine.InputSystem.Key.X)) CopySelection(true);
            else if (Key(UnityEngine.InputSystem.Key.V)) { if (clipboard != null) { tool = Tool.Select; Lift(clipboard); } }
            else if (Key(UnityEngine.InputSystem.Key.A)) { SetTool(Tool.Select); selection = new RectInt(0, 0, CustomStage.Width, CustomStage.Height); ShowInfo(); }
            else return false;
            workbench?.Refresh();
            return true;
        }
        if (Key(UnityEngine.InputSystem.Key.F5)) { TestPlay(); return true; }
        if (Key(UnityEngine.InputSystem.Key.F1)) { OpenHelp(); return true; }
        if (Key(UnityEngine.InputSystem.Key.Delete) && selection.HasValue) { DeleteSelection(); return true; }
        // A key the player bound to a button of the game keeps that meaning.
        if (acceptDown || backDown || turnDown || undoDown || pickDown || selectDown || startDown || step != Vector2Int.zero || stroke != Stroke.None) return false;
        if (Key(UnityEngine.InputSystem.Key.B)) SetTool(Tool.Brush);
        else if (Key(UnityEngine.InputSystem.Key.E)) SetTool(Tool.Eraser);
        else if (Key(UnityEngine.InputSystem.Key.G)) SetTool(Tool.Bucket);
        else if (Key(UnityEngine.InputSystem.Key.U)) SetTool(Tool.Rectangle);
        else if (Key(UnityEngine.InputSystem.Key.M)) SetTool(Tool.Select);
        else if (Key(UnityEngine.InputSystem.Key.I)) SetTool(Tool.Pick);
        else if (Key(UnityEngine.InputSystem.Key.T)) TurnHand(shift ? 3 : 1);
        else if (Key(UnityEngine.InputSystem.Key.H)) FlipHand(true);
        else if (Key(UnityEngine.InputSystem.Key.V)) FlipHand(false);
        else
        {
            for (int i = 0; i < Tabs.Length; i++)
                if (Key(UnityEngine.InputSystem.Key.Digit1 + i)) { OpenPalette(Tabs[i]); return true; }
            return false;
        }
        workbench.Refresh();
        return true;
    }

    // ----- Strokes -----

    static RectInt Between(Vector2Int a, Vector2Int b) =>
        new(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Abs(a.x - b.x) + 1, Mathf.Abs(a.y - b.y) + 1);

    void StrokeBegin(Vector2Int cell, bool erase)
    {
        refused = turnOnPress = weather = latched = false;
        strokeStart = strokeLast = cell;
        if (stamp != null)
        {
            if (erase) { DropSelection(); Play(backSound); return; }
            bool moving = cutting; // The step began when the piece was lifted.
            if (!moving) draft.Begin();
            draft.Paste(stamp, cell.x - stampOffset.x, cell.y - stampOffset.y);
            draft.End();
            Play(selectSound, 0.7f);
            if (moving) { cutting = false; DropSelection(); }
            workbench.Refresh();
            return;
        }
        if (erase && tool == Tool.Select && selection.HasValue) { DropSelection(); Play(backSound); return; }
        if (erase || tool == Tool.Eraser)
        {
            stroke = Stroke.Erase;
            draft.Begin();
            Erase(cell);
            return;
        }
        if (tool is not (Tool.Select or Tool.Pick)) hidden &= ~(1 << (int)brush.layer);
        switch (tool)
        {
            case Tool.Brush:
                draft.Begin();
                stroke = Stroke.Paint;
                int flag = draft.StartAt(CustomStage.Index(cell.x, cell.y));
                if (brush.layer == StageLayer.Start && flag >= 0)
                {
                    // Grab the flag that is already here.
                    brush.start = flag;
                    tabBrush[(int)Tab.Starts] = brush;
                    ShowInfo();
                }
                // A flag lands where it is let go.
                if (brush.layer == StageLayer.Start) return;
                // Placing the same piece again turns it.
                turnOnPress = brush.layer == StageLayer.Gimmick && StageGimmick.Find(brush.symbol).turns != null &&
                              StageGimmick.Find(draft.Stage.gimmicks[CustomStage.Index(cell.x, cell.y)])?.key == StageGimmick.Find(brush.symbol).key;
                if (!turnOnPress) Report(draft.Paint(brush, cell.x, cell.y));
                break;
            case Tool.Bucket: Once(() => draft.Fill(brush, cell.x, cell.y)); break;
            case Tool.Swap: Once(() => draft.Replace(brush, cell.x, cell.y)); break;
            case Tool.Rectangle: stroke = Stroke.Rectangle; break;
            case Tool.Pick: PickUp(); break;
            case Tool.Select:
                if (selection is { } area && area.Contains(cell))
                {
                    stampOffset = cell - area.min;
                    stroke = Stroke.Move;
                }
                else { selection = null; stroke = Stroke.Marquee; ShowInfo(); }
                break;
        }
    }

    void Once(Func<StageEdit> edit)
    {
        draft.Begin();
        Report(edit());
        draft.End();
        workbench.Refresh();
    }

    void Erase(Vector2Int cell)
    {
        if (draft.Erase(cell.x, cell.y, ShownLayer) == StageEdit.Changed) Play(backSound, 0.45f);
    }

    bool torchTipSeen;

    void Report(StageEdit result)
    {
        if (result == StageEdit.Changed)
        {
            Play(moveSound, 0.7f);
            if (!torchTipSeen && brush.symbol == StageGimmick.Torch && brush.layer == StageLayer.Gimmick && !draft.Stage.Has(CustomStage.Effect.Night))
            {
                torchTipSeen = true;
                Toast(StageText.Get("TorchTip"));
            }
            return;
        }
        if (result == StageEdit.Unchanged || refused) return;
        refused = true;
        Refuse(StageText.Get("Edit" + result));
    }

    void StrokeMove(Vector2Int cell)
    {
        if (cell == strokeLast) return;
        var from = strokeLast;
        strokeLast = cell;
        if (stroke == Stroke.Move)
        {
            if (stamp != null) return;
            // Dragging the selection lifts it off the board.
            var offset = stampOffset;
            CopySelection(true);
            stampOffset = offset;
            stroke = Stroke.Move;
            return;
        }
        if (stroke is not (Stroke.Paint or Stroke.Erase) || stroke == Stroke.Paint && brush.layer == StageLayer.Start) return;
        var flow = StageGimmick.Find(brush.symbol);
        bool directed = stroke == Stroke.Paint && brush.layer == StageLayer.Gimmick && flow is { path: true, turns: not null };
        while (from != cell)
        {
            var step = cell - from;
            bool square = stroke == Stroke.Paint && brush.layer == StageLayer.Gimmick && flow.path;
            var next = square
                ? Mathf.Abs(step.x) >= Mathf.Abs(step.y) ? new Vector2Int(Math.Sign(step.x), 0) : new Vector2Int(0, Math.Sign(step.y))
                : new Vector2Int(Math.Sign(step.x), Math.Sign(step.y));
            if (directed)
            {
                // A belt follows the hand: the cell behind points to the new one.
                int facing = next.y < 0 ? 0 : next.x > 0 ? 1 : next.y > 0 ? 2 : 3;
                brush.symbol = flow.turns[facing];
                if (draft.StartAt(CustomStage.Index(from.x, from.y)) < 0 || turnOnPress) draft.Paint(brush, from.x, from.y);
            }
            turnOnPress = false;
            from += next;
            if (stroke == Stroke.Erase) Erase(from);
            else Report(draft.Paint(brush, from.x, from.y));
        }
    }

    void StrokeEnd()
    {
        var kind = stroke;
        stroke = Stroke.None;
        switch (kind)
        {
            case Stroke.Paint:
                if (turnOnPress)
                {
                    var cell = strokeStart;
                    brush.symbol = StageGimmick.Find(draft.Stage.gimmicks[CustomStage.Index(cell.x, cell.y)]).Turned(1);
                    Report(draft.Paint(brush, cell.x, cell.y));
                }
                if (brush.layer == StageLayer.Start) Report(draft.Paint(brush, strokeLast.x, strokeLast.y));
                tabBrush[(int)LayerTab(brush.layer)] = brush;
                draft.End();
                break;
            case Stroke.Erase: draft.End(); break;
            case Stroke.Rectangle: Once(() => draft.Rectangle(brush, Between(strokeStart, strokeLast))); break;
            case Stroke.Marquee:
                selection = Between(strokeStart, strokeLast);
                ShowInfo();
                // A pad goes straight to what can be done with it.
                if (!pointing) workbench.SetFocus(side[0]);
                break;
            case Stroke.Move:
                if (stamp != null)
                {
                    var corner = strokeLast - stampOffset;
                    draft.Paste(stamp, corner.x, corner.y);
                    draft.End();
                    var area = new RectInt(corner.x, corner.y, stamp.Width, stamp.Height);
                    stamp = null;
                    cutting = false;
                    selection = Clip(area);
                    ShowInfo();
                }
                break;
        }
        workbench.Refresh();
    }

    static RectInt? Clip(RectInt area)
    {
        area.ClampToBounds(new RectInt(0, 0, CustomStage.Width, CustomStage.Height));
        return area.width > 0 && area.height > 0 ? area : null;
    }

    static Tab LayerTab(StageLayer layer) => layer switch
    {
        StageLayer.Ground => Tab.Ground, StageLayer.Wall => Tab.Walls, StageLayer.Block => Tab.Blocks,
        StageLayer.Gimmick => Tab.Gimmicks, StageLayer.Enemy => Tab.Enemies, _ => Tab.Starts
    };

    // ----- Actions -----

    void Undo() { if (!draft.Undo()) Play(deniedSound, 0.6f); else AfterHistory(); }
    void Redo() { if (!draft.Redo()) Play(deniedSound, 0.6f); else AfterHistory(); }

    void AfterHistory()
    {
        Play(backSound, 0.6f);
        workbench.Refresh();
        ShowInfo();
    }

    void PickUp()
    {
        int start = draft.StartAt(CustomStage.Index(hover.x, hover.y));
        brush = brush.layer == StageLayer.Start && start >= 0 ? new StageBrush { layer = StageLayer.Start, start = start, turn = '0' } : draft.Pick(hover.x, hover.y, ShownLayer);
        tab = LayerTab(brush.layer);
        tabBrush[(int)tab] = brush;
        Remember(brush);
        tool = Tool.Brush;
        Play(selectSound, 0.7f);
        ShowInfo();
    }

    // The wheel walks through the last pieces without leaving the board.
    void StepBrush(int amount)
    {
        int index = Array.FindIndex(recent, 0, RecentShown, item => Alike(item, brush));
        Choose(recent[index < 0 ? 0 : (index + amount + RecentShown) % RecentShown]);
        Play(moveSound, 0.5f);
    }

    void TurnHand(int quarters)
    {
        if (stamp != null) { for (int i = 0; i < quarters; i++) stamp = stamp.Turned(); stampOffset = new Vector2Int(stamp.Width / 2, stamp.Height / 2); return; }
        if (selection is { } area) { ChangeSelection(area, part => { for (int i = 0; i < quarters; i++) part = part.Turned(); return part; }); return; }
        if (brush.layer == StageLayer.Gimmick)
        {
            char next = StageGimmick.Find(brush.symbol).Turned(quarters);
            if (next == brush.symbol) { Refuse(StageText.Get("NoTurn")); return; }
            brush.symbol = next;
        }
        else if (brush.layer is StageLayer.Ground or StageLayer.Wall) brush.turn = StageDraft.Turned(brush.turn, quarters);
        else { Refuse(StageText.Get("NoTurn")); return; }
        BrushTurned();
    }

    void FlipHand(bool sideways)
    {
        if (stamp != null) { stamp = stamp.Flipped(sideways); return; }
        if (selection is { } area) { ChangeSelection(area, part => part.Flipped(sideways)); return; }
        if (brush.layer == StageLayer.Gimmick)
        {
            char next = StageGimmick.Find(brush.symbol).Mirrored(sideways);
            if (next == brush.symbol) { Refuse(StageText.Get("NoTurn")); return; }
            brush.symbol = next;
        }
        else if (brush.layer is StageLayer.Ground or StageLayer.Wall) brush.turn = StageDraft.Mirrored(brush.turn, sideways);
        else { Refuse(StageText.Get("NoTurn")); return; }
        BrushTurned();
    }

    void BrushTurned()
    {
        tabBrush[(int)LayerTab(brush.layer)] = brush;
        Remember(brush);
        Play(moveSound, 0.7f);
        ShowInfo();
    }

    void ChangeSelection(RectInt area, Func<StageArea, StageArea> change)
    {
        var part = change(draft.Copy(area));
        draft.Begin();
        draft.Empty(area);
        var next = new RectInt(area.x, area.y, part.Width, part.Height);
        draft.Paste(part, next.x, next.y);
        draft.End();
        selection = Clip(next);
        Play(moveSound, 0.7f);
        workbench.Refresh();
    }

    void CopySelection(bool cut)
    {
        if (selection is not { } area) { Refuse(StageText.Get("SelectFirst")); return; }
        clipboard = draft.Copy(area);
        if (cut)
        {
            draft.Begin();
            draft.Empty(area);
            // The step ends when the piece lands, so one undo brings it back.
        }
        Lift(clipboard);
        cutting = cut;
    }

    void Lift(StageArea part)
    {
        stamp = part;
        stampOffset = new Vector2Int(part.Width / 2, part.Height / 2);
        selection = null;
        cutting = false;
        ShowInfo();
        statusVersion = -1;
        workbench.SetFocus(boardWidget);
    }

    void DropSelection()
    {
        if (cutting)
        {
            // Nothing was put down. Everything goes back to its place.
            cutting = false;
            draft.Cancel();
        }
        stamp = null;
        selection = null;
        stroke = Stroke.None;
        ShowInfo();
        statusVersion = -1;
        workbench.Refresh();
    }

    void DeleteSelection()
    {
        if (cutting) { cutting = false; draft.End(); stamp = null; }
        if (selection is { } area)
        {
            draft.Begin();
            draft.Empty(area);
            draft.End();
        }
        stamp = null;
        selection = null;
        Play(backSound);
        ShowInfo();
        workbench.Refresh();
    }

    void ArrangeStarts(string preset) => draft.Change(stage =>
    {
        int[] wanted = preset switch
        {
            // The boss waits in the middle of the players.
            "Corners" when stage.InAdventure => new[] { 0, 12, 130, 142, 71, 75 },
            "Bottom" => new[] { 134, 138, 132, 140, 32, 75 },
            "Corners" => new[] { 0, 12, 130, 142, 67, 75 },
            "Ring" => new[] { 2, 10, 65, 77, 132, 140 },
            _ => StageTemplates.RandomStarts(stage)
        };
        for (int i = 0; i < 6; i++) stage.spawns[i] = wanted[i];
        for (int i = 0; i < stage.Starts; i++)
        {
            stage.SetFoe(wanted[i], null);
            if (stage.portal == wanted[i]) stage.portal = -1;
            stage.wallCells = CustomStage.Set(stage.wallCells, wanted[i], CustomStage.Empty);
            if (stage.blockCells[wanted[i]] != CustomStage.Clear) stage.blockCells = CustomStage.Set(stage.blockCells, wanted[i], CustomStage.Empty);
        }
    });

    bool Save(bool silent = false)
    {
        FinishHand();
        if (draft.Stage.InAdventure)
        {
            if (!SaveSystem.StoreAdventureStage(draft.Stage)) { Refuse(string.Format(StageText.Get("AdventureFull"), CustomAdventure.MaxStages)); return false; }
        }
        else if (!SaveSystem.StoreCustomStage(draft.Stage)) { Refuse(string.Format(StageText.Get("ListFull"), SaveSystem.MaxCustomStages)); return false; }
        draft.MarkSaved();
        SaveSystem.StageEditorDraft = "";
        if (!silent) Toast(StageText.Get(draft.Stage.InAdventure ? "SavedAdventure" : "Saved"));
        workbench?.Refresh();
        return true;
    }

    void FinishHand()
    {
        if (stamp != null || stroke != Stroke.None) DropSelection();
        draft.End();
    }

    void TestPlay()
    {
        FinishHand();
        foreach (var issue in draft.Layout.Issues)
        {
            if (!issue.Blocking) continue;
            hover = new Vector2Int(issue.cell % CustomStage.Width, issue.cell / CustomStage.Width);
            workbench.SetFocus(boardWidget);
            Refuse(IssueText(issue));
            return;
        }
        if (!draft.Stage.InAdventure) { FadeAway(() => StageTestPlay.Start(draft.Stage)); return; }
        // Only this stage, under the name of its adventure.
        var alone = CustomAdventure.Create(SaveSystem.FindAdventure(draft.Stage.adventure)?.name ?? draft.Stage.name);
        var only = draft.Stage.Copy();
        if (!only.customStart && SaveSystem.FindAdventure(only.adventure) is { } whole && whole.StartOf(whole.IndexOf(only.id)) is { } start)
        {
            // What an earlier stage gives is still in their pockets here.
            only.customStart = true;
            only.startItems = start.startItems;
            only.startLife = start.startLife;
            only.startMount = start.startMount;
        }
        alone.stages.Add(only);
        FadeAway(() => StageTestPlay.StartAdventure(alone.Normalize(), 0, StageTestPlay.Difficulty));
    }

    void OpenIssues()
    {
        var options = new List<Option>();
        foreach (var issue in draft.Layout.Issues)
        {
            var one = issue;
            if (options.Count == 9) break;
            options.Add(new Option
            {
                text = IssueText(one), icon = one.Blocking ? StageIcon.Cross : StageIcon.Warn,
                press = () =>
                {
                    Close();
                    hover = new Vector2Int(one.cell % CustomStage.Width, one.cell / CustomStage.Width);
                    pointing = false;
                    workbench.SetFocus(boardWidget);
                }
            });
        }
        if (options.Count > 0) OpenMenu(StageText.Get("Issues"), options, width: 244f, row: 20f);
    }

    void OpenStageMenu()
    {
        FinishHand();
        StagePage page = null;
        var options = new List<Option>
        {
            Choice("Test", StageIcon.Play, () => { Close(); TestPlay(); }, color: StageUi.Good),
            draft.Stage.InAdventure ? DifficultyOption() : new Option
            {
                text = StageText.Get("Opponents"), icon = StageIcon.Start2, value = () => StageTestPlay.Opponents.ToString(),
                adjust = amount => StageTestPlay.Opponents = (StageTestPlay.Opponents + amount + 6) % 6
            },
            Choice("Save", StageIcon.Save, () => { Close(); Save(); }),
            Choice("Rename", StageIcon.Rename, () => { Close(); AskName(StageText.Get("Rename"), draft.Stage.name, name => draft.Change(stage => stage.name = name)); }),
            Choice("Reflect", StageIcon.MirrorBoth, () => { Close(); OpenReflect(); }),
            Choice("ClearLayer", StageIcon.Trash, () => { Close(); OpenClear(); }),
            Choice("EditorMusic", StageIcon.Music, () => { Close(); OpenMusic(); }),
            Choice("Help", StageIcon.Help, () => { Close(); OpenHelp(); }),
            Choice("Exit", StageIcon.Exit, () => { Close(); LeaveWorkbench(); })
        };
        if (MobileControlsRoot.Instance && MobileControlsRoot.Instance.Available)
            options.Insert(options.Count - 1, new Option
            {
                text = StageText.Get("TouchButtons"), icon = StageIcon.Settings,
                value = () => StageText.Get(MobileControlsRoot.ShownInStageEditor ? "TouchOn" : "TouchOff"),
                adjust = _ => SaveSystem.StageEditorTouchButtons = MobileControlsRoot.ShownInStageEditor ? 2 : 1
            });
        page = OpenMenu(draft.Stage.name, options);
        page.SetFocus(page.widgets[1]);
    }

    void OpenReflect() => OpenMenu(StageText.Get("Reflect"), new[]
    {
        Choice("ReflectSide", StageIcon.FlipX, () => { Close(); draft.Reflect(true); }),
        Choice("ReflectDown", StageIcon.FlipY, () => { Close(); draft.Reflect(false); }),
        Choice("ReflectBoth", StageIcon.MirrorBoth, () => { Close(); draft.Begin(); draft.Reflect(true); draft.Reflect(false); draft.End(); })
    }, width: 224f);

    void OpenClear()
    {
        Option Layer(StageLayer layer, StageIcon icon) => Choice("Clear" + layer, icon, () => { Close(); draft.Clear(layer); });
        var options = new List<Option>
        {
            Layer(StageLayer.Ground, StageIcon.Ground), Layer(StageLayer.Wall, StageIcon.Wall),
            Layer(StageLayer.Block, StageIcon.Block), Layer(StageLayer.Gimmick, StageIcon.Gimmick)
        };
        if (draft.Stage.InAdventure) options.Add(Layer(StageLayer.Enemy, StageIcon.Enemy));
        OpenMenu(StageText.Get("ClearLayer"), options, StageText.Get("ClearHelp"));
    }

    void LeaveWorkbench()
    {
        bool inAdventure = draft.Stage.InAdventure;
        if (inAdventure) openAdventure = draft.Stage.adventure;
        void Go()
        {
            draft = null;
            SaveSystem.StageEditorDraft = "";
            Reopen(inAdventure ? OpenAdventure : OpenShelf);
        }
        if (!draft.Dirty) { Go(); return; }
        OpenMenu(StageText.Get("Unsaved"), new[]
        {
            Choice("SaveExit", StageIcon.Save, () => { Close(); if (Save(true)) Go(); }, color: StageUi.Good),
            Choice("DiscardExit", StageIcon.Trash, () => { Close(); Go(); }, color: StageUi.Bad),
            Choice("Cancel", StageIcon.Left, Close)
        });
    }
}
