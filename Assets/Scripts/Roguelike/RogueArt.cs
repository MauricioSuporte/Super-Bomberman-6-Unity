using System;
using UnityEngine;

// Pictures of the mode. All of them come from one imported sheet, so the peers of an online room can name them.
public static class RogueArt
{
    public const int Columns = 10;
    public enum Mark
    {
        Renew = 69, Portal = 70, Boss = 74, Lock = 75, Spark = 76, Damage = 77, Unknown = 78, Chest = 79,
        Fill = 80, Frame = 81, Warning = 82, Frost = 84, Bubble = 85, Arrow = 86, Curse = 87, Plate = 88, Star = 89,
        Coin = 100, Coins = 104, Purse = 105, ArrowRight = 106, ArrowLeft = 107, Shop = 108, SmallCoin = 109, Digit = 110, CherryBomb = 179, BareSkill = 120, BareSpecial = 126, BareEgg = 127, AnyItem = 128, SmallPowder = 129,
        Rarity = 130, FirstBare = 133, Skull = 139, FirstBomb = 90, Elite = 96, Check = 97, Book = 98, Hammer = 99
    }

    static Sprite[] sheet, effects;

    // What bursts, burns and shines in the arena: rows of frames that Tools/Roguelike/make_effects.py draws. They play as they are.
    // Nothing here is scaled, faded or tinted, or its pixels would not fit those of the game.
    public enum Effect { Pop, Plague, Ice, Undead, Crit, Gather, Risen, Shield, Doorway }
    public const int EffectFrames = 6;

    public static Sprite Frame(Effect effect, int frame)
    {
        if (effects == null || effects.Length == 0 || !effects[0]) effects = Numbered("Roguelike/RogueEffects");
        int index = (int)effect * EffectFrames + Mathf.Clamp(frame, 0, EffectFrames - 1);
        return index < effects.Length ? effects[index] : null;
    }

    // A place on the grid of the pixels.
    public static Vector3 Snap(Vector3 place) => new(Mathf.Round(place.x * 16f) / 16f, Mathf.Round(place.y * 16f) / 16f, place.z);

    static Sprite[] Numbered(string path)
    {
        static int Number(Sprite sprite) => int.TryParse(sprite.name.Substring(sprite.name.LastIndexOf('_') + 1), out int number) ? number : 0;
        var sprites = Resources.LoadAll<Sprite>(path);
        Array.Sort(sprites, (a, b) => Number(a).CompareTo(Number(b)));
        return sprites;
    }

    public static Sprite Cell(int index)
    {
        if (sheet == null || sheet.Length == 0 || !sheet[0])
            sheet = Numbered("Roguelike/RogueSheet");
        return index >= 0 && index < sheet.Length ? sheet[index] : null;
    }

    static Sprite mystery;

    // The empty place of a special bomb: one that nobody knows yet.
    static readonly string[] mysteryRows =
    {
        "..........fs....",
        ".........k.sf...",
        "........kk......",
        ".....kkkggkk....",
        "...kkbbbbggbkk..",
        "..kbblbbbbbbbbk.",
        "..kblyyyyyybbbk.",
        ".kbbyyybbyyybbbk",
        ".kbbyybbbbyybbbk",
        ".kbbbbbbbyyybbbk",
        ".kbbbbbyyybbbbbk",
        ".kbbbbbyybbbbbbk",
        "..kbbbbbbbbbbbk.",
        "..kbbbbyybbbbbk.",
        "...kkbbyybbbkk..",
        ".....kkkkkkk....",
    };

    static Sprite lowMystery;

    // The same without its spark, for a place that is lower than a tile.
    public static Sprite LowMystery() => lowMystery ? lowMystery : lowMystery = Sprite.Create(Mystery().texture, new Rect(0f, 0f, 16f, 14f), Vector2.one * 0.5f, 16f);

    public static Sprite Mystery() => mystery ? mystery : mystery = Paint(mysteryRows);

    // The flash of a critical hit. Its chance and what it does stand on it.
    static readonly string[] critRows =
    {
        ".......kk.......",
        "..kk..kvvk..kk..",
        "..kvk.kvvk.kvk..",
        "...kvkvppvkvk...",
        "....kvppppvk....",
        "..kkvppssppvkk..",
        ".kvvppssssppvvk.",
        "kvvppssssssppvvk",
        "kvvppssssssppvvk",
        ".kvvppssssppvvk.",
        "..kkvppssppvkk..",
        "....kvppppvk....",
        "...kvkvppvkvk...",
        "..kvk.kvvk.kvk..",
        "..kk..kvvk..kk..",
        ".......kk.......",
    };

    static Sprite crit;
    public static Sprite Crit() => crit ? crit : crit = Paint(critRows);

