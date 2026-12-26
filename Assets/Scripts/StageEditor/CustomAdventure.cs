using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// A row of stages made in the editor for the Normal Game.
[Serializable]
public sealed class CustomAdventure
{
    public const int MaxStages = 16;
    const string CodePrefix = "SB6A-";
    const int LongestCode = 65536, LongestText = 196608;

    public int version = CustomStage.Version;
    public string id = "", name = "";
    public long modified;
    public List<CustomStage> stages = new();

    public CustomAdventure Normalize()
    {
        id = CustomStage.Clean(id, 40);
        if (id.Length == 0) id = CustomStage.NewId();
        name = CustomStage.Clean(name, CustomStage.MaxName);
        stages ??= new List<CustomStage>();
        stages.RemoveAll(stage => stage == null || string.IsNullOrEmpty(stage.wallCells));
        if (stages.Count > MaxStages) stages.RemoveRange(MaxStages, stages.Count - MaxStages);
        var ids = new HashSet<string>();
        foreach (var stage in stages)
        {
            stage.adventure = id;
            stage.Normalize();
            if (stage.id.Length == 0 || !ids.Add(stage.id)) ids.Add(stage.id = CustomStage.NewId());
        }
        return this;
    }

    // The stage that says what the players carry when somebody begins at this one: itself, or the last one before it.
    public CustomStage StartOf(int index)
    {
        for (int i = Mathf.Min(index, stages.Count - 1); i >= 0; i--) if (stages[i].customStart) return stages[i];
        return null;
    }

    public int IndexOf(string stage) => stages.FindIndex(item => item.id == stage);

    public CustomAdventure DropUserTiles()
    {
        foreach (var stage in stages) stage.DropUserTiles();
        return this;
    }

    // The same stages under a new name tag.
    public CustomAdventure Renewed()
    {
        id = CustomStage.NewId();
        foreach (var stage in stages) { stage.id = CustomStage.NewId(); stage.adventure = id; }
        return this;
    }

    public static CustomAdventure Create(string name)
    {
        var result = new CustomAdventure { id = CustomStage.NewId(), name = name };
        return result.Normalize();
    }

    public CustomAdventure Copy() => FromJson(ToJson());
    public string ToJson() => JsonUtility.ToJson(this);

    public static CustomAdventure FromJson(string json, bool anyVersion = false)
    {
        if (Raw(json) is not { } result || !anyVersion && result.version > CustomStage.Version) return null;
        result.version = CustomStage.Version;
        return result.Normalize();
    }

    static CustomAdventure Raw(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > LongestText) return null;
        try
        {
            var result = JsonUtility.FromJson<CustomAdventure>(json);
            return result == null || result.version < 1 ? null : result;
        }
        catch (ArgumentException) { return null; }
    }

    public string ToCode() => CustomStage.Pack(CodePrefix, ToJson());
    public static CustomAdventure FromCode(string code, bool anyVersion = false) => FromJson(CustomStage.Unpack(CodePrefix, code, LongestCode, LongestText), anyVersion)?.Own();

    // Only the list of the community says which stage is a published one.
    CustomAdventure Own()
    {
        foreach (var stage in stages) stage.community = "";
        return this;
    }

    internal static CustomAdventure RawFromCode(string code) => Raw(CustomStage.Unpack(CodePrefix, code, LongestCode, LongestText));
    public static bool IsCode(string code) => code != null && code.TrimStart().StartsWith(CodePrefix, StringComparison.Ordinal);
}
