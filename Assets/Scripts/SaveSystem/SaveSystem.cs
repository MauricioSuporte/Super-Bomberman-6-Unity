using Assets.Scripts.SaveSystem;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static SaveData;

public static partial class SaveSystem
{
    private const string SaveFolderName = "SaveData";
    private const string SaveFileName = "save.dat";
    private const int MaxBossRushTopTimes = 3;
    private const int BattleModeStageCount = BattleArenaLayout.Last;

    private static bool loaded;
    private static SaveData data;


    private static readonly PlayerAction[] controlActions =
    {
        PlayerAction.MoveUp,
        PlayerAction.MoveDown,
        PlayerAction.MoveLeft,
        PlayerAction.MoveRight,
        PlayerAction.Start,
        PlayerAction.ActionA,
        PlayerAction.ActionB,
        PlayerAction.ActionC,
        PlayerAction.ActionL,
        PlayerAction.ActionR,
        PlayerAction.Select,
        PlayerAction.ActionL2
    };

    public static SaveData Data
    {
        get
        {
            EnsureLoaded();
            return data;
        }
    }

    public static StageSlot ActiveSlot
    {
        get
        {
            EnsureLoaded();

            if (data.activeSlotIndex < 0 || data.activeSlotIndex >= data.slots.Count)
                return null;

            return data.slots[data.activeSlotIndex];
        }
    }

    public static string SaveDirectoryPath
    {
        get
        {
            // Explicit Development and CI smoke overrides isolate rendered players too.
            // Ordinary sessions without the override retain the usual save path.
#if SB6_PORTMASTER_FPS
            return Path.Combine(Application.persistentDataPath, "fps-saves");
#else
            string sandbox = Environment.GetEnvironmentVariable("SB6_SAVE_DIRECTORY");
            return (Application.isBatchMode || Debug.isDebugBuild) && !string.IsNullOrWhiteSpace(sandbox)
                ? Path.GetFullPath(sandbox) : Path.Combine(Application.persistentDataPath, SaveFolderName);
#endif
        }
    }
    public static string SaveFilePath => Path.Combine(SaveDirectoryPath, SaveFileName);

    public static void SetActiveSlot(int slotIndex)
    {
        EnsureLoaded();
        data.activeSlotIndex = Mathf.Clamp(slotIndex, 0, data.slots.Count - 1);
        Save();
    }

    public static StageSlot GetSlot(int slotIndex)
    {
        EnsureLoaded();

        if (slotIndex < 0 || slotIndex >= data.slots.Count)
            return null;

        return data.slots[slotIndex];
    }

    public static bool SlotExists(int slotIndex)
    {
        StageSlot slot = GetSlot(slotIndex);
        if (slot == null)
            return false;

        return slot.started;
    }

    public static NormalGameDifficulty GetActiveNormalGameDifficulty()
    {
        if (AdventureSession.Active) return AdventureSession.Difficulty;
        StageSlot slot = ActiveSlot;
        return slot != null && slot.started
            ? NormalizeNormalGameDifficulty(slot.difficulty)
            : NormalGameDifficulty.Normal;
    }

    public static void ResetSlot(int slotIndex, NormalGameDifficulty difficulty = NormalGameDifficulty.Normal)
    {
        StageSlot slot = GetSlot(slotIndex);
        if (slot == null)
            return;

        slot.started = true;
        slot.difficulty = (int)NormalizeNormalGameDifficulty((int)difficulty);
        slot.unlockedStages.Clear();
        slot.clearedStages.Clear();
        slot.normalClearedStages.Clear();
        slot.hardClearedStages.Clear();
        slot.hardcoreClearedStages.Clear();
        slot.perfectStages.Clear();
        slot.stageOrder.Clear();

        slot.unlockedStages.Add("Stage_1-1");

        Save();
    }

    public static void DeleteSlot(int slotIndex)
    {
        StageSlot slot = GetSlot(slotIndex);
        if (slot == null)
            return;

        slot.started = false;
        slot.difficulty = (int)NormalGameDifficulty.Normal;
        slot.unlockedStages.Clear();
        slot.clearedStages.Clear();
        slot.normalClearedStages.Clear();
        slot.hardClearedStages.Clear();
        slot.hardcoreClearedStages.Clear();
        slot.perfectStages.Clear();
        slot.stageOrder.Clear();

        Save();
    }

    public static void Reload()
    {
        if (HasOnlineCoopSettings) return;
        loaded = false;
        EnsureLoaded();
    }

    public static void Save()
    {
        if (HasOnlineCoopSettings) return;
        EnsureLoaded();

        try
        {
            EnsureDirectoryExists();
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(SaveFilePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveSystem] Save failed: {ex.Message}");
        }
    }

    public static void SaveControlsFromInputManager()
    {
        EnsureLoaded();

        var input = PlayerInputManager.Instance;
        if (input == null)
            return;

        EnsureControlProfiles(data);

        for (int i = 0; i < 6; i++)
        {
            int playerId = i + 1;
            var runtimeProfile = input.GetPlayer(playerId);
            if (runtimeProfile == null)
                continue;

            var savedProfile = data.controls[i];
            if (savedProfile == null)
            {
                savedProfile = new SavedPlayerControls();
                data.controls[i] = savedProfile;
            }

            savedProfile.playerId = playerId;
            savedProfile.active = GameSession.Instance != null
                ? GameSession.Instance.IsPlayerActive(playerId)
                : savedProfile.active;
            savedProfile.joyIndex = Mathf.Clamp(runtimeProfile.joyIndex, 1, 11);
            savedProfile.gamepadDeviceId = runtimeProfile.gamepadDeviceId;
            savedProfile.gamepadProduct = runtimeProfile.gamepadProduct ?? "";

            if (savedProfile.bindings == null)
                savedProfile.bindings = new List<SavedBinding>();
            else
                savedProfile.bindings.Clear();

            for (int a = 0; a < controlActions.Length; a++)
            {
                var action = controlActions[a];
                var binding = runtimeProfile.GetBinding(action);

                savedProfile.bindings.Add(new SavedBinding
                {
                    action = (int)action,
                    kind = (int)binding.kind,
                    key = (int)binding.key,
                    dpadDir = binding.dpadDir,
                    joyIndex = binding.joyIndex,
                    joyButton = binding.joyButton
                });
            }
        }

        Save();
    }

    public static void LoadControlsIntoInputManager()
    {
        EnsureLoaded();

        var input = PlayerInputManager.Instance;
        if (input == null)
            return;

        EnsureControlProfiles(data);

        for (int i = 0; i < 6; i++)
        {
            int playerId = i + 1;
            var runtimeProfile = input.GetPlayer(playerId);
            var savedProfile = data.controls[i];

            if (runtimeProfile == null || savedProfile == null)
                continue;

            runtimeProfile.ResetToDefault();

            runtimeProfile.joyIndex = Mathf.Clamp(savedProfile.joyIndex, 1, 11);
            runtimeProfile.gamepadDeviceId = savedProfile.gamepadDeviceId;
            runtimeProfile.gamepadProduct = savedProfile.gamepadProduct ?? "";

            if (savedProfile.bindings == null)
                continue;

            for (int b = 0; b < savedProfile.bindings.Count; b++)
            {
                var savedBinding = savedProfile.bindings[b];

                if (!Enum.IsDefined(typeof(PlayerAction), savedBinding.action))
                    continue;

                if (!Enum.IsDefined(typeof(BindKind), savedBinding.kind))
                    continue;

                var action = (PlayerAction)savedBinding.action;
                var kind = (BindKind)savedBinding.kind;

                Binding binding = kind switch
                {
                    BindKind.Key => Binding.FromKey((KeyCode)savedBinding.key),
                    BindKind.DPad => Binding.FromDpad(savedBinding.joyIndex, savedBinding.dpadDir),
                    BindKind.JoyButton => Binding.FromJoyButton(savedBinding.joyIndex, savedBinding.joyButton),
                    _ => runtimeProfile.GetBinding(action)
                };

                runtimeProfile.SetBinding(action, binding);
            }
        }

        LoadControlActivePlayersIntoGameSession();
    }

    public static List<float> GetBossRushTopTimes(BossRushDifficulty difficulty, bool hardBosses = false)
    {
        EnsureLoaded();

        BossRushDifficultyTimesSave entry = GetOrCreateBossRushTimesEntry(difficulty, hardBosses);
        return new List<float>(entry.topTimes);
    }

    public static void SetBossRushTopTimes(BossRushDifficulty difficulty, List<float> times, bool hardBosses = false)
    {
        EnsureLoaded();

        BossRushDifficultyTimesSave entry = GetOrCreateBossRushTimesEntry(difficulty, hardBosses);

        if (entry.topTimes == null)
            entry.topTimes = new List<float>();
        else
            entry.topTimes.Clear();

        if (times != null)
        {
            for (int i = 0; i < times.Count; i++)
            {
                float value = times[i];

                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                    continue;

                entry.topTimes.Add(value);
            }
        }

        entry.topTimes.Sort((a, b) => a.CompareTo(b));

        if (entry.topTimes.Count > MaxBossRushTopTimes)
            entry.topTimes.RemoveRange(MaxBossRushTopTimes, entry.topTimes.Count - MaxBossRushTopTimes);

        Save();
    }

