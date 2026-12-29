using System;
using System.Collections.Generic;
using Assets.Scripts.SaveSystem;
using TMPro;
using UnityEngine;

// The first page, and the pages of the adventures: a row of stages for the Normal Game.
public sealed partial class StageEditorController
{
    static string openAdventure = ""; // The list of stages to come back to.
    static bool adventuresLast;

    void OpenHome()
    {
        ReleaseThumbnails();
        board.Visible = false;
        var page = OpenScreen("StageCreator");
        page.back = Exit;
        StageWidget Mode(float y, string key, StageIcon icon, string count, Action press)
        {
            var widget = page.Add(new Rect(19f, y, 216f, 62f), null, null, press, StageUi.Panel);
            ui.Picture(widget.rect, new Rect(8f, 15f, 32f, 32f), StageIcons.Get(icon));
            ui.Label(widget.rect, new Rect(48f, 7f, 124f, 13f), StageText.Get(key), 9f, TextAlignmentOptions.Left, StageUi.Focus);
            ui.Label(widget.rect, new Rect(172f, 7f, 38f, 13f), count, 7f, TextAlignmentOptions.Right, StageUi.Soft);
            ui.Label(widget.rect, new Rect(48f, 23f, 162f, 34f), StageText.Get(key + "Info"), 7f, TextAlignmentOptions.TopLeft, null, true);
            return widget;
        }
        var normal = Mode(38f, "ModeNormal", StageIcon.Adventure, $"{SaveSystem.Adventures.Count}/{SaveSystem.MaxAdventures}", Then(OpenAdventures));
        var battle = Mode(108f, "ModeBattle", StageIcon.Bomb, $"{SaveSystem.CustomStages.Count}/{SaveSystem.MaxCustomStages}", Then(OpenShelf));
        float x = 19f;
        void Bottom(string key, StageIcon icon, Action press)
        {
            page.Add(new Rect(x, 183f, 71f, 16f), StageText.Get(key), StageIcons.Get(icon), press);
            x += 72.5f;
        }
        Bottom("Back", StageIcon.Exit, () => page.back());
        Bottom("Music", StageIcon.Music, OpenMusic);
        Bottom("Help", StageIcon.Help, () => OpenHelp());
        page.SetFocus(adventuresLast ? normal : battle);
        if (!adventuresLast && SaveSystem.CustomStages.Count == 0) page.SetFocus(normal);
        toastBox.transform.SetAsLastSibling();
    }

    // Closes everything and opens another list.
    Action Then(Action open) => () =>
    {
        while (pages.Count > 0) Close();
        open();
    };

    void Reopen(Action open) => Then(open)();

    // ----- Adventures -----

    void OpenAdventures()
    {
        ReleaseThumbnails();
        board.Visible = false;
        adventuresLast = true;
        var adventures = SaveSystem.Adventures;
        var page = OpenScreen("MyAdventures");
        page.back = Then(OpenHome);
        ui.Label(page.root, new Rect(186f, 1f, 66f, 12f), $"{adventures.Count}/{SaveSystem.MaxAdventures}", 7f, TextAlignmentOptions.Right, title: true);
        int index = 0;
        StageWidget focus = null;
        var create = Card(page, index++, StageText.Get("New"), null, StageIcon.Plus, NewAdventure, StageUi.Good);
        foreach (var adventure in adventures)
        {
            var one = adventure;
            var card = Card(page, index++, one.name, one.stages.Count > 0 ? () => one.stages[0] : null, StageIcon.Adventure, () => { openAdventure = one.id; Reopen(OpenAdventure); });
            ui.Box(card.rect, new Rect(38f, 1f, 16f, 9f), StageUi.Dark, true);
            ui.Label(card.rect, new Rect(38f, 1f, 16f, 9f), one.stages.Count.ToString(), 6.5f, TextAlignmentOptions.Center, StageUi.Focus);
            if (one.id == openAdventure) focus = card;
        }
        Rows(page, index);
        if (adventures.Count == 0)
            ui.Label(page.root, new Rect(20f, 90f, 214f, 80f), StageText.Get("AdventuresEmpty"), 7.5f, TextAlignmentOptions.TopLeft, wrap: true);
        float x = grid.x;
        void Bottom(string key, StageIcon icon, Action press)
        {
            page.Add(new Rect(x, 185f, CardWidth - 1f, 16f), StageText.Get(key), StageIcons.Get(icon), press).label.textWrappingMode = TextWrappingModes.Normal;
            x += CardWidth;
        }
        Bottom("Back", StageIcon.Left, () => page.back());
        Bottom("PasteCode", StageIcon.Share, PasteAdventure);
        Bottom("Music", StageIcon.Music, OpenMusic);
        Bottom("Help", StageIcon.Help, () => OpenHelp());
        page.SetFocus(focus ?? create);
        toastBox.transform.SetAsLastSibling();
    }

