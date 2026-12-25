using System.Collections.Generic;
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

    public static int Opponents { get; set; } = 3;
    public static bool Alone => CustomArena.Testing && Opponents == 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Draft = null;
        Returned = false;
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
        CustomArena.Testing = true;
        SceneManager.sceneLoaded -= AddButton;
        SceneManager.sceneLoaded += AddButton;
        StagePreIntroPlayersWalk.SkipOnNextLoad();
        SceneManager.LoadScene(arenaScene);
    }

    static void AddButton(Scene scene, LoadSceneMode mode)
    {
        if (CustomArena.Testing && scene.name == arenaScene) StageTestButton.Create();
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
        Returned = true;
        SaveSystem.EndOnlineBattleSettings();
    }
}
