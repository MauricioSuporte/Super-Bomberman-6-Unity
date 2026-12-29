using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Netcode;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// Menus, questions, names, items, songs and help.
public sealed partial class StageEditorController
{
    sealed class Option
    {
        public string text;
        public StageIcon icon;
        public Action press;
        public Action<int> adjust;
        public Func<string> value;
        public bool enabled = true;
        public Color? color;
    }

    static Option Choice(string key, StageIcon icon, Action press, bool enabled = true, Color? color = null) =>
        new() { text = StageText.Get(key), icon = icon, press = press, enabled = enabled, color = color };

    // A window in the middle of the screen with one row per option.
    StagePage OpenMenu(string title, IReadOnlyList<Option> options, string note = null, float width = 168f, float row = 16f)
    {
        var page = Open(title, true);
        page.dismissible = true;
        TextMeshProUGUI text = null;
        float noteHeight = 0f;
        if (!string.IsNullOrEmpty(note))
        {
            text = ui.Label(page.root, default, note, 7f, TextAlignmentOptions.TopLeft, StageUi.Text, true);
            text.enableAutoSizing = false;
            text.fontSize = 7f;
            noteHeight = Mathf.Ceil(text.GetPreferredValues(note, width - 12f, 0f).y) + 5f;
        }
        float height = 20f + noteHeight + options.Count * (row + 1f) + 3f;
        page.window = new Rect(Mathf.Round((StageUi.Width - width) * 0.5f), Mathf.Round((StageUi.Height - height) * 0.5f), width, height);
        Window(page, title);
        float x = page.window.x + 4f, y = page.window.y + 19f;
        if (text)
        {
            StageUi.Place(text.rectTransform, new Rect(x + 2f, y, width - 12f, noteHeight));
            text.transform.SetAsLastSibling();
        }
        y += noteHeight;
        foreach (var option in options)
        {
            var item = option;
            var widget = page.Add(new Rect(x, y, width - 8f, row), item.text, StageIcons.Get(item.icon), item.press, item.color,
                w =>
                {
                    w.Show(item.enabled);
                    if (item.value != null) w.label.text = $"{item.text}  <color=#8FA8E0><</color><color=#FFE03D>{item.value()}</color><color=#8FA8E0>></color>";
                }, align: TextAlignmentOptions.Left);
            if (row > 18f) widget.label.textWrappingMode = TextWrappingModes.Normal;
            widget.adjust = item.adjust;
            y += row + 1f;
        }
        // The list goes around.
        page.leave = step =>
        {
            if (step.y == 0) return false;
            var next = step.y > 0 ? page.widgets.Find(widget => widget.enabled && !widget.mouseOnly) : page.widgets.FindLast(widget => widget.enabled && !widget.mouseOnly);
            if (next == null || next == page.Focus) return false;
            page.SetFocus(next);
            return true;
        };
        page.FocusFirst();
        return page;
    }

    void Window(StagePage page, string title)
    {
        var area = page.window;
        ui.Window(page.root, area, StageUi.Panel);
        ui.Box(page.root, new Rect(area.x + 1f, area.y + 1f, area.width - 2f, 15f), StageUi.Dark, true);
        ui.Box(page.root, new Rect(area.x + 1f, area.y + 16f, area.width - 2f, 1f), StageUi.Gold, true);
        ui.Label(page.root, new Rect(area.x + 5f, area.y + 1f, area.width - 26f, 15f), title, 8.5f, TextAlignmentOptions.Left, StageUi.Focus);
        // Touch players have no B button.
        page.Add(new Rect(area.xMax - 17f, area.y + 1f, 16f, 15f), null, StageIcons.Get(StageIcon.Cross), () => page.back(), StageUi.Bad).mouseOnly = true;
    }

    void Ask(string question, string yesKey, Action yes, StageIcon icon = StageIcon.Check, Color? color = null)
    {
        OpenMenu(StageText.Get("Sure"), new[]
        {
            Choice("No", StageIcon.Left, Close),
            Choice(yesKey, icon, () => { Close(); yes(); }, color: color ?? StageUi.Bad)
        }, question);
        Top.SetFocus(Top.widgets[1]);
    }

