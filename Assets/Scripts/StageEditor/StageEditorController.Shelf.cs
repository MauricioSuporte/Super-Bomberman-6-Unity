using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The first page: every saved stage as a picture, and the ways to begin a new one.
public sealed partial class StageEditorController
{
    const float CardWidth = 57f, CardHeight = 51f; // Four by three inside the frame.
    const int Columns = 4;

    sealed class Pending
    {
        public Image picture;
        public Func<CustomStage> stage;
    }

    readonly Queue<Pending> pending = new();
    readonly List<Sprite> thumbnails = new();
    static string lastStage = "";

    static readonly Rect grid = new(13f, 30f, Columns * CardWidth, 3f * CardHeight);

    void Rows(StagePage page, int count) => page.Scrollable(grid, Mathf.Ceil(count / (float)Columns) * CardHeight, CardHeight);

    StageWidget Card(StagePage page, int index, string text, Func<CustomStage> stage, StageIcon icon, Action press, Color? color = null)
    {
        var widget = page.Add(new Rect(grid.x + index % Columns * CardWidth, grid.y + index / Columns * CardHeight, CardWidth - 1f, CardHeight - 1f), null, null, press, color);
        widget.scrolls = true;
        if (stage != null)
        {
            var picture = ui.Picture(widget.rect, new Rect(5f, 2f, 46f, 39f), null);
            pending.Enqueue(new Pending { picture = picture, stage = stage });
        }
        else ui.Picture(widget.rect, new Rect(12f, 5f, 32f, 32f), StageIcons.Get(icon));
        widget.label = ui.Label(widget.rect, new Rect(1f, 41f, CardWidth - 3f, 8f), text, 6.5f, TextAlignmentOptions.Center);
        widget.label.characterWidthAdjustment = 18f; // Long arena names get narrow letters first.
        return widget;
    }

    // One picture per frame. A weak device opens the page at once and fills it in.
    void LoadNextThumbnail()
    {
        while (pending.Count > 0)
        {
            var next = pending.Dequeue();
            if (!next.picture) continue;
            var stage = next.stage();
            if (stage == null) continue;
            var sprite = StagePainter.Preview(stage);
            thumbnails.Add(sprite);
            next.picture.sprite = sprite;
            next.picture.enabled = true;
            return;
        }
    }

    void ReleaseThumbnails()
    {
        pending.Clear();
        foreach (var sprite in thumbnails)
        {
            if (!sprite) continue;
            Destroy(sprite.texture);
            Destroy(sprite);
        }
        thumbnails.Clear();
    }

    void OpenShelf()
    {
        ReleaseThumbnails();
        board.Visible = false;
        adventuresLast = false;
        var stages = SaveSystem.CustomStages;
        var page = OpenScreen("MyStages");
        ui.Label(page.root, new Rect(186f, 1f, 66f, 12f), $"{stages.Count}/{SaveSystem.MaxCustomStages}", 7f, TextAlignmentOptions.Right, title: true);
        page.back = Then(OpenHome);
        int index = 0;
        StageWidget focus = null;
        if (draft != null && !draft.Stage.InAdventure)
        {
            // Left for the title screen in the middle of something.
            focus = Card(page, index++, StageText.Get("Continue"), () => draft.Stage, StageIcon.Play, OpenDraft, StageUi.Good);
        }
        var create = Card(page, index++, StageText.Get("New"), null, StageIcon.Plus, OpenTemplates, StageUi.Good);
        foreach (var stage in stages)
        {
            var one = stage;
            var card = Card(page, index++, one.name, () => one, StageIcon.Play, () => OpenStageCard(one));
            if (one.id == lastStage) focus ??= card;
        }
        Rows(page, index);
        if (stages.Count == 0)
            ui.Label(page.root, new Rect(20f, 90f, 214f, 80f), StageText.Get("ShelfEmpty"), 7.5f, TextAlignmentOptions.TopLeft, wrap: true);

        float x = grid.x;
        void Bottom(string key, StageIcon icon, Action press)
        {
            page.Add(new Rect(x, 185f, CardWidth - 1f, 16f), StageText.Get(key), StageIcons.Get(icon), press).label.textWrappingMode = TextWrappingModes.Normal;
            x += CardWidth;
        }
        Bottom("Back", StageIcon.Left, () => page.back());
        Bottom("PasteCode", StageIcon.Share, PasteCode);
        Bottom("Music", StageIcon.Music, OpenMusic);
        Bottom("Help", StageIcon.Help, () => OpenHelp());
        page.SetFocus(focus ?? create);
        toastBox.transform.SetAsLastSibling();
    }

