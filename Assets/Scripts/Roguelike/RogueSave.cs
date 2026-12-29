using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Assets.Scripts.Netcode;
using UnityEngine;

// One moment of a run: the room as it stands, who is in it and what flies through it.
[Serializable]
public sealed class RogueSnapshot
{
    public int version;
    public RogueState state;
    public EndlessState endless; // Set in place of the other one when the room belongs to the endless mode.
    public List<Thing> hidden = new(); // What the blocks still keep.
    public string stage = "";
    public string eliteFoe = "";
    public int elite = -1, reward = -1, extraArmor, summoned, gift = -1;
    public int[] doors = Array.Empty<int>();
    public bool eliteClaimed, harmed, greeted;
    public List<string> tiles = new();
    public int[] blocks = Array.Empty<int>(); // One number for each cell: 0 is open, the others count the names above.
    public Vector3Int[] hazards = Array.Empty<Vector3Int>();
    public List<Person> people = new();
    public List<Foe> foes = new();
    public List<Thing> items = new(), mounts = new(), coins = new();
    public List<Charge> bombs = new();
    public List<Trap> traps = new(), strikes = new();

    // The rival is one of the people too. What only a guard has is among the foes.
    [Serializable]
    public sealed class Person
    {
        public int id, life, bombs, fire, speed, skills, mount, character, skin;
        public bool down;
        public float safe; // Seconds in which nothing hurts yet.
        public Vector2 place;
        public List<int> eggs = new();
    }

    [Serializable]
    public sealed class Foe
    {
        public string kind = "";
        public Vector2 place;
        public int life, full, armor, fullArmor, speed;
        public bool boss, elite, small, called, raging, cheated;
        public float safe, shield;
        public float[] tricks = Array.Empty<float>();
    }

    [Serializable] public sealed class Thing { public int type; public float value; public Vector2 place; }
    [Serializable] public sealed class Trap { public int reach; public float left; public int[] cells = Array.Empty<int>(); }

    [Serializable]
    public sealed class Charge
    {
        public int owner, first, second;
        public int[] levels = Array.Empty<int>();
        public bool rogue, fused, extra, crit, solo;
        public float fuse;
        public Vector2 place;
    }
}

// Keeps a run that somebody leaves, so it goes on from the same moment: the same enemies with the same life, the same
// blocks, the same fuses. There is one moment only. It moves with the game and is gone as soon as everybody has fallen.
public static class RogueSave
{
    const int Version = 1, LongestFile = 1 << 17, LongestText = 1 << 20;
    static readonly object gate = new();
    static int ticket;
    static readonly Dictionary<string, int> written = new();

