using System;
using UnityEngine;

public static class UnlockProgress
{
    private static readonly bool EnableSurgicalLogs = false;

    public static event Action<string> OnCharacterUnlocked;
    public static event Action OnBossRushUnlocked;
    public static event Action OnHardcoreUnlocked;
    public static event Action OnBattleModeStage11Unlocked;
    public static event Action<int> OnBattleModeStageUnlocked;

    internal static void AnnounceCharacter(string name) => OnCharacterUnlocked?.Invoke(name);
    internal static void AnnounceBossRush() => OnBossRushUnlocked?.Invoke();
    internal static void AnnounceHardcore() => OnHardcoreUnlocked?.Invoke();
    internal static void AnnounceStage(int stage)
    {
        if (stage == 11) OnBattleModeStage11Unlocked?.Invoke();
        OnBattleModeStageUnlocked?.Invoke(stage);
    }

    public static System.Collections.Generic.List<AchievementCatalog.AchievementInfo> NewlyEarned(
        PersonalAchievementData previous, PersonalAchievementData current, AchievementCatalog.AchievementInfo[] catalog)
    {
        var result = new System.Collections.Generic.List<AchievementCatalog.AchievementInfo>();
        current.earnedAchievementIds ??= new();
        foreach (var entry in catalog)
        {
            if (current.earnedAchievementIds.Contains(entry.Id) || entry.IsUnlocked(previous) ||
                !entry.MeetsRequirement(current)) continue;
            current.earnedAchievementIds.Add(entry.Id);
            result.Add(entry);
        }
        return result;
    }

    public static void AnnounceAchievements(System.Collections.Generic.List<AchievementCatalog.AchievementInfo> achievements)
    {
        foreach (var entry in achievements)
        {
            if (entry.Announce != null) entry.Announce();
            else UnlockToastPresenter.ShowAchievement(entry);
        }
    }

    public static string SaveDirectoryPath => SaveSystem.SaveDirectoryPath;
    public static string SaveFilePath => SaveSystem.SaveFilePath;

    public static void ReloadFromDisk()
    {
        SaveSystem.Reload();
        SLog("ReloadFromDisk called");
    }

    public static bool IsUnlocked(BomberSkin skin)
    {
        return (int)skin > 0 && (int)skin <= 2 * BomberSkinResourceCatalog.CossackPalettesPerForm;
    }

    public static bool IsCharacterUnlocked(BomberCharacter character) => IsCharacterUnlocked(character, SaveSystem.BattleConfigurationData);

    internal static bool IsCharacterUnlocked(BomberCharacter character, SaveData data)
    {
        return BomberSkinResourceCatalog.IsAvailableCharacter(character) &&
            (IsStartingCharacter(character) ||
             data.unlockedCharacters.Contains(BomberSkinResourceCatalog.GetCharacterFolderName(character)));
    }

    // Playable on a new save, offline and online, without an achievement.
    public static bool IsStartingCharacter(BomberCharacter character) =>
        character == BomberCharacter.Bomberman || character == BomberCharacter.LadyBomber;

    // Stable bit positions shared by the client profile and the room roster.
    static readonly string[] characterRewards =
    {
        "TinyBomber", "MechaBomber", "MinerBomber", "KamikazeBomber",
        "BigBomber", "Bookworm", "CossackBomber", "GrampaBomber", "BonsaberBomber"
    };

    public static ushort CharacterUnlockMask(SaveData profile) => MaskOf(profile.unlockedCharacters.Contains);

    internal static ushort MaskOf(Predicate<string> opened)
    {
        ushort mask = 0;
        for (int i = 0; i < characterRewards.Length; i++)
            if (opened(characterRewards[i]))
                mask |= (ushort)(1 << i);
        return mask;
    }

