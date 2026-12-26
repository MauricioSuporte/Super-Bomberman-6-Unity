using System;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using Assets.Scripts.SaveSystem;
using TMPro;
using UnityEngine;

// The stages that other players published: find one, see everything about it, and play it at once.
public sealed partial class StageEditorController
{
    const float RowHeight = 41f, HalfWidth = 114f;
    static readonly Rect results = new(13f, 60f, HalfWidth * 2f, RowHeight * 3f);

    static readonly CommunityQuery query = new();
    static CommunityList found;       // The last answer. Coming back from a stage shows it at once.
    static string foundFor = "";
    static string lastCommunity = "";
    static int communityPlayers = 1;
    // The kind of stages to look for. The Normal Game and Battle Mode lead here from their own menus.
    public static string OpenCommunityNext { get; set; }
    static bool communityFromCreator; // The page of a stage that was just published goes back to the creator.
    static bool VisitsBattles => CommunityQuery.Kinds[query.kind] == CommunityStage.Battle;
    int request; // Late answers to an old question are ignored.

    void Exit()
    {
        TitleScreenBootstrap.SkipNextIntroSequence();
        TitleScreenSkip.OpenStageCreator = true;
        Leave("TitleScreen");
    }

    static void ShowOnly(string kind)
    {
        int index = Array.IndexOf(CommunityQuery.Kinds, kind);
        if (index == query.kind) return;
        query.kind = index;
        query.page = 0;
        query.text = query.author = "";
        // The group of the mode's own menu is the best first guess.
        communityPlayers = Mathf.Clamp(GameSession.Instance ? GameSession.Instance.ActivePlayerCount : 1, 1, 4);
    }

    // Back to the menu that asked for the list, on the same option.
    void LeaveCommunity()
    {
        if (VisitsBattles)
        {
            BattleModeMenu.OpenDirectlyAtStageSelect = BattleModeMenu.ReturnToCommunity = true;
            Leave("BattleModeMenu");
            return;
        }
        SaveFileMenu.OpenCommunityOnNextOpen = true;
        Leave("SaveFileMenu");
    }