    void ReopenShelf()
    {
        while (pages.Count > 0) Close();
        OpenShelf();
    }

    void OpenDraft()
    {
        while (pages.Count > 0) Close();
        ReleaseThumbnails();
        OpenWorkbench();
    }

    void Edit(CustomStage stage, bool isNew)
    {
        void Go()
        {
            draft = new StageDraft(stage, isNew);
            hidden = 0;
            tool = Tool.Brush;
            lastStage = stage.id;
            if (stage.InAdventure) openAdventure = stage.adventure;
            OpenDraft();
        }
        if (draft == null || !draft.Dirty) Go();
        else Ask(StageText.Get("DropDraft"), "Yes", Go);
    }

    void OpenStageCard(CustomStage stage)
    {
        lastStage = stage.id;
        bool full = SaveSystem.CustomStages.Count >= SaveSystem.MaxCustomStages;
        int index = SaveSystem.IndexOfCustomStage(stage.id);
        OpenMenu(stage.name, new[]
        {
            Choice("Edit", StageIcon.Brush, () => { Close(); Edit(stage, false); }, color: StageUi.Good),
            Choice("Battle", StageIcon.Play, () => PlayMatch(stage)),
            Choice("Rename", StageIcon.Rename, () =>
            {
                Close();
                AskName(StageText.Get("Rename"), stage.name, name =>
                {
                    var copy = stage.Copy();
                    copy.name = name;
                    SaveSystem.StoreCustomStage(copy);
                    if (draft != null && draft.Stage.id == copy.id) draft.Change(item => item.name = name);
                    ReopenShelf();
                });
            }),
            Choice("Duplicate", StageIcon.Copy, () =>
            {
                var copy = stage.Copy();
                copy.id = lastStage = CustomStage.NewId();
                copy.name = CopyName(stage.name);
                SaveSystem.StoreCustomStage(copy);
                ReopenShelf();
            }, !full),
            Choice("Publish", StageIcon.Star, () => { Close(); PublishBattle(stage); }),
            Choice("CopyCode", StageIcon.Share, () =>
            {
                GUIUtility.systemCopyBuffer = stage.ToCode();
                Close();
                Toast(StageText.Get("CodeCopied"));
            }),
            Choice("Earlier", StageIcon.Left, () => { SaveSystem.MoveCustomStage(stage.id, -1); ReopenShelf(); }, index > 0),
            Choice("Later", StageIcon.Right, () => { SaveSystem.MoveCustomStage(stage.id, 1); ReopenShelf(); }, index < SaveSystem.CustomStages.Count - 1),
            Choice("Delete", StageIcon.Trash, () => Ask(string.Format(StageText.Get("DeleteAsk"), stage.name), "Delete", () =>
            {
                SaveSystem.DeleteCustomStage(stage.id);
                if (draft != null && draft.Stage.id == stage.id) draft = null;
                ReopenShelf();
            }, StageIcon.Trash), color: StageUi.Bad)
        });
        Top.SetFocus(Top.widgets[1]);
    }

    static string CopyName(string name)
    {
        int number = 2, space = name.LastIndexOf(' ');
        if (space > 0 && int.TryParse(name.Substring(space + 1), out int last)) { number = last + 1; name = name.Substring(0, space); }
        string end = " " + number;
        return (name.Length + end.Length > CustomStage.MaxName ? name.Substring(0, CustomStage.MaxName - end.Length) : name) + end;
    }

    // Goes to the regular stage list with this stage already chosen.
    void PlayMatch(CustomStage stage)
    {
        foreach (var issue in new CustomLayout(stage).Issues)
            if (issue.Blocking) { Refuse(IssueText(issue)); return; }
        SaveSystem.SetBattleModeStageIndex(BattleArenaLayout.CustomStage, SaveSystem.IndexOfCustomStage(stage.id));
        Leave("BattleModeMenu");
    }

