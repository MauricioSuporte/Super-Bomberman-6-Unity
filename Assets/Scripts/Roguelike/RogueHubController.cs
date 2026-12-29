using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.MenuBackgrounds;
using Assets.Scripts.Netcode;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The home of the roguelike mode: who plays, the workshop, and everything there is to find.
public sealed class RogueHubController : RoguePages
{
    public static bool OpenWorkshopNext { get; set; }

    const float FadeSeconds = 0.35f;
    const int MostPlayers = 4;
    static int players = 1;

    Image curtain;
    RogueProfile Mine => RogueRun.Own;

    void Start()
    {
        Time.timeScale = 1f;
        PlayerPersistentStats.EnsureSessionBooted();
        ui = new StageUi(transform);
        MobileControlsRoot.EnsureEvents();
        BuildCurtain();
        if (RogueRun.HubSong is { } song && song && GameMusicController.Instance)
        {
            if (song.intro) GameMusicController.Instance.PlayMusicIntroThenLoop(song.intro, song.volume, song.loop, song.volume, 1f, false);
            else GameMusicController.Instance.PlayMusic(song.loop, song.volume, true, 1f, false);
        }
        if (NetSync.IsOnline) { StartCoroutine(OnlineRoutine()); return; }
        for (int id = 1; id <= MostPlayers; id++) Fit(id);
        OpenHome();
        if (OpenWorkshopNext) OpenWorkshop();
        OpenWorkshopNext = false;
        StartCoroutine(Fade(0f));
    }

    void OnEnable() => DebugMenu.Opened += Again;
    void OnDisable() => DebugMenu.Opened -= Again;

    // A tester opened everything, so the pages are drawn anew.
    void Again()
    {
        if (Busy || pages.Count == 0) return;
        while (pages.Count > 0) Close();
        if (NetSync.IsOnline) { lobby = null; return; } // It opens again by itself.
        OpenHome();
    }

    void Update()
    {
        Run();
        FollowLobby(OpenLobby, CloseLobby);
    }

    // ----- The run that was left -----

    static string Where(RogueRoomName at) => $"{RogueText.Get("World" + (at.room / RogueRun.RoomsPerWorld + 1))} - {(at.stop == (int)RogueStop.Shop ? RogueText.Get("Shop") : RogueText.Get("Room", at.room % RogueRun.RoomsPerWorld + 1))} - {AdventureSession.FormatTime(at.seconds)}";

    readonly struct RogueRoomName
    {
        public readonly int room, stop;
        public readonly float seconds;
        public RogueRoomName(int room, int stop, float seconds) => (this.room, this.stop, this.seconds) = (room, stop, seconds);
    }

    void GoOn(RogueSnapshot kept) => Leave(() =>
    {
        if (GameMusicController.Instance != null && !RogueRun.HubSong) GameMusicController.Instance.StopMusic();
        if (RogueRun.Resume(kept, kept.state.players.ConvertAll(build => build.id))) { RogueRun.Load(); return; }
        // Something in it no longer exists.
        RogueSave.Abandon();
        SceneManager.LoadScene(RogueRun.HubScene);
    });

    void AskNew()
    {
        var page = Open("NewRun", true);
        ui.Window(page.root, new Rect(24f, 66f, 208f, 92f), StageUi.Dark);
        ui.Label(page.root, new Rect(30f, 72f, 196f, 14f), RogueText.Get("NewRun"), 10f, TextAlignmentOptions.Center, StageUi.Focus);
        ui.Label(page.root, new Rect(32f, 88f, 192f, 34f), RogueText.Get("LoseKept"), 7f, TextAlignmentOptions.Top, StageUi.Text, true);
        page.Add(new Rect(32f, 128f, 92f, 24f), RogueText.Get("NewRun"), null, () => { if (NetSync.IsOnline) { Launch(false); return; } RogueSave.Abandon(); Go(); }, StageUi.Bad, size: 8f);
        page.SetFocus(page.Add(new Rect(132f, 128f, 92f, 24f), RogueText.Get("Back"), null, Close, size: 8f));
    }

    // ----- In a room -----