    static Sprite Paint(string[] rows)
    {
        int size = rows.Length;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            texture.SetPixel(x, size - 1 - y, rows[y][x] switch
            {
                'k' => new Color32(16, 12, 28, 255), 'b' => new Color32(74, 72, 104, 255), 'l' => new Color32(150, 148, 188, 255), 'g' => new Color32(112, 110, 146, 255),
                'y' => new Color32(255, 216, 106, 255), 'f' => new Color32(255, 120, 40, 255), 's' => new Color32(255, 232, 140, 255),
                'v' => new Color32(150, 60, 230, 255), 'p' => new Color32(214, 130, 255, 255), _ => new Color32(0, 0, 0, 0)
            });
        texture.Apply();
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, 16f);
    }

    public static Sprite Get(Mark mark, int frame = 0) => Cell((int)mark + frame);
    public static Sprite Bomb(RogueBombs.Kind kind) => kind == RogueBombs.Kind.None ? Cell(0) : kind == RogueBombs.Kind.Cherry ? Get(Mark.CherryBomb) : Cell((int)Mark.FirstBomb + (int)kind - 1);

    // The icons of the items of the game keep their place: column and row of the original sheet.
    public static Sprite Icon(string place)
    {
        int comma = place?.IndexOf(',') ?? -1;
        return comma > 0 && int.TryParse(place.Substring(0, comma), out int column) && int.TryParse(place.Substring(comma + 1), out int row)
            ? Cell(row * Columns + column) : Get(Mark.Chest);
    }

    public static Sprite Prize(RogueOffer offer) => offer.Prize switch
    {
        RoguePrize.Relic when offer.item.Length > 0 => Icon(RogueContent.Find(RogueContent.Relics, offer.item)?.icon),
        RoguePrize.Special when offer.bomb > 0 => Bomb((RogueBombs.Kind)offer.bomb),
        RoguePrize.Skill when offer.cell >= 0 && offer.item == "" && offer.bomb >= 0 && RogueRun.State.prizes.Contains(offer) => Skill(offer.bomb),
        RoguePrize.Curse when offer.item.Length > 0 => Icon(RogueContent.Find(RogueContent.Curses, offer.item)?.icon),
        _ => Prize(offer.Prize)
    };

    // Columns of the first two rows: bomb, fire, skate, glove, kick...
    public static Sprite Skill(int skill) => Item(RogueRun.SkillItem(skill));
    public static Sprite Item(ItemType item) => Cell(item switch
    {
        ItemType.BombKick => SkillKick, ItemType.BombPunch => SkillPunch, ItemType.PowerGlove => SkillGlove,
        ItemType.LineBomb => SkillLine, ItemType.DestructiblePass => SkillBlockPass, _ => SkillBombPass
    });
    const int SkillKick = 36, SkillPunch = 38, SkillGlove = 39, SkillLine = 37, SkillBlockPass = 10, SkillBombPass = 9;

    public static Sprite Prize(RoguePrize prize) => prize switch
    {
        RoguePrize.Bomb or RoguePrize.Basics => Cell(0), RoguePrize.Fire => Cell(1), RoguePrize.Speed => Cell(2), RoguePrize.Heart => Cell(11),
        RoguePrize.Damage => Get(Mark.Damage), RoguePrize.Egg => Cell(34), RoguePrize.Relic => Get(Mark.Chest), RoguePrize.Special => Cell(21),
        RoguePrize.Skill => Get(Mark.AnyItem), RoguePrize.Sparks => Get(Mark.Spark), RoguePrize.Coins => Get(Mark.Purse), RoguePrize.Curse => Get(Mark.Curse), _ => Get(Mark.Unknown)
    };

    // One coin turns. More of them lie still.
    public static Sprite Money(float value, int frame) => value < 3f ? Get(Mark.Coin, frame % 4) : Get(value < 8f ? Mark.Coins : Mark.Purse);

    static Sprite[] shop;
    public static Sprite Shop(int frame)
    {
        if (shop == null || shop.Length == 0 || !shop[0]) shop = Resources.LoadAll<Sprite>("Roguelike/RogueShop");
        return shop.Length > 0 ? shop[frame % shop.Length] : null;
    }

    // A skill without its square, in the order of BareSkill.
    static readonly ItemType[] bareSkills = { ItemType.BombKick, ItemType.LineBomb, ItemType.BombPunch, ItemType.PowerGlove, ItemType.DestructiblePass, ItemType.BombPass };
    public static Sprite BareSkill(ItemType item) => item == ItemType.FullFire ? Get(Mark.BareSkill, 8) : Get(Mark.BareSkill, Mathf.Max(0, Array.IndexOf(bareSkills, item)));

    // Only the seven pixels that a place in the bar on top has.
    static Sprite powder;
    public static Sprite Powder()
    {
        if (!powder && Get(Mark.SmallPowder) is { } cell && cell) powder = Sprite.Create(cell.texture, new Rect(cell.rect.position, Vector2.one * 7f), Vector2.one * 0.5f, 16f);
        return powder;
    }

    // Over a door there is only the thing itself, without the square of an item.
    public static Sprite Door(RogueOffer door) => door.rare ? Get(Mark.FirstBare, 5) : door.Stop == RogueStop.Shop ? Get(Mark.Shop) : Bare(door.Prize);
    public static Sprite Bare(RoguePrize prize) => prize switch
    {
        RoguePrize.Bomb or RoguePrize.Basics => Get(Mark.FirstBare), RoguePrize.Fire => Get(Mark.FirstBare, 1), RoguePrize.Speed => Get(Mark.FirstBare, 2),
        RoguePrize.Heart => Get(Mark.FirstBare, 3), RoguePrize.Damage => Get(Mark.FirstBare, 4), RoguePrize.Special => Get(Mark.BareSpecial), RoguePrize.Skill => Get(Mark.AnyItem),
        RoguePrize.Egg => Get(Mark.BareEgg), _ => Prize(prize)
    };

    // What waits behind the doors when it is more than a common room.
    public static Sprite Ahead(RogueOffer door) => (RogueRun.State.room % RogueRun.RoomsPerWorld + 2) switch
    {
        RogueRun.EliteRoom => Get(Mark.Elite), RogueRun.RoomsPerWorld => Get(Mark.Boss), _ => door.danger ? Get(Mark.Skull) : null
    };

    // A drawing in the arena. Plain renderers, because those are what the online rooms copy to everybody.
    public static SpriteRenderer Draw(string name, Transform parent, Vector3 place, Sprite sprite, int order)
    {
        var drawing = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
        drawing.transform.SetParent(parent, false);
        drawing.transform.position = place;
        drawing.sprite = sprite;
        drawing.sortingOrder = order;
        return drawing;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => sheet = shop = effects = null;
}
