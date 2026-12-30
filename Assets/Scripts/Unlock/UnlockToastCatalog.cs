using UnityEngine;

public static class UnlockToastCatalog
{
    private static readonly bool EnableSurgicalLogs = false;

    public readonly struct ToastInfo
    {
        public readonly string Title;
        public readonly string Subtitle;
        public readonly string IconResourcePath;

        public ToastInfo(string title, string subtitle, string iconResourcePath)
        {
            Title = title;
            Subtitle = subtitle;
            IconResourcePath = iconResourcePath;
        }
    }

    public static ToastInfo Get(string character)
    {
        UnlockText text = GameTextDatabase.Unlocks;
        string icon = character == "Bookworm" ? "BookwormBomber" : character;
        return new ToastInfo(text.ToastNewCharacter, string.Format(text.ToastSkinUnlocked, character),
            $"UI/Unlocks/Icons/{icon}");
    }

    public static ToastInfo GetBossRush()
    {
        return new ToastInfo(
            GameTextDatabase.Unlocks.ToastBossRushTitle,
            GameTextDatabase.Unlocks.ToastBossRushSubtitle,
            "UI/Unlocks/Icons/BossRush"
        );
    }

    public static ToastInfo GetNightmare()
    {
        return new ToastInfo(
            GameTextDatabase.Unlocks.ToastNightmareTitle,
            GameTextDatabase.Unlocks.ToastNightmareSubtitle,
            "UI/Unlocks/Icons/NightmareDifficulty"
        );
    }

    public static ToastInfo GetHardcore()
    {
        return new ToastInfo(
            GameTextDatabase.Unlocks.ToastHardcoreTitle,
            GameTextDatabase.Unlocks.ToastHardcoreSubtitle,
            "UI/Unlocks/Icons/Hardcore"
        );
    }

    public static ToastInfo GetBattleModeStage(int stageIndex)
    {
        int normalized = Mathf.Clamp(stageIndex, BattleStageUnlocks.First, BattleStageUnlocks.Last);
        return new ToastInfo(
            GameTextDatabase.Unlocks.ToastBattleStageTitle,
            string.Format(GameTextDatabase.Unlocks.ToastBattleStageSubtitle, normalized),
            $"UI/Unlocks/Icons/Stage{normalized}"
        );
    }

    public static ToastInfo GetBattleModeStage11()
    {
        return GetBattleModeStage(11);
    }

    public static Sprite LoadIcon(string skin)
    {
        ToastInfo info = Get(skin);

        if (string.IsNullOrWhiteSpace(info.IconResourcePath))
        {
            SLog($"LoadIcon | skin={skin} | resource path is empty");
            return null;
        }

        Sprite sprite = Resources.Load<Sprite>(info.IconResourcePath);

        SLog($"LoadIcon | skin={skin} | path={info.IconResourcePath} | found={(sprite != null)}");

        return sprite;
    }

    public static Sprite LoadBossRushIcon()
    {
        ToastInfo info = GetBossRush();

        if (string.IsNullOrWhiteSpace(info.IconResourcePath))
        {
            SLog("LoadBossRushIcon | resource path is empty");
            return null;
        }

        Sprite sprite = Resources.Load<Sprite>(info.IconResourcePath);

        SLog($"LoadBossRushIcon | path={info.IconResourcePath} | found={(sprite != null)}");

        return sprite;
    }

    public static Sprite LoadNightmareIcon()
    {
        ToastInfo info = GetNightmare();

        if (string.IsNullOrWhiteSpace(info.IconResourcePath))
        {
            SLog("LoadNightmareIcon | resource path is empty");
            return null;
        }

        Sprite sprite = Resources.Load<Sprite>(info.IconResourcePath);

        SLog($"LoadNightmareIcon | path={info.IconResourcePath} | found={(sprite != null)}");

        return sprite;
    }

    public static ToastInfo GetHardBosses() => new(GameTextDatabase.Unlocks.ToastBossRushHardTitle,
        GameTextDatabase.Unlocks.ToastBossRushHardSubtitle, "UI/Unlocks/Icons/BossRushHard");

    public static Sprite LoadHardBossesIcon() => Resources.Load<Sprite>(GetHardBosses().IconResourcePath);

    public static Sprite LoadHardcoreIcon()
    {
        ToastInfo info = GetHardcore();

        if (string.IsNullOrWhiteSpace(info.IconResourcePath))
        {
            SLog("LoadHardcoreIcon | resource path is empty");
            return null;
        }

        Sprite sprite = Resources.Load<Sprite>(info.IconResourcePath);

        SLog($"LoadHardcoreIcon | path={info.IconResourcePath} | found={(sprite != null)}");

        return sprite;
    }

    public static Sprite LoadBattleModeStageIcon(int stageIndex)
    {
        ToastInfo info = GetBattleModeStage(stageIndex);

        if (string.IsNullOrWhiteSpace(info.IconResourcePath))
        {
            SLog($"LoadBattleModeStageIcon | stage={stageIndex} | resource path is empty");
            return null;
        }

        Sprite sprite = Resources.Load<Sprite>(info.IconResourcePath);

        SLog($"LoadBattleModeStageIcon | stage={stageIndex} | path={info.IconResourcePath} | found={(sprite != null)}");

        return sprite;
    }

    public static Sprite LoadBattleModeStage11Icon()
    {
        return LoadBattleModeStageIcon(11);
    }

    private static void SLog(string message)
    {
        if (!EnableSurgicalLogs)
            return;

        Debug.Log($"[UnlockToastCatalog] {message}");
    }
}
