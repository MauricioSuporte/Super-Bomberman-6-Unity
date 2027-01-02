using System.Collections.Generic;

// Every mechanic the editor can place. The symbol is what a stage file stores.
// Turning a tile walks through the symbols of its group.
public sealed class StageGimmick
{
    public enum Group { Movement, Explosive, Light, Solid, Hazard }

    public readonly char symbol;
    public readonly string key;      // Text and icon name.
    public readonly int mechanic;    // Battle stage that owns the behaviour.
    public readonly Group group;
    public readonly string turns;    // Same item facing up, right, down and left.
    public readonly int facing;
    public readonly bool solid, large, path;
    public readonly int limit;       // 0 means no limit.

    StageGimmick(char symbol, string key, int mechanic, Group group, string turns = null, int facing = 0,
        bool solid = false, bool large = false, bool path = false, int limit = 0)
    {
        this.symbol = symbol;
        this.key = key;
        this.mechanic = mechanic;
        this.group = group;
        this.turns = turns;
        this.facing = facing;
        this.solid = solid;
        this.large = large;
        this.path = path;
        this.limit = limit;
    }

    public const string Belts = "^>v<", Sands = "wdxa", Arrows = "1234", Spinners = "5678", Magnets = "{]}[", Currents = "ikjl";
    public const char Powder = 'p', Spring = 's', BeltReverse = 'R', BeltSpeed = 'F', PortalBlue = 'B', PortalRed = 'E',
        PortalGreen = 'N', BushClosed = 'T', BushOpen = 'O', Rail = 't', Station = 'S', RailButton = 'U', Switch = '!',
        Dynamite = 'D', PowerGround = 'f', Grate = '=', Boiler = 'H', Fuse = '~', Volcano = 'V', Geyser = 'G', Coral = 'C',
        Pyramid = 'W', Tunnel = 'u', Fragile = 'c', Push = 'M', Hole = 'h', Explosive = 'X', Rocket = 'K', ShockAcross = 'e',
        ShockUpright = 'y', Torch = 'L', Penguin = 'q', Barrel = 'Q', Igloo = 'I', HiddenFragile = 'z', SnowBall = 'o', Springboard = 'J',
        PassageUpright = 'P', PassageAcross = 'Y';

    // Mechanics that no battle arena owns. See StageHazards and the darkness of stage 3-4.
    public const int Hazards = 23, Night = 24, Border = 25;

    // These stand among the soft blocks and break like them.
    public static bool IsBlock(char symbol) => symbol is Dynamite or Explosive or Rocket;

    // Two solid ends with something between them.
    public bool HasEnds => key is "Current" or "Shock";

    public static readonly StageGimmick[] All = Build();
    static readonly Dictionary<char, StageGimmick> bySymbol = Map();

