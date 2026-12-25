using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Tilemaps;

// Pictures a player drops beside the game to use as ground, walls or blocks.
//
//   CustomTiles/Ground/lava.png          one square frame, or several side by side
//   CustomTiles/Ground/lava@12.png       the same, animated at 12 frames per second
//   CustomTiles/Blocks/crate.png
//   CustomTiles/Blocks/crate_break.png   frames shown while the block breaks
public static class StageUserTiles
{
    public enum Kind { Ground, Walls, Blocks }

    public const string FolderName = "CustomTiles";
    const int MaxFiles = 48, MaxFrames = 32, MaxSide = 128;
    const long MaxBytes = 2 * 1024 * 1024;

    public sealed class Entry
    {
        public string name;
        public Sprite[] frames;
        public float speed = 8f;
        public bool solid = true;       // Players walk over ground, so it must not collide.
        internal string breakFile;
        TileBase tile;
        Destructible effect;

        UnityEngine.Tilemaps.Tile.ColliderType Shape => solid ? UnityEngine.Tilemaps.Tile.ColliderType.Grid : UnityEngine.Tilemaps.Tile.ColliderType.None;

        public TileBase Tile
        {
            get
            {
                if (tile) return tile;
                if (frames.Length > 1)
                {
                    var animated = ScriptableObject.CreateInstance<AnimatedTile>();
                    animated.m_AnimatedSprites = frames;
                    animated.m_MinSpeed = animated.m_MaxSpeed = speed;
                    animated.m_TileColliderType = Shape;
                    tile = animated;
                }
                else
                {
                    var still = ScriptableObject.CreateInstance<Tile>();
                    still.sprite = frames[0];
                    still.colliderType = Shape;
                    tile = still;
                }
                tile.name = UserName(name);
                tile.hideFlags = HideFlags.DontUnloadUnusedAsset;
                return tile;
            }
        }

        // Copies the standard effect, so timing and cleanup stay the same as in every arena.
        public Destructible BreakEffect(Destructible original)
        {
            if (effect || !original) return effect ? effect : original;
            var pictures = breakFile == null ? null : Slice(breakFile, out _);
            if (pictures == null) return original;
            if (!holder)
            {
                holder = new GameObject("Custom break effects");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            effect = UnityEngine.Object.Instantiate(original, holder.transform, false);
            effect.name = UserName(name) + " break";
            if (effect.TryGetComponent<AnimatedSpriteRenderer>(out var animation))
            {
                animation.idleSprite = pictures[0];
                animation.animationSprite = pictures;
                animation.animationTime = effect.destructionTime / pictures.Length;
            }
            if (effect.TryGetComponent<SpriteRenderer>(out var picture)) picture.sprite = pictures[0];
            return effect;
        }
    }

    static string UserName(string name) => "Custom " + name;
    static GameObject holder;
    static readonly Dictionary<string, Entry>[] entries = new Dictionary<string, Entry>[3];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Array.Clear(entries, 0, entries.Length);

    // Next to the executable. Phones and consoles without that folder use the save folder.
    public static string Root
    {
        get
        {
            string data = Application.dataPath;
            string beside = Application.platform switch
            {
                RuntimePlatform.Android or RuntimePlatform.IPhonePlayer or RuntimePlatform.WebGLPlayer => null,
                RuntimePlatform.OSXPlayer => Path.GetDirectoryName(Path.GetDirectoryName(data)),
                _ => Path.GetDirectoryName(data)
            };
            return Path.Combine(beside ?? Application.persistentDataPath, FolderName);
        }
    }

    public static IReadOnlyCollection<Entry> All(Kind kind) => Load(kind).Values;
    public static Entry Find(Kind kind, string name) => Load(kind).TryGetValue(name, out var entry) ? entry : null;

