using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

// What a run did. Also the sum of all runs, which opens new things. The names are the counters of content.json.
[Serializable]
public sealed class RogueTally
{
    public int runs, deaths, wins, rooms, best, kills, elites, bosses, armorBreaks, fusions, maxLevel, chain, flawless,
        curses, relics, hearts, refused, sparks, movedKills, critKills, coopRooms;

    static readonly Dictionary<string, FieldInfo> fields = Fields();
    static Dictionary<string, FieldInfo> Fields()
    {
        var map = new Dictionary<string, FieldInfo>();
        foreach (var field in typeof(RogueTally).GetFields(BindingFlags.Public | BindingFlags.Instance)) map.Add(field.Name, field);
        return map;
    }

    public static bool Knows(string counter) => fields.ContainsKey(counter);
    public int Get(string counter) => fields.TryGetValue(counter, out var field) ? (int)field.GetValue(this) : 0;

    // Records keep the highest value. The rest adds up.
    public void Add(RogueTally run)
    {
        foreach (var pair in fields)
        {
            int before = (int)pair.Value.GetValue(this), more = (int)pair.Value.GetValue(run);
            pair.Value.SetValue(this, pair.Key is "best" or "chain" ? Mathf.Max(before, more) : before + more);
        }
    }

    // What came after an earlier moment of the same run.
    public RogueTally Without(RogueTally earlier)
    {
        var rest = Copy();
        foreach (var pair in fields)
            if (pair.Key is not ("best" or "chain")) pair.Value.SetValue(rest, Mathf.Max(0, (int)pair.Value.GetValue(this) - (int)pair.Value.GetValue(earlier)));
        return rest;
    }

    public RogueTally Copy() => JsonUtility.FromJson<RogueTally>(JsonUtility.ToJson(this));
}

[Serializable] public sealed class RogueCounted { public int seed, sparks; public RogueTally tally = new(); }

// Kept in the profile of the player. Nothing here is ever lost by dying.
[Serializable]
public sealed class RogueProfile
{
    public RogueTally tally = new();
    public int wallet;
    public List<string> upgrades = new();   // One entry for each level bought.
    public List<string> seen = new();       // Unlocks the player has already been told about.
    public List<string> found = new();      // Relics, curses and fusions met in a run.
    public List<int> characters = new(), skins = new(); // The choice of every seat. The other modes keep their own.
    public float bestTime;
    public bool everything; // Only the shortcut of the test builds sets it. The counters stay as they are.
    public List<RogueCounted> counted = new(); // What each of the last runs has already brought. A run may be left and go on many times.

    public static bool Opens(string unlock, RogueTally tally) => Progress(unlock, tally) >= 1f;

    public static (string counter, int goal) Goal(string unlock)
    {
        int colon = unlock?.IndexOf(':') ?? -1;
        return colon > 0 && int.TryParse(unlock.Substring(colon + 1), out int goal) ? (unlock.Substring(0, colon), goal) : ("", 0);
    }

    public static float Progress(string unlock, RogueTally tally)
    {
        var (counter, goal) = Goal(unlock);
        return goal <= 0 ? 1f : Mathf.Clamp01((float)tally.Get(counter) / goal);
    }

    // About how much of each counter one run gives. Only to tell which door takes longer to open.
    static readonly Dictionary<string, float> perRun = new()
    {
        ["runs"] = 1f, ["deaths"] = 0.8f, ["wins"] = 0.2f, ["rooms"] = 8f, ["best"] = 2f, ["kills"] = 40f, ["elites"] = 1.2f, ["bosses"] = 0.7f, ["armorBreaks"] = 8f,
        ["fusions"] = 0.4f, ["maxLevel"] = 0.6f, ["chain"] = 1.5f, ["flawless"] = 4f, ["curses"] = 0.7f, ["relics"] = 2f, ["hearts"] = 1f, ["refused"] = 1f,
        ["sparks"] = 25f, ["movedKills"] = 5f, ["critKills"] = 4f, ["coopRooms"] = 4f
    };

    // How many runs it takes to open something. Zero when it is open from the start.
    public static float Effort(string unlock)
    {
        var (counter, goal) = Goal(unlock);
        return goal <= 0 ? 0f : goal / (perRun.TryGetValue(counter, out float many) ? many : 1f);
    }

    // Common first, and inside each rarity the ones that open first. The files keep their own order.
    public static RogueItem[] ByRarity(RogueItem[] items) =>
        items.OrderBy(item => item.rarity).ThenBy(item => Effort(item.unlock)).ToArray();

