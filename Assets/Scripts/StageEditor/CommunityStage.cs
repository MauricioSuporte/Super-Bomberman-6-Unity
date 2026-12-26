using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// A stage that somebody published, as the server lists it. The code comes with it, so choosing one starts at once.
[Serializable]
public sealed class CommunityStage
{
    public const string Battle = "battle", Adventure = "adventure";

    public string id = "", name = "", author = "", authorId = "", kind = Battle, code = "", bestName = "";
    public int parts, likes, plays, clears, best, myBest; // Times in thousandths of a second.
    public long created; // Seconds since 1970.
    public bool mine, liked, played, cleared;

    public bool IsAdventure => kind == Adventure;
    public string ShownId => Shown(id);
    public bool Counted => created > 0; // A stage remembered by this device has no numbers of the server.
    public int Parts => parts > 0 ? parts : AdventureStages?.stages.Count ?? 0;
    public int ClearRate => plays <= 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(clears * 100f / plays), clears > 0 ? 1 : 0, 100);
    public static string Shown(string id) => id.Length == 6 ? id.Substring(0, 3) + "-" + id.Substring(3) : id;

    CustomStage battle;
    CustomAdventure adventure;
    int missing = -1;

    public CustomStage BattleStage => battle ??= IsAdventure ? null : ReadBattle(this);
    public CustomAdventure AdventureStages => adventure ??= IsAdventure ? ReadAdventure(this) : null;
    public CustomStage First => IsAdventure ? AdventureStages?.stages[0] : BattleStage;
    public bool Readable => First != null;

    // Pieces of a newer game that this version does not have.
    public int Missing => missing >= 0 ? missing : missing = CommunityCode.MissingPieces(kind, code);

    // Lists come from outside. Nothing in them may break a menu.
    public bool Normalize()
    {
        id = CustomStage.Clean(id, 12);
        name = CustomStage.Clean(name, CustomStage.MaxName);
        author = CustomStage.Clean(author, CustomStage.MaxName);
        bestName = CustomStage.Clean(bestName, CustomStage.MaxName);
        return id.Length > 0 && name.Length > 0 && !string.IsNullOrEmpty(code) && kind is Battle or Adventure;
    }

    static CustomStage ReadBattle(CommunityStage source)
    {
        var stage = CustomStage.FromCode(source.code, true);
        if (stage == null) return null;
        stage.adventure = "";
        stage.Normalize();
        stage.id = PlayId(source.id);
        stage.name = source.name;
        stage.community = source.id;
        return stage;
    }

    static CustomAdventure ReadAdventure(CommunityStage source)
    {
        var result = CustomAdventure.FromCode(source.code, true);
        if (result == null || result.stages.Count == 0) return null;
        result.Renewed();
        result.id = PlayId(source.id);
        result.name = source.name;
        foreach (var stage in result.stages) { stage.adventure = result.id; stage.community = source.id; }
        return result;
    }

    // Always the same, so the game remembers how far this player got.
    public static string PlayId(string id) => "c-" + id;
}

// Turns stages into codes that are ready to travel, and knows whether two of them are the same.
public static class CommunityCode
{
    public static string Of(CustomStage stage)
    {
        var copy = stage.Copy().DropUserTiles();
        copy.adventure = copy.community = "";
        return copy.Normalize().ToCode();
    }

    public static string Of(CustomAdventure adventure)
    {
        var copy = adventure.Copy().DropUserTiles();
        foreach (var stage in copy.stages) stage.community = "";
        return copy.ToCode();
    }

    public static bool HasUserTiles(CustomStage stage)
    {
        static bool Own(string id) => id != null && id.StartsWith(StageTiles.UserPrefix, StringComparison.Ordinal);
        return Own(stage.ground) || Own(stage.wall) || Own(stage.block) || Array.Exists(stage.palette, Own);
    }