    // ----- Names -----

    void AskName(string title, string start, Action<string> done, int most = CustomStage.MaxName, bool mayBeEmpty = false)
    {
        const string letters = OnlineChatOverlay.Letters + "ÁÂÃÇÉÊÍÓÔÕÚÑ"; // Four full rows.
        const int columns = 13;
        const float key = 17f;
        int rows = (letters.Length + columns - 1) / columns;
        var text = new StringBuilder(start);
        bool capitals = true;
        var page = Open(title, true);
        page.window = new Rect(14f, 48f, 228f, 60f + rows * key);
        Window(page, title);
        float x = page.window.x + 4f, y = page.window.y + 20f;
        ui.Window(page.root, new Rect(x, y, 220f, 17f), StageUi.Dark);
        var shown = ui.Label(page.root, new Rect(x + 5f, y, 210f, 17f), "", 9f);
        void Draw() => shown.text = text + "<color=#FFE03D>_</color>";
        void Type(char c)
        {
            if (c == '\b') { if (text.Length > 0) text.Length--; }
            else if (!char.IsControl(c) && (c is < '\uE000' or > '\uF8FF') && c is not ('<' or '>' or '\\') && text.Length < most) text.Append(c);
            Draw();
        }
        void Done()
        {
            string value = text.ToString().Trim();
            if (value.Length == 0 && !mayBeEmpty) { Refuse(StageText.Get("NameEmpty")); return; }
            Close();
            done(value);
            Top?.Refresh();
        }
        y += 19f;
        for (int i = 0; i < letters.Length; i++)
        {
            char letter = letters[i];
            page.Add(new Rect(x + i % columns * key, y + i / columns * key, key - 1f, key - 1f), letter.ToString(), null,
                () => Type(capitals ? letter : char.ToLowerInvariant(letter)),
                refresh: w => w.label.text = (capitals ? letter : char.ToLowerInvariant(letter)).ToString(), size: 8f);
        }
        y += rows * key + 1f;
        page.Add(new Rect(x, y, 33f, 16f), "Aa", null, () => capitals = !capitals);
        page.Add(new Rect(x + 34f, y, 67f, 16f), StageText.Get("Space"), null, () => Type(' '));
        page.Add(new Rect(x + 102f, y, 50f, 16f), null, StageIcons.Get(StageIcon.Left), () => Type('\b'));
        var ok = page.Add(new Rect(x + 153f, y, 67f, 16f), "OK", StageIcons.Get(StageIcon.Check), Done, StageUi.Good);
        page.SetFocus(ok);
        Draw();

        var keyboard = Keyboard.current;
        void Typed(char c)
        {
            Type(c);
            if (!char.IsControl(c)) page.SetFocus(ok); // Enter finishes, unless the arrows chose a key.
        }
        if (keyboard != null) keyboard.onTextInput += Typed;
        TouchScreenKeyboard touch = null;
        if (TouchScreenKeyboard.isSupported && Application.isMobilePlatform && !MobileControlsAutoBootstrap.IsPortMaster)
            touch = TouchScreenKeyboard.Open(start, TouchScreenKeyboardType.Default, false, false, false, false, "", most);
        typing = true;
        page.closed = () =>
        {
            typing = false;
            if (keyboard != null) keyboard.onTextInput -= Typed;
            if (touch != null) touch.active = false;
            SwallowHeldInput();
        };
        page.tick = () =>
        {
            if (touch != null)
            {
                if (touch.text != text.ToString()) { text.Clear(); foreach (char c in touch.text) Type(c); }
                if (touch.status == TouchScreenKeyboard.Status.Done) { touch = null; Done(); return true; }
                if (touch.status is TouchScreenKeyboard.Status.Canceled or TouchScreenKeyboard.Status.LostFocus) touch = null;
            }
            if (Key(UnityEngine.InputSystem.Key.Enter) || Key(UnityEngine.InputSystem.Key.NumpadEnter))
            {
                if (page.Focus is { } key) Press(page, key); else Done();
                return true;
            }
            if (startDown) { Done(); return true; }
            if (turnDown) { Type(' '); return true; }
            // B erases, like in the chat. An empty name closes the window.
            if (backDown && !Key(UnityEngine.InputSystem.Key.Escape) && text.Length > 0) { Type('\b'); return true; }
            return false;
        };
    }

