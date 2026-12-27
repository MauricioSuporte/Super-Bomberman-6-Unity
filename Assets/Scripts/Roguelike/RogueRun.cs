using System;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RoguePrize { None, Basics, Bomb, Fire, Speed, Damage, Heart, Egg, Relic, Special, Skill, Sparks, Curse }
public enum RoguePhase { Fight, Prize, Lost, Won }

[Serializable] public sealed class RogueOwnedBomb { public int kind, level; }

// Everything one player carries in a run, besides the usual bombs, fire and speed.
[Serializable]
public sealed class RoguePlayer
{
    public int id, damage, shield, revives, rerolls, healSteps;
    public string character = "Bomberman";
    public bool passive, fused, picked, ready;
    public List<RogueOwnedBomb> bombs = new();
    public List<string> relics = new(), boons = new(), banes = new();
    public int door = -1;
    [NonSerialized] public RogueStats stats;

    public RogueOwnedBomb Bomb(RogueBombs.Kind kind) => bombs.Find(owned => owned.kind == (int)kind);
}

[Serializable]
public sealed class RogueOffer
{
    public int prize, cell, bomb;
    public string item = "", second = ""; // A relic, or the good and the bad side of a curse.
    public bool danger, rare;
    public RoguePrize Prize => (RoguePrize)prize;
}

// The state that every peer reads. The one who decides the game writes it and sends it whole.
[Serializable]
public sealed class RogueState
{
    public int seed, room, phase, prize, sparks, revision, more;
    public bool danger, extraPick, leaving; // Leaving: somebody already went through a door.
    public float seconds, doorTimer;
    public string plan = "", boss = "", owner = "";
    public List<string> modifiers = new(), recent = new();
    public List<RogueOffer> prizes = new(), doors = new();
    public List<RoguePlayer> players = new();
    public RogueTally tally = new();
    public RoguePhase Phase => (RoguePhase)phase;
    public RoguePrize Prize => (RoguePrize)prize;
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
    public static bool Decides => NetSync.ShouldSimulateLocally;
    static RogueBalance Balance => RogueContent.Balance;

    // The progress of this machine. In an online room the owner lends theirs to the run.
    public static RogueProfile Own => SaveSystem.PersonalProfile.rogue ??= new RogueProfile();
    static RogueProfile Host => SaveSystem.Data.rogue ??= new RogueProfile();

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

