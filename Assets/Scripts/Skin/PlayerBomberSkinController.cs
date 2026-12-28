using System.Collections.Generic;
using UnityEngine;

public class PlayerBomberSkinController : MonoBehaviour
{
    const string LogPrefix = "[PlayerBomberSkinController]";

    [Header("Sprite Settings")]
    [SerializeField] private BomberCharacter character = BomberCharacter.Bomberman;
    [SerializeField] private string spritesResourcesPath = BomberSkinResourceCatalog.BombermanGeneratedResourcesPath;
    [SerializeField] private bool enableSurgicalLogs;

    readonly Dictionary<BomberSkin, Dictionary<int, Sprite>> skinFrameMaps = new();
    readonly Dictionary<AnimatedSpriteRenderer, float> baseAnimationTimes = new();

    readonly List<AnimatedSpriteRenderer> renderers = new();
    readonly Dictionary<string, AnimatedSpriteRenderer> renderersByName = new();

    const float LadyBomberEndStageSpeedMultiplier = 1.5f;
    const float KamikazeBomberAfkSpeedMultiplier = 1.25f;
    static readonly int[] WalkFramePattern = { -1, -2, -1, 0, 1, 2, 1, 0 };
    // Sprite-sheet animation indices. Update this block when the shared bomber template changes.
    static readonly int[] BombermanAfkFrames = { 130, 129, 128, 129, 130, 131, 132, 131 };
    static readonly int[] ForwardReverseAfkFrames = { 128, 129, 130, 131, 132, 131, 130, 129 };
    static readonly float[] BombermanPalette2AfkDurations = { 1.2f, 0.18f, 0.18f, 1.2f, 0.6f, 1.2f, 0.18f, 0.18f };
    // Attachment frames 7, 6, 8, 6, played four times and held on frame 6.
    static readonly int[] BombermanPalette2EndStageFrames =
    {
        109, 108, 110, 108, 109, 108, 110, 108, 109, 108, 110, 108, 109, 108, 110, 108
    };
    static readonly int[] LadyBomberAfkFrames = { 126, 125, 124, 123, 122, 125 };
    static readonly int[] TinyBomberAfkFrames =
    {
        130, 129, 128, 129, 128, 129, 128, 129,
        130, 131, 132, 131, 132, 131, 132, 131
    };
    static readonly int[] MinerBomberAfkFrames = { 128, 129, 130, 131, 132, 132, 131, 130, 129 };
    static readonly int[] KamikazeBomberAfkFrames =
    {
        131, 132, 133, 134, 135, 136, 137, 138,
        139, 140, 141, 142, 143, 144, 145, 146, 147
    };
    static readonly int[] BigBomberAfkFrames =
    {
        126, 127, 128, 129, 130, 131, 132, 133, 134,
        135, 136, 137, 138, 139, 140, 141, 142, 143
    };
    static readonly int[] BigBomberEndStageFrames = { 146, 147, 148, 149, 150, 151, 152, 153, 154 };
    static readonly int[] BookwormAfkFrames = { 128, 129, 130, 131, 132, 154, 155, 156, 157 };
    static readonly int[] BookwormEndStageFrames =
    {
        108, 109, 110, 161, 162, 158, 159, 160
    };
    // Lifts the tea bowl, holds the last sip and lowers it again.
    static readonly int[] GrampaBomberAfkFrames = { 128, 128, 129, 130, 131, 131, 130, 129 };
    // Blinks, lowers the visor, draws the light twice and raises the visor again. Order and times of the artist.
    static readonly int[] BonsaberBomberAfkFrames =
    {
        131, 132, 131, 132, 131, 133, 134, 135,
        136, 137, 136, 137, 136, 137, 136, 137,
        138, 139, 140, 141, 142, 139, 140, 141, 142, 138,
        136, 137, 135, 134, 133, 132
    };
    static readonly float[] BonsaberBomberAfkDurations =
    {
        0.6f, 0.6f, 0.6f, 0.6f, 1.2f, 0.2f, 0.2f, 0.2f,
        0.16f, 0.16f, 0.16f, 0.16f, 0.16f, 0.16f, 0.16f, 0.16f,
        0.24f, 0.18f, 0.18f, 0.18f, 0.18f, 0.18f, 0.18f, 0.18f, 0.18f, 0.24f,
        0.16f, 0.1f, 0.2f, 0.2f, 0.2f, 0.1f
    };
    static readonly int[] DismountedAfk2Frames = { 19, 20, 65, 66, 89, 90, 42, 43 };
    static readonly int[] BombermanTimeOverFrames = { 98, 97, 96, 95, 94 };
    static readonly int[] TinyBomberTimeOverFrames = { 98, 97, 96, 95, 94 };
    // Frame 98 is empty in this sheet. The tears fly outwards, so the loop runs forwards.
    static readonly int[] GrampaBomberTimeOverFrames = { 94, 95, 96, 97 };
    // In the order of the sheet: the tears run down, so the loop does not turn back.
    static readonly int[] BonsaberBomberTimeOverFrames = { 94, 95, 96, 97, 98 };
    static readonly int[] LadyBomberTimeOverFrames = { 94, 95 };
    static readonly int[] BombermanCorneredFrames = { 103, 104, 105, 105, 106, 105, 107 };
    static readonly int[] LadyBomberCorneredFrames = { 100, 101, 102, 102, 103, 102, 104 };
    const int CorneredLoopStartFrame = 3;
    static readonly int[] BombermanDeathFrames = BuildSmoothedDeathFrames(BuildDeathFrames(112));
    static readonly int[] BigBomberDeathFrames = BuildSmoothedDeathFrames(BuildDeathFrames(109));
    static readonly int[] LadyBomberDeathFrames = BuildSmoothedDeathFrames(BuildDeathFrames(106));
    static readonly int[] DeathJumpTileHeights = { 0, 0, 1, 2, 3, 2, 1, 0 };
    const float DeathSequenceDuration = 1f;
    const float DeathJumpTileWorldSize = 0.8f;
    const int OriginalDeathFrameCount = 26;
    const int OriginalDeathJumpFrameCount = 8;
    static readonly int[] BombermanEndStageFrames = { 108, 109, 108, 110, 108, 109, 108, 110 };
    static readonly int[] TinyBomberEndStageFrames = { 108, 109, 110, 133, 134, 136, 137, 138, 139, 140 };
    static readonly int[] LadyBomberEndStageFrames =
    {
        128, 129, 130, 131, 132, 133, 134, 135, 136,
        137, 138, 139, 140, 141, 142, 143, 144
    };
    static readonly int[] CossackBomberEndStageFrames = { 108, 109, 110, 133 };
    static readonly int[] MinerBomberEndStageFrames = { 2, 108, 109, 110, 133 };
    // Raises the cane, then opens the fan and holds it.
    static readonly int[] GrampaBomberEndStageFrames = { 108, 109, 110, 132, 133, 134 };
    static readonly int[] KamikazeBomberEndStageFrames = { 108, 109, 110, 128, 129 };
    static readonly int[] MechaBomberEndStageFrames =
    {
        108, 109, 110, 133, 134, 135, 136, 137, 138, 139, 140, 141, 142
    };

