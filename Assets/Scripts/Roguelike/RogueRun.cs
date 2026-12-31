using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RoguePrize { None, Basics, Bomb, Fire, Speed, Damage, Heart, Egg, Relic, Special, Skill, Sparks, Curse, Coins }
public enum RoguePhase { Fight, Prize, Lost, Won }
public enum RogueStop { None, Shop, Gift } // The quiet room between room 5 and the rival.

[Serializable] public sealed class RogueOwnedBomb { public int kind, level; }

// Everything one player carries in a run, besides the usual bombs, fire and speed.
[Serializable]
public sealed class RoguePlayer
{
    public int id, damage, shield, revives, rerolls, healSteps;
    public int feed; // Enemies that fell since the last heart they paid.
    public float gold; // A coin counts for everybody, but each one pays from their own purse.
    public string character = "Bomberman";
    public bool passive, fused, picked, ready;
    public List<RogueOwnedBomb> bombs = new();
    public List<int> taken = new(); // The places of the prizes this player already took here.
    public bool spare; // The level that an elite or a rival left had no bomb to go to. The next new bomb brings it.
    public List<string> relics = new(), boons = new(), banes = new();
    public int door = -1;
    [NonSerialized] public RogueStats stats;
    public int Coins => Mathf.FloorToInt(gold + 0.001f);

    public RogueOwnedBomb Bomb(RogueBombs.Kind kind) => bombs.Find(owned => owned.kind == (int)kind);
}

[Serializable]
public sealed class RogueOffer
{
    public int prize, cell, bomb;
    public int price; // Only in the shop.
    public int stop;  // A door to the shop or to the free item.
    public string item = "", second = ""; // A relic, or the good and the bad side of a curse.
    public bool danger, rare;
    public RoguePrize Prize => (RoguePrize)prize;
    public RogueStop Stop => (RogueStop)stop;
}

// The state that every peer reads. The one who decides the game writes it and sends it whole.
[Serializable]
public sealed class RogueState
{
    public int seed, room, phase, prize, sparks, revision, more, stop;
    public int reroll = -1; // Where the two arrows for other doors lie.
    public bool danger, extraPick, leaving; // Leaving: somebody already went through a door.
    public float seconds, doorTimer;
    public string plan = "", boss = "", owner = "";
    public List<string> modifiers = new(), recent = new();
    public List<int> fallen = new(); // Who sits this room out.
    public List<RogueOffer> prizes = new(), doors = new();
    public List<RoguePlayer> players = new();
    public RogueTally tally = new();
    public RoguePhase Phase => (RoguePhase)phase;
    public RoguePrize Prize => (RoguePrize)prize;
    public RogueStop Stop => (RogueStop)stop;
}

// A run of the roguelike mode: three worlds of six rooms, one life, and what the players became on the way.
// It plays each room through the adventure stages, so arenas, enemies and co-op work as they do there.
public static class RogueRun
{
    public const string HubScene = "RogueHub";
    public const int Worlds = 3, RoomsPerWorld = 6, EliteRoom = 3, Rooms = Worlds * RoomsPerWorld;
    public const int BasePoints = 10; // What one plain explosion takes.

    public static bool Active { get; private set; }
    public static RogueState State { get; private set; } = new();
    public static RogueRooms.Plan Plan { get; private set; }
    // What the last run opened, for the screen that follows it.
    public static List<(string kind, RogueItem item)> Opened { get; private set; } = new();
    public static bool Counted { get; private set; }
    public static bool NewRecord { get; private set; }

    public static int World => State.room / RoomsPerWorld + 1;
    public static int Place => State.room % RoomsPerWorld + 1;
    public static bool IsElite => Place == EliteRoom;
    public static bool IsBoss => Place == RoomsPerWorld;
    // The first room pays twice: a special bomb, and then something simpler with the doors.
    static bool Opening => State.room == 0 && State.Prize == RoguePrize.Special;
    public static bool Decides => NetSync.ShouldSimulateLocally;
    static RogueBalance Balance => RogueContent.Balance;

    // The progress of this machine. In an online room the owner lends theirs to the run.
    public static RogueProfile Own => SaveSystem.PersonalProfile.rogue ??= new RogueProfile();
    static RogueProfile Host => SaveSystem.Data.rogue ??= new RogueProfile();

    internal const string EverythingMark = ",*";

    // What the owner of a room bought while everybody waited in the menu of the mode.
    internal static void Lend(string upgrades)
    {
        if (upgrades == null || ReferenceEquals(Host, Own)) return;
        if (upgrades.EndsWith(EverythingMark, StringComparison.Ordinal)) Host.everything = true; // The owner is a tester who opened all of it.
        Host.upgrades = new List<string>(upgrades.Split(',', StringSplitOptions.RemoveEmptyEntries)).FindAll(id => RogueContent.Find(RogueContent.Upgrades, id) != null);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Active = false;
        State = new RogueState();
        Plan = null;
        world = null;
        Opened = new List<(string, RogueItem)>();
        SceneManager.sceneLoaded -= SceneLoaded;
    }

    // ----- Beginning -----

    // Goes on with a kept run, from the moment in which it was left.
    public static bool Resume(RogueSnapshot moment, IReadOnlyList<int> players)
    {
        if (!RogueSave.Seat(moment, players) || CustomStage.FromJson(moment.stage) is not { } stage) return false;
        Gather(players);
        State = moment.state;
        // The workshop of the beginning counts. What was bought since then is for the next run.
        if (State.owner.Length == 0) State.owner = ",";
        State.leaving = false;
        State.doorTimer = 0f;
        foreach (var build in State.players) build.door = -1;
        State.fallen ??= new List<int>();
        Active = true;
        ResetCount();
        world = null;
        Plan = new RogueRooms.Plan
        {
            stage = stage, room = State.plan, elite = moment.elite, reward = moment.reward, doors = moment.doors, extraArmor = moment.extraArmor,
            eliteFoe = Array.Find(RogueContent.Elites, foe => foe.id == moment.eliteFoe) ?? Array.Find(RogueContent.Enemies, foe => foe.id == moment.eliteFoe)
        };
        RogueSave.Prepare(moment);
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        AdventureSession.OpenRogueRoom(stage, State.room);
        return true;
    }

