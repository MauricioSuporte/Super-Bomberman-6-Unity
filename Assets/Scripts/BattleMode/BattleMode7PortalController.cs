using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Assets.Scripts.Netcode;

[DisallowMultipleComponent]
public sealed partial class BattleMode7PortalController : MonoBehaviour
{
    const string BattleMode7SceneName = "BattleMode_7";
    const string Stage34SceneName = "Stage_3-4";
    const string DefaultEnterSfxResourcesPath = "Sounds/start";
    const int BombPortalPunchDistanceTiles = 3;

    [Header("Battle Mode Portal Tiles")]
    [SerializeField] AnimatedTile bluePortal;
    [SerializeField] AnimatedTile redPortal;
    [SerializeField] AnimatedTile greenPortal;
    int[] arenaDestinations;

    [Header("Portal Cells")]
    [SerializeField]
    private Vector2Int[] portalCells =
    {
        new(-5, 2),
        new(3, 2),
        new(3, -4),
        new(-5, -4),
    };

    [Header("Teleport")]
    [SerializeField, Min(0.01f)] private float teleportSeconds = 0.5f;
    [SerializeField, Min(0f)] private float retriggerGraceSeconds = 0.05f;
    [SerializeField] private bool snapToDestinationCenter = true;

    [Header("Portal Sink / Rise")]
    [Tooltip("Uses the Battle Mode 12-style animation: the rider sinks and vanishes from bottom to top before appearing at the exit.")]
    [SerializeField] private bool usePortalSinkVisual;
    [Tooltip("Makes entry use the inverse vertical reveal direction of the portal exit.")]
    [SerializeField] private bool invertPortalEntryVisual;
    [Tooltip("Uses a fixed SpriteMask like the Stage 3-3 ship blockers. Intended for Stage_3-4 portals.")]
    [SerializeField] private bool useFixedPortalMaskVisual;
    [SerializeField, Min(0.01f)] private float portalEntrySeconds = 0.5f;
    [SerializeField, Min(0f)] private float portalTravelEntryOverlapSeconds;
    [SerializeField, Min(0.01f)] private float portalTravelSeconds = 0.5f;
    [SerializeField, Min(0.01f)] private float portalExitSeconds = 0.5f;
    [SerializeField, Range(0f, 1f)] private float portalExitStartProgress;
    [SerializeField, Min(0f)] private float portalExitInvulnerabilitySeconds;
    [SerializeField, Min(0f)] private float portalMaskHorizontalPadding = 0.25f;
    [Tooltip("Raises the fixed horizontal mask above the portal tile center. Used by Stage_3-4.")]
    [SerializeField] private float portalMaskVerticalOffsetTiles;
    [Header("Teleport Stars")]
    [SerializeField] private bool spawnTeleportStars = true;
    [SerializeField] private Sprite[] teleportStarSprites;
    [SerializeField, Min(0)] private int teleportStarCount = 32;
    [SerializeField, Min(0.01f)] private float teleportStarLifetime = 0.32f;
    [SerializeField] private Vector2 teleportStarDriftRange = new(0.16f, 0.42f);
    [SerializeField, Range(0f, 1f)] private float teleportStarPathJitter = 0.22f;
    [SerializeField, Min(0.01f)] private float teleportStarAnimationFrameTime = 0.1f;
    [SerializeField] private int teleportStarSortingOrder = 90;

    [Header("SFX")]
    [SerializeField] private AudioClip enterSfx;
    [SerializeField, Range(0f, 1f)] private float enterSfxVolume = 1f;

    [Header("Portal Sink / Rise SFX")]
    [SerializeField] private AudioClip portalEnterSfx;
    [SerializeField] private AudioClip portalExitSfx;
    [SerializeField, Range(0f, 1f)] private float portalSfxVolume = 1f;

    Tilemap groundTilemap;
    AudioSource audioSource;

    readonly HashSet<MovementController> activeTeleporters = new();
    readonly HashSet<Bomb> activeBombTeleporters = new();
    readonly Dictionary<MovementController, Vector3Int> waitingForPortalExit = new();
    readonly Dictionary<MovementController, TeleportState> activeStates = new();
    readonly Dictionary<Bomb, Vector3Int> bombsWaitingForPortalExit = new();
    static Sprite fixedPortalMaskSprite;
    readonly Dictionary<MovementController, List<PortalVisualSnapshot>> activePortalVisuals = new();

    readonly Dictionary<MovementController, PortalRoutine> portalRoutines = new();
    readonly Dictionary<Bomb, PortalRoutine> bombPortalRoutines = new();

    sealed class PortalRoutine : System.IDisposable
    {
        readonly Stack<IEnumerator> frames = new();
        readonly Assets.Scripts.Netcode.NetworkPlayerInput.AuthorityMotionScope authority;
        bool disposed;
        public PortalRoutine(IEnumerator routine, Assets.Scripts.Netcode.NetworkPlayerInput.AuthorityMotionScope authority)
        { frames.Push(routine); this.authority = authority; }
        public bool Step(out object wait)
        {
            wait = null;
            while (!disposed && frames.Count > 0)
            {
                var top = frames.Peek();
                if (!top.MoveNext()) { frames.Pop(); (top as System.IDisposable)?.Dispose(); continue; }
                if (top.Current is IEnumerator nested) { frames.Push(nested); continue; }
                wait = top.Current; return true;
            }
            return false;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { while (frames.Count > 0) (frames.Pop() as System.IDisposable)?.Dispose(); }
            finally { authority.Dispose(); }
        }
    }

    sealed class TeleportState
    {
        public Vector2 roomPresencePosition;
        public bool prevInputLocked, prevExternalMovement, prevVisualOverride;
        public bool prevPlayerExplosionInvulnerable;
        public bool prevMountExplosionInvulnerable;
        public bool prevBombEnabled;
        public bool hadBombController;
        public bool prevColliderEnabled;
        public BombController bombController;
        public Collider2D playerCollider;
        public MountMovementController mountMovement;
        public CharacterHealth[] healths;
        public bool[] previousHealthProtection;
        public PlayerMountCompanion mountCompanion;
        public MountEggQueue eggQueue;
        public Bomb heldBomb;
        public PowerGloveAbility powerGlove;
        public SpriteRenderer[] heldBombRenderers;
        public bool[] heldBombRendererStates;
        public SpriteRenderer[] portalVisualRenderers;
        public bool[] portalVisualRendererStates;
    }

    sealed class PortalVisualSnapshot
    {
        public readonly SpriteRenderer renderer;
        public readonly Vector3 localScale;
        public readonly Vector3 localPosition;
        public readonly SpriteMaskInteraction maskInteraction;
        public SpriteMask mask;