    readonly struct WalkDefinition
    {
        public readonly string RendererName;
        public readonly int IdleFrame;

        public WalkDefinition(string rendererName, int idleFrame)
        {
            RendererName = rendererName;
            IdleFrame = idleFrame;
        }
    }

    static readonly WalkDefinition[] WalkDefinitions =
    {
        new("Down", 2),
        new("Right", 25),
        new("Left", 48),
        new("Up", 72)
    };

    readonly struct FrameSequenceDefinition
    {
        public readonly string RendererName;
        public readonly int[] Frames;

        public FrameSequenceDefinition(string rendererName, int[] frames)
        {
            RendererName = rendererName;
            Frames = frames;
        }
    }

    static readonly FrameSequenceDefinition[] PunchDefinitions =
    {
        new("PunchDown", new[] { 21, 22 }),
        new("PunchRight", new[] { 44, 45 }),
        new("PunchLeft", new[] { 67, 68 }),
        new("PunchUp", new[] { 91, 92 })
    };

    static readonly FrameSequenceDefinition[] PowerGlovePickupDefinitions =
    {
        new("PickBombDown", new[] { 7, 6, 5 }),
        new("PickBombRight", new[] { 31, 30, 29, 28 }),
        new("PickBombLeft", new[] { 54, 53, 52, 51 }),
        new("PickBombUp", new[] { 78, 77, 76, 75 })
    };

    static readonly FrameSequenceDefinition[] PowerGloveCarryDefinitions =
    {
        new("CarryBombDown", new[] { 8, 5, 9, 5 }),
        new("CarryBombRight", new[] { 32, 28, 33, 28 }),
        new("CarryBombLeft", new[] { 55, 51, 56, 51 }),
        new("CarryBombUp", new[] { 79, 75, 80, 75 })
    };

    // Battle Mode 11 rope: preparation is Descend + 1; dash alternates preparation + 1/+2.
    static readonly FrameSequenceDefinition[] BattleMode11PreparingDefinitions =
    {
        new("PreparingDown", new[] { 18 }),
        new("PreparingRight", new[] { 41 }),
        new("PreparingLeft", new[] { 64 }),
        new("PreparingUp", new[] { 88 })
    };

    static readonly FrameSequenceDefinition[] BattleMode11DashDefinitions =
    {
        new("DashDown", new[] { 19, 20 }),
        new("DashRight", new[] { 42, 43 }),
        new("DashLeft", new[] { 65, 66 }),
        new("DashUp", new[] { 89, 90 })
    };

    public void ApplyFromIdentity()
    {
        var id = GetComponentInParent<PlayerIdentity>(true);
        if (id == null || id.playerId <= 0)
            return;

        int playerId = Mathf.Clamp(id.playerId, 1, 6);
        var state = PlayerPersistentStats.Get(playerId);

        Apply(state.Character, state.Skin);
    }

    public void SetSkin(int playerId, BomberSkin skin)
    {
        var state = PlayerPersistentStats.Get(playerId);
        state.Skin = skin;
        Apply(state.Character, skin);
    }

    public void SetCharacterAndSkin(int playerId, BomberCharacter selectedCharacter, BomberSkin skin)
    {
        var state = PlayerPersistentStats.Get(playerId);
        state.Character = selectedCharacter;
        state.Skin = skin;
        Apply(selectedCharacter, skin);
    }

