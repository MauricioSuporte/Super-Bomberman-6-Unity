using System;
using System.Collections.Generic;
using UnityEngine;

// The seven special bombs, their three levels and what happens when two of them become one.
public static class RogueBombs
{
    public enum Kind { None, Power, Pierce, Control, Rubber, Magnet, Search, Cherry }
    public const int MaxLevel = 3, MaxKinds = 2;
    public static readonly Kind[] All = { Kind.Power, Kind.Pierce, Kind.Control, Kind.Rubber, Kind.Magnet, Kind.Search, Kind.Cherry };

    static T Step<T>(int level, T one, T two, T three) => level <= 1 ? one : level == 2 ? two : three;
    public static int PowerReach(int level) => Step(level, 5, 10, 15);
    // A fusion goes through every block, like the Pierce Bomb of the other modes.
    public static int PierceBlocks(int level, bool fused = false) => fused ? int.MaxValue : Step(level, 1, 2, 3);
    public static float ControlDelay(int level) => Step(level, 1f, 0.75f, 0.5f);
    // The part of its explosion that every bounce takes from an enemy.
    public static float RubberShare(int level) => Step(level, 0.5f, 0.75f, 1f);
    public static int MagnetReach(int level) => Step(level, 3, 5, 8);
    public static int SearchReach(int level) => Step(level, 2, 3, 4);
    // How long the fire of a cherry bomb stays. The usual one is out after half a second.
    public static float CherrySeconds(int level) => Step(level, 0.9f, 1.2f, 1.5f);
    // The part of its usual speed at which a search bomb hunts. Only a fused one is as fast as in the other modes.
    // In tiles per second. The prefab moves at ten and the bomb takes 0.3 of it.
    public const float SearchFullSpeed = 3f;
    public static float SearchTiles(int level, bool fused) => SearchFullSpeed * SearchSpeed(level, fused);
    public static float SearchSpeed(int level, bool fused) => fused ? 1f : Step(level, 0.25f, 0.5f, 0.75f);
    // These work for every bomb of the player, as in the other modes. The others are one bomb at a time.
    public static bool FillsAll(Kind kind) => kind is Kind.Pierce or Kind.Control or Kind.Rubber or Kind.Cherry;

    // The powers of one bomb on the ground.
    public sealed class Charge
    {
        public Kind first, second;
        public int[] levels = new int[All.Length + 1];
        public int player;
        public RogueBlast blast;
        public bool Has(Kind kind) => kind != Kind.None && (first == kind || second == kind);
        public bool Fused { get; set; } // Two finished bombs that became one.
        public int Level(Kind kind) => Has(kind) ? Mathf.Max(1, levels[(int)kind]) : 0;
        public bool arming;
        // Plain bombs keep the look of their own prefab.
        public int Look => (second != Kind.None ? Encode(first, second) + FusedLook : 0) + (arming ? ArmingLook : 0);
    }

    public static int Encode(Kind first, Kind second) => (int)first + (int)second * 8;
    public static (Kind first, Kind second) Decode(int look) => ((Kind)(look & 7), (Kind)(look >> 3 & 7));

    // Which bomb comes next. Until a fusion each bomb has one power only: the kinds take their places in the order
    // in which they were found, and what is left is common, or of the kind that works for every bomb.
    // A kind for one bomb alone always goes before a kind that works for all of them, so both are used.
    public static Charge Next(RoguePlayer build, Func<Kind, bool> isOut)
    {
        var charge = new Charge { player = build.id };
        foreach (var owned in build.bombs) charge.levels[owned.kind] = owned.level;
        if (build.fused && build.bombs.Count > 1)
        {
            charge.Fused = true;
            charge.first = (Kind)build.bombs[0].kind;
            charge.second = (Kind)build.bombs[1].kind;
            return charge;
        }
        foreach (bool fills in new[] { false, true })
        foreach (var owned in build.bombs)
        {
            var kind = (Kind)owned.kind;
            if (FillsAll(kind) != fills || charge.first != Kind.None && !FillsAll(charge.first)) continue;
            bool free = !isOut(kind);
            if (free || FillsAll(kind)) charge.first = kind;
            if (free) break;
        }
        return charge;
    }

