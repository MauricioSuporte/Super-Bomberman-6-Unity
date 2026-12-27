using Assets.Scripts.Netcode;
using Mirror;
using TMPro;
using UnityEngine;

// The round, the record to beat and how it ended. Every peer draws its own.
public sealed class EndlessHud : RoguePages
{
    static EndlessHud current;
    const float BannerSeconds = 1.1f, ResultDelay = 1.4f;

    RectTransform strip, banner;
    TextMeshProUGUI round, record, clock, title, detail;
    int shownRevision = -1, shownRound = -1, best;
    float bannerUntil, endedAt = -1f;
    bool resultShown, passed;

    public static void Create()
    {
        if (Application.isBatchMode && NetSync.IsServer) return; // Nobody looks at a dedicated server.
        if (current) return;
        current = new GameObject("Endless HUD").AddComponent<EndlessHud>();
    }

    void Start()
    {
        ui = new StageUi(transform);
        best = EndlessRun.Own.Best(EndlessRun.Together);
        // The lower border of the arena. The usual HUD owns the upper one.
        strip = ui.Group("Strip", ui.root, new Rect(0f, 210f, StageUi.Width, 14f));
        ui.Box(strip, new Rect(0f, 0f, StageUi.Width, 14f), StageUi.Glass, true);
        round = ui.Label(strip, new Rect(5f, 1f, 90f, 12f), "", 7f, TextAlignmentOptions.Left, StageUi.Focus);
        clock = ui.Label(strip, new Rect(98f, 1f, 60f, 12f), "", 7f, TextAlignmentOptions.Center);
        record = ui.Label(strip, new Rect(161f, 1f, 90f, 12f), "", 7f, TextAlignmentOptions.Right, StageUi.Soft);
        banner = ui.Group("Banner", ui.root, new Rect(53f, 38f, 150f, 26f));
        ui.Window(banner, new Rect(0f, 0f, 150f, 26f), StageUi.Glass);
        title = ui.Label(banner, new Rect(4f, 6f, 142f, 14f), "", 9f, TextAlignmentOptions.Center, StageUi.Focus);
        detail = ui.Label(banner, new Rect(4f, 15f, 142f, 9f), "", 6.5f, TextAlignmentOptions.Center);
        banner.gameObject.SetActive(false);
    }

    void OnDestroy() { if (current == this) current = null; }

    void Update()
    {
        if (!EndlessRun.Active) { Destroy(gameObject); return; }
        var state = EndlessRun.State;
        if (shownRevision != state.revision) Refresh(state);
        // The peers only hear about the time when something else changes, so they count it as well.
        if (NetSync.IsOnline && !NetSync.IsServer && state.Phase == EndlessPhase.Fight) state.seconds += Time.deltaTime;
        string time = AdventureSession.FormatTime(state.seconds);
        if (clock.text != time) clock.text = time;
        if (banner.gameObject.activeSelf && Time.unscaledTime >= bannerUntil) banner.gameObject.SetActive(false);
        if (state.Phase == EndlessPhase.Lost) End(state);
        Run();
    }

    void Refresh(EndlessState state)
    {
        shownRevision = state.revision;
        round.text = EndlessText.Get("Round", state.round + 1);
        if (state.Phase == EndlessPhase.Fight && shownRound != state.round)
        {
            shownRound = state.round;
            Show(EndlessText.Get("Round", state.round + 1), state.boss.Length > 0 ? EndlessText.Get("Boss", state.boss) : "");
            Play(EndlessRun.IsBoss ? Sound.Danger : Sound.Enter);
        }
        else if (state.Phase == EndlessPhase.Clear)
        {
            // Passing the old record is worth saying once, at the moment it happens.
            bool now = best > 0 && !passed && state.round + 1 > best;
            passed |= now;
            Show(EndlessText.Get("Clear"), EndlessText.Get(now ? "Passed" : "Exit"));
            Play(now ? Sound.Prize : Sound.Clear);
        }
        int cleared = state.round + (state.Phase == EndlessPhase.Clear ? 1 : 0);
        record.text = EndlessText.Get("Record", Mathf.Max(best, cleared));
        record.color = cleared > best ? StageUi.Focus : StageUi.Soft;
    }