    bool AdventuresFull()
    {
        if (SaveSystem.Adventures.Count < SaveSystem.MaxAdventures) return false;
        Refuse(string.Format(StageText.Get("ListFull"), SaveSystem.MaxAdventures));
        return true;
    }

    void NewAdventure()
    {
        if (AdventuresFull()) return;
        string start = StageText.Get("AdventureName"), name = start;
        for (int number = 1; ; number++)
        {
            name = $"{start} {number}";
            bool taken = false;
            foreach (var item in SaveSystem.Adventures) taken |= item.name == name;
            if (!taken) break;
        }
        var adventure = CustomAdventure.Create(name);
        SaveSystem.StoreAdventure(adventure);
        openAdventure = adventure.id;
        Reopen(OpenAdventure);
    }

    void PasteAdventure()
    {
        var adventure = CustomAdventure.FromCode(GUIUtility.systemCopyBuffer);
        if (adventure == null) { Refuse(StageText.Get("AdventureCodeInvalid")); return; }
        if (AdventuresFull()) return;
        adventure.Renewed();
        if (adventure.name.Length == 0) adventure.name = StageText.Get("AdventureName");
        SaveSystem.StoreAdventure(adventure);
        openAdventure = adventure.id;
        Reopen(OpenAdventures);
        Toast(string.Format(StageText.Get("CodeAdded"), adventure.name));
    }

    // ----- One adventure -----

    void OpenAdventure()
    {
        ReleaseThumbnails();
        board.Visible = false;
        adventuresLast = true;
        if (SaveSystem.FindAdventure(openAdventure) is not { } adventure) { OpenAdventures(); return; }
        var page = OpenScreen(adventure.name.ToUpperInvariant(), adventure.name.ToUpperInvariant());
        page.back = Then(OpenAdventures);
        ui.Label(page.root, new Rect(186f, 1f, 66f, 12f), $"{adventure.stages.Count}/{CustomAdventure.MaxStages}", 7f, TextAlignmentOptions.Right, title: true);
        int index = 0;
        StageWidget focus = null;
        for (int i = 0; i < adventure.stages.Count; i++)
        {
            int number = i;
            var one = adventure.stages[i];
            bool open = draft != null && draft.Dirty && draft.Stage.id == one.id;
            var card = Card(page, index++, $"{(open ? "* " : "")}{number + 1}. {one.name}", () => one, StageIcon.Play, () => OpenAdventureStage(adventure, number), open ? StageUi.Good : null);
            if (one.boss != 0) ui.Picture(card.rect, new Rect(2f, 1f, 12f, 12f), StageIcons.Get(StageIcon.Boss));
            if (one.id == lastStage) focus = card;
        }
        if (draft != null && draft.Dirty && draft.Stage.adventure == adventure.id && adventure.IndexOf(draft.Stage.id) < 0)
            focus = Card(page, index++, "* " + draft.Stage.name, () => draft.Stage, StageIcon.Play, OpenDraft, StageUi.Good);
        var add = Card(page, index++, StageText.Get("New"), null, StageIcon.Plus, OpenTemplates, StageUi.Good);
        Card(page, index++, StageText.Get("NewBoss"), null, StageIcon.Boss, OpenBossTemplates, StageUi.Good);
        Rows(page, index);

        float x = grid.x;
        void Bottom(string key, StageIcon icon, Action press, Color? color = null)
        {
            page.Add(new Rect(x, 185f, CardWidth - 1f, 16f), StageText.Get(key), StageIcons.Get(icon), press, color, w => w.Show(adventure.stages.Count > 0 || key != "PlayAll"))
                .label.textWrappingMode = TextWrappingModes.Normal;
            x += CardWidth;
        }
        Bottom("Back", StageIcon.Left, () => page.back());
        Bottom("PlayAll", StageIcon.Play, () => TestAdventure(adventure, 0), StageUi.Good);
        Bottom("Options", StageIcon.Settings, () => OpenAdventureMenu(adventure));
        Bottom("Help", StageIcon.Help, () => OpenHelp());
        page.SetFocus(focus ?? add);
        toastBox.transform.SetAsLastSibling();
    }

