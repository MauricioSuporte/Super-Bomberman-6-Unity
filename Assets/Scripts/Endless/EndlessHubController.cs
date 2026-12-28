using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.MenuBackgrounds;
using Assets.Scripts.Netcode;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The home of the endless mode: the records to beat and how many go.
public sealed class EndlessHubController : RoguePages
{
    const float FadeSeconds = 0.35f;
    const int MostPlayers = 4;
    static int players = 1;

    Image curtain;

    void Start()
    {
        Time.timeScale = 1f;
        PlayerPersistentStats.EnsureSessionBooted();
        if (GameSession.Instance == null) new GameObject("GameSession").AddComponent<GameSession>();
        ui = new StageUi(transform);
        MobileControlsRoot.EnsureEvents();
        BuildCurtain();
        if (EndlessRun.HubSong is { } song && song && GameMusicController.Instance)
        {
            if (song.intro) GameMusicController.Instance.PlayMusicIntroThenLoop(song.intro, song.volume, song.loop, song.volume, 1f, false);
            else GameMusicController.Instance.PlayMusic(song.loop, song.volume, true, 1f, false);
        }
        if (NetSync.IsOnline) { StartCoroutine(ChooseAndGo()); return; }
        OpenHome();
        StartCoroutine(Fade(0f));
    }

    void Update()
    {
        Run();
        FollowQuestion();
    }

    // ----- The game that was left -----

    static string Where(int round, float seconds) => $"{EndlessText.Get("Round", round + 1)} - {AdventureSession.FormatTime(seconds)}";

    IEnumerator GoOn(RogueSnapshot kept)
    {
        Busy = true;
        yield return Fade(1f);
        if (EndlessRun.Resume(kept, new List<int>(kept.endless.players))) { EndlessRun.Load(); yield break; }
        // Something in it no longer exists.
        RogueSave.Abandon(true);
        SceneManager.LoadScene(EndlessRun.HubScene);
    }

    void AskNew()
    {
        var page = Open("NewGame", true);
        ui.Window(page.root, new Rect(24f, 66f, 208f, 92f), StageUi.Dark);
        ui.Label(page.root, new Rect(30f, 72f, 196f, 14f), EndlessText.Get("NewGame"), 10f, TextAlignmentOptions.Center, StageUi.Focus);
        ui.Label(page.root, new Rect(32f, 88f, 192f, 34f), EndlessText.Get("LoseKept"), 7f, TextAlignmentOptions.Top, StageUi.Text, true);
        page.Add(new Rect(32f, 128f, 92f, 24f), EndlessText.Get("NewGame"), null, () => { Close(); StartCoroutine(ChooseAndGo()); }, StageUi.Bad, size: 7f);
        page.SetFocus(page.Add(new Rect(132f, 128f, 92f, 24f), EndlessText.Get("Back"), null, Close, size: 8f));
    }

    // In a room everybody sees the question, and its owner answers.
    StagePage question;

    void FollowQuestion()
    {
        if (!NetSync.IsOnline || NetSync.IsServer && Application.isBatchMode) return;
        var asked = BombermanNetworkManager.RogueAsked;
        if (asked.open == (question != null)) return;
        if (!asked.open)
        {
            while (pages.Contains(question)) Close();
            question = null;
            Busy = true;
            return;
        }
        Busy = false;
        question = OpenPicture("Question");
        question.back = null;
        ui.Window(question.root, new Rect(20f, 66f, 216f, 44f), StageUi.Glass);
        ui.Label(question.root, new Rect(24f, 72f, 208f, 14f), EndlessText.Get("KeptRun"), 10f, TextAlignmentOptions.Center, StageUi.Focus);
        ui.Label(question.root, new Rect(24f, 91f, 208f, 12f), Where(asked.room, asked.seconds), 8f, TextAlignmentOptions.Center);
        if (!BombermanNetworkManager.IsRoomAdmin)
        {
            ui.Label(question.root, new Rect(20f, 134f, 216f, 14f), EndlessText.Get("Waiting"), 7f, TextAlignmentOptions.Center, StageUi.Soft);
            return;
        }
        bool sent = false;
        void Answer(bool goOn)
        {
            if (sent) return;
            sent = true;
            if (!goOn) RogueSave.CountLate(RogueSave.Read(RogueSave.Load(true, true), true));
            Mirror.NetworkClient.Send(new RogueRunAnswer { goOn = goOn });
        }
        var yes = question.Add(new Rect(20f, 128f, 104f, 26f), EndlessText.Get("Continue"), null, () => Answer(true), StageUi.Good, size: 8f);
        question.Add(new Rect(132f, 128f, 104f, 26f), EndlessText.Get("NewGame"), null, () => Answer(false), size: 7f);
        question.SetFocus(yes);
    }

