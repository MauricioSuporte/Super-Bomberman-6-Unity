using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// The title screen left alone shows the game: four COMs battle in one of the open arenas until someone presses Start.
// Only on this machine and never in a room. The save file never hears about it.
public sealed class TitleDemo : MonoBehaviour
{
    public const float WaitSeconds = 30f, ShowSeconds = 45f;
    const float FadeSeconds = 0.5f;

    public static bool Active { get; private set; }

    static float wait = WaitSeconds;
    static readonly PlayerAction[] actions = (PlayerAction[])Enum.GetValues(typeof(PlayerAction));
    static TitleDemo current;
    static float quietSince;
    static Vector2 pointer;
    static int lastStage;

    string scene;
    float shownSince;
    bool leaving;
    StageUi ui;
    TextMeshProUGUI label;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Active = false;
        current = null;
        quietSince = 0f;
        lastStage = 0;
        wait = WaitSeconds;
    }

    // Development probes wait less, and their window is not always the one in front.
    internal static void HurryUp(float seconds) => wait = seconds;

    public static void StartWaiting() => quietSince = Time.unscaledTime;

    // Asked in every frame of the menu. Any input, another window or a dialog starts the count again.
    public static bool Waited(bool mainMenu)
    {
        bool hurried = wait < WaitSeconds;
        if (!mainMenu || NetSync.IsOnline || DebugMenu.IsOpen || OnlineChatOverlay.BlocksLocalInput || Touched() ||
            !hurried && (Application.isBatchMode || !Application.isFocused)) StartWaiting();
        return Time.unscaledTime - quietSince >= wait;
    }

    static bool Touched()
    {
        bool touched = false;
        if (PlayerInputManager.Instance is { } input)
            foreach (var action in actions) touched |= input.AnyGet(action);
        if (Keyboard.current is { } keys) touched |= keys.anyKey.isPressed;
        if (Touchscreen.current is { } glass) touched |= glass.primaryTouch.press.isPressed;
        if (Mouse.current is { } mouse)
        {
            var place = mouse.position.ReadValue();
            touched |= (place - pointer).sqrMagnitude > 4f || mouse.leftButton.isPressed || mouse.rightButton.isPressed;
            pointer = place;
        }
        return touched;
    }

    // One of the arenas that this player already opened, and not the same one twice in a row.
    public static int PickStage(int seed, int last)
    {
        var open = new List<int>();
        for (int stage = 1; stage <= BattleArenaLayout.Last; stage++)
            if (stage != last && SaveSystem.IsBattleModeStageUnlocked(stage)) open.Add(stage);
        return open.Count == 0 ? 1 : open[(int)((uint)seed % open.Count)];
    }

    // A copy of the battle settings with four COMs, so Battle Mode remembers what the player chose there.
    public static void Arrange(int stage, int variant)
    {
        SaveSystem.EndOnlineBattleSettings();
        SaveSystem.BeginOnlineArenaRound();
        var settings = SaveSystem.BattleConfigurationData;
        settings.battleModeStageIndex = stage;
        settings.battleVariant = BattleArenaLayout.HasVariants(stage) ? variant : 0;
        settings.battleModeMatchMode = (int)BattleModeRules.MatchMode.SingleMatch;
        settings.battleModeShufflePlayers = 0;
        SaveSystem.SetBattleModeRoundTimerMode(BattleModeRules.RoundTimerMode.TwoMinutes);
        SaveSystem.SetBattleModeComputerLevel(BattleModeComputerLevel.Hard);
        var modes = new BattleModePlayerControlMode[GameSession.MaxPlayerId];
        for (int i = 0; i < modes.Length; i++) modes[i] = i < 4 ? BattleModePlayerControlMode.Com : BattleModePlayerControlMode.Off;
        SaveSystem.SetBattleModePlayerControlModes(modes);
    }

    public static void Begin()
    {
        if (Active || NetSync.IsOnline) return;
        lastStage = PickStage(UnityEngine.Random.Range(0, int.MaxValue), lastStage);
        Arrange(lastStage, UnityEngine.Random.Range(0, BattleArenaLayout.Count));
        PlayerPersistentStats.EnsureSessionBooted();
        if (GameSession.Instance != null)
        {
            GameSession.Instance.EndBattleMatch();
            GameSession.Instance.SetActivePlayerIds(new[] { 1, 2, 3, 4 });
        }
        Active = true;
        current = new GameObject("Title Demo").AddComponent<TitleDemo>();
        DontDestroyOnLoad(current.gameObject);
        current.scene = "BattleMode_" + lastStage;
        SceneManager.sceneLoaded += current.SceneLoaded;
        StagePreIntroPlayersWalk.SkipOnNextLoad();
        SceneManager.LoadScene(current.scene);
    }

    // The round is over. True when the arena should not go on by itself.
    public static bool Finish()
    {
        if (!Active) return false;
        if (current) current.Leave();
        return true;
    }

    void SceneLoaded(Scene loaded, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        // Anything else that takes the screen, such as an invitation to a room, ends the demonstration.
        if (loaded.name != scene) { Close(); return; }
        shownSince = Time.unscaledTime;
        ui = new StageUi(transform);
        label = ui.Label(ui.root, new Rect(0f, 210f, StageUi.Width, 12f), GameTextDatabase.Title.PushStart, 8f, TextAlignmentOptions.Center, title: true);
    }

    void Update()
    {
        if (leaving || !label) return;
        ui.Fit();
        label.enabled = Time.unscaledTime % 1f < 0.65f;
        if (Time.unscaledTime - shownSince > ShowSeconds || Pressed()) Leave();
    }

    static bool Pressed() => PlayerInputManager.Instance is { } input && input.AnyGetDown(PlayerAction.Start) ||
        Keyboard.current is { } keys && (keys.escapeKey.wasPressedThisFrame || keys.enterKey.wasPressedThisFrame) ||
        Mouse.current is { } mouse && mouse.leftButton.wasPressedThisFrame ||
        Touchscreen.current is { } glass && glass.primaryTouch.press.wasPressedThisFrame;

    void Leave()
    {
        if (leaving) return;
        leaving = true;
        StartCoroutine(BackToTitle());
    }

    IEnumerator BackToTitle()
    {
        if (StageIntroTransition.Instance != null) StageIntroTransition.Instance.StartFadeOut(FadeSeconds);
        yield return new WaitForSecondsRealtime(FadeSeconds);
        if (GameMusicController.Instance != null) GameMusicController.Instance.StopMusic();
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        TitleScreenBootstrap.SkipNextIntroSequence();
        SceneManager.LoadScene("TitleScreen");
    }

    void Close()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        Active = false;
        current = null;
        if (!NetSync.IsOnline)
        {
            PlayerPersistentStats.RollbackStage();
            if (GameSession.Instance != null) GameSession.Instance.EndBattleMatch();
            SaveSystem.EndOnlineBattleSettings();
            PlayerPersistentStats.ResetSessionForReturnToTitle();
        }
        Destroy(gameObject);
    }
}