    public static bool CanSelectWithMask(BomberCharacter character, ushort mask)
    {
        if (IsStartingCharacter(character))
            return true;
        int bit = Array.IndexOf(characterRewards, BomberSkinResourceCatalog.GetCharacterFolderName(character));
        return bit >= 0 && (mask & (1 << bit)) != 0;
    }

    public static bool IsBossRushUnlocked()
    {
        return SaveSystem.Data.bossRushUnlocked;
    }

    public static bool IsHardcoreUnlocked()
    {
        return SaveSystem.Data.hardcoreUnlocked;
    }

    public static bool IsBattleModeStage11Unlocked()
    {
        return SaveSystem.Data.battleModeStage11Unlocked;
    }

    public static bool IsBattleModeStage12Unlocked()
    {
        return SaveSystem.Data.battleModeStage12Unlocked;
    }

    public static bool IsBattleModeStage13Unlocked()
    {
        return SaveSystem.Data.battleModeStage13Unlocked;
    }

    public static bool IsBattleModeStage14Unlocked()
    {
        return SaveSystem.Data.battleModeStage14Unlocked;
    }

    public static bool IsBattleModeStage15Unlocked()
    {
        return SaveSystem.Data.battleModeStage15Unlocked;
    }

    // For the testers: every achievement and what it opens, without the notices of each one.
    internal static void EarnEverything(PersonalAchievementData profile)
    {
        profile.earnedAchievementIds ??= new();
        foreach (var entry in AchievementCatalog.All)
            if (!profile.earnedAchievementIds.Contains(entry.Id)) profile.earnedAchievementIds.Add(entry.Id);
        foreach (string name in characterRewards)
            if (!profile.unlockedCharacters.Contains(name)) profile.unlockedCharacters.Add(name);
        profile.bossRushUnlocked = profile.nightmareUnlocked = profile.hardcoreUnlocked = true;
        profile.battleModeStage11Unlocked = profile.battleModeStage12Unlocked = profile.battleModeStage13Unlocked =
            profile.battleModeStage14Unlocked = profile.battleModeStage15Unlocked = true;
    }

    public static bool UnlockCharacter(string name)
    {
        if (SaveSystem.Data.unlockedCharacters.Contains(name))
            return false;

        SaveSystem.Data.unlockedCharacters.Add(name);
        SaveSystem.Save();
        if (!Assets.Scripts.Netcode.NetSync.IsOnline) OnCharacterUnlocked?.Invoke(name);
        return true;
    }

    public static bool UnlockBossRush()
    {
        SLog($"UnlockBossRush requested | alreadyUnlocked={SaveSystem.Data.bossRushUnlocked} | listeners={(OnBossRushUnlocked == null ? 0 : OnBossRushUnlocked.GetInvocationList().Length)}");

        if (SaveSystem.Data.bossRushUnlocked)
        {
            SLog("UnlockBossRush skipped | already unlocked");
            return false;
        }

        SaveSystem.Data.bossRushUnlocked = true;
        SaveSystem.Save();

        SLog("UnlockBossRush persisted | invoking event now");
        if (!Assets.Scripts.Netcode.NetSync.IsOnline) OnBossRushUnlocked?.Invoke();
        SLog("UnlockBossRush event invocation finished");


        return true;
    }

    public static bool UnlockHardcore()
    {
        SLog($"UnlockHardcore requested | alreadyUnlocked={SaveSystem.Data.hardcoreUnlocked} | listeners={(OnHardcoreUnlocked == null ? 0 : OnHardcoreUnlocked.GetInvocationList().Length)}");

        if (SaveSystem.Data.hardcoreUnlocked)
        {
            SLog("UnlockHardcore skipped | already unlocked");
            return false;
        }

        SaveSystem.Data.hardcoreUnlocked = true;
        SaveSystem.Save();

        SLog("UnlockHardcore persisted | invoking event now");
        if (!Assets.Scripts.Netcode.NetSync.IsOnline) OnHardcoreUnlocked?.Invoke();
        SLog("UnlockHardcore event invocation finished");


        return true;
    }

