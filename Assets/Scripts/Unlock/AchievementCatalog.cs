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
        public readonly Func<Sprite> LoadIcon;

        public bool IsUnlocked(PersonalAchievementData profile) =>
            profile.earnedAchievementIds?.Contains(Id) == true || MeetsRequirement(profile);

        public AchievementInfo(
            string id,
            string name,
            string hint,
            string rewardText,
            Func<PersonalAchievementData, bool> isUnlocked,
            Func<Sprite> loadIcon,
            Action announce = null)
        {
            Id = id;
            Name = name;
            Hint = hint;
            RewardText = rewardText;
            MeetsRequirement = isUnlocked;
            Announce = announce;
            LoadIcon = loadIcon;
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
            new(
                "BossRush",
                text.AchievementBossRush,
                text.HintClearNormalAny,
                text.RewardBossRush,
                profile => profile.bossRushUnlocked,
                UnlockToastCatalog.LoadBossRushIcon, UnlockProgress.AnnounceBossRush
            ),
            new(
                "BossRushNightmare",
                text.AchievementBossRushNightmare,
                text.HintClearBossRushHard,
                text.RewardBossRushNightmare,
                profile => profile.nightmareUnlocked,
                UnlockToastCatalog.LoadNightmareIcon, UnlockToastPresenter.ShowNightmareUnlocked
            ),
            new(
                "Hardcore",
                text.AchievementHardcore,
                text.HintClearNormalHard,
                text.RewardHardcore,
                profile => profile.hardcoreUnlocked,
                UnlockToastCatalog.LoadHardcoreIcon, UnlockProgress.AnnounceHardcore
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
            () => UnlockToastCatalog.LoadIcon(name), () => UnlockProgress.AnnounceCharacter(name));
    }

    private static AchievementInfo BattleStage(int stageIndex, string hint, Func<PersonalAchievementData, bool> isUnlocked)
    {
        UnlockText text = GameTextDatabase.Unlocks;

        return new AchievementInfo(
            "BattleModeStage" + stageIndex,
            string.Format(text.AchievementBattleStage, stageIndex),
            hint,
            string.Format(text.RewardBattleStage, stageIndex),
            isUnlocked,
            () => UnlockToastCatalog.LoadBattleModeStageIcon(stageIndex), () => UnlockProgress.AnnounceStage(stageIndex)
        );
    }
}