    void OpenAdventureMenu(CustomAdventure adventure) => OpenMenu(adventure.name, new[]
    {
        DifficultyOption(),
        Choice("PlayNormalGame", StageIcon.Play, () =>
        {
            SaveFileMenu.OpenAdventuresOnNextOpen = true;
            BomberSkinSelectMenu.PendingModeScene = "SaveFileMenu";
            Leave("SaveFileMenu");
        }, adventure.stages.Count > 0),
        Choice("StartItems", StageIcon.Item, () =>
        {
            Close();
            var first = adventure.stages[0];
            OpenStartItems(first, change =>
            {
                change(first);
                SaveSystem.StoreAdventureStage(first);
                if (draft != null && draft.Stage.id == first.id) draft.Change(change);
            });
        }, adventure.stages.Count > 0),
        Choice("Rename", StageIcon.Rename, () =>
        {
            Close();
            AskName(StageText.Get("Rename"), adventure.name, name =>
            {
                adventure.name = name;
                SaveSystem.StoreAdventure(adventure);
                Reopen(OpenAdventure);
            });
        }),
        Choice("Publish", StageIcon.Star, () => { Close(); PublishAdventure(adventure); }, adventure.stages.Count > 0),
        Choice("CopyCode", StageIcon.Share, () =>
        {
            GUIUtility.systemCopyBuffer = adventure.ToCode();
            Close();
            Toast(StageText.Get("CodeCopied"));
        }, adventure.stages.Count > 0),
        Choice("Duplicate", StageIcon.Copy, () =>
        {
            var copy = adventure.Copy().Renewed();
            copy.name = CopyName(adventure.name);
            SaveSystem.StoreAdventure(copy);
            openAdventure = copy.id;
            Reopen(OpenAdventures);
        }, SaveSystem.Adventures.Count < SaveSystem.MaxAdventures),
        Choice("Delete", StageIcon.Trash, () => Ask(string.Format(StageText.Get("DeleteAsk"), adventure.name), "Delete", () =>
        {
            SaveSystem.DeleteAdventure(adventure.id);
            if (draft != null && draft.Stage.adventure == adventure.id) draft = null;
            Reopen(OpenAdventures);
        }, StageIcon.Trash), color: StageUi.Bad)
    });

    static Option DifficultyOption() => new()
    {
        text = StageText.Get("TestDifficulty"), icon = StageIcon.Heart, value = () => DifficultyName(StageTestPlay.Difficulty),
        adjust = amount =>
        {
            var order = new[] { NormalGameDifficulty.Easy, NormalGameDifficulty.Normal, NormalGameDifficulty.Hard };
            StageTestPlay.Difficulty = order[(Array.IndexOf(order, StageTestPlay.Difficulty) + amount + order.Length) % order.Length];
        }
    };

    static string DifficultyName(NormalGameDifficulty difficulty) => difficulty switch
    {
        NormalGameDifficulty.Easy => GameTextDatabase.Common.Easy, NormalGameDifficulty.Hard => GameTextDatabase.Common.Hard, _ => GameTextDatabase.Common.Normal
    };

    void TestAdventure(CustomAdventure adventure, int first)
    {
        for (int i = first; i < adventure.stages.Count; i++)
            foreach (var issue in new CustomLayout(adventure.stages[i]).Issues)
                if (issue.Blocking) { Refuse($"{i + 1}. {adventure.stages[i].name}: {IssueText(issue)}"); return; }
        FadeAway(() =>
        {
            StageTestPlay.FromList = true;
            StageTestPlay.StartAdventure(adventure, first, StageTestPlay.Difficulty);
        });
    }

