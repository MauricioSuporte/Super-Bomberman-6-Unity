using System;
using UnityEngine;

public static class AchievementCatalog
{
    public readonly struct AchievementInfo
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Hint;
        public readonly string RewardText;
        public readonly Func<PersonalAchievementData, bool> MeetsRequirement;
        public readonly Action Announce;
        public readonly Func<Sprite> LoadIcon; // With its frame, 32x32.
        public readonly Func<Sprite> LoadSmallIcon; // Only the thing itself, 16x16.

        public bool IsUnlocked(PersonalAchievementData profile) =>
            profile.earnedAchievementIds?.Contains(Id) == true || MeetsRequirement(profile);

        public AchievementInfo(
            string id,
            string name,
            string hint,
            string rewardText,
            Func<PersonalAchievementData, bool> isUnlocked,
            Func<Sprite> loadIcon,
            Action announce = null,
            Func<Sprite> loadSmallIcon = null)
        {
            Id = id;
            Name = name;
            Hint = hint;
            RewardText = rewardText;
            MeetsRequirement = isUnlocked;
            Announce = announce;
            LoadIcon = loadIcon;
            LoadSmallIcon = loadSmallIcon ?? loadIcon;
        }
    }

    public static AchievementInfo[] All => BuildAll();

    private static AchievementInfo[] BuildAll()
    {
        UnlockText text = GameTextDatabase.Unlocks;

        return new[]
        {
            Character("TinyBomber"),
            Character("MechaBomber"),
            Character("MinerBomber"),
            Character("KamikazeBomber"),
            Character("BigBomber"),
            Character("Bookworm"),
            Character("CossackBomber"),
            Character("GrampaBomber"),
            Character("BonsaberBomber"),
            new(
                "BossRush",
                text.AchievementBossRush,
                text.HintClearNormalAny,
                text.RewardBossRush,
                profile => profile.bossRushUnlocked,
                UnlockToastCatalog.LoadBossRushIcon, UnlockProgress.AnnounceBossRush, () => Small("BossRush")
            ),
            new(
                "BossRushNightmare",
                text.AchievementBossRushNightmare,
                text.HintClearBossRushHard,
                text.RewardBossRushNightmare,
                profile => profile.nightmareUnlocked,
                UnlockToastCatalog.LoadNightmareIcon, UnlockToastPresenter.ShowNightmareUnlocked, () => Small("NightmareDifficulty")
            ),
            new(
                "Hardcore",
                text.AchievementHardcore,
                text.HintClearNormalHard,
                text.RewardHardcore,
                profile => profile.hardcoreUnlocked,
                UnlockToastCatalog.LoadHardcoreIcon, UnlockProgress.AnnounceHardcore, () => Small("Hardcore")
            ),
            BattleStage(11, text.HintWinBattleStage10, profile => profile.battleModeStage11Unlocked),
            BattleStage(12, text.HintWinBattleStages7And9, profile => profile.battleModeStage12Unlocked),
            BattleStage(13, text.HintWinAnyBattleStage, profile => profile.battleModeStage13Unlocked),
            BattleStage(14, text.HintWin7BattleStages, profile => profile.battleModeStage14Unlocked),
            BattleStage(15, text.HintWinAllOtherBattleStages, profile => profile.battleModeStage15Unlocked),
        };
    }

    private static AchievementInfo Character(string name)
    {
        return new AchievementInfo(
            name, name, SkinUnlockHintCatalog.GetHint(name), name,
            profile => profile.unlockedCharacters.Contains(name),
            () => UnlockToastCatalog.LoadIcon(name), () => UnlockProgress.AnnounceCharacter(name), () => Small(name));
    }

    // Drawn by Tools/Achievements/make_icons.py.
    private static Sprite Small(string name) => Resources.Load<Sprite>("UI/Unlocks/Small/" + name);

    private static AchievementInfo BattleStage(int stageIndex, string hint, Func<PersonalAchievementData, bool> isUnlocked)
    {
        UnlockText text = GameTextDatabase.Unlocks;

        return new AchievementInfo(
            "BattleModeStage" + stageIndex,
            string.Format(text.AchievementBattleStage, stageIndex),
            hint,
            string.Format(text.RewardBattleStage, stageIndex),
            isUnlocked,
            () => UnlockToastCatalog.LoadBattleModeStageIcon(stageIndex), () => UnlockProgress.AnnounceStage(stageIndex), () => Small("Stage" + stageIndex)
        );
    }
}