    public static void Begin(IReadOnlyList<int> players, int seed = 0)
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
        // The rooms of the last run wait a while before they come back.
        State = new RogueState { seed = seed != 0 ? seed : UnityEngine.Random.Range(1, int.MaxValue), recent = seed != 0 ? new List<string>() : new List<string>(State.recent) };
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
            Equip(build, saved);
            for (int i = 0; i < stats.Whole(RogueStat.startRelic); i++) if (DrawRelics(dice, 1, 0) is { Count: > 0 } found) Take(build, found[0], null); // The bodies of the last run are still around.
            if (stats.Has(RogueStat.startBomb)) RogueBombs.Give(build, RogueBombs.All[dice.Next(RogueBombs.All.Length)]);
            if (stats.Has(RogueStat.startEgg)) saved.MountedLouie = StageBoss.Mounts[1 + dice.Next(7)];
        }
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        State.prize = (int)RoguePrize.Basics;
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
        Plan = RogueRooms.Build(State.seed, State.room, State.danger, State.players.Count, sum.Whole(RogueStat.enemyCount), sum.Has(RogueStat.dark), State.recent);
        if (Plan == null) { Leave(); return; }
        State.plan = Plan.room;
        State.recent.Add(Plan.room);
        if (State.recent.Count > 12) State.recent.RemoveAt(0);
        State.phase = (int)RoguePhase.Fight;
        State.prizes.Clear();
        State.doors.Clear();
        State.doorTimer = 0f;
        State.modifiers.Clear();
        if (IsElite || IsBoss) DrawModifiers();
        State.boss = IsBoss ? StageBoss.Name((BomberCharacter)Plan.stage.bossCharacter) : "";
        foreach (var build in State.players)
        {
            build.shield = Stats(build.id).Whole(RogueStat.shield);
            build.picked = build.ready = false;
            build.door = -1;
        }
        AdventureSession.OpenRogueRoom(Plan.stage, State.room);
    }

    static void DrawModifiers()
    {
        var dice = RogueRooms.Dice(State.seed, State.room, 11);
        var pool = new List<RogueItem>(Array.FindAll(RogueContent.Modifiers, item => item.tier <= World && (!IsBoss || item.boss) && Opens(item)));
        // Who already won finds stronger guards: one more trick after 2 wins and another after 4.
        int count = Mathf.Min(4, (IsBoss ? World : World > 1 ? 2 : 1) + Mathf.Min(2, Host.tally.wins / 2));
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            var pick = pool[dice.Next(pool.Count)];
            pool.Remove(pick);
            State.modifiers.Add(pick.id);
        }
    }

    public static void Load() => AdventureSession.Load();

    static readonly Dictionary<string, StageSong> songs = new();
    internal static StageSong SongNamed(string name) => Find(name);
    static StageSong Find(string name) => songs.TryGetValue(name, out var found) && found ? found : songs[name] = Resources.Load<StageSong>("Roguelike/" + name);
    public static StageSong HubSong => Find("Song");
    // One song for each world and one for the rivals at the end.
    public static StageSong Song => Find(IsBoss ? "SongBoss" : "SongWorld" + World);

    // Leaving through a door. The players were already saved by the stage.
    public static void NextRoom(RogueOffer door)
    {
        foreach (var build in State.players)
        {
            var saved = PlayerPersistentStats.Get(build.id);
            saved.Life = Mathf.Max(1, saved.Life); // Who fell gets up in the next room.
        }
        State.room++;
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
        if (Decides && State.owner.Length == 0 && Host.upgrades.Count > 0) State.owner = string.Join(",", Host.upgrades);
        return State.owner.Split(',', StringSplitOptions.RemoveEmptyEntries);
    }

    // What the curses and the workshop do to the enemies. In a group the strongest one counts, it does not add up.
    public static RogueStats WorldStats
    {
        get
        {
            if (world != null) return world;
            world = new RogueStats();
            foreach (RogueStat stat in new[] { RogueStat.enemyHp, RogueStat.enemySpeed, RogueStat.enemyCount, RogueStat.enemyArmor, RogueStat.hiddenDoors, RogueStat.noHearts, RogueStat.dark })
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
        if (IsElite) State.tally.elites++;
        if (IsBoss) State.tally.bosses++;
        State.more = 0;
        if (IsElite || IsBoss)
            foreach (var build in State.players)
                if (RogueBombs.Evolve(build, State.tally)) State.more = 1;
        if (State.room == Rooms - 1)
        {
            State.phase = (int)RoguePhase.Won;
            State.tally.wins = 1;
            Changed();
            return;
        }
        if (IsBoss) OfferCurses();
        else OfferPrize(State.Prize);
        Changed();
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

    static void OfferPrize(RoguePrize prize)
    {
        State.prizes.Clear();
        var dice = RogueRooms.Dice(State.seed, State.room, 21 + State.revision % 7);
        bool rare = State.danger;
        switch (prize)
        {
            case RoguePrize.Basics:
                Offer(RoguePrize.Bomb);
                Offer(RoguePrize.Fire);
                Offer(RoguePrize.Speed);
                break;
            case RoguePrize.Relic:
                int more = 0;
                foreach (var build in State.players) more = Mathf.Max(more, Stats(build.id).Whole(RogueStat.choices));
                var relics = DrawRelics(dice, Mathf.Clamp(3 + more, 1, 5), Luck());
                foreach (string relic in relics) Offer(prize, relic, 0, rare);
                if (relics.Count == 0) Offer(RoguePrize.Damage, rare: rare);
                break;
            case RoguePrize.Special:
                var kinds = new List<RogueBombs.Kind>(Array.FindAll(RogueBombs.All, kind => State.players.Exists(build => !build.fused && RogueBombs.Wants(build, kind))));
                while (kinds.Count > 3) kinds.RemoveAt(dice.Next(kinds.Count));
                foreach (var kind in kinds) Offer(prize, "", (int)kind, rare);
                if (kinds.Count == 0) Offer(RoguePrize.Damage, rare: true);
                break;
            case RoguePrize.Skill:
                var skills = new List<int>();
                for (int i = 0; i < skillItems.Length; i++) if (!State.players.TrueForAll(build => HasSkill(build.id, i))) skills.Add(i);
                while (skills.Count > 3) skills.RemoveAt(dice.Next(skills.Count));
                foreach (int skill in skills) Offer(prize, "", skill, rare);
                if (skills.Count == 0) Offer(RoguePrize.Speed);
                break;
            default:
                Offer(prize, rare: rare);
                break;
        }
        Spread(State.prizes);
        OpenDoors(dice);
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

    // Three deals, each with a good side and a price that has nothing to do with it.
    static void OfferCurses()
    {
        State.prizes.Clear();
        var dice = RogueRooms.Dice(State.seed, State.room, 31);
        var boons = new List<RogueItem>(Array.FindAll(RogueContent.Curses, item => item.kind == "boon" && Opens(item)));
        var banes = new List<RogueItem>(Array.FindAll(RogueContent.Curses, item => item.kind == "bane" && Opens(item)));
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
        // A touch takes a prize, so none may stand in the way of another one.
        var used = new HashSet<int>();
        for (int i = 0; i < list.Count; i++) list[i].cell = RogueDirector.OpenCell(middle, shifts[Mathf.Min(i, shifts.Length - 1)], used, apart: true);
    }

    static void OpenDoors(System.Random dice)
    {
        State.doors.Clear();
        var sum = WorldStats;
        int next = State.room + 1, nextPlace = next % RoomsPerWorld + 1;
        var pool = new List<(RoguePrize prize, int weight)>
        {
            (RoguePrize.Damage, 18), (RoguePrize.Bomb, 13), (RoguePrize.Fire, 13), (RoguePrize.Speed, 9), (RoguePrize.Egg, 7), (RoguePrize.Skill, 8), (RoguePrize.Sparks, 6)
        };
        if (!sum.Has(RogueStat.noHearts)) pool.Add((RoguePrize.Heart, 7 + State.room / 6 * 2));
        if (DrawRelics(new System.Random(1), 1, 0f).Count > 0) pool.Add((RoguePrize.Relic, 17));
        bool wantsBomb = State.players.Exists(build => !build.fused && (build.bombs.Count < RogueBombs.MaxKinds || RogueBombs.Weakest(build) != null));
        if (wantsBomb) pool.Add((RoguePrize.Special, 28));
        // Whoever finished every number has no use for more of it.
        pool.RemoveAll(entry => State.players.TrueForAll(build => Full(build.id, entry.prize)));
        // The hard rooms promise something better.
        if (nextPlace is EliteRoom or RoomsPerWorld) pool.RemoveAll(entry => entry.prize is RoguePrize.Speed or RoguePrize.Sparks);
        int count = Mathf.Min(Plan != null && Plan.doors.Length > 0 ? Plan.doors.Length : 3, pool.Count, dice.Next(3) == 0 ? 2 : 3);
        for (int i = 0; i < count; i++)
        {
            int total = 0;
            foreach (var entry in pool) total += entry.weight;
            int roll = dice.Next(total), pick = 0;
            while (pick < pool.Count - 1 && (roll -= pool[pick].weight) >= 0) pick++;
            // The first doors of a run always show a special bomb. It is what makes this mode different.
            if (i == 0 && State.room == 0 && wantsBomb) pick = pool.FindIndex(entry => entry.prize == RoguePrize.Special);
            State.doors.Add(new RogueOffer { prize = (int)pool[pick].prize });
            pool.RemoveAt(pick);
        }
        // A skull on the door: a harder room with a better prize. Never two, so there is always a safe way.
        if (State.room > 2 && State.doors.Count > 1 && nextPlace is not (EliteRoom or RoomsPerWorld) && dice.Next(100) < 45)
        {
            // An egg or a skill cannot be worth double, so a skull there would lie.
            var better = State.doors.FindAll(door => door.Prize is not (RoguePrize.Egg or RoguePrize.Skill));
            if (better.Count > 0) better[dice.Next(better.Count)].danger = true;
        }
        var cells = new List<int>(Plan?.doors ?? Array.Empty<int>());
        var used = new HashSet<int>();
        foreach (var offer in State.prizes) used.Add(offer.cell);
        for (int i = 0; i < State.doors.Count; i++)
            State.doors[i].cell = i < cells.Count ? cells[i] : RogueDirector.OpenCell(CustomStage.Width / 2, i * 3 - 3, used);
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
        if (build == null || build.picked || State.Phase != RoguePhase.Prize || !State.prizes.Contains(offer)) return false;
        int times = offer.rare ? 2 : 1;
        switch (offer.Prize)
        {
            case RoguePrize.Relic:
                if (build.relics.Contains(offer.item)) return false;
                Take(build, offer.item, body);
                break;
            case RoguePrize.Special:
                var kind = (RogueBombs.Kind)offer.bomb;
                for (int i = 0; i < times; i++) RogueBombs.Give(build, kind, State.tally);
                break;
            case RoguePrize.Curse:
                build.boons.Add(offer.item);
                build.banes.Add(offer.second);
                Own.Discover("curse", offer.item);
                State.tally.curses++;
                build.stats = null;
                ApplyFlat(build, body, Side(offer.item)?.effects);
                ApplyFlat(build, body, Side(offer.second)?.effects);
                break;
            case RoguePrize.Damage: build.damage += times; break;
            case RoguePrize.Sparks: Earn(Balance.sparkRoom * 4f * times); break;
            case RoguePrize.Skill: RogueDirector.Give(body, SkillItem(offer.bomb)); break;
            case RoguePrize.Egg: RogueDirector.Give(body, ItemType.RandomLouieEgg); break;
            default:
                for (int i = 0; i < times; i++) RogueDirector.Give(body, BasicItem(offer.Prize));
                if (offer.Prize == RoguePrize.Heart) State.tally.hearts += times;
                break;
        }
        build.picked = true;
        Changed();
        if (State.players.TrueForAll(other => other.picked || !RogueDirector.Alive(other.id)))
        {
            bool curse = offer.Prize == RoguePrize.Curse;
            State.prizes.Clear();
            if (curse) OpenDoors(RogueRooms.Dice(State.seed, State.room, 41));
        }
        return true;
    }

    // Friends who can not decide do not hold the others for ever.
    public static void CloseDeals()
    {
        if (State.Phase != RoguePhase.Prize || State.doors.Count > 0) return;
        State.prizes.Clear();
        OpenDoors(RogueRooms.Dice(State.seed, State.room, 41));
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
        ApplyFlat(build, body, RogueContent.Find(RogueContent.Relics, relic)?.effects);
    }

    // The debug menu hands out relics and curses one side at a time.
    internal static void Carry(RoguePlayer build, RogueItem thing, List<string> bag)
    {
        bag.Add(thing.id);
        build.stats = null;
        ApplyFlat(build, RogueDirector.Body(build.id), thing.effects);
    }

    // Things that change the player at once instead of being read when they matter.
    static void ApplyFlat(RoguePlayer build, GameObject body, string effects)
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
                    if (body) RogueDirector.Give(body, item);
                    else PlayerPersistentStats.Take(PlayerPersistentStats.Get(build.id), item);
                }
    }

    // New doors for somebody who does not like these.
    public static bool Reroll(int playerId)
    {
        var build = Player(playerId);
        if (build == null || build.rerolls <= 0 || State.Phase != RoguePhase.Prize || State.doors.Count == 0) return false;
        build.rerolls--;
        OpenDoors(RogueRooms.Dice(State.seed, State.room, 50 + State.revision));
        Changed();
        return true;
    }

    public static void Refused()
    {
        foreach (var build in State.players) if (!build.picked && State.prizes.Count > 0) { State.tally.refused++; break; }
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
        if (NetSync.IsServer && !ReferenceEquals(Host, Own)) Host.Finish(State.tally.Copy(), State.sparks, State.seconds);
        if (Application.isBatchMode && NetSync.IsServer) return;
        var more = State.tally.Copy();
        NewRecord = more.best > Own.tally.best;
        Opened = Own.Finish(more, State.sparks, State.seconds);
        foreach (var build in State.players)
        {
            foreach (string relic in build.relics) Own.Discover("relic", relic);
            if (build.fused && build.bombs.Count > 1) Own.Discover("fusion", RogueBombs.FusedRow((RogueBombs.Kind)build.bombs[0].kind, (RogueBombs.Kind)build.bombs[1].kind).ToString());
        }
        SaveSystem.SavePersonalProfile();
        // A character that this run opened can be chosen in the same room.
        if (NetSync.IsOnline && Mirror.NetworkClient.isConnected && Mirror.NetworkClient.connection.isAuthenticated)
            Mirror.NetworkClient.Send(new PersonalRosterChanged { mask = SaveSystem.PersonalCharacterUnlockMask, rogue = Own.CharacterMask() });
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