    void PasteCode()
    {
        var stage = CustomStage.FromCode(GUIUtility.systemCopyBuffer);
        if (stage == null) { Refuse(StageText.Get("CodeInvalid")); return; }
        stage.adventure = "";
        stage.Normalize();
        if (string.IsNullOrEmpty(stage.name)) stage.name = StageText.Get("NewName");
        if (!SaveSystem.StoreCustomStage(stage)) { Refuse(string.Format(StageText.Get("ListFull"), SaveSystem.MaxCustomStages)); return; }
        lastStage = stage.id;
        ReopenShelf();
        Toast(string.Format(StageText.Get("CodeAdded"), stage.name));
    }

    // ----- New stage -----

    string NewName()
    {
        string start = StageText.Get("NewName");
        for (int number = 1; ; number++)
        {
            string name = $"{start} {number}";
            bool taken = false;
            foreach (var stage in SaveSystem.CustomStages) taken |= stage.name == name;
            if (!taken) return name;
        }
    }

    void OpenTemplates()
    {
        bool inAdventure = adventuresLast;
        if (inAdventure ? AdventureFull() : SaveSystem.CustomStages.Count >= SaveSystem.MaxCustomStages)
        {
            if (!inAdventure) Refuse(string.Format(StageText.Get("ListFull"), SaveSystem.MaxCustomStages));
            return;
        }
        pending.Clear();
        var page = OpenScreen("NewTitle");
        ui.Label(page.root, new Rect(86f, 186f, 152f, 14f), StageText.Get("NewNote"), 7f, TextAlignmentOptions.Right);
        int index = 0;
        void Add(string text, Func<CustomStage> make, Color? color = null)
        {
            Card(page, index++, text, make, StageIcon.Plus, () =>
            {
                Begin(make());
            }, color);
        }
        Add(StageText.Get("TemplateClassic"), () => CustomStage.Blank(""), StageUi.Good);
        Add(StageText.Get("TemplateOpen"), StageTemplates.Open, StageUi.Good);
        int surprise = Environment.TickCount;
        Add(StageText.Get("TemplateSurprise"), () => StageTemplates.Surprise(surprise), StageUi.Good);
        // The player's own battle stages are a start too.
        if (inAdventure) foreach (var own in SaveSystem.CustomStages) { var one = own; Add(one.name, one.Copy, StageUi.Selected); }
        for (int stage = 1; stage <= BattleArenaLayout.Last; stage++)
        {
            int one = stage;
            Card(page, index++, StageText.Look(one.ToString()), () => StageTemplates.FromArena(one, 0), StageIcon.Plus, () => OpenArena(one));
        }
        Rows(page, index);
        page.Add(new Rect(grid.x, 185f, 70f, 16f), StageText.Get("Back"), StageIcons.Get(StageIcon.Left), () => page.back());
        page.back = Then(inAdventure ? OpenAdventure : OpenShelf);
        page.FocusFirst();
    }

    void Begin(CustomStage stage)
    {
        if (adventuresLast) { EditInAdventure(StageTemplates.Populate(stage), NewStageName(false)); return; }
        stage.id = CustomStage.NewId();
        stage.name = NewName();
        Edit(stage, true);
    }

    void OpenArena(int arena)
    {
        var page = OpenScreen(StageText.Look(arena.ToString()), StageText.Look(arena.ToString()));
        var names = BattleModeMenu.VariantNames(arena);
        for (int i = 0; i < BattleArenaLayout.Count; i++)
        {
            int variant = i;
            Card(page, i, i < names.Length ? names[i] : "", () => StageTemplates.FromArena(arena, variant), StageIcon.Plus, () => Begin(StageTemplates.FromArena(arena, variant)));
        }
        Rows(page, BattleArenaLayout.Count);
        page.Add(new Rect(grid.x, 185f, 70f, 16f), StageText.Get("Back"), StageIcons.Get(StageIcon.Left), () => page.back());
        page.FocusFirst();
    }
}
