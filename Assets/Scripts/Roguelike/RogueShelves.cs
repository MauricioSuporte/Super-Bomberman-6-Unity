using System;
using System.Collections.Generic;
using Assets.Scripts.MenuBackgrounds;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The workshop and the shelves of the collection. The hub shows them, and a pause in the middle of a run too.
public abstract class RogueShelves : RoguePages
{
    protected static RogueProfile Mine => RogueRun.Own;

    protected StagePage OpenScreen(string title)
    {
        var page = Open(title);
        var style = MenuBackgroundStyle.Roguelike;
        var frames = MenuBackgroundGenerator.GetFrames(style, MenuBackgroundGenerator.RenderableTitle(RogueText.Get(title), RogueText.Get(title, GameLanguage.English)));
        var picture = ui.Picture(page.root, page.window, frames[0]);
        page.animate = time =>
        {
            var next = MenuBackgroundGenerator.FrameAt(frames, style, time);
            if (picture.sprite != next) picture.sprite = next;
        };
        Lift(page);
        return page;
    }

    // A page over an arena has to stand above everything else there.
    protected virtual void Lift(StagePage page) { }

    protected void Wallet(StagePage page)
    {
        ui.Picture(page.root, new Rect(196f, 30f, 16f, 16f), RogueArt.Get(RogueArt.Mark.Spark));
        var label = ui.Label(page.root, new Rect(213f, 32f, 34f, 12f), "", 8f, TextAlignmentOptions.Left, StageUi.Focus);
        // A page that waits below the workshop learns about what was spent there when it comes back.
        int shown = -1;
        void Follow()
        {
            if (shown == Mine.wallet) return;
            shown = Mine.wallet;
            label.text = shown.ToString();
        }
        page.animate += _ => Follow();
        Follow();
    }

    protected void OpenWorkshop()
    {
        var page = OpenScreen("Workshop");
        Wallet(page);
        // Buying never touches a run that already began.
        if (RogueRun.KeptSomewhere) ui.Label(page.root, new Rect(12f, 33f, 182f, 11f), RogueText.Get("NextRunOnly"), 6f, TextAlignmentOptions.Left, StageUi.Focus);
        Upgrades(page, new Card(ui, page.root, new Rect(12f, 168f, 232f, 34f)), Mine.Level, true);
        page.FocusFirst();
    }

    void Upgrades(StagePage page, Card card, Func<RogueItem, int> levelOf, bool shop)
    {
        var upgrades = RogueContent.Upgrades;
        float step = 118f / Mathf.Ceil(upgrades.Length / 2f);
        for (int i = 0; i < upgrades.Length; i++)
        {
            var item = upgrades[i];
            var widget = page.Add(new Rect(12f + i % 2 * 118f, 48f + i / 2 * step, 114f, step - 1.5f), item.Name, null, null, StageUi.Panel, size: 6.5f, align: TextAlignmentOptions.TopLeft);
            var pips = new Image[item.costs.Length];
            for (int p = 0; p < pips.Length; p++) pips[p] = ui.Box(widget.rect, new Rect(4f + p * 8f, 12f, 6f, 4f), StageUi.Off, true);
            var price = ui.Label(widget.rect, new Rect(50f, 8f, 60f, 10f), "", 6f, TextAlignmentOptions.Right, StageUi.Focus);
            void Tell() => card.Say(item.Name, item.Description + "\n" + (!shop && levelOf(item) is > 0 and var have ? RogueText.Get("InThisRun", have, item.costs.Length) : !Mine.Has(item) ? RogueText.Unlock(item.unlock, Mine.tally)
                : !shop ? RogueText.Get("NotInThisRun") : Mine.Price(item) is var cost && cost < 0 ? RogueText.Get("Maxed") : cost > Mine.wallet ? RogueText.Get("Poor") : RogueText.Get("Buy", cost)));
            widget.focused = Tell;
            widget.press = () =>
            {
                if (!shop) return;
                if (!Mine.Buy(item)) { Play(Sound.Denied); return; }
                SaveSystem.SavePersonalProfile();
                Play(Sound.Prize);
                Tell();
            };
            widget.refresh = one =>
            {
                int level = levelOf(item), cost = shop ? Mine.Price(item) : -1;
                for (int p = 0; p < pips.Length; p++) pips[p].color = p < level ? StageUi.Focus : StageUi.Off;
                price.text = !Mine.Has(item) ? RogueText.Get("Locked") : !shop ? $"{level}/{item.costs.Length}" : cost < 0 ? RogueText.Get("Maxed") : cost.ToString();
                price.color = !shop && level > 0 || cost >= 0 && cost <= Mine.wallet && Mine.Has(item) ? StageUi.Focus : StageUi.Soft;
                one.back.color = !shop && level > 0 || cost >= 0 && cost <= Mine.wallet && Mine.Has(item) ? StageUi.Button : StageUi.Panel;
            };
            widget.refresh(widget);
        }
    }