    static void Gather(IReadOnlyList<int> players)
    {
        PlayerPersistentStats.EnsureSessionBooted();
        if (GameSession.Instance == null) new GameObject("GameSession").AddComponent<GameSession>(); // The hub opened without the title before it.
        if (GameSession.Instance != null)
        {
            GameSession.Instance.EndBattleMatch();
            GameSession.Instance.ResetNormalGameLivesSession();
            GameSession.Instance.SetActivePlayerIds(new List<int>(players));
        }
        PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
    }

    public static void Begin(IReadOnlyList<int> players, int seed = 0)
    {
        Gather(players);
        RogueSave.Drop(); // One run at a time.
        // The rooms of the last run wait a while before they come back.
        State = new RogueState { seed = seed != 0 ? seed : UnityEngine.Random.Range(1, int.MaxValue), recent = seed != 0 ? new List<string>() : new List<string>(State.recent) };
        State.owner = Freeze(Host.upgrades);
        Active = true;
        ResetCount();
        world = null;
        State.tally.runs = 1;
        var dice = RogueRooms.Dice(State.seed, 0, 3);
        foreach (int id in players)
        {
            var saved = PlayerPersistentStats.Get(id);
            var character = RogueContent.Character(saved.Character);
            var build = new RoguePlayer { id = id, character = character?.id ?? "Bomberman", passive = Host.Has(character) };
            State.players.Add(build);
            var stats = Stats(id);
            build.revives = stats.Whole(RogueStat.revive);
            build.rerolls = stats.Whole(RogueStat.rerolls);
            build.gold = stats[RogueStat.startGold];
            Equip(build, saved);
            for (int i = 0; i < stats.Whole(RogueStat.startRelic); i++) if (DrawRelics(dice, 1, 0) is { Count: > 0 } found) Take(build, found[0], null); // The bodies of the last run are still around.
            if (stats.Has(RogueStat.startBomb)) { var kinds = Array.FindAll(RogueBombs.All, OpensBomb); RogueBombs.Give(build, kinds[dice.Next(kinds.Length)]); }
            if (stats.Has(RogueStat.startEgg)) saved.MountedLouie = StageBoss.Mounts[1 + dice.Next(7)];
        }
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        State.prize = (int)RoguePrize.Special;
        Open();
    }

    static void ResetCount()
    {
        Counted = NewRecord = false;
        // Closing the game keeps what the run earned, like leaving through the menu.
        Application.quitting -= Count;
        Application.quitting += Count;
        Opened = new List<(string, RogueItem)>();
    }

    // The skills that a character or the workshop gives from the first room on.
    public static IEnumerable<ItemType> StartItems(RogueStats stats)
    {
        foreach (var (stat, item) in skillStats) if (stats.Has(stat)) yield return item;
    }

    static void Equip(RoguePlayer build, PlayerPersistentStats.PlayerState saved)
    {
        var stats = Stats(build.id);
        PlayerPersistentStats.ResetGameplayStateKeepingSkin(saved);
        saved.Life = 1 + Mathf.Max(0, stats.Whole(RogueStat.hearts));
        saved.BombAmount = Mathf.Clamp(1 + stats.Whole(RogueStat.bombs), 1, PlayerPersistentStats.MaxBombAmount);
        saved.ExplosionRadius = Mathf.Clamp(1 + stats.Whole(RogueStat.fire), 1, PlayerPersistentStats.MaxExplosionRadius);
        saved.SpeedInternal = PlayerPersistentStats.ClampSpeedInternal(PlayerPersistentStats.BaseSpeedNormal + PlayerPersistentStats.SpeedStep * stats.Whole(RogueStat.speed));
        foreach (var (stat, item) in skillStats)
            if (stats.Has(stat)) PlayerPersistentStats.Take(saved, item);
    }

    static readonly (RogueStat stat, ItemType item)[] skillStats =
    {
        (RogueStat.kick, ItemType.BombKick), (RogueStat.punch, ItemType.BombPunch), (RogueStat.glove, ItemType.PowerGlove), (RogueStat.line, ItemType.LineBomb),
        (RogueStat.blockPass, ItemType.DestructiblePass), (RogueStat.bombPass, ItemType.BombPass), (RogueStat.fullFire, ItemType.FullFire)
    };

    // ----- Rooms -----

    static void Open()
    {
        var sum = WorldStats;
        bool calm = State.Stop != RogueStop.None;
        Plan = calm ? RogueRooms.BuildStop(State.seed, State.room, State.Stop, State.players.Count)
            : RogueRooms.Build(State.seed, State.room, State.danger, State.players.Count, sum.Whole(RogueStat.enemyCount), sum.Has(RogueStat.dark), State.recent);
        if (Plan == null) { Leave(); return; }
        State.plan = Plan.room;
        if (!calm) State.recent.Add(Plan.room);
        if (State.recent.Count > 12) State.recent.RemoveAt(0);
        State.phase = (int)(calm ? RoguePhase.Prize : RoguePhase.Fight);
        State.prizes.Clear();
        State.doors.Clear();
        State.reroll = -1;
        State.doorTimer = 0f;
        State.modifiers.Clear();
        if (IsElite || IsBoss) DrawModifiers();
        State.boss = IsBoss ? StageBoss.Name((BomberCharacter)Plan.stage.bossCharacter) : "";
        foreach (var build in State.players)
        {
            build.shield = Stats(build.id).Whole(RogueStat.shield);
            build.picked = build.ready = false;
            build.taken.Clear();
            build.spare = false;
            build.door = -1;
        }
        // Nobody waits here: what there is to take and the doors are in place from the first moment.
        if (State.Stop == RogueStop.Shop) Stock();
        else if (calm) OfferPrize(State.Prize);
        AdventureSession.OpenRogueRoom(Plan.stage, State.room);
    }

