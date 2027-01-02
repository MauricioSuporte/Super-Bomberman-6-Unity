using System.Collections;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public partial class GamePauseController : MonoBehaviour
{
    public static bool IsPaused { get; private set; }

    enum PauseExitTarget
    {
        None = 0,
        BossRush = 1,
        WorldMap = 2,
        TitleScreen = 3,
        RestartBattleRound = 4,
        BattleStageSelect = 5
    }

    [Header("Pause Availability")]
    private readonly string[] blockedSceneNames = { "TitleScreen", "WorldMap", "Stage_World3Hall", "SkinSelect", "ControlsMenu", "BossRush", "SaveFileMenu", "BattleModeMenu", "Achievements", "StageEditor", RogueRun.HubScene, EndlessRun.HubScene };

    [Header("SFX (Pause toggle)")]
    public AudioClip pauseSfx;
    public AudioSource sfxSource;

    [Header("Pause Menu SFX")]
    public AudioClip moveOptionSfx;
    [Range(0f, 1f)] public float moveOptionVolume = 1f;

    public AudioClip selectOptionSfx;
    [Range(0f, 1f)] public float selectOptionVolume = 1f;

    [Header("Pause Confirm Back SFX")]
    [SerializeField] AudioClip backConfirmSfx;
    [SerializeField, Range(0f, 1f)] float backConfirmVolume = 1f;

    [Header("Return / Exit")]
    [SerializeField] float returnToSceneDelayRealtime = 1f;
    [SerializeField] string worldMapSceneName = "WorldMap";
    [SerializeField] string titleSceneName = "TitleScreen";
    [SerializeField] string bossRushSceneName = "BossRush";
    [SerializeField] string battleModeMenuSceneName = "BattleModeMenu";
    [SerializeField] string battleModeStageScenePrefix = "BattleMode_";

    int menuIndex;
    bool confirmReturn;
    int confirmIndex;
    PauseExitTarget confirmTarget = PauseExitTarget.None;

    bool exitingToScene;
    Coroutine exitRoutine;

    int lastScreenW;
    int lastScreenH;

    public static GamePauseController Instance { get; private set; }

    bool IsBattleModeStageActive
    {
        get
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid())
                return false;

            string sceneName = scene.name;
            if (string.IsNullOrEmpty(sceneName))
                return false;

            return sceneName.StartsWith(
                battleModeStageScenePrefix,
                System.StringComparison.OrdinalIgnoreCase);
        }
    }

    string CurrentSceneName
    {
        get
        {
            Scene scene = SceneManager.GetActiveScene();
            return scene.IsValid() ? scene.name : string.Empty;
        }
    }

    bool IsBossRushGameplayActive => BossRushSession.IsActive;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        lastScreenW = Screen.width;
        lastScreenH = Screen.height;

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        exitingToScene = false;
        confirmReturn = false;
        confirmTarget = PauseExitTarget.None;
        menuIndex = 0;
        confirmIndex = 0;

        ClearPauseFlag();
        Time.timeScale = 1f;

        if (StageIntroTransition.Instance != null && StageIntroTransition.Instance.stageLabel != null)
        {
            StageIntroTransition.Instance.stageLabel.HidePauseWindow();
            StageIntroTransition.Instance.stageLabel.gameObject.SetActive(false);
        }

        lastScreenW = Screen.width;
        lastScreenH = Screen.height;
    }

    void Update()
    {
        if (NetSync.IsOnline && !NetSync.IsServer)
        {
            BombermanNetworkManager.TickParticipantPauseInput();
            return;
        }

        if (exitingToScene || DebugMenu.IsOpen || TitleDemo.Active)
            return;

        var input = PlayerInputManager.Instance;
        if (input == null)
            return;

        if (!IsPauseAllowedInCurrentScene())
        {
            if (IsPaused)
                ForceUnpause(resumeMusic: true);

            return;
        }

        // Testing a stage: the key that started the round also ends it.
        if (CustomArena.Testing && Keyboard.current != null && Keyboard.current.f5Key.wasPressedThisFrame)
        {
            ReturnToEditor();
            return;
        }

        if (!IsPaused)
        {
            if (IsStartPressed())
            {
                TogglePause();
                return;
            }

            return;
        }

        if (RogueHud.Reading)
            return;

        if (IsPauseBlockedByGameplayState())
            return;

        if (Screen.width != lastScreenW || Screen.height != lastScreenH)
        {
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            RefreshPauseUI();
        }

        TickPauseMenu();
    }

    StageAssets.World3HallStageSevenSequence hallDuel;

    bool IsPauseAllowedInCurrentScene()
    {
        if (CurrentSceneName == Assets.Scripts.Netcode.NetworkLobby.SceneName)
            return false;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return false;

        string sceneName = scene.name;
        if (string.IsNullOrEmpty(sceneName))
            return false;

        if (sceneName == StageAssets.World3HallPortalSelectionController.SceneName)
        {
            if (!hallDuel || !hallDuel.gameObject.activeInHierarchy || hallDuel.gameObject.scene != scene)
                hallDuel = FindAnyObjectByType<StageAssets.World3HallStageSevenSequence>();
            return hallDuel && hallDuel.DuelActive;
        }

        if (blockedSceneNames != null)
        {
            for (int i = 0; i < blockedSceneNames.Length; i++)
            {
                string blocked = blockedSceneNames[i];
                if (!string.IsNullOrEmpty(blocked) &&
                    string.Equals(sceneName, blocked, System.StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        return true;
    }

    bool IsPauseBlockedByGameplayState()
    {
        if (NormalGameOverOverlay.IsTransitionActive)
            return true;

        bool isBattleMode = SceneManager.GetActiveScene().name.StartsWith(
            battleModeStageScenePrefix,
            System.StringComparison.OrdinalIgnoreCase);

        if (isBattleMode &&
            GameManager.Instance != null &&
            GameManager.Instance.IsBattleRoundResolutionTriggered)
        {
            return true;
        }

        if (StageIntroTransition.Instance != null)
        {
            if (StageIntroTransition.Instance.IntroRunning ||
                StageIntroTransition.Instance.EndingRunning)
                return true;
        }

        if (isBattleMode)
            return false;

        var players = FrameObjectCache<MovementController>.Active();

        for (int i = 0; i < players.Length; i++)
        {
            var p = players[i];
            if (p == null)
                continue;

            bool isPlayer = p.CompareTag("Player") || p.GetComponent<PlayerIdentity>() != null;
            if (!isPlayer)
                continue;

            if (p.isDead || p.IsHoleDeathInProgress || p.IsEndingStage)
                return true;
        }

        return false;
    }

    void TogglePause()
    {
        if (NetSync.IsOnline && !NetSync.IsServer)
            return;

        if (exitingToScene)
            return;

        if (!IsPauseAllowedInCurrentScene())
            return;

        if (IsPauseBlockedByGameplayState())
            return;

        IsPaused = !IsPaused;

        if (IsPaused)
            PauseGame();
        else
            ResumeGame();

        PlayPauseSfx();
    }

    void PauseGame()
    {
        Time.timeScale = 0f;

        menuIndex = 0;
        confirmReturn = false;
        confirmIndex = 0;
        confirmTarget = PauseExitTarget.None;

        lastScreenW = Screen.width;
        lastScreenH = Screen.height;

        RefreshPauseUI();
    }

    void ResumeGame()
    {
        Time.timeScale = 1f;

        if (StageIntroTransition.Instance != null && StageIntroTransition.Instance.stageLabel != null)
        {
            StageIntroTransition.Instance.stageLabel.HidePauseWindow();
            StageIntroTransition.Instance.stageLabel.gameObject.SetActive(false);
        }

        confirmReturn = false;
        confirmTarget = PauseExitTarget.None;
    }

    // Also works during the countdown. A round that is over goes back by itself.
    internal void ReturnToEditor()
    {
        if (!CustomArena.Testing || GameManager.Instance && GameManager.Instance.IsBattleRoundResolutionTriggered) return;
        BeginExitToScene(StageTestPlay.EditorScene, false, false, false, endBattleMatch: true);
    }

    static int MusicRow => EndlessRun.Active ? 1 : 0;

    void TickPauseMenu()
    {
        if (NetSync.IsOnline && !NetSync.IsServer)
            return;

        if (exitingToScene)
            return;

        bool testing = CustomArena.Testing;
        bool confirmPressed = IsStartPressed() || testing && TryGetAnyPlayerDown(PlayerAction.ActionA, out _);
        bool isBattleModeStage = IsBattleModeStageActive;
        // The endless mode offers another song before the ways out.
        int extra = MusicRow;
        int menuOptionCount = isBattleModeStage ? 4 : 3 + extra;

        if (!confirmReturn)
        {
            if (TryGetAnyPlayerDown(PlayerAction.MoveUp, out _))
            {
                menuIndex = Wrap(menuIndex - 1, menuOptionCount);
                PlayMoveSfx();
                RefreshPauseUI();
                return;
            }

            if (TryGetAnyPlayerDown(PlayerAction.MoveDown, out _))
            {
                menuIndex = Wrap(menuIndex + 1, menuOptionCount);
                PlayMoveSfx();
                RefreshPauseUI();
                return;
            }

            if (extra > 0 && menuIndex == 1)
            {
                int step = confirmPressed || TryGetAnyPlayerDown(PlayerAction.MoveRight, out _) ? 1 : TryGetAnyPlayerDown(PlayerAction.MoveLeft, out _) ? -1 : 0;
                if (step == 0) return;
                EndlessRun.ChangeSong(step);
                PlayMoveSfx();
                RefreshPauseUI();
                return;
            }

            if (confirmPressed)
            {
                if (menuIndex == 0)
                {
                    TogglePause();
                    return;
                }

                if (menuIndex == 1 && testing)
                {
                    // Nothing is lost here, so there is nothing to confirm.
                    ReturnToEditor();
                    return;
                }

                confirmReturn = true;
                confirmIndex = 0;

                if (isBattleModeStage)
                {
                    // A test shows the way back to the editor before the restart.
                    if (menuIndex == (testing ? 2 : 1))
                        confirmTarget = PauseExitTarget.RestartBattleRound;
                    else if (menuIndex == 2)
                        confirmTarget = PauseExitTarget.BattleStageSelect;
                    else
                        confirmTarget = PauseExitTarget.TitleScreen;
                }
                else
                {
                    if (menuIndex == 1 + extra)
                        confirmTarget = IsBossRushGameplayActive ? PauseExitTarget.BossRush : PauseExitTarget.WorldMap;
                    else
                        confirmTarget = PauseExitTarget.TitleScreen;
                }

                PlaySelectSfx();
                RefreshPauseUI();
                return;
            }

            return;
        }

        if (TryGetAnyPlayerDown(PlayerAction.MoveUp, out _))
        {
            confirmIndex = Wrap(confirmIndex - 1, 2);
            PlayMoveSfx();
            RefreshPauseUI();
            return;
        }

        if (TryGetAnyPlayerDown(PlayerAction.MoveDown, out _))
        {
            confirmIndex = Wrap(confirmIndex + 1, 2);
            PlayMoveSfx();
            RefreshPauseUI();
            return;
        }

        if (confirmPressed)
        {
            if (confirmIndex == 0)
            {
                confirmReturn = false;

                if (confirmTarget == PauseExitTarget.RestartBattleRound)
                    menuIndex = testing ? 2 : 1;
                else if (confirmTarget == PauseExitTarget.BattleStageSelect)
                    menuIndex = 2;
                else if (confirmTarget == PauseExitTarget.BossRush ||
                         confirmTarget == PauseExitTarget.WorldMap)
                    menuIndex = 1 + extra;
                else
                    menuIndex = isBattleModeStage ? 3 : 2 + extra;

                PlayBackConfirmSfx();
                RefreshPauseUI();
                return;
            }

            if (confirmTarget == PauseExitTarget.RestartBattleRound)
            {
                BeginExitToScene(
                    CurrentSceneName,
                    resetSessionForTitle: false,
                    cancelBossRushRun: false,
                    resetPlayersToBaseState: false,
                    endBattleMatch: false);
                return;
            }

            if (confirmTarget == PauseExitTarget.BattleStageSelect)
            {
                BattleModeMenu.OpenDirectlyAtStageSelect = true;

                BeginExitToScene(
                    battleModeMenuSceneName,
                    resetSessionForTitle: false,
                    cancelBossRushRun: false,
                    resetPlayersToBaseState: false,
                    endBattleMatch: true);
                return;
            }

            if (confirmTarget == PauseExitTarget.BossRush)
            {
                BeginExitToScene(
                    bossRushSceneName,
                    resetSessionForTitle: false,
                    cancelBossRushRun: true,
                    resetPlayersToBaseState: true,
                    endBattleMatch: false);
                return;
            }

            if (confirmTarget == PauseExitTarget.WorldMap && AdventureSession.Active)
            {
                exitingToScene = true;
                PlaySelectSfx();
                if (GameMusicController.Instance != null) GameMusicController.Instance.StopMusic();
                ForceUnpause(resumeMusic: false);
                AdventureSession.Leave();
                return;
            }

            if (confirmTarget == PauseExitTarget.WorldMap)
            {
                BeginExitToScene(
                    worldMapSceneName,
                    resetSessionForTitle: false,
                    cancelBossRushRun: false,
                    resetPlayersToBaseState: true,
                    endBattleMatch: false);
                return;
            }

            BeginExitToScene(
                titleSceneName,
                resetSessionForTitle: true,
                cancelBossRushRun: true,
                resetPlayersToBaseState: false,
                endBattleMatch: isBattleModeStage);
        }
    }

    void BeginExitToScene(
        string sceneName,
        bool resetSessionForTitle,
        bool cancelBossRushRun,
        bool resetPlayersToBaseState,
        bool endBattleMatch)
    {
        if (exitingToScene)
            return;

        exitingToScene = true;

        IsPaused = true;
        Time.timeScale = 0f;

        PlaySelectSfx();

        if (exitRoutine != null)
            StopCoroutine(exitRoutine);

        exitRoutine = StartCoroutine(ExitToSceneRoutine(
            sceneName,
            resetSessionForTitle,
            cancelBossRushRun,
            resetPlayersToBaseState,
            endBattleMatch));
    }

    IEnumerator ExitToSceneRoutine(
        string sceneName,
        bool resetSessionForTitle,
        bool cancelBossRushRun,
        bool resetPlayersToBaseState,
        bool endBattleMatch)
    {
        float wait = Mathf.Max(0f, returnToSceneDelayRealtime);
        if (wait > 0f)
            yield return new WaitForSecondsRealtime(wait);

        if (GameMusicController.Instance != null)
            GameMusicController.Instance.StopMusic();

        bool exitingBattleModeStage = IsBattleModeStageActive;
        bool preserveNormalGameItems = sceneName == worldMapSceneName &&
            !exitingBattleModeStage && !IsBossRushGameplayActive;

        ForceUnpause(resumeMusic: false);

        exitingToScene = false;
        confirmReturn = false;
        confirmTarget = PauseExitTarget.None;

        if (cancelBossRushRun && BossRushSession.IsActive)
            BossRushSession.CancelRun();

        if (exitingBattleModeStage)
            ResetBattleRoundStateForExit();

        if (endBattleMatch && GameSession.Instance != null)
            GameSession.Instance.EndBattleMatch();

        if ((resetSessionForTitle || (resetPlayersToBaseState && sceneName != worldMapSceneName)) && GameSession.Instance != null)
            GameSession.Instance.ResetNormalGameLivesSession();

        if (resetSessionForTitle)
        {
            PlayerPersistentStats.ResetSessionForReturnToTitle();
        }
        else if (preserveNormalGameItems)
        {
            foreach (var movement in FrameObjectCache<MovementController>.Active())
            {
                if (movement.CompareTag("Player") && movement.gameObject.activeInHierarchy && !movement.isDead)
                    PlayerPersistentStats.StageCaptureFromRuntime(movement, movement.GetComponent<BombController>());
            }

            PlayerPersistentStats.CommitStage();
        }
        else if (resetPlayersToBaseState)
        {
            PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
        }

        if (!string.IsNullOrEmpty(sceneName) && sceneName == titleSceneName)
            TitleScreenBootstrap.SkipNextIntroSequence();

        if (sceneName == StageTestPlay.EditorScene || sceneName == titleSceneName)
        {
            AdventureSession.End();
            StageTestPlay.End();
        }

        if (sceneName == bossRushSceneName)
        {
            ForceUnpause();
            BossRushSession.ReturnToSelection(sceneName);
            yield break;
        }
        if (RouteOnlinePauseExit(sceneName)) yield break;
        SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
    }

    static void ResetBattleRoundStateForExit()
    {
        BattleRevengeSystem.BlockAndRemoveAllActiveCartsForRoundEnd();
        PlayerPersistentStats.RollbackStage();
    }

    void RefreshPauseUI()
    {
        if (StageIntroTransition.Instance == null || StageIntroTransition.Instance.stageLabel == null)
            return;

        var label = StageIntroTransition.Instance.stageLabel;
        label.gameObject.SetActive(true);

        int w = StageIntroTransition.Instance.world;
        int s = StageIntroTransition.Instance.stageNumber;

        bool isBattleModeStage = IsBattleModeStageActive;

        if (!confirmReturn)
        {
            if (isBattleModeStage)
                label.SetBattleModePauseMenu(w, s, menuIndex);
            else
                label.SetPauseMenu(w, s, menuIndex, IsBossRushGameplayActive);

            return;
        }

        if (confirmTarget == PauseExitTarget.RestartBattleRound)
            label.SetPauseConfirmRestartRound(w, s, confirmIndex);
        else if (confirmTarget == PauseExitTarget.BattleStageSelect)
            label.SetPauseConfirmReturnToStageSelect(w, s, confirmIndex);
        else if (confirmTarget == PauseExitTarget.BossRush)
            label.SetPauseConfirmReturnToBossRush(w, s, confirmIndex);
        else if (confirmTarget == PauseExitTarget.WorldMap)
            label.SetPauseConfirmReturnToWorldMap(w, s, confirmIndex);
        else if (isBattleModeStage)
            label.SetBattleModePauseConfirmReturnToTitle(w, s, confirmIndex);
        else
            label.SetPauseConfirmReturnToTitle(w, s, confirmIndex);
    }

    void PlayPauseSfx()
    {
        if (pauseSfx == null || sfxSource == null)
            return;

        GameAudioSettings.PlaySfx(sfxSource, pauseSfx);
    }

    void PlayMoveSfx()
    {
        if (moveOptionSfx == null || sfxSource == null)
            return;

        GameAudioSettings.PlaySfx(sfxSource, moveOptionSfx, moveOptionVolume);
    }

    void PlaySelectSfx()
    {
        if (selectOptionSfx == null || sfxSource == null)
            return;

        GameAudioSettings.PlaySfx(sfxSource, selectOptionSfx, selectOptionVolume);
    }

    void PlayBackConfirmSfx()
    {
        if (backConfirmSfx == null || sfxSource == null)
            return;

        GameAudioSettings.PlaySfx(sfxSource, backConfirmSfx, backConfirmVolume);
    }

    int Wrap(int v, int count)
    {
        if (count <= 0) return 0;
        v %= count;
        if (v < 0) v += count;
        return v;
    }

    // A kept game goes on from here when its player is ready.
    public void WaitInPause()
    {
        if (!IsPaused) TogglePause();
    }

    // The debug menu stops the game without the window of the pause.
    internal static void HoldForDebug(bool hold)
    {
        IsPaused = hold;
        Time.timeScale = hold ? 0f : 1f;
    }

    public static void ClearPauseFlag()
    {
        IsPaused = false;
    }

    public static void ForceUnpause()
    {
        ForceUnpause(resumeMusic: true);
    }

    public static void ForceUnpause(bool resumeMusic)
    {
        IsPaused = false;
        Time.timeScale = 1f;

        if (resumeMusic && GameMusicController.Instance != null)
            GameMusicController.Instance.ResumeMusic();

        if (StageIntroTransition.Instance != null && StageIntroTransition.Instance.stageLabel != null)
        {
            StageIntroTransition.Instance.stageLabel.HidePauseWindow();
            StageIntroTransition.Instance.stageLabel.gameObject.SetActive(false);
        }
    }

    bool TryGetAnyPlayerDown(PlayerAction action, out int pid)
    {
        pid = 1;

        var input = PlayerInputManager.Instance;
        if (input == null) return false;

        int lastPlayer = Assets.Scripts.Netcode.NetSync.IsOnline ? 1 : GameSession.MaxPlayerId;
        for (int p = 1; p <= lastPlayer; p++)
        {
            if (input.GetDown(p, action))
            {
                pid = p;
                return true;
            }
        }

        return false;
    }

    bool IsStartPressed()
    {
        if (Assets.Scripts.Netcode.OnlineChatOverlay.BlocksLocalInput) return false;
        var input = PlayerInputManager.Instance;
        bool startPressed = input != null && (Assets.Scripts.Netcode.NetSync.IsOnline
            ? Assets.Scripts.Netcode.NetSync.IsServer && input.GetDown(1, PlayerAction.Start)
            : input.AnyGetDown(PlayerAction.Start));

        if (startPressed)
            return true;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
            return true;
#endif

        return false;
    }
}