    // The drawing alone. Another name or place in the list keeps the proof, one moved wall does not.
    public static string Digest(CustomAdventure adventure)
    {
        var text = new StringBuilder();
        foreach (var stage in adventure.Copy().DropUserTiles().stages)
        {
            stage.id = stage.name = stage.adventure = stage.community = "";
            stage.modified = 0;
            text.Append(stage.ToJson()).Append('\n');
        }
        using var hash = SHA256.Create();
        return Hex(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())));
    }

    internal static string Hex(byte[] bytes)
    {
        var text = new StringBuilder(bytes.Length * 2);
        foreach (byte value in bytes) text.Append(value.ToString("x2"));
        return text.ToString();
    }

    public static int MissingPieces(string kind, string code)
    {
        int count = 0;
        if (kind == CommunityStage.Adventure)
        {
            foreach (var stage in CustomAdventure.RawFromCode(code)?.stages ?? new List<CustomStage>()) if (stage != null) count += Missing(stage);
        }
        else if (CustomStage.RawFromCode(code) is { } stage) count = Missing(stage);
        return count;
    }

    static int Missing(CustomStage stage)
    {
        int count = 0;
        foreach (char symbol in stage.gimmicks ?? "") if (symbol != CustomStage.Empty && StageGimmick.Find(symbol) == null) count++;
        foreach (string foe in stage.foes ?? Array.Empty<string>()) if (StageFoes.Find(foe) == null) count++;
        var tiles = new HashSet<string>(stage.palette ?? Array.Empty<string>()) { stage.ground, stage.wall, stage.block, stage.frame };
        foreach (string tile in tiles) if (!string.IsNullOrEmpty(tile) && !StageTiles.IsKnown(tile)) count++;
        if (!CustomStage.KnowsOptions(stage.effects, stage.rules)) count++;
        if (stage.boss >= StageBoss.Kinds) count++;
        if (stage.boss == (int)StageBoss.Kind.Bomber && !StageBoss.Exists(stage.bossCharacter)) count++;
        return count;
    }
}

// What this device knows about the community. It is a file of its own: the save travels to online rooms,
// and the key that proves who published a stage must never leave this place.
public static class CommunityBook
{
    [Serializable]
    sealed class Proof { public string digest; public int time; }
    [Serializable]
    sealed class Run { public string stage, token; }
    [Serializable]
    sealed class Pages
    {
        public string key = "";
        public List<Proof> proofs = new();
        public List<Run> runs = new();
    }

    const int Most = 64;
    static Pages pages;
    static string file;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStatics() => pages = null;

    static Pages Book
    {
        get
        {
            string path = Path.Combine(SaveSystem.SaveDirectoryPath, "community.json");
            if (pages != null && file == path) return pages;
            file = path;
            pages = Read(path) ?? Read(path + ".bak") ?? new Pages();
            return pages;
        }
    }

    static Pages Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var read = JsonUtility.FromJson<Pages>(File.ReadAllText(path));
            if (read == null || !IsKey(read.key)) return null;
            read.proofs ??= new List<Proof>();
            read.runs ??= new List<Run>();
            read.proofs.RemoveAll(item => item == null || string.IsNullOrEmpty(item.digest));
            read.runs.RemoveAll(item => item == null || string.IsNullOrEmpty(item.stage));
            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file + ".new", JsonUtility.ToJson(Book));
            // The key cannot be made again, so there is always one whole file.
            if (File.Exists(file)) File.Copy(file, file + ".bak", true);
            File.Copy(file + ".new", file, true);
            File.Delete(file + ".new");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Debug.LogWarning("[Community] Save failed: " + error.Message); }
    }

    static bool IsKey(string value)
    {
        if (value is not { Length: 64 }) return false;
        foreach (char c in value) if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f')) return false;
        return true;
    }

    // A random secret instead of an account. The server only keeps its fingerprint.
    public static string Key
    {
        get
        {
            var book = Book;
            if (IsKey(book.key)) return book.key;
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            book.key = CommunityCode.Hex(bytes);
            Save();
            return book.key;
        }
    }

    // Thousandths of a second of the best complete run of this exact adventure, or 0.
    public static int ProofOf(CustomAdventure adventure) => adventure.stages.Count == 0 ? 0 : Book.proofs.Find(DigestIs(CommunityCode.Digest(adventure)))?.time ?? 0;

    static Predicate<Proof> DigestIs(string digest) => item => item.digest == digest;

    public static void RememberProof(CustomAdventure adventure, float seconds)
    {
        _ = Key;
        string digest = CommunityCode.Digest(adventure);
        int time = Mathf.Max(1000, (int)(seconds * 1000f));
        var known = Book.proofs.Find(DigestIs(digest));
        if (known != null) Book.proofs.Remove(known);
        Book.proofs.Add(new Proof { digest = digest, time = known != null ? Mathf.Min(known.time, time) : time });
        if (Book.proofs.Count > Most) Book.proofs.RemoveAt(0);
        Save();
    }

    // The open run of a community adventure. It survives the game being closed between two stages.
    public static string RunOf(string stage) => Book.runs.Find(item => item.stage == stage)?.token ?? "";

    public static void RememberRun(string stage, string token)
    {
        int before = Book.runs.RemoveAll(item => item.stage == stage);
        if (string.IsNullOrEmpty(token) && before == 0) return;
        if (!string.IsNullOrEmpty(token)) Book.runs.Add(new Run { stage = stage, token = token });
        if (Book.runs.Count > Most) Book.runs.RemoveAt(0);
        Save();
    }
}