    void OpenAdventureStage(CustomAdventure adventure, int index)
    {
        var stage = adventure.stages[index];
        lastStage = stage.id;
        void Move(int step)
        {
            (adventure.stages[index], adventure.stages[index + step]) = (adventure.stages[index + step], adventure.stages[index]);
            SaveSystem.StoreAdventure(adventure);
            Reopen(OpenAdventure);
        }
        OpenMenu($"{index + 1}. {stage.name}", new[]
        {
            Choice("Edit", StageIcon.Brush, () =>
            {
                Close();
                if (draft != null && draft.Stage.id == stage.id) OpenDraft(); // With the changes that are not saved yet.
                else Edit(stage, false);
            }, color: StageUi.Good),
            Choice("PlayFrom", StageIcon.Play, () => { Close(); TestAdventure(adventure, index); }),
            Choice("Rename", StageIcon.Rename, () =>
            {
                Close();
                AskName(StageText.Get("Rename"), stage.name, name =>
                {
                    stage.name = name;
                    SaveSystem.StoreAdventureStage(stage);
                    if (draft != null && draft.Stage.id == stage.id) draft.Change(item => item.name = name);
                    Reopen(OpenAdventure);
                });
            }),
            Choice("Duplicate", StageIcon.Copy, () =>
            {
                var copy = stage.Copy();
                copy.id = lastStage = CustomStage.NewId();
                copy.name = CopyName(stage.name);
                adventure.stages.Insert(index + 1, copy);
                SaveSystem.StoreAdventure(adventure);
                Reopen(OpenAdventure);
            }, adventure.stages.Count < CustomAdventure.MaxStages),
            Choice("Earlier", StageIcon.Left, () => Move(-1), index > 0),
            Choice("Later", StageIcon.Right, () => Move(1), index < adventure.stages.Count - 1),
            Choice("ToBattle", StageIcon.Bomb, () =>
            {
                var copy = stage.Copy();
                copy.id = CustomStage.NewId();
                copy.adventure = "";
                copy.customItems = false; // Battles have amounts of their own.
                bool done = SaveSystem.StoreCustomStage(copy.Normalize());
                Close();
                if (done) Toast(StageText.Get("ToBattleDone"));
                else Refuse(string.Format(StageText.Get("ListFull"), SaveSystem.MaxCustomStages));
            }),
            Choice("Delete", StageIcon.Trash, () => Ask(string.Format(StageText.Get("DeleteAsk"), stage.name), "Delete", () =>
            {
                adventure.stages.RemoveAt(index);
                SaveSystem.StoreAdventure(adventure);
                if (draft != null && draft.Stage.id == stage.id) draft = null;
                Reopen(OpenAdventure);
            }, StageIcon.Trash), color: StageUi.Bad)
        });
        Top.SetFocus(Top.widgets[1]);
    }

    // ----- New stages of an adventure -----

    bool AdventureFull()
    {
        if (SaveSystem.FindAdventure(openAdventure) is not { } adventure || adventure.stages.Count < CustomAdventure.MaxStages) return false;
        Refuse(string.Format(StageText.Get("AdventureFull"), CustomAdventure.MaxStages));
        return true;
    }

    // Turns any drawing into the next stage of the open adventure.
    void EditInAdventure(CustomStage stage, string name)
    {
        stage.adventure = openAdventure;
        stage.id = CustomStage.NewId();
        stage.name = name;
        stage.customItems = false;
        stage.Normalize();
        Edit(stage, true);
    }

    string NewStageName(bool boss)
    {
        int count = SaveSystem.FindAdventure(openAdventure)?.stages.Count ?? 0;
        return $"{StageText.Get(boss ? "BossName" : "NewName")} {count + 1}";
    }

    void OpenBossTemplates()
    {
        if (AdventureFull()) return;
        var options = new List<Option>();
        for (int i = 1; i < StageBoss.Kinds; i++)
        {
            int kind = i;
            options.Add(new Option
            {
                text = StageText.Get("Boss" + (StageBoss.Kind)kind), icon = kind == 1 ? StageIcon.Bomb : StageIcon.Boss,
                press = () => EditInAdventure(StageTemplates.BossRoom(kind), NewStageName(true))
            });
        }
        OpenMenu(StageText.Get("NewBoss"), options, StageText.Get("NewBossHelp"), 200f);
    }

    // ----- Rows of the boss tab -----

