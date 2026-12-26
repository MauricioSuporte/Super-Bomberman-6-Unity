using System.Collections.Generic;
using Assets.Scripts.SaveSystem;
using UnityEngine;
using UnityEngine.SceneManagement;

// One quick round on the stage being edited, and back to the same spot of the editor.
public static class StageTestPlay
{
    public const string EditorScene = "StageEditor";
    static readonly string arenaScene = "BattleMode_" + BattleArenaLayout.CustomStage;

    // What the player had on the workbench. It survives the round, and a trip to the title screen too.
    public static StageDraft Draft { get; set; }
    public static bool Returned { get; set; }

    // A quick match on a stage of the community. It ends on the page of the stage instead of the editor.
    public static bool FromCommunity { get; set; }

    public static int Opponents { get; set; } = 3;
    public static bool Alone => CustomArena.Testing && !AdventureSession.Active && Opponents == 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Draft = null;
        Returned = FromCommunity = false;
        Opponents = 3;
        SceneManager.sceneLoaded -= AddButton;
    }

    public static void Start(CustomStage stage)
    {
        // A copy of the battle settings, so a test never changes what Battle Mode remembers.
        SaveSystem.EndOnlineBattleSettings();
        SaveSystem.BeginOnlineBattleSettings();
        var settings = SaveSystem.BattleConfigurationData;
        settings.battleModeStageIndex = BattleArenaLayout.CustomStage;
        settings.battleVariant = 0;
        settings.battleModeMatchMode = (int)BattleModeRules.MatchMode.SingleMatch;
        SaveSystem.UseCustomStage(stage);

        var modes = new BattleModePlayerControlMode[GameSession.MaxPlayerId];
        var players = new List<int>();
        for (int i = 0; i < modes.Length; i++)
        {
            modes[i] = i == 0 ? BattleModePlayerControlMode.Man
                : i <= Opponents ? BattleModePlayerControlMode.Com : BattleModePlayerControlMode.Off;
            if (modes[i] != BattleModePlayerControlMode.Off) players.Add(i + 1);
        }
        SaveSystem.SetBattleModePlayerControlModes(modes);

        PlayerPersistentStats.EnsureSessionBooted();
        if (GameSession.Instance != null)
        {
            GameSession.Instance.EndBattleMatch();
            GameSession.Instance.SetActivePlayerIds(players);
        }
        Prepare();
        StagePreIntroPlayersWalk.SkipOnNextLoad();
        SceneManager.LoadScene(arenaScene);
    }

    // Set while the whole adventure is tried from its list of stages.
    public static bool FromList { get; set; }
    public static NormalGameDifficulty Difficulty { get; set; } = NormalGameDifficulty.Normal;

    static void Prepare()
    {
        CustomArena.Testing = true;
        SceneManager.sceneLoaded -= AddButton;
        SceneManager.sceneLoaded += AddButton;
    }

    // One player tries the adventure, from any of its stages. The save files never hear about it.
    public static void StartAdventure(CustomAdventure adventure, int first, NormalGameDifficulty difficulty)
    {
        PlayerPersistentStats.EnsureSessionBooted();
        if (GameSession.Instance != null)
        {
            GameSession.Instance.EndBattleMatch();
            GameSession.Instance.SetActivePlayerIds(new List<int> { 1 });
        }
        Prepare();
        AdventureSession.Begin(adventure, first, difficulty);
        AdventureSession.Load();
    }

    static void AddButton(Scene scene, LoadSceneMode mode)
    {
        if (CustomArena.Testing && scene.name is AdventureSession.SceneName || CustomArena.Testing && scene.name == arenaScene) StageTestButton.Create();
        else SceneManager.sceneLoaded -= AddButton;
    }

    // Called when the round is over. True when the arena should not go on by itself.
    public static bool Finish()
    {
        if (!CustomArena.Testing) return false;
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        PlayerPersistentStats.RollbackStage();
        if (GameSession.Instance != null) GameSession.Instance.EndBattleMatch();
        End();
        SceneManager.LoadScene(EditorScene);
        return true;
    }

    public static void End()
    {
        if (!CustomArena.Testing) return;
        CustomArena.Testing = false;
        if (FromCommunity) CommunityPlay.Returned = true;
        else Returned = true;
        FromCommunity = false;
        SaveSystem.EndOnlineBattleSettings();
    }
}