    // The kinds that may lie in front of this group: the ones that the owner of the run opened, and what somebody already carries.
    public static List<Kind> Offered(List<RoguePlayer> players, Predicate<Kind> open)
    {
        var kinds = new List<Kind>();
        foreach (var kind in All)
            if (players.Exists(build => !build.fused && Wants(build, kind)) && (open(kind) || players.Exists(build => build.Bomb(kind) != null))) kinds.Add(kind);
        return kinds;
    }

    // What a bomb reward offers to this player.
    public static bool Wants(RoguePlayer build, Kind kind)
    {
        var owned = build.Bomb(kind);
        return owned != null ? owned.level < MaxLevel : build.bombs.Count < MaxKinds;
    }

    public static void Give(RoguePlayer build, Kind kind, RogueTally tally = null)
    {
        var owned = build.Bomb(kind);
        if (owned == null && build.bombs.Count < MaxKinds)
        {
            build.bombs.Add(new RogueOwnedBomb { kind = (int)kind, level = 1 });
            return;
        }
        // Somebody with two kinds already uses the parts on the weakest of them.
        owned ??= Weakest(build);
        if (owned == null || owned.level >= MaxLevel) return;
        owned.level++;
        if (owned.level == MaxLevel && tally != null) tally.maxLevel++;
    }

    public static RogueOwnedBomb Weakest(RoguePlayer build)
    {
        RogueOwnedBomb best = null;
        foreach (var owned in build.bombs) if (owned.level < MaxLevel && (best == null || owned.level < best.level)) best = owned;
        return best;
    }

    // Elites and bosses leave their fire behind: two finished bombs become one, a weaker one grows.
    public static bool Evolve(RoguePlayer build, RogueTally tally)
    {
        if (build.fused || build.bombs.Count == 0) return false;
        if (Weakest(build) is { } weak)
        {
            Give(build, (Kind)weak.kind, tally);
            return false;
        }
        if (build.bombs.Count < MaxKinds) return false;
        build.fused = true;
        if (tally != null) tally.fusions++;
        return true;
    }

    // No bomb yet, or only a finished one: the level of an elite would be lost.
    public static bool NothingToRaise(RoguePlayer build) => !build.fused && build.bombs.Count < MaxKinds && Weakest(build) == null;

    // How many levels a bomb on the floor brings to this player.
    public static int Levels(RoguePlayer build, Kind kind, bool rare) =>
        rare || build is { spare: true } && build.Bomb(kind) == null && build.bombs.Count < MaxKinds ? 2 : 1;

    // The special bomb of a door has nothing left to teach somebody whose two bombs are finished: it joins them at once.
    public static bool Complete(RoguePlayer build, RogueTally tally) =>
        build.bombs.Count == MaxKinds && Weakest(build) == null && Evolve(build, tally);

    // The sum that the cards show: the two bombs of this player, counting one that lies in front of them.
    // A place without a bomb is None. The result is only known to who has fused this pair before.
    public static (Kind one, Kind two, bool known) Sum(RoguePlayer build, Kind offered, Predicate<string> found)
    {
        if (build == null || build.fused) return default;
        var kinds = new List<Kind>();
        foreach (var owned in build.bombs) kinds.Add((Kind)owned.kind);
        if (offered != Kind.None && kinds.Count < MaxKinds && !kinds.Contains(offered)) kinds.Add(offered);
        if (kinds.Count == 0) return default;
        var two = kinds.Count > 1 ? kinds[1] : Kind.None;
        return (kinds[0], two, two != Kind.None && found("fusion/" + FusedRow(kinds[0], two)));
    }

    // ----- Art -----

    static readonly Dictionary<int, Sprite[]> looks = new();


    static Sprite Cell(Texture2D texture, int column, int row)
    {
        var sprite = Sprite.Create(texture, new Rect(column * 16, texture.height - (row + 1) * 16, 16, 16), Vector2.one * 0.5f, 16f, 0, SpriteMeshType.FullRect);
        sprite.name = texture.name + "_" + column + "_" + row;
        return sprite;
    }