    // ----- Items -----

    void OpenItems()
    {
        var entries = GameManager.BattleModeHiddenDropEntries;
        bool adventure = draft.Stage.InAdventure;
        var normal = adventure ? AdventureSession.UsualItems() : GameManager.GetDefaultBattleModeHiddenItemAmounts();
        var amounts = draft.Stage.customItems ? (int[])draft.Stage.items.Clone() : (int[])normal.Clone();
        bool own = draft.Stage.customItems;
        const int columns = 5;
        const float width = 44f, height = 20f;
        int rows = (entries.Length + columns - 1) / columns;
        var page = OpenScreen("Items");
        float x = 18f, y = 30f;
        var name = ui.Label(page.root, new Rect(x, y, 220f, 10f), "", 7f, TextAlignmentOptions.Left, StageUi.Focus);
        ui.Label(page.root, new Rect(x, y + 10f, 220f, 22f), Controls(StageText.Get((pointing ? "ItemsHelpMouse" : "ItemsHelp") + (adventure ? "Adventure" : ""))), 6.5f, TextAlignmentOptions.TopLeft, StageUi.Text, true);
        y += 33f;
        for (int i = 0; i < entries.Length; i++)
        {
            int index = i;
            var entry = entries[i];
            string mark = entry.Kind == GameManager.BattleModeHiddenDropEntryKind.RandomEggsMin ? GameTextDatabase.Common.Min + " "
                : entry.Kind == GameManager.BattleModeHiddenDropEntryKind.RandomEggsMax ? GameTextDatabase.Common.Max + " " : "";
            var type = mark.Length > 0 ? ItemType.BlueLouieEgg : entry.ItemType;
            var widget = page.Add(new Rect(x + i % columns * width, y + i / columns * height, width - 1f, height - 1f), "0", ItemIcon(type),
                refresh: w =>
                {
                    w.Show(true);
                    bool changed = amounts[index] != normal[index];
                    w.label.text = $"{(mark.Length > 0 ? $"<size=5.5>{mark.Trim()}</size>\n" : "")}<color=#8FA8E0><</color>{(changed ? "<color=#FFE03D>" : "")}{amounts[index]}{(changed ? "</color>" : "")}<color=#8FA8E0>></color>";
                }, size: mark.Length > 0 ? 7f : 8f);
            widget.grab = true;
            widget.focused = () => name.text = (mark + StageText.Get("Item" + type)).Trim();
            widget.adjust = amount =>
            {
                own = true;
                amounts[index] = (amounts[index] + amount + 100) % 100;
            };
        }
        y = 185f;
        page.Add(new Rect(x, y, 96f, 16f), StageText.Get("ItemsReset"), StageIcons.Get(StageIcon.Undo), () =>
        {
            Array.Copy(normal, amounts, amounts.Length);
            own = false;
        }, refresh: w => w.Show(own));
        page.Add(new Rect(x + 97f, y, 73f, 16f), StageText.Get("ItemsNone"), StageIcons.Get(StageIcon.Trash), () =>
        {
            Array.Clear(amounts, 0, amounts.Length);
            own = true;
        });
        page.Add(new Rect(x + 171f, y, 48f, 16f), "OK", StageIcons.Get(StageIcon.Check), () => page.back(), StageUi.Good);
        page.back = () =>
        {
            bool same = true;
            for (int i = 0; i < amounts.Length; i++) same &= amounts[i] == normal[i];
            draft.Change(stage =>
            {
                stage.customItems = own && !same;
                stage.items = stage.customItems ? amounts : Array.Empty<int>();
            });
            Close();
        };
        page.SetFocus(page.widgets[0]);
    }