    public static bool HasBossRushRecordedTime(BossRushDifficulty difficulty)
    {
        EnsureLoaded();

        BossRushDifficultyTimesSave entry = GetOrCreateBossRushTimesEntry(difficulty);
        return entry.topTimes != null && entry.topTimes.Count > 0;
    }

    public static BattleModeRules.MatchMode GetBattleModeMatchMode()
    {
        EnsureLoaded();
        return NormalizeBattleModeMatchMode(BattleData.battleModeMatchMode);
    }

    public static void SetBattleModeMatchMode(BattleModeRules.MatchMode matchMode)
    {
        EnsureLoaded();

        BattleModeRules.MatchMode normalized = NormalizeBattleModeMatchMode((int)matchMode);
        if (BattleData.battleModeMatchMode == (int)normalized)
            return;

        BattleData.battleModeMatchMode = (int)normalized;
        SaveBattleConfiguration();
    }

    public static BattleModePlayerControlMode[] GetBattleModePlayerControlModes()
    {
        EnsureLoaded();
        EnsureBattleModePlayerControlModes(BattleData);

        BattleModePlayerControlMode[] result = new BattleModePlayerControlMode[6];
        for (int i = 0; i < result.Length; i++)
            result[i] = NormalizeBattleModePlayerControlMode(BattleData.battleModePlayerControlModes[i]);

        return result;
    }

    public static void SetBattleModePlayerControlModes(IReadOnlyList<BattleModePlayerControlMode> modes)
    {
        EnsureLoaded();
        EnsureBattleModePlayerControlModes(BattleData);

        bool changed = false;
        for (int i = 0; i < BattleData.battleModePlayerControlModes.Length; i++)
        {
            BattleModePlayerControlMode mode = modes != null && i < modes.Count
                ? modes[i]
                : GetDefaultBattleModePlayerControlMode(i);

            mode = NormalizeBattleModePlayerControlMode((int)mode);
            int value = (int)mode;

            if (BattleData.battleModePlayerControlModes[i] == value)
                continue;

            BattleData.battleModePlayerControlModes[i] = value;
            changed = true;
        }

        if (changed)
            SaveBattleConfiguration();
    }

    public static void SetBattleModePlayerControlMode(int playerId, BattleModePlayerControlMode mode)
    {
        EnsureLoaded();
        EnsureBattleModePlayerControlModes(BattleData);

        playerId = Mathf.Clamp(playerId, 1, 6);
        int index = playerId - 1;

        mode = NormalizeBattleModePlayerControlMode((int)mode);

        if (BattleData.battleModePlayerControlModes[index] == (int)mode)
            return;

        BattleData.battleModePlayerControlModes[index] = (int)mode;
        SaveBattleConfiguration();
    }

    public static BattleModePlayerControlMode GetBattleModePlayerControlMode(int playerId)
    {
        if (AdventureSession.Active) return AdventureSession.IsBoss(playerId) ? BattleModePlayerControlMode.Com : BattleModePlayerControlMode.Man;
        EnsureLoaded();
        EnsureBattleModePlayerControlModes(BattleData);

        playerId = Mathf.Clamp(playerId, 1, 6);
        return NormalizeBattleModePlayerControlMode(BattleData.battleModePlayerControlModes[playerId - 1]);
    }

    public static BattleModeRules.TeamId[] GetBattleModePlayerTeams()
    {
        EnsureLoaded();
        EnsureBattleModePlayerTeams(BattleData);

        BattleModeRules.TeamId[] result = new BattleModeRules.TeamId[6];
        for (int i = 0; i < result.Length; i++)
            result[i] = NormalizeBattleModeTeamId(BattleData.battleModePlayerTeams[i]);

        return result;
    }

    public static void SetBattleModePlayerTeams(IReadOnlyList<BattleModeRules.TeamId> teams)
    {
        EnsureLoaded();
        EnsureBattleModePlayerTeams(BattleData);

        bool changed = false;
        for (int i = 0; i < BattleData.battleModePlayerTeams.Length; i++)
        {
            BattleModeRules.TeamId team = teams != null && i < teams.Count
                ? teams[i]
                : BattleModeRules.GetDefaultTeamForPlayer(i + 1);

            team = NormalizeBattleModeTeamId((int)team);
            int value = (int)team;

            if (BattleData.battleModePlayerTeams[i] == value)
                continue;

            BattleData.battleModePlayerTeams[i] = value;
            changed = true;
        }

        if (changed)
            SaveBattleConfiguration();
    }

    public static BattleModeComputerLevel GetBattleModeComputerLevel()
    {
        EnsureLoaded();
        return NormalizeBattleModeComputerLevel(BattleData.battleModeComputerLevel);
    }

    public static void SetBattleModeComputerLevel(BattleModeComputerLevel level)
    {
        EnsureLoaded();

        BattleModeComputerLevel normalized = NormalizeBattleModeComputerLevel((int)level);
        if (BattleData.battleModeComputerLevel == (int)normalized)
            return;

        BattleData.battleModeComputerLevel = (int)normalized;
        SaveBattleConfiguration();
    }

    public static int GetBattleModeBattlesToWin()
    {
        EnsureLoaded();
        return Mathf.Clamp(BattleData.battleModeBattlesToWin, 1, 5);
    }

    public static void SetBattleModeBattlesToWin(int battlesToWin)
    {
        EnsureLoaded();

        int normalized = Mathf.Clamp(battlesToWin, 1, 5);
        if (BattleData.battleModeBattlesToWin == normalized)
            return;

        BattleData.battleModeBattlesToWin = normalized;
        SaveBattleConfiguration();
    }

    public static BattleModeRules.RoundTimerMode GetBattleModeRoundTimerMode()
    {
        EnsureLoaded();
        return NormalizeBattleModeRoundTimerMode(BattleData.battleModeRoundTimerMode);
    }

    public static void SetBattleModeRoundTimerMode(BattleModeRules.RoundTimerMode timerMode)
    {
        EnsureLoaded();

        BattleModeRules.RoundTimerMode normalized = NormalizeBattleModeRoundTimerMode((int)timerMode);
        if (BattleData.battleModeRoundTimerMode == (int)normalized)
            return;

        BattleData.battleModeRoundTimerMode = (int)normalized;
        SaveBattleConfiguration();
    }

    public static BattleModeSuddenDeathSetting GetBattleModeSuddenDeathSetting()
    {
        EnsureLoaded();
        return NormalizeBattleModeSuddenDeathSetting(BattleData.battleModeSuddenDeath);
    }

    public static void SetBattleModeSuddenDeathSetting(BattleModeSuddenDeathSetting setting)
    {
        EnsureLoaded();

        BattleModeSuddenDeathSetting normalized = NormalizeBattleModeSuddenDeathSetting((int)setting);
        if (BattleData.battleModeSuddenDeath == (int)normalized)
            return;

        BattleData.battleModeSuddenDeath = (int)normalized;
        SaveBattleConfiguration();
    }

    public static bool GetBattleModeRevengeBomberEnabled()
    {
        EnsureLoaded();
        return BattleData.battleModeRevengeBomber;
    }

    public static void SetBattleModeRevengeBomberEnabled(bool enabled)
    {
        EnsureLoaded();

        if (BattleData.battleModeRevengeBomber == enabled)
            return;

        BattleData.battleModeRevengeBomber = enabled;
        SaveBattleConfiguration();
    }

    // 0: no, 1: yes, 2: randomly decide once per round.
    public static int GetBattleModeShufflePlayers()
    {
        EnsureLoaded();
        return Mathf.Clamp(BattleData.battleModeShufflePlayers, 0, 2);
    }

    public static void SetBattleModeShufflePlayers(int setting)
    {
        EnsureLoaded();
        setting = Mathf.Clamp(setting, 0, 2);
        if (BattleData.battleModeShufflePlayers == setting) return;
        BattleData.battleModeShufflePlayers = setting;
        SaveBattleConfiguration();
    }

    // Domino: a kicked bomb that hits a resting bomb stops and the hit bomb rolls on in the same direction.
    public static bool GetBattleModeDomino()
    {
        EnsureLoaded();
        return BattleData.battleModeDomino;
    }

    public static void SetBattleModeDomino(bool enabled)
    {
        EnsureLoaded();
        if (BattleData.battleModeDomino == enabled) return;
        BattleData.battleModeDomino = enabled;
        SaveBattleConfiguration();
    }

    public const int MinBattleModeThrowRange = 1, MaxBattleModeThrowRange = 5, DefaultBattleModeThrowRange = 3;

    // Tiles a bomb thrown with the Power Glove flies in Battle Mode.
    public static int GetBattleModeThrowRange()
    {
        EnsureLoaded();
        return NormalizeBattleModeThrowRange(BattleData.battleModeThrowRange);
    }

    public static void SetBattleModeThrowRange(int tiles)
    {
        EnsureLoaded();
        tiles = NormalizeBattleModeThrowRange(tiles);
        if (BattleData.battleModeThrowRange == tiles) return;
        BattleData.battleModeThrowRange = tiles;
        SaveBattleConfiguration();
    }

    static int NormalizeBattleModeThrowRange(int tiles) =>
        tiles < MinBattleModeThrowRange || tiles > MaxBattleModeThrowRange ? DefaultBattleModeThrowRange : tiles;