    // The moment that the next room begins with.
    internal static RogueSnapshot Back { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Back = null;

    // A run in a room of the internet has its own page. It belongs to the owner of the room.
    static string PathOf(bool online, bool endless) => Path.Combine(SaveSystem.SaveDirectoryPath, (endless ? "endless" : "rogue") + (online ? "-run-online.dat" : "-run.dat"));

    static bool IsEndless(RogueSnapshot moment) => moment.endless is { players: { Count: > 0 } };

    // ----- Writing -----

    public static void Keep(RogueSnapshot moment, bool now)
    {
        moment.version = Version;
        string json = JsonUtility.ToJson(moment);
        if (NetSync.IsOnline)
        {
            if (NetSync.IsServer) BombermanNetworkManager.ServerSendRogueRun(Pack(json), IsEndless(moment));
            return;
        }
        Write(() => Pack(json), PathOf(false, IsEndless(moment)), now);
    }

    // Nothing to go on with any more.
    public static void Drop(bool endless = false)
    {
        if (!Application.isPlaying) return;
        if (NetSync.IsOnline)
        {
            if (NetSync.IsServer) BombermanNetworkManager.ServerSendRogueRun(Array.Empty<byte>(), endless);
            return;
        }
        Write(null, PathOf(false, endless), true);
    }

    internal static void Store(byte[] data, bool endless)
    {
        if (data == null || data.Length == 0) Write(null, PathOf(true, endless), true);
        else if (data.Length <= LongestFile) Write(() => data, PathOf(true, endless), false);
    }

    // The packing and the disk stay out of the way of the game. The newest moment always wins.
    static void Write(Func<byte[]> make, string path, bool now)
    {
        int mine = Interlocked.Increment(ref ticket);
        void Work()
        {
            lock (gate)
            {
                if (written.TryGetValue(path, out int last) && mine < last) return;
                written[path] = mine;
                try
                {
                    if (make == null) { if (File.Exists(path)) File.Delete(path); return; }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    // Whatever happens in the middle, one whole file stays.
                    File.WriteAllBytes(path + ".new", make());
                    if (File.Exists(path)) File.Replace(path + ".new", path, null);
                    else File.Move(path + ".new", path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Debug.LogWarning("[RogueSave] " + error.Message); }
            }
        }
        if (now) Work();
        else Task.Run(Work);
    }

    // ----- Reading -----

    internal static byte[] Load(bool online, bool endless = false)
    {
        lock (gate)
        {
            try
            {
                string path = PathOf(online, endless);
                return File.Exists(path) && new FileInfo(path).Length <= LongestFile ? File.ReadAllBytes(path) : Array.Empty<byte>();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return Array.Empty<byte>(); }
        }
    }

    // The run that waits on this machine. Null without one, or when this version of the game can not read it.
    public static RogueSnapshot Kept(bool endless = false) => Read(Load(false, endless), endless);

    // What the abandoned run earned is still theirs.
    public static void Abandon(bool endless = false)
    {
        CountLate(Kept(endless));
        Drop(endless);
    }

    internal static void CountLate(RogueSnapshot old)
    {
        if (old == null) return;
        if (IsEndless(old)) EndlessRun.CountLate(old.endless);
        else RogueRun.CountLate(old.state);
    }

    public static byte[] Pack(string json)
    {
        using var output = new MemoryStream();
        using (var zip = new DeflateStream(output, System.IO.Compression.CompressionLevel.Fastest))
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            zip.Write(bytes, 0, bytes.Length);
        }
        return output.ToArray();
    }

    // In a room this comes from another machine, so nothing in it is taken on trust.
    public static RogueSnapshot Read(byte[] data, bool endless = false)
    {
        if (data == null || data.Length == 0 || data.Length > LongestFile) return null;
        try
        {
            using var zip = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
            var buffer = new byte[LongestText];
            int length = 0, read;
            while (length < buffer.Length && (read = zip.Read(buffer, length, buffer.Length - length)) > 0) length += read;
            return Check(JsonUtility.FromJson<RogueSnapshot>(Encoding.UTF8.GetString(buffer, 0, length)), endless);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException) { return null; }
    }

    static RogueSnapshot Check(RogueSnapshot moment, bool endless)
    {
        if (moment is not { version: Version, state: { } state } || IsEndless(moment) != endless) return null;
        var seats = Seats(moment);
        if (seats.Count is < 1 or > BossSeat - 1 || CustomStage.FromJson(moment.stage) is not { InAdventure: true }) return null;
        if (!seats.TrueForAll(id => id > 0 && id < BossSeat && moment.people.Exists(person => person.id == id))) return null;
        if (moment.people.TrueForAll(person => person.down || person.id == BossSeat)) return null;
        // Tampered numbers may be odd, but never endless.
        if (endless)
        {
            var round = moment.endless;
            if (round.round < 0 || round.round > EndlessRun.LastKept || round.Phase is not (EndlessPhase.Fight or EndlessPhase.Clear)) return null;
            round.kills = Mathf.Clamp(round.kills, 0, (round.round + 1) * CustomStage.Cells);
            round.song = Mathf.Clamp(round.song, 0, EndlessRun.Songs);
            round.seconds = Sound(round.seconds) ? Mathf.Max(0f, round.seconds) : 0f;
            Shorten(round.recent, 12);
        }
        else
        {
            if (state.room < 0 || state.room >= RogueRun.Rooms || state.Phase is not (RoguePhase.Fight or RoguePhase.Prize)) return null;
            state.sparks = Mathf.Clamp(state.sparks, 0, 5000);
            state.seconds = Sound(state.seconds) ? Mathf.Max(0f, state.seconds) : 0f;
        }
        moment.hidden.RemoveAll(item => !Sound(item.value));
        Shorten(moment.hidden, CustomStage.Cells);
        moment.people.RemoveAll(person => !Sound(person.place) || person.id is < 1 or > BossSeat);
        moment.foes.RemoveAll(foe => !Sound(foe.place) || foe.life <= 0);
        moment.items.RemoveAll(item => !Sound(item.place));
        moment.mounts.RemoveAll(item => !Sound(item.place));
        moment.coins.RemoveAll(item => !Sound(item.place) || !Sound(item.value));
        moment.bombs.RemoveAll(bomb => !Sound(bomb.place) || !Sound(bomb.fuse));
        Shorten(moment.foes, 64); Shorten(moment.items, 160); Shorten(moment.mounts, 16); Shorten(moment.coins, 300); Shorten(moment.bombs, 64); Shorten(moment.traps, 32); Shorten(moment.strikes, 16);
        return moment;
    }

    const int BossSeat = StageBoss.PlayerId;
    static bool Sound(float number) => !float.IsNaN(number) && Mathf.Abs(number) < 1e6f;
    static bool Sound(Vector2 place) => Sound(place.x) && Sound(place.y);
    static void Shorten<T>(List<T> list, int most) { if (list.Count > most) list.RemoveRange(most, list.Count - most); }

    static List<int> Seats(RogueSnapshot moment) => IsEndless(moment) ? new List<int>(moment.endless.players) : moment.state.players.ConvertAll(build => build.id);

    // The seats of a new room may have other numbers than the ones of the old room.
    public static bool Seat(RogueSnapshot moment, IReadOnlyList<int> players)
    {
        if (moment == null) return false;
        var old = Seats(moment);
        if (old.Count != players.Count) return false;
        var seats = new Dictionary<int, int>();
        var next = new List<int>(players);
        old.Sort();
        next.Sort();
        for (int i = 0; i < old.Count; i++) seats[old[i]] = next[i];
        int Of(int id) => seats.TryGetValue(id, out int seat) ? seat : id;
        foreach (var build in moment.state.players) build.id = Of(build.id);
        if (IsEndless(moment)) moment.endless.players = moment.endless.players.ConvertAll(Of);
        foreach (var person in moment.people) person.id = Of(person.id);
        foreach (var bomb in moment.bombs) bomb.owner = Of(bomb.owner);
        foreach (var coin in moment.coins) coin.type = Of(coin.type); // Who dropped it, when it belongs to somebody.
        return true;
    }

    // ----- Going back -----

    internal static void Prepare(RogueSnapshot moment) => Back = moment;

    internal static RogueSnapshot Take()
    {
        var moment = Back;
        Back = null;
        return moment;
    }

    // Everybody gets their things back before they appear.
    internal static void Dress()
    {
        if (Back == null) return;
        foreach (var person in Back.people) Dress(person, PlayerPersistentStats.Get(person.id));
    }

    static void Dress(RogueSnapshot.Person person, PlayerPersistentStats.PlayerState state)
    {
        bool Has(int skill) => (person.skills & 1 << skill) != 0;
        state.Life = Mathf.Max(1, person.life);
        state.BombAmount = Mathf.Clamp(person.bombs, 1, PlayerPersistentStats.MaxBombAmount);
        state.ExplosionRadius = Mathf.Clamp(person.fire, 1, PlayerPersistentStats.MaxExplosionRadius);
        state.SpeedInternal = PlayerPersistentStats.ClampSpeedInternal(person.speed);
        state.CanKickBombs = Has(0); state.CanPunchBombs = Has(1); state.HasPowerGlove = Has(2); state.HasLineBomb = Has(3);
        state.CanPassBombs = Has(4); state.CanPassDestructibles = Has(5); state.HasPierceBombs = Has(6); state.HasControlBombs = Has(7);
        state.HasPowerBomb = Has(8); state.HasRubberBombs = Has(9); state.HasMagnetBomb = Has(10); state.HasSearchBomb = Has(11); state.HasFullFire = Has(12); state.HasCherryBomb = Has(13);
        state.MountedLouie = Enum.IsDefined(typeof(MountedType), person.mount) ? (MountedType)person.mount : MountedType.None;
        state.QueuedEggs.Clear();
        foreach (int egg in person.eggs) if (Enum.IsDefined(typeof(ItemType), egg) && state.QueuedEggs.Count < 8) state.QueuedEggs.Add((ItemType)egg);
        Face(person, state);
    }

    internal static void Face(RogueSnapshot.Person person, PlayerPersistentStats.PlayerState state)
    {
        var character = (BomberCharacter)person.character;
        if (!BomberSkinResourceCatalog.IsAvailableCharacter(character)) character = BomberCharacter.Bomberman;
        state.Character = character;
        state.Skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, (BomberSkin)person.skin);
    }

