using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;

// How hard things hit in the roguelike mode. Every damage of the game passes through here while a run is on.
public static class RogueCombat
{
    // Set while a hazard of the enemies strikes. Its fire belongs to them.
    public static bool Hostile { get; set; }
    static bool passing; // A decided amount on its way to the health.
    public static bool Final => passing;

    public static void Kill(CharacterHealth health)
    {
        passing = true;
        try { health.TakeDamage(Mathf.Max(1, health.life)); }
        finally { passing = false; }
    }

    // Returns the points that reach the life. Zero means that nothing happens.
    public static int Filter(CharacterHealth target, int amount)
    {
        if (passing || amount >= 9999) { Fall(target, amount); return amount; }
        if (target.TryGetComponent<RogueFoeBody>(out var foe) && foe.Health) return Hit(foe, target, amount);
        if (target.TryGetComponent<PlayerIdentity>(out var identity) && RogueRun.Player(identity.playerId) is { } build) return Suffer(target, build, amount);
        return amount;
    }

    static void Fall(CharacterHealth target, int amount)
    {
        if (amount < target.life || !target.TryGetComponent<RogueFoeBody>(out var foe)) return;
        RogueRun.State.tally.kills++;
        foe.Fell();
    }

    // ----- Players -----

    static int Suffer(CharacterHealth target, RoguePlayer build, int amount)
    {
        if (RogueRun.State.Phase != RoguePhase.Fight || RogueDirector.Instance is { Clearing: true }) return 0; // The fight is over. Nobody dies choosing a prize.
        if (RogueDirector.Instance) RogueDirector.Instance.Harmed = true;
        if (RogueDirector.Instance) RogueDirector.Instance.Struck(target, build);
        float thorns = RogueRun.Stats(build.id)[RogueStat.thorns];
        if (thorns > 0f)
            foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All))
                if (((Vector2)(foe.transform.position - target.transform.position)).sqrMagnitude < 1.7f) foe.Hurt(Mathf.RoundToInt(thorns * RogueRun.HpScale));
        if (build.shield > 0)
        {
            build.shield--;
            target.StartTemporaryInvulnerability(CharacterHealth.PlayerHitSeconds);
            RogueRun.Changed();
            return 0;
        }
        return amount;
    }

    // Asked at the moment a player falls, whatever it was. Who can come back keeps what they carry.
    public static bool Rises(MovementController player, BombController bombs)
    {
        if (!Decides || !RogueDirector.Instance || RogueRun.State.Phase is RoguePhase.Lost or RoguePhase.Won || RogueRun.Player(player.PlayerId) is not { revives: > 0 } build) return false;
        build.revives--;
        PlayerPersistentStats.SaveFrom(player.PlayerId, player, bombs);
        var saved = PlayerPersistentStats.Get(player.PlayerId);
        saved.Life = 1;
        saved.MountedLouie = MountedType.None;
        saved.QueuedEggs.Clear();
        RogueRun.Changed();
        return true;
    }

    // ----- Enemies -----

    static int Hit(RogueFoeBody foe, CharacterHealth target, int amount)
    {
        var blast = Nearest(target.transform.position, out bool onlyHostile);
        if (onlyHostile) return 0;
        float points, armorBreak = 0f;
        RogueStats carried = null;
        if (blast == null || blast.player == 0)
            points = RogueRun.BasePoints * Mathf.Max(1, amount) * RogueRun.HpScale; // Barrels and carts stay useful in every world.
        else
        {
            var build = RogueRun.Player(blast.player);
            var stats = carried = RogueRun.Stats(blast.player);
            foe.LastBy = blast.player;
            points = Points(build, stats, blast, foe);
            armorBreak = stats[RogueStat.armorBreak];
            Flash(blast, foe);
            if (stats.Has(RogueStat.burn)) foe.Burn(stats[RogueStat.burn]);
            if (stats.Has(RogueStat.chill) && Random.value * 100f < stats[RogueStat.chill]) foe.TryStun(foe.Boss ? 0.5f : 1f);
        }
        bool armored = foe.Armor > 0;
        int left = foe.Absorb(points, armorBreak);
        if (armored && foe.Armor <= 0 && carried != null && carried.Has(RogueStat.bulwark) && RogueRun.Player(blast.player) is { shield: <= 0 } bare)
        {
            bare.shield = 1;
            RogueRun.Changed();
        }
        // Who is almost down goes down. The rivals fight to the last point.
        if (left > 0 && !foe.Boss && carried != null && (target.life - left) * 100f < carried[RogueStat.cull] * foe.FullLife) left = target.life;
        if (left <= 0)
        {
            target.StartTemporaryInvulnerability(Mathf.Clamp(target.hitInvulnerableDuration, 0.3f, 1f));
            return 0;
        }
        if (left >= target.life)
        {
            if (foe.Cheats()) return 0;
            var tally = RogueRun.State.tally;
            tally.kills++;
            if (blast is { moved: true }) tally.movedKills++;
            if (blast is { crit: true }) tally.critKills++;
            foe.Fell();
        }
        return left;
    }

    // Everybody sees when a hit was a critical one.
    public static void Flash(RogueBlast blast, RogueFoeBody foe)
    {
        if (blast is { crit: true } && RogueDirector.Instance) RogueDirector.Instance.Play(RogueArt.Effect.Crit, foe.transform.position + Vector3.up * 0.25f);
    }

    // Every time a rubber bomb touches the floor it hurts the enemies there. How much depends on its level.
    public const float BounceReach = 0.75f;

    public static void Bounce(RogueBlast blast, Vector2 place)
    {
        if (!Decides || blast is not { hostile: false } || RogueRun.State.Phase != RoguePhase.Fight || RogueRun.Player(blast.player) is not { } build) return;
        var stats = RogueRun.Stats(blast.player);
        var hit = new RogueBlast { player = blast.player, origin = place, moved = true, solo = blast.solo, crit = blast.crit };
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All))
        {
            var way = (Vector2)foe.transform.position - place;
            if (Mathf.Abs(way.x) <= BounceReach && Mathf.Abs(way.y) <= BounceReach) foe.Bounced(build, stats, hit, RogueBombs.RubberShare(build.Bomb(RogueBombs.Kind.Rubber)?.level ?? 1));
        }
    }

    // Everything that adds, adds together. Only a critical hit multiplies.
    // What one explosion takes from anybody, before luck and what depends on the target. The number of the bar and of the pause.
    public static int Power(RoguePlayer build, int more = 0) =>
        Mathf.RoundToInt(RogueRun.BasePoints * Mathf.Max(0.2f, 1f + (more * RogueContent.Balance.damageStep + Steady(build, RogueRun.Stats(build.id))) / 100f));

    // The chance of an explosion to be a critical one, in percent. The number of the pause and of the dice.
    public static int CritChance(int player) => Mathf.Clamp(RogueRun.Stats(player).Whole(RogueStat.crit), 0, 100);

    // How many times the damage a critical explosion deals: twice, and what the artefacts add to it or take from it. Never less than a common one.
    public const float CritTimes = 2f;
    public static float CritDamage(RogueStats stats) => Mathf.Max(1f, CritTimes + stats[RogueStat.critDamage] / 100f);

    // What a build always adds, whoever it hits: gunpowder, coins in the purse and what the run has seen so far.
    public const int MostCoins = 50, MostTiles = 15, MostStreak = 5, KillsPerHarvest = 5;
    static float Steady(RoguePlayer build, RogueStats stats)
    {
        var tally = RogueRun.State.tally;
        return build.damage * RogueContent.Balance.damageStep + stats[RogueStat.damage] + stats[RogueStat.wealth] * Mathf.Min(MostCoins, build.Coins)
            + stats[RogueStat.trophy] * (tally.elites + tally.bosses) + stats[RogueStat.harvest] * (tally.kills / KillsPerHarvest) + stats[RogueStat.poise] * tally.flawless
            + (stats.Has(RogueStat.swift) ? stats[RogueStat.swift] * RogueDirector.SpeedUps(build.id) : 0f);
    }

    // The bombs of a line from the closest one to the farthest one. Equal distances keep the order in which they were laid.
    public static List<int> ChainOrder(List<Vector2> bombs, Vector2 player)
    {
        var order = new List<int>();
        for (int i = 0; i < bombs.Count; i++) order.Add(i);
        int Steps(int bomb) => Mathf.RoundToInt((bombs[bomb] - player).sqrMagnitude * 100f);
        order.Sort((one, two) => Steps(one) != Steps(two) ? Steps(one).CompareTo(Steps(two)) : one.CompareTo(two));
        return order;
    }

    public static float Points(RoguePlayer build, RogueStats stats, RogueBlast blast, RogueFoeBody foe)
    {
        float more = Steady(build, stats) + stats[RogueStat.chain] * blast.chain;
        if (RogueDirector.Instance is { } room && room)
            more += (room.Early ? stats[RogueStat.rush] : 0f) + stats[RogueStat.streak] * room.Streak + stats[RogueStat.lumber] * room.Tiles + (room.StruckLately(blast.player) ? stats[RogueStat.payback] : 0f);
        if (foe)
        {
            if (foe.Elite) more += stats[RogueStat.eliteDamage];
            if (foe.Boss) more += stats[RogueStat.bossDamage];
            if (foe.Health && foe.Health.life >= foe.FullLife) more += stats[RogueStat.opener];
            var way = (Vector2)foe.transform.position - blast.origin;
            int tiles = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(way.x), Mathf.Abs(way.y)));
            if (tiles <= 1) more += stats[RogueStat.close];
            more += stats[RogueStat.far] * tiles;
            if (stats.Has(RogueStat.shatter) && foe.Stunned) more += stats[RogueStat.shatter];
        }
        if (blast.moved) more += stats[RogueStat.moved];
        if (blast.solo) more += stats[RogueStat.solo];
        if (stats.Has(RogueStat.lastStand) && RogueDirector.Life(blast.player) <= 1) more += stats[RogueStat.lastStand];
        if (stats.Has(RogueStat.mounted) && RogueDirector.Mounted(blast.player)) more += stats[RogueStat.mounted];
        return RogueRun.BasePoints * Mathf.Max(0.2f, 1f + more / 100f) * (blast.crit ? CritDamage(stats) : 1f);
    }

    // The fire over the target. Flames of the enemies do not hurt their friends.
    static RogueBlast Nearest(Vector2 place, out bool onlyHostile)
    {
        RogueBlast best = null;
        bool friendly = false, hostile = false;
        float bestScore = float.MaxValue;
        foreach (var part in ComSceneObjects<BombExplosion>.Get())
        {
            if (!part || !part.IsLive) continue;
            var way = (Vector2)part.transform.position - place;
            if (Mathf.Abs(way.x) > 1.1f || Mathf.Abs(way.y) > 1.1f) continue;
            var blast = part.Blast;
            if (blast is { hostile: true } || part.OwnerPlayerId == StageBoss.PlayerId) { hostile = true; continue; }
            friendly = true;
            if (way.sqrMagnitude >= bestScore) continue;
            bestScore = way.sqrMagnitude;
            best = blast;
        }
        onlyHostile = hostile && !friendly;
        return best;
    }

    // Marks a new bomb with who planted it.
    public static RogueBlast NewBlast(int player, bool solo)
    {
        if (RogueRun.Player(player) == null) return new RogueBlast { hostile = player == StageBoss.PlayerId };
        int crit = CritChance(player);
        return new RogueBlast { player = player, solo = solo, crit = crit > 0 && Random.value * 100f < crit };
    }

    public static float Fuse(int player, float seconds) =>
        RogueRun.Player(player) == null ? seconds : Mathf.Max(0.9f, seconds * (1f + RogueRun.Stats(player)[RogueStat.fuse] / 100f));

    public static bool Decides => RogueRun.Active && NetSync.ShouldSimulateLocally;
}