    // What the players carry when the stage begins.
    void OpenStartItems(CustomStage stage, Action<Action<CustomStage>> change)
    {
        bool own = stage.customStart;
        var amounts = StageStart.Fit(stage.startItems, true);
        int life = stage.startLife, mount = stage.startMount;
        const int columns = 5;
        const float width = 44f, height = 20f;
        var page = OpenScreen("StartItems");
        float x = 18f, y = 30f;
        var name = ui.Label(page.root, new Rect(x, y, 220f, 10f), "", 7f, TextAlignmentOptions.Left, StageUi.Focus);
        ui.Label(page.root, new Rect(x, y + 10f, 220f, 22f), Controls(StageText.Get((pointing ? "StartItemsMouse" : "StartItemsHelp") + (stage.InAdventure ? "Adventure" : ""))), 6.5f, TextAlignmentOptions.TopLeft, StageUi.Text, true);
        y += 33f;
        static string Amount(object value, bool changed) => $"<color=#8FA8E0><</color>{(changed ? "<color=#FFE03D>" : "")}{value}{(changed ? "</color>" : "")}<color=#8FA8E0>></color>";
        void Cell(int index, int cells, Sprite icon, Func<string> title, Func<string> text, Action<int> adjust)
        {
            var widget = page.Add(new Rect(x + index % columns * width, y + index / columns * height, cells * width - 1f, height - 1f), "", icon, refresh: w =>
            {
                w.Show(true);
                w.label.text = text();
            }, size: cells > 1 ? 7f : 8f);
            widget.grab = true;
            widget.focused = () => name.text = title();
            widget.adjust = amount => { own = true; adjust(amount > 0 ? 1 : -1); name.text = title(); };
        }
        int count = StageBoss.Items.Length;
        for (int i = 0; i < count; i++)
        {
            int item = i;
            string label = StageText.Get("Item" + StageBoss.Items[i]);
            Cell(i, 1, ItemIcon(StageBoss.Items[i]), () => label, () => Amount(amounts[item], amounts[item] > 0), step => StageStart.Give(amounts, item, step));
        }
        Cell(count, 1, ItemIcon(ItemType.Heart), () => StageText.Get("ItemHeart"), () => Amount(life, life > 0), step => life = (life + step + StageStart.MaxLife + 1) % (StageStart.MaxLife + 1));
        // The mount is three cells wide, so it goes to the next line when it does not fit.
        int ride = (count + 1) % columns + 3 <= columns ? count + 1 : (count + columns) / columns * columns;
        Cell(ride, 3, StageIcons.Get(StageIcon.Start2), () => StageText.Get("BossMount"), () => Amount(StageText.Get("Mount" + StageBoss.Mounts[mount]), mount > 0),
            step => mount = (mount + step + StageBoss.Mounts.Length) % StageBoss.Mounts.Length);
        void Clear(bool custom)
        {
            Array.Clear(amounts, 0, amounts.Length);
            life = mount = 0;
            own = custom;
        }
        y = 185f;
        page.Add(new Rect(x, y, 96f, 16f), StageText.Get("ItemsReset"), StageIcons.Get(StageIcon.Undo), () => Clear(false), refresh: w => w.Show(own));
        page.Add(new Rect(x + 97f, y, 73f, 16f), StageText.Get("ItemsNone"), StageIcons.Get(StageIcon.Trash), () => Clear(true));
        page.Add(new Rect(x + 171f, y, 48f, 16f), "OK", StageIcons.Get(StageIcon.Check), () => page.back(), StageUi.Good);
        page.back = () =>
        {
            Close();
            change(target =>
            {
                target.customStart = own;
                target.startItems = own ? (int[])amounts.Clone() : Array.Empty<int>();
                target.startLife = own ? life : 0;
                target.startMount = own ? mount : 0;
            });
            Top?.Refresh();
        };
        page.SetFocus(page.widgets[0]);
    }

    static Sprite ItemIcon(ItemType type)
    {
        var prefab = AutoItemDatabase.Get(type);
        if (!prefab) return null;
        if (prefab.idleRenderer && prefab.idleRenderer.idleSprite) return prefab.idleRenderer.idleSprite;
        var renderer = prefab.GetComponentInChildren<SpriteRenderer>(true);
        return renderer ? renderer.sprite : null;
    }