    // The rows of the sheet: the first six kinds two by two, and below them every later kind with the ones before it.
    // The collection of a player keeps these numbers, so they never change.
    const int FirstKinds = 6;
    public static int FusedRow(Kind a, Kind b)
    {
        int one = Array.IndexOf(All, a), two = Array.IndexOf(All, b), row = 0;
        if (one > two) (one, two) = (two, one);
        if (two >= FirstKinds) return two * (two - 1) / 2 + one;
        for (int i = 0; i < FirstKinds; i++)
        for (int j = i + 1; j < FirstKinds; j++, row++)
            if (i == one && j == two) return row;
        return 0;
    }

    public static Sprite[] Frames(int look)
    {
        if (looks.TryGetValue(look, out var frames) && frames[0]) return frames;
        var (first, second) = Decode(look);
        if (second == Kind.None) return null;
        var texture = Resources.Load<Texture2D>("Roguelike/FusedBombs");
        if (!texture) return null;
        int row = FusedRow(first, second);
        // Large, medium and small, in the rhythm of the other fuses.
        var parts = new[] { Cell(texture, 0, row), Cell(texture, 1, row), Cell(texture, 2, row) };
        return looks[look] = new[] { parts[1], parts[0], parts[1], parts[2] };
    }

    static Sprite[] plain;

    // A common bomb that breathes, for the drawings that are not a real one.
    public static Sprite Plain(int frame)
    {
        if (plain == null || !plain[0])
        {
            var sheet = Resources.Load<Texture2D>("Sprites/BombItems/Itens");
            if (!sheet) return null;
            plain = new[] { Cell(sheet, 20, 0), Cell(sheet, 19, 0), Cell(sheet, 20, 0), Cell(sheet, 21, 0) };
        }
        return plain[frame % plain.Length];
    }

    static Sprite[] arming;
    public const int ArmingLook = 64, FusedLook = 128;
    // The light red of the tank that has just fired.
    public static readonly Color Blush = new(2.6f, 0.6f, 0.6f, 1f);

    // The control bomb between the button and the blast.
    public static Sprite[] Arming
    {
        get
        {
            if (arming != null && arming[0]) return arming;
            var texture = Resources.Load<Texture2D>("Sprites/BombItems/Itens");
            return arming = !texture ? null : new[] { Cell(texture, 27, 2), Cell(texture, 28, 2), Cell(texture, 29, 2) };
        }
    }

    public static void Dress(Component bomb, int look)
    {
        if (!bomb || !bomb.TryGetComponent<AnimatedSpriteRenderer>(out var animation)) return;
        // A fused bomb keeps its own picture while it wakes up, and only blushes.
        bool fused = (look & FusedLook) != 0, armed = (look & ArmingLook) != 0 && !fused;
        if (fused && bomb.TryGetComponent<SpriteRenderer>(out var skin)) skin.color = (look & ArmingLook) != 0 ? Blush : Color.white;
        var frames = armed ? Arming : Frames(look & ~ArmingLook);
        if (frames == null || animation.animationSprite == frames) return;
        animation.idleSprite = frames[0];
        animation.animationSprite = frames;
        animation.useSequenceDuration = false;
        animation.frameDurations = null;
        animation.animationTime = armed ? 0.08f : Mathf.Max(0.12f, animation.animationTime);
        animation.idle = false;
        animation.loop = true;
        animation.CurrentFrame = 0;
        animation.RefreshFrame();
    }

    public static Sprite Icon(Kind kind) => RogueArt.Bomb(kind);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        arming = plain = null;
        looks.Clear();
    }
}

// Remembers how a bomb was made, so its fire knows how hard it hits.
public sealed class RogueBlast
{
    public int player;      // 0 for anything that no player planted.
    public Vector2 origin;
    public bool moved, solo, crit, hostile;
    public int chain;       // Bombs that went off before it in the same reaction.
}