    static StageGimmick[] Build()
    {
        var list = new List<StageGimmick>();
        void Turning(string symbols, string key, int mechanic, Group group, bool solid = false, bool path = false)
        {
            for (int i = 0; i < 4; i++) list.Add(new StageGimmick(symbols[i], key, mechanic, group, symbols, i, solid, path: path));
        }
        Turning(Belts, "Belt", 5, Group.Movement, path: true);
        list.Add(new StageGimmick(BeltReverse, "BeltReverse", 5, Group.Movement));
        list.Add(new StageGimmick(BeltSpeed, "BeltSpeed", 5, Group.Movement));
        Turning(Sands, "Quicksand", 21, Group.Movement, path: true);
        list.Add(new StageGimmick(Spring, "Spring", 4, Group.Movement));
        list.Add(new StageGimmick(Springboard, "Springboard", Hazards, Group.Movement));
        list.Add(new StageGimmick(PortalBlue, "PortalBlue", 7, Group.Movement, limit: 8));
        list.Add(new StageGimmick(PortalRed, "PortalRed", 7, Group.Movement, limit: 8));
        list.Add(new StageGimmick(PortalGreen, "PortalGreen", 7, Group.Movement, limit: 8));
        // Opens the border at both ends of its column or row, like the first room of stage 3-2.
        const string passages = "PYPY";
        for (int i = 0; i < 2; i++) list.Add(new StageGimmick(passages[i], "Passage", Border, Group.Movement, passages, i, limit: 8));
        list.Add(new StageGimmick(Geyser, "Geyser", 20, Group.Movement, limit: 12));
        Turning(Currents, "Current", 20, Group.Movement);
        list.Add(new StageGimmick(Station, "Station", 9, Group.Movement, limit: 1));
        list.Add(new StageGimmick(Rail, "Rail", 9, Group.Movement, path: true));
        list.Add(new StageGimmick(Tunnel, "Tunnel", 9, Group.Movement, limit: 6));
        list.Add(new StageGimmick(RailButton, "RailButton", 9, Group.Movement, limit: 1));
        list.Add(new StageGimmick(Fragile, "Fragile", Hazards, Group.Movement));
        list.Add(new StageGimmick(HiddenFragile, "HiddenFragile", Hazards, Group.Movement));
        Turning(Arrows, "Arrow", 6, Group.Explosive);
        Turning(Spinners, "Spinner", 6, Group.Explosive);
        list.Add(new StageGimmick(Powder, "Powder", 3, Group.Explosive, path: true));
        list.Add(new StageGimmick(Dynamite, "Dynamite", 14, Group.Explosive));
        list.Add(new StageGimmick(Explosive, "Explosive", Hazards, Group.Explosive, limit: 16));
        list.Add(new StageGimmick(Rocket, "Rocket", Hazards, Group.Explosive, limit: 16));
        list.Add(new StageGimmick(PowerGround, "PowerGround", 14, Group.Explosive));
        Turning(Magnets, "Magnet", 14, Group.Solid, solid: true);
        list.Add(new StageGimmick(Grate, "Grate", 15, Group.Solid, solid: true));
        list.Add(new StageGimmick(Push, "Push", Hazards, Group.Solid, solid: true));
        list.Add(new StageGimmick(Hole, "Hole", Hazards, Group.Solid, solid: true));
        list.Add(new StageGimmick(Coral, "Coral", 20, Group.Solid, solid: true, large: true));
        list.Add(new StageGimmick(BushOpen, "BushOpen", 8, Group.Light, large: true));
        list.Add(new StageGimmick(BushClosed, "BushClosed", 8, Group.Light, large: true));
        list.Add(new StageGimmick(Igloo, "Igloo", Hazards, Group.Light, large: true, limit: 4));
        list.Add(new StageGimmick(Torch, "Torch", Hazards, Group.Light, solid: true, limit: 16));
        list.Add(new StageGimmick(Switch, "Switch", 13, Group.Light));
        const string shocks = "eyey";
        for (int i = 0; i < 2; i++) list.Add(new StageGimmick(shocks[i], "Shock", Hazards, Group.Hazard, shocks, i, limit: 8));
        list.Add(new StageGimmick(Penguin, "Penguin", Hazards, Group.Hazard, solid: true, limit: 4));
        list.Add(new StageGimmick(Barrel, "Barrel", Hazards, Group.Hazard, solid: true, large: true, limit: 3));
        list.Add(new StageGimmick(SnowBall, "SnowBall", Hazards, Group.Hazard, limit: 8));
        list.Add(new StageGimmick(Boiler, "Boiler", 18, Group.Hazard, solid: true, large: true, limit: 2));
        list.Add(new StageGimmick(Fuse, "Fuse", 18, Group.Hazard, path: true, limit: 26));
        list.Add(new StageGimmick(Volcano, "Volcano", 19, Group.Hazard, solid: true, large: true, limit: 2));
        list.Add(new StageGimmick(Pyramid, "Pyramid", 21, Group.Hazard, solid: true, large: true, limit: 2));
        return list.ToArray();
    }

    static Dictionary<char, StageGimmick> Map()
    {
        var map = new Dictionary<char, StageGimmick>();
        foreach (var item in All) map.Add(item.symbol, item);
        return map;
    }

    public static StageGimmick Find(char symbol) => bySymbol.TryGetValue(symbol, out var item) ? item : null;

    public char Turned(int quarters) => turns == null ? symbol : turns[((facing + quarters) % 4 + 4) % 4];

    // Sideways keeps vertical flows. Upright keeps horizontal ones.
    public char Mirrored(bool sideways) => turns == null || facing % 2 == (sideways ? 0 : 1) ? symbol : Turned(2);
}
