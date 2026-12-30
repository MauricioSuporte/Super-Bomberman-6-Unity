using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The home of the roguelike mode: who plays, the workshop, and everything there is to find.
public sealed class RogueHubController : RogueShelves
{
    public static bool OpenWorkshopNext { get; set; }

    const float FadeSeconds = 0.35f;
    const int MostPlayers = 4;
    static int players = 1;

    Image curtain;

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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHub()
    {
        OpenWorkshopNext = false;
        players = 1;
    }
}