    static void DrawModifiers()
    {
        var dice = RogueRooms.Dice(State.seed, State.room, 11);
        var pool = new List<RogueItem>(Array.FindAll(RogueContent.Modifiers, item => item.tier <= World && (!IsBoss || item.boss) && Opens(item)));
        // Who already won finds stronger guards: one more trick after 2 wins and another after 4.
        int count = Mathf.Min(4, (IsBoss ? World : World > 1 ? 2 : 1) + Mathf.Min(2, Host.tally.wins / 2));
        State.modifiers.AddRange(Choose(pool, count, IsElite && Plan.eliteFoe?.id == "Mageko", dice.Next).ConvertAll(item => item.id));
    }

    public static bool Hides(RogueItem item) => RogueStats.Read(item.effects).Any(effect => effect.stat is RogueStat.shieldPhase or RogueStat.blink);

    // Being out of reach is one trick, never two of them on the same guard. The dragon has its flight already.
    public static List<RogueItem> Choose(List<RogueItem> pool, int count, bool flies, Func<int, int> dice)
    {
        var result = new List<RogueItem>();
        if (flies) pool.RemoveAll(Hides);
        for (; result.Count < count && pool.Count > 0;)
        {
            var pick = pool[dice(pool.Count)];
            pool.Remove(pick);
            if (Hides(pick)) pool.RemoveAll(Hides);
            result.Add(pick);
        }
        return result;
    }

    public static void Load() => AdventureSession.Load();

    static readonly Dictionary<string, StageSong> songs = new();
    internal static StageSong SongNamed(string name) => Find(name);
    static StageSong Find(string name) => songs.TryGetValue(name, out var found) && found ? found : songs[name] = Resources.Load<StageSong>("Roguelike/" + name);
    public static StageSong HubSong => Find("Song");
    // One song for each world and one for the rivals at the end. The shop and the free item have the quiet one of the hub.
    public static StageSong Song => State.Stop != RogueStop.None ? HubSong : Find(IsBoss ? "SongBoss" : "SongWorld" + World);

    // Leaving through a door. The players were already saved by the stage.
    public static void NextRoom(RogueOffer door)
    {
        // Who fell waits until the friends beat the rival at the end of a world.
        State.fallen = QuickDirector.WhoStaysOut(State.players.ConvertAll(build => build.id), IsBoss && State.Stop == RogueStop.None);
        // The quiet room belongs to the place before it. Only a fight counts as one more.
        State.stop = door.stop;
        if (door.stop == 0) State.room++;
        State.prize = door.prize;
        State.danger = door.danger;
        State.extraPick = State.leaving = false;
        Open();
        Load();
    }

    // ----- Numbers -----

    static RogueStats world;

    public static void Changed()
    {
        world = null;
        foreach (var build in State.players) build.stats = null;
        State.revision++;
    }

    public static RoguePlayer Player(int id) => State.players.Find(build => build.id == id);

    static readonly RogueStats nothing = new();

    public static RogueStats Stats(int id)
    {
        var build = Player(id);
        if (build == null) return nothing;
        if (build.stats != null) return build.stats;
        var stats = new RogueStats();
        if (build.passive) stats.Add(RogueContent.Find(RogueContent.Characters, build.character)?.effects);
        foreach (string level in Upgrades()) stats.Add(RogueContent.Find(RogueContent.Upgrades, level)?.effects);
        foreach (string relic in build.relics) stats.Add(RogueContent.Find(RogueContent.Relics, relic)?.effects);
        foreach (string side in build.boons) stats.Add(Side(side)?.effects);
        foreach (string side in build.banes) stats.Add(Side(side)?.effects);
        return build.stats = stats;
    }

    static RogueItem Side(string id) => RogueContent.Find(RogueContent.Curses, id);

    // The workshop of the owner of the run. Peers receive it with the state.
    static IEnumerable<string> Upgrades()
    {
        return State.owner.Split(',', StringSplitOptions.RemoveEmptyEntries);
    }

    // The workshop is written down once, when a run begins. Sparks spent later only count for the next one.
    public static string Freeze(List<string> upgrades) => upgrades.Count > 0 ? string.Join(",", upgrades) : ",";

    // The levels that this run began with, whoever owns it.
    public static int LevelInRun(RogueItem upgrade)
    {
        int levels = 0;
        foreach (string id in Upgrades()) if (id == upgrade.id) levels++;
        return levels;
    }

    // A run that was left waits here. What the workshop sells now is not for it.
    internal static bool KeptSomewhere => NetSync.IsOnline ? BombermanNetworkManager.RogueAsked.kept : RogueSave.Kept() != null;

    // What the curses and the workshop do to the enemies. In a group the strongest one counts, it does not add up.
    public static RogueStats WorldStats
    {
        get
        {
            if (world != null) return world;
            world = new RogueStats();
            foreach (RogueStat stat in new[] { RogueStat.enemyHp, RogueStat.enemySpeed, RogueStat.enemyCount, RogueStat.enemyArmor, RogueStat.hiddenDoors, RogueStat.noHearts, RogueStat.dark, RogueStat.discount,
                RogueStat.grudge, RogueStat.skyfall, RogueStat.vendetta, RogueStat.undying })
            {
                float most = 0f, least = 0f;
                foreach (var build in State.players)
                {
                    most = Mathf.Max(most, Stats(build.id)[stat]);
                    least = Mathf.Min(least, Stats(build.id)[stat]);
                }
                world.Add(FormattableString.Invariant($"{stat}:{most + least}"));
            }
            return world;
        }
    }

    public static float HpScale => RogueBalance.At(Balance.hpScale, State.room) * (1f + Balance.coopHp / 100f * (State.players.Count - 1)) * Mathf.Max(0.2f, 1f + WorldStats[RogueStat.enemyHp] / 100f);

    // ----- Prizes -----

    // What this run did already counts, so something new may show up in the next room.
    static bool Opens(RogueItem item)
    {
        if (item == null || item.unlock.Length == 0 || Host.Has(item)) return item != null;
        var sum = Host.tally.Copy();
        sum.Add(State.tally);
        return RogueProfile.Opens(item.unlock, sum);
    }

