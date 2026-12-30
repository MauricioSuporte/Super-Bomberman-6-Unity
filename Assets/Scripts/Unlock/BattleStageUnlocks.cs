using System;

// What opens each arena of Battle Mode. Stages 1 to 10 are always open.
public static class BattleStageUnlocks
{
    public const int First = 11, Last = BattleArenaLayout.Last;

    static readonly (int stage, string campaign)[] byCampaign =
    {
        (14, "2-1"), (15, "2-5"), (18, "2-2"), (19, "3-2"), (20, "3-3"), (21, "3-4"), (22, "3-5"), (23, "3-6")
    };

    // Different arenas won.
    static readonly (int stage, int wins)[] byWins = { (13, 1), (16, 2), (17, 3), (24, 5) };

    public static bool IsOpen(PersonalAchievementData profile, int stage) => stage switch
    {
        11 => profile.battleModeStage11Unlocked,
        12 => profile.battleModeStage12Unlocked,
        13 => profile.battleModeStage13Unlocked,
        14 => profile.battleModeStage14Unlocked,
        15 => profile.battleModeStage15Unlocked,
        > 15 and <= Last => (profile.battleModeStagesOpen & 1 << stage) != 0,
        _ => true
    };

    public static void Open(PersonalAchievementData profile, int stage)
    {
        switch (stage)
        {
            case 11: profile.battleModeStage11Unlocked = true; break;
            case 12: profile.battleModeStage12Unlocked = true; break;
            case 13: profile.battleModeStage13Unlocked = true; break;
            case 14: profile.battleModeStage14Unlocked = true; break;
            case 15: profile.battleModeStage15Unlocked = true; break;
            case > 15 and <= Last: profile.battleModeStagesOpen |= 1 << stage; break;
        }
    }

    public static void Cleared(PersonalAchievementData profile, string scene)
    {
        foreach (var (stage, campaign) in byCampaign) if (scene == "Stage_" + campaign) Open(profile, stage);
    }

    public static void Won(PersonalAchievementData profile)
    {
        var wins = profile.battleModeManStageWins;
        if (wins[9]) Open(profile, 11);
        if (wins[6] && wins[8]) Open(profile, 12);
        int count = Array.FindAll(wins, won => won).Length;
        foreach (var (stage, needed) in byWins) if (count >= needed) Open(profile, stage);
    }

    public static string Hint(int stage)
    {
        var text = GameTextDatabase.Unlocks;
        if (stage == 11) return text.HintWinBattleStage10;
        if (stage == 12) return text.HintWinBattleStages7And9;
        if (stage == 13) return text.HintWinAnyBattleStage;
        foreach (var (number, campaign) in byCampaign) if (number == stage) return string.Format(text.HintClearCampaignStage, campaign);
        foreach (var (number, wins) in byWins) if (number == stage) return string.Format(text.HintWinBattleStages, wins);
        return "";
    }
}
