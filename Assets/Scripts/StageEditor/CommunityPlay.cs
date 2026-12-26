using System;
using Assets.Scripts.Netcode;
using Assets.Scripts.SaveSystem;
using UnityEngine;

// Starts stages of the community and tells the server what happened to them.
// In an online room only the owner tells it, so a match of six counts once.
public static class CommunityPlay
{
    public static bool Launched { get; set; }      // The run began on the page of the stage, and ends there.
    public static bool Returned { get; set; }
    public static CommunityStage Open { get; set; } // The page to come back to.
    public static OnlineRoomMode? RoomMode { get; set; } // Opens the form for a new room.
    public static string Message { get; private set; } = ""; // News for the next visit to the page.

    static int run;
    static bool whole; // From the first stage, without a break.
    static bool owned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Launched = Returned = whole = owned = false;
        Open = null;
        RoomMode = null;
        Message = "";
    }

    public static string TakeMessage()
    {
        string text = Message;
        Message = "";
        return text;
    }

    static bool Tells => !Application.isBatchMode && (!NetSync.IsOnline || Mirror.NetworkClient.active && BombermanNetworkManager.IsRoomAdmin);

    public static void Started(string stage, bool first)
    {
        Message = "";
        owned = !string.IsNullOrEmpty(stage) && Tells;
        if (!owned) return;
        whole = first;
        if (!first && CommunityBook.RunOf(stage).Length > 0) return; // The same try goes on.
        int current = ++run;
        CommunityBook.RememberRun(stage, "");
        CommunityApi.Start(stage, answer => { if (current == run && answer.error.Length == 0) CommunityBook.RememberRun(stage, answer.run); });
    }

    public static void BattleStarted()
    {
        if (CustomArena.Testing && !StageTestPlay.FromCommunity || SaveSystem.GetBattleModeStageIndex() != BattleArenaLayout.CustomStage) return;
        string stage = CustomArena.Stage.community;
        if (!string.IsNullOrEmpty(stage) && Tells) CommunityApi.Start(stage, _ => { });
    }

    public static void Finished(string stage, float seconds)
    {
        if (string.IsNullOrEmpty(stage) || !owned) return;
        owned = false;
        run++;
        string player = OnlineVersionAuthenticator.PlayerName;
        if (!OnlineVersionAuthenticator.ValidPlayerName(player)) player = "BOMBER";
        int best = whole ? (int)(seconds * 1000f) : 0;
        Tell(3);

        // A weak connection gets a few chances. The player never waits for any of it.
        void Tell(int tries)
        {
            string token = CommunityBook.RunOf(stage);
            if (token.Length == 0)
            {
                CommunityApi.Start(stage, answer =>
                {
                    if (answer.error.Length == 0) { CommunityBook.RememberRun(stage, answer.run); Tell(tries); }
                    else Again(answer.error);
                });
                return;
            }
            CommunityApi.Clear(stage, token, best, player, answer =>
            {
                if (answer.error == "offline" || answer.error == "slow") { Again(answer.error); return; }
                CommunityBook.RememberRun(stage, "");
                if (answer.error.Length > 0) return;
                Message = string.Format(StageText.Get(answer.record ? "CommunityRecord" : "CommunityCleared"), AdventureSession.FormatTime(seconds));
            });

            void Again(string error)
            {
                if (tries > 1 && error is "offline" or "slow") CommunityApi.After(4f, () => Tell(tries - 1));
            }
        }
    }

    // ----- Starting -----

    public static void StartAdventure(CommunityStage stage, int first, NormalGameDifficulty difficulty, int players)
    {
        SaveSystem.PickCommunityStage(stage);
        PlayerPersistentStats.EnsureSessionBooted();
        if (GameSession.Instance != null)
        {
            var ids = new System.Collections.Generic.List<int>();
            for (int i = 1; i <= Mathf.Clamp(players, 1, 4); i++) ids.Add(i);
            GameSession.Instance.EndBattleMatch();
            GameSession.Instance.SetActivePlayerIds(ids);
        }
        Open = stage;
        AdventureSession.Begin(stage.AdventureStages, first, difficulty);
        Launched = true;
        AdventureSession.Load();
    }

    public static void StartBattle(CommunityStage stage)
    {
        SaveSystem.PickCommunityStage(stage);
        Open = stage;
        StageTestPlay.FromCommunity = true;
        StageTestPlay.Start(stage.BattleStage);
    }
}