    // Two kinds are open from the start, so there is always something to fuse.
    static bool OpensBomb(RogueBombs.Kind kind) => Opens(RogueContent.Bomb(kind));
    static List<RogueBombs.Kind> OfferedBombs() => RogueBombs.Offered(State.players, OpensBomb);

    public static List<string> DrawRelics(System.Random dice, int count, float luck)
    {
        var pool = new List<RogueItem>(Array.FindAll(RogueContent.Relics, item => Opens(item) && !State.players.TrueForAll(build => build.relics.Contains(item.id)) && Payable(item)));
        var result = new List<string>();
        while (result.Count < count && pool.Count > 0)
        {
            float Weight(RogueItem item) => item.rarity switch { 1 => 6f, 2 => 3f * (1f + luck / 100f), _ => 1f * (1f + luck / 50f) };
            float total = 0f;
            foreach (var item in pool) total += Weight(item);
            float roll = (float)dice.NextDouble() * total;
            int pick = 0;
            while (pick < pool.Count - 1 && (roll -= Weight(pool[pick])) > 0f) pick++;
            result.Add(pool[pick].id);
            pool.RemoveAt(pick);
        }
        return result;
    }

    // What asks for a bomb is only for who has one to give.
    static bool Payable(RogueItem item) =>
        new RogueStats().Add(item.effects)[RogueStat.bombs] >= 0f || State.players.Exists(build => PlayerPersistentStats.GetRuntime(build.id).BombAmount > 1);

    static float Luck()
    {
        float luck = State.danger ? 60f : 0f;
        foreach (var build in State.players) luck = Mathf.Max(luck, Stats(build.id)[RogueStat.luck] + (State.danger ? 60f : 0f));
        return luck;
    }

    // Called when the last enemy falls.
    public static void Clear()
    {
        if (State.Phase != RoguePhase.Fight) return;
        State.phase = (int)RoguePhase.Prize;
        State.tally.rooms++;
        State.tally.best = Mathf.Max(State.tally.best, State.room + 1);
        if (State.players.Count > 1) State.tally.coopRooms++;
        float bonus = 0f;
        float tax = 0f;
        foreach (var build in State.players)
        {
            bonus = Mathf.Max(bonus, Stats(build.id)[RogueStat.sparks]);
            tax = Mathf.Min(tax, Stats(build.id)[RogueStat.sparks]);
        }
        Earn((Balance.sparkRoom + State.room / 3 + (IsBoss ? Balance.sparkBoss : IsElite ? Balance.sparkElite : 0)) * (State.danger ? 1.5f : 1f) * Mathf.Max(0.25f, 1f + (bonus + tax) / 100f));
        foreach (var build in State.players) build.gold += Stats(build.id)[RogueStat.interest];
        if (IsElite) State.tally.elites++;
        if (IsBoss) State.tally.bosses++;
        State.more = 0;
        if (IsElite || IsBoss)
            foreach (var build in State.players)
            {
                build.spare = State.Prize == RoguePrize.Special && RogueBombs.NothingToRaise(build);
                if (RogueBombs.Evolve(build, State.tally)) State.more = 1;
                // The promised bomb is used up here, so there is nothing to collect.
                else if (State.Prize == RoguePrize.Special && RogueBombs.Complete(build, State.tally)) { State.more = 1; build.picked = true; }
            }
        if (State.room == Rooms - 1)
        {
            // The last rival has nothing to give but what stays after the run.
            if (State.Prize == RoguePrize.Sparks) Earn(Balance.sparkRoom * 4f);
            State.phase = (int)RoguePhase.Won;
            State.tally.wins = 1;
            Changed();
            return;
        }
        // A rival leaves what its door promised. The deals come after it, and the doors after them. The first room has two choices as well.
        if (State.players.Exists(build => build.picked) && State.players.TrueForAll(build => build.picked || !RogueDirector.Alive(build.id))) Settle();
        else OfferPrize(State.Prize, !IsBoss && !Opening);
        Changed();
    }

    // ----- Coins and the shop -----

    public static void AddGold(float value)
    {
        foreach (var build in State.players) build.gold += value * Mathf.Max(0f, 1f + Stats(build.id)[RogueStat.gold] / 100f);
        Changed();
    }

    public static int GoldOf(int[] list) => RogueBalance.At(list, World - 1);

    public static int Price(RoguePrize prize, int rarity = 1)
    {
        int price = prize switch
        {
            RoguePrize.Relic => RogueBalance.At(Balance.priceRelic, rarity - 1), RoguePrize.Special => Balance.priceBomb, RoguePrize.Damage => Balance.priceDamage,
            RoguePrize.Heart => Balance.priceHeart, RoguePrize.Skill => Balance.priceSkill, RoguePrize.Egg => Balance.priceEgg, _ => Balance.priceBasic
        };
        return Mathf.Clamp(Mathf.RoundToInt(price * RogueBalance.At(Balance.priceWorld, World - 1) / 100f * (1f - WorldStats[RogueStat.discount] / 100f)), 1, 999);
    }

    public const int StockSize = 6;