    public static bool UnlockBattleModeStage11()
    {
        return UnlockBattleModeStage(11);
    }

    public static bool UnlockBattleModeStage(int stageIndex)
    {
        int normalized = Mathf.Clamp(stageIndex, 11, 15);
        SLog($"UnlockBattleModeStage requested | stage={normalized} | alreadyUnlocked={IsBattleModeStageUnlockedFlag(normalized)} | listeners={(OnBattleModeStageUnlocked == null ? 0 : OnBattleModeStageUnlocked.GetInvocationList().Length)}");

        if (IsBattleModeStageUnlockedFlag(normalized))
        {
            SLog($"UnlockBattleModeStage skipped | stage={normalized} already unlocked");
            return false;
        }

        SetBattleModeStageUnlockedFlag(normalized);
        SaveSystem.Save();

        SLog($"UnlockBattleModeStage persisted | stage={normalized} | invoking event now");
        if (normalized == 11)
            OnBattleModeStage11Unlocked?.Invoke();
        OnBattleModeStageUnlocked?.Invoke(normalized);
        SLog($"UnlockBattleModeStage event invocation finished | stage={normalized}");


        return true;
    }

    public static void EvaluateBattleModeStageUnlocks()
    {
        if (SaveSystem.HasBattleModeManStageWin(10))
            UnlockBattleModeStage(11);

        if (SaveSystem.HasBattleModeManStageWin(7) && SaveSystem.HasBattleModeManStageWin(9))
            UnlockBattleModeStage(12);

        if (SaveSystem.GetBattleModeManStageWinCount() >= 1)
            UnlockBattleModeStage(13);

        if (SaveSystem.GetBattleModeManStageWinCount() >= 7)
            UnlockBattleModeStage(14);

        if (SaveSystem.GetBattleModeManStageWinCount(14) >= 14)
            UnlockBattleModeStage(15);
    }

    public static BomberSkin GetFallbackUnlockedSkin(BomberSkin preferredFallback = BomberSkin.Palette1)
    {
        if (IsUnlocked(preferredFallback))
            return preferredFallback;

        foreach (BomberSkin skin in Enum.GetValues(typeof(BomberSkin)))
        {
            if (IsUnlocked(skin))
                return skin;
        }

        return BomberSkin.Palette1;
    }

    public static BomberSkin ClampToUnlocked(BomberSkin skin, BomberSkin preferredFallback = BomberSkin.Palette1)
    {
        return IsUnlocked(skin) ? skin : GetFallbackUnlockedSkin(preferredFallback);
    }

    public static bool SaveFileExists()
    {
        return System.IO.File.Exists(SaveFilePath);
    }

    private static bool IsBattleModeStageUnlockedFlag(int stageIndex)
    {
        return stageIndex switch
        {
            11 => SaveSystem.Data.battleModeStage11Unlocked,
            12 => SaveSystem.Data.battleModeStage12Unlocked,
            13 => SaveSystem.Data.battleModeStage13Unlocked,
            14 => SaveSystem.Data.battleModeStage14Unlocked,
            15 => SaveSystem.Data.battleModeStage15Unlocked,
            _ => true
        };
    }

    private static void SetBattleModeStageUnlockedFlag(int stageIndex)
    {
        switch (stageIndex)
        {
            case 11:
                SaveSystem.Data.battleModeStage11Unlocked = true;
                break;
            case 12:
                SaveSystem.Data.battleModeStage12Unlocked = true;
                break;
            case 13:
                SaveSystem.Data.battleModeStage13Unlocked = true;
                break;
            case 14:
                SaveSystem.Data.battleModeStage14Unlocked = true;
                break;
            case 15:
                SaveSystem.Data.battleModeStage15Unlocked = true;
                break;
        }
    }

    private static void SLog(string message)
    {
        if (!EnableSurgicalLogs)
            return;

        Debug.Log($"[UnlockProgress] {message}");
    }
}