        public PortalVisualSnapshot(SpriteRenderer renderer)
        {
            this.renderer = renderer;
            localScale = renderer != null ? renderer.transform.localScale : Vector3.one;
            localPosition = renderer != null ? renderer.transform.localPosition : Vector3.zero;
            maskInteraction = renderer != null
                ? renderer.maskInteraction
                : SpriteMaskInteraction.None;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void BootstrapOnInitialScene()
    {
        EnsureForActiveScene();
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureForActiveScene();
    }

    static void EnsureForActiveScene()
    {
        if (!Application.isPlaying)
            return;

        Scene activeScene = SceneManager.GetActiveScene();
        // Battle Mode 7 is bootstrapped at runtime. Stage 3-4 is authored in
        // its scene so it can keep its own two portal coordinates.
        if (!string.Equals(activeScene.name, BattleMode7SceneName, System.StringComparison.Ordinal))
            return;

        if (FindAnyObjectByType<BattleMode7PortalController>() != null)
            return;

        var host = new GameObject(nameof(BattleMode7PortalController));
        host.AddComponent<BattleMode7PortalController>();
    }

    // The original 16px animation includes pink floor outside the metal rim.
    // Clip only the copies drawn over Power Zone and Gin Gin Deathmatch.
    static Sprite ClipPortalFrame(Sprite source)
    {
        var frame = Instantiate(source);
        // Horizontal bands from bottom to top, in sprite rectangle pixels.
        int[] left = { 6, 4, 3, 2, 1, 2, 3, 5 };
        int[] edges = { 0, 1, 2, 3, 4, 12, 14, 15, 16 };
        var vertices = new Vector2[left.Length * 4];
        var triangles = new ushort[left.Length * 6];
        for (int i = 0; i < left.Length; i++)
        {
            int v = i * 4;
            int right = 17 - left[i];
            vertices[v] = new Vector2(left[i], edges[i]);
            vertices[v + 1] = new Vector2(left[i], edges[i + 1]);
            vertices[v + 2] = new Vector2(right, edges[i + 1]);
            vertices[v + 3] = new Vector2(right, edges[i]);
            int t = i * 6;
            triangles[t] = triangles[t + 3] = (ushort)v;
            triangles[t + 1] = (ushort)(v + 1);
            triangles[t + 2] = triangles[t + 4] = (ushort)(v + 2);
            triangles[t + 5] = (ushort)(v + 3);
        }
        frame.OverrideGeometry(vertices, triangles);
        return frame;
    }

    readonly Dictionary<AnimatedTile, Sprite[]> clippedFrames = new();
    readonly List<(SpriteRenderer visual, AnimatedTile tile)> overlays = new();

    void AddPortalOverlay(Tilemap floor, Vector3Int cell, AnimatedTile tile)
    {
        if (!tile) return;
        if (!clippedFrames.TryGetValue(tile, out var frames))
        {
            frames = System.Array.ConvertAll(tile.m_AnimatedSprites, ClipPortalFrame);
            clippedFrames.Add(tile, frames);
        }
        var visual = new GameObject("Portal Rim").AddComponent<SpriteRenderer>();
        visual.transform.SetParent(transform, false);
        visual.transform.position = floor.GetCellCenterWorld(cell);
        visual.gameObject.layer = floor.gameObject.layer;
        var ground = floor.GetComponent<TilemapRenderer>();
        visual.sortingLayerID = ground.sortingLayerID;
        visual.sortingOrder = ground.sortingOrder + 1;
        visual.sprite = frames[0];
        overlays.Add((visual, tile));
    }

    void OnDestroy()
    {
        foreach (var frames in clippedFrames.Values)
            foreach (var frame in frames) Destroy(frame);
    }

    internal void ConfigureArena(int variant, Tilemap floor)
    {
        var cells = new List<Vector2Int>(12);
        var exits = new List<int>(12);
        foreach (char color in "BRG")
        {
            var tile = color == 'B' ? bluePortal : color == 'R' ? redPortal : greenPortal;
            int start = cells.Count;
            for (int y = 0; y < 11; y++)
            for (int x = 0; x < 13; x++)
            {
                if (BattleArenaLayout.PortalColor(variant, x, y, BattleArenaLayout.Stage(gameObject.scene.name)) != color) continue;
                var cell = new Vector2Int(x - 7, 4 - y);
                cells.Add(cell);
                if (!floor) continue;
                if (BattleArenaLayout.Stage(gameObject.scene.name) is 10 or 11)
                    AddPortalOverlay(floor, ToCell(cell), tile);
                else
                    floor.SetTile(ToCell(cell), tile);
            }

            // In reading order the lower left precedes the lower right. Swap them
            // to keep the original clockwise traversal within each color.
            int count = cells.Count - start;
            if (variant == BattleArenaLayout.Custom && count > 2)
            {
                // Players place these anywhere. Travel clockwise around their center.
                Vector2 middle = Vector2.zero;
                for (int i = 0; i < count; i++) middle += cells[start + i];
                middle /= count;
                cells.Sort(start, count, Comparer<Vector2Int>.Create((a, b) =>
                {
                    int turn = Mathf.Atan2(b.y - middle.y, b.x - middle.x).CompareTo(Mathf.Atan2(a.y - middle.y, a.x - middle.x));
                    return turn != 0 ? turn : a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);
                }));
            }
            else if (count == 4)
                (cells[start + 2], cells[start + 3]) = (cells[start + 3], cells[start + 2]);
            for (int i = 0; i < count; i++)
                exits.Add(start + (i + 1) % count);
        }
        portalCells = cells.ToArray();
        arenaDestinations = exits.ToArray();
    }

    void Awake()
    {
        if (!IsSupportedSceneActive())
        {
            Destroy(gameObject);
            return;
        }

        ResolveReferences();
        EnsureAudioSource();
        LoadDefaultSfxIfNeeded();
    }

    void OnEnable() => ComSceneObjects<BattleMode7PortalController>.Invalidate();

    void OnDisable()
    {
        ComSceneObjects<BattleMode7PortalController>.Invalidate();
        CancelForRoomTransition();
    }

    public void CancelForRoomTransition()
    {
        var running = new List<PortalRoutine>(portalRoutines.Values);
        running.AddRange(bombPortalRoutines.Values);
        StopAllCoroutines();
        foreach (var routine in running) routine.Dispose();
        portalRoutines.Clear(); bombPortalRoutines.Clear();
        ClearNetworkPortalStars();
        foreach (var snapshots in activePortalVisuals.Values)
        {
            RestorePortalSinkVisual(snapshots);
            DestroyFixedPortalMasks(snapshots);
        }
        activePortalVisuals.Clear();
        foreach (var pair in activeStates)
            RestoreTeleportState(pair.Key, pair.Value);

        activeStates.Clear();
        activeTeleporters.Clear();
        activeBombTeleporters.Clear();
        waitingForPortalExit.Clear();
        bombsWaitingForPortalExit.Clear();
    }

    void Update()
    {
        using var performanceSample = BattleModePerformanceMarkers.ArenaUpdate.Auto();

        foreach (var (visual, tile) in overlays)
        {
            var frames = clippedFrames[tile];
            visual.sprite = frames[Mathf.FloorToInt(Time.time * tile.m_MinSpeed) % frames.Length];
        }

        if (NetSync.Mode == NetSync.NetMode.Client || !IsSupportedSceneActive())
            return;

        ResolveReferences();

        if (portalCells == null || portalCells.Length < 2)
            return;

        var players = StageAssets.World3RoomProgressionController.GetPlayers();
        for (int i = 0; i < players.Length; i++)
            TryHandlePlayer(players[i]);

        TryHandleBombs();
    }