    // Something for every purse. A bigger group finds more on the floor, because what is sold is gone.
    static void Stock()
    {
        State.prizes.Clear();
        var dice = RogueRooms.Dice(State.seed, State.room, 2061);
        void Sell(RoguePrize prize, string item = "", int bomb = 0)
        {
            Offer(prize, item, bomb);
            State.prizes[^1].price = Price(prize, RogueContent.Find(RogueContent.Relics, item)?.rarity ?? 1);
        }
        int extra = State.players.Count - 1;
        foreach (string relic in DrawRelics(dice, 2 + (extra + 1) / 2, Luck())) Sell(RoguePrize.Relic, relic);
        var kinds = OfferedBombs();
        if (kinds.Count > 0) Sell(RoguePrize.Special, "", (int)kinds[dice.Next(kinds.Count)]);
        Sell(RoguePrize.Damage);
        bool hearts = !WorldStats.Has(RogueStat.noHearts);
        if (hearts) Sell(RoguePrize.Heart);
        if (extra > 0) Sell(hearts ? RoguePrize.Heart : RoguePrize.Damage);
        var small = new List<(RoguePrize prize, int bomb)> { (RoguePrize.Bomb, 0), (RoguePrize.Fire, 0), (RoguePrize.Speed, 0), (RoguePrize.Egg, 0) };
        small.RemoveAll(entry => State.players.TrueForAll(build => Full(build.id, entry.prize)));
        int skill = dice.Next(skillItems.Length);
        if (!State.players.TrueForAll(build => HasSkill(build.id, skill))) small.Add((RoguePrize.Skill, skill));
        while (small.Count > 0 && State.prizes.Count < StockSize + extra)
        {
            int pick = dice.Next(small.Count);
            Sell(small[pick].prize, "", small[pick].bomb);
            small.RemoveAt(pick);
        }
        // One long row in front of the counter, and the rest of a big stock in a second one.
        for (int i = 0; i < State.prizes.Count; i++)
        {
            int row = i / StockSize, many = Mathf.Min(StockSize, State.prizes.Count - row * StockSize);
            State.prizes[i].cell = Plan.reward + row * 2 * CustomStage.Width + (i % StockSize) * 2 - (many - 1);
        }
        OpenDoors(dice);
    }

    // Nobody pays for something they can not use.
    public static bool CanBuy(int playerId, RogueOffer offer, GameObject body)
    {
        var build = Player(playerId);
        if (build == null || build.Coins < offer.price) return false;
        return offer.Prize switch
        {
            RoguePrize.Relic => !build.relics.Contains(offer.item),
            RoguePrize.Special => !build.fused && RogueBombs.Wants(build, (RogueBombs.Kind)offer.bomb),
            RoguePrize.Skill => !HasSkill(playerId, offer.bomb),
            RoguePrize.Egg => !(body && RogueDirector.Mounted(playerId) && body.TryGetComponent<MountEggQueue>(out var eggs) && eggs.IsFull),
            _ => !Full(playerId, offer.Prize)
        };
    }

    static void Earn(float sparks)
    {
        int whole = Mathf.Max(0, Mathf.RoundToInt(sparks));
        State.sparks += whole;
        State.tally.sparks += whole;
    }

    static readonly ItemType[] skillItems = { ItemType.BombKick, ItemType.BombPunch, ItemType.PowerGlove, ItemType.LineBomb, ItemType.DestructiblePass, ItemType.BombPass };
    public static ItemType SkillItem(int index) => skillItems[Mathf.Clamp(index, 0, skillItems.Length - 1)];

    static void Offer(RoguePrize prize, string item = "", int bomb = 0, bool rare = false, string second = "") =>
        State.prizes.Add(new RogueOffer { prize = (int)prize, item = item, bomb = bomb, rare = rare, second = second });

    // Behind a skull everybody takes two things.
    public const int DangerPrizes = 2;
    public static int PrizesEach => State.danger ? DangerPrizes : 1;

    // One thing alone lies there twice. Nobody can have the same relic twice, so gunpowder lies beside it.
    public static void Pair(List<RogueOffer> prizes)
    {
        if (prizes.Count != 1) return;
        var one = prizes[0];
        prizes.Add(one.Prize == RoguePrize.Relic ? new RogueOffer { prize = (int)RoguePrize.Damage } : new RogueOffer { prize = one.prize, bomb = one.bomb });
    }

    // Writes down what a player took. What nobody can take any more goes away.
    public static void Mark(RogueState state, RoguePlayer build, RogueOffer offer, int each, Predicate<int> alive)
    {
        build.taken.Add(offer.cell);
        build.picked = build.taken.Count >= each || state.prizes.TrueForAll(other => build.taken.Contains(other.cell));
        state.prizes.RemoveAll(other => state.players.TrueForAll(one => one.picked || one.taken.Contains(other.cell) || !alive(one.id)));
    }

    static void OfferPrize(RoguePrize prize, bool doors = true)
    {
        State.prizes.Clear();
        var dice = RogueRooms.Dice(State.seed, State.room, 21 + State.revision % 7 + State.stop * 1000);
        switch (prize)
        {
            case RoguePrize.Basics:
                Offer(RoguePrize.Bomb);
                Offer(RoguePrize.Fire);
                Offer(RoguePrize.Speed);
                OfferSkills(dice, 2);
                break;
            case RoguePrize.Relic:
                int more = 0;
                foreach (var build in State.players) more = Mathf.Max(more, Stats(build.id).Whole(RogueStat.choices));
                var relics = DrawRelics(dice, Mathf.Clamp(3 + more, 1, 5), Luck());
                foreach (string relic in relics) Offer(prize, relic);
                if (relics.Count == 0) Offer(RoguePrize.Damage);
                break;
            case RoguePrize.Special:
                var kinds = OfferedBombs();
                while (kinds.Count > 3) kinds.RemoveAt(dice.Next(kinds.Count));
                foreach (var kind in kinds) Offer(prize, "", (int)kind);
                if (kinds.Count == 0) Offer(RoguePrize.Damage, rare: !State.danger);
                break;
            case RoguePrize.Skill:
                OfferSkills(dice, 3);
                if (State.prizes.Count == 0) Offer(RoguePrize.Speed);
                break;
            default:
                Offer(prize);
                break;
        }
        if (State.danger) Pair(State.prizes);
        Spread(State.prizes);
        if (doors) OpenDoors(dice);
    }

    // Only what somebody in the group still lacks.
    static void OfferSkills(System.Random dice, int most)
    {
        var skills = new List<int>();
        for (int i = 0; i < skillItems.Length; i++) if (!State.players.TrueForAll(build => HasSkill(build.id, i))) skills.Add(i);
        while (skills.Count > most) skills.RemoveAt(dice.Next(skills.Count));
        foreach (int skill in skills) Offer(RoguePrize.Skill, "", skill);
    }