    internal static RogueSnapshot.Person Portray(int id, PlayerPersistentStats.PlayerState state)
    {
        int skills = 0;
        void Add(int skill, bool has) { if (has) skills |= 1 << skill; }
        Add(0, state.CanKickBombs); Add(1, state.CanPunchBombs); Add(2, state.HasPowerGlove); Add(3, state.HasLineBomb);
        Add(4, state.CanPassBombs); Add(5, state.CanPassDestructibles); Add(6, state.HasPierceBombs); Add(7, state.HasControlBombs);
        Add(8, state.HasPowerBomb); Add(9, state.HasRubberBombs); Add(10, state.HasMagnetBomb); Add(11, state.HasSearchBomb); Add(12, state.HasFullFire); Add(13, state.HasCherryBomb);
        return new RogueSnapshot.Person
        {
            id = id, life = state.Life, bombs = state.BombAmount, fire = state.ExplosionRadius, speed = state.SpeedInternal, skills = skills,
            mount = (int)state.MountedLouie, character = (int)state.Character, skin = (int)state.Skin, eggs = state.QueuedEggs.ConvertAll(egg => (int)egg)
        };
    }

    // An enemy of the lists, or one of the pieces it falls into.
    internal static GameObject Prefab(string kind)
    {
        foreach (var list in new[] { RogueContent.Enemies, RogueContent.Elites })
            foreach (var foe in list)
            {
                if (StageFoe.Load(foe.id)?.prefab is not { } prefab || !prefab) continue;
                if (prefab.name == kind) return prefab;
                if (prefab.TryGetComponent<EnemyMovementController>(out var body) && body.Pieces is { } piece && piece && piece.name == kind) return piece;
            }
        return null;
    }
}
