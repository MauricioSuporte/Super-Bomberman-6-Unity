using System;
using Assets.Scripts.SaveSystem;
using Mirror;
using UnityEngine;

public enum AchievementAction : byte { BattleMatchWin, CampaignStageClear, BossRushClear, KonamiCode, EndlessRoundWin }

// The server chooses recipients. Criteria run on each recipient's own history, including repeat clears.
public struct PersonalAchievementEvent : NetworkMessage
{
    public AchievementAction action;
    public int stageIndex;
    public string stage;
    public int difficulty;
    public bool metTimeTarget;

    public const int BonsaberRound = 30; // Of the Endless mode, alone or with friends.

    public void ApplyTo(SaveData profile)
    {
        switch (action)
        {
            case AchievementAction.BattleMatchWin:
                if (stageIndex < 1 || stageIndex > profile.battleModeManStageWins.Length) return;
                var wins = profile.battleModeManStageWins;
                wins[stageIndex - 1] = true;
                profile.battleModeStage11Unlocked |= wins[9];
                profile.battleModeStage12Unlocked |= wins[6] && wins[8];
                profile.battleModeStage13Unlocked = true;
                profile.battleModeStage14Unlocked |= Array.FindAll(wins, won => won).Length >= 7;
                profile.battleModeStage15Unlocked |= Array.IndexOf(wins, false, 0, 14) < 0;
                break;
            case AchievementAction.CampaignStageClear:
                if (!StageUnlockProgress.IsCampaignStage(stage)) return;
                var level = (NormalGameDifficulty)difficulty;
                if (level == NormalGameDifficulty.Hard && stage == "Stage_1-6")
                    Add(profile.unlockedCharacters, "MechaBomber");
                if (!StageUnlockProgress.IsFinalCampaignStage(stage)) break;
                Add(profile.unlockedCharacters, "MinerBomber");
                profile.bossRushUnlocked = true;
                if (level == NormalGameDifficulty.Hard)
                {
                    Add(profile.unlockedCharacters, "KamikazeBomber");
                    profile.hardcoreUnlocked = true;
                }
                if (level == NormalGameDifficulty.Hardcore)
                    Add(profile.unlockedCharacters, "CossackBomber");
                break;
            case AchievementAction.BossRushClear:
                if (difficulty == (int)BossRushDifficulty.EASY) Add(profile.unlockedCharacters, "GrampaBomber");
                if (difficulty == (int)BossRushDifficulty.NIGHTMARE) Add(profile.unlockedCharacters, "BigBomber");
                if (difficulty == (int)BossRushDifficulty.HARD)
                {
                    profile.nightmareUnlocked = true;
                    if (metTimeTarget) Add(profile.unlockedCharacters, "Bookworm");
                }
                break;
            case AchievementAction.KonamiCode:
                Add(profile.unlockedCharacters, "TinyBomber");
                break;
            case AchievementAction.EndlessRoundWin:
                if (stageIndex >= BonsaberRound) Add(profile.unlockedCharacters, "BonsaberBomber");
                break;
        }
    }

    static void Add(System.Collections.Generic.List<string> values, string value)
    {
        if (!values.Contains(value)) values.Add(value);
    }

    public void RecordLocally()
    {
        var profile = SaveSystem.PersonalProfile;
        // Serialize only the achievement fields for idempotence and local notifications.
        var snapshot = new PersonalAchievementData();
        profile.CopyAchievementsTo(snapshot);
        string before = JsonUtility.ToJson(snapshot);
        ushort previousMask = UnlockProgress.CharacterUnlockMask(profile);
        ApplyTo(profile);
        profile.CopyAchievementsTo(snapshot);
        if (JsonUtility.ToJson(snapshot) == before) return;
        var earned = UnlockProgress.NewlyEarned(JsonUtility.FromJson<PersonalAchievementData>(before), profile, AchievementCatalog.All);
        SaveSystem.SavePersonalProfile();
        ushort mask = UnlockProgress.CharacterUnlockMask(profile);
        if (mask != previousMask && NetworkClient.isConnected && NetworkClient.connection.isAuthenticated)
            NetworkClient.Send(new Assets.Scripts.Netcode.PersonalRosterChanged { mask = mask, rogue = RogueRun.Own.CharacterMask() });
        UnlockProgress.AnnounceAchievements(earned);
    }
}
