using System;
using System.Collections.Generic;
using UnityEngine;

// The player's own stages. They live in the regular save file.
public static partial class SaveSystem
{
    public const int MaxCustomStages = 20;

    // The room owner's list during an online match, the local one otherwise.
    public static IReadOnlyList<CustomStage> BattleCustomStages { get { EnsureLoaded(); return BattleData.customStages; } }
    public static IReadOnlyList<CustomStage> CustomStages { get { EnsureLoaded(); return data.customStages; } }

    static void NormalizeCustomStages(SaveData target)
    {
        target.customStages ??= new List<CustomStage>();
        target.battleCustomStage ??= "";
        target.stageEditorMusic ??= "";
        target.stageEditorDraft ??= "";
        var ids = new HashSet<string>();
        for (int i = target.customStages.Count - 1; i >= 0; i--)
        {
            var stage = target.customStages[i];
            if (stage == null || string.IsNullOrEmpty(stage.wallCells)) { target.customStages.RemoveAt(i); continue; }
            stage.Normalize();
            if (stage.id.Length == 0 || !ids.Add(stage.id)) ids.Add(stage.id = CustomStage.NewId());
        }
        if (target.customStages.Count > MaxCustomStages)
            target.customStages.RemoveRange(MaxCustomStages, target.customStages.Count - MaxCustomStages);
    }

    static bool SelectCustomStage(int index)
    {
        var stages = BattleData.customStages;
        if (stages == null || stages.Count == 0) return false;
        index = Mathf.Clamp(index, 0, stages.Count - 1);
        BattleData.battleModeStageIndex = BattleArenaLayout.CustomStage;
        BattleData.battleVariant = index;
        BattleData.battleCustomStage = stages[index].ToJson();
        SaveBattleConfiguration();
        return true;
    }

    // Plays a draft without touching the saved list or the last chosen battle stage.
    public static void UseCustomStage(CustomStage stage)
    {
        EnsureLoaded();
        BattleData.battleCustomStage = stage.ToJson();
    }

    public static int IndexOfCustomStage(string id)
    {
        EnsureLoaded();
        return data.customStages.FindIndex(stage => stage.id == id);
    }

    // Adds the stage or replaces the one with the same id. False when the list is full.
    public static bool StoreCustomStage(CustomStage stage)
    {
        EnsureLoaded();
        stage.modified = DateTime.UtcNow.Ticks;
        int index = IndexOfCustomStage(stage.id);
        if (index < 0 && data.customStages.Count >= MaxCustomStages) return false;
        var copy = stage.Copy();
        if (index < 0) data.customStages.Add(copy);
        else data.customStages[index] = copy;
        // The last chosen battle stage follows its edits.
        if (index >= 0 && data.battleModeStageIndex == BattleArenaLayout.CustomStage && data.battleVariant == index) data.battleCustomStage = copy.ToJson();
        Save();
        return true;
    }

    public static void DeleteCustomStage(string id)
    {
        EnsureLoaded();
        int index = IndexOfCustomStage(id);
        if (index < 0) return;
        data.customStages.RemoveAt(index);
        if (data.battleModeStageIndex == BattleArenaLayout.CustomStage)
        {
            if (data.battleVariant > index) data.battleVariant--;
            data.battleVariant = Mathf.Clamp(data.battleVariant, 0, Mathf.Max(0, data.customStages.Count - 1));
            if (data.customStages.Count == 0) { data.battleModeStageIndex = 1; data.battleVariant = 0; data.battleCustomStage = ""; }
            else data.battleCustomStage = data.customStages[data.battleVariant].ToJson();
        }
        Save();
    }

    public static bool MoveCustomStage(string id, int step)
    {
        EnsureLoaded();
        int index = IndexOfCustomStage(id), target = index + step;
        if (index < 0 || target < 0 || target >= data.customStages.Count) return false;
        (data.customStages[index], data.customStages[target]) = (data.customStages[target], data.customStages[index]);
        Save();
        return true;
    }

    public static string StageEditorMusic
    {
        get { EnsureLoaded(); return data.stageEditorMusic; }
        set { EnsureLoaded(); if (data.stageEditorMusic == value) return; data.stageEditorMusic = value; Save(); }
    }

    // What was on the workbench, or empty when everything is stored.
    public static string StageEditorDraft
    {
        get { EnsureLoaded(); return data.stageEditorDraft; }
        set { EnsureLoaded(); if (data.stageEditorDraft == value) return; data.stageEditorDraft = value; Save(); }
    }

    // Only the buttons inside the stage creator. The rest of the game has its own setting.
    public static int StageEditorTouchButtons
    {
        get { EnsureLoaded(); return data.stageEditorTouchButtons; }
        set { EnsureLoaded(); if (data.stageEditorTouchButtons == value) return; data.stageEditorTouchButtons = value; Save(); }
    }

    public static bool StageEditorTourSeen
    {
        get { EnsureLoaded(); return data.stageEditorTourSeen; }
        set { EnsureLoaded(); if (data.stageEditorTourSeen == value) return; data.stageEditorTourSeen = value; Save(); }
    }
}