    void TryHandleBombs()
    {
        if (NetSync.Mode == NetSync.NetMode.Client) return;
        foreach (Bomb bomb in Bomb.ActiveBombs)
        {
            if (bomb == null ||
                bomb.HasExploded ||
                bomb.IsBeingHeldByPowerGlove ||
                bomb.IsBeingPunched ||
                activeBombTeleporters.Contains(bomb))
                continue;

            Vector3Int currentCell = WorldToCell(bomb.GetLogicalPosition());

            if (bombsWaitingForPortalExit.TryGetValue(bomb, out Vector3Int blockedCell))
            {
                if (currentCell == blockedCell)
                    continue;

                bombsWaitingForPortalExit.Remove(bomb);
            }

            int sourceIndex = GetPortalIndex(currentCell);
            if (sourceIndex < 0)
                continue;

            StartCoroutine(TeleportAndPunchBombRoutine(bomb, sourceIndex));
        }
    }

    IEnumerator TeleportAndPunchBombRoutine(Bomb bomb, int sourceIndex)
    {
        if (!NetSync.ShouldSimulateLocally || !isActiveAndEnabled || bomb == null || bombPortalRoutines.ContainsKey(bomb)) yield break;
        var routine = new PortalRoutine(TeleportAndPunchBombCore(bomb, sourceIndex), default);
        bombPortalRoutines.Add(bomb, routine);
        try { while (routine.Step(out var wait)) yield return wait; }
        finally { routine.Dispose(); bombPortalRoutines.Remove(bomb); activeBombTeleporters.Remove(bomb); }
    }