    // The selection of characters is the same as in the other modes. The first round starts right after it.
    IEnumerator ChooseAndGo()
    {
        Busy = true;
        if (!NetSync.IsOnline)
        {
            yield return Fade(1f);
            var chosen = new List<int>();
            for (int id = 1; id <= players; id++) chosen.Add(id);
            GameSession.Instance.SetActivePlayerIds(chosen);
            BomberSkinSelectMenu.PendingModeScene = EndlessRun.HubScene;
        }
        curtain.gameObject.SetActive(false);
        ui.Fit();
        if (NetSync.IsServer)
        {
            var team = new List<int>();
            GameSession.Instance.GetActivePlayerIds(team);
            RogueSnapshot kept = null;
            yield return BombermanNetworkManager.ServerOfferRogueRun(team, run => kept = run, true);
            if (SceneManager.GetActiveScene() != gameObject.scene || TitleScreenSkip.SkipNextIntro) yield break;
            if (kept != null)
            {
                BombermanNetworkManager.ServerUseFaces(kept);
                if (EndlessRun.Resume(kept, team))
                {
                    BomberSkinSelectMenu.PendingModeScene = null;
                    EndlessRun.Load();
                    yield break;
                }
            }
        }
        yield return BomberSkinSelectMenu.OpenModeSelection(EndlessRun.HubScene, ui.root, null, new MenuBackgroundFrames().CharacterSelect(MenuBackgroundStyle.Endless), () => { }, () => { });
        curtain.color = Color.black;
        curtain.gameObject.SetActive(true);
        if (NetSync.IsOnline && !NetSync.IsServer || SceneManager.GetActiveScene() != gameObject.scene || TitleScreenSkip.SkipNextIntro) yield break;
        var ids = new List<int>();
        GameSession.Instance.GetActivePlayerIds(ids);
        if (!NetSync.IsOnline) RogueSave.Abandon(true);
        EndlessRun.Begin(ids);
        EndlessRun.Load();
    }

    StagePage OpenPicture(string name)
    {
        var page = Open(name);
        var style = MenuBackgroundStyle.Endless;
        var frames = MenuBackgroundGenerator.GetFrames(style, MenuBackgroundGenerator.RenderableTitle(EndlessText.Get("Title"), EndlessText.Get("Title", GameLanguage.English)));
        var picture = ui.Picture(page.root, page.window, frames[0]);
        page.animate = time =>
        {
            var next = MenuBackgroundGenerator.FrameAt(frames, style, time);
            if (picture.sprite != next) picture.sprite = next;
        };
        return page;
    }

    void OpenHome()
    {
        var page = OpenPicture("Home");
        page.back = () => { Busy = true; StartCoroutine(Exit()); };

        // A game that was left comes first.
        var kept = RogueSave.Kept(true);
        ui.Label(page.root, new Rect(16f, 40f, 224f, 12f), kept == null ? EndlessText.Get("About") : EndlessText.Get("KeptRun") + ": " + Where(kept.endless.round, kept.endless.seconds) +
            (kept.endless.players.Count > 1 ? $" - {kept.endless.players.Count}P" : ""), 7f, TextAlignmentOptions.Center, kept == null ? StageUi.Text : StageUi.Focus);
        var book = EndlessRun.Own;
        Record(page, 16f, "Solo", book.solo, book.soloTime);
        Record(page, 130f, "Team", book.team, book.teamTime);
        ui.Label(page.root, new Rect(24f, 120f, 150f, 11f), EndlessText.Get("Runs"), 7f, color: StageUi.Soft);
        ui.Label(page.root, new Rect(172f, 120f, 60f, 11f), book.runs.ToString(), 7f, TextAlignmentOptions.Right);
        ui.Label(page.root, new Rect(24f, 132f, 150f, 11f), EndlessText.Get("Kills"), 7f, color: StageUi.Soft);
        ui.Label(page.root, new Rect(172f, 132f, 60f, 11f), book.kills.ToString(), 7f, TextAlignmentOptions.Right);

        var go = kept == null ? page.Add(new Rect(16f, 152f, 110f, 30f), EndlessText.Get("Play"), null, () => StartCoroutine(ChooseAndGo()), StageUi.Good, size: 10f)
            : page.Add(new Rect(16f, 147f, 110f, 19f), EndlessText.Get("Continue"), null, () => StartCoroutine(GoOn(kept)), StageUi.Good, size: 8f);
        if (kept != null) page.Add(new Rect(130f, 147f, 110f, 19f), EndlessText.Get("NewGame"), null, AskNew, size: 7f);
        page.Add(kept == null ? new Rect(130f, 152f, 110f, 30f) : new Rect(16f, 169f, 224f, 17f), EndlessText.Get("Players", players), null, () => players = players % MostPlayers + 1,
            refresh: widget => widget.label.text = EndlessText.Get("Players", players), size: 8f);
        page.SetFocus(go);
    }

    void Record(StagePage page, float x, string key, int rounds, float time)
    {
        ui.Window(page.root, new Rect(x, 58f, 110f, 54f), StageUi.Glass);
        ui.Label(page.root, new Rect(x + 4f, 61f, 102f, 11f), EndlessText.Get(key), 6.5f, TextAlignmentOptions.Center, StageUi.Soft);
        ui.Label(page.root, new Rect(x + 4f, 74f, 102f, 18f), rounds > 0 ? EndlessText.Get("Rounds", rounds) : "-", 11f, TextAlignmentOptions.Center, StageUi.Focus);
        ui.Label(page.root, new Rect(x + 4f, 95f, 102f, 11f), rounds > 0 ? AdventureSession.FormatTime(time) : "", 7f, TextAlignmentOptions.Center);
    }

    IEnumerator Exit()
    {
        yield return Fade(1f);
        TitleScreenSkip.SkipNextIntro = true;
        SceneManager.LoadScene("TitleScreen");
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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHub() => players = 1;
}