    void OpenCommunity()
    {
        ReleaseThumbnails();
        board.Visible = false;
        var page = OpenScreen("Community");
        page.back = LeaveCommunity;

        float changed = 0f;
        void Changed()
        {
            query.page = 0;
            changed = Time.unscaledTime + 0.35f; // The hand may still be turning the wheel.
        }
        void Wheel(Rect area, string prefix, string[] values, Func<int> get, Action<int> set)
        {
            var widget = page.Add(area, "", null, null, null, w =>
            {
                w.Show(true);
                string key = values[get()];
                w.label.text = $"<color={Arrow}><</color> {StageText.Get(prefix + key)} <color={Arrow}>></color>";
            }, size: 6.5f);
            widget.grab = true;
            widget.adjust = amount =>
            {
                set((get() + (amount > 0 ? 1 : values.Length - 1)) % values.Length);
                Changed();
            };
        }
        Wheel(new Rect(13f, 28f, 113f, 14f), "Sort_", CommunityQuery.Sorts, () => query.sort, value =>
        {
            query.sort = value;
            if (CommunityQuery.Sorts[value] == "random") query.seed = UnityEngine.Random.Range(1, 1000000);
        });
        Wheel(new Rect(127f, 28f, 114f, 14f), "Show_", CommunityQuery.Shows, () => query.show, value => query.show = value);

        var search = page.Add(new Rect(13f, 43f, 212f, 14f), "", StageMini.Get("search"), () => AskName(StageText.Get("CommunitySearch"), query.text, text =>
        {
            query.text = text;
            query.author = "";
            query.page = 0;
            Reopen(OpenCommunity);
        }, CustomStage.MaxName, true), StageUi.Panel, w =>
        {
            w.Show(true);
            w.label.text = query.author.Length > 0 ? string.Format(StageText.Get("CommunityBy"), query.authorName)
                : query.text.Length > 0 ? query.text : $"<color=#A8BAE2>{StageText.Get("CommunitySearchHint")}</color>";
        }, size: 6.5f, align: TextAlignmentOptions.Left);
        FitMini(search);
        page.Add(new Rect(226f, 43f, 15f, 14f), null, StageIcons.Get(StageIcon.Cross), () =>
        {
            query.text = query.author = "";
            query.page = 0;
            Reopen(OpenCommunity);
        }, StageUi.Bad, w => w.Show(query.text.Length > 0 || query.author.Length > 0));

        var note = ui.Label(page.root, new Rect(22f, 80f, 210f, 60f), "", 8f, TextAlignmentOptions.Center, null, true);
        var number = ui.Label(page.root, new Rect(181f, 185f, 40f, 16f), "", 7f, TextAlignmentOptions.Center);
        float x = 13f;
        StageWidget Bottom(float width, string key, StageIcon icon, Action press, Color? color = null, Action<StageWidget> refresh = null)
        {
            var widget = page.Add(new Rect(x, 185f, width - 1f, 16f), key, StageIcons.Get(icon), press, color, refresh, size: 6.5f);
            x += width;
            return widget;
        }
        void Turn(int step)
        {
            if (found == null) return;
            query.page = Mathf.Clamp(query.page + step, 0, found.Pages - 1);
            Load(true);
        }
        Bottom(60f, StageText.Get("Back"), StageIcon.Left, () => page.back());
        x = 160f;
        Bottom(20f, null, StageIcon.Left, () => Turn(-1), null, w => w.Show(found != null && query.page > 0));
        x += 41f; // The number of the page.
        Bottom(20f, null, StageIcon.Right, () => Turn(1), null, w => w.Show(found != null && query.page < found.Pages - 1));

        page.tick = () =>
        {
            if (changed <= 0f || Time.unscaledTime < changed) return false;
            changed = 0f;
            Load(false);
            return false;
        };
        toastBox.transform.SetAsLastSibling();
        if (found != null && foundFor == query.Path) Show(true);
        else Load(true);

        void Clear()
        {
            page.Remove(widget => widget.scrolls);
            if (Top == page) ReleaseThumbnails(); // A stage may be open above while the list arrives.
            page.Scrollable(results, 0f, RowHeight);
            number.text = "";
        }

        void Load(bool focus)
        {
            Clear();
            int mine = ++request;
            if (CommunityQuery.Shows[query.show] == CommunityQuery.Recent)
            {
                found = PlayedHere();
                foundFor = query.Path;
                Show(focus);
                return;
            }
            found = null;
            note.text = StageText.Get("CommunityLoading");
            page.Refresh();
            string asked = query.Path;
            CommunityApi.List(query, (list, error) =>
            {
                if (!this || leaving || mine != request || !pages.Contains(page)) return;
                if (list == null)
                {
                    note.text = StageText.Get("Community_" + error);
                    var again = page.Add(new Rect(78f, 142f, 100f, 16f), StageText.Get("CommunityRetry"), StageIcons.Get(StageIcon.Turn), () => Load(true), StageUi.Good);
                    again.scrolls = true; // Leaves together with the list.
                    if (Top == page && focus) page.SetFocus(again);
                    page.Refresh();
                    return;
                }
                found = list;
                foundFor = asked;
                Show(focus);
            });
        }

        void Show(bool focus)
        {
            Clear();
            note.text = found.stages.Count > 0 ? "" : StageText.Get(CommunityQuery.Shows[query.show] == "mine" ? "CommunityNoneMine" : "CommunityNone");
            StageWidget first = null, last = null;
            for (int i = 0; i < found.stages.Count; i++)
            {
                var card = CommunityCard(page, i, found.stages[i]);
                first ??= card;
                if (found.stages[i].id == lastCommunity) last = card;
            }
            page.Scrollable(results, (found.stages.Count + 1) / 2 * RowHeight, RowHeight);
            number.text = $"{query.page + 1}/{found.Pages}";
            page.Refresh();
            if (focus && pages.Contains(page)) page.SetFocus(last ?? first ?? page.widgets[0]);
        }
    }

    static void FitMini(StageWidget widget)
    {
        if (widget.icon) StageUi.Place(widget.icon.rectTransform, new Rect(4f, (widget.area.height - 8f) * 0.5f, 8f, 8f));
    }