    public static int Skills => skillItems.Length;
    public static bool HasSkill(int id, int skill)
    {
        var state = PlayerPersistentStats.GetRuntime(id);
        return skillItems[skill] switch
        {
            ItemType.BombKick => state.CanKickBombs, ItemType.BombPunch => state.CanPunchBombs, ItemType.PowerGlove => state.HasPowerGlove,
            ItemType.LineBomb => state.HasLineBomb, ItemType.DestructiblePass => state.CanPassDestructibles, _ => state.CanPassBombs
        };
    }

    // The sides of a deal that nobody in the group carries yet. What somebody took does not come back in the same run.
    public static List<RogueItem> FreshSides(List<RoguePlayer> players, string kind, Predicate<RogueItem> open) =>
        new(Array.FindAll(RogueContent.Curses, item => item.kind == kind && open(item) && !players.Exists(build => build.boons.Contains(item.id) || build.banes.Contains(item.id))));

    // Three deals, each with a good side and a price that has nothing to do with it.
    static void OfferCurses()
    {
        State.prizes.Clear();
        var dice = RogueRooms.Dice(State.seed, State.room, 31);
        var boons = FreshSides(State.players, "boon", Opens);
        var banes = FreshSides(State.players, "bane", Opens);
        for (int i = 0; i < 3 && boons.Count > 0 && banes.Count > 0; i++)
        {
            var good = boons[dice.Next(boons.Count)];
            boons.Remove(good);
            // A deal must not cancel itself.
            var fair = banes.FindAll(bane => !Shares(good, bane));
            var bad = (fair.Count > 0 ? fair : banes)[dice.Next(fair.Count > 0 ? fair.Count : banes.Count)];
            banes.Remove(bad);
            Offer(RoguePrize.Curse, good.id, 0, false, bad.id);
        }
        Spread(State.prizes);
        if (State.prizes.Count == 0) OpenDoors(dice);
    }

    static bool Shares(RogueItem one, RogueItem two)
    {
        foreach (var (stat, _) in RogueStats.Read(one.effects))
            foreach (var (other, _) in RogueStats.Read(two.effects))
                if (stat == other) return true;
        return false;
    }

    // Side by side around the place the drawing keeps for them.
    static void Spread(List<RogueOffer> list)
    {
        int middle = Plan?.reward ?? -1;
        if (middle < 0) middle = CustomStage.Cells / 2;
        int[] shifts = list.Count switch { 1 => new[] { 0 }, 2 => new[] { -1, 1 }, 3 => new[] { -2, 0, 2 }, 4 => new[] { -3, -1, 1, 3 }, _ => new[] { -4, -2, 0, 2, 4 } };
        // The quiet room keeps a whole row free, and nobody is inside while it is made.
        if (State.Stop != RogueStop.None)
        {
            for (int i = 0; i < list.Count; i++) list[i].cell = middle + shifts[Mathf.Min(i, shifts.Length - 1)];
            return;
        }
        // A touch takes a prize, so none may stand in the way of another one.
        var cells = RogueDirector.PrizeCells(middle, System.Array.ConvertAll(list.ToArray(), offer => shifts[Mathf.Min(list.IndexOf(offer), shifts.Length - 1)]));
        for (int i = 0; i < list.Count; i++) list[i].cell = cells[i];
    }

    // The arrows for other doors find their place once the doors have theirs, see RogueDirector. Whoever just used them keeps them there.
    static void OpenDoors(System.Random dice, bool again = false)
    {
        if (!again) State.reroll = -1;
        State.doors.Clear();
        var sum = WorldStats;
        // Before the rival there is a quiet room: the shop, or one free item. Its doors lead to the rival.
        bool toStop = State.Stop == RogueStop.None && Place == RoomsPerWorld - 1;
        int next = State.room + 1, nextPlace = toStop ? 0 : next % RoomsPerWorld + 1;
        var pool = new List<(RoguePrize prize, int weight)>
        {
            (RoguePrize.Damage, 18), (RoguePrize.Bomb, 13), (RoguePrize.Fire, 13), (RoguePrize.Speed, 9), (RoguePrize.Egg, 7), (RoguePrize.Skill, 8), (RoguePrize.Coins, 7)
        };
        if (!sum.Has(RogueStat.noHearts)) pool.Add((RoguePrize.Heart, 7 + State.room / 6 * 2));
        if (DrawRelics(new System.Random(1), 1, 0f).Count > 0) pool.Add((RoguePrize.Relic, 17));
        bool wantsBomb = OfferedBombs().Count > 0;
        if (wantsBomb) pool.Add((RoguePrize.Special, 28));
        // Whoever finished every number has no use for more of it.
        pool.RemoveAll(entry => State.players.TrueForAll(build => Full(build.id, entry.prize)));
        // The hard rooms promise something better.
        if (nextPlace is EliteRoom or RoomsPerWorld) pool.RemoveAll(entry => entry.prize is RoguePrize.Speed or RoguePrize.Coins);
        // Who does not go shopping gets something to use, not something to spend.
        if (toStop) pool.RemoveAll(entry => entry.prize == RoguePrize.Coins);
        if (next == Rooms - 1 && !toStop) pool = new List<(RoguePrize prize, int weight)> { (RoguePrize.Sparks, 1) };
        int count = Mathf.Min(Plan != null && Plan.doors.Length > 0 ? Plan.doors.Length : 3, pool.Count, toStop || dice.Next(3) == 0 ? 2 : 3);
        for (int i = 0; i < count; i++)
        {
            int total = 0;
            foreach (var entry in pool) total += entry.weight;
            int roll = dice.Next(total), pick = 0;
            while (pick < pool.Count - 1 && (roll -= pool[pick].weight) >= 0) pick++;
            // The first doors of a run always show a special bomb. It is what makes this mode different.
            if (i == 0 && State.room == 0 && wantsBomb) pick = pool.FindIndex(entry => entry.prize == RoguePrize.Special);
            State.doors.Add(new RogueOffer { prize = (int)pool[pick].prize, stop = (int)(toStop ? RogueStop.Gift : RogueStop.None) });
            pool.RemoveAt(pick);
        }
        if (toStop) State.doors.Insert(dice.Next(State.doors.Count + 1), new RogueOffer { stop = (int)RogueStop.Shop });
        // A skull on the door: a harder room with a better prize. Never two, so there is always a safe way.
        if (!toStop && State.room > 2 && State.doors.Count > 1 && nextPlace is not (EliteRoom or RoomsPerWorld) && dice.Next(100) < 45)
        {
            // An egg or a skill cannot be worth double, so a skull there would lie.
            var better = State.doors.FindAll(door => door.Prize is not (RoguePrize.Egg or RoguePrize.Skill or RoguePrize.Sparks));
            if (better.Count > 0) better[dice.Next(better.Count)].danger = true;
        }
        var used = new HashSet<int>();
        foreach (var offer in State.prizes) used.Add(offer.cell);
        if (State.reroll >= 0) used.Add(State.reroll);
        RogueDirector.PlaceDoors(State.doors, Plan?.doors ?? Array.Empty<int>(), used);
        // Curtains for who bargained their sight away.
        if (sum.Has(RogueStat.hiddenDoors)) foreach (var door in State.doors) door.rare = true;
        foreach (var build in State.players) build.door = -1;
    }

