using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Everything an effect of the roguelike mode may change. The names are the keys of content.json.
public enum RogueStat
{
    damage, fire, bombs, speed, hearts, fuse, armorBreak, eliteDamage, bossDamage, chain, crit, opener, lastStand,
    close, far, burn, chill, moved, solo, mounted, shield, revive, healRooms, luck, rerolls, choices, sparks, thorns, gold, startGold, interest, discount,
    startBomb, startRelic, startEgg, kick, punch, glove, line, blockPass, bombPass, fullFire,
    enemyHp, enemySpeed, enemyCount, enemyArmor, hiddenDoors, noHearts, dark,
    hp, armor, regen, split, bombTrail, summon, shieldPhase, rage, blink, meteor, frost,
    // Relics and curses that change how a room is played.
    pop, wealth, rush, streak, feast, coinPull, cull, lumber, shatter, wail, trophy, bulwark, payback, harvest, poise, plague, swift,
    grudge, spill, skyfall, vendetta, undying,
    critDamage
}

// A sum of effects. Reading a value never allocates.
public sealed class RogueStats
{
    static readonly int count = Enum.GetValues(typeof(RogueStat)).Length;
    readonly float[] values = new float[count];

    public float this[RogueStat stat] => values[(int)stat];
    public bool Has(RogueStat stat) => values[(int)stat] > 0f;
    public int Whole(RogueStat stat) => Mathf.RoundToInt(values[(int)stat]);

    public RogueStats Clear() { Array.Clear(values, 0, values.Length); return this; }

    public RogueStats Add(string effects, float times = 1f)
    {
        foreach (var (stat, value) in Read(effects))
            // Healing every four rooms is better than every five. Two of them do not add up, and neither do the meals.
            values[(int)stat] = stat is RogueStat.healRooms or RogueStat.feast && values[(int)stat] > 0f ? Mathf.Min(values[(int)stat], value) : values[(int)stat] + value * times;
        return this;
    }