    public static int GetBattleModeStageIndex()
    {
        EnsureLoaded();
        if (BattleData.battleModeStageIndex == BattleArenaLayout.CustomStage && !string.IsNullOrEmpty(BattleData.battleCustomStage))
            return BattleArenaLayout.CustomStage;
        int stageIndex = Mathf.Clamp(BattleData.battleModeStageIndex, 1, BattleModeStageCount);
        if (!IsBattleModeStageUnlocked(stageIndex))
            stageIndex = 1;

        return stageIndex;
    }

    public static void SetBattleModeStageIndex(int stageIndex, int variant = 0)
    {
        EnsureLoaded();
        if (stageIndex == BattleArenaLayout.CustomStage && SelectCustomStage(variant)) return;

        int normalized = Mathf.Clamp(stageIndex, 1, BattleModeStageCount);
        if (!IsBattleModeStageUnlocked(normalized))
            normalized = 1;

        variant = normalized == stageIndex && BattleArenaLayout.HasVariants(normalized) && variant >= 0 && variant < BattleArenaLayout.Count ? variant : 0;
        if (BattleData.battleModeStageIndex == normalized && BattleData.battleVariant == variant)
            return;

        BattleData.battleModeStageIndex = normalized;
        BattleData.battleVariant = variant;
        SaveBattleConfiguration();
    }

    public static bool IsBattleModeStageUnlocked(int stageIndex)
    {
        EnsureLoaded();

        if (stageIndex == BattleArenaLayout.CustomStage) return true;
        int normalized = Mathf.Clamp(stageIndex, 1, BattleModeStageCount);
        return normalized switch
        {
            11 => data.battleModeStage11Unlocked,
            12 => data.battleModeStage12Unlocked,
            13 => data.battleModeStage13Unlocked,
            14 => data.battleModeStage14Unlocked,
            15 => data.battleModeStage15Unlocked,
            _ => true
        };
    }

    public static bool HasBattleModeManStageWin(int stageIndex)
    {
        EnsureLoaded();
        EnsureBattleModeManStageWins(data);

        int normalized = Mathf.Clamp(stageIndex, 1, BattleModeStageCount);
        return data.battleModeManStageWins[normalized - 1];
    }

    public static int GetBattleModeManStageWinCount(int maxStageIndex = BattleModeStageCount)
    {
        EnsureLoaded();
        EnsureBattleModeManStageWins(data);

        int max = Mathf.Clamp(maxStageIndex, 1, BattleModeStageCount);
        int count = 0;
        for (int i = 0; i < max; i++)
        {
            if (data.battleModeManStageWins[i])
                count++;
        }

        return count;
    }

    public static bool RecordBattleModeManStageWin(int stageIndex)
    {
        EnsureLoaded();
        EnsureBattleModeManStageWins(data);
        // A stage made at home earns no rewards.
        if (stageIndex == BattleArenaLayout.CustomStage) return false;

        int normalized = Mathf.Clamp(stageIndex, 1, BattleModeStageCount);
        int index = normalized - 1;
        if (data.battleModeManStageWins[index])
            return false;

        data.battleModeManStageWins[index] = true;
        Save();
        return true;
    }

    public static int GetBattleModeMusicSelectionMask()
    {
        EnsureLoaded();
        return NormalizeBattleModeMusicSelectionMask(BattleData.battleModeMusicSelectionMask);
    }

    public static void SetBattleModeMusicSelectionMask(int selectionMask)
    {
        EnsureLoaded();

        int normalized = NormalizeBattleModeMusicSelectionMask(selectionMask);
        if (BattleData.battleModeMusicSelectionMask == normalized)
            return;

        BattleData.battleModeMusicSelectionMask = normalized;
        SaveBattleConfiguration();
    }

    public static BattleModeHandicapSave GetBattleModeHandicapForStage(int stageIndex)
    {
        EnsureLoaded();
        EnsureBattleModeHandicapProfiles(BattleData);

        BattleModeHandicapSave source = GetBattleModeHandicapProfile(BattleData, stageIndex);
        return CloneBattleModeHandicap(source, GetBattleModeHandicapProfileKind(stageIndex));
    }

    public static BattleModeHandicapSave GetDefaultBattleModeHandicapForStage(int stageIndex)
    {
        BattleModeHandicapProfileKind kind = GetBattleModeHandicapProfileKind(stageIndex);
        BattleModeHandicapSave result = NormalizeBattleModeHandicap(null, kind);
        if (kind == BattleModeHandicapProfileKind.PowerZone)
            ApplyPowerZoneDefaultHandicap(result);
        if (kind == BattleModeHandicapProfileKind.Stage6)
            ApplyStage6DefaultHandicap(result);

        return result;
    }

    public static void SetBattleModeHandicapForStage(int stageIndex, BattleModeHandicapSave handicap)
    {
        EnsureLoaded();
        EnsureBattleModeHandicapProfiles(BattleData);

        BattleModeHandicapProfileKind kind = GetBattleModeHandicapProfileKind(stageIndex);
        BattleModeHandicapSave normalized = CloneBattleModeHandicap(handicap, kind);

        switch (kind)
        {
            case BattleModeHandicapProfileKind.PowerZone:
                BattleData.battleModeHandicapPowerZone = normalized;
                BattleData.battleModeHandicapPowerZoneInitialized = true;
                break;
            case BattleModeHandicapProfileKind.Stage6:
                BattleData.battleModeHandicapStage6 = normalized;
                BattleData.battleModeHandicapStage6Initialized = true;
                break;
            default:
                BattleData.battleModeHandicapGeneric = normalized;
                break;
        }

        SaveBattleConfiguration();
    }

    private static void NormalizeBattleModeRandomEggRange(int[] amounts)
    {
        if (amounts == null)
            return;

        int minIndex = GetBattleModeHiddenDropEntryIndex(GameManager.BattleModeHiddenDropEntryKind.RandomEggsMin);
        int maxIndex = GetBattleModeHiddenDropEntryIndex(GameManager.BattleModeHiddenDropEntryKind.RandomEggsMax);

        if (minIndex < 0 || maxIndex < 0)
            return;

        if (minIndex >= amounts.Length || maxIndex >= amounts.Length)
            return;

        amounts[minIndex] = Mathf.Clamp(amounts[minIndex], 0, 99);
        amounts[maxIndex] = Mathf.Clamp(amounts[maxIndex], 0, 99);

        if (amounts[maxIndex] < amounts[minIndex])
            amounts[maxIndex] = amounts[minIndex];
    }

    private static int GetBattleModeHiddenDropEntryIndex(GameManager.BattleModeHiddenDropEntryKind kind)
    {
        for (int i = 0; i < GameManager.BattleModeHiddenDropEntries.Length; i++)
        {
            if (GameManager.BattleModeHiddenDropEntries[i].Kind == kind)
                return i;
        }

        return -1;
    }

    public static float GetBossRushUnlockTargetTime(BossRushDifficulty difficulty)
    {
        EnsureLoaded();

        BossRushDifficultyTimesSave entry = GetOrCreateBossRushTimesEntry(difficulty);
        return entry.targetUnlockTime;
    }

    public static bool IsNightmareUnlocked()
    {
        EnsureLoaded();
        return data.nightmareUnlocked;
    }

    public static bool UnlockNightmare()
    {
        EnsureLoaded();

        if (data.nightmareUnlocked)
            return false;

        data.nightmareUnlocked = true;
        Save();
        return true;
    }

    public static bool IsHardcoreUnlocked()
    {
        EnsureLoaded();
        return data.hardcoreUnlocked;
    }

    public static bool UnlockHardcore()
    {
        EnsureLoaded();

        if (data.hardcoreUnlocked)
            return false;

        data.hardcoreUnlocked = true;
        Save();
        return true;
    }

    public static SavedVideoSettings GetVideoSettings()
    {
        EnsureLoaded();

        data.videoSettings ??= new SavedVideoSettings();
        data.videoSettings.NormalizeScreenFilter();

        return data.videoSettings;
    }

    public static void SetVideoFilter(int screenFilter, int intensity)
    {
        SavedVideoSettings settings = GetVideoSettings();
        settings.screenFilter = screenFilter;
        settings.filterIntensity = intensity;
        settings.NormalizeScreenFilter();
        Save();
    }

    public static void SetVideoPresentation(int displayMode, int background)
    {
        SavedVideoSettings settings = GetVideoSettings();
        settings.displayMode = Mathf.Clamp(displayMode, 0, 2);
        settings.background = Mathf.Clamp(background, 0, 10);
        Save();
    }

    public static GameLanguage GetLanguage()
    {
        EnsureLoaded();
        return NormalizeLanguage(data.language);
    }

    public static void SetLanguage(GameLanguage language)
    {
        EnsureLoaded();
        data.language = (int)NormalizeLanguage((int)language);
        Save();
    }

    public static void SetVideoSettings(bool fullscreen, int windowSizeMultiplier)
    {
        EnsureLoaded();

        data.videoSettings ??= new SavedVideoSettings();

        data.videoSettings.fullscreen = fullscreen;
        data.videoSettings.windowSizeMultiplier = Mathf.Max(1, windowSizeMultiplier);

        Save();
    }