    void BossRows(StagePage page, float left, float width, Func<Rect, string, Sprite, Action, Action<StageWidget>, StageWidget> add,
        Action<string, string, Sprite> info, ref float y)
    {
        const float row = 18f;
        float top = y;
        int index = 0;
        var stage = draft.Stage;
        void Explain(string key) => info(StageText.Get(key), StageText.Get(key + "Info"), StageBoss.Picture(draft.Stage) ?? StageIcons.Get(StageIcon.Boss));
        void Wheel(string key, StageIcon icon, Func<string> value, Action<CustomStage, int> change, bool rebuild = false)
        {
            var widget = add(new Rect(left + index % 2 * (width * 0.5f), top + index / 2 * row, width * 0.5f - 1f, row - 1f), "", StageIcons.Get(icon), null, w =>
            {
                w.Show(true);
                w.label.text = $"{StageText.Get(key)} <color={Arrow}><</color><color={Value}>{value()}</color><color={Arrow}>></color>";
            });
            widget.label.alignment = TextAlignmentOptions.Left;
            widget.focused = () => Explain(key);
            widget.grab = true;
            widget.adjust = amount =>
            {
                draft.Change(item => change(item, amount));
                if (rebuild) { page.Close(); pages.Remove(page); OpenPalette(Tab.Boss); }
                else widget.focused();
            };
            index++;
        }
        static int Around(int value, int amount, int count) => ((value + amount) % count + count) % count;

        Wheel("BossKind", StageIcon.Boss, () => StageText.Get("Boss" + (StageBoss.Kind)draft.Stage.boss), (item, amount) =>
        {
            item.boss = Around(item.boss, amount, StageBoss.Kinds);
            int place = item.spawns[CustomStage.BossStart];
            item.wallCells = CustomStage.Set(item.wallCells, place, CustomStage.Empty);
            item.SetFoe(place, null);
            if (item.portal == place) item.portal = -1;
            if (StageBoss.IsGiant(item.boss)) item.bossLevel = Mathf.Max(1, item.bossLevel);
        }, true);
        if (stage.boss == 0)
        {
            y = top + row;
            return;
        }
        bool giant = StageBoss.IsGiant(stage.boss);
        Wheel("BossLevel", StageIcon.Star, () => draft.Stage.bossLevel switch { 0 => GameTextDatabase.Common.Easy, 2 => GameTextDatabase.Common.Hard, _ => GameTextDatabase.Common.Normal },
            (item, amount) => item.bossLevel = giant ? 1 + Around(item.bossLevel - 1, amount, 2) : Around(item.bossLevel, amount, 3));
        if (!giant)
        {
            var bombers = StageBoss.Bombers();
            Wheel("BossCharacter", StageIcon.Start1, () => StageBoss.Name((BomberCharacter)draft.Stage.bossCharacter), (item, amount) =>
            {
                item.bossCharacter = (int)bombers[Around(Mathf.Max(0, Array.IndexOf(bombers, (BomberCharacter)item.bossCharacter)), amount, bombers.Length)];
                item.bossSkin = (int)BomberSkinResourceCatalog.NormalizeGeneratedSkin((BomberCharacter)item.bossCharacter, (BomberSkin)item.bossSkin);
            });
            Wheel("BossColor", StageIcon.Bucket, () => draft.Stage.bossSkin.ToString(), (item, amount) => item.bossSkin = StageBoss.NextSkin(item.bossCharacter, item.bossSkin, amount));
            Wheel("BossLife", StageIcon.Heart, () => draft.Stage.bossLife.ToString(), (item, amount) => item.bossLife = 1 + Around(item.bossLife - 1, amount, StageBoss.MaxLife));
            Wheel("BossMount", StageIcon.Start2, () => StageText.Get("Mount" + StageBoss.Mounts[draft.Stage.bossMount]), (item, amount) => item.bossMount = Around(item.bossMount, amount, StageBoss.Mounts.Length));
        }
        var flag = add(new Rect(left + index % 2 * (width * 0.5f), top + index / 2 * row, width * 0.5f - 1f, row - 1f), StageText.Get("BossPlace"), StageIcons.Get(StageIcon.Start), () =>
        {
            Close();
            Choose(new StageBrush { layer = StageLayer.Start, start = CustomStage.BossStart, turn = '0' });
        }, null);
        flag.label.alignment = TextAlignmentOptions.Left;
        flag.focused = () => Explain("BossPlace");
        index++;
        y = top + (index + 1) / 2 * row;
        if (giant) return;

        y += 2f;
        const int columns = 9;
        float cell = width / columns;
        for (int i = 0; i < StageBoss.Items.Length; i++)
        {
            int item = i;
            var type = StageBoss.Items[i];
            var widget = add(new Rect(left + i % columns * cell, y + i / columns * row, cell - 1f, row - 1f), "", ItemIcon(type), null, w =>
            {
                int amount = draft.Stage.bossItems[item];
                w.Show(true, amount > 0);
                w.label.text = amount > 0 && StageBoss.Most(item) > 1 ? amount.ToString() : amount > 0 ? "+" : "-";
            });
            widget.focused = () => info(StageText.Get("Item" + type), StageText.Get("BossItemInfo"), ItemIcon(type));
            void Change(int step) => draft.Change(target => StageBoss.Give(target.bossItems, item, step));
            widget.press = () => Change(1);
        }
        y += (StageBoss.Items.Length + columns - 1) / columns * row;
    }
}