    // The stages that were already played here open without a connection.
    static CommunityList PlayedHere()
    {
        var list = new CommunityList();
        foreach (var stage in SaveSystem.RecentCommunityStages())
            if ((query.kind == 0 || stage.kind == CommunityQuery.Kinds[query.kind]) && (query.text.Length == 0 || Contains(stage.name) || Contains(stage.author) || Contains(stage.ShownId) || Contains(stage.id)))
                list.stages.Add(stage);
        list.total = list.pageSize = Mathf.Max(1, list.stages.Count);
        return list;
        static bool Contains(string text) => System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, query.text, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
    }

    StageWidget CommunityCard(StagePage page, int index, CommunityStage stage)
    {
        var card = page.Add(new Rect(results.x + index % 2 * HalfWidth, results.y + index / 2 * RowHeight, HalfWidth - 1f, RowHeight - 1f), null, null, () => OpenCommunityStage(stage));
        card.scrolls = true;
        var picture = ui.Picture(card.rect, new Rect(2f, 2f, 42f, 36f), null);
        pending.Enqueue(new Pending { picture = picture, stage = () => stage.First });
        ui.Label(card.rect, new Rect(47f, 2f, 64f, 10f), stage.name, 7f, TextAlignmentOptions.Left, StageUi.Focus);
        ui.Label(card.rect, new Rect(47f, 11f, 64f, 9f), stage.author, 6f, TextAlignmentOptions.Left, StageUi.Text);
        void Fact(float x, float y, string icon, string text, float width, Color? color = null)
        {
            ui.Picture(card.rect, new Rect(x, y, 8f, 8f), StageMini.Get(icon));
            ui.Label(card.rect, new Rect(x + 9f, y - 1f, width, 10f), text, 6f, TextAlignmentOptions.Left, color);
        }
        Fact(47f, 20f, stage.liked ? "heart" : "heartOff", stage.Counted ? Short(stage.likes) : "-", 22f);
        Fact(80f, 20f, "play", stage.Counted ? Short(stage.plays) : "-", 22f);
        if (stage.IsAdventure)
        {
            Fact(47f, 29f, "flag", stage.plays > 0 ? stage.ClearRate + "%" : "-", 22f);
            Fact(80f, 29f, "stages", stage.Parts.ToString(), 22f);
        }
        else Fact(47f, 29f, "date", stage.created > 0 ? Day(stage.created) : "-", 55f, StageUi.Soft);
        if (stage.cleared) ui.Picture(card.rect, new Rect(35f, 3f, 8f, 8f), StageMini.Get("done"));
        return card;
    }

    static string Short(int number) => number < 1000 ? number.ToString() : number < 10000 ? $"{number / 1000}.{number % 1000 / 100}K" : number < 1000000 ? number / 1000 + "K" : number / 1000000 + "M";