    public static SavedTouchControls GetTouchControls()
    {
        EnsureLoaded();
        data.touchControls ??= new SavedTouchControls();
        return data.touchControls;
    }

    public static void SaveTouchControls()
    {
        GetTouchControls().Normalize();
        Save();
        MobileControlsRoot.Instance?.RefreshVisibilityFromSavedPreference();
    }

    public static bool GetMobileTouchButtonsVisible()
    {
        EnsureLoaded();

        data.videoSettings ??= new SavedVideoSettings();

        return data.videoSettings.mobileTouchButtonsVisible;
    }

    public static void SetMobileTouchButtonsVisible(bool visible)
    {
        EnsureLoaded();

        data.videoSettings ??= new SavedVideoSettings();

        if (data.videoSettings.mobileTouchButtonsVisible == visible)
            return;

        data.videoSettings.mobileTouchButtonsVisible = visible;
        data.videoSettings.mobileTouchButtonsVisibilityInitialized = true;
        Save();
    }

    private static BossRushDifficultyTimesSave GetOrCreateBossRushTimesEntry(BossRushDifficulty difficulty, bool hardBosses = false)
    {
        EnsureLoaded();

        if (data.bossRushTimes == null)
            data.bossRushTimes = new List<BossRushDifficultyTimesSave>();

        for (int i = 0; i < data.bossRushTimes.Count; i++)
        {
            BossRushDifficultyTimesSave current = data.bossRushTimes[i];
            if (current == null)
                continue;

            if (current.difficulty == (int)difficulty && current.hardBosses == hardBosses)
            {
                if (current.topTimes == null)
                    current.topTimes = new List<float>();

                NormalizeBossRushTimesList(current.topTimes);
                current.targetUnlockTime = NormalizeBossRushUnlockTargetTime(current.targetUnlockTime, difficulty);
                return current;
            }
        }

        BossRushDifficultyTimesSave created = new BossRushDifficultyTimesSave
        {
            difficulty = (int)difficulty,
            hardBosses = hardBosses,
            topTimes = new List<float>(),
            targetUnlockTime = GetDefaultBossRushUnlockTargetTime(difficulty)
        };

        data.bossRushTimes.Add(created);
        return created;
    }