    // What stands on the shelves. A pause also shows what the hub has on pages of its own.
    protected static readonly string[] hubShelves = { "Relics", "Curses", "Fusions", "Records" }, runShelves = { "Relics", "Curses", "Fusions", "Characters", "Workshop", "Records" };
    protected virtual string[] Shelves => hubShelves;

    protected void OpenCollection(int shelf)
    {
        var page = OpenScreen("Collection");
        var shelves = Shelves;
        bool many = shelves.Length > 4;
        string open = shelves[shelf];
        // The table of the fusions needs every row it can get.
        var card = new Card(ui, page.root, open == "Fusions" ? new Rect(12f, 175f, 232f, 31f) : open == "Workshop" ? new Rect(12f, 168f, 232f, 34f) : new Rect(12f, 164f, 232f, 38f));
        StageWidget tab = null;
        float pitch = 234f / shelves.Length;
        for (int i = 0; i < shelves.Length; i++)
        {
            int target = i;
            // Six names do not fit side by side, so there the pictures stand for them and the card says the name.
            var widget = page.Add(new Rect(12f + i * pitch, 30f, pitch - 2.5f, 15f), many ? null : RogueText.Get(shelves[i]), many ? Sign(shelves[i]) : null,
                () => { if (target == shelf) return; Close(); OpenCollection(target); }, i == shelf ? StageUi.Selected : StageUi.Button, size: 6f);
            widget.focused = () => card.Say(RogueText.Get(shelves[target]) + (many ? "   < L  R >" : ""), Found(shelves[target]));
            if (i == shelf) tab = widget;
        }
        switch (open)
        {
            case "Relics": Shelf(page, card, RogueProfile.ByRarity(RogueContent.Relics), "relic"); break;
            case "Curses": Shelf(page, card, RogueProfile.BySide(RogueContent.Curses), "curse"); break;
            case "Fusions": Fusions(page, card); break;
            case "Characters": Faces(page, card); break;
            case "Workshop": Upgrades(page, card, RogueRun.LevelInRun, false); break;
            default: Records(page); break;
        }
        page.SetFocus(tab);
        // The shoulders turn the pages from anywhere.
        page.animate += _ =>
        {
            var input = PlayerInputManager.Instance;
            int step = input == null || Top != page ? 0 : (input.AnyGetDown(PlayerAction.ActionR) ? 1 : 0) - (input.AnyGetDown(PlayerAction.ActionL) ? 1 : 0);
            if (step == 0) return;
            Play(Sound.Move);
            Close();
            OpenCollection((shelf + step + shelves.Length) % shelves.Length);
        };
    }

    static Sprite Sign(string shelf) => shelf switch
    {
        "Relics" => RogueArt.Get(RogueArt.Mark.Chest), "Curses" => RogueArt.Get(RogueArt.Mark.Curse), "Fusions" => RogueArt.LowMystery(),
        "Characters" => Portrait("Bomberman"), "Workshop" => RogueArt.Get(RogueArt.Mark.Hammer), _ => RogueArt.Get(RogueArt.Mark.Book)
    };

    // Who there is, without the wardrobe: nobody changes clothes in the middle of a run.
    void Faces(StagePage page, Card card)
    {
        for (int i = 0; i < RogueContent.Characters.Length; i++)
        {
            var item = RogueContent.Characters[i];
            bool open = Mine.Has(item), here = RogueRun.State.players.Exists(build => build.character == item.id);
            var widget = page.Add(new Rect(12f + i % 6 * 39f, 50f + i / 6 * 54f, 36f, 48f), null, Portrait(item.id), () => { }, here ? StageUi.Good : StageUi.Panel);
            StageUi.Place(widget.icon.rectTransform, new Rect(2f, 4f, 32f, 32f));
            if (!open)
            {
                widget.icon.color = new Color(0f, 0f, 0f, 0.75f);
                ui.Picture(widget.rect, new Rect(10f, 12f, 16f, 16f), RogueArt.Get(RogueArt.Mark.Lock));
                ui.Box(widget.rect, new Rect(3f, 39f, 30f, 5f), StageUi.Off, true);
                ui.Box(widget.rect, new Rect(4f, 40f, Mathf.Max(1f, 28f * RogueProfile.Progress(item.unlock, Mine.tally)), 3f), StageUi.Gold, true);
            }
            widget.focused = () => card.Say(open ? item.Name : item.Name + "   " + RogueText.Get("Locked"),
                open ? $"{RogueText.Get("Passive")}: {item.Description}" : item.Description + "\n" + RogueText.Unlock(item.unlock, Mine.tally));
        }
    }