    public void Apply(BomberSkin skin)
    {
        Apply(character, skin);
    }

    public void Apply(BomberCharacter selectedCharacter, BomberSkin skin)
    {
        if (character != selectedCharacter)
        {
            character = selectedCharacter;
            spritesResourcesPath = BomberSkinResourceCatalog.GetGeneratedResourcesPath(character);
            skinFrameMaps.Clear();
        }
        else if (string.IsNullOrWhiteSpace(spritesResourcesPath) ||
                 spritesResourcesPath != BomberSkinResourceCatalog.GetGeneratedResourcesPath(character))
        {
            spritesResourcesPath = BomberSkinResourceCatalog.GetGeneratedResourcesPath(character);
            skinFrameMaps.Clear();
        }

        skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, skin);
        EnsureCache(skin);

        if (!skinFrameMaps.TryGetValue(skin, out var targetMap) || targetMap.Count == 0)
        {
            SLog($"Apply skipped | skin={skin} no sprites loaded from {spritesResourcesPath}");
            return;
        }

        IndexRenderers();
        for (int i = 0; i < WalkDefinitions.Length; i++)
        {
            WalkDefinition definition = WalkDefinitions[i];
            AnimatedSpriteRenderer renderer = FindAnimatedRenderer(definition.RendererName);
            ApplyWalkDefinition(renderer, definition, targetMap, skin);
        }

        bool usePalette2Animations = character == BomberCharacter.Bomberman && skin == BomberSkin.Palette2;
        InactivityAnimation inactivity = GetComponentInParent<InactivityAnimation>(true);
        if (inactivity != null)
            inactivity.KeepPrimaryLoopUntilInput = usePalette2Animations;

        int[] afkFrames = usePalette2Animations
            ? ForwardReverseAfkFrames
            : GetAfkFrames(character);
        float afkSpeedMultiplier = GetAfkSpeedMultiplier(character);
        ApplyFrameSequence(
            FindAnimatedRenderer("Afk"),
            "Afk",
            afkFrames[0],
            afkFrames,
            targetMap,
            skin,
            speedMultiplier: afkSpeedMultiplier,
            frameDurations: usePalette2Animations ? BombermanPalette2AfkDurations : GetAfkDurations(character)
        );

        ApplyFrameSequence(
            FindAnimatedRenderer("Afk2"),
            "Afk2",
            DismountedAfk2Frames[0],
            DismountedAfk2Frames,
            targetMap,
            skin
        );

        int[] timeOverFrames = GetTimeOverFrames(character);
        bool timeOverPingPong = ShouldPingPongTimeOver(character);

        ApplyFrameSequence(
            FindAnimatedRenderer("TimeOver"),
            "TimeOver",
            timeOverFrames[0],
            timeOverFrames,
            targetMap,
            skin,
            loop: true,
            pingPong: timeOverPingPong
        );

        int[] stunFrames = character == BomberCharacter.LadyBomber
            ? new[] { 96, 97, 98, 99 }
            : new[] { 99, 100, 101, 102 };
        ApplyFrameSequence(FindAnimatedRenderer("Stun"), "Stun", stunFrames[0], stunFrames, targetMap, skin, loop: true);
        int[] headFrames = BomberSkinResourceCatalog.GetCharacterFolderName(character) switch
        {
            "BigBomber" => new[] { 144, 155, 145, 156 },
            "Bookworm" => new[] { 134, 136, 135, 137 },
            _ => GetLastHeadFrames(targetMap)
        };
        ApplyDirectionFrames("HeadOnly", headFrames, targetMap, skin);

        ApplyDirectionFrames("MountAscend", new[] { 16, 39, 62, 86 }, targetMap, skin);
        ApplyDirectionFrames("MountDescend", new[] { 17, 40, 63, 87 }, targetMap, skin);
        MovementController movement = GetComponentInParent<MovementController>(true);
        if (movement != null)
        {
            movement.AnimateFootstepsAtRest = BomberSkinResourceCatalog.GetCharacterFolderName(character) == "CossackBomber";
            ApplySingleFrame(movement.mountedSpriteDown, "MountedDown", 14, targetMap, skin);
            ApplySingleFrame(movement.mountedSpriteRight, "MountedRight", 37, targetMap, skin);
            ApplySingleFrame(movement.mountedSpriteLeft, "MountedLeft", 60, targetMap, skin);
            ApplySingleFrame(movement.mountedSpriteUp, "MountedUp", 84, targetMap, skin);
            ApplySingleFrame(movement.spriteRendererFall, "Fall", 10, targetMap, skin);
            ApplyFrameSequence(movement.SpringLookUpDown, "SpringLookUpDown", 15, new[] { 12, 15 }, targetMap, skin, loop: false);
            ApplyFrameSequence(movement.SpringLookUpRight, "SpringLookUpRight", 38, new[] { 35, 38 }, targetMap, skin, loop: false);
            ApplyFrameSequence(movement.SpringLookUpLeft, "SpringLookUpLeft", 61, new[] { 58, 61 }, targetMap, skin, loop: false);
            ApplyFrameSequence(movement.SpringLookUpUp, "SpringLookUpUp", 85, new[] { 82, 85 }, targetMap, skin, loop: false);
        }