    // ----- Songs -----

    void OpenMusic()
    {
        var songs = StageMusic.All();
        const float row = 16f;
        var page = OpenScreen("EditorMusic");
        float x = 18f, y = 30f;
        ui.Label(page.root, new Rect(x, y, 218f, 18f), string.Format(StageText.Get("MusicHelp"), "CustomMusic"), 6.5f, TextAlignmentOptions.TopLeft, StageUi.Text, true);
        y += 21f;
        string before = StageMusic.Chosen;
        StageWidget current = null;
        for (int i = 0; i < songs.Count; i++)
        {
            string song = songs[i];
            var widget = page.Add(new Rect(x, y + i * row, 216f, row - 1f), StageMusic.Name(song), StageIcons.Get(StageIcon.Music), () =>
            {
                StageMusic.Chosen = song;
                StartCoroutine(StageMusic.Play(song));
            }, refresh: w => w.Show(true, StageMusic.Chosen == song), align: TextAlignmentOptions.Left);
            widget.scrolls = true;
            if (song == before) current = widget;
        }
        page.Scrollable(new Rect(x, y, 216f, row * 8f), songs.Count * row, row);
        page.Add(new Rect(x, 184f, 70f, 16f), StageText.Get("Back"), StageIcons.Get(StageIcon.Left), () => page.back());
        page.SetFocus(current ?? page.widgets[0]);
    }

    // ----- Help -----

    void OpenHelp(int index = 0)
    {
        string[] keys = { "Help1", "Help2", "Help3", "Help4", "Help5", "Help6" };
        StageIcon[] icons = { StageIcon.Brush, StageIcon.Gimmick, StageIcon.Start, StageIcon.Play, StageIcon.Adventure, StageIcon.Boss };
        var page = Open("Help", true);
        page.window = new Rect(14f, 38f, 228f, 148f);
        Window(page, $"{StageText.Get("Help")}  {index + 1}/{keys.Length}");
        float x = page.window.x + 6f, y = page.window.y + 22f;
        ui.Picture(page.root, new Rect(x, y, 32f, 32f), StageIcons.Get(icons[index]));
        ui.Label(page.root, new Rect(x + 38f, y, 178f, 102f), Controls(StageText.Get(keys[index])), 7.5f, TextAlignmentOptions.TopLeft, null, true);
        y = page.window.yMax - 20f;
        void Turn(int to) { Close(); OpenHelp(to); }
        if (index > 0) page.Add(new Rect(x, y, 50f, 16f), null, StageIcons.Get(StageIcon.Left), () => Turn(index - 1));
        bool last = index == keys.Length - 1;
        var next = page.Add(new Rect(page.window.xMax - 66f, y, 60f, 16f), last ? "OK" : null, StageIcons.Get(last ? StageIcon.Check : StageIcon.Right),
            last ? Close : () => Turn(index + 1), StageUi.Good);
        page.SetFocus(next);
    }

    // Fills {A}, {B} and the others with the names printed on the connected pad.
    static string Controls(string text)
    {
        var pads = UniversalControllerInput.ConnectedControllers;
        InputDevice pad = pads.Count > 0 ? pads[0] : null;
        var input = PlayerInputManager.Instance;
        string Name(PlayerAction action, string key)
        {
            if (pad == null || input == null) return key;
            var binding = input.GetPlayer(1).GetBinding(action);
            return binding.kind == BindKind.JoyButton ? OnlineChatOverlay.ButtonName(pad, binding.joyButton) : key;
        }
        return text.Replace("{A}", Name(PlayerAction.ActionA, "A")).Replace("{B}", Name(PlayerAction.ActionB, "B"))
            .Replace("{C}", Name(PlayerAction.ActionC, "C")).Replace("{L}", Name(PlayerAction.ActionL, "L"))
            .Replace("{R}", Name(PlayerAction.ActionR, "R")).Replace("{SELECT}", Name(PlayerAction.Select, "SELECT"))
            .Replace("{START}", Name(PlayerAction.Start, "START"));
    }
}