    // The menu is the same one. Everybody has their own characters and workshop, and only the owner starts.
    void OpenLobby()
    {
        StartCoroutine(Fade(0f));
        // What this machine wore here the last time.
        var profile = SaveSystem.PersonalProfile;
        Wear(Mine.Remembers(1) ? (BomberCharacter)Mine.characters[0] : (BomberCharacter)profile.player1SelectedCharacter,
            Mine.Remembers(1) ? (BomberSkin)Mine.skins[0] : (BomberSkin)profile.player1SelectedSkin);
        OpenHome();
    }

    void CloseLobby()
    {
        Busy = true;
        curtain.color = Color.black;
        curtain.gameObject.SetActive(true);
    }

    static void Wear(BomberCharacter character, BomberSkin skin) => Mirror.NetworkClient.Send(new RogueFaceWanted { character = (byte)character, skin = (byte)skin });

    void Launch(bool goOn)
    {
        if (!goOn) RogueSave.CountLate(RogueSave.Read(RogueSave.Load(true)));
        Answer(goOn, upgrades: string.Join(",", Mine.upgrades) + (Mine.everything ? RogueRun.EverythingMark : ""));
    }

    // The room waits here for its owner. The run starts right after.
    IEnumerator OnlineRoutine()
    {
        OpenWorkshopNext = false;
        ui.Fit();
        if (!NetSync.IsServer) yield break;
        var team = new List<int>();
        GameSession.Instance.GetActivePlayerIds(team);
        RogueSnapshot kept = null;
        yield return BombermanNetworkManager.ServerOpenRogueLobby(team, (run, _) => kept = run);
        if (SceneManager.GetActiveScene() != gameObject.scene || Leaving) yield break;
        BomberSkinSelectMenu.PendingModeScene = null;
        if (kept != null)
        {
            BombermanNetworkManager.ServerUseFaces(kept);
            if (RogueRun.Resume(kept, team)) { RogueRun.Load(); yield break; }
        }
        var ids = new List<int>();
        GameSession.Instance.GetActivePlayerIds(ids);
        PlayerPersistentStats.ApplyOnlineSelections(SaveSystem.BattleConfigurationData);
        RogueRun.Begin(ids);
        RogueRun.Load();
    }

    static bool Leaving => TitleScreenSkip.SkipNextIntro;

    // Who is still locked here can not enter a run from this menu.
    void Fit(int id)
    {
        var saved = PlayerPersistentStats.Get(id);
        // What opens here has nothing to do with the achievements, so this mode remembers a choice of its own.
        if (Mine.Remembers(id)) (saved.Character, saved.Skin) = ((BomberCharacter)Mine.characters[id - 1], (BomberSkin)Mine.skins[id - 1]);
        if (BomberSkinResourceCatalog.IsAvailableCharacter(saved.Character) && Mine.Has(RogueContent.Character(saved.Character)))
        {
            saved.Skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(saved.Character, saved.Skin);
            return;
        }
        saved.Character = BomberCharacter.Bomberman;
        saved.Skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(saved.Character, (BomberSkin)id);
    }

    void BuildCurtain()
    {
        var canvas = new GameObject("Fade", typeof(Canvas)).GetComponent<Canvas>();
        canvas.transform.SetParent(transform, false);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        curtain = new GameObject("Black", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        curtain.transform.SetParent(canvas.transform, false);
        curtain.rectTransform.anchorMin = Vector2.zero;
        curtain.rectTransform.anchorMax = Vector2.one;
        curtain.rectTransform.offsetMin = curtain.rectTransform.offsetMax = Vector2.zero;
        curtain.color = Color.black;
        curtain.raycastTarget = false;
    }

    IEnumerator Fade(float to)
    {
        curtain.gameObject.SetActive(true);
        yield return null;
        for (float alpha = curtain.color.a; alpha != to;)
        {
            alpha = Mathf.MoveTowards(alpha, to, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / FadeSeconds);
            curtain.color = new Color(0f, 0f, 0f, alpha);
            yield return null;
        }
        if (to <= 0f) curtain.gameObject.SetActive(false);
    }

    void Leave(Action then)
    {
        Busy = true;
        StartCoroutine(Go());
        IEnumerator Go() { yield return Fade(1f); then(); }
    }

    // ----- Pages -----

    StagePage OpenScreen(string title)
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
        return page;
    }