    static string Day(long seconds)
    {
        var date = DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(seconds, 0, 253402300799)).LocalDateTime;
        return date.ToString(SaveSystem.GetLanguage() switch { GameLanguage.Japanese => "yyyy/MM/dd", GameLanguage.English => "yyyy-MM-dd", _ => "dd/MM/yyyy" }, System.Globalization.CultureInfo.InvariantCulture);
    }

    static string Clock(int thousandths) => $"{AdventureSession.FormatTime(thousandths / 1000f)}.{thousandths % 1000 / 10:00}";

    // ----- One stage -----

    void OpenCommunityStage(CommunityStage stage)
    {
        lastCommunity = stage.id;
        board.Visible = false;
        var page = OpenScreen(stage.name.ToUpperInvariant(), stage.name.ToUpperInvariant());
        page.back = communityFromCreator ? Then(stage.IsAdventure ? OpenAdventure : OpenShelf) : Then(OpenCommunity);
        var pictureBox = ui.Box(page.root, new Rect(13f, 29f, 108f, 92f), StageUi.Gold, true);
        ui.Box(pictureBox.transform, new Rect(1f, 1f, 106f, 90f), StageUi.Dark, true);
        var picture = ui.Picture(page.root, new Rect(15f, 31f, 104f, 88f), null);
        pending.Enqueue(new Pending { picture = picture, stage = () => stage.First });

        var idText = ui.Label(page.root, new Rect(127f, 28f, 114f, 12f), $"<size=6><color=#A8BAE2>ID</color></size> {stage.ShownId}", 9f, TextAlignmentOptions.Left, StageUi.Focus);
        idText.enableAutoSizing = false;
        var facts = new List<TextMeshProUGUI>();
        void Fact(int row, string icon)
        {
            float y = 41f + row * 11f;
            ui.Picture(page.root, new Rect(127f, y + 1f, 8f, 8f), StageMini.Get(icon));
            facts.Add(ui.Label(page.root, new Rect(138f, y, 103f, 10f), "", 7f));
        }
        string[] icons = stage.IsAdventure ? new[] { "maker", "date", "heart", "play", "flag", "clock", "stages" } : new[] { "maker", "date", "heart", "play", "bomb" };
        for (int i = 0; i < icons.Length; i++) Fact(i, icons[i]);
        void ShowFacts()
        {
            facts[0].text = stage.author;
            facts[1].text = stage.created > 0 ? Day(stage.created) : "-";
            facts[2].text = string.Format(StageText.Get("CommunityLikes"), stage.Counted ? stage.likes : "-");
            facts[3].text = string.Format(StageText.Get("CommunityPlays"), stage.Counted ? stage.plays : "-");
            if (!stage.IsAdventure) { facts[4].text = StageText.Get("ModeBattle"); return; }
            facts[4].text = string.Format(StageText.Get("CommunityClears"), stage.Counted ? stage.clears : "-", stage.Counted ? stage.ClearRate : "-");
            facts[5].text = stage.best > 0 ? $"{Clock(stage.best)}  {stage.bestName}" : stage.Counted ? StageText.Get("CommunityNoBest") : "-";
            facts[6].text = string.Format(StageText.Get("StageCount"), stage.Parts) + (stage.myBest > 0 ? $"  <color=#A8BAE2>{StageText.Get("CommunityYou")} {Clock(stage.myBest)}</color>" : "");
        }
        ShowFacts();
        if (!stage.Readable || stage.Missing > 0)
        {
            var warning = ui.Box(page.root, new Rect(15f, 101f, 104f, 18f), StageUi.Bad, true);
            ui.Label(warning.transform, new Rect(2f, 0f, 100f, 18f), StageText.Get(stage.Readable ? "CommunityMissing" : "CommunityUnreadable"), 6f, TextAlignmentOptions.Center, null, true);
        }

        const float half = HalfWidth, third = 76f;
        void Wheel(Rect area, string key, StageIcon icon, Func<string> value, Action<int> change)
        {
            var widget = page.Add(area, "", StageIcons.Get(icon), null, null, w =>
            {
                w.Show(true);
                w.label.text = $"{StageText.Get(key)} <color={Arrow}><</color><color={Value}>{value()}</color><color={Arrow}>></color>";
            }, align: TextAlignmentOptions.Left);
            widget.grab = true;
            widget.adjust = change;
        }
        StageWidget play;
        if (stage.IsAdventure)
        {
            var difficulty = DifficultyOption();
            Wheel(new Rect(13f, 124f, half - 1f, 15f), "Difficulty", StageIcon.Heart, difficulty.value, difficulty.adjust);
            Wheel(new Rect(13f + half, 124f, half - 1f, 15f), "Players", StageIcon.Start1, () => communityPlayers.ToString(), amount => communityPlayers = (communityPlayers - 1 + (amount > 0 ? 1 : 3)) % 4 + 1);
            play = page.Add(new Rect(13f, 140f, half - 1f, 18f), StageText.Get("CommunityPlay"), StageIcons.Get(StageIcon.Play), () => PlayAdventure(stage), StageUi.Good, w => w.Show(stage.Readable));
            page.Add(new Rect(13f + half, 140f, half - 1f, 18f), StageText.Get("CommunityBombers"), StageIcons.Get(StageIcon.Start4), () =>
            {
                SaveSystem.ChooseCommunityAdventure(stage);
                SaveFileMenu.OpenCommunityOnNextOpen = true;
                BomberSkinSelectMenu.PendingModeScene = "SaveFileMenu";
                Leave("SaveFileMenu");
            }, null, w => w.Show(stage.Readable));
        }
        else
        {
            Wheel(new Rect(13f, 124f, HalfWidth * 2f - 1f, 15f), "CommunityOpponents", StageIcon.Start2, () => StageTestPlay.Opponents.ToString(), amount => StageTestPlay.Opponents = (StageTestPlay.Opponents - 1 + (amount > 0 ? 1 : 4)) % 5 + 1);
            if (StageTestPlay.Opponents < 1) StageTestPlay.Opponents = 1;
            page.Add(new Rect(13f + half, 140f, half - 1f, 18f), StageText.Get("CommunityQuick"), StageIcons.Get(StageIcon.Play), () => { if (Fits(stage)) FadeAway(() => CommunityPlay.StartBattle(stage)); }, null, w => w.Show(stage.Readable));
            // The match that was being set up goes on with this stage.
            play = page.Add(new Rect(13f, 140f, half - 1f, 18f), StageText.Get("CommunityMatch"), StageIcons.Get(StageIcon.Check), () =>
            {
                if (!Fits(stage)) return;
                SaveSystem.ChooseCommunityBattle(stage);
                BattleModeMenu.OpenDirectlyAtStageSelect = BattleModeMenu.ReturnToCommunity = !communityFromCreator;
                Leave("BattleModeMenu");
            }, StageUi.Good, w => w.Show(stage.Readable));
        }
        page.Refresh();
        page.Add(new Rect(13f, 159f, half - 1f, 18f), StageText.Get("CommunityOnline"), StageMini.Get("globe"), () => PlayOnline(stage), null, w => { w.Show(stage.Readable); FitMini(w); });
        var like = page.Add(new Rect(13f + half, 159f, half - 1f, 18f), "", StageMini.Get("heart"), Like, null, w =>
        {
            w.Show(!stage.mine, stage.liked);
            w.icon.sprite = StageMini.Get(stage.liked ? "heart" : "heartOff");
            w.label.text = StageText.Get(stage.mine ? "CommunityYours" : stage.liked ? "CommunityLiked" : "CommunityLike");
            FitMini(w);
        });
        float x = 13f;
        void Bottom(string key, StageIcon icon, Action press, Color? color = null)
        {
            page.Add(new Rect(x, 185f, third - 1f, 16f), StageText.Get(key), StageIcons.Get(icon), press, color, size: 6.5f);
            x += third;
        }
        Bottom("Back", StageIcon.Left, () => page.back());
        Bottom("CommunityCopyId", StageIcon.Copy, () =>
        {
            GUIUtility.systemCopyBuffer = stage.ShownId;
            Toast(string.Format(StageText.Get("CommunityIdCopied"), stage.ShownId));
        });
        Bottom("CommunityMore", StageIcon.Menu, () => OpenCommunityMore(stage));
        page.SetFocus(play.enabled ? play : page.widgets[^3]);
        toastBox.transform.SetAsLastSibling();

        page.tick = () =>
        {
            string news = CommunityPlay.TakeMessage();
            if (news.Length == 0) return false;
            Toast(news);
            CommunityApi.Get(stage.id, Fresh);
            return false;
        };

        // The numbers may be old: the list was open for a while, or the player just finished the stage.
        void Fresh(CommunityApi.Answer answer)
        {
            if (answer.stage == null) return;
            stage.likes = answer.stage.likes; stage.plays = answer.stage.plays; stage.clears = answer.stage.clears; stage.best = answer.stage.best;
            stage.bestName = answer.stage.bestName; stage.myBest = answer.stage.myBest; stage.created = answer.stage.created; stage.authorId = answer.stage.authorId;
            stage.parts = answer.stage.parts; stage.liked = answer.stage.liked; stage.mine = answer.stage.mine; stage.played = answer.stage.played; stage.cleared = answer.stage.cleared;
            if (!this || !pages.Contains(page)) return;
            ShowFacts();
            page.Refresh();
        }
        CommunityApi.Get(stage.id, Fresh);

        void Like()
        {
            bool liked = !stage.liked;
            CommunityApi.Like(stage.id, liked, answer =>
            {
                Fresh(answer);
                if (!this || leaving || answer.error.Length == 0) return;
                Refuse(StageText.Get("Community_" + answer.error));
            });
        }
    }

    // A battle stage with trouble is never published by the game, but a code can also come from somewhere else.
    bool Fits(CommunityStage stage)
    {
        foreach (var issue in new CustomLayout(stage.First).Issues)
            if (issue.Blocking) { Refuse(IssueText(issue)); return false; }
        return true;
    }

    void PlayAdventure(CommunityStage stage)
    {
        void Go(int first) => FadeAway(() => CommunityPlay.StartAdventure(stage, first, StageTestPlay.Difficulty, communityPlayers));
        int reached = SaveSystem.ProgressOf(CommunityStage.PlayId(stage.id))?.reached ?? 0;
        if (reached <= 0 || reached >= stage.AdventureStages.stages.Count) { Go(0); return; }
        OpenMenu(stage.name, new[]
        {
            new Option { text = string.Format(StageText.Get("AdventureContinue"), reached + 1), icon = StageIcon.Play, press = () => Go(reached), color = StageUi.Good },
            Choice("AdventureRestart", StageIcon.Turn, () => Go(0))
        }, StageText.Get("CommunityContinueNote"));
    }

    void PlayOnline(CommunityStage stage)
    {
        if (!stage.IsAdventure && !Fits(stage)) return;
        if (stage.IsAdventure) SaveSystem.ChooseCommunityAdventure(stage);
        else SaveSystem.ChooseCommunityBattle(stage);
        CommunityPlay.RoomMode = stage.IsAdventure ? OnlineRoomMode.NormalGame : OnlineRoomMode.BattleMode;
        Leave(NetworkLobby.SceneName);
    }

    void OpenCommunityMore(CommunityStage stage)
    {
        var options = new List<Option>
        {
            Choice("CommunityMoreBy", StageIcon.Adventure, () =>
            {
                query.author = stage.authorId;
                query.authorName = stage.author;
                query.text = "";
                query.show = query.page = 0;
                Reopen(OpenCommunity);
            }, stage.authorId.Length > 0 && !communityFromCreator)
        };
        if (stage.mine)
            options.Add(Choice("CommunityRemove", StageIcon.Trash, () => Ask(string.Format(StageText.Get("CommunityRemoveAsk"), stage.name), "CommunityRemove", () => CommunityApi.Remove(stage.id, answer =>
            {
                if (!this || leaving) return;
                if (answer.error.Length > 0) { Refuse(StageText.Get("Community_" + answer.error)); return; }
                found = null;
                Top.back = Close;
                while (pages.Count > 1) Close();
                Top.back();
                Toast(StageText.Get("CommunityRemoved"));
            }), StageIcon.Trash), color: StageUi.Bad));
        else
            options.Add(Choice("CommunityReport", StageIcon.Warn, () => Ask(StageText.Get("CommunityReportAsk"), "CommunityReport", () => CommunityApi.Report(stage.id, answer =>
            {
                if (!this || leaving) return;
                Close();
                if (answer.error.Length > 0) Refuse(StageText.Get("Community_" + answer.error));
                else Toast(StageText.Get("CommunityReported"));
            }), StageIcon.Warn), color: StageUi.Bad));
        OpenMenu(stage.name, options);
    }

    // ----- Publishing -----

    void PublishBattle(CustomStage stage)
    {
        foreach (var issue in new CustomLayout(stage).Issues)
            if (issue.Blocking) { Refuse(IssueText(issue)); return; }
        ConfirmPublish(stage.name, CommunityStage.Battle, () => CommunityCode.Of(stage), 0, CommunityCode.HasUserTiles(stage));
    }

    void PublishAdventure(CustomAdventure adventure)
    {
        if (adventure.stages.Count == 0) { Refuse(StageText.Get("PublishEmpty")); return; }
        for (int i = 0; i < adventure.stages.Count; i++)
            foreach (var issue in new CustomLayout(adventure.stages[i]).Issues)
                if (issue.Blocking) { Refuse($"{i + 1}. {adventure.stages[i].name}: {IssueText(issue)}"); return; }
        int proof = CommunityBook.ProofOf(adventure);
        if (proof > 0)
        {
            ConfirmPublish(adventure.name, CommunityStage.Adventure, () => CommunityCode.Of(adventure), proof, adventure.stages.Exists(CommunityCode.HasUserTiles));
            return;
        }
        OpenMenu(adventure.name, new[]
        {
            DifficultyOption(),
            Choice("PublishProve", StageIcon.Play, () =>
            {
                proving = adventure.id;
                openAdventure = adventure.id;
                TestAdventure(adventure, 0);
            }, color: StageUi.Good),
            Choice("No", StageIcon.Left, Close)
        }, StageText.Get("PublishProof"), 208f);
        Top.SetFocus(Top.widgets[2]);
    }

    static string proving = ""; // The adventure whose maker is playing it to publish it.

    // Back from the run: with the proof in the pocket the way goes on to the last question.
    bool ReturnFromProof()
    {
        if (proving.Length == 0) return false;
        var adventure = SaveSystem.FindAdventure(proving);
        proving = "";
        if (adventure == null) return false;
        OpenAdventure();
        if (CommunityBook.ProofOf(adventure) > 0) { PublishAdventure(adventure); Toast(StageText.Get("PublishProved")); }
        else Toast(StageText.Get("PublishNotProved"));
        return true;
    }

    void ConfirmPublish(string name, string kind, Func<string> code, int proof, bool ownTiles)
    {
        string author = OnlineVersionAuthenticator.PlayerName;
        if (!OnlineVersionAuthenticator.ValidPlayerName(author))
        {
            AskAuthor(() => ConfirmPublish(name, kind, code, proof, ownTiles));
            return;
        }
        string note = string.Format(StageText.Get("PublishAsk"), name, author) + (proof > 0 ? "\n" + string.Format(StageText.Get("PublishTime"), Clock(proof)) : "") + (ownTiles ? "\n\n" + StageText.Get("PublishTiles") : "");
        bool sending = false;
        var page = OpenMenu(StageText.Get("Publish"), new[]
        {
            Choice("Publish", StageIcon.Share, () =>
            {
                if (sending) return;
                sending = true;
                Toast(StageText.Get("PublishSending"));
                CommunityApi.Publish(name, author, kind, code(), proof, answer =>
                {
                    sending = false;
                    if (!this || leaving) return;
                    if (answer.error.Length > 0 || answer.stage == null) { Refuse(StageText.Get("Community_" + (answer.error.Length > 0 ? answer.error : "offline"))); return; }
                    found = null;
                    Published(answer.stage);
                });
            }, color: StageUi.Good),
            Choice("PublishAuthor", StageIcon.Rename, () => { Close(); AskAuthor(() => ConfirmPublish(name, kind, code, proof, ownTiles)); }),
            Choice("No", StageIcon.Left, Close)
        }, note, 208f);
        page.SetFocus(page.widgets[1]);
    }

    void AskAuthor(Action then) => AskName(StageText.Get("PublishAuthor"), OnlineVersionAuthenticator.PlayerName, name =>
    {
        if (!OnlineVersionAuthenticator.ValidPlayerName(name)) { Refuse(StageText.Get("PublishAuthorBad")); return; }
        OnlineVersionAuthenticator.PlayerName = name;
        then();
    });

    void Published(CommunityStage stage)
    {
        lastCommunity = stage.id;
        communityFromCreator = true;
        while (pages.Count > 0) Close();
        ReleaseThumbnails();
        OpenCommunityStage(stage);
        OpenMenu(StageText.Get("PublishDone"), new[]
        {
            Choice("CommunityCopyId", StageIcon.Copy, () =>
            {
                GUIUtility.systemCopyBuffer = stage.ShownId;
                Close();
                Toast(string.Format(StageText.Get("CommunityIdCopied"), stage.ShownId));
            }, color: StageUi.Good),
            Choice("Back", StageIcon.Left, Close)
        }, string.Format(StageText.Get("PublishDoneNote"), stage.name, stage.ShownId), 200f);
    }
}