    void Show(string words, string below)
    {
        title.text = words;
        detail.text = below;
        StageUi.Place(title.rectTransform, new Rect(4f, below.Length > 0 ? 2f : 6f, 142f, 14f));
        bannerUntil = Time.unscaledTime + BannerSeconds * (EndlessRun.State.Phase == EndlessPhase.Clear ? 2f : 1f);
        banner.gameObject.SetActive(true);
    }

    // ----- The end -----

    void End(EndlessState state)
    {
        if (resultShown) return;
        if (endedAt < 0f) endedAt = Time.unscaledTime;
        if (Time.unscaledTime < endedAt + ResultDelay) return;
        resultShown = true;
        EndlessRun.Count();
        Play(EndlessRun.NewRecord ? Sound.Won : Sound.Lost);
        strip.gameObject.SetActive(false);
        banner.gameObject.SetActive(false);
        NormalGameOverOverlay.HideNormalGameHudInCurrentScene();
        Swallow();
        var page = Open("Result", true);
        page.back = null;
        ui.Window(page.root, new Rect(28f, 34f, 200f, 156f), StageUi.Dark);
        ui.Label(page.root, new Rect(32f, 40f, 192f, 16f), EndlessText.Get("Over"), 11f, TextAlignmentOptions.Center);
        ui.Label(page.root, new Rect(32f, 60f, 192f, 11f), EndlessText.Get("Reached"), 7f, TextAlignmentOptions.Center, StageUi.Soft);
        ui.Label(page.root, new Rect(32f, 71f, 192f, 26f), state.round.ToString(), 20f, TextAlignmentOptions.Center, StageUi.Focus);
        var book = EndlessRun.Own;
        ui.Label(page.root, new Rect(32f, 99f, 192f, 11f), EndlessRun.NewRecord ? EndlessText.Get("Passed") : EndlessText.Get("Record", book.Best(EndlessRun.Together)), 7f,
            TextAlignmentOptions.Center, EndlessRun.NewRecord ? StageUi.Focus : StageUi.Soft);
        ui.Label(page.root, new Rect(44f, 117f, 110f, 11f), EndlessText.Get("Kills"));
        ui.Label(page.root, new Rect(156f, 117f, 56f, 11f), state.kills.ToString(), 7f, TextAlignmentOptions.Right, StageUi.Focus);
        ui.Label(page.root, new Rect(44f, 130f, 110f, 11f), EndlessText.Get("Time"));
        ui.Label(page.root, new Rect(156f, 130f, 56f, 11f), AdventureSession.FormatTime(state.seconds), 7f, TextAlignmentOptions.Right, StageUi.Focus);
        if (NetSync.IsOnline && !BombermanNetworkManager.IsRoomAdmin)
        {
            ui.Label(page.root, new Rect(32f, 158f, 192f, 20f), EndlessText.Get("Waiting"), 7f, TextAlignmentOptions.Center, StageUi.Soft);
            return;
        }
        var again = page.Add(new Rect(36f, 156f, 92f, 24f), EndlessText.Get("Again"), null, () => Choose(true), StageUi.Good, size: 8f);
        page.Add(new Rect(132f, 156f, 88f, 24f), EndlessText.Get("Leave"), null, () => Choose(false), size: 8f);
        page.SetFocus(again);
    }

    void Choose(bool again)
    {
        if (Busy) return;
        Busy = true;
        if (NetSync.IsOnline && !NetSync.IsServer) { NetworkClient.Send(new RogueChoice { again = again }); return; }
        if (again) EndlessRun.Again();
        else EndlessRun.Leave();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCurrent() => current = null;
}