    // Creates the folders the first time the editor opens, so there is an obvious place for the pictures.
    public static bool EnsureFolders()
    {
        try
        {
            foreach (Kind kind in Enum.GetValues(typeof(Kind))) Directory.CreateDirectory(Path.Combine(Root, kind.ToString()));
            string help = Path.Combine(Root, "README.txt");
            if (!File.Exists(help)) File.WriteAllText(help, Help);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    // Changes whenever a picture is added, removed or saved again.
    public static long Stamp()
    {
        long stamp = 0;
        try
        {
            foreach (Kind kind in Enum.GetValues(typeof(Kind)))
            {
                string folder = Path.Combine(Root, kind.ToString());
                if (!Directory.Exists(folder)) continue;
                foreach (string file in Directory.GetFiles(folder, "*.png")) stamp = unchecked(stamp * 31 + file.GetHashCode() + File.GetLastWriteTimeUtc(file).Ticks);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return stamp;
    }

    static readonly List<string> ignored = new();

    // Pictures that could not be used, so the creator can say which.
    public static IReadOnlyList<string> Ignored => ignored;

    public static void Reload()
    {
        ignored.Clear();
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i] == null) continue;
            entries[i] = null;
        }
    }

    static Dictionary<string, Entry> Load(Kind kind)
    {
        if (entries[(int)kind] != null) return entries[(int)kind];
        var found = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        entries[(int)kind] = found;
        if (Application.isBatchMode) return found; // Servers only need the shapes.
        string folder = Path.Combine(Root, kind.ToString());
        try
        {
            if (!Directory.Exists(folder)) return found;
            var files = Directory.GetFiles(folder, "*.png");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                if (found.Count >= MaxFiles) break;
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.EndsWith("_break", StringComparison.OrdinalIgnoreCase)) continue;
                var frames = Slice(file, out float speed);
                if (frames == null) { ignored.Add(Path.GetFileName(file)); continue; }
                int mark = name.LastIndexOf('@');
                if (mark > 0) name = name.Substring(0, mark);
                if (name.Length > 40) name = name.Substring(0, 40);
                if (found.ContainsKey(name)) continue;
                string broken = Path.Combine(folder, name + "_break.png");
                found.Add(name, new Entry { name = name, frames = frames, speed = speed, solid = kind != Kind.Ground, breakFile = File.Exists(broken) ? broken : null });
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning("Custom tiles could not be read: " + error.Message);
        }
        return found;
    }

    static Sprite[] Slice(string file, out float speed)
    {
        speed = 8f;
        string name = Path.GetFileNameWithoutExtension(file);
        int mark = name.LastIndexOf('@');
        if (mark > 0 && int.TryParse(name.Substring(mark + 1), out int chosen)) speed = Mathf.Clamp(chosen, 1, 30);
        try
        {
            if (new FileInfo(file).Length > MaxBytes) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            if (!texture.LoadImage(File.ReadAllBytes(file)) || texture.height > MaxSide || texture.width < texture.height ||
                texture.width % texture.height != 0 || texture.width / texture.height > MaxFrames)
            {
                Debug.LogWarning($"{Path.GetFileName(file)} was skipped. Use square frames side by side, up to {MaxSide} pixels tall.");
                UnityEngine.Object.Destroy(texture);
                return null;
            }
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            int side = texture.height;
            var frames = new Sprite[texture.width / side];
            for (int i = 0; i < frames.Length; i++)
            {
                frames[i] = Sprite.Create(texture, new Rect(i * side, 0, side, side), new Vector2(0.5f, 0.5f), side, 0, SpriteMeshType.FullRect);
                frames[i].name = $"{UserName(name)} {i}";
                frames[i].hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            return frames;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    const string Help =
@"SUPER BOMBERMAN 6 - CUSTOM TILES

Put PNG pictures in these folders. They appear in the stage creator under ""Mine"".

  Ground   floor
  Walls    hard blocks
  Blocks   soft blocks

Each picture is one square frame. 16x16 pixels matches the rest of the game.
To animate it, place several square frames side by side, for example 64x16 for 4 frames.
Add @ and a number to the name to choose the speed in frames per second: lava@12.png

To show your own breaking animation for Blocks\crate.png, add Blocks\crate_break.png
with its frames side by side.

Transparent pixels show the ground behind walls and blocks.
Other players in an online match see the standard tile instead of your picture.
";
}
