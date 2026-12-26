using System;
using System.Collections.Generic;
using UnityEngine;

// The player's own adventures, and how far each one was played.
public static partial class SaveSystem
{
    public const int MaxAdventures = 10;

    static List<string> adventureCodes;
    static List<CustomAdventure> adventures;

    static void NormalizeAdventures(SaveData target)
    {
        target.customAdventures ??= new List<string>();
        target.customAdventures.RemoveAll(code => !CustomAdventure.IsCode(code));
        target.adventureProgress ??= new List<AdventureProgress>();
        target.adventureProgress.RemoveAll(item => item == null || string.IsNullOrEmpty(item.id));
        if (target.customAdventures.Count > MaxAdventures)
            target.customAdventures.RemoveRange(MaxAdventures, target.customAdventures.Count - MaxAdventures);
    }

    // Read once, when somebody asks. Most sessions never open them.
    static List<CustomAdventure> LoadAdventures()
    {
        EnsureLoaded();
        if (adventures != null && ReferenceEquals(adventureCodes, data.customAdventures)) return adventures;
        adventureCodes = data.customAdventures;
        adventures = new List<CustomAdventure>();
        var ids = new HashSet<string>();
        for (int i = 0; i < adventureCodes.Count; i++)
        {
            var adventure = CustomAdventure.FromCode(adventureCodes[i]);
            // A line that this version cannot read stays in the file, out of the lists.
            if (adventure == null) continue;
            if (!ids.Add(adventure.id)) ids.Add(adventure.Renewed().id);
            adventures.Add(adventure);
        }
        return adventures;
    }

    static void SaveAdventures()
    {
        var unknown = data.customAdventures.FindAll(code => CustomAdventure.FromCode(code) == null);
        data.customAdventures = new List<string>();
        foreach (var adventure in adventures) data.customAdventures.Add(adventure.ToCode());
        data.customAdventures.AddRange(unknown);
        adventureCodes = data.customAdventures;
        Save();
    }

    static void DropUserTiles(List<string> codes)
    {
        for (int i = 0; i < codes.Count; i++)
            if (CustomAdventure.FromCode(codes[i]) is { } adventure) codes[i] = adventure.DropUserTiles().ToCode();
    }

    public static IReadOnlyList<CustomAdventure> Adventures => LoadAdventures();
    public static CustomAdventure FindAdventure(string id) => LoadAdventures().Find(item => item.id == id);

    // Adds the adventure or replaces the one with the same id. False when the list is full.
    public static bool StoreAdventure(CustomAdventure adventure)
    {
        var list = LoadAdventures();
        int index = list.FindIndex(item => item.id == adventure.id);
        if (index < 0 && list.Count >= MaxAdventures) return false;
        var copy = adventure.Copy();
        copy.modified = DateTime.UtcNow.Ticks;
        if (index < 0) list.Add(copy);
        else list[index] = copy;
        SaveAdventures();
        return true;
    }

    public static void DeleteAdventure(string id)
    {
        if (LoadAdventures().RemoveAll(item => item.id == id) == 0) return;
        data.adventureProgress.RemoveAll(item => item.id == id);
        SaveAdventures();
    }

    public static bool MoveAdventure(string id, int step)
    {
        var list = LoadAdventures();
        int index = list.FindIndex(item => item.id == id), target = index + step;
        if (index < 0 || target < 0 || target >= list.Count) return false;
        (list[index], list[target]) = (list[target], list[index]);
        SaveAdventures();
        return true;
    }

    // Puts a stage back into its adventure. A new one goes to the end. False when there is no room.
    public static bool StoreAdventureStage(CustomStage stage)
    {
        var adventure = FindAdventure(stage.adventure);
        if (adventure == null) return false;
        stage.modified = DateTime.UtcNow.Ticks;
        int index = adventure.IndexOf(stage.id);
        if (index < 0 && adventure.stages.Count >= CustomAdventure.MaxStages) return false;
        if (index < 0) adventure.stages.Add(stage.Copy());
        else adventure.stages[index] = stage.Copy();
        adventure.modified = stage.modified;
        SaveAdventures();
        return true;
    }

    public static AdventureProgress ProgressOf(string id)
    {
        EnsureLoaded();
        return data.adventureProgress.Find(item => item.id == id);
    }

    static AdventureProgress EnsureProgress(string id)
    {
        var progress = ProgressOf(id);
        if (progress != null) return progress;
        // The community has no end, but this list has. The oldest visits go first.
        if (data.adventureProgress.Count >= 200) data.adventureProgress.RemoveAt(Mathf.Max(0, data.adventureProgress.FindIndex(item => FindAdventure(item.id) == null)));
        data.adventureProgress.Add(progress = new AdventureProgress { id = id });
        return progress;
    }

    public static void RememberAdventureStage(string id, int stage)
    {
        var progress = EnsureProgress(id);
        if (progress.reached == stage) return;
        progress.reached = stage;
        Save();
    }

    public static void RememberAdventureClear(string id, int difficulty, float seconds)
    {
        var progress = EnsureProgress(id);
        progress.reached = 0;
        progress.cleared |= 1 << difficulty;
        if (progress.bestTime <= 0f || seconds < progress.bestTime) progress.bestTime = seconds;
        Save();
    }
}
