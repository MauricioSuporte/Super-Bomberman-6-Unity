using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// A stage of the community that was played on this device. Kept with its code, so it also works without a connection.
[Serializable]
public sealed class CommunityPick
{
    public string id = "", name = "", author = "", kind = "", code = "";
}

public static partial class SaveSystem
{
    public const int MaxPicks = 10; // Of each kind.

    // The player's own stages and then the ones from the community, as one list.
    sealed class Joined : IReadOnlyList<CustomStage>
    {
        public List<CustomStage> own, others;
        public int Count => own.Count + others.Count;
        public CustomStage this[int index] => index < own.Count ? own[index] : others[index - own.Count];
        public IEnumerator<CustomStage> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public int IndexOf(string id) { for (int i = 0; i < Count; i++) if (this[i].id == id) return i; return -1; }
    }

    static readonly Joined joined = new();
    static List<CommunityPick> readPicks;
    static List<CustomStage> pickedBattles = new();
    static List<CustomAdventure> pickedAdventures = new();

    static void NormalizePicks(SaveData target)
    {
        target.communityPicks ??= new List<CommunityPick>();
        target.communityPicks.RemoveAll(item => item == null || string.IsNullOrEmpty(item.id) || string.IsNullOrEmpty(item.code));
        foreach (string kind in new[] { CommunityStage.Battle, CommunityStage.Adventure })
            for (int i = 0, count = 0; i < target.communityPicks.Count; i++)
                if (target.communityPicks[i].kind == kind && ++count > MaxPicks) target.communityPicks.RemoveAt(i--);
        target.communityChosen ??= "";
    }

    // Every change makes a new list, so the same list always holds the same stages.
    static void ReadPicks(SaveData target)
    {
        if (ReferenceEquals(readPicks, target.communityPicks)) return;
        readPicks = target.communityPicks;
        pickedBattles = new List<CustomStage>();
        pickedAdventures = new List<CustomAdventure>();
        foreach (var stage in Unpack(target))
            if (stage.IsAdventure) { if (stage.AdventureStages is { } adventure) pickedAdventures.Add(adventure); }
            else if (stage.BattleStage is { } battle) pickedBattles.Add(battle);
    }

    static IEnumerable<CommunityStage> Unpack(SaveData target)
    {
        foreach (var pick in target.communityPicks)
        {
            var stage = new CommunityStage { id = pick.id, name = pick.name, author = pick.author, kind = pick.kind, code = pick.code };
            if (stage.Normalize()) yield return stage;
        }
    }

    public static List<CommunityStage> RecentCommunityStages()
    {
        EnsureLoaded();
        return new List<CommunityStage>(Unpack(data));
    }

    static Joined AllBattles(SaveData target)
    {
        ReadPicks(target);
        joined.own = target.customStages;
        joined.others = pickedBattles;
        return joined;
    }

    // How many of the battle stages were made by the player. The ones of the community follow them.
    public static int OwnBattleStages { get { EnsureLoaded(); return AllBattles(BattleData).own.Count; } }

    public static IReadOnlyList<CustomAdventure> CommunityAdventures { get { EnsureLoaded(); ReadPicks(data); return pickedAdventures; } }

    public static void PickCommunityStage(CommunityStage stage)
    {
        EnsureLoaded();
        var picks = new List<CommunityPick>(data.communityPicks);
        picks.RemoveAll(item => item.id == stage.id);
        picks.Insert(0, new CommunityPick { id = stage.id, name = stage.name, author = stage.author, kind = stage.kind, code = stage.code });
        data.communityPicks = picks;
        NormalizePicks(data);
        FollowChosenStage();
        Save();
    }

    // Battle Mode opens on this stage, offline or as the owner of the next room.
    public static void ChooseCommunityBattle(CommunityStage stage)
    {
        PickCommunityStage(stage);
        SetBattleModeStageIndex(BattleArenaLayout.CustomStage, AllBattles(data).IndexOf(CommunityStage.PlayId(stage.id)));
    }

    // The list of adventures opens on this one, once.
    public static void ChooseCommunityAdventure(CommunityStage stage)
    {
        PickCommunityStage(stage);
        data.communityChosen = CommunityStage.PlayId(stage.id);
        Save();
    }

    public static string TakeChosenAdventure()
    {
        EnsureLoaded();
        string chosen = data.communityChosen;
        if (string.IsNullOrEmpty(chosen)) return "";
        data.communityChosen = "";
        Save();
        return chosen;
    }

    // The lists moved. The last chosen battle stage keeps its place, or its neighbour takes over.
    static void FollowChosenStage()
    {
        if (data.battleModeStageIndex != BattleArenaLayout.CustomStage) return;
        var all = AllBattles(data);
        if (all.Count == 0)
        {
            data.battleModeStageIndex = 1;
            data.battleVariant = 0;
            data.battleCustomStage = "";
            return;
        }
        int index = all.IndexOf(CustomStage.FromJson(data.battleCustomStage)?.id);
        data.battleVariant = index >= 0 ? index : Mathf.Clamp(data.battleVariant, 0, all.Count - 1);
        data.battleCustomStage = all[data.battleVariant].ToJson();
    }

    // Rooms take a limited amount of data. The chosen stage always fits, older ones only when there is space.
    static void PackPicks(SaveData copy, bool? battle)
    {
        string kind = battle == null ? null : battle.Value ? CommunityStage.Battle : CommunityStage.Adventure;
        int room = 100000;
        foreach (string code in copy.customAdventures) room -= code.Length;
        int first = copy.communityPicks.FindIndex(pick => CommunityStage.PlayId(pick.id) == copy.communityChosen);
        if (first > 0) { var pick = copy.communityPicks[first]; copy.communityPicks.RemoveAt(first); copy.communityPicks.Insert(0, pick); }
        for (int i = 0; i < copy.communityPicks.Count; i++)
        {
            var pick = copy.communityPicks[i];
            bool chosen = CommunityStage.PlayId(pick.id) == copy.communityChosen;
            while (chosen && room < pick.code.Length && copy.customAdventures.Count > 0)
            {
                room += copy.customAdventures[^1].Length;
                copy.customAdventures.RemoveAt(copy.customAdventures.Count - 1);
            }
            if (kind != null && pick.kind != kind || pick.code.Length > room) copy.communityPicks.RemoveAt(i--);
            else room -= pick.code.Length;
        }
    }
}