        int[] corneredFrames = GetCorneredFrames(character);
        ApplyFrameSequence(
            FindAnimatedRenderer("Cornered"),
            "Cornered",
            corneredFrames[0],
            corneredFrames,
            targetMap,
            skin,
            loop: true,
            loopStartFrame: CorneredLoopStartFrame
        );

        int[] deathFrames = GetDeathFrames(character);
        ApplyFrameSequence(
            FindAnimatedRenderer("Death"),
            "Death",
            deathFrames[0],
            deathFrames,
            targetMap,
            skin,
            loop: false,
            sequenceDuration: DeathSequenceDuration,
            frameOffsets: BuildDeathFrameOffsets(deathFrames.Length),
            frameDurations: BuildDeathFrameDurations(deathFrames.Length)
        );

        int[] endStageFrames = GetEndStageFrames(character, skin);
        ApplyFrameSequence(
            FindAnimatedRenderer("EndStage"),
            "EndStage",
            endStageFrames[0],
            endStageFrames,
            targetMap,
            skin,
            loop: ShouldLoopEndStage(character),
            speedMultiplier: GetEndStageSpeedMultiplier(character)
        );

        for (int i = 0; i < PunchDefinitions.Length; i++)
        {
            FrameSequenceDefinition definition = PunchDefinitions[i];
            ApplyFrameSequence(
                FindAnimatedRenderer(definition.RendererName),
                definition.RendererName,
                definition.Frames[0],
                definition.Frames,
                targetMap,
                skin,
                loop: false
            );
        }