    // The good sides fill the first rows and the bad ones the last, each with the ones that open first at the beginning.
    public static RogueItem[] BySide(RogueItem[] items) =>
        items.OrderBy(item => item.kind == "boon" ? 0 : 1).ThenBy(item => Effort(item.unlock)).ToArray();

    // The bombs in the order in which they usually open. RogueBombs.All keeps its own, because the fusions are counted by it.
    public static RogueBombs.Kind[] BombsByEffort() => RogueBombs.All.OrderBy(kind => Effort(RogueContent.Bomb(kind)?.unlock)).ToArray();

    public bool Remembers(int seat) => seat > 0 && seat <= characters.Count && seat <= skins.Count;
    public void Remember(int seat, BomberCharacter character, BomberSkin skin)
    {
        while (characters.Count < seat) characters.Add(0);
        while (skins.Count < seat) skins.Add(skins.Count + 1);
        (characters[seat - 1], skins[seat - 1]) = ((int)character, (int)skin);
    }

    // The characters that this book opened, in the order that the rooms use for the ones of the achievements.
    public ushort CharacterMask() => UnlockProgress.MaskOf(folder => Has(RogueContent.Find(RogueContent.Characters, folder)));

    public bool Has(RogueItem item) => item != null && (everything || Opens(item.unlock, tally));
    public int Level(RogueItem upgrade) => upgrades.FindAll(id => id == upgrade.id).Count;
    public int Price(RogueItem upgrade) => Level(upgrade) is var level && level < upgrade.costs.Length ? upgrade.costs[level] : -1;

    public bool Buy(RogueItem upgrade)
    {
        int price = Price(upgrade);
        if (price < 0 || price > wallet || !Has(upgrade)) return false;
        wallet -= price;
        upgrades.Add(upgrade.id);
        return true;
    }

    public static string Key(RogueItem item, string kind) => kind + "/" + item.id;

    // The three shelves of the collection, with the things that open by playing.
    public static IEnumerable<(string kind, RogueItem item)> Openable()
    {
        foreach (var item in RogueContent.Characters) if (item.unlock.Length > 0) yield return ("character", item);
        foreach (var item in RogueContent.Bombs) if (item.unlock.Length > 0) yield return ("bomb", item);
        foreach (var item in RogueContent.Relics) if (item.unlock.Length > 0) yield return ("relic", item);
        foreach (var item in RogueContent.Curses) if (item.unlock.Length > 0) yield return ("curse", item);
        foreach (var item in RogueContent.Upgrades) if (item.unlock.Length > 0) yield return ("upgrade", item);
    }

    // For the testers: nothing is locked any more, and the next run does not announce all of it.
    public void OpenEverything()
    {
        everything = true;
        foreach (var (kind, item) in Openable())
            if (Key(item, kind) is var key && !seen.Contains(key)) seen.Add(key);
    }

    // Adds a finished run. Returns what it opened.
    const int MostCounted = 12;

    public List<(string kind, RogueItem item)> Finish(RogueTally run, int sparks, float seconds, int seed = 0)
    {
        if (seed != 0)
        {
            var before = counted.Find(entry => entry.seed == seed);
            counted.Remove(before);
            counted.Add(new RogueCounted { seed = seed, sparks = Mathf.Max(sparks, before?.sparks ?? 0), tally = run.Copy() });
            if (counted.Count > MostCounted) counted.RemoveAt(0);
            if (before != null)
            {
                run = run.Without(before.tally);
                sparks = Mathf.Max(0, sparks - before.sparks);
            }
        }
        tally.Add(run);
        wallet += sparks;
        if (run.wins > 0 && (bestTime <= 0f || seconds < bestTime)) bestTime = seconds;
        var opened = new List<(string, RogueItem)>();
        foreach (var (kind, item) in Openable())
        {
            string key = Key(item, kind);
            if (seen.Contains(key) || !Has(item)) continue;
            seen.Add(key);
            opened.Add((kind, item));
        }
        return opened;
    }

    // The closed door that is nearest to opening.
    public (string kind, RogueItem item, float progress) Nearest(int skip = 0)
    {
        var list = new List<(string kind, RogueItem item, float progress)>();
        foreach (var (kind, item) in Openable())
            if (!Has(item)) list.Add((kind, item, Progress(item.unlock, tally)));
        list.Sort((a, b) => b.progress.CompareTo(a.progress));
        return skip < list.Count ? list[skip] : ("", null, 0f);
    }

    public void Discover(string kind, string id)
    {
        string key = kind + "/" + id;
        if (!found.Contains(key)) found.Add(key);
    }
}