    void Wallet(StagePage page)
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

    void OpenHome()
    {
        var page = OpenScreen("Title");
        bool online = NetSync.IsOnline;
        int me = online ? BombermanNetworkManager.LocalRoomPlayerId : 0;
        bool Plays(int id) => online ? Array.IndexOf(BombermanNetworkManager.RoomPlayers, id) >= 0 : id <= players;
        void Exit() => AskLeaveRoom(RogueText.Get("LeaveRoom"), RogueText.Get("LeaveRoomAsk"), RogueText.Get("Back"));
        page.back = online ? Exit : () => Leave(() => { PlayerPersistentStats.RestoreSelections(); TitleScreenSkip.SkipNextIntro = true; SceneManager.LoadScene("TitleScreen"); });
        Wallet(page);
        ui.Label(page.root, new Rect(12f, 32f, 170f, 12f), Mine.tally.best > 0 ? RogueText.Get("Best", $"{(Mine.tally.best - 1) / 6 + 1}-{(Mine.tally.best - 1) % 6 + 1}") : "", 7f, TextAlignmentOptions.Left, StageUi.Soft);

        // The people who go, side by side. A press opens the wardrobe of that player.
        var faces = new StageWidget[MostPlayers];
        for (int i = 0; i < MostPlayers; i++)
        {
            int id = i + 1;
            faces[i] = page.Add(new Rect(12f + i * 59f, 48f, 55f, 58f), null, Portrait("Bomberman"), online && id != me ? null : () => OpenCharacters(id), id == me ? StageUi.Good : StageUi.Panel);
            var name = ui.Label(faces[i].rect, new Rect(1f, 46f, 53f, 11f), "", 5.5f, TextAlignmentOptions.Center);
            StageUi.Place(faces[i].icon.rectTransform, new Rect(11f, 8f, 32f, 32f));
            faces[i].refresh = widget =>
            {
                bool plays = Plays(id);
                var saved = PlayerPersistentStats.Get(id);
                widget.Show(plays);
                widget.icon.enabled = plays;
                widget.icon.sprite = HudCharacterPortraitCatalog.LoadSelection(saved.Character, saved.Skin, 0);
                name.text = !plays ? online ? "" : RogueText.Get("Player", id) : online ? BombermanNetworkManager.RoomPlayerName(id) : RogueContent.Character(saved.Character)?.Name;
            };
            faces[i].refresh(faces[i]);
        }
        var card = new Card(ui, page.root, new Rect(12f, 110f, 232f, 32f));
        for (int i = 0; i < MostPlayers; i++)
        {
            int id = i + 1;
            faces[i].focused = () =>
            {
                var item = RogueContent.Character(PlayerPersistentStats.Get(id).Character);
                card.Say(item?.Name ?? "", item?.Description ?? "");
            };
        }
        // A run that was left comes first. It needs a row of its own.
        var kept = online ? null : RogueSave.Kept();
        var asked = BombermanNetworkManager.RogueAsked;
        bool goesOn = online ? asked.kept : kept != null;
        var where = online ? new RogueRoomName(asked.room, asked.stop, asked.seconds) : kept != null ? new RogueRoomName(kept.state.room, kept.state.stop, kept.state.seconds) : default;
        float high = goesOn ? 19f : 26f, second = goesOn ? 167f : 147f, third = goesOn ? 188f : 178f;
        StageWidget goOn = null;
        if (goesOn && Owner)
        {
            goOn = page.Add(new Rect(12f, 146f, 114f, 19f), RogueText.Get("Continue"), RogueArt.Get(RogueArt.Mark.Portal), () => { if (online) Launch(true); else GoOn(kept); }, StageUi.Good, size: 8f);
            goOn.focused = () => card.Say(RogueText.Get("KeptRun") + ": " + RogueText.Get("Players", online ? BombermanNetworkManager.RoomPlayers.Length : kept.state.players.Count), Where(where) + "\n" + RogueText.Get("KeptText"));
        }
        // The guests see what the owner is about to choose.
        if (!Owner) ui.Label(page.root, new Rect(12f, 147f, 114f, high), (goesOn ? RogueText.Get("KeptRun") + ": " + Where(where) + "\n" : "") + RogueText.Get("Waiting"), 6f, TextAlignmentOptions.Center, StageUi.Soft, true);
        var go = !Owner ? null : goesOn ? page.Add(new Rect(130f, 146f, 114f, 19f), RogueText.Get("NewRun"), null, AskNew, size: 8f)
            : page.Add(new Rect(12f, 147f, 114f, 26f), RogueText.Get("Play"), RogueArt.Get(RogueArt.Mark.Portal), online ? () => Launch(false) : Go, StageUi.Good, size: 9f);
        // What a player gets out of the next run is the best reason to start it.
        if (go != null) go.focused = () =>
        {
            var (_, item, _) = Mine.Nearest();
            if (item != null) card.Say(RogueText.Get("Next") + ": " + item.Name, RogueText.Unlock(item.unlock, Mine.tally));
            else card.Say(RogueText.Get("Play"), "");
        };
        // A room already knows how many go, so the way out stands there.
        var place = new Rect(goesOn && Owner ? 12f : 130f, Owner ? second : 147f, goesOn && Owner ? 232f : 114f, high);
        var count = online ? page.Add(place, RogueText.Get("LeaveRoom"), null, Exit, size: 8f) : page.Add(place, RogueText.Get("Players", players), null, () => players = players % MostPlayers + 1, refresh: widget => widget.label.text = RogueText.Get("Players", players), size: 8f);
        count.focused = () => card.Say(online ? RogueText.Get("LeaveRoom") : RogueText.Get("Players", players), "");
        page.Add(new Rect(12f, third, 114f, goesOn ? 19f : 24f), RogueText.Get("Workshop"), RogueArt.Get(RogueArt.Mark.Hammer), OpenWorkshop, size: 8f);
        page.Add(new Rect(130f, third, 114f, goesOn ? 19f : 24f), RogueText.Get("Collection"), RogueArt.Get(RogueArt.Mark.Book), () => OpenCollection(0), size: 8f);
        page.SetFocus(goOn ?? go ?? Array.Find(faces, face => face.press != null) ?? count);
    }