        ApplyFrameSequenceDefinitions(PowerGlovePickupDefinitions, targetMap, skin, loop: false);
        ApplyFrameSequenceDefinitions(BattleMode11PreparingDefinitions, targetMap, skin, loop: true);
        ApplyFrameSequenceDefinitions(BattleMode11DashDefinitions, targetMap, skin, loop: true);
        ApplyFrameSequenceDefinitions(
            PowerGloveCarryDefinitions,
            targetMap,
            skin,
            loop: true,
            idleFrameIndex: 1
        );
    }

    static int[] GetLastHeadFrames(Dictionary<int, Sprite> frames)
    {
        int max = -1;
        foreach (int frame in frames.Keys)
            if (frame > max) max = frame;

        return new[] { max - 3, max - 1, max - 2, max };
    }

    void ApplyDirectionFrames(string rendererPrefix, int[] downRightLeftUp, Dictionary<int, Sprite> targetMap, BomberSkin skin)
    {
        ApplySingleFrame(FindAnimatedRenderer(rendererPrefix + "Down"), rendererPrefix + "Down", downRightLeftUp[0], targetMap, skin);
        ApplySingleFrame(FindAnimatedRenderer(rendererPrefix + "Right"), rendererPrefix + "Right", downRightLeftUp[1], targetMap, skin);
        ApplySingleFrame(FindAnimatedRenderer(rendererPrefix + "Left"), rendererPrefix + "Left", downRightLeftUp[2], targetMap, skin);
        ApplySingleFrame(FindAnimatedRenderer(rendererPrefix + "Up"), rendererPrefix + "Up", downRightLeftUp[3], targetMap, skin);
    }

    void ApplySingleFrame(AnimatedSpriteRenderer renderer, string rendererName, int frame, Dictionary<int, Sprite> targetMap, BomberSkin skin)
    {
        ApplyFrameSequence(renderer, rendererName, frame, new[] { frame }, targetMap, skin);
    }

    void ApplyFrameSequenceDefinitions(
        FrameSequenceDefinition[] definitions,
        Dictionary<int, Sprite> targetMap,
        BomberSkin skin,
        bool loop,
        int idleFrameIndex = 0)
    {
        for (int i = 0; i < definitions.Length; i++)
        {
            FrameSequenceDefinition definition = definitions[i];
            int idleIndex = Mathf.Clamp(idleFrameIndex, 0, definition.Frames.Length - 1);
            ApplyFrameSequence(
                FindAnimatedRenderer(definition.RendererName),
                definition.RendererName,
                definition.Frames[idleIndex],
                definition.Frames,
                targetMap,
                skin,
                loop: loop
            );
        }
    }

    bool IsInsideMountedLouie(Component c)
    {
        return c != null && c.GetComponentInParent<MountVisualController>(true) != null;
    }

    void EnsureCache(BomberSkin skin)
    {
        if (skinFrameMaps.ContainsKey(skin))
            return;

        skinFrameMaps[skin] = BuildFrameMap(spritesResourcesPath, BomberSkinResourceCatalog.GetSheetName(character, skin));
    }

    public static Sprite[] GetBattleWalkFrames(BomberCharacter character, BomberSkin skin, bool right)
    {
        skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, skin);
        var map = BuildFrameMap(BomberSkinResourceCatalog.GetGeneratedResourcesPath(character),
            BomberSkinResourceCatalog.GetSheetName(character, skin));
        var definition = System.Array.Find(WalkDefinitions, walk => walk.RendererName == (right ? "Right" : "Left"));
        var frames = new List<Sprite>();
        foreach (int index in GetWalkFrames(definition.IdleFrame))
            if (map.TryGetValue(index, out Sprite sprite))
                frames.Add(sprite);
        return frames.ToArray();
    }

    public static Sprite[] GetBattleResultFrames(BomberCharacter character, BomberSkin skin, bool winner)
    {
        skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, skin);
        var map = BuildFrameMap(BomberSkinResourceCatalog.GetGeneratedResourcesPath(character),
            BomberSkinResourceCatalog.GetSheetName(character, skin));
        var sequence = winner ? GetEndStageFrames(character, skin) : GetTimeOverFrames(character);
        List<Sprite> frames = new(sequence.Length);
        foreach (int index in sequence)
            if (map.TryGetValue(index, out Sprite frame))
                frames.Add(frame);
        if (!winner && ShouldPingPongTimeOver(character))
            for (int i = frames.Count - 2; i > 0; i--)
                frames.Add(frames[i]);
        return frames.ToArray();
    }

    // Shared by every player, scene and round. Resources.LoadAll of a 138-sprite sheet cost
    // ~1 s on the PortMaster host the first time and ~0.1 s even when resident, once per player
    // at every stage start. Recent sheets stay cached; older ones are released for unloading.
    const int CachedSheetLimit = 8;
    static readonly Dictionary<string, Dictionary<int, Sprite>> sheetFrameMaps = new();
    static readonly List<string> sheetUseOrder = new();
    static readonly Dictionary<string, ResourceRequest> sheetPrefetches = new();

    static string GetSheetPath(BomberCharacter character, BomberSkin skin)
    {
        skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, skin);
        return $"{BomberSkinResourceCatalog.GetGeneratedResourcesPath(character)}/" +
               BomberSkinResourceCatalog.GetSheetName(character, skin);
    }

    /// <summary>
    /// Starts reading a sheet's texture on Unity's loading thread, so the later sprite lookup at
    /// spawn does not pay for it on the main thread. Presentation only; safe to call repeatedly.
    /// </summary>
    public static void PrefetchSheet(BomberCharacter character, BomberSkin skin)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
            !BomberSkinResourceCatalog.IsAvailableCharacter(character))
            return;

        string sheetPath = GetSheetPath(character, skin);
        if (sheetFrameMaps.ContainsKey(sheetPath) || sheetPrefetches.ContainsKey(sheetPath))
            return;

        if (sheetPrefetches.Count >= CachedSheetLimit)
        {
            string oldest = null;
            foreach (var pending in sheetPrefetches)
            {
                oldest = pending.Key;
                break;
            }
            sheetPrefetches.Remove(oldest);
        }
        sheetPrefetches[sheetPath] = Resources.LoadAsync<Texture2D>(sheetPath);
    }

    public static int PendingSheetPrefetches
    {
        get
        {
            int pending = 0;
            foreach (var request in sheetPrefetches.Values)
                if (request != null && !request.isDone) pending++;
            return pending;
        }
    }

    /// <summary>Prefetches the sheets of the players that the next scene will spawn.</summary>
    public static void PrefetchActivePlayers(bool battleMode)
    {
        for (int id = GameSession.MinPlayerId; id <= GameSession.MaxPlayerId; id++)
        {
            bool spawns = battleMode
                ? SaveSystem.GetBattleModePlayerControlMode(id) != BattleModePlayerControlMode.Off
                : GameSession.Instance != null && GameSession.Instance.IsPlayerActive(id);
            if (!spawns)
                continue;

            var state = PlayerPersistentStats.Get(id);
            PrefetchSheet(state.Character, state.Skin);
        }
    }

    // Builds the same full-rect sprites the importer made, from the sheet texture and the frame
    // rectangles in the skin catalog. Resources.LoadAll would read all 138 sprite objects that the
    // player stores behind 3 MB of inline texture data, which a compressed APK entry makes slow.
    static bool TryBuildFromLayout(string sheetPath, string sheetName, Dictionary<int, Sprite> map)
    {
        if (!BomberSkinResourceCatalog.TryGetSheetLayout(sheetPath, out var layout))
            return false;

        Texture2D texture = null;
        if (sheetPrefetches.TryGetValue(sheetPath, out var request))
        {
            texture = request.asset as Texture2D;
            sheetPrefetches.Remove(sheetPath);
        }
        if (texture == null)
            texture = Resources.Load<Texture2D>(sheetPath);
        if (texture == null)
            return false;

        foreach (var frame in layout.Frames)
        {
            Rect rect = frame.Rect;
            if (rect.xMin < 0 || rect.yMin < 0 || rect.xMax > texture.width || rect.yMax > texture.height)
            {
                map.Clear();
                return false;
            }
            Sprite sprite = Sprite.Create(texture, rect, frame.Pivot, layout.PixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = sheetName + "_" + frame.Index;
            map[frame.Index] = sprite;
        }
        return map.Count > 0;
    }

    static void TouchSheet(string sheetPath)
    {
        sheetUseOrder.Remove(sheetPath);
        sheetUseOrder.Add(sheetPath);
        while (sheetUseOrder.Count > CachedSheetLimit)
        {
            sheetFrameMaps.Remove(sheetUseOrder[0]);
            sheetUseOrder.RemoveAt(0);
        }
    }

    /// <summary>
    /// The frames of a skin sheet by frame index, shared with the players. Generated palette
    /// sheets import as one sprite, so their frames exist only through the catalog layout.
    /// </summary>
    public static IReadOnlyDictionary<int, Sprite> GetSheetFrames(string sheetPath)
    {
        int slash = sheetPath.LastIndexOf('/');
        return slash <= 0 ? new Dictionary<int, Sprite>()
            : BuildFrameMap(sheetPath.Substring(0, slash), sheetPath.Substring(slash + 1));
    }

    static Dictionary<int, Sprite> BuildFrameMap(string spritesResourcesPath, string sheetName)
    {
        string sheetPath = $"{spritesResourcesPath}/{sheetName}";
        if (sheetFrameMaps.TryGetValue(sheetPath, out var cached))
        {
            TouchSheet(sheetPath);
            return cached;
        }

        var map = new Dictionary<int, Sprite>(256);
        LoadProbe.Mark("before sheet");
        if (TryBuildFromLayout(sheetPath, sheetName, map))
        {
            LoadProbe.Mark("layout " + sheetName);
            sheetFrameMaps[sheetPath] = map;
            TouchSheet(sheetPath);
            return map;
        }
        var sprites = Resources.LoadAll<Sprite>(sheetPath);
        LoadProbe.Mark("LoadAll " + sheetName);
        sheetPrefetches.Remove(sheetPath);


        if (sprites == null || sprites.Length == 0)
            return map;

        for (int i = 0; i < sprites.Length; i++)
        {
            var s = sprites[i];
            if (s == null) continue;

            if (!TryExtractFrameIndex(s.name, out int frameIndex))
                continue;

            if (!map.ContainsKey(frameIndex))
                map.Add(frameIndex, s);
        }

        sheetFrameMaps[sheetPath] = map;
        TouchSheet(sheetPath);
        return map;
    }

    void IndexRenderers()
    {
        renderersByName.Clear();
        GetComponentsInChildren(true, renderers);
        foreach (AnimatedSpriteRenderer renderer in renderers)
        {
            if (renderer == null || IsInsideMountedLouie(renderer))
                continue;

            string name = renderer.gameObject.name;
            renderersByName.TryAdd(name, renderer);
            if (name.EndsWith("Rigth", System.StringComparison.Ordinal))
                renderersByName.TryAdd(name.Replace("Rigth", "Right"), renderer);
        }
    }

    AnimatedSpriteRenderer FindAnimatedRenderer(string rendererName)
    {
        renderersByName.TryGetValue(rendererName, out var renderer);
        return renderer;
    }

    public static int[] GetEndStageFrames(BomberCharacter character, BomberSkin skin = BomberSkin.Palette1)
    {
        if (character == BomberCharacter.Bomberman && skin == BomberSkin.Palette2)
            return BombermanPalette2EndStageFrames;

        string folderName = BomberSkinResourceCatalog.GetCharacterFolderName(character);
        if (folderName == "CossackBomber")
            return CossackBomberEndStageFrames;

        if (folderName == "MinerBomber")
            return MinerBomberEndStageFrames;

        // Both sheets keep the end of the victory in the same cells.
        if (folderName is "KamikazeBomber" or "BonsaberBomber")
            return KamikazeBomberEndStageFrames;

        if (folderName == "BigBomber")
            return BigBomberEndStageFrames;

        if (folderName == "Bookworm")
            return BookwormEndStageFrames;

        if (folderName == "GrampaBomber")
            return GrampaBomberEndStageFrames;

        if (folderName == "MechaBomber")
            return MechaBomberEndStageFrames;

        return character switch
        {
            BomberCharacter.LadyBomber => LadyBomberEndStageFrames,
            BomberCharacter.TinyBomber => TinyBomberEndStageFrames,
            _ => BombermanEndStageFrames
        };
    }

    static int[] GetAfkFrames(BomberCharacter character)
    {
        string folderName = BomberSkinResourceCatalog.GetCharacterFolderName(character);
        if (folderName == "CossackBomber")
            return ForwardReverseAfkFrames;

        if (folderName == "MinerBomber")
            return MinerBomberAfkFrames;

        if (folderName == "KamikazeBomber")
            return KamikazeBomberAfkFrames;

        if (folderName == "BigBomber")
            return BigBomberAfkFrames;

        if (folderName == "Bookworm")
            return BookwormAfkFrames;

        if (folderName == "GrampaBomber")
            return GrampaBomberAfkFrames;

        if (folderName == "BonsaberBomber")
            return BonsaberBomberAfkFrames;

        return character switch
        {
            BomberCharacter.LadyBomber => LadyBomberAfkFrames,
            BomberCharacter.TinyBomber => TinyBomberAfkFrames,
            _ => BombermanAfkFrames
        };
    }

    static float[] GetAfkDurations(BomberCharacter character)
    {
        return BomberSkinResourceCatalog.GetCharacterFolderName(character) == "BonsaberBomber"
            ? BonsaberBomberAfkDurations
            : null;
    }

    static float GetAfkSpeedMultiplier(BomberCharacter character)
    {
        return BomberSkinResourceCatalog.GetCharacterFolderName(character) == "KamikazeBomber"
            ? KamikazeBomberAfkSpeedMultiplier
            : 1f;
    }

    static int[] GetTimeOverFrames(BomberCharacter character)
    {
        string folderName = BomberSkinResourceCatalog.GetCharacterFolderName(character);
        if (folderName == "GrampaBomber")
            return GrampaBomberTimeOverFrames;

        if (folderName == "BonsaberBomber")
            return BonsaberBomberTimeOverFrames;

        return character switch
        {
            BomberCharacter.LadyBomber => LadyBomberTimeOverFrames,
            BomberCharacter.TinyBomber => TinyBomberTimeOverFrames,
            _ => BombermanTimeOverFrames
        };
    }

    static bool ShouldPingPongTimeOver(BomberCharacter character)
    {
        return character != BomberCharacter.TinyBomber &&
            BomberSkinResourceCatalog.GetCharacterFolderName(character) is not ("GrampaBomber" or "BonsaberBomber");
    }

    static int[] GetDeathFrames(BomberCharacter character)
    {
        if (BomberSkinResourceCatalog.GetCharacterFolderName(character) == "BigBomber")
            return BigBomberDeathFrames;

        return character == BomberCharacter.LadyBomber
            ? LadyBomberDeathFrames
            : BombermanDeathFrames;
    }

    static int[] GetCorneredFrames(BomberCharacter character)
    {
        return character == BomberCharacter.LadyBomber
            ? LadyBomberCorneredFrames
            : BombermanCorneredFrames;
    }

    static int[] BuildDeathFrames(int firstFrame)
    {
        const int distinctFrameCount = 16;
        const int alternatingCycles = 3;
        const int finalFrameHoldCount = 6;

        int penultimateFrame = firstFrame + distinctFrameCount - 2;
        int finalFrame = firstFrame + distinctFrameCount - 1;
        int leadingFrameCount = distinctFrameCount - 2;
        int[] frames = new int[
            leadingFrameCount + alternatingCycles * 2 + finalFrameHoldCount];

        int index = 0;
        for (int frame = firstFrame; frame < penultimateFrame; frame++)
            frames[index++] = frame;

        for (int cycle = 0; cycle < alternatingCycles; cycle++)
        {
            frames[index++] = penultimateFrame;
            frames[index++] = finalFrame;
        }

        for (int hold = 0; hold < finalFrameHoldCount; hold++)
            frames[index++] = finalFrame;

        return frames;
    }

    static int[] BuildSmoothedDeathFrames(int[] sourceFrames)
    {
        int jumpFrameCount = Mathf.Min(OriginalDeathJumpFrameCount, sourceFrames.Length);
        int smoothedJumpFrameCount = Mathf.Max(1, jumpFrameCount * 2 - 1);
        int[] frames = new int[smoothedJumpFrameCount + sourceFrames.Length - jumpFrameCount];
        int index = 0;

        for (int i = 0; i < jumpFrameCount - 1; i++)
        {
            frames[index++] = sourceFrames[i];
            frames[index++] = sourceFrames[i];
        }

        frames[index++] = sourceFrames[jumpFrameCount - 1];

        for (int i = jumpFrameCount; i < sourceFrames.Length; i++)
            frames[index++] = sourceFrames[i];

        return frames;
    }

    static Vector2[] BuildDeathFrameOffsets(int frameCount)
    {
        Vector2[] offsets = new Vector2[frameCount];
        int originalJumpFrameCount = DeathJumpTileHeights.Length;
        int index = 0;

        for (int i = 0; i < originalJumpFrameCount - 1 && index < frameCount; i++)
        {
            float currentHeight = DeathJumpTileHeights[i];
            float nextHeight = DeathJumpTileHeights[i + 1];
            offsets[index++] = Vector2.up * (currentHeight * DeathJumpTileWorldSize);

            if (index < frameCount)
            {
                float intermediateHeight = (currentHeight + nextHeight) * 0.5f;
                offsets[index++] = Vector2.up * (intermediateHeight * DeathJumpTileWorldSize);
            }
        }

        if (index < frameCount)
            offsets[index] = Vector2.up * (DeathJumpTileHeights[^1] * DeathJumpTileWorldSize);

        return offsets;
    }

    static float[] BuildDeathFrameDurations(int frameCount)
    {
        float originalFrameDuration = DeathSequenceDuration / OriginalDeathFrameCount;
        float jumpDuration = originalFrameDuration * OriginalDeathJumpFrameCount;
        int smoothedJumpFrameCount = OriginalDeathJumpFrameCount * 2 - 1;
        float smoothedJumpFrameDuration = jumpDuration / smoothedJumpFrameCount;
        float[] durations = new float[frameCount];

        for (int i = 0; i < frameCount; i++)
        {
            durations[i] = i < smoothedJumpFrameCount
                ? smoothedJumpFrameDuration
                : originalFrameDuration;
        }

        return durations;
    }

    static bool ShouldLoopEndStage(BomberCharacter character)
    {
        return character == BomberCharacter.LadyBomber;
    }

    static float GetEndStageSpeedMultiplier(BomberCharacter character)
    {
        return character == BomberCharacter.LadyBomber
            ? LadyBomberEndStageSpeedMultiplier
            : 1f;
    }

    void ApplyWalkDefinition(
        AnimatedSpriteRenderer renderer,
        WalkDefinition definition,
        Dictionary<int, Sprite> targetMap,
        BomberSkin skin)
    {
        if (renderer == null)
        {
            SLog($"ApplyWalkDefinition skipped | skin={skin} renderer={definition.RendererName} missing");
            return;
        }

        if (!targetMap.TryGetValue(definition.IdleFrame, out Sprite idleSprite))
        {
            SLog($"ApplyWalkDefinition skipped | skin={skin} renderer={definition.RendererName} idleFrame={definition.IdleFrame} missing");
            return;
        }

        Sprite[] animation = new Sprite[WalkFramePattern.Length];
        for (int i = 0; i < WalkFramePattern.Length; i++)
        {
            int frame = definition.IdleFrame + WalkFramePattern[i];
            if (!targetMap.TryGetValue(frame, out Sprite sprite))
            {
                SLog($"ApplyWalkDefinition skipped | skin={skin} renderer={definition.RendererName} frame={frame} missing");
                return;
            }

            animation[i] = sprite;
        }

        renderer.idleSprite = idleSprite;
        renderer.animationSprite = animation;
        renderer.loop = true;
        renderer.pingPong = false;
        renderer.RefreshFrame();

        if (renderer.TryGetComponent<SpriteRenderer>(out var spriteRenderer) && spriteRenderer != null)
            spriteRenderer.sprite = renderer.idleSprite;

        if (enableSurgicalLogs)
            SLog(
                $"ApplyWalkDefinition | skin={skin} renderer={definition.RendererName} " +
            $"idle={definition.IdleFrame} frames={string.Join(",", GetWalkFrames(definition.IdleFrame))}"
        );
    }

    void ApplyFrameSequence(
        AnimatedSpriteRenderer renderer,
        string rendererName,
        int idleFrame,
        int[] frames,
        Dictionary<int, Sprite> targetMap,
        BomberSkin skin,
        bool loop = true,
        float speedMultiplier = 1f,
        float sequenceDuration = 0f,
        Vector2[] frameOffsets = null,
        float[] frameDurations = null,
        int loopStartFrame = 0,
        bool pingPong = false)
    {
        if (renderer == null)
        {
            SLog($"ApplyFrameSequence skipped | skin={skin} renderer={rendererName} missing");
            return;
        }

        if (!targetMap.TryGetValue(idleFrame, out Sprite idleSprite))
        {
            SLog($"ApplyFrameSequence skipped | skin={skin} renderer={rendererName} idleFrame={idleFrame} missing");
            return;
        }

        Sprite[] animation = new Sprite[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            int frame = frames[i];
            if (!targetMap.TryGetValue(frame, out Sprite sprite))
            {
                SLog($"ApplyFrameSequence skipped | skin={skin} renderer={rendererName} frame={frame} missing");
                return;
            }

            animation[i] = sprite;
        }

        renderer.idleSprite = idleSprite;
        renderer.animationSprite = animation;
        renderer.loop = loop;
        renderer.loopStartFrame = Mathf.Clamp(loopStartFrame, 0, frames.Length - 1);
        renderer.pingPong = pingPong;

        if (sequenceDuration > 0f)
        {
            renderer.useSequenceDuration = true;
            renderer.sequenceDuration = sequenceDuration;
            renderer.animationTime = sequenceDuration / Mathf.Max(1, frames.Length);
        }
        else
        {
            ApplyAnimationSpeed(renderer, speedMultiplier);
        }

        if (frameOffsets != null)
            renderer.frameOffsets = frameOffsets;

        renderer.frameDurations = frameDurations;

        renderer.RefreshFrame();

        if (renderer.TryGetComponent<SpriteRenderer>(out var spriteRenderer) && spriteRenderer != null)
            spriteRenderer.sprite = renderer.idleSprite;

        if (enableSurgicalLogs)
            SLog($"ApplyFrameSequence | skin={skin} renderer={rendererName} idle={idleFrame} frames={string.Join(",", frames)}");
    }

    void ApplyAnimationSpeed(AnimatedSpriteRenderer renderer, float speedMultiplier)
    {
        if (renderer == null)
            return;

        if (!baseAnimationTimes.TryGetValue(renderer, out float baseTime) || baseTime <= 0f)
        {
            baseTime = Mathf.Max(0.0001f, renderer.animationTime);
            baseAnimationTimes[renderer] = baseTime;
        }

        renderer.animationTime = baseTime / Mathf.Max(0.0001f, speedMultiplier);
    }

    static int[] GetWalkFrames(int idleFrame)
    {
        int[] frames = new int[WalkFramePattern.Length];
        for (int i = 0; i < WalkFramePattern.Length; i++)
            frames[i] = idleFrame + WalkFramePattern[i];

        return frames;
    }

    static bool TryExtractFrameIndex(string spriteName, out int frameIndex)
    {
        frameIndex = -1;

        if (string.IsNullOrWhiteSpace(spriteName))
            return false;

        int idx = spriteName.LastIndexOf('_');
        if (idx < 0 || idx >= spriteName.Length - 1)
            return false;

        return int.TryParse(spriteName[(idx + 1)..], out frameIndex);
    }

    void SLog(string message)
    {
        if (!enableSurgicalLogs)
            return;

        Debug.Log($"{LogPrefix} {message}", this);
    }

    void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(spritesResourcesPath) ||
            spritesResourcesPath == "Sprites/Bombers/Bomberman")
        {
            spritesResourcesPath = BomberSkinResourceCatalog.GetGeneratedResourcesPath(character);
        }
    }
}