    public static IEnumerable<(RogueStat stat, float value)> Read(string effects)
    {
        if (string.IsNullOrEmpty(effects)) yield break;
        foreach (string part in effects.Split(';'))
        {
            int colon = part.IndexOf(':');
            if (colon > 0 && Enum.TryParse(part.Substring(0, colon).Trim(), out RogueStat stat) &&
                float.TryParse(part.Substring(colon + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                yield return (stat, value);
        }
    }
}

[Serializable]
public sealed class RogueItem
{
    public string id = "", effects = "", drawback = "", unlock = "", kind = "", icon = "", art = "";
    public string[] name = Array.Empty<string>(), desc = Array.Empty<string>();
    public int rarity = 1, tier = 1;
    public bool boss;
    public int[] costs = Array.Empty<int>();

    // An artefact always shows its name in the colour of its rarity, the same as the ground of its icon.
    public string Name => InColour(Pick(name, id));
    // With the word for its rarity, where there is a choice to make.
    public string Title => IsRelic ? Name + "  " + InColour("- " + RogueText.Get("Rarity" + Mathf.Clamp(rarity, 1, 3))) : Name;
    public bool IsRelic => Array.IndexOf(RogueContent.Relics, this) >= 0;
    string InColour(string text) => !IsRelic ? text : $"<color={(rarity <= 1 ? "#A8EC40" : rarity == 2 ? "#78B8FF" : "#FFA838")}>{text}</color>";
    public string Description => Pick(desc, "");

    // The files keep en, pt, es, ja.
    static string Pick(string[] texts, string fallback)
    {
        int slot = SaveSystem.GetLanguage() switch { GameLanguage.PortugueseBr => 1, GameLanguage.Spanish => 2, GameLanguage.Japanese => 3, _ => 0 };
        return texts == null || texts.Length == 0 ? fallback : texts[Mathf.Min(slot, texts.Length - 1)];
    }
}

[Serializable]
public sealed class RogueFoe
{
    public string id = "", role = "";
    public int[] worlds = Array.Empty<int>();
    public int world, hp = 10, armor, cost = 1, min = 1;
    public bool splits;
}

[Serializable]
public sealed class RogueLook { public int world; public string[] themes = Array.Empty<string>(), walls = Array.Empty<string>(), frames = Array.Empty<string>(), blocks = Array.Empty<string>(); }

[Serializable]
public sealed class RogueBalance
{
    public int[] roomBudget = { 3, 4, 4, 5, 6, 0, 6, 7, 6, 8, 9, 0, 9, 10, 8, 11, 12, 0 };
    public float[] hpScale = { 1f, 1.1f, 1.2f, 1.4f, 1.6f, 1.8f, 2f, 2.3f, 2.6f, 3f, 3.4f, 3.8f, 4.3f, 4.8f, 5.4f, 6f, 6.7f, 7.5f };
    public int[] eliteHp = { 90, 280, 700 }, bossHp = { 160, 480, 1200 }, bossLevel = { 0, 0, 2 };
    public float[] duelPause = { 0.2f, 0.36f }; // Seconds between two decisions of a duelist, by world.
    public int damageStep = 20, sparkRoom = 3, sparkElite = 10, sparkBoss = 25, coopHp = 45, coopBudget = 30;
    // Coins: for every point of cost of an enemy, for the strong ones, for a purse, for a tile, and how many tiles in a hundred hide some.
    public int[] goldEnemy = { 1, 1, 1 }, goldElite = { 8, 12, 16 }, goldBoss = { 12, 18, 0 }, goldPurse = { 16, 24, 32 }, goldTile = { 1, 2, 2 };
    public int goldChance = 8, priceBomb = 22, priceDamage = 14, priceHeart = 18, priceSkill = 16, priceEgg = 12, priceBasic = 12;
    public int[] priceRelic = { 16, 24, 34 }, priceWorld = { 100, 150, 200 }; // The second one in percent.

    public static T At<T>(T[] list, int index) => list[Mathf.Clamp(index, 0, list.Length - 1)];
}

// What the designers wrote. Loaded once, the first time the mode needs it.
public static class RogueContent
{
    [Serializable]
    sealed class Book
    {
        public RogueItem[] characters = Array.Empty<RogueItem>(), relics = Array.Empty<RogueItem>(), curses = Array.Empty<RogueItem>(),
            upgrades = Array.Empty<RogueItem>(), modifiers = Array.Empty<RogueItem>(), bombs = Array.Empty<RogueItem>();
    }

    [Serializable]
    sealed class Roster
    {
        public RogueLook[] looks = Array.Empty<RogueLook>();
        public RogueFoe[] enemies = Array.Empty<RogueFoe>(), elites = Array.Empty<RogueFoe>();
    }

    static Book book;
    static Roster roster;
    static RogueBalance balance;
    static List<RogueRoom> rooms;

    static T Read<T>(string file) where T : new()
    {
        var text = Resources.Load<TextAsset>("Roguelike/" + file);
        if (!text) { Debug.LogError("Missing Roguelike/" + file); return new T(); }
        return JsonUtility.FromJson<T>(text.text) ?? new T();
    }

    static Book Content => book ??= Read<Book>("content");
    static Roster Foes => roster ??= Read<Roster>("enemies");
    public static RogueBalance Balance => balance ??= Read<RogueBalance>("balance");

    public static RogueItem[] Characters => Content.characters;
    public static RogueItem[] Relics => Content.relics;
    public static RogueItem[] Curses => Content.curses;
    public static RogueItem[] Upgrades => Content.upgrades;
    public static RogueItem[] Modifiers => Content.modifiers;
    public static RogueItem[] Bombs => Content.bombs;
    public static RogueItem Bomb(RogueBombs.Kind kind) => Find(Bombs, kind.ToString()); // Their ids are the names of the kinds.
    public static RogueFoe[] Enemies => Foes.enemies;
    public static RogueFoe[] Elites => Foes.elites;
    public static RogueLook[] Looks => Foes.looks;

    public static List<RogueRoom> Rooms
    {
        get
        {
            if (rooms != null) return rooms;
            var text = Resources.Load<TextAsset>("Roguelike/rooms");
            return rooms = RogueRoom.Parse(text ? text.text : "");
        }
    }

    public static RogueItem Find(RogueItem[] list, string id) => Array.Find(list, item => item.id == id);

    public static RogueItem Character(BomberCharacter character) => Find(Characters, BomberSkinResourceCatalog.GetCharacterFolderName(character));

    public static RogueFoe Foe(string id) => Array.Find(Enemies, foe => foe.id == id) ?? Array.Find(Elites, foe => foe.id == id);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        book = null;
        roster = null;
        balance = null;
        rooms = null;
    }
}