    void Go() => Leave(() =>
    {
        var ids = new List<int>();
        for (int id = 1; id <= players; id++) ids.Add(id);
        if (GameMusicController.Instance != null && !RogueRun.HubSong) GameMusicController.Instance.StopMusic();
        RogueRun.Begin(ids);
        RogueRun.Load();
    });

    void OpenCharacters(int id)
    {
        var page = OpenScreen("Characters");
        ui.Label(page.root, new Rect(12f, 30f, 150f, 12f), RogueText.Get("Player", id), 7f, TextAlignmentOptions.Left, StageUi.Soft);
        var saved = PlayerPersistentStats.Get(id);
        var card = new Card(ui, page.root, new Rect(12f, 150f, 232f, 37f));
        var bag = ui.Group("Bag", page.root, new Rect(12f, 188f, 232f, 17f));
        // The page already marks who is chosen. From the cursor of the other selections comes only its L / R for the colours.
        var cursor = ui.Group("Cursor", page.root, new Rect(0f, 0f, 32f, 32f)).gameObject.AddComponent<BomberPortraitSelectionCursor>();
        cursor.Initialize(id);
        cursor.OnlyControls = true;
        var start = saved.Character;
        StageWidget first = null;
        var skins = new Dictionary<StageWidget, (BomberCharacter character, BomberSkin skin)>();
        void Point(StageWidget widget)
        {
            if (widget == null || !skins.TryGetValue(widget, out var one)) { cursor.gameObject.SetActive(false); return; }
            cursor.gameObject.SetActive(true);
            cursor.transform.SetAsLastSibling();
            StageUi.Place((RectTransform)cursor.transform, new Rect(widget.area.x + 2f, widget.area.y + 4f, 32f, 32f));
            cursor.Refresh(one.character, one.skin, new Vector2(32f, 32f));
        }
        for (int i = 0; i < RogueContent.Characters.Length; i++)
        {
            var item = RogueContent.Characters[i];
            var character = CharacterOf(item.id);
            bool open = Mine.Has(item);
            int skin = character == start ? (int)saved.Skin : id;
            var widget = page.Add(new Rect(12f + i % 6 * 39f, 44f + i / 6 * 52f, 36f, 48f), null, Portrait(item.id, skin), null, StageUi.Panel);
            StageUi.Place(widget.icon.rectTransform, new Rect(2f, 4f, 32f, 32f));
            if (!open)
            {
                widget.icon.color = new Color(0f, 0f, 0f, 0.75f);
                ui.Picture(widget.rect, new Rect(10f, 12f, 16f, 16f), RogueArt.Get(RogueArt.Mark.Lock));
                ui.Box(widget.rect, new Rect(3f, 39f, 30f, 5f), StageUi.Off, true);
                ui.Box(widget.rect, new Rect(4f, 40f, Mathf.Max(1f, 28f * RogueProfile.Progress(item.unlock, Mine.tally)), 3f), StageUi.Gold, true);
                widget.focused = () =>
                {
                    card.Say(item.Name + "   " + RogueText.Get("Locked"), item.Description + "\n" + RogueText.Unlock(item.unlock, Mine.tally));
                    Bag(bag, item);
                };
                widget.press = () => Play(Sound.Denied);
                continue;
            }
            skins[widget] = (character, BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, (BomberSkin)skin));
            widget.focused = () =>
            {
                card.Say(item.Name, $"{RogueText.Get("Passive")}: {item.Description}");
                Bag(bag, item);
            };
            // The directions walk between faces, L and R change the clothes, and a press takes who stands there.
            widget.press = () => Wear(widget);
            widget.refresh = one => one.Show(true, saved.Character == character);
            widget.refresh(widget);
            if (character == start) first = widget;
        }
        void Wear(StageWidget widget)
        {
            var (character, skin) = skins[widget];
            // In a room the server decides, because no two players may look the same.
            if (NetSync.IsOnline) RogueHubController.Wear(character, skin);
            else (saved.Character, saved.Skin) = (character, skin);
            Mine.Remember(NetSync.IsOnline ? 1 : id, character, skin);
            SaveSystem.SavePersonalProfile();
        }
        page.animate += _ =>
        {
            Point(page.Focus);
            var input = PlayerInputManager.Instance;
            int step = input == null || page.Focus == null ? 0 : (input.AnyGetDown(PlayerAction.ActionR) ? 1 : 0) - (input.AnyGetDown(PlayerAction.ActionL) ? 1 : 0);
            if (step == 0 || !skins.TryGetValue(page.Focus, out var one)) return;
            one.skin = (BomberSkin)StageBoss.NextSkin((int)one.character, (int)one.skin, step);
            skins[page.Focus] = one;
            page.Focus.icon.sprite = HudCharacterPortraitCatalog.LoadSelection(one.character, one.skin, 0);
            if (saved.Character == one.character) Wear(page.Focus);
            Play(Sound.Move);
        };
        if (first != null) page.SetFocus(first);
        else page.FocusFirst();
    }

    // What this character begins a run with, together with the workshop: the picture of each item and how many.
    void Bag(RectTransform row, RogueItem character)
    {
        for (int i = row.childCount - 1; i >= 0; i--) Destroy(row.GetChild(i).gameObject);
        ui.Window(row, new Rect(0f, 0f, row.sizeDelta.x, row.sizeDelta.y), StageUi.Glass);
        var stats = new RogueStats().Add(character.effects);
        foreach (string id in Mine.upgrades) stats.Add(RogueContent.Find(RogueContent.Upgrades, id)?.effects);
        float x = 3f;
        void Show(Sprite sprite, string count)
        {
            if (x > row.sizeDelta.x - 16f) return;
            ui.Picture(row, new Rect(x, 1.5f, 14f, 14f), sprite);
            x += 15f;
            if (count.Length == 0) return;
            ui.Label(row, new Rect(x, 2f, 24f, 13f), count, 7f, TextAlignmentOptions.Left, StageUi.Focus);
            x += 4f + count.Length * 6f;
        }
        Show(RogueArt.Bare(RoguePrize.Bomb), Mathf.Max(1, 1 + stats.Whole(RogueStat.bombs)).ToString());
        Show(RogueArt.Bare(RoguePrize.Fire), Mathf.Max(1, 1 + stats.Whole(RogueStat.fire)).ToString());
        Show(RogueArt.Bare(RoguePrize.Speed), (1 + stats.Whole(RogueStat.speed)).ToString());
        Show(RogueArt.Bare(RoguePrize.Heart), (1 + stats.Whole(RogueStat.hearts)).ToString());
        if (stats.Has(RogueStat.damage)) Show(RogueArt.Get(RogueArt.Mark.Damage), "+" + stats.Whole(RogueStat.damage) + "%");
        foreach (var item in RogueRun.StartItems(stats)) Show(RogueArt.BareSkill(item), "");
        if (stats.Has(RogueStat.startEgg)) Show(RogueArt.Bare(RoguePrize.Egg), "");
        if (stats.Has(RogueStat.startBomb)) Show(RogueArt.Bare(RoguePrize.Special), "?");
        if (stats.Has(RogueStat.startRelic)) Show(RogueArt.Prize(RoguePrize.Relic), stats.Whole(RogueStat.startRelic).ToString());
        if (stats.Has(RogueStat.startGold)) Show(RogueArt.Get(RogueArt.Mark.Coin), stats.Whole(RogueStat.startGold).ToString());
        if (stats.Has(RogueStat.rerolls)) Show(RogueArt.Get(RogueArt.Mark.Star), stats.Whole(RogueStat.rerolls).ToString());
        if (stats.Has(RogueStat.revive)) Show(RogueArt.Get(RogueArt.Mark.FirstBare, 3), "+" + stats.Whole(RogueStat.revive));
    }

    void OpenWorkshop()
    {
        var page = OpenScreen("Workshop");
        Wallet(page);
        var card = new Card(ui, page.root, new Rect(12f, 168f, 232f, 34f));
        var upgrades = RogueContent.Upgrades;
        float step = 118f / Mathf.Ceil(upgrades.Length / 2f);
        for (int i = 0; i < upgrades.Length; i++)
        {
            var item = upgrades[i];
            var widget = page.Add(new Rect(12f + i % 2 * 118f, 48f + i / 2 * step, 114f, step - 1.5f), item.Name, null, null, StageUi.Panel, size: 6.5f, align: TextAlignmentOptions.TopLeft);
            var pips = new Image[item.costs.Length];
            for (int p = 0; p < pips.Length; p++) pips[p] = ui.Box(widget.rect, new Rect(4f + p * 8f, 12f, 6f, 4f), StageUi.Off, true);
            var price = ui.Label(widget.rect, new Rect(50f, 8f, 60f, 10f), "", 6f, TextAlignmentOptions.Right, StageUi.Focus);
            void Tell() => card.Say(item.Name, item.Description + "\n" + (!Mine.Has(item) ? RogueText.Unlock(item.unlock, Mine.tally)
                : Mine.Price(item) is var cost && cost < 0 ? RogueText.Get("Maxed") : cost > Mine.wallet ? RogueText.Get("Poor") : RogueText.Get("Buy", cost)));
            widget.focused = Tell;
            widget.press = () =>
            {
                if (!Mine.Buy(item)) { Play(Sound.Denied); return; }
                SaveSystem.SavePersonalProfile();
                Play(Sound.Prize);
                Tell();
            };
            widget.refresh = one =>
            {
                int level = Mine.Level(item), cost = Mine.Price(item);
                for (int p = 0; p < pips.Length; p++) pips[p].color = p < level ? StageUi.Focus : StageUi.Off;
                price.text = !Mine.Has(item) ? RogueText.Get("Locked") : cost < 0 ? RogueText.Get("Maxed") : cost.ToString();
                price.color = cost >= 0 && cost <= Mine.wallet && Mine.Has(item) ? StageUi.Focus : StageUi.Soft;
                one.back.color = cost >= 0 && cost <= Mine.wallet && Mine.Has(item) ? StageUi.Button : StageUi.Panel;
            };
            widget.refresh(widget);
        }
        page.FocusFirst();
    }

    const int FusionShelf = 2;
    static readonly string[] shelves = { "Relics", "Curses", "Fusions", "Records" };

    void OpenCollection(int shelf)
    {
        var page = OpenScreen("Collection");
        // The table of the fusions needs every row it can get.
        var card = new Card(ui, page.root, shelf == FusionShelf ? new Rect(12f, 170f, 232f, 35f) : new Rect(12f, 164f, 232f, 38f));
        StageWidget tab = null;
        for (int i = 0; i < shelves.Length; i++)
        {
            int target = i;
            var widget = page.Add(new Rect(12f + i * 58.5f, 30f, 56f, 15f), RogueText.Get(shelves[i]), null, () => { if (target == shelf) return; Close(); OpenCollection(target); },
                i == shelf ? StageUi.Selected : StageUi.Button, size: 6f);
            widget.focused = () => card.Say(RogueText.Get(shelves[target]), Found(target));
            if (i == shelf) tab = widget;
        }
        switch (shelf)
        {
            case 0: Shelf(page, card, RogueProfile.ByRarity(RogueContent.Relics), "relic"); break;
            case 1: Shelf(page, card, RogueContent.Curses, "curse"); break;
            case FusionShelf: Fusions(page, card); break;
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

    string Found(int shelf)
    {
        int Open(RogueItem[] items) => Array.FindAll(items, Mine.Has).Length;
        return shelf switch
        {
            0 => $"{Open(RogueContent.Relics)}/{RogueContent.Relics.Length}\n" + RogueText.Get("AboutRelics"),
            1 => $"{Open(RogueContent.Curses)}/{RogueContent.Curses.Length}\n" + RogueText.Get("AboutCurses"),
            2 => $"{Mine.found.FindAll(id => id.StartsWith("fusion/", StringComparison.Ordinal)).Count}/{RogueBombs.All.Length * (RogueBombs.All.Length - 1) / 2}\n" + RogueText.Get("AboutFusions"),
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
        const float Left = 12f, Top = 47f, Wide = 29f, High = 15.1f;
        var all = RogueBombs.All;
        var heads = new List<(StageWidget widget, int bomb, bool top)>();
        Rect Place(int column, int row) => new(Left + column * Wide, Top + row * High, Wide - 1.2f, High - 1.1f);
        bool Opened(RogueBombs.Kind kind) => Mine.Has(RogueContent.Bomb(kind));
        string Way(RogueBombs.Kind kind) => RogueText.Bomb(kind) + ": " + RogueText.Unlock(RogueContent.Bomb(kind)?.unlock, Mine.tally);
        // The bomb of the game in its own size, a little over the edge of the low place.
        void Fit(StageWidget widget, bool known)
        {
            StageUi.Place(widget.icon.rectTransform, new Rect((widget.area.width - 16f) * 0.5f, (widget.area.height - 16f) * 0.5f, 16f, 16f));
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
                // Closed for good: no bomb fuses with itself.
                ui.Box(page.root, place, StageUi.Dark);
                ui.Picture(page.root, new Rect(place.center.x - 6f, place.center.y - 6f, 12f, 12f), RogueArt.Get(RogueArt.Mark.Lock)).color = new Color(1f, 1f, 1f, 0.35f);
                continue;
            }
            bool found = Mine.found.Contains("fusion/" + RogueBombs.FusedRow(one, two));
            var widget = page.Add(place, null, RogueBombs.Frames(RogueBombs.Encode(one, two) + RogueBombs.FusedLook)?[1], () => { }, found ? StageUi.Good : StageUi.Panel);
            Fit(widget, found);
            widget.focused = () =>
            {
                Light(b, a);
                var closed = !Opened(one) ? one : !Opened(two) ? two : RogueBombs.Kind.None;
                card.Say(RogueText.Fused(one, two) + (found ? "" : "   " + RogueText.Get("Unknown")),
                    closed != RogueBombs.Kind.None ? Way(closed) : RogueText.BombDetail(one, 3, true) + " " + RogueText.BombDetail(two, 3, true));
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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHub()
    {
        OpenWorkshopNext = false;
        players = 1;
    }
}