    string Found(string shelf)
    {
        int Open(RogueItem[] items) => Array.FindAll(items, Mine.Has).Length;
        return shelf switch
        {
            "Relics" => $"{Open(RogueContent.Relics)}/{RogueContent.Relics.Length}\n" + RogueText.Get("AboutRelics"),
            "Curses" => $"{Open(RogueContent.Curses)}/{RogueContent.Curses.Length}\n" + RogueText.Get("AboutCurses"),
            "Fusions" => $"{Mine.found.FindAll(id => id.StartsWith("fusion/", StringComparison.Ordinal)).Count}/{RogueBombs.All.Length * (RogueBombs.All.Length - 1) / 2}\n" + RogueText.Get("AboutFusions"),
            "Characters" => $"{Open(RogueContent.Characters)}/{RogueContent.Characters.Length}",
            "Workshop" when Shelves.Length > 4 => RogueText.Get("WorkshopInRun"),
            _ => ""
        };
    }

    void Shelf(StagePage page, Card card, RogueItem[] items, string kind)
    {
        // Four rows fit above the card, so more things stand closer together.
        int columns = Mathf.Max(11, Mathf.CeilToInt(items.Length / 4f));
        float pitch = 233.2f / columns, wide = pitch - 1.7f, bar = wide - 4f;
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            bool open = Mine.Has(item);
            var widget = page.Add(new Rect(12f + i % columns * pitch, 50f + i / columns * 27f, wide, 24f), null, PictureOf(kind, item), () => { },
                kind == "curse" ? item.kind == "boon" ? StageUi.Good : StageUi.Bad : item.rarity switch { 3 => new Color32(196, 104, 20, 255), 2 => StageUi.Button, _ => StageUi.Good });
            if (!open)
            {
                widget.icon.color = new Color(0f, 0f, 0f, 0.8f);
                ui.Box(widget.rect, new Rect(2f, 19f, bar, 3f), StageUi.Off, true);
                ui.Box(widget.rect, new Rect(2f, 19f, Mathf.Max(1f, bar * RogueProfile.Progress(item.unlock, Mine.tally)), 3f), StageUi.Gold, true);
            }
            widget.focused = () => card.Say(open ? item.Title : item.Title + "   " + RogueText.Get("Locked"), open ? item.Description : item.Description + "\n" + RogueText.Unlock(item.unlock, Mine.tally));
        }
    }

    // A table with every bomb twice: one along the top, the other one down the side, and what they make where they meet.
    void Fusions(StagePage page, Card card)
    {
        const float Left = 12f, Top = 47f, Wide = 29f, High = 16f;
        var all = RogueProfile.BombsByEffort();
        var heads = new List<(StageWidget widget, int bomb, bool top)>();
        Rect Place(int column, int row) => new(Left + column * Wide, Top + row * High, Wide - 1f, High - 1f);
        bool Opened(RogueBombs.Kind kind) => Mine.Has(RogueContent.Bomb(kind));
        string Way(RogueBombs.Kind kind) => RogueText.Bomb(kind) + ": " + RogueText.Unlock(RogueContent.Bomb(kind)?.unlock, Mine.tally);
        // Every place of the table, to walk along its rows and columns. The ones that nobody can enter stay empty.
        var table = new StageWidget[all.Length + 1, all.Length + 1];
        StageWidget Walk(StageWidget from, int column, int row, Vector2Int step)
        {
            for (int x = column + step.x, y = row + step.y; x >= 0 && y >= 0 && x <= all.Length && y <= all.Length; x += step.x, y += step.y)
                if (table[x, y] != null) return table[x, y];
            if (step.y >= 0) return from;
            StageWidget above = null;
            foreach (var tab in page.widgets)
                if (tab.area.yMax <= Top && (above == null || Mathf.Abs(tab.area.center.x - from.area.center.x) < Mathf.Abs(above.area.center.x - from.area.center.x))) above = tab;
            return above;
        }
        void Enter(StageWidget widget, int column, int row)
        {
            table[column, row] = widget;
            widget.next = step => Walk(widget, column, row, step);
            widget.rect.gameObject.AddComponent<RectMask2D>(); // Nothing of a picture leaves its place.
        }

        // The bomb of the game in its own size. The place is a pixel lower than the tile.
        void Fit(StageWidget widget, bool known)
        {
            float tall = widget.icon.sprite ? widget.icon.sprite.rect.height : 16f;
            StageUi.Place(widget.icon.rectTransform, new Rect(Mathf.Floor((widget.area.width - 16f) * 0.5f), Mathf.Floor((widget.area.height - tall) * 0.5f), 16f, tall));
            if (!known) widget.icon.color = new Color(0.42f, 0.45f, 0.6f, 0.75f); // In the shade, but the table can still be read.
        }
        // The two bombs of a place light up at the ends of its row and its column.
        void Light(int column, int row)
        {
            foreach (var (widget, bomb, top) in heads) widget.back.color = bomb == (top ? column : row) ? StageUi.Selected : StageUi.Button;
        }

        var corner = Place(0, 0);
        ui.Box(page.root, corner, StageUi.Off);
        ui.Label(page.root, corner, "+", 9f, TextAlignmentOptions.Center, StageUi.Gold);
        for (int n = 0; n < all.Length; n++)
            foreach (bool top in new[] { true, false })
            {
                int bomb = n;
                var kind = all[n];
                bool open = Opened(kind);
                var head = page.Add(top ? Place(n + 1, 0) : Place(0, n + 1), null, RogueArt.Bomb(kind), () => { }, StageUi.Button);
                Fit(head, open);
                Enter(head, top ? n + 1 : 0, top ? 0 : n + 1);
                heads.Add((head, bomb, top));
                head.focused = () =>
                {
                    Light(top ? bomb : -1, top ? -1 : bomb);
                    card.Say(RogueText.Bomb(kind) + (open ? "" : "   " + RogueText.Get("Locked")), open ? RogueText.BombDetail(kind, 3) : RogueText.Unlock(RogueContent.Bomb(kind)?.unlock, Mine.tally));
                };
            }
        for (int row = 0; row < all.Length; row++)
        for (int column = 0; column < all.Length; column++)
        {
            int a = row, b = column;
            RogueBombs.Kind one = all[a], two = all[b];
            var place = Place(column + 1, row + 1);
            if (a == b)
            {
                // No bomb fuses with itself. Only a dark place: a lock would promise that it opens.
                ui.Box(page.root, place, StageUi.Dark);
                continue;
            }
            bool found = Mine.found.Contains("fusion/" + RogueBombs.FusedRow(one, two));
            var widget = page.Add(place, null, found ? RogueBombs.Frames(RogueBombs.Encode(one, two) + RogueBombs.FusedLook)?[3] : RogueArt.LowMystery(), () => { }, found ? StageUi.Good : StageUi.Panel);
            Fit(widget, true);
            Enter(widget, column + 1, row + 1);
            widget.focused = () =>
            {
                Light(b, a);
                var closed = !Opened(one) ? one : !Opened(two) ? two : RogueBombs.Kind.None;
                card.Say(RogueText.Fused(one, two) + (found ? "" : "   " + RogueText.Get("Unknown")),
                    closed != RogueBombs.Kind.None ? Way(closed) : !found ? RogueText.Get("AboutFusions") : RogueText.BombDetail(one, 3, true) + " " + RogueText.BombDetail(two, 3, true));
            };
        }
    }

    void Records(StagePage page)
    {
        var tally = Mine.tally;
        var rows = new (string key, string value)[]
        {
            ("Runs", tally.runs.ToString()), ("Wins", tally.wins.ToString()), ("Deepest", $"{tally.best}/{RogueRun.Rooms}"),
            ("FastestWin", Mine.bestTime > 0f ? AdventureSession.FormatTime(Mine.bestTime) : "--:--"), ("Defeated", tally.kills.ToString()),
            ("Elites", tally.elites.ToString()), ("Bosses", tally.bosses.ToString()), ("LongestChain", tally.chain.ToString()),
            ("Fusions", tally.fusions.ToString()), ("Earned", tally.sparks.ToString())
        };
        for (int i = 0; i < rows.Length; i++)
        {
            ui.Label(page.root, new Rect(20f, 49f + i * 11.3f, 150f, 11f), RogueText.Get(rows[i].key), 7f);
            ui.Label(page.root, new Rect(170f, 49f + i * 11.3f, 66f, 11f), rows[i].value, 7f, TextAlignmentOptions.Right, StageUi.Focus);
        }
    }
}