    private static void EnsureLoaded()
    {
        if (loaded)
            return;

        loaded = true;

        if (!File.Exists(SaveFilePath))
        {
            data = CreateDefaultData();
            Save();
            return;
        }

        try
        {
            string json = File.ReadAllText(SaveFilePath);
            data = JsonUtility.FromJson<SaveData>(json);

            if (data == null)
                data = CreateDefaultData();

            NormalizeData(data);
            Save();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveSystem] Load failed: {ex.Message}");
            data = CreateDefaultData();
            Save();
        }
    }

    private static SaveData CreateDefaultData()
    {
        SaveData d = new SaveData();
        d.videoSettings.mobileTouchButtonsVisible = !MobileControlsAutoBootstrap.IsPortMaster;
        NormalizeData(d);
        return d;
    }

    private static void NormalizeData(SaveData d) => NormalizeProfile(d, roomSelections: false);

    private static void NormalizeProfile(SaveData d, bool roomSelections)
    {
        if (d == null)
            return;

        if (d.unlockedSkins == null)
            d.unlockedSkins = new List<string>();

        d.touchControls ??= new SavedTouchControls();
        d.touchControls.Normalize();

        bool migrateLegacySkinIds = HasLegacySkinNames(d.unlockedSkins);
        MigrateLegacySkinNames(d.unlockedSkins);

        if (d.slots == null)
            d.slots = new List<StageSlot>();

        while (d.slots.Count < 3)
            d.slots.Add(new StageSlot());

        if (d.slots.Count > 3)
            d.slots.RemoveRange(3, d.slots.Count - 3);

        for (int i = 0; i < d.slots.Count; i++)
        {
            if (d.slots[i] == null)
                d.slots[i] = new StageSlot();

            if (d.slots[i].unlockedStages == null)
                d.slots[i].unlockedStages = new List<string>();

            if (d.slots[i].clearedStages == null)
                d.slots[i].clearedStages = new List<string>();

            if (d.slots[i].normalClearedStages == null)
                d.slots[i].normalClearedStages = new List<string>();

            if (d.slots[i].hardClearedStages == null)
                d.slots[i].hardClearedStages = new List<string>();

            if (d.slots[i].hardcoreClearedStages == null)
                d.slots[i].hardcoreClearedStages = new List<string>();

            if (d.slots[i].perfectStages == null)
                d.slots[i].perfectStages = new List<string>();

            if (d.slots[i].stageOrder == null)
                d.slots[i].stageOrder = new List<string>();

            d.slots[i].difficulty = (int)NormalizeNormalGameDifficulty(d.slots[i].difficulty);

            if (d.slots[i].unlockedStages.Count == 0)
                d.slots[i].unlockedStages.Add("Stage_1-1");
        }

        EnsureControlProfiles(d);
        EnsureBossRushTimes(d);

        d.unlockedCharacters ??= new List<string>();
        if (!d.characterUnlocksMigrated)
            MigrateCharacterUnlocks(d);
        // Rewards added after that migration also count for what was already done.
        if (!d.unlockedCharacters.Contains("GrampaBomber") && d.bossRushTimes.Exists(entry =>
                entry?.topTimes is { Count: > 0 } && entry.difficulty == (int)BossRushDifficulty.EASY))
            d.unlockedCharacters.Add("GrampaBomber");
        if (!d.unlockedCharacters.Contains("BonsaberBomber") && d.endless != null && Mathf.Max(d.endless.solo, d.endless.team) >= PersonalAchievementEvent.BonsaberRound)
            d.unlockedCharacters.Add("BonsaberBomber");

        NormalizeSelectedCharacter(d, roomSelections, ref d.player1SelectedCharacter);
        NormalizeSelectedCharacter(d, roomSelections, ref d.player2SelectedCharacter);
        NormalizeSelectedCharacter(d, roomSelections, ref d.player3SelectedCharacter);
        NormalizeSelectedCharacter(d, roomSelections, ref d.player4SelectedCharacter);
        NormalizeSelectedCharacter(d, roomSelections, ref d.player5SelectedCharacter);
        NormalizeSelectedCharacter(d, roomSelections, ref d.player6SelectedCharacter);

        if (migrateLegacySkinIds)
        {
            MigrateLegacySelectedSkinId(ref d.player1SelectedSkin);
            MigrateLegacySelectedSkinId(ref d.player2SelectedSkin);
            MigrateLegacySelectedSkinId(ref d.player3SelectedSkin);
            MigrateLegacySelectedSkinId(ref d.player4SelectedSkin);
            MigrateLegacySelectedSkinId(ref d.player5SelectedSkin);
            MigrateLegacySelectedSkinId(ref d.player6SelectedSkin);
        }

        NormalizeSelectedSkin(ref d.player1SelectedSkin, d.player1SelectedCharacter, BomberSkin.Palette1);
        NormalizeSelectedSkin(ref d.player2SelectedSkin, d.player2SelectedCharacter, BomberSkin.Palette2);
        NormalizeSelectedSkin(ref d.player3SelectedSkin, d.player3SelectedCharacter, BomberSkin.Palette3);
        NormalizeSelectedSkin(ref d.player4SelectedSkin, d.player4SelectedCharacter, BomberSkin.Palette4);
        NormalizeSelectedSkin(ref d.player5SelectedSkin, d.player5SelectedCharacter, BomberSkin.Palette5);
        NormalizeSelectedSkin(ref d.player6SelectedSkin, d.player6SelectedCharacter, BomberSkin.Palette17);

        if (d.activeSlotIndex < -1 || d.activeSlotIndex >= d.slots.Count)
            d.activeSlotIndex = -1;

        d.language = (int)NormalizeLanguage(d.language);

        d.videoSettings ??= new SavedVideoSettings();
        d.videoSettings.NormalizeScreenFilter();
        EnsureBattleModeItemAmounts(d, GameManager.GetDefaultBattleModeHiddenItemAmounts());
        EnsureBattleModeLouieAmounts(d, GameManager.GetDefaultBattleModeLouieAmounts());
        EnsureBattleModeHandicapProfiles(d);

        if (d.videoSettings.windowSizeMultiplier < 1)
            d.videoSettings.windowSizeMultiplier = 4;

        if (!d.videoSettings.mobileTouchButtonsVisibilityInitialized)
        {
            d.videoSettings.mobileTouchButtonsVisible = !MobileControlsAutoBootstrap.IsPortMaster;
            d.videoSettings.mobileTouchButtonsVisibilityInitialized = true;
        }

        d.battleModeMatchMode = (int)NormalizeBattleModeMatchMode(d.battleModeMatchMode);
        d.battleModeComputerLevel = (int)NormalizeBattleModeComputerLevel(d.battleModeComputerLevel);
        d.battleModeBattlesToWin = Mathf.Clamp(d.battleModeBattlesToWin, 1, 5);
        d.battleModeRoundTimerMode = (int)NormalizeBattleModeRoundTimerMode(d.battleModeRoundTimerMode);
        d.battleModeSuddenDeath = (int)NormalizeBattleModeSuddenDeathSetting(d.battleModeSuddenDeath);
        d.battleModeShufflePlayers = Mathf.Clamp(d.battleModeShufflePlayers, 0, 2);
        d.battleModeThrowRange = NormalizeBattleModeThrowRange(d.battleModeThrowRange);
        NormalizeCustomStages(d);
        NormalizeAdventures(d);
        NormalizePicks(d);
        // The stages of the player were number 22 and then 24 before they moved to the front.
        if (d.battleModeStageIndex == 24 || d.battleModeManStageWins is { Length: 21 } && d.battleModeStageIndex == 22) d.battleModeStageIndex = BattleArenaLayout.CustomStage;
        bool custom = d.battleModeStageIndex == BattleArenaLayout.CustomStage && (d.customStages.Count > 0 || d.communityPicks.Exists(pick => pick.kind == CommunityStage.Battle));
        if (!custom) d.battleModeStageIndex = Mathf.Clamp(d.battleModeStageIndex, 1, BattleModeStageCount);
        d.battleModeMusicSelectionMask = NormalizeBattleModeMusicSelectionMask(d.battleModeMusicSelectionMask);
        EnsureBattleModePlayerControlModes(d);
        EnsureBattleModePlayerTeams(d);
        EnsureBattleModeManStageWins(d);
        NormalizeBattleModeStageUnlocks(d);
    }

    private static GameLanguage NormalizeLanguage(int language)
    {
        return Enum.IsDefined(typeof(GameLanguage), language)
            ? (GameLanguage)language
            : GameLanguage.English;
    }

    private static void MigrateCharacterUnlocks(SaveData d)
    {
        void Grant(string name)
        {
            if (!d.unlockedCharacters.Contains(name))
                d.unlockedCharacters.Add(name);
        }

        // Some demo versions granted every palette on load, including reward colors.
        bool allPalettesGranted = Array.TrueForAll(BomberSkinResourceCatalog.BombermanSkins,
            skin => d.unlockedSkins.Contains(skin.ToString()));
        if (!allPalettesGranted)
        {
            if (d.unlockedSkins.Contains("Palette9")) Grant("TinyBomber");
            if (d.unlockedSkins.Contains("Palette6")) { Grant("KamikazeBomber"); d.hardcoreUnlocked = true; }
            if (d.unlockedSkins.Contains("Palette19")) Grant("CossackBomber");
            if (d.unlockedSkins.Contains("Palette21")) Grant("BigBomber");
            if (d.unlockedSkins.Contains("Palette8")) Grant("Bookworm");
            if (d.unlockedSkins.Contains("Palette13") || d.unlockedCharacters.Contains("KamikazeBomber") ||
                d.unlockedCharacters.Contains("CossackBomber")) Grant("MinerBomber");
        }

        if (d.bossRushUnlocked) Grant("MinerBomber");
        foreach (var slot in d.slots)
        {
            if (slot.hardClearedStages.Contains("Stage_1-6")) Grant("MechaBomber");
            if (StageUnlockProgress.HasCompletedCampaign(slot.hardClearedStages))
            {
                Grant("KamikazeBomber");
                Grant("MinerBomber");
            }
            if (StageUnlockProgress.HasCompletedCampaign(slot.hardcoreClearedStages))
            {
                Grant("CossackBomber");
                Grant("MinerBomber");
            }
        }
        foreach (var entry in d.bossRushTimes)
        {
            if (entry?.topTimes == null || entry.topTimes.Count == 0) continue;
            if (entry.difficulty == (int)BossRushDifficulty.NIGHTMARE) Grant("BigBomber");
            if (entry.difficulty == (int)BossRushDifficulty.HARD && entry.topTimes[0] <= entry.targetUnlockTime)
                Grant("Bookworm");
        }
        d.characterUnlocksMigrated = true;
    }

    private static void NormalizeSelectedCharacter(SaveData d, bool roomSelections, ref int character)
    {
        if (!BomberSkinResourceCatalog.IsAvailableCharacter((BomberCharacter)character) ||
            (!roomSelections && !UnlockProgress.IsCharacterUnlocked((BomberCharacter)character, d)))
            character = (int)BomberCharacter.Bomberman;
    }

    private static void NormalizeSelectedSkin(ref int skin, int character, BomberSkin defaultSkin)
    {
        BomberCharacter selectedCharacter = (BomberCharacter)character;

        if (!Enum.IsDefined(typeof(BomberSkin), skin) &&
            !BomberSkinResourceCatalog.IsGeneratedSkin(selectedCharacter, (BomberSkin)skin))
            skin = (int)defaultSkin;

        skin = (int)BomberSkinResourceCatalog.NormalizeGeneratedSkin(
            selectedCharacter,
            (BomberSkin)skin);
    }

    private static void MigrateLegacySkinNames(List<string> skins)
    {
        if (skins == null)
            return;

        for (int i = 0; i < skins.Count; i++)
        {
            if (TryGetPaletteNameForLegacySkin(skins[i], out string paletteName))
                skins[i] = paletteName;
        }
    }

    private static bool HasLegacySkinNames(List<string> skins)
    {
        if (skins == null)
            return false;

        for (int i = 0; i < skins.Count; i++)
        {
            if (TryGetPaletteNameForLegacySkin(skins[i], out _))
                return true;
        }

        return false;
    }

    private static void MigrateLegacySelectedSkinId(ref int skin)
    {
        skin = skin switch
        {
            0 => (int)BomberSkin.Palette20,
            1 => (int)BomberSkin.Palette1,
            2 => (int)BomberSkin.Palette9,
            3 => (int)BomberSkin.Palette2,
            4 => (int)BomberSkin.Palette3,
            5 => (int)BomberSkin.Palette13,
            6 => (int)BomberSkin.Palette17,
            8 => (int)BomberSkin.Palette5,
            9 => (int)BomberSkin.Palette14,
            10 => (int)BomberSkin.Palette15,
            11 => (int)BomberSkin.Palette4,
            12 => (int)BomberSkin.Palette12,
            13 => (int)BomberSkin.Palette6,
            14 => (int)BomberSkin.Palette8,
            15 => (int)BomberSkin.Palette7,
            16 => (int)BomberSkin.Palette10,
            17 => (int)BomberSkin.Palette11,
            18 => (int)BomberSkin.Palette21,
            19 => (int)BomberSkin.Palette19,
            20 => (int)BomberSkin.Palette16,
            21 => (int)BomberSkin.Palette18,
            22 => (int)BomberSkin.Palette22,
            23 => (int)BomberSkin.Palette23,
            24 => (int)BomberSkin.Palette24,
            25 => (int)BomberSkin.Palette25,
            _ => skin
        };
    }

    private static bool TryGetPaletteNameForLegacySkin(string legacyName, out string paletteName)
    {
        BomberSkin skin = legacyName switch
        {
            "White" => BomberSkin.Palette1,
            "Black" => BomberSkin.Palette2,
            "Red" => BomberSkin.Palette3,
            "Blue" => BomberSkin.Palette4,
            "Green" => BomberSkin.Palette5,
            "Purple" => BomberSkin.Palette6,
            "Pink" => BomberSkin.Palette7,
            "Magenta" => BomberSkin.Palette8,
            "Gray" => BomberSkin.Palette9,
            "Brown" => BomberSkin.Palette10,
            "DarkGreen" => BomberSkin.Palette11,
            "DarkBlue" => BomberSkin.Palette12,
            "Orange" => BomberSkin.Palette13,
            "Cyan" => BomberSkin.Palette14,
            "Aqua" => BomberSkin.Palette15,
            "DarkPurple" => BomberSkin.Palette16,
            "Yellow" => BomberSkin.Palette17,
            "NeonGreen" => BomberSkin.Palette18,
            "Gold" => BomberSkin.Palette19,
            "Golden" => BomberSkin.Palette20,
            "Nightmare" => BomberSkin.Palette21,
            "Alternative1" => BomberSkin.Palette22,
            "Alternative2" => BomberSkin.Palette23,
            "Alternative3" => BomberSkin.Palette24,
            "Alternative4" => BomberSkin.Palette25,
            _ => default
        };

        if (skin == default)
        {
            paletteName = null;
            return false;
        }

        paletteName = skin.ToString();
        return true;
    }

    private static void NormalizeBattleModeStageUnlocks(SaveData d)
    {
        if (d.battleModeStage11Unlocked)
            d.battleModeManStageWins[9] = true;

        if (d.battleModeManStageWins[9])
            d.battleModeStage11Unlocked = true;

        if (d.battleModeManStageWins[6] && d.battleModeManStageWins[8])
            d.battleModeStage12Unlocked = true;

        if (CountBattleModeManStageWins(d, BattleModeStageCount) >= 1)
            d.battleModeStage13Unlocked = true;

        if (CountBattleModeManStageWins(d, BattleModeStageCount) >= 7)
            d.battleModeStage14Unlocked = true;

        if (CountBattleModeManStageWins(d, 14) >= 14)
            d.battleModeStage15Unlocked = true;
    }

    private static int CountBattleModeManStageWins(SaveData d, int maxStageIndex)
    {
        EnsureBattleModeManStageWins(d);

        int max = Mathf.Clamp(maxStageIndex, 1, BattleModeStageCount);
        int count = 0;
        for (int i = 0; i < max; i++)
        {
            if (d.battleModeManStageWins[i])
                count++;
        }

        return count;
    }

    private static void EnsureBattleModeManStageWins(SaveData d)
    {
        if (d.battleModeManStageWins == null || d.battleModeManStageWins.Length != BattleModeStageCount)
        {
            bool[] normalized = new bool[BattleModeStageCount];
            if (d.battleModeManStageWins != null)
            {
                int copy = Mathf.Min(d.battleModeManStageWins.Length, normalized.Length);
                for (int i = 0; i < copy; i++)
                    normalized[i] = d.battleModeManStageWins[i];
            }

            d.battleModeManStageWins = normalized;
        }
    }

    private static BattleModeRules.MatchMode NormalizeBattleModeMatchMode(int matchMode)
    {
        if (Enum.IsDefined(typeof(BattleModeRules.MatchMode), matchMode))
            return (BattleModeRules.MatchMode)matchMode;

        return BattleModeRules.MatchMode.SingleMatch;
    }

    private static BattleModeComputerLevel NormalizeBattleModeComputerLevel(int level)
    {
        if (Enum.IsDefined(typeof(BattleModeComputerLevel), level))
            return (BattleModeComputerLevel)level;

        return BattleModeComputerLevel.Normal;
    }

    private static BattleModeRules.RoundTimerMode NormalizeBattleModeRoundTimerMode(int timerMode)
    {
        if (timerMode >= (int)BattleModeRules.RoundTimerMode.OneMinute &&
            timerMode <= (int)BattleModeRules.RoundTimerMode.Infinite)
        {
            return (BattleModeRules.RoundTimerMode)timerMode;
        }

        return BattleModeRules.RoundTimerMode.TwoMinutes;
    }

    private static BattleModeSuddenDeathSetting NormalizeBattleModeSuddenDeathSetting(int setting)
    {
        if (Enum.IsDefined(typeof(BattleModeSuddenDeathSetting), setting))
            return (BattleModeSuddenDeathSetting)setting;

        return BattleModeSuddenDeathSetting.Random;
    }

    private static int NormalizeBattleModeMusicSelectionMask(int mask)
    {
        int validMask = 0;
        foreach (BattleModeRules.BattleMusicSelection selection in Enum.GetValues(typeof(BattleModeRules.BattleMusicSelection)))
        {
            if (selection == BattleModeRules.BattleMusicSelection.Random)
                continue;

            int bit = 1 << ((int)selection - 1);
            validMask |= bit;
        }

        int normalized = mask & validMask;
        return normalized;
    }

    private static void EnsureBattleModePlayerControlModes(SaveData d)
    {
        if (d == null)
            return;

        if (d.battleModePlayerControlModes == null || d.battleModePlayerControlModes.Length != 6)
        {
            int[] previous = d.battleModePlayerControlModes;
            d.battleModePlayerControlModes = new int[6];

            for (int i = 0; i < d.battleModePlayerControlModes.Length; i++)
            {
                d.battleModePlayerControlModes[i] = previous != null && i < previous.Length
                    ? previous[i]
                    : (int)GetDefaultBattleModePlayerControlMode(i);
            }
        }

        for (int i = 0; i < d.battleModePlayerControlModes.Length; i++)
        {
            d.battleModePlayerControlModes[i] =
                (int)NormalizeBattleModePlayerControlMode(d.battleModePlayerControlModes[i]);
        }
    }

    private static BattleModePlayerControlMode NormalizeBattleModePlayerControlMode(int mode)
    {
        if (mode == (int)BattleModePlayerControlMode.Man ||
            mode == (int)BattleModePlayerControlMode.Com)
            return (BattleModePlayerControlMode)mode;

        return BattleModePlayerControlMode.Off;
    }

    private static BattleModePlayerControlMode GetDefaultBattleModePlayerControlMode(int playerIndex)
    {
        return playerIndex == 0
            ? BattleModePlayerControlMode.Man
            : BattleModePlayerControlMode.Com;
    }

    private static void EnsureBattleModePlayerTeams(SaveData d)
    {
        if (d == null)
            return;

        if (d.battleModePlayerTeams == null || d.battleModePlayerTeams.Length != 6)
        {
            int[] previous = d.battleModePlayerTeams;
            d.battleModePlayerTeams = new int[6];

            for (int i = 0; i < d.battleModePlayerTeams.Length; i++)
            {
                d.battleModePlayerTeams[i] = previous != null && i < previous.Length
                    ? previous[i]
                    : (int)BattleModeRules.GetDefaultTeamForPlayer(i + 1);
            }
        }

        for (int i = 0; i < d.battleModePlayerTeams.Length; i++)
            d.battleModePlayerTeams[i] = (int)NormalizeBattleModeTeamId(d.battleModePlayerTeams[i]);
    }

    private static BattleModeRules.TeamId NormalizeBattleModeTeamId(int team)
    {
        if (Enum.IsDefined(typeof(BattleModeRules.TeamId), team))
            return (BattleModeRules.TeamId)team;

        return BattleModeRules.TeamId.Blue;
    }

    private static void EnsureControlProfiles(SaveData d)
    {
        d.controls ??= new List<SavedPlayerControls>();

        while (d.controls.Count < 6)
        {
            int playerId = d.controls.Count + 1;
            d.controls.Add(new SavedPlayerControls
            {
                playerId = playerId,
                active = playerId == 1
            });
        }

        if (d.controls.Count > 6)
            d.controls.RemoveRange(6, d.controls.Count - 6);

        bool hasAnyActive = false;

        for (int i = 0; i < d.controls.Count; i++)
        {
            if (d.controls[i] == null)
            {
                d.controls[i] = new SavedPlayerControls
                {
                    playerId = i + 1,
                    active = i == 0
                };
            }

            d.controls[i].playerId = i + 1;

            if (d.controls[i].joyIndex < 1)
                d.controls[i].joyIndex = 1;

            if (d.controls[i].bindings == null)
                d.controls[i].bindings = new List<SavedBinding>();

            if (d.controls[i].active)
                hasAnyActive = true;
        }

        if (!hasAnyActive && d.controls.Count > 0)
            d.controls[0].active = true;
    }

    private static void EnsureBossRushTimes(SaveData d)
    {
        if (d.bossRushTimes == null)
            d.bossRushTimes = new List<BossRushDifficultyTimesSave>();

        for (int i = d.bossRushTimes.Count - 1; i >= 0; i--)
        {
            if (d.bossRushTimes[i] == null)
                d.bossRushTimes.RemoveAt(i);
        }

        foreach (BossRushDifficulty difficulty in Enum.GetValues(typeof(BossRushDifficulty)))
        {
            BossRushDifficultyTimesSave entry = null;

            for (int i = 0; i < d.bossRushTimes.Count; i++)
            {
                if (!d.bossRushTimes[i].hardBosses && d.bossRushTimes[i].difficulty == (int)difficulty)
                {
                    entry = d.bossRushTimes[i];
                    break;
                }
            }

            if (entry == null)
            {
                entry = new BossRushDifficultyTimesSave
                {
                    difficulty = (int)difficulty,
                    topTimes = new List<float>(),
                    targetUnlockTime = GetDefaultBossRushUnlockTargetTime(difficulty)
                };

                d.bossRushTimes.Add(entry);
            }

            if (entry.topTimes == null)
                entry.topTimes = new List<float>();

            NormalizeBossRushTimesList(entry.topTimes);
            entry.targetUnlockTime = NormalizeBossRushUnlockTargetTime(entry.targetUnlockTime, difficulty);
        }
    }

    private static void NormalizeBossRushTimesList(List<float> times)
    {
        if (times == null)
            return;

        for (int i = times.Count - 1; i >= 0; i--)
        {
            float value = times[i];
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                times.RemoveAt(i);
        }

        times.Sort((a, b) => a.CompareTo(b));

        if (times.Count > MaxBossRushTopTimes)
            times.RemoveRange(MaxBossRushTopTimes, times.Count - MaxBossRushTopTimes);
    }

    private static float NormalizeBossRushUnlockTargetTime(float currentValue, BossRushDifficulty difficulty)
    {
        float target = GetDefaultBossRushUnlockTargetTime(difficulty);
        if (target > 0f)
            return target;

        if (!float.IsNaN(currentValue) && !float.IsInfinity(currentValue) && currentValue > 0f)
            return currentValue;

        return target;
    }

    private static float GetDefaultBossRushUnlockTargetTime(BossRushDifficulty difficulty)
    {
        switch (difficulty)
        {
            case BossRushDifficulty.EASY:
            case BossRushDifficulty.NORMAL:
                return 8f * 60f;

            case BossRushDifficulty.HARD:
                return 10f * 60f;

            default:
                return -1f;
        }
    }

    public static int[] GetBattleModeItemAmounts(IReadOnlyList<int> fallbackAmounts)
    {
        EnsureLoaded();
        EnsureBattleModeItemAmounts(BattleData, fallbackAmounts);

        int itemCount = GameManager.BattleModeHiddenDropEntries.Length;
        int[] result = new int[itemCount];

        for (int i = 0; i < itemCount; i++)
            result[i] = Mathf.Clamp(BattleData.battleModeItemAmounts[i], 0, 99);

        NormalizeBattleModeRandomEggRange(result);
        return result;
    }

    public static void SetBattleModeItemAmounts(IReadOnlyList<int> amounts)
    {
        EnsureLoaded();
        EnsureBattleModeItemAmounts(BattleData, GameManager.GetDefaultBattleModeHiddenItemAmounts());

        int itemCount = GameManager.BattleModeHiddenDropEntries.Length;
        bool changed = false;

        for (int i = 0; i < itemCount; i++)
        {
            int value = amounts != null && i < amounts.Count
                ? amounts[i]
                : BattleData.battleModeItemAmounts[i];

            value = Mathf.Clamp(value, 0, 99);

            if (BattleData.battleModeItemAmounts[i] == value)
                continue;

            BattleData.battleModeItemAmounts[i] = value;
            changed = true;
        }

        int[] beforeNormalize = new int[itemCount];
        Array.Copy(BattleData.battleModeItemAmounts, beforeNormalize, itemCount);

        NormalizeBattleModeRandomEggRange(BattleData.battleModeItemAmounts);

        for (int i = 0; i < itemCount; i++)
        {
            if (beforeNormalize[i] != BattleData.battleModeItemAmounts[i])
            {
                changed = true;
                break;
            }
        }

        if (changed)
            SaveBattleConfiguration();
    }

    private static NormalGameDifficulty NormalizeNormalGameDifficulty(int difficulty)
    {
        if (Enum.IsDefined(typeof(NormalGameDifficulty), difficulty))
            return (NormalGameDifficulty)difficulty;

        return NormalGameDifficulty.Normal;
    }

    public static int[] GetBattleModeLouieAmounts(IReadOnlyList<int> fallbackAmounts)
    {
        EnsureLoaded();
        EnsureBattleModeLouieAmounts(BattleData, fallbackAmounts);

        int count = GameManager.BattleModeRandomEggMountTypes.Length;
        int[] result = new int[count];
        for (int i = 0; i < count; i++)
            result[i] = Mathf.Clamp(BattleData.battleModeLouieAmounts[i], 0, 99);

        return result;
    }

    public static void SetBattleModeLouieAmounts(IReadOnlyList<int> amounts)
    {
        EnsureLoaded();
        EnsureBattleModeLouieAmounts(BattleData, GameManager.GetDefaultBattleModeLouieAmounts());

        int count = GameManager.BattleModeRandomEggMountTypes.Length;
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            int value = amounts != null && i < amounts.Count
                ? amounts[i]
                : BattleData.battleModeLouieAmounts[i];

            value = Mathf.Clamp(value, 0, 99);
            if (BattleData.battleModeLouieAmounts[i] == value)
                continue;

            BattleData.battleModeLouieAmounts[i] = value;
            changed = true;
        }

        if (changed)
            SaveBattleConfiguration();
    }

    private enum BattleModeHandicapProfileKind
    {
        Generic,
        PowerZone,
        Stage6
    }

    private static void EnsureBattleModeHandicapProfiles(SaveData d)
    {
        if (d == null)
            return;

        d.battleModeHandicapGeneric = NormalizeBattleModeHandicap(d.battleModeHandicapGeneric, BattleModeHandicapProfileKind.Generic);
        bool initializePowerZoneDefaults =
            !d.battleModeHandicapPowerZoneInitialized &&
            ShouldUsePowerZoneDefaultHandicap(d.battleModeHandicapPowerZone?.players);
        d.battleModeHandicapPowerZone = NormalizeBattleModeHandicap(d.battleModeHandicapPowerZone, BattleModeHandicapProfileKind.PowerZone);
        if (!d.battleModeHandicapPowerZoneInitialized)
        {
            if (initializePowerZoneDefaults)
                ApplyPowerZoneDefaultHandicap(d.battleModeHandicapPowerZone);

            d.battleModeHandicapPowerZoneInitialized = true;
        }
        d.battleModeHandicapStage6 = NormalizeBattleModeHandicap(d.battleModeHandicapStage6, BattleModeHandicapProfileKind.Stage6);
        if (!d.battleModeHandicapStage6Initialized)
        {
            ApplyStage6DefaultHandicap(d.battleModeHandicapStage6);
            d.battleModeHandicapStage6Initialized = true;
        }
    }

    private static BattleModeHandicapSave GetBattleModeHandicapProfile(SaveData d, int stageIndex)
    {
        return GetBattleModeHandicapProfileKind(stageIndex) switch
        {
            BattleModeHandicapProfileKind.PowerZone => d.battleModeHandicapPowerZone,
            BattleModeHandicapProfileKind.Stage6 => d.battleModeHandicapStage6,
            _ => d.battleModeHandicapGeneric
        };
    }

    private static BattleModeHandicapProfileKind GetBattleModeHandicapProfileKind(int stageIndex)
    {
        int normalizedStage = Mathf.Clamp(stageIndex, 1, BattleModeStageCount);
        if (normalizedStage == 10 || normalizedStage == 11)
            return BattleModeHandicapProfileKind.PowerZone;

        if (normalizedStage == 6)
            return BattleModeHandicapProfileKind.Stage6;

        return BattleModeHandicapProfileKind.Generic;
    }

    private static BattleModeHandicapSave CloneBattleModeHandicap(
        BattleModeHandicapSave source,
        BattleModeHandicapProfileKind profileKind)
    {
        return NormalizeBattleModeHandicap(source, profileKind);
    }

    private static BattleModeHandicapSave NormalizeBattleModeHandicap(
        BattleModeHandicapSave source,
        BattleModeHandicapProfileKind profileKind)
    {
        BattleModeHandicapSave normalized = new();
        BattleModeHandicapPlayerSave[] previous = source?.players;
        bool migrateLegacyDefaultHearts = ShouldMigrateLegacyBattleModeHandicapHearts(previous);
        normalized.players = new BattleModeHandicapPlayerSave[6];

        for (int i = 0; i < normalized.players.Length; i++)
        {
            BattleModeHandicapPlayerSave sourcePlayer = previous != null && i < previous.Length
                ? previous[i]
                : null;

            BattleModeHandicapPlayerSave player = new();
            if (sourcePlayer == null && profileKind == BattleModeHandicapProfileKind.PowerZone)
                ApplyPowerZoneDefaultHandicap(player);

            if (sourcePlayer != null)
            {
                player.mountedLouie = sourcePlayer.mountedLouie;
                player.life = sourcePlayer.life;
                player.bombAmount = sourcePlayer.bombAmount;
                player.blastRadius = sourcePlayer.blastRadius;
                player.speedLevel = sourcePlayer.speedLevel;
                player.bombType = sourcePlayer.bombType;
                player.punchBomb = sourcePlayer.punchBomb;
                player.lineBomb = sourcePlayer.lineBomb;
                player.powerGlove = sourcePlayer.powerGlove && !player.lineBomb;
                player.movementAbility = sourcePlayer.movementAbility;
                player.fullFire = sourcePlayer.fullFire;
                player.destructiblePass = sourcePlayer.destructiblePass;
            }

            player.mountedLouie = NormalizeMountedLouie(player.mountedLouie);
            if (migrateLegacyDefaultHearts)
                player.life = 0;

            player.life = Mathf.Clamp(player.life, 0, 9);
            player.bombAmount = Mathf.Clamp(player.bombAmount, 1, PlayerPersistentStats.MaxBombAmount);
            player.blastRadius = Mathf.Clamp(player.blastRadius, 1, PlayerPersistentStats.MaxExplosionRadius);
            player.speedLevel = Mathf.Clamp(player.speedLevel, 1, PlayerPersistentStats.MaxSpeedUps + 1);
            player.bombType = Enum.IsDefined(typeof(BattleModeHandicapBombType), player.bombType)
                ? player.bombType
                : (int)BattleModeHandicapBombType.Default;
            player.movementAbility = Enum.IsDefined(typeof(BattleModeHandicapMovementAbility), player.movementAbility)
                ? player.movementAbility
                : (int)BattleModeHandicapMovementAbility.None;

            if (profileKind == BattleModeHandicapProfileKind.PowerZone)
                player.mountedLouie = (int)MountedType.None;

            normalized.players[i] = player;
        }

        return normalized;
    }

    private static bool ShouldMigrateLegacyBattleModeHandicapHearts(BattleModeHandicapPlayerSave[] players)
    {
        if (players == null || players.Length != 6)
            return false;

        for (int i = 0; i < players.Length; i++)
        {
            BattleModeHandicapPlayerSave player = players[i];
            if (player == null)
                return false;

            if (player.life != 1 ||
                player.bombAmount != 1 ||
                player.blastRadius != 2 ||
                player.speedLevel != 2 ||
                player.mountedLouie != (int)MountedType.None ||
                player.bombType != (int)BattleModeHandicapBombType.Default ||
                player.punchBomb ||
                player.powerGlove ||
                player.lineBomb ||
                (player.movementAbility != (int)BattleModeHandicapMovementAbility.None &&
                 player.movementAbility != (int)BattleModeHandicapMovementAbility.Kick) ||
                player.fullFire ||
                player.destructiblePass)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ShouldUsePowerZoneDefaultHandicap(BattleModeHandicapPlayerSave[] players)
    {
        if (players == null || players.Length != 6)
            return true;

        for (int i = 0; i < players.Length; i++)
        {
            BattleModeHandicapPlayerSave player = players[i];
            if (player == null)
                return true;

            bool defaultHeart = player.life == 0 || player.life == 1;
            bool defaultMovement =
                player.movementAbility == (int)BattleModeHandicapMovementAbility.None ||
                player.movementAbility == (int)BattleModeHandicapMovementAbility.Kick;

            if (!defaultHeart ||
                player.bombAmount != 1 ||
                player.blastRadius != 2 ||
                player.speedLevel != 2 ||
                player.mountedLouie != (int)MountedType.None ||
                player.bombType != (int)BattleModeHandicapBombType.Default ||
                player.punchBomb ||
                player.powerGlove ||
                player.lineBomb ||
                !defaultMovement ||
                player.fullFire ||
                player.destructiblePass)
            {
                return false;
            }
        }

        return true;
    }

    private static void ApplyPowerZoneDefaultHandicap(BattleModeHandicapPlayerSave player)
    {
        if (player == null)
            return;

        player.life = 0;
        player.bombAmount = PlayerPersistentStats.MaxBombAmount;
        player.blastRadius = PlayerPersistentStats.MaxExplosionRadius;
        player.speedLevel = PlayerPersistentStats.MaxSpeedUps + 1;
        player.bombType = (int)BattleModeHandicapBombType.Default;
        player.punchBomb = true;
        player.powerGlove = true;
        player.lineBomb = false;
        player.movementAbility = (int)BattleModeHandicapMovementAbility.Kick;
        player.fullFire = false;
        player.destructiblePass = false;
    }

    private static void ApplyPowerZoneDefaultHandicap(BattleModeHandicapSave handicap)
    {
        if (handicap?.players == null)
            return;

        for (int i = 0; i < handicap.players.Length; i++)
        {
            handicap.players[i] ??= new BattleModeHandicapPlayerSave();
            ApplyPowerZoneDefaultHandicap(handicap.players[i]);
        }
    }

    private static void ApplyStage6DefaultHandicap(BattleModeHandicapSave handicap)
    {
        if (handicap?.players == null)
            return;

        for (int i = 0; i < handicap.players.Length; i++)
        {
            if (handicap.players[i] == null)
                handicap.players[i] = new BattleModeHandicapPlayerSave();

            handicap.players[i].movementAbility = (int)BattleModeHandicapMovementAbility.Kick;
        }
    }

    private static int NormalizeMountedLouie(int mountedLouie)
    {
        if (!Enum.IsDefined(typeof(MountedType), mountedLouie))
            return (int)MountedType.None;

        MountedType type = (MountedType)mountedLouie;
        if (type == MountedType.None)
            return mountedLouie;

        for (int i = 0; i < GameManager.BattleModeRandomEggMountTypes.Length; i++)
        {
            if (GameManager.BattleModeRandomEggMountTypes[i] == type)
                return mountedLouie;
        }

        return (int)MountedType.None;
    }

    private static void EnsureBattleModeItemAmounts(SaveData d, IReadOnlyList<int> fallbackAmounts)
    {
        if (d == null)
            return;

        int itemCount = GameManager.BattleModeHiddenDropEntries.Length;

        if (d.battleModeItemAmounts == null || d.battleModeItemAmounts.Length != itemCount)
        {
            int[] previous = d.battleModeItemAmounts;

            d.battleModeItemAmounts = ConvertBattleModeItemAmounts(previous, fallbackAmounts, itemCount);
            NormalizeBattleModeRandomEggRange(d.battleModeItemAmounts);
            Save();
            return;
        }

        bool changed = false;

        for (int i = 0; i < d.battleModeItemAmounts.Length; i++)
        {
            int normalized = Mathf.Clamp(d.battleModeItemAmounts[i], 0, 99);

            if (d.battleModeItemAmounts[i] == normalized)
                continue;

            d.battleModeItemAmounts[i] = normalized;
            changed = true;
        }

        int[] beforeNormalize = new int[itemCount];
        Array.Copy(d.battleModeItemAmounts, beforeNormalize, itemCount);

        NormalizeBattleModeRandomEggRange(d.battleModeItemAmounts);

        for (int i = 0; i < itemCount; i++)
        {
            if (beforeNormalize[i] != d.battleModeItemAmounts[i])
            {
                changed = true;
                break;
            }
        }

        if (changed)
            Save();
    }

    private static void EnsureBattleModeLouieAmounts(SaveData d, IReadOnlyList<int> fallbackAmounts)
    {
        if (d == null)
            return;

        int count = GameManager.BattleModeRandomEggMountTypes.Length;
        if (d.battleModeLouieAmounts == null || d.battleModeLouieAmounts.Length != count)
        {
            int[] previous = d.battleModeLouieAmounts;
            d.battleModeLouieAmounts = new int[count];
            for (int i = 0; i < count; i++)
            {
                int value = previous != null && i < previous.Length
                    ? previous[i]
                    : fallbackAmounts != null && i < fallbackAmounts.Count
                        ? fallbackAmounts[i]
                        : 1;

                d.battleModeLouieAmounts[i] = Mathf.Clamp(value, 0, 99);
            }

            Save();
            return;
        }

        bool changed = false;
        for (int i = 0; i < d.battleModeLouieAmounts.Length; i++)
        {
            int value = Mathf.Clamp(d.battleModeLouieAmounts[i], 0, 99);
            if (d.battleModeLouieAmounts[i] == value)
                continue;

            d.battleModeLouieAmounts[i] = value;
            changed = true;
        }

        if (changed)
            Save();
    }

    private static int[] ConvertBattleModeItemAmounts(
    int[] previous,
    IReadOnlyList<int> fallbackAmounts,
    int itemCount)
    {
        int[] converted = BuildBattleModeItemAmountsFromFallback(fallbackAmounts, itemCount);

        if (previous == null)
            return converted;

        if (previous.Length == 25 && itemCount == GameManager.BattleModeHiddenDropEntries.Length)
        {
            int copyCount = Mathf.Min(16, Mathf.Min(previous.Length, converted.Length));
            for (int i = 0; i < copyCount; i++)
                converted[i] = Mathf.Clamp(previous[i], 0, 99);

            if (converted.Length > 18 && previous.Length > 24)
                converted[18] = Mathf.Clamp(previous[24], 0, 99);

            NormalizeBattleModeRandomEggRange(converted);
            return converted;
        }

        for (int i = 0; i < converted.Length && i < previous.Length; i++)
            converted[i] = Mathf.Clamp(previous[i], 0, 99);

        NormalizeBattleModeRandomEggRange(converted);
        return converted;
    }

    private static int[] BuildBattleModeItemAmountsFromFallback(IReadOnlyList<int> fallbackAmounts, int itemCount)
    {
        int[] result = new int[itemCount];

        for (int i = 0; i < itemCount; i++)
        {
            int value = fallbackAmounts != null && i < fallbackAmounts.Count
                ? fallbackAmounts[i]
                : 0;

            result[i] = Mathf.Clamp(value, 0, 99);
        }

        NormalizeBattleModeRandomEggRange(result);
        return result;
    }

    private static void EnsureDirectoryExists()
    {
        if (!Directory.Exists(SaveDirectoryPath))
            Directory.CreateDirectory(SaveDirectoryPath);
    }

    public static void LoadControlActivePlayersIntoGameSession()
    {
        if (Assets.Scripts.Netcode.NetSync.IsOnline) return;
        EnsureLoaded();
        EnsureControlProfiles(data);

        var session = GameSession.Instance;
        if (session == null)
            return;

        List<int> activePlayerIds = new();

        for (int i = 0; i < data.controls.Count && i < 6; i++)
        {
            SavedPlayerControls control = data.controls[i];
            if (control == null)
                continue;

            if (control.active)
                activePlayerIds.Add(i + 1);
        }

        if (activePlayerIds.Count <= 0)
            activePlayerIds.Add(1);

        session.SetActivePlayerIds(activePlayerIds);
    }

    public static void SaveControlActivePlayersFromGameSession()
    {
        EnsureLoaded();
        EnsureControlProfiles(data);

        var session = GameSession.Instance;
        if (session == null)
            return;

        for (int i = 0; i < data.controls.Count && i < 6; i++)
        {
            SavedPlayerControls control = data.controls[i];
            if (control == null)
                continue;

            int playerId = i + 1;
            control.playerId = playerId;
            control.active = session.IsPlayerActive(playerId);
        }

        Save();
    }

    public static void SetControlPlayerActive(int playerId, bool active)
    {
        EnsureLoaded();
        EnsureControlProfiles(data);

        playerId = Mathf.Clamp(playerId, 1, 6);
        int index = playerId - 1;

        data.controls[index].playerId = playerId;
        data.controls[index].active = active;

        var session = GameSession.Instance;
        if (session != null)
            session.SetPlayerActive(playerId, active);

        SetBattleModePlayerControlMode(
            playerId,
            active ? BattleModePlayerControlMode.Man : BattleModePlayerControlMode.Com
        );
    }

    public static bool IsControlPlayerActive(int playerId)
    {
        EnsureLoaded();
        EnsureControlProfiles(data);

        playerId = Mathf.Clamp(playerId, 1, 6);
        return data.controls[playerId - 1].active;
    }
}