    static bool Full(int id, RoguePrize prize)
    {
        var state = PlayerPersistentStats.GetRuntime(id);
        return prize switch
        {
            RoguePrize.Bomb => state.BombAmount >= PlayerPersistentStats.MaxBombAmount,
            RoguePrize.Fire => state.ExplosionRadius >= PlayerPersistentStats.MaxExplosionRadius || state.HasFullFire,
            RoguePrize.Speed => state.SpeedInternal >= PlayerPersistentStats.MaxSpeedInternal,
            _ => false
        };
    }

    // One player takes one thing. True when it was theirs to take.
    public static bool Pick(int playerId, RogueOffer offer, GameObject body)
    {
        var build = Player(playerId);
        if (build == null || offer.price == 0 && (build.picked || build.taken.Contains(offer.cell)) || State.Phase != RoguePhase.Prize || !State.prizes.Contains(offer)) return false;
        if (offer.price > 0 && !CanBuy(playerId, offer, body)) return false;
        bool grew = offer.Prize == RoguePrize.Special && (build.Bomb((RogueBombs.Kind)offer.bomb) != null || build.bombs.Count >= RogueBombs.MaxKinds);
        int times = offer.rare ? 2 : 1;
        switch (offer.Prize)
        {
            case RoguePrize.Relic:
                if (build.relics.Contains(offer.item)) return false;
                Take(build, offer.item, body);
                break;
            case RoguePrize.Special:
                var kind = (RogueBombs.Kind)offer.bomb;
                times = RogueBombs.Levels(build, kind, offer.rare);
                if (build.Bomb(kind) == null) build.spare = false;
                for (int i = 0; i < times; i++) RogueBombs.Give(build, kind, State.tally);
                break;
            case RoguePrize.Curse:
                build.boons.Add(offer.item);
                build.banes.Add(offer.second);
                Own.Discover("curse", offer.item);
                State.tally.curses++;
                build.stats = null;
                // Only the voice of the curse, whatever it brings.
                ApplyFlat(build, body, Side(offer.item)?.effects, true);
                ApplyFlat(build, body, Side(offer.second)?.effects, true);
                break;
            case RoguePrize.Damage: build.damage += times; break;
            case RoguePrize.Sparks: Earn(Balance.sparkRoom * 4f * times); break;
            case RoguePrize.Coins: build.gold += GoldOf(Balance.goldPurse) * times * Mathf.Max(0f, 1f + Stats(playerId)[RogueStat.gold] / 100f); break;
            case RoguePrize.Skill: RogueDirector.Give(body, SkillItem(offer.bomb)); break;
            case RoguePrize.Egg: RogueDirector.Give(body, ItemType.RandomLouieEgg); break;
            default:
                for (int i = 0; i < times; i++) RogueDirector.Give(body, BasicItem(offer.Prize));
                if (offer.Prize == RoguePrize.Heart) State.tally.hearts += times;
                break;
        }
        RogueDirector.Sound(body, offer, grew);
        if (offer.price > 0)
        {
            build.gold -= offer.price;
            State.prizes.Remove(offer);
            Changed();
            return true;
        }
        Mark(State, build, offer, PrizesEach, RogueDirector.Alive);
        Changed();
        if (State.players.TrueForAll(other => other.picked || !RogueDirector.Alive(other.id))) Settle(offer.Prize == RoguePrize.Curse);
        return true;
    }

    // Everybody has what they wanted. After a rival the deals follow, and then the doors.
    // The last deal is off the table already when everybody has taken one, so whoever takes it says so.
    static void Settle(bool dealt = false)
    {
        bool deals = dealt || State.prizes.Exists(offer => offer.Prize == RoguePrize.Curse);
        State.prizes.Clear();
        if (State.doors.Count > 0) return;
        bool opening = Opening;
        if (!opening && (!IsBoss || deals)) { OpenDoors(RogueRooms.Dice(State.seed, State.room, 41)); return; }
        foreach (var build in State.players) { build.picked = false; build.taken.Clear(); build.spare = false; }
        if (!opening) { OfferCurses(); return; }
        State.prize = (int)RoguePrize.Basics; // A kept run and the friends online know by this which choice it is.
        OfferPrize(State.Prize);
    }

    // Friends who can not decide do not hold the others for ever.
    public static void CloseDeals()
    {
        if (State.Phase != RoguePhase.Prize || State.doors.Count > 0) return;
        Settle();
        Changed();
    }

    public static ItemType BasicItem(RoguePrize prize) => prize switch
    {
        RoguePrize.Fire => ItemType.BlastRadius, RoguePrize.Speed => ItemType.SpeedIncrese, RoguePrize.Heart => ItemType.Heart, _ => ItemType.ExtraBomb
    };