    IEnumerator TeleportAndPunchBombCore(Bomb bomb, int sourceIndex)
    {
        if (NetSync.Mode == NetSync.NetMode.Client) yield break;
        if (bomb == null || portalCells == null || portalCells.Length < 2)
            yield break;

        activeBombTeleporters.Add(bomb);

        int destinationIndex = GetClockwiseDestinationIndex(sourceIndex);
        int nextPortalIndex = GetClockwiseDestinationIndex(destinationIndex);

        Vector3Int sourceCell = ToCell(portalCells[sourceIndex]);
        Vector3Int destinationCell = ToCell(portalCells[destinationIndex]);
        Vector2 source = GetCellCenter(sourceCell);
        Vector2 destination = GetCellCenter(destinationCell);
        Vector2 nextPortal = GetCellCenter(ToCell(portalCells[nextPortalIndex]));
        Vector2 launchDirection = GetCardinalDirection(nextPortal - destination);

        if (launchDirection == Vector2.zero)
        {
            activeBombTeleporters.Remove(bomb);
            yield break;
        }

        bomb.ForceStopExternalMovementAndSnap(source);

        SpriteRenderer[] renderers = bomb.GetComponentsInChildren<SpriteRenderer>(true);
        bool[] rendererStates = CaptureRendererStates(renderers);
        Collider2D bombCollider = bomb.GetComponent<Collider2D>();
        bool colliderWasEnabled = bombCollider != null && bombCollider.enabled;
        BombAtGroundTileNotifier notifier = bomb.GetComponent<BombAtGroundTileNotifier>();
        bool notifierWasEnabled = notifier != null && notifier.enabled;

        bool restored = false;
        try
        {
            SetRenderersEnabled(renderers, false);
            if (bombCollider != null)
                bombCollider.enabled = false;
            if (notifier != null)
                notifier.enabled = false;

            PlayEnterSfx();
            int spawnedStars = 0;
            if (spawnTeleportStars)
            {
                SpawnTeleportStar(source);
                spawnedStars = 1;
            }

            float elapsed = 0f;
            float duration = Mathf.Max(0.01f, teleportSeconds);
            while (elapsed < duration)
            {
                if (bomb == null || bomb.HasExploded)
                {
                    activeBombTeleporters.Remove(bomb);
                    yield break;
                }

                if (GamePauseController.IsPaused)
                {
                    yield return null;
                    continue;
                }

                float t = Mathf.Clamp01(elapsed / duration);
                spawnedStars = SpawnTeleportStarsAlongPath(source, destination, t, spawnedStars);
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (bomb == null || bomb.HasExploded)
            {
                activeBombTeleporters.Remove(bomb);
                yield break;
            }

            bomb.ForceStopExternalMovementAndSnap(destination);
            RestoreRendererStates(renderers, rendererStates);
            if (bombCollider != null)
                bombCollider.enabled = colliderWasEnabled;
            if (notifier != null)
                notifier.enabled = notifierWasEnabled;
            restored = true;

            SpawnTeleportStarsAlongPath(source, destination, 1f, spawnedStars);

            BombController owner = bomb.Owner;
            MovementController ownerMovement = owner != null
                ? owner.GetComponent<MovementController>()
                : null;
            LayerMask obstacles = ownerMovement != null
                ? ownerMovement.obstacleMask | LayerMask.GetMask("Enemy", "Bomb", "Player")
                : LayerMask.GetMask("Stage", "Enemy", "Bomb", "Player");
            Tilemap destructibleTilemap = owner != null ? owner.destructibleTiles : null;
            float tileSize = ownerMovement != null ? Mathf.Max(0.0001f, ownerMovement.tileSize) : 1f;

            int distance = BombPortalPunchDistanceTiles;
            if (gameObject.scene.name == Stage34SceneName)
                distance = bomb.ResolvePortalLandingDistance(destination, launchDirection, tileSize, distance);

            bool launched = bomb.StartPunch(
                launchDirection,
                tileSize,
                distance,
                obstacles,
                destructibleTilemap,
                logicalOriginOverride: destination);

            if (!launched)
            {
                activeBombTeleporters.Remove(bomb);
                yield break;
            }

            bombsWaitingForPortalExit[bomb] = destinationCell;
            activeBombTeleporters.Remove(bomb);
        }
        finally
        {
            if (!restored && bomb != null && !bomb.HasExploded)
            {
                RestoreRendererStates(renderers, rendererStates);
                if (bombCollider != null) bombCollider.enabled = colliderWasEnabled;
                if (notifier != null) notifier.enabled = notifierWasEnabled;
            }
            activeBombTeleporters.Remove(bomb);
        }
    }

    static Vector2 GetCardinalDirection(Vector2 direction)
    {
        if (direction == Vector2.zero)
            return Vector2.zero;

        return Mathf.Abs(direction.x) >= Mathf.Abs(direction.y)
            ? new Vector2(Mathf.Sign(direction.x), 0f)
            : new Vector2(0f, Mathf.Sign(direction.y));
    }

    public float TeleportDurationSeconds
        => Mathf.Max(0.01f, teleportSeconds);

    public bool TryGetBombPortalTrajectory(
        Vector2Int sourcePortal,
        out Vector2Int destinationPortal,
        out Vector2Int launchDirection,
        out Vector2Int punchLandingTile)
    {
        destinationPortal = sourcePortal;
        launchDirection = Vector2Int.zero;
        punchLandingTile = sourcePortal;

        int sourceIndex = GetPortalIndex(ToCell(sourcePortal));
        if (sourceIndex < 0 || portalCells == null || portalCells.Length < 2)
            return false;

        int destinationIndex = GetClockwiseDestinationIndex(sourceIndex);
        int nextPortalIndex = GetClockwiseDestinationIndex(destinationIndex);
        destinationPortal = portalCells[destinationIndex];
        Vector2Int nextPortal = portalCells[nextPortalIndex];
        Vector2 direction = GetCardinalDirection(nextPortal - destinationPortal);
        launchDirection = new Vector2Int(
            Mathf.RoundToInt(direction.x),
            Mathf.RoundToInt(direction.y));
        if (launchDirection == Vector2Int.zero)
            return false;

        punchLandingTile =
            destinationPortal + launchDirection * BombPortalPunchDistanceTiles;
        return true;
    }

    public void CopyPortalCells(List<Vector2Int> destination)
    {
        if (destination == null)
            return;

        destination.Clear();
        if (portalCells == null)
            return;

        for (int i = 0; i < portalCells.Length; i++)
            destination.Add(portalCells[i]);
    }

    public static bool BlocksBombPlanting(Vector2 position)
    {
        foreach (var portal in ComSceneObjects<BattleMode7PortalController>.Get())
            if (portal != null && portal.isActiveAndEnabled && portal.portalCells != null &&
                portal.portalCells.Length >= 2 && portal.GetPortalIndex(portal.WorldToCell(position)) >= 0)
                return true;
        return false;
    }

    public bool IsPortalCell(Vector2Int cell)
        => GetPortalIndex(ToCell(cell)) >= 0;

    public bool IsMovementAtPortal(
        MovementController mover,
        Vector2Int portalCell)
    {
        return mover != null &&
               mover.Rigidbody != null &&
               WorldToCell(mover.Rigidbody.position) ==
               ToCell(portalCell);
    }

    public bool TryGetPortalWorldCenter(
        Vector2Int portalCell,
        out Vector2 worldCenter)
    {
        if (!IsPortalCell(portalCell))
        {
            worldCenter = Vector2.zero;
            return false;
        }

        ResolveReferences();
        worldCenter = GetCellCenter(ToCell(portalCell));
        return true;
    }

    public bool TryGetClockwiseDestination(
        Vector2Int source,
        out Vector2Int destination)
    {
        int sourceIndex = GetPortalIndex(ToCell(source));
        if (sourceIndex < 0 || portalCells == null || portalCells.Length < 2)
        {
            destination = source;
            return false;
        }

        destination =
            portalCells[GetClockwiseDestinationIndex(sourceIndex)];
        return true;
    }

    void TryHandlePlayer(MovementController mover)
    {
        if (NetSync.Mode == NetSync.NetMode.Client) return;
        if (mover == null || mover.Rigidbody == null || !mover.CompareTag("Player"))
            return;

        if (mover.isDead || mover.IsEndingStage || !mover.gameObject.activeInHierarchy)
            return;

        if (IsPinkLouieJumping(mover))
            return;

        Vector3Int currentCell = WorldToCell(mover.Rigidbody.position);

        if (waitingForPortalExit.TryGetValue(mover, out Vector3Int blockedCell))
        {
            if (currentCell == blockedCell)
                return;

            waitingForPortalExit.Remove(mover);
        }

        if (activeTeleporters.Contains(mover))
            return;

        int portalIndex = GetPortalIndex(currentCell);
        if (portalIndex < 0)
            return;

        int destinationIndex = GetClockwiseDestinationIndex(portalIndex);
        StartCoroutine(TeleportRoutine(mover, portalIndex, destinationIndex));
    }

    static bool IsPinkLouieJumping(MovementController mover)
    {
        return mover != null &&
               mover.TryGetComponent(out PinkLouieJumpAbility pinkJump) &&
               pinkJump != null &&
               pinkJump.JumpActive;
    }

    public static Vector2 GetRoomPresencePosition(MovementController mover)
    {
        foreach (var controller in ComSceneObjects<BattleMode7PortalController>.Get())
            if (controller.activeStates.TryGetValue(mover, out TeleportState state))
                return state.roomPresencePosition;

        return mover.transform.position;
    }

    IEnumerator TeleportRoutine(MovementController mover, int sourceIndex, int destinationIndex)
    {
        if (!NetSync.ShouldSimulateLocally || !isActiveAndEnabled || mover == null || portalRoutines.ContainsKey(mover)) yield break;
        var routine = new PortalRoutine(TeleportCore(mover, sourceIndex, destinationIndex), NetworkPlayerInput.PresentAuthorityMotion(mover));
        portalRoutines.Add(mover, routine);
        try { while (routine.Step(out var wait)) yield return wait; }
        finally
        {
            routine.Dispose(); portalRoutines.Remove(mover);
            if (activeStates.Remove(mover, out var abandoned)) RestoreTeleportState(mover, abandoned);
        }
    }

    IEnumerator TeleportCore(MovementController mover, int sourceIndex, int destinationIndex)
    {
        if (NetSync.Mode == NetSync.NetMode.Client) yield break;
        if (mover == null || mover.Rigidbody == null)
            yield break;

        activeTeleporters.Add(mover);

        Vector3Int sourceCell = ToCell(portalCells[sourceIndex]);
        Vector3Int destinationCell = ToCell(portalCells[destinationIndex]);
        Vector2 source = GetCellCenter(sourceCell);
        Vector2 destination = GetCellCenter(destinationCell);

        if (mover.TryGetComponent(
                out BattleModeComStage7PortalEscapeAbility comPortalAbility))
        {
            comPortalAbility.LogTeleportStarted(
                portalCells[sourceIndex],
                portalCells[destinationIndex]);
        }

        CancelActiveMountMovementAbilities(mover);

        TeleportState state = CaptureAndApplyTeleportState(mover);
        state.roomPresencePosition = source;
        activeStates[mover] = state;
        bool teleportedToDestination = false;

        if (usePortalSinkVisual)
            PlayPortalSfx(portalEnterSfx);
        else
            PlayEnterSfx();

        try
        {
            if (usePortalSinkVisual)
            {
                float travelSeconds = Mathf.Max(0.01f, portalTravelSeconds);
                float travelElapsed = 0f;
                int sinkSpawnedStars = 0;
                float travelStart = Mathf.Max(0f, portalEntrySeconds - portalTravelEntryOverlapSeconds);
                yield return AnimatePortalSinkRise(
                    mover,
                    source,
                    appearing: false,
                    portalEntrySeconds,
                    entryElapsed =>
                    {
                        if (portalTravelEntryOverlapSeconds <= 0f || entryElapsed < travelStart)
                            return;

                        travelElapsed = Mathf.Min(travelSeconds, entryElapsed - travelStart);
                        sinkSpawnedStars = SpawnTeleportStarsAlongPath(
                            source, destination, travelElapsed / travelSeconds, sinkSpawnedStars);
                    });
                if (mover == null || mover.Rigidbody == null || mover.isDead || mover.IsEndingStage)
                    yield break;

                // Keep the mounted Louie active through the sink animation so
                // its renderers are clipped by the same portal mask as the
                // player. It is hidden only for the between-portals travel.
                state.mountCompanion?.SetMountedLouieVisible(false);
                SetRenderersEnabled(state.portalVisualRenderers, false);

                // Match the Battle Mode 12 portal phase: while the rider is
                // below the portal, stars travel from the entry to the exit.
                if (spawnTeleportStars && teleportStarCount > 0 && sinkSpawnedStars == 0)
                {
                    SpawnTeleportStar(source);
                    sinkSpawnedStars = 1;
                }

                while (travelElapsed < travelSeconds)
                {
                    if (mover == null || mover.Rigidbody == null || mover.isDead || mover.IsEndingStage)
                        yield break;

                    if (GamePauseController.IsPaused)
                    {
                        yield return null;
                        continue;
                    }

                    travelElapsed += Time.deltaTime;
                    sinkSpawnedStars = SpawnTeleportStarsAlongPath(
                        source,
                        destination,
                        Mathf.Clamp01(travelElapsed / travelSeconds),
                        sinkSpawnedStars);
                    yield return null;
                }

                SpawnTeleportStarsAlongPath(source, destination, 1f, sinkSpawnedStars);
                mover.Rigidbody.position = destination;
                mover.Rigidbody.linearVelocity = Vector2.zero;
                NetworkPlayerInput.SyncAuthorityMotionTransform(mover);
                state.mountCompanion?.SetMountedLouieVisible(true);
                RestoreRendererStates(
                    state.portalVisualRenderers,
                    state.portalVisualRendererStates);
                PlayPortalSfx(portalExitSfx);
                yield return AnimatePortalSinkRise(
                    mover,
                    destination,
                    appearing: true,
                    portalExitSeconds,
                    startProgress: portalExitStartProgress);
                teleportedToDestination =
                    mover != null && mover.Rigidbody != null && !mover.isDead && !mover.IsEndingStage;
                yield break;
            }

            float duration = Mathf.Max(0.01f, teleportSeconds);
            float elapsed = 0f;
            int spawnedStars = 0;
            if (spawnTeleportStars && teleportStarCount > 0)
            {
                SpawnTeleportStar(source);
                spawnedStars = 1;
            }

            while (elapsed < duration)
            {
                if (mover == null || mover.Rigidbody == null)
                    yield break;

                if (mover.isDead || mover.IsEndingStage)
                    yield break;

                if (GamePauseController.IsPaused)
                {
                    yield return null;
                    continue;
                }

                float t = Mathf.Clamp01(elapsed / duration);
                Vector2 position = Vector2.Lerp(source, destination, SmoothTeleportT(t));

                mover.Rigidbody.position = position;
                mover.Rigidbody.linearVelocity = Vector2.zero;
                NetworkPlayerInput.SyncAuthorityMotionTransform(mover);

                spawnedStars = SpawnTeleportStarsAlongPath(source, destination, t, spawnedStars);

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (mover != null && !mover.isDead && !mover.IsEndingStage)
            {
                Vector2 finalPosition = snapToDestinationCenter ? destination : mover.Rigidbody.position;
                mover.SnapToWorldPoint(finalPosition, roundToGrid: false);

                if (state.eggQueue != null)
                    state.eggQueue.SnapQueueToOwnerNow(resetHistoryToOwnerNow: true);

                teleportedToDestination = true;
            }

            SpawnTeleportStarsAlongPath(source, destination, 1f, spawnedStars);
        }
        finally
        {
            RestoreTeleportState(mover, state);
            activeStates.Remove(mover);
            if (teleportedToDestination && mover != null && !mover.isDead && !mover.IsEndingStage)
                StartPortalExitInvulnerability(state.healths);

            if (comPortalAbility != null)
            {
                comPortalAbility.LogTeleportCompleted(
                    portalCells[sourceIndex],
                    portalCells[destinationIndex]);
            }

            if (isActiveAndEnabled) StartCoroutine(ReleaseTeleporterAfterGrace(mover, destinationCell));
            else activeTeleporters.Remove(mover);
        }
    }

    TeleportState CaptureAndApplyTeleportState(MovementController mover)
    {
        var state = new TeleportState
        {
            prevInputLocked = mover.InputLocked,
            prevExternalMovement = mover.ExternalMovementOverride, prevVisualOverride = mover.VisualOverrideActive,
            prevPlayerExplosionInvulnerable = mover.explosionInvulnerable,
            playerCollider = mover.GetComponent<Collider2D>(),
            mountMovement = mover.GetComponentInChildren<MountMovementController>(true),
            healths = mover.GetComponentsInChildren<CharacterHealth>(true),
            mountCompanion = mover.GetComponent<PlayerMountCompanion>(),
            eggQueue = mover.GetComponentInChildren<MountEggQueue>(true),
        };

        state.previousHealthProtection = new bool[state.healths.Length];
        for (int i = 0; i < state.healths.Length; i++)
            state.previousHealthProtection[i] = state.healths[i] != null && state.healths[i].HasExternalInvulnerability;
        state.powerGlove = mover.GetComponent<PowerGloveAbility>();
        // PowerGloveAbility retains its last thrown bomb reference while it
        // watches the landing. Only a bomb actively carried by the player may
        // be hidden/restored as part of the player portal visual.
        state.heldBomb = state.powerGlove != null && state.powerGlove.IsHoldingBomb
            ? state.powerGlove.HeldBombForExternalTransition
            : null;
        if (state.heldBomb != null)
        {
            state.heldBombRenderers = state.heldBomb.GetComponentsInChildren<SpriteRenderer>(true);
            state.heldBombRendererStates = CaptureRendererStates(state.heldBombRenderers);
        }

        if (usePortalSinkVisual)
        {
            state.portalVisualRenderers = mover.GetComponentsInChildren<SpriteRenderer>(true);
            state.portalVisualRendererStates =
                CaptureRendererStates(state.portalVisualRenderers);
        }

        state.prevColliderEnabled = state.playerCollider != null && state.playerCollider.enabled;
        state.prevMountExplosionInvulnerable = state.mountMovement != null && state.mountMovement.explosionInvulnerable;
        state.hadBombController = mover.TryGetComponent(out state.bombController) && state.bombController != null;
        state.prevBombEnabled = state.hadBombController && state.bombController.enabled;

        mover.SetInputLocked(true, forceIdle: false);
        mover.SetExternalMovementOverride(true);
        mover.SetVisualOverrideActive(true);
        if (usePortalSinkVisual)
        {
            // Visual override deliberately hides all player sprites. Restore
            // only the renderer that was visible on entry so the sink effect
            // has an actual sprite to scale before star travel hides it.
            RestorePortalVisualRenderersForSink(state);
        }
        // Keep the currently selected directional sprite visible for the
        // sink/rise effect. Calling SetAllSpritesVisible(true) would enable
        // every directional renderer at once.
        if (!usePortalSinkVisual)
        {
            mover.SetAllSpritesVisible(false);
            state.mountCompanion?.SetMountedLouieVisible(false);
        }
        state.powerGlove?.SetTeleportVisualSuppressed(true);
        SetRenderersEnabled(state.heldBombRenderers, false);
        mover.SetExplosionInvulnerable(true);

        if (state.bombController != null)
            state.bombController.enabled = false;

        if (state.playerCollider != null)
            state.playerCollider.enabled = false;

        if (state.mountMovement != null)
            state.mountMovement.SetExplosionInvulnerable(true);

        if (state.eggQueue != null)
            state.eggQueue.ForceVisible(false);

        SetHealthInvulnerability(state.healths, true);

        return state;
    }

    static void RestorePortalVisualRenderersForSink(TeleportState state)
    {
        if (state?.portalVisualRenderers == null ||
            state.portalVisualRendererStates == null)
        {
            return;
        }

        int count = Mathf.Min(
            state.portalVisualRenderers.Length,
            state.portalVisualRendererStates.Length);
        for (int i = 0; i < count; i++)
        {
            SpriteRenderer renderer = state.portalVisualRenderers[i];
            if (renderer == null || !state.portalVisualRendererStates[i])
                continue;

            renderer.enabled = true;
            if (renderer.TryGetComponent(out AnimatedSpriteRenderer animated))
                animated.enabled = true;
        }
    }

    void CancelActiveMountMovementAbilities(MovementController mover)
    {
        if (mover == null)
            return;

        var greenDash = mover.GetComponent<GreenLouieDashAbility>();
        if (greenDash != null && greenDash.DashActive)
            greenDash.CancelDashForExternalInterruption();

        var pinkJump = mover.GetComponent<PinkLouieJumpAbility>();
        if (pinkJump != null && pinkJump.JumpActive)
            pinkJump.CancelJumpForExternalInterruption();

        var blackDash = mover.GetComponent<BlackLouieDashPushAbility>();
        if (blackDash != null && blackDash.DashActive)
            blackDash.CancelDashForExternalInterruption();
    }

    void RestoreTeleportState(MovementController mover, TeleportState state)
    {
        if (state == null)
            return;

        if (mover != null)
        {
            mover.SetExternalMovementOverride(!mover.isDead && !mover.IsEndingStage && state.prevExternalMovement);
            mover.SetVisualOverrideActive(!mover.isDead && !mover.IsEndingStage && state.prevVisualOverride);

            if (mover.Rigidbody != null)
            {
                Vector2 held = mover.transform.position;
                mover.Rigidbody.position = held;
                mover.Rigidbody.MovePosition(held);
                mover.Rigidbody.linearVelocity = Vector2.zero;
            }
            NetworkPlayerInput.SyncAuthorityMotionTransform(mover);

            if (!mover.IsEndingStage && !mover.isDead)
            {
                mover.SetInputLocked(state.prevInputLocked, forceIdle: false);
                mover.EnableExclusiveFromState();
                mover.SetExplosionInvulnerable(state.prevPlayerExplosionInvulnerable);
                RestoreRendererStates(state.heldBombRenderers, state.heldBombRendererStates);
                RestoreRendererStates(
                    state.portalVisualRenderers,
                    state.portalVisualRendererStates);
            }
        }

        bool restoreGameplayState = mover != null && !mover.IsEndingStage && !mover.isDead;
        state.powerGlove?.SetTeleportVisualSuppressed(false);

        if (restoreGameplayState && state.mountMovement != null)
            state.mountMovement.SetExplosionInvulnerable(state.prevMountExplosionInvulnerable);

        if (restoreGameplayState && state.prevBombEnabled && state.bombController != null)
            state.bombController.ResumeAfterPortal();

        if (restoreGameplayState && state.playerCollider != null)
            state.playerCollider.enabled = state.prevColliderEnabled;

        if (state.mountCompanion != null)
            state.mountCompanion.SetMountedLouieVisible(true);

        if (state.eggQueue != null)
        {
            state.eggQueue.ForceVisible(true);
            state.eggQueue.SnapQueueToOwnerNow(resetHistoryToOwnerNow: true);
        }

        for (int i = 0; state.healths != null && i < state.healths.Length; i++)
            if (state.healths[i] != null)
                state.healths[i].SetExternalInvulnerability(state.previousHealthProtection != null && i < state.previousHealthProtection.Length && state.previousHealthProtection[i]);
    }

    IEnumerator AnimatePortalSinkRise(
        MovementController mover,
        Vector2 portalWorld,
        bool appearing,
        float phaseSeconds,
        System.Action<float> onProgress = null,
        float startProgress = 0f)
    {
        if (mover == null || mover.Rigidbody == null)
            yield break;

        SpriteRenderer[] renderers = mover.GetComponentsInChildren<SpriteRenderer>(true);
        var snapshots = new List<PortalVisualSnapshot>(renderers.Length + 4);
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer renderer = renderers[i];
            if (renderer != null && renderer.enabled && renderer.sprite != null)
                snapshots.Add(new PortalVisualSnapshot(renderer));
        }

        activePortalVisuals[mover] = snapshots;
        float duration = Mathf.Max(0.01f, phaseSeconds);
        startProgress = Mathf.Clamp01(startProgress);
        try
        {
            float maskTravelDistance = useFixedPortalMaskVisual
                ? CreateFixedPortalMasks(snapshots, portalWorld, mover.tileSize)
                : 0f;
            float elapsed = 0f;
            if (useFixedPortalMaskVisual && appearing)
            {
                mover.Rigidbody.position = portalWorld + Vector2.down *
                    (maskTravelDistance * (1f - startProgress));
                mover.Rigidbody.linearVelocity = Vector2.zero;
                NetworkPlayerInput.SyncAuthorityMotionTransform(mover);
            }

            while (elapsed < duration)
            {
                if (mover == null || mover.Rigidbody == null || mover.isDead || mover.IsEndingStage)
                    yield break;

                if (GamePauseController.IsPaused)
                {
                    yield return null;
                    continue;
                }

                elapsed = Mathf.Min(duration, elapsed + Time.deltaTime);
                onProgress?.Invoke(elapsed);
                float t = Mathf.Lerp(startProgress, 1f, Mathf.Clamp01(elapsed / duration));
                float visibleProgress = appearing ? t : 1f - t;
                if (useFixedPortalMaskVisual)
                {
                    float travelProgress = appearing ? 1f - visibleProgress : 1f - visibleProgress;
                    mover.Rigidbody.position = portalWorld + Vector2.down *
                        (maskTravelDistance * travelProgress);
                }
                else
                {
                    ApplyPortalSinkVisual(
                        snapshots,
                        visibleProgress,
                        !appearing && invertPortalEntryVisual);
                    float sinkOffset = (1f - visibleProgress) * -mover.tileSize * 0.5f;
                    mover.Rigidbody.position = portalWorld + Vector2.up * sinkOffset;
                }

                mover.Rigidbody.linearVelocity = Vector2.zero;
                NetworkPlayerInput.SyncAuthorityMotionTransform(mover);
                yield return null;
            }

            if (mover != null && mover.Rigidbody != null)
            {
                mover.Rigidbody.position = portalWorld;
                mover.Rigidbody.linearVelocity = Vector2.zero;
                NetworkPlayerInput.SyncAuthorityMotionTransform(mover);
            }
        }
        finally
        {
            RestorePortalSinkVisual(snapshots);
            DestroyFixedPortalMasks(snapshots);
            if (mover != null && activePortalVisuals.TryGetValue(mover, out var current) && current == snapshots)
                activePortalVisuals.Remove(mover);
        }
    }

    static void ApplyPortalSinkVisual(
        List<PortalVisualSnapshot> snapshots,
        float visibleProgress,
        bool invertVerticalDirection)
    {
        visibleProgress = Mathf.Clamp01(visibleProgress);
        float direction = invertVerticalDirection ? 1f : -1f;
        float sinkOffset = (1f - visibleProgress) * 0.25f * direction;
        for (int i = 0; snapshots != null && i < snapshots.Count; i++)
        {
            PortalVisualSnapshot snapshot = snapshots[i];
            if (snapshot.renderer == null)
                continue;

            Vector3 scale = snapshot.localScale;
            scale.y *= visibleProgress;
            snapshot.renderer.transform.localScale = scale;

            Vector3 position = snapshot.localPosition;
            position.y += sinkOffset;
            snapshot.renderer.transform.localPosition = position;
        }
    }

    float CreateFixedPortalMasks(
        List<PortalVisualSnapshot> snapshots,
        Vector2 portalWorld,
        float tileSize)
    {
        float travelDistance = Mathf.Max(0.01f, tileSize * 0.5f);
        if (snapshots == null || snapshots.Count == 0)
            return travelDistance;

        SpriteRenderer referenceRenderer = null;
        float maskWidth = 0.01f;
        float maskHeight = 0.01f;
        int minSortingOrder = int.MaxValue;
        int maxSortingOrder = int.MinValue;
        for (int i = 0; i < snapshots.Count; i++)
        {
            PortalVisualSnapshot snapshot = snapshots[i];
            SpriteRenderer renderer = snapshot.renderer;
            if (renderer == null || renderer.sprite == null)
                continue;

            if (referenceRenderer == null)
                referenceRenderer = renderer;

            maskWidth = Mathf.Max(
                maskWidth,
                renderer.bounds.size.x + portalMaskHorizontalPadding * 2f);
            maskHeight = Mathf.Max(maskHeight, renderer.bounds.size.y);
            travelDistance = Mathf.Max(travelDistance, renderer.bounds.size.y);
            minSortingOrder = Mathf.Min(minSortingOrder, renderer.sortingOrder);
            maxSortingOrder = Mathf.Max(maxSortingOrder, renderer.sortingOrder);
        }

        if (referenceRenderer == null)
            return travelDistance;

        var maskObject = new GameObject("Stage34PortalFixedMask")
        {
            hideFlags = HideFlags.DontSave
        };
        float maskCenterY = portalWorld.y +
            portalMaskVerticalOffsetTiles * Mathf.Max(0.0001f, tileSize);
        Transform maskTransform = maskObject.transform;
        maskTransform.SetPositionAndRotation(
            new Vector3(portalWorld.x, maskCenterY, referenceRenderer.transform.position.z),
            Quaternion.identity);
        maskTransform.localScale = new Vector3(maskWidth, maskHeight, 1f);

        SpriteMask mask = maskObject.AddComponent<SpriteMask>();
        mask.sprite = GetFixedPortalMaskSprite();
        mask.alphaCutoff = 0.01f;
        mask.backSortingLayerID = referenceRenderer.sortingLayerID;
        mask.frontSortingLayerID = referenceRenderer.sortingLayerID;
        // The source visual may be at order 0 while the player body is at 5.
        // Cover the full interval so the rotating body is actually masked.
        mask.backSortingOrder = minSortingOrder;
        mask.frontSortingOrder = maxSortingOrder;

        for (int i = 0; i < snapshots.Count; i++)
        {
            PortalVisualSnapshot snapshot = snapshots[i];
            SpriteRenderer renderer = snapshot.renderer;
            if (renderer == null)
                continue;

            renderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
        }

        // A single shared mask avoids intersecting four identical masks when
        // the directional player renderers rotate during the portal effect.
        snapshots[0].mask = mask;
        Assets.Scripts.Netcode.BombermanNetworkManager.NotifyPortalMasksChanged();
        return travelDistance;
    }

    static Sprite GetFixedPortalMaskSprite()
    {
        if (fixedPortalMaskSprite != null)
            return fixedPortalMaskSprite;

        fixedPortalMaskSprite = Sprite.Create(
            Texture2D.whiteTexture,
            new Rect(0f, 0f, 1f, 1f),
            new Vector2(0.5f, 0.5f),
            1f);
        fixedPortalMaskSprite.name = "Stage34PortalHorizontalMask";
        return fixedPortalMaskSprite;
    }

    void DestroyFixedPortalMasks(List<PortalVisualSnapshot> snapshots)
    {
        for (int i = 0; snapshots != null && i < snapshots.Count; i++)
        {
            PortalVisualSnapshot snapshot = snapshots[i];
            if (snapshot.renderer != null)
                snapshot.renderer.maskInteraction = snapshot.maskInteraction;

            if (snapshot.mask != null)
            {
                snapshot.mask.enabled = false;
                if (Application.isPlaying) Destroy(snapshot.mask.gameObject);
                else DestroyImmediate(snapshot.mask.gameObject);
            }
        }
        Assets.Scripts.Netcode.BombermanNetworkManager.NotifyPortalMasksChanged();
    }

    static void RestorePortalSinkVisual(List<PortalVisualSnapshot> snapshots)
    {
        for (int i = 0; snapshots != null && i < snapshots.Count; i++)
        {
            PortalVisualSnapshot snapshot = snapshots[i];
            if (snapshot.renderer == null)
                continue;

            snapshot.renderer.transform.localScale = snapshot.localScale;
            snapshot.renderer.transform.localPosition = snapshot.localPosition;
        }
    }

    IEnumerator ReleaseTeleporterAfterGrace(MovementController mover, Vector3Int destinationCell)
    {
        if (retriggerGraceSeconds > 0f)
            yield return new WaitForSeconds(retriggerGraceSeconds);

        activeTeleporters.Remove(mover);

        if (mover != null)
            waitingForPortalExit[mover] = destinationCell;
    }

    void ResolveReferences()
    {
        if (groundTilemap == null)
        {
            var gm = FrameObjectCache<GameManager>.Any();
            if (gm != null)
                groundTilemap = gm.groundTilemap;
        }

        if (groundTilemap == null)
            groundTilemap = FindTilemapByName("ground");

        if (groundTilemap == null)
            groundTilemap = FindTilemapByName("Ground");
    }

    void EnsureAudioSource()
    {
        if (audioSource != null)
            return;

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.loop = false;
    }

    void LoadDefaultSfxIfNeeded()
    {
        if (enterSfx == null)
            enterSfx = Resources.Load<AudioClip>(DefaultEnterSfxResourcesPath);
    }

    void PlayEnterSfx()
    {
        EnsureAudioSource();
        LoadDefaultSfxIfNeeded();

        if (enterSfx != null && audioSource != null)
            GameAudioSettings.PlaySfx(audioSource, enterSfx, enterSfxVolume);
    }

    void PlayPortalSfx(AudioClip clip)
    {
        EnsureAudioSource();
        if (clip != null && audioSource != null)
            GameAudioSettings.PlaySfx(audioSource, clip, portalSfxVolume);
    }

    int SpawnTeleportStarsAlongPath(Vector2 source, Vector2 destination, float normalizedTime, int alreadySpawned)
    {
        if (!spawnTeleportStars || teleportStarSprites == null || teleportStarSprites.Length == 0)
            return alreadySpawned;

        int targetCount = Mathf.FloorToInt(Mathf.Clamp01(normalizedTime) * teleportStarCount);
        while (alreadySpawned < targetCount)
        {
            float pathT = teleportStarCount <= 1 ? 1f : alreadySpawned / (float)(teleportStarCount - 1);
            Vector2 anchor = Vector2.Lerp(source, destination, SmoothTeleportT(pathT));
            Vector2 jitter = Random.insideUnitCircle * teleportStarPathJitter;
            SpawnTeleportStar(anchor + jitter);
            alreadySpawned++;
        }

        return alreadySpawned;
    }

    void SpawnTeleportStar(Vector2 position)
    {
        if (NetSync.Mode == NetSync.NetMode.Client) return;
        Sprite sprite = GetRandomTeleportStarSprite();
        if (sprite == null)
            return;

        var star = new GameObject("BattleMode7TeleportStar");
        star.transform.SetParent(transform, worldPositionStays: true);
        star.transform.position = SnapTeleportStarPosition(position);

        var renderer = star.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = teleportStarSortingOrder;
        renderer.color = Color.white;

        float minDrift = Mathf.Min(teleportStarDriftRange.x, teleportStarDriftRange.y);
        float maxDrift = Mathf.Max(teleportStarDriftRange.x, teleportStarDriftRange.y);
        Vector2 driftDirection = Random.insideUnitCircle.normalized;
        if (driftDirection.sqrMagnitude <= 0.001f)
            driftDirection = Vector2.up;

        Vector2 drift = driftDirection * Random.Range(minDrift, maxDrift);
        activeNetworkPortalStars.Add(star);
        PublishNetworkPortalStar(position, sprite, drift);
        StartCoroutine(AnimateTeleportStar(renderer, position, drift));
    }

    internal static Vector3 SnapTeleportStarPosition(Vector3 position)
    {
        const float pixelsPerUnit = 16f;
        position.x = Mathf.Round(position.x * pixelsPerUnit) / pixelsPerUnit;
        position.y = Mathf.Round(position.y * pixelsPerUnit) / pixelsPerUnit;
        return position;
    }

    IEnumerator AnimateTeleportStar(SpriteRenderer renderer, Vector3 origin, Vector2 drift,
        float initialAge = 0, float lifetime = -1, float frameSeconds = -1)
    {
        float duration = Mathf.Max(0.01f, lifetime < 0 ? teleportStarLifetime : lifetime);
        float elapsed = Mathf.Clamp(initialAge, 0, duration);
        Transform star = renderer.transform;

        while (elapsed < duration)
        {
            if (star == null || renderer == null)
                yield break;

            if (GamePauseController.IsPaused)
            {
                yield return null;
                continue;
            }

            float t = Mathf.Clamp01(elapsed / duration);
            star.position = SnapTeleportStarPosition(origin + (Vector3)drift * elapsed);

            Color color = renderer.color;
            color.a = 1f - t;
            renderer.color = color;

            UpdateTeleportStarSprite(renderer, elapsed, frameSeconds);

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (star != null)
        {
            activeNetworkPortalStars.Remove(star.gameObject);
            Destroy(star.gameObject);
        }
    }

    Sprite GetRandomTeleportStarSprite()
    {
        if (teleportStarSprites == null || teleportStarSprites.Length == 0)
            return null;

        for (int attempts = 0; attempts < teleportStarSprites.Length; attempts++)
        {
            Sprite sprite = teleportStarSprites[Random.Range(0, teleportStarSprites.Length)];
            if (sprite != null)
                return sprite;
        }

        return null;
    }

    void UpdateTeleportStarSprite(SpriteRenderer renderer, float elapsed, float frameSeconds = -1)
    {
        if (renderer == null || teleportStarSprites == null || teleportStarSprites.Length <= 1)
            return;

        int frame = Mathf.FloorToInt(elapsed / Mathf.Max(0.01f, frameSeconds < 0 ? teleportStarAnimationFrameTime : frameSeconds)) % teleportStarSprites.Length;
        Sprite sprite = teleportStarSprites[frame];
        if (sprite != null)
            renderer.sprite = sprite;
    }

    int GetPortalIndex(Vector3Int cell)
    {
        if (portalCells == null)
            return -1;

        for (int i = 0; i < portalCells.Length; i++)
        {
            if (ToCell(portalCells[i]) == cell)
                return i;
        }

        return -1;
    }

    Vector3Int WorldToCell(Vector2 worldPos)
    {
        if (groundTilemap != null)
            return groundTilemap.WorldToCell(worldPos);

        return new Vector3Int(Mathf.FloorToInt(worldPos.x), Mathf.FloorToInt(worldPos.y), 0);
    }

    Vector2 GetCellCenter(Vector3Int cell)
    {
        if (groundTilemap != null)
            return groundTilemap.GetCellCenterWorld(cell);

        return new Vector2(cell.x + 0.5f, cell.y + 0.5f);
    }

    static void SetHealthInvulnerability(CharacterHealth[] healths, bool enabled)
    {
        if (healths == null)
            return;

        for (int i = 0; i < healths.Length; i++)
        {
            if (healths[i] != null)
                healths[i].SetExternalInvulnerability(enabled);
        }
    }

    void StartPortalExitInvulnerability(CharacterHealth[] healths)
    {
        if (portalExitInvulnerabilitySeconds <= 0f || healths == null)
            return;

        for (int i = 0; i < healths.Length; i++)
        {
            if (healths[i] != null)
                healths[i].StartTemporaryInvulnerability(portalExitInvulnerabilitySeconds);
        }
    }

    static bool[] CaptureRendererStates(SpriteRenderer[] renderers)
    {
        if (renderers == null)
            return null;

        bool[] states = new bool[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
            states[i] = renderers[i] != null && renderers[i].enabled;

        return states;
    }

    static void SetRenderersEnabled(SpriteRenderer[] renderers, bool enabled)
    {
        if (renderers == null)
            return;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].enabled = enabled;
        }
    }

    static void RestoreRendererStates(SpriteRenderer[] renderers, bool[] states)
    {
        if (renderers == null || states == null)
            return;

        int count = Mathf.Min(renderers.Length, states.Length);
        for (int i = 0; i < count; i++)
        {
            if (renderers[i] != null)
                renderers[i].enabled = states[i];
        }
    }

    static Vector3Int ToCell(Vector2Int cell)
        => new(cell.x, cell.y, 0);

    int GetClockwiseDestinationIndex(int portalIndex)
    {
        // Stage 3-4 still uses its own serialized sequence.
        return arenaDestinations != null ? arenaDestinations[portalIndex] : (portalIndex + 1) % portalCells.Length;
    }

    static float SmoothTeleportT(float t)
        => t * t * (3f - 2f * t);

    static bool IsSupportedSceneActive()
        => IsSupportedScene(SceneManager.GetActiveScene().name);

    static bool IsSupportedScene(string sceneName)
        => BattleArenaLayout.Has(sceneName, 7) ||
           string.Equals(sceneName, Stage34SceneName, System.StringComparison.Ordinal);

    static Tilemap FindTilemapByName(string tilemapName)
    {
        var tilemaps = FindObjectsByType<Tilemap>(FindObjectsInactive.Exclude);
        for (int i = 0; i < tilemaps.Length; i++)
        {
            if (tilemaps[i] != null && string.Equals(tilemaps[i].name, tilemapName, System.StringComparison.OrdinalIgnoreCase))
                return tilemaps[i];
        }

        return null;
    }
}
