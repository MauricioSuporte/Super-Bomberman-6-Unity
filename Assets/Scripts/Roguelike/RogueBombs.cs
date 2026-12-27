using System;
using System.Collections.Generic;
using UnityEngine;

// The six special bombs, their three levels and what happens when two of them become one.
public static class RogueBombs
{
    public enum Kind { None, Power, Pierce, Control, Rubber, Magnet, Search }
    public const int MaxLevel = 3, MaxKinds = 2;
    public static readonly Kind[] All = { Kind.Power, Kind.Pierce, Kind.Control, Kind.Rubber, Kind.Magnet, Kind.Search };

    static T Step<T>(int level, T one, T two, T three) => level <= 1 ? one : level == 2 ? two : three;
    public static int PowerReach(int level) => Step(level, 5, 10, 15);
    public static int PierceBlocks(int level) => Step(level, 1, 2, 3);
    public static float ControlDelay(int level) => Step(level, 1f, 0.75f, 0.5f);
    public static int RubberBounces(int level) => Step(level, 1, 2, 3);
    public static int MagnetReach(int level) => Step(level, 3, 5, 8);
    public static int SearchReach(int level) => Step(level, 2, 3, 4);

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
        public int Look => (second != Kind.None ? Encode(first, second) + (Fused ? FusedLook : 0) : 0) + (arming ? ArmingLook : 0);
    }

    public static int Encode(Kind first, Kind second) => (int)first + (int)second * 8;
    public static (Kind first, Kind second) Decode(int look) => ((Kind)(look & 7), (Kind)(look >> 3 & 7));

    // Which bomb comes next. Every bomb carries both kinds of the player from the start.
    // Only the long fire of Power waits for the first bomb on the ground, until a fusion gives it to all of them.
    public static Charge Next(RoguePlayer build, bool othersOut)
    {
        var charge = new Charge { player = build.id };
        foreach (var owned in build.bombs) charge.levels[owned.kind] = owned.level;
        if (build.bombs.Count == 0) return charge;
        var one = (Kind)build.bombs[0].kind;
        var two = build.bombs.Count > 1 ? (Kind)build.bombs[1].kind : Kind.None;
        charge.Fused = build.fused && two != Kind.None;
        if (othersOut && !charge.Fused)
        {
            if (two == Kind.Power) two = Kind.None;
            if (one == Kind.Power) (one, two) = (two, Kind.None);
        }
        charge.first = one;
        charge.second = two;
        return charge;
    }

    // How often a punched rubber bomb jumps on. A fused one jumps as in the other modes.
    public static int Bounces(int player, uint seed) => RogueRun.Active && RogueRun.Player(player) is { } build && build.Bomb(Kind.Rubber) is { } owned && !build.fused
        ? RubberBounces(owned.level) : RubberBombBounceSequence.MinimumBounces(seed);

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

    // ----- Art -----

    static readonly Dictionary<int, Sprite[]> looks = new();


    static Sprite Cell(Texture2D texture, int column, int row)
    {
        var sprite = Sprite.Create(texture, new Rect(column * 16, texture.height - (row + 1) * 16, 16, 16), Vector2.one * 0.5f, 16f, 0, SpriteMeshType.FullRect);
        sprite.name = texture.name + "_" + column + "_" + row;
        return sprite;
    }

    // The rows of the sheet follow the order of All, taken two by two.
    public static int FusedRow(Kind a, Kind b)
    {
        int one = Array.IndexOf(All, a), two = Array.IndexOf(All, b), row = 0;
        if (one > two) (one, two) = (two, one);
        for (int i = 0; i < All.Length; i++)
        for (int j = i + 1; j < All.Length; j++, row++)
            if (i == one && j == two) return row;
        return 0;
    }

    public static Sprite[] Frames(int look)
    {
        if (looks.TryGetValue(look, out var frames) && frames[0]) return frames;
        var (first, second) = Decode(look);
        if (second == Kind.None) return null;
        // Two kinds that are not one yet take turns, so nobody misses the first one.
        if ((look & FusedLook) == 0) return looks[look] = Pair(first, second);
        var texture = Resources.Load<Texture2D>("Roguelike/FusedBombs");
        if (!texture) return null;
        int row = FusedRow(first, second);
        // Large, medium and small, in the rhythm of the other fuses.
        var parts = new[] { Cell(texture, 0, row), Cell(texture, 1, row), Cell(texture, 2, row) };
        return looks[look] = new[] { parts[1], parts[0], parts[1], parts[2] };
    }

    static Sprite[] Pair(Kind first, Kind second)
    {
        var sheet = Resources.Load<Texture2D>("Sprites/BombItems/Itens");
        if (!sheet) return null;
        Sprite Of(Kind kind, int bigger)
        {
            // The middle size of each bomb in the sheet. The larger one of the kinds that breathe is right before it.
            var (column, row) = kind switch
            {
                Kind.Power => (20, 2), Kind.Pierce => (20, 1), Kind.Control => (22, 2), Kind.Rubber => (24, 0), Kind.Magnet => (26, 4), _ => (22, 1)
            };
            return Cell(sheet, column - (kind is Kind.Control or Kind.Search ? 0 : bigger), row);
        }
        return new[] { Of(first, 0), Of(first, 1), Of(second, 0), Of(second, 1) };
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
        bool armed = (look & ArmingLook) != 0;
        var frames = armed ? Arming : Frames(look);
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