    static void Take(RoguePlayer build, string relic, GameObject body)
    {
        build.relics.Add(relic);
        build.stats = null;
        State.tally.relics++;
        Own.Discover("relic", relic);
        ApplyFlat(build, body, RogueContent.Find(RogueContent.Relics, relic)?.effects, true); // Its fanfare says it all.
    }

    // The debug menu hands out relics and curses one side at a time.
    internal static void Carry(RoguePlayer build, RogueItem thing, List<string> bag)
    {
        bag.Add(thing.id);
        build.stats = null;
        ApplyFlat(build, RogueDirector.Body(build.id), thing.effects);
    }

    // Things that change the player at once instead of being read when they matter.
    static void ApplyFlat(RoguePlayer build, GameObject body, string effects, bool quiet = false)
    {
        foreach (var (stat, value) in RogueStats.Read(effects))
        {
            int amount = Mathf.RoundToInt(value);
            if (stat == RogueStat.revive) build.revives += amount;
            else if (stat == RogueStat.rerolls) build.rerolls += amount;
            else if (stat == RogueStat.shield) build.shield += amount;
            else RogueDirector.Shift(build.id, body, stat, amount);
        }
        foreach (var (stat, item) in skillStats)
            foreach (var (given, value) in RogueStats.Read(effects))
                if (given == stat && value > 0f)
                {
                    if (body) RogueDirector.Give(body, item, quiet);
                    else PlayerPersistentStats.Take(PlayerPersistentStats.Get(build.id), item);
                }
    }

    // New doors for somebody who does not like these.
    public static bool Reroll(int playerId)
    {
        var build = Player(playerId);
        if (build == null || build.rerolls <= 0 || State.Phase != RoguePhase.Prize || State.doors.Count == 0) return false;
        build.rerolls--;
        OpenDoors(RogueRooms.Dice(State.seed, State.room, 50 + State.revision), true);
        Changed();
        return true;
    }

    public static void Refused()
    {
        if (State.Stop == RogueStop.Shop) return;
        foreach (var build in State.players) if (!build.picked && build.taken.Count == 0 && State.prizes.Count > 0) { State.tally.refused++; break; }
    }

    // ----- The end -----

    public static void Fail()
    {
        if (!Active || State.Phase is RoguePhase.Lost or RoguePhase.Won) return;
        State.phase = (int)RoguePhase.Lost;
        Earn(Mathf.Max(0, 3 - State.sparks)); // Even the shortest run pays for something.
        State.tally.deaths = 1;
        State.tally.best = Mathf.Max(State.tally.best, State.room + 1);
        Changed();
    }

    // Everybody writes the run in their own book, once. Whoever leaves in the middle keeps what they earned too.
    public static void Count()
    {
        if (Counted || !Active) return;
        Counted = true;
        // The lent book grows as well, so the next run of the room has what this one opened.
        if (NetSync.IsServer && !ReferenceEquals(Host, Own)) Host.Finish(State.tally.Copy(), State.sparks, State.seconds, State.seed);
        if (Application.isBatchMode && NetSync.IsServer) return;
        var more = State.tally.Copy();
        NewRecord = more.best > Own.tally.best;
        Opened = Own.Finish(more, State.sparks, State.seconds, State.seed);
        foreach (var build in State.players)
        {
            foreach (string relic in build.relics) Own.Discover("relic", relic);
            if (build.fused && build.bombs.Count > 1) Own.Discover("fusion", RogueBombs.FusedRow((RogueBombs.Kind)build.bombs[0].kind, (RogueBombs.Kind)build.bombs[1].kind).ToString());
        }
        SaveSystem.SavePersonalProfile();
        TellRoster();
    }

    // A character that opens while somebody is in a room can be chosen there at once.
    internal static void TellRoster()
    {
        if (NetSync.IsOnline && Mirror.NetworkClient.isConnected && Mirror.NetworkClient.connection.isAuthenticated)
            Mirror.NetworkClient.Send(new PersonalRosterChanged { mask = SaveSystem.PersonalCharacterUnlockMask, rogue = Own.CharacterMask() });
    }

    // For a kept run that nobody goes on with. Normally it was counted when they left, but the game may have been cut off.
    internal static void CountLate(RogueState old)
    {
        Own.Finish(old.tally, old.sparks, old.seconds, old.seed);
        SaveSystem.SavePersonalProfile();
    }

    public static void Again()
    {
        if (!Decides) return;
        var ids = State.players.ConvertAll(build => build.id);
        Count();
        PlayerPersistentStats.RollbackStage();
        Begin(ids);
        Load();
    }

    public static void Leave()
    {
        if (RogueDirector.Instance) RogueDirector.Instance.Keep(true);
        Count();
        End();
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        if (NetSync.IsServer) BomberSkinSelectMenu.PendingModeScene = HubScene;
        if (!BombermanNetworkManager.RouteOnlineMenuScene(HubScene)) SceneManager.LoadScene(HubScene);
    }

    public static void End()
    {
        if (!Active) return;
        Count();
        Active = false;
        SceneManager.sceneLoaded -= SceneLoaded;
        PlayerPersistentStats.RollbackStage();
        AdventureSession.End();
        PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
        PlayerPersistentStats.RestoreSelections();
        Plan = null;
    }

    static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        if (scene.name == AdventureSession.SceneName) RogueHud.Create();
        else End();
    }

    // ----- Online -----

    public static string Capture() => Active ? JsonUtility.ToJson(State) : "";

    public static void Apply(string json)
    {
        if (NetSync.IsServer || !BombermanNetworkManager.IsCoopRoom) return;
        var next = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<RogueState>(json);
        if (next == null) { End(); return; }
        if (!Active || next.seed != State.seed) ResetCount();
        Active = true;
        State = next;
        world = null;
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        if (SceneManager.GetActiveScene().name == AdventureSession.SceneName) RogueHud.Create();
        if (State.Phase is RoguePhase.Lost or RoguePhase.Won) Count();
    }
}
