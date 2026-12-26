using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent]
public sealed partial class BattleSuddenDeathController : MonoBehaviour
{
    const float SuddenDeathTriggerTime = 50f;
    const float SuddenDeathEndTime = 5f;
    const float ReducedSuddenDeathEndTime = 30f;
    const int ReducedSuddenDeathRingCount = 2;

    [Header("References")]
    [SerializeField] private Tilemap indestructibleTilemap;
    [SerializeField] private Tilemap destructibleTilemap;
    [SerializeField] private Grid stageGrid;

    [Header("Sudden Death")]
    [SerializeField] private bool usePlayableAreaFromBounds = true;
    [SerializeField] private Vector2Int bottomLeftCell = new Vector2Int(-7, -6);
    [SerializeField] private Vector2Int topRightCell = new Vector2Int(5, 4);
    [SerializeField] private SuddenDeathDropPattern dropPattern = SuddenDeathDropPattern.Spiral;
    [SerializeField] private bool randomizeDropPattern = true;
    [SerializeField] private bool randomizeStartCorner = true;
    [SerializeField] private bool randomizeRotationDirection = true;

    [Header("Falling Block Visual")]
    [SerializeField] private GameObject fallingBlockVisualPrefab;
    [SerializeField] private TileBase currentStageIndestructibleTile;
    [SerializeField] private TileBase[] replaceableIndestructibleTiles;
    [SerializeField] private float fallingHeight = 6f;
    [SerializeField] private float fallingDuration = 0.5f;
    [SerializeField] private float topScreenSpawnOffset = 0.5f;
    [SerializeField] private int visualSortingOrderOffset = 1;

    [Header("Shadow")]
    [SerializeField] private bool enableShadowVisual = true;
    [SerializeField] private float shadowLeadTime = 3f;
    [SerializeField] private float shadowStartSize = 0.15f;
    [SerializeField] private float shadowEndSize = 1f;
    [SerializeField, Range(0f, 1f)] private float shadowAlpha = 0.65f;
    [SerializeField] private int shadowSortingOrderOffset = 100;
    [SerializeField] private Vector3 shadowWorldOffset = new Vector3(0f, 0f, 0f);

    [Header("Damage")]
    [SerializeField] private float damageTickInterval = 0.2f;
    [SerializeField] private int damagePerTick = 1;
    [SerializeField, Min(0.001f)] private float playerCellOverlapDamageThreshold = 0.05f;

    [Header("Cleanup")]
    [SerializeField] private Vector2 cleanupOverlapSize = new Vector2(0.6f, 0.6f);

    [Header("Audio")]
    [SerializeField] private AudioClip hurryUpSfx;
    [SerializeField] private AudioClip fallingTileSfx;
    [SerializeField] private AudioClip[] hurryUpVoices;

    [Header("Music")]
    [SerializeField] private float fastMusicPitch = 1.2f;
    [SerializeField] private float resumeMusicDelayAfterHurryUp = 0.6f;

    [SerializeField] private SuddenDeathHurryUpUI hurryUpUI;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = false;
    [SerializeField] private bool logSuddenDeathFlow = true;
    [SerializeField] private bool logVisualFlow = true;
    [SerializeField] private bool logShadowFlow = true;
    [SerializeField] private bool logDamageFlow = false;

    bool suddenDeathDropsStarted;
    float suddenDeathDropStartRemainingTime;
    float suddenDeathDropEndRemainingTime;
    readonly HashSet<Vector3Int> scheduledShadowCells = new HashSet<Vector3Int>();
    readonly HashSet<GameObject> activeShadowVisuals = new HashSet<GameObject>();
    readonly HashSet<GameObject> activeFallingVisuals = new HashSet<GameObject>();

    struct QueuedShadowData
    {
        public GameObject ShadowObject;
        public float DropElapsedTime;
    }

    readonly Dictionary<Vector3Int, QueuedShadowData> queuedShadowVisuals = new Dictionary<Vector3Int, QueuedShadowData>();
    readonly Dictionary<Vector3Int, float> activeFallingCellApplyTimes = new Dictionary<Vector3Int, float>();
    readonly HashSet<Vector3Int> scheduledOrPlacedCells = new HashSet<Vector3Int>();
    readonly Dictionary<Vector3Int, Coroutine> damageCoroutines = new Dictionary<Vector3Int, Coroutine>();
    readonly List<Vector3Int> suddenDeathPath = new List<Vector3Int>();

    static Sprite cachedWhitePixelSprite;

    bool suddenDeathStarted;
    bool suddenDeathFinished;
    int nextDropIndex;
    int existingIndestructibleSlotsInPath;
    int emptySlotsInPath;
    StartCorner selectedStartCorner;
    bool selectedClockwise = true;
    SuddenDeathDropPattern selectedDropPattern;
    float suddenDeathShadowStartRemainingTime;

    public bool SuddenDeathStarted => suddenDeathStarted;

    public bool IsActiveSuddenDeathCell(Vector3Int cell)
    {
        return indestructibleTilemap != null &&
               (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally ? damageCoroutines.ContainsKey(cell) : networkAppliedCells.Contains(cell)) &&
               indestructibleTilemap.HasTile(cell);
    }

    public bool IsActiveSuddenDeathWorldPosition(Vector2 worldPosition)
    {
        if (indestructibleTilemap == null)
            return false;

        return IsActiveSuddenDeathCell(indestructibleTilemap.WorldToCell(worldPosition));
    }

    // Landed walls count, and so do tiles that will land within the given time.
    internal bool IsClosedWithin(Vector2 worldPosition, float seconds)
    {
        if (indestructibleTilemap == null)
            return false;

        Vector3Int cell = indestructibleTilemap.WorldToCell(worldPosition);
        return indestructibleTilemap.HasTile(cell) ||
               (TryGetSecondsUntilSuddenDeathCell(cell, out float remaining) && remaining <= seconds);
    }

    public bool TryGetSecondsUntilSuddenDeathWorldPosition(Vector2 worldPosition, out float seconds)
    {
        seconds = float.PositiveInfinity;

        if (indestructibleTilemap == null)
            return false;

        // Before the first drop there is no cell to resolve. Replicated or lingering
        // cells still matter even when the local timeline has not started.
        if (!suddenDeathStarted && activeFallingCellApplyTimes.Count == 0 &&
            damageCoroutines.Count == 0 && networkAppliedCells.Count == 0)
            return false;

        return TryGetSecondsUntilSuddenDeathCell(indestructibleTilemap.WorldToCell(worldPosition), out seconds);
    }

    public bool TryGetSecondsUntilSuddenDeathCell(Vector3Int cell, out float seconds)
    {
        seconds = float.PositiveInfinity;

        if (indestructibleTilemap == null)
            return false;

        if (IsActiveSuddenDeathCell(cell))
        {
            seconds = 0f;
            return true;
        }

        if (activeFallingCellApplyTimes.TryGetValue(cell, out float applyTime))
        {
            seconds = Mathf.Max(0f, applyTime - Time.time);
            return true;
        }

        if (!suddenDeathStarted || suddenDeathFinished || suddenDeathPath.Count <= 0)
            return false;

        int index = suddenDeathPath.IndexOf(cell);
        if (index < 0 || index < nextDropIndex)
            return false;

        if (HasBlockingIndestructibleAt(cell))
            return false;

        float rawRemaining = GetBattleTimeRemaining();
        if (rawRemaining > suddenDeathShadowStartRemainingTime)
            return false;

        float dropWindowDuration = GetDropWindowDuration();
        float currentTimelineElapsed = Mathf.Clamp(
            suddenDeathShadowStartRemainingTime - rawRemaining,
            0f,
            shadowLeadTime + dropWindowDuration);

        float dropElapsedTime = GetDropElapsedTimeForIndex(index, dropWindowDuration);
        seconds = Mathf.Max(0f, dropElapsedTime - currentTimelineElapsed) + Mathf.Max(0.01f, fallingDuration);
        return true;
    }

    public bool TryGetOverlappingThreatenedCell(
        IReadOnlyList<Collider2D> playerColliders,
        Vector3Int ignoredCell,
        float maximumSeconds,
        out Vector3Int threatenedCell,
        out float seconds,
        out Vector2 overlap)
    {
        threatenedCell = default;
        seconds = float.PositiveInfinity;
        overlap = Vector2.zero;

        if (playerColliders == null || indestructibleTilemap == null)
            return false;

        bool found = false;

        for (int i = 0; i < playerColliders.Count; i++)
        {
            Collider2D playerCollider = playerColliders[i];
            if (playerCollider == null || !playerCollider.enabled || playerCollider.isTrigger)
                continue;

            Bounds playerBounds = playerCollider.bounds;
            Vector3Int minCell = indestructibleTilemap.WorldToCell(playerBounds.min);
            Vector3Int maxCell = indestructibleTilemap.WorldToCell(playerBounds.max);

            for (int x = minCell.x - 1; x <= maxCell.x + 1; x++)
            {
                for (int y = minCell.y - 1; y <= maxCell.y + 1; y++)
                {
                    Vector3Int cell = new Vector3Int(x, y, ignoredCell.z);
                    if (cell == ignoredCell ||
                        !TryGetSecondsUntilSuddenDeathCell(cell, out float cellSeconds) ||
                        cellSeconds > maximumSeconds)
                    {
                        continue;
                    }

                    Bounds cellBounds = GetWorldCellBounds(cell);
                    float overlapX = Mathf.Min(playerBounds.max.x, cellBounds.max.x) -
                                     Mathf.Max(playerBounds.min.x, cellBounds.min.x);
                    float overlapY = Mathf.Min(playerBounds.max.y, cellBounds.max.y) -
                                     Mathf.Max(playerBounds.min.y, cellBounds.min.y);
                    if (overlapX < playerCellOverlapDamageThreshold ||
                        overlapY < playerCellOverlapDamageThreshold)
                    {
                        continue;
                    }

                    if (found && cellSeconds >= seconds)
                        continue;

                    found = true;
                    threatenedCell = cell;
                    seconds = cellSeconds;
                    overlap = new Vector2(overlapX, overlapY);
                }
            }
        }

        return found;
    }

    public bool CanMoveAwayFromActiveTile(
        Collider2D obstacle,
        Vector2 currentPosition,
        Vector2 targetPosition)
    {
        if (obstacle == null || indestructibleTilemap == null)
            return false;

        Tilemap obstacleTilemap = obstacle.GetComponent<Tilemap>();
        if (obstacleTilemap != indestructibleTilemap)
            return false;

        Vector2 movement = targetPosition - currentPosition;
        if (movement.sqrMagnitude <= 0.000001f)
            return false;

        // TilemapCollider2D represents every tile in its Tilemap with one
        // collider.  The escape exception must therefore not treat a regular
        // indestructible tile in that same Tilemap as the Sudden Death tile
        // that caught the player.  A target inside another non-Sudden-Death
        // tile remains blocked; only the active cell itself and an empty exit
        // cell can be crossed while escaping the falling tile.
        Vector3Int targetCell = indestructibleTilemap.WorldToCell(targetPosition);
        if (indestructibleTilemap.HasTile(targetCell) && !IsActiveSuddenDeathCell(targetCell))
            return false;

        Vector3Int centerCell = indestructibleTilemap.WorldToCell(currentPosition);
        Vector3Int moveDirection = Mathf.Abs(movement.x) >= Mathf.Abs(movement.y)
            ? new Vector3Int(movement.x > 0f ? 1 : -1, 0, 0)
            : new Vector3Int(0, movement.y > 0f ? 1 : -1, 0);

        for (int x = centerCell.x - 1; x <= centerCell.x + 1; x++)
        {
            for (int y = centerCell.y - 1; y <= centerCell.y + 1; y++)
            {
                Vector3Int activeCell = new Vector3Int(x, y, centerCell.z);
                if (!IsActiveSuddenDeathCell(activeCell))
                    continue;

                Bounds activeBounds = GetWorldCellBounds(activeCell);
                Vector2 activeCenter = activeBounds.center;
                Vector2 fromActive = currentPosition - activeCenter;

                float proximityX = activeBounds.extents.x + 0.25f;
                float proximityY = activeBounds.extents.y + 0.25f;
                if (Mathf.Abs(fromActive.x) > proximityX ||
                    Mathf.Abs(fromActive.y) > proximityY)
                {
                    continue;
                }

                if (fromActive.sqrMagnitude > 0.0001f &&
                    Vector2.Dot(movement, fromActive) <= 0f)
                    continue;

                Vector3Int exitCell = activeCell + moveDirection;
                if (IsActiveSuddenDeathCell(exitCell))
                    continue;

                return true;
            }
        }

        return false;
    }

    enum SuddenDeathDropPattern
    {
        Spiral = 0,
        Horizontal = 1,
        Vertical = 2,
    }

    enum StartCorner
    {
        TopLeft = 0,
        TopRight = 1,
        BottomRight = 2,
        BottomLeft = 3,
    }

    void Awake()
    {
        if (stageGrid == null)
            stageGrid = GetComponentInParent<Grid>();

        if (indestructibleTilemap == null)
            indestructibleTilemap = FindIndestructibleTilemap();

        if (destructibleTilemap == null)
            destructibleTilemap = FindDestructibleTilemap();

        if (currentStageIndestructibleTile == null && indestructibleTilemap != null)
            currentStageIndestructibleTile = TryGetAnyExistingIndestructibleTile();

        ClampShadowValues();

        LoadHurryUpVoicesIfNeeded();

        LogFlow(
            $"Awake: grid={(stageGrid != null ? stageGrid.name : "NULL")}, " +
            $"indestructible={(indestructibleTilemap != null ? indestructibleTilemap.name : "NULL")}, " +
            $"destructible={(destructibleTilemap != null ? destructibleTilemap.name : "NULL")}, " +
            $"tile={(currentStageIndestructibleTile != null ? currentStageIndestructibleTile.name : "NULL")}");
    }

    void OnValidate()
    {
        ClampShadowValues();
    }

    void LoadHurryUpVoicesIfNeeded()
    {
        if (hurryUpVoices != null && hurryUpVoices.Length > 0)
            return;

        hurryUpVoices = new AudioClip[2];
        hurryUpVoices[0] = Resources.Load<AudioClip>("Sounds/voicehurryup");
        hurryUpVoices[1] = Resources.Load<AudioClip>("Sounds/voicehurryup2");

        LogFlow($"Voices carregadas: {hurryUpVoices[0] != null}, {hurryUpVoices[1] != null}");
    }

    void ClampShadowValues()
    {
        fallingDuration = Mathf.Max(0.01f, fallingDuration);
        shadowLeadTime = Mathf.Max(0f, shadowLeadTime);
        shadowStartSize = Mathf.Max(0.0001f, shadowStartSize);
        shadowEndSize = Mathf.Max(shadowStartSize, shadowEndSize);
    }

    void Start()
    {
        BattleRevengeBomberBlocker.Unblock();
    }

    void Update()
    {
        if (!Application.isPlaying || (StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning)) return;
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
        {
            PresentNetworkSuddenDeath();
            return;
        }

        PublishNetworkSuddenDeath();
        if (suddenDeathFinished)
            return;

        if (!suddenDeathStarted && !CanUseSuddenDeath())
            return;

        float remaining = GetBattleTimeRemaining();

        if (!suddenDeathStarted && remaining <= SuddenDeathTriggerTime)
            BeginSuddenDeath(remaining);

        if (!suddenDeathStarted)
            return;

        ProcessTileDrops();
    }

    bool CanUseSuddenDeath()
    {
        if (BattleModeRules.Instance == null)
            return false;

        if (!BattleModeRules.Instance.EnableSuddenDeath &&
            !BattleModeRules.Instance.UseReducedSuddenDeath)
            return false;

        if (!BattleModeRules.Instance.UsesRoundTimer)
            return false;

        if (GameManager.Instance == null)
            return false;

        if (!GameManager.Instance.HasBattleTimeLimit)
            return false;

        if (indestructibleTilemap == null)
            return false;

        return true;
    }

    float GetBattleTimeRemaining()
    {
        if (GameManager.Instance == null)
            return 0f;

        return Mathf.Max(0f, GameManager.Instance.BattleTimeRemainingSeconds);
    }

    public void ApplyNetworkDrop(bool begin, Vector3Int cell, float remaining, Vector3Int[] path, float musicDelay)
    {
        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (begin)
        {
            if (suddenDeathStarted || path == null || path.Length > 1024 ||
                float.IsNaN(remaining) || float.IsInfinity(remaining) || remaining < 0 ||
                float.IsNaN(musicDelay) || float.IsInfinity(musicDelay) || musicDelay < 0) return;
            BeginSuddenDeath(remaining, path, musicDelay);

        }
        // Legacy fall events cannot commit terrain or start gameplay on a client.
    }

    void BeginSuddenDeath(float remainingTimeAtStart, Vector3Int[] approvedPath = null, float approvedMusicDelay = 0, bool presentAnnouncement = true)
    {
        suddenDeathStarted = true;
        suddenDeathDropsStarted = false;

        if (presentAnnouncement && hurryUpUI != null)
        {
            hurryUpUI.Play();
            LogFlow("HurryUp UI exibido.");
        }
        else if (presentAnnouncement)
        {
            LogWarning("HurryUp UI não configurado.");
        }

        scheduledShadowCells.Clear();

        foreach (QueuedShadowData queuedShadow in queuedShadowVisuals.Values)
        {
            if (queuedShadow.ShadowObject != null)
                Destroy(queuedShadow.ShadowObject);
        }

        queuedShadowVisuals.Clear();

        suddenDeathShadowStartRemainingTime = Mathf.Clamp(
            remainingTimeAtStart,
            0f,
            SuddenDeathTriggerTime);

        suddenDeathDropStartRemainingTime = Mathf.Clamp(
            suddenDeathShadowStartRemainingTime - shadowLeadTime,
            0f,
            SuddenDeathTriggerTime);
        suddenDeathDropEndRemainingTime = IsReducedSuddenDeath()
            ? Mathf.Min(
                ReducedSuddenDeathEndTime + fallingDuration,
                suddenDeathDropStartRemainingTime)
            : Mathf.Min(
                SuddenDeathEndTime + fallingDuration,
                suddenDeathDropStartRemainingTime);

        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
        {
            BattleRevengeBomberBlocker.Block();
            StartCoroutine(RemoveAllRevengeBombersFromSceneRoutine());
        }
        InitializeClosingPath(approvedPath);

        nextDropIndex = 0;

        float slotDuration = suddenDeathPath.Count > 0
            ? GetDropWindowDuration() / suddenDeathPath.Count
            : 0f;

        LogFlow(
            $"BeginSuddenDeath: remainingStart={remainingTimeAtStart:0.000}, " +
            $"shadowStartAt={suddenDeathShadowStartRemainingTime:0.000}, " +
            $"dropStartAt={suddenDeathDropStartRemainingTime:0.000}, " +
            $"dropEndAt={suddenDeathDropEndRemainingTime:0.000}, " +
            $"lastTileLandsAt={Mathf.Max(0f, suddenDeathDropEndRemainingTime - fallingDuration):0.000}, " +
            $"shadowLeadTime={shadowLeadTime:0.000}, " +
            $"fallingDuration={fallingDuration:0.000}, " +
            $"pathCount={suddenDeathPath.Count}, " +
            $"existingSlots={existingIndestructibleSlotsInPath}, " +
            $"emptySlots={emptySlotsInPath}, " +
            (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally
                ? $"pattern={selectedDropPattern}, startCorner={selectedStartCorner}, clockwise={selectedClockwise}, randomizeDropPattern={randomizeDropPattern}"
                : "pathSource=approved, gameplayRng=disabled"));

        if (presentAnnouncement || Application.isPlaying && isActiveAndEnabled) StartCoroutine(PlayHurryUpAndResumeMusic(remainingTimeAtStart, approvedMusicDelay));
    }

    void InitializeClosingPath(Vector3Int[] approvedPath)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
        {
            suddenDeathPath.Clear(); scheduledOrPlacedCells.Clear();
            existingIndestructibleSlotsInPath = emptySlotsInPath = 0;
            if (approvedPath != null) suddenDeathPath.AddRange(approvedPath);
            return;
        }
        selectedDropPattern = randomizeDropPattern ? (SuddenDeathDropPattern)Random.Range(0, 3) : dropPattern;
        selectedStartCorner = randomizeStartCorner ? (StartCorner)Random.Range(0, 4) : StartCorner.TopLeft;
        selectedClockwise = !randomizeRotationDirection || Random.value >= 0.5f;
        BuildClosingPath();
    }

    static uint ClosingPathFingerprint(IReadOnlyList<Vector3Int> path)
    {
        unchecked
        {
            uint hash = 2166136261;
            for (int i = 0; i < path.Count; i++)
            {
                hash = (hash ^ (uint)path[i].x) * 16777619;
                hash = (hash ^ (uint)path[i].y) * 16777619;
                hash = (hash ^ (uint)path[i].z) * 16777619;
            }
            return hash;
        }
    }

    void ProcessTileDrops()
    {
        if (nextDropIndex >= suddenDeathPath.Count)
        {
            suddenDeathFinished = true;
            LogFlow("ProcessTileDrops: finalizado, todos os tiles já caíram.");
            return;
        }

        float rawRemaining = GetBattleTimeRemaining();

        if (rawRemaining > suddenDeathShadowStartRemainingTime)
            return;

        float dropWindowDuration = GetDropWindowDuration();

        float currentTimelineElapsed = Mathf.Clamp(
            suddenDeathShadowStartRemainingTime - rawRemaining,
            0f,
            shadowLeadTime + dropWindowDuration);

        EnsureQueuedShadows(currentTimelineElapsed, dropWindowDuration);
        UpdateQueuedShadows(currentTimelineElapsed);

        if (!suddenDeathDropsStarted)
        {
            if (logSuddenDeathFlow)
            {
                LogFlow(
                    $"ProcessTileDrops[ShadowOnly]: rawRemaining={rawRemaining:0.000}, " +
                    $"timelineElapsed={currentTimelineElapsed:0.000}, " +
                    $"dropStartAt={suddenDeathDropStartRemainingTime:0.000}, " +
                    $"shadowLeadTime={shadowLeadTime:0.000}, " +
                    $"nextDropIndex={nextDropIndex}");
            }

            if (rawRemaining > suddenDeathDropStartRemainingTime)
                return;

            suddenDeathDropsStarted = true;
            LogFlow($"ProcessTileDrops: iniciando quedas com remaining={rawRemaining:0.000}");
        }

        float elapsedSinceDropsStarted = Mathf.Clamp(
            suddenDeathDropStartRemainingTime -
                Mathf.Clamp(
                    rawRemaining,
                    suddenDeathDropEndRemainingTime,
                    suddenDeathDropStartRemainingTime),
            0f,
            dropWindowDuration);

        float dropProgress = Mathf.Clamp01(elapsedSinceDropsStarted / dropWindowDuration);

        int targetDropCount = Mathf.Clamp(
            Mathf.FloorToInt(dropProgress * suddenDeathPath.Count),
            0,
            suddenDeathPath.Count);

        if (logSuddenDeathFlow)
        {
            float slotDuration = suddenDeathPath.Count > 0
                ? dropWindowDuration / suddenDeathPath.Count
                : 0f;

            LogFlow(
                $"ProcessTileDrops[Drop]: rawRemaining={rawRemaining:0.000}, " +
                $"elapsed={elapsedSinceDropsStarted:0.000}, " +
                $"timelineElapsed={currentTimelineElapsed:0.000}, " +
                $"targetDropCount={targetDropCount}, " +
                $"nextDropIndex={nextDropIndex}, " +
                $"slotDuration={slotDuration:0.000}");
        }

        while (nextDropIndex < targetDropCount)
            DropNextTile();

        if (rawRemaining <= suddenDeathDropEndRemainingTime)
        {
            EnsureQueuedShadows(shadowLeadTime + dropWindowDuration, dropWindowDuration);
            UpdateQueuedShadows(shadowLeadTime + dropWindowDuration);

            while (nextDropIndex < suddenDeathPath.Count)
                DropNextTile();

            suddenDeathFinished = true;
            LogFlow(
                $"ProcessTileDrops: limite de {suddenDeathDropEndRemainingTime:0.000}s atingido, " +
                "restante do caminho foi fechado.");
        }
    }

    void DropNextTile()
    {
        if (nextDropIndex < 0 || nextDropIndex >= suddenDeathPath.Count)
        {
            LogWarning($"DropNextTile: índice inválido {nextDropIndex} para count={suddenDeathPath.Count}");
            return;
        }

        if (indestructibleTilemap == null)
        {
            LogError("DropNextTile: indestructibleTilemap NULL.");
            return;
        }

        int slotIndex = nextDropIndex;
        Vector3Int cell = suddenDeathPath[nextDropIndex];
        nextDropIndex++;

        float slotDuration = suddenDeathPath.Count > 0
            ? GetDropWindowDuration() / suddenDeathPath.Count
            : 0f;

        if (HasBlockingIndestructibleAt(cell))
        {
            LogFlow(
                $"DropNextTile: slot ocupado consumido sem queda visual. " +
                $"slotIndex={slotIndex + 1}/{suddenDeathPath.Count}, cell={cell}, slotDuration={slotDuration:0.000}");

            return;
        }

        if (currentStageIndestructibleTile == null)
        {
            LogError($"DropNextTile: currentStageIndestructibleTile NULL na célula {cell}");
            return;
        }

        LogFlow(
            $"DropNextTile: slot com queda visual. " +
            $"slotIndex={slotIndex + 1}/{suddenDeathPath.Count}, cell={cell}, slotDuration={slotDuration:0.000}");

        StartCoroutine(DropTileRoutine(cell));
    }

    void ClearOnlyCurrentCellIfNeeded(Vector3Int cell)
    {
        if (indestructibleTilemap == null)
        {
            LogWarning($"ClearOnlyCurrentCellIfNeeded: indestructibleTilemap NULL para {cell}");
            return;
        }

        Vector3 worldCenter = indestructibleTilemap.GetCellCenterWorld(cell);

        if (destructibleTilemap != null)
        {
            Vector3Int destructibleCell = destructibleTilemap.WorldToCell(worldCenter);
            TileBase destructibleTile = destructibleTilemap.GetTile(destructibleCell);

            if (destructibleTile != null)
            {
                destructibleTilemap.SetTile(destructibleCell, null);
                destructibleTilemap.RefreshTile(destructibleCell);

                if (GameManager.Instance != null)
                    GameManager.Instance.OnDestructibleDestroyed(destructibleCell);

                TilemapCollider2D destructibleCollider = destructibleTilemap.GetComponent<TilemapCollider2D>();
                if (destructibleCollider != null)
                    destructibleCollider.ProcessTilemapChanges();
            }
        }

        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        Collider2D[] hits = Physics2D.OverlapBoxAll(worldCenter, cleanupOverlapSize, 0f);

        HashSet<GameObject> processedBombs = new HashSet<GameObject>();

        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D hit = hits[i];
            if (hit == null)
                continue;

            if (hit.TryGetComponent<Destructible>(out var destructible))
            {
                Destroy(destructible.gameObject);
                continue;
            }

            if (hit.TryGetComponent<ItemPickup>(out var item))
            {
                Assets.Scripts.Netcode.NetSpawn.Despawn(item.gameObject);
                continue;
            }

            if (hit.TryGetComponent<MountWorldPickup>(out var mountPickup))
            {
                // Somebody is already jumping on it. The landing decides what the block does.
                if (!mountPickup.isActiveAndEnabled)
                    continue;

                GameObject mountGo = mountPickup.gameObject;

                LogVisual($"ClearOnlyCurrentCellIfNeeded: montaria solta atingida pela queda em {cell}. mount={mountGo.name}");

                if (mountGo.TryGetComponent<DetachedLouieWorldInactivityLoop>(out var detachedLoop) && detachedLoop != null)
                    detachedLoop.StopLoop();

                if (mountPickup != null)
                    mountPickup.enabled = false;

                if (mountGo.TryGetComponent<Collider2D>(out var mountCollider) && mountCollider != null)
                    mountCollider.enabled = false;

                if (mountGo.TryGetComponent<MovementController>(out var mountMovement) && mountMovement != null)
                    mountMovement.SetExplosionInvulnerable(false);

                if (mountGo.TryGetComponent<CharacterHealth>(out var mountHealth) && mountHealth != null)
                {
                    mountHealth.StopInvulnerability();

                    int lethalDamage = Mathf.Max(1, mountHealth.life);
                    mountHealth.TakeDamage(lethalDamage, false);
                }
                else if (mountGo.TryGetComponent<MovementController>(out var fallbackMovement) && fallbackMovement != null)
                {
                    fallbackMovement.Kill();
                }
                else
                {
                    Destroy(mountGo);
                }

                continue;
            }

            if (!hit.TryGetComponent<Bomb>(out var bomb))
                bomb = hit.GetComponentInParent<Bomb>();

            if (bomb != null)
            {
                GameObject bombGo = bomb.gameObject;

                if (!processedBombs.Add(bombGo))
                    continue;

                LogVisual($"ClearOnlyCurrentCellIfNeeded: bomba atingida pela queda em {cell}; explodindo imediatamente. bomb={bombGo.name}");

                if (bombGo.TryGetComponent<Bomb>(out var b) && b != null)
                {
                    b.StopKickPunchMagnetRoutines();

                    Vector2 snapPos = new(
                        Mathf.Round(worldCenter.x),
                        Mathf.Round(worldCenter.y)
                    );

                    b.ForceStopExternalMovementAndSnap(snapPos);
                }

                if (bomb.Owner != null)
                {
                    bomb.Owner.ExplodeBomb(bombGo);
                    continue;
                }

                Destroy(bombGo);
                continue;
            }
        }
    }

    IEnumerator DropTileRoutine(Vector3Int cell)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) yield break;
        if (indestructibleTilemap == null)
        {
            LogError($"DropTileRoutine: indestructibleTilemap NULL para {cell}");
            yield break;
        }

        Vector3 worldCenter = indestructibleTilemap.GetCellCenterWorld(cell);

        GameObject visual = null;
        GameObject shadow = null;

        float duration = Mathf.Max(0.01f, fallingDuration);

        if (GameplayLatencyDiagnostics.Enabled)
        {
            var entry = GameplayLatencyDiagnostics.For("sudden_death_drop_begin",
                detail: System.FormattableString.Invariant($"cell={cell.x},{cell.y},{cell.z};duration={duration:F3}"));
            entry.position = worldCenter; GameplayLatencyDiagnostics.Write(entry);
        }

        NotifyGameManagerIndestructibleDropStarted(cell);
        activeFallingCellApplyTimes[cell] = Time.time + duration;

        if (queuedShadowVisuals.TryGetValue(cell, out QueuedShadowData queuedShadowData))
        {
            shadow = queuedShadowData.ShadowObject;
            queuedShadowVisuals.Remove(cell);
            RegisterActiveShadow(shadow);

            LogShadow($"DropTileRoutine: reutilizando sombra antecipada para {cell}");
        }

        Vector3 spawnPosition = GetFallingVisualSpawnPosition(worldCenter);
        ReportNetworkFall(cell, spawnPosition, worldCenter, duration);
        if (TryGetCurrentTileSprite(out Sprite tileSprite))
        {

            visual = CreateFallingVisual(tileSprite, spawnPosition);
            RegisterActiveFallingVisual(visual);
            if (visual == null)
            {
                LogError($"DropTileRoutine: falha ao criar visual de queda para {cell}");
            }
            else
            {
                LogVisual(
                    $"DropTileRoutine: visual criado. cell={cell}, start={spawnPosition}, end={worldCenter}, duration={duration:0.000}");
            }

            if (enableShadowVisual && shadow == null)
            {
                shadow = CreateShadowVisual(worldCenter + shadowWorldOffset);
                RegisterActiveShadow(shadow);
                if (shadow == null)
                {
                    LogShadow($"DropTileRoutine: falha ao criar sombra para {cell}");
                }
                else
                {
                    LogShadow(
                        $"DropTileRoutine: sombra criada no momento da queda. cell={cell}, leadTime={shadowLeadTime:0.000}, " +
                        $"startSize={shadowStartSize:0.000}, endSize={shadowEndSize:0.000}, alpha={shadowAlpha:0.000}");
                }
            }

            yield return AnimateDropVisuals(cell, visual, shadow, spawnPosition, worldCenter);
        }
        else
        {
            LogWarning($"DropTileRoutine: não foi possível obter sprite do tile para {cell}. Usando apenas delay.");
            yield return new WaitForSeconds(duration);
        }

        if (visual != null)
        {
            UnregisterActiveFallingVisual(visual);
            Destroy(visual);
        }

        if (shadow != null)
        {
            UnregisterActiveShadow(shadow);
            Destroy(shadow);
        }

        ClearOnlyCurrentCellIfNeeded(cell);

        if (!HasBlockingIndestructibleAt(cell))
        {
            indestructibleTilemap.SetTile(cell, currentStageIndestructibleTile);
            indestructibleTilemap.RefreshTile(cell);

            TilemapCollider2D collider = indestructibleTilemap.GetComponent<TilemapCollider2D>();
            if (collider != null)
                collider.ProcessTilemapChanges();

            if (GameManager.Instance != null)
                GameManager.Instance.OnIndestructiblePlaced(cell);

            NotifyBattleMode6RedirectionIndestructiblePlaced(cell);
            NotifyBattleMode9MinecartIndestructiblePlaced(cell);

            LogVisual($"DropTileRoutine: tile aplicado em {cell}");
        }
        else
        {
            LogWarning($"DropTileRoutine: a célula {cell} já possuía tile no momento da aplicação.");
        }

        NotifyGameManagerIndestructibleDropFinished(cell);
        activeFallingCellApplyTimes.Remove(cell);
        ReportNetworkCommit(cell);

        if (GameplayLatencyDiagnostics.Enabled)
        {
            var entry = GameplayLatencyDiagnostics.For("sudden_death_drop_finished",
                detail: System.FormattableString.Invariant($"cell={cell.x},{cell.y},{cell.z}"));
            entry.position = worldCenter; GameplayLatencyDiagnostics.Write(entry);
        }

        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) PlayFallingSfx();
        StartDamageOnCell(cell);
    }

    void NotifyGameManagerIndestructibleDropStarted(Vector3Int cell)
    {
        GameManager gm = GameManager.Instance;
        if (gm != null)
            gm.OnIndestructibleDropStarted(cell, currentStageIndestructibleTile);
    }

    void NotifyGameManagerIndestructibleDropFinished(Vector3Int cell)
    {
        GameManager gm = GameManager.Instance;
        if (gm != null)
            gm.OnIndestructibleDropFinished(cell);
    }

    void NotifyBattleMode6RedirectionIndestructiblePlaced(Vector3Int cell)
    {
        if (!BattleArenaLayout.Has(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, 6))
            return;

        var controllers = FindObjectsByType<BattleMode6RedirectionController>(FindObjectsInactive.Exclude);
        for (int i = 0; i < controllers.Length; i++)
            controllers[i]?.OnIndestructiblePlaced(cell);
    }

    void NotifyBattleMode9MinecartIndestructiblePlaced(Vector3Int cell)
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (!BattleArenaLayout.Has(sceneName, 9) && !BattleArenaLayout.Has(sceneName, 12))
            return;

        var controllers = FindObjectsByType<BattleMode9MinecartController>(FindObjectsInactive.Exclude);
        for (int i = 0; i < controllers.Length; i++)
            controllers[i]?.OnSuddenDeathIndestructiblePlaced(cell);
    }

    IEnumerator AnimateDropVisuals(Vector3Int cell, GameObject visual, GameObject shadow, Vector3 start, Vector3 end)
    {
        float duration = Mathf.Max(0.01f, fallingDuration);
        float elapsed = 0f;

        bool loggedShadowStart = false;
        bool loggedShadowGrowth = false;

        Transform visualTransform = visual != null ? visual.transform : null;
        Transform shadowTransform = shadow != null ? shadow.transform : null;
        SpriteRenderer shadowRenderer = shadow != null ? shadow.GetComponent<SpriteRenderer>() : null;

        float shadowInitialSize = shadowTransform != null ? shadowTransform.localScale.x : shadowStartSize;
        float shadowInitialAlpha = shadowRenderer != null ? shadowRenderer.color.a : 0f;

        if (visualTransform != null)
            visualTransform.position = start;

        if (shadowTransform != null)
            shadowTransform.position = end + shadowWorldOffset;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float clampedElapsed = Mathf.Min(elapsed, duration);

            if (shadowTransform != null && shadowRenderer != null)
            {
                float shadowT = Mathf.Clamp01(clampedElapsed / duration);

                float size = Mathf.Lerp(shadowInitialSize, shadowEndSize, shadowT);
                float alpha = Mathf.Lerp(shadowInitialAlpha, shadowAlpha, shadowT);

                shadowTransform.localScale = new Vector3(size, size, 1f);
                shadowRenderer.color = new Color(0f, 0f, 0f, alpha);

                if (!loggedShadowStart)
                {
                    loggedShadowStart = true;
                    LogShadow($"AnimateDropVisuals: sombra ativa durante a queda. cell={cell}, elapsed={clampedElapsed:0.000}");
                }

                if (!loggedShadowGrowth && shadowT >= 0.5f)
                {
                    loggedShadowGrowth = true;
                    LogShadow(
                        $"AnimateDropVisuals: sombra em crescimento. cell={cell}, shadowT={shadowT:0.000}, size={size:0.000}");
                }
            }

            if (visualTransform != null)
            {
                float visualT = Mathf.Clamp01(clampedElapsed / duration);
                visualTransform.position = Vector3.Lerp(start, end, visualT);
            }

            yield return null;
        }

        if (visualTransform != null)
            visualTransform.position = end;

        if (shadowTransform != null)
            shadowTransform.localScale = new Vector3(shadowEndSize, shadowEndSize, 1f);

        if (shadowRenderer != null)
            shadowRenderer.color = new Color(0f, 0f, 0f, shadowAlpha);

        LogShadow($"AnimateDropVisuals: sombra concluída em {cell}");
    }

    Vector3 GetFallingVisualSpawnPosition(Vector3 worldCenter)
    {
        float spawnY = worldCenter.y + Mathf.Abs(fallingHeight);

        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 topWorld = cam.ViewportToWorldPoint(new Vector3(0.5f, 1f, Mathf.Abs(cam.transform.position.z - worldCenter.z)));
            spawnY = Mathf.Max(spawnY, topWorld.y + topScreenSpawnOffset);
        }
        else
        {
            LogWarning("GetFallingVisualSpawnPosition: Camera.main NULL. Usando fallingHeight como fallback.");
        }

        return new Vector3(worldCenter.x, spawnY, worldCenter.z);
    }

    GameObject CreateFallingVisual(Sprite tileSprite, Vector3 spawnPosition)
    {
        GameObject visual = null;

        if (fallingBlockVisualPrefab != null)
        {
            visual = Instantiate(fallingBlockVisualPrefab, spawnPosition, Quaternion.identity);
        }
        else
        {
            visual = new GameObject("SuddenDeathFallingTileVisual");
            visual.transform.position = spawnPosition;
        }

        if (visual == null)
            return null;

        Collider2D[] colliders2D = visual.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders2D.Length; i++)
            colliders2D[i].enabled = false;

        Rigidbody2D[] rigidbodies2D = visual.GetComponentsInChildren<Rigidbody2D>(true);
        for (int i = 0; i < rigidbodies2D.Length; i++)
            rigidbodies2D[i].simulated = false;

        SpriteRenderer sr = visual.GetComponent<SpriteRenderer>();
        if (sr == null)
            sr = visual.GetComponentInChildren<SpriteRenderer>();

        if (sr == null)
            sr = visual.AddComponent<SpriteRenderer>();

        sr.sprite = tileSprite;

        ApplyVisualSorting(sr);

        return visual;
    }

    GameObject CreateShadowVisual(Vector3 position)
    {
        Sprite pixelSprite = GetWhitePixelSprite();
        if (pixelSprite == null)
        {
            LogError("CreateShadowVisual: não foi possível criar/obter o sprite branco 1x1.");
            return null;
        }

        GameObject shadow = new GameObject("SuddenDeathFallingTileShadow");
        shadow.transform.position = position;
        shadow.transform.localScale = new Vector3(shadowStartSize, shadowStartSize, 1f);

        SpriteRenderer sr = shadow.AddComponent<SpriteRenderer>();
        sr.sprite = pixelSprite;
        sr.color = new Color(0f, 0f, 0f, 0f);

        ApplyShadowSorting(sr);

        LogShadow(
            $"CreateShadowVisual: criada em pos={shadow.transform.position}, " +
            $"scale={shadow.transform.localScale}, layer={sr.sortingLayerID}, order={sr.sortingOrder}");

        return shadow;
    }

    Sprite GetWhitePixelSprite()
    {
        if (cachedWhitePixelSprite != null)
            return cachedWhitePixelSprite;

        Texture2D tex = new Texture2D(1, 1, TextureFormat.ARGB32, false);
        tex.name = "SuddenDeathShadowPixel";
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();

        cachedWhitePixelSprite = Sprite.Create(
            tex,
            new Rect(0f, 0f, 1f, 1f),
            new Vector2(0.5f, 0.5f),
            1f);

        return cachedWhitePixelSprite;
    }

    void ApplyVisualSorting(SpriteRenderer sr)
    {
        if (sr == null || indestructibleTilemap == null)
            return;

        TilemapRenderer tilemapRenderer = indestructibleTilemap.GetComponent<TilemapRenderer>();
        if (tilemapRenderer == null)
            return;

        sr.sortingLayerID = tilemapRenderer.sortingLayerID;
        sr.sortingOrder = tilemapRenderer.sortingOrder + visualSortingOrderOffset;
    }

    void ApplyShadowSorting(SpriteRenderer sr)
    {
        if (sr == null || indestructibleTilemap == null)
            return;

        TilemapRenderer tilemapRenderer = indestructibleTilemap.GetComponent<TilemapRenderer>();
        if (tilemapRenderer == null)
        {
            LogShadow("ApplyShadowSorting: TilemapRenderer NULL.");
            return;
        }

        sr.sortingLayerID = tilemapRenderer.sortingLayerID;

        int visualOrder = tilemapRenderer.sortingOrder + visualSortingOrderOffset;

        if (shadowSortingOrderOffset > 0)
            sr.sortingOrder = visualOrder + shadowSortingOrderOffset;
        else
            sr.sortingOrder = visualOrder - 1;

        LogShadow(
            $"ApplyShadowSorting: tilemapLayer={tilemapRenderer.sortingLayerID}, " +
            $"tilemapOrder={tilemapRenderer.sortingOrder}, visualOrder={visualOrder}, " +
            $"shadowOffset={shadowSortingOrderOffset}, shadowOrder={sr.sortingOrder}");
    }

    bool TryGetCurrentTileSprite(out Sprite sprite)
    {
        sprite = null;

        if (currentStageIndestructibleTile is Tile tile && tile.sprite != null)
        {
            sprite = tile.sprite;
            return true;
        }

        if (currentStageIndestructibleTile != null && indestructibleTilemap != null)
        {
            BoundsInt bounds = indestructibleTilemap.cellBounds;
            foreach (Vector3Int pos in bounds.allPositionsWithin)
            {
                TileBase tileBase = indestructibleTilemap.GetTile(pos);
                if (tileBase is Tile mapTile && mapTile.sprite != null)
                {
                    sprite = mapTile.sprite;
                    return true;
                }
            }
        }

        return false;
    }

    void OnDrawGizmosSelected()
    {
        if (suddenDeathPath == null || indestructibleTilemap == null)
            return;

        for (int i = 0; i < suddenDeathPath.Count; i++)
        {
            Vector3 world = indestructibleTilemap.GetCellCenterWorld(suddenDeathPath[i]);

            float t = suddenDeathPath.Count <= 1
                ? 0f
                : (float)i / (suddenDeathPath.Count - 1);

            Gizmos.color = Color.Lerp(Color.green, Color.red, t);
            Gizmos.DrawWireCube(world, Vector3.one * 0.8f);
        }
    }

    [ContextMenu("TESTAR QUEDA TILE AGORA")]
    void TestDropSingleTileNow()
    {
        if (indestructibleTilemap == null)
        {
            LogError("TestDropSingleTileNow: indestructibleTilemap NULL");
            return;
        }

        Vector3Int cell = new Vector3Int(-7, 4, 0);
        StartCoroutine(DropTileRoutine(cell));
    }

    void StartDamageOnCell(Vector3Int cell)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (damageCoroutines.ContainsKey(cell))
            return;

        Coroutine routine = StartCoroutine(DamagePlayersOnCellRoutine(cell));
        damageCoroutines[cell] = routine;
    }

    IEnumerator DamagePlayersOnCellRoutine(Vector3Int cell)
    {
        WaitForSeconds wait = new WaitForSeconds(damageTickInterval);

        while (true)
        {
            DamagePlayersStandingOnCell(cell);
            yield return wait;
        }
    }

    void DamagePlayersStandingOnCell(Vector3Int cell)
    {
        GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
        for (int i = 0; i < players.Length; i++)
        {
            GameObject player = players[i];
            if (player == null)
                continue;

            if (!IsPlayerStandingOrOverlappingCell(player, cell, out string damageReason))
                continue;

            if (logDamageFlow)
                Log($"DamagePlayersStandingOnCell: {player.name} recebeu {damagePerTick} em {cell}. reason={damageReason}");

            ApplyDamage(player, damagePerTick);
        }
    }

    bool IsPlayerStandingOrOverlappingCell(GameObject player, Vector3Int cell, out string damageReason)
    {
        damageReason = "none";

        if (player == null || indestructibleTilemap == null)
            return false;

        Vector3Int playerCell = indestructibleTilemap.WorldToCell(player.transform.position);
        if (playerCell == cell)
        {
            damageReason = $"center cell={playerCell}";
            return true;
        }

        Bounds cellBounds = GetWorldCellBounds(cell);
        Collider2D[] colliders = player.GetComponentsInChildren<Collider2D>();

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D playerCollider = colliders[i];
            if (playerCollider == null || !playerCollider.enabled || playerCollider.isTrigger)
                continue;

            Bounds playerBounds = playerCollider.bounds;
            float overlapX = Mathf.Min(playerBounds.max.x, cellBounds.max.x) - Mathf.Max(playerBounds.min.x, cellBounds.min.x);
            float overlapY = Mathf.Min(playerBounds.max.y, cellBounds.max.y) - Mathf.Max(playerBounds.min.y, cellBounds.min.y);

            if (overlapX < playerCellOverlapDamageThreshold || overlapY < playerCellOverlapDamageThreshold)
                continue;

            damageReason =
                $"collider overlap playerCell={playerCell}, collider={playerCollider.name}, " +
                $"overlap=({overlapX:0.000},{overlapY:0.000}), " +
                $"playerBounds={playerBounds}, cellBounds={cellBounds}";
            return true;
        }

        if (logDamageFlow)
            Log($"DamagePlayersStandingOnCell: {player.name} ignorado em {cell}. playerCell={playerCell}, cellBounds={cellBounds}");

        return false;
    }

    Bounds GetWorldCellBounds(Vector3Int cell)
    {
        Vector3 center = indestructibleTilemap.GetCellCenterWorld(cell);
        Vector3 right = indestructibleTilemap.GetCellCenterWorld(cell + Vector3Int.right);
        Vector3 up = indestructibleTilemap.GetCellCenterWorld(cell + Vector3Int.up);

        float width = Mathf.Abs(right.x - center.x);
        float height = Mathf.Abs(up.y - center.y);

        if (width <= 0.0001f)
            width = Mathf.Abs(indestructibleTilemap.layoutGrid.cellSize.x * indestructibleTilemap.transform.lossyScale.x);

        if (height <= 0.0001f)
            height = Mathf.Abs(indestructibleTilemap.layoutGrid.cellSize.y * indestructibleTilemap.transform.lossyScale.y);

        width = Mathf.Max(width, 0.0001f);
        height = Mathf.Max(height, 0.0001f);

        return new Bounds(center, new Vector3(width, height, 0.1f));
    }

    void ApplyDamage(GameObject player, int amount)
    {
        if (player == null || amount <= 0)
            return;

        MovementController movement = player.GetComponent<MovementController>();
        CharacterHealth health = player.GetComponent<CharacterHealth>();
        PlayerMountCompanion companion = player.GetComponent<PlayerMountCompanion>();

        if (movement == null)
        {
            if (health != null && health.life > 0)
                health.TakeDamage(amount, false);

            return;
        }

        if (movement.isDead || movement.IsEndingStage || movement.InputLocked)
            return;

        if (health != null && health.IsInvulnerable)
            return;

        bool fromExplosion = false;

        if (movement.CompareTag("Player") && movement.IsRidingPlaying())
        {
            if (companion == null)
                player.TryGetComponent(out companion);

            if (companion != null)
            {
                companion.HandleDamageWhileMounting(amount);
                return;
            }
        }

        if (movement.CompareTag("Player") && movement.IsMounted)
        {
            CharacterHealth mountedHealth = GetMountedLouieHealth(player);
            if (mountedHealth != null && mountedHealth.IsInvulnerable)
                return;

            if (companion == null)
                player.TryGetComponent(out companion);

            if (companion != null)
            {
                companion.OnMountedLouieHit(amount, fromExplosion);
                return;
            }

            if (health != null)
            {
                health.TakeDamage(amount);
                return;
            }

            movement.Kill();
            return;
        }

        if (health != null)
        {
            health.TakeDamage(amount, fromExplosion);
            return;
        }

        movement.Kill();
    }

    CharacterHealth GetMountedLouieHealth(GameObject player)
    {
        if (player == null)
            return null;

        MountMovementController louieMove = player.GetComponentInChildren<MountMovementController>(true);
        if (louieMove == null)
            return null;

        return louieMove.GetComponent<CharacterHealth>();
    }

    IEnumerator PlayHurryUpAndResumeMusic(float remainingTimeAtStart, float approvedMusicDelay)
    {
        if (GameMusicController.Instance != null)
            GameMusicController.Instance.StopMusic();

        float longestClip = 0f;

        if (hurryUpSfx != null && GameMusicController.Instance != null)
        {
            if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) GameMusicController.Instance.PlayOneShotSfx(hurryUpSfx);
            longestClip = Mathf.Max(longestClip, hurryUpSfx.length);

            LogFlow($"HurryUp SFX tocado: {hurryUpSfx.name}");
        }

        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally &&
            hurryUpVoices != null && hurryUpVoices.Length > 0 && GameMusicController.Instance != null)
        {
            int index = Random.Range(0, hurryUpVoices.Length);
            AudioClip voice = hurryUpVoices[index];

            if (voice != null)
            {
                if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) GameMusicController.Instance.PlayOneShotSfx(voice);
                longestClip = Mathf.Max(longestClip, voice.length);

                LogFlow($"Voice selecionada: {voice.name}");
            }
        }

        float wait = Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally
            ? longestClip + resumeMusicDelayAfterHurryUp : approvedMusicDelay;
        if (GameplayLatencyDiagnostics.Enabled)
            GameplayLatencyDiagnostics.Write(GameplayLatencyDiagnostics.For("sudden_death_begin",
                detail: System.FormattableString.Invariant($"path_count={suddenDeathPath.Count};path_hash={ClosingPathFingerprint(suddenDeathPath):X8};music_wait={wait:F3}")));
        // The authority has now selected/played the real voice. Publish its wait
        // instead of making clients draw another voice merely to time the music.
        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            BeginNetworkSuddenDeath(remainingTimeAtStart, wait);

        yield return new WaitForSeconds(wait);

        if (GameMusicController.Instance != null &&
            !GameMusicController.Instance.PlayBattleCriticalMusic(true))
        {
            GameMusicController.Instance.PlayDefaultMusicWithPitch(fastMusicPitch, true);
        }
    }

    void PlayFallingSfx()
    {
        if (fallingTileSfx == null || GameMusicController.Instance == null)
            return;

        GameMusicController.Instance.PlayOneShotSfx(fallingTileSfx);
    }

    IEnumerator RemoveAllRevengeBombersFromSceneRoutine()
    {
        BattleRevengeController[] revengeCarts = FindObjectsByType<BattleRevengeController>(FindObjectsInactive.Exclude);

        int pendingExits = 0;

        for (int i = 0; i < revengeCarts.Length; i++)
        {
            BattleRevengeController cart = revengeCarts[i];
            if (cart == null)
                continue;

            if (BattleRevengeSystem.Instance != null &&
                BattleRevengeSystem.Instance.ShouldPreserveCartForSuddenDeath(cart))
            {
                continue;
            }

            pendingExits++;

            cart.PlayExit(() =>
            {
                if (cart != null)
                    Destroy(cart.gameObject);

                pendingExits--;
            });
        }

        while (pendingExits > 0)
            yield return null;

        BattleRevengeSystem[] revengeSystems = FindObjectsByType<BattleRevengeSystem>(FindObjectsInactive.Include);
        for (int i = 0; i < revengeSystems.Length; i++)
        {
            if (revengeSystems[i] != null)
                revengeSystems[i].DisableAfterCurrentRespawnSwapsForSuddenDeath();
        }
    }

    void BuildClosingPath()
    {
        suddenDeathPath.Clear();
        scheduledOrPlacedCells.Clear();

        existingIndestructibleSlotsInPath = 0;
        emptySlotsInPath = 0;

        BoundsInt bounds = GetPlayableBounds();
        int left = bounds.xMin;
        int right = bounds.xMax - 1;
        int bottom = bounds.yMin;
        int top = bounds.yMax - 1;

        if (IsReducedSuddenDeath())
        {
            BuildReducedClosingPath(left, right, bottom, top);
        }
        else
        {
            switch (selectedDropPattern)
            {
                case SuddenDeathDropPattern.Spiral:
                    BuildSpiralPath(left, right, bottom, top);
                    break;

                case SuddenDeathDropPattern.Horizontal:
                    BuildHorizontalPath(left, right, bottom, top);
                    break;

                case SuddenDeathDropPattern.Vertical:
                    BuildVerticalPath(left, right, bottom, top);
                    break;
            }
        }

        if (logSuddenDeathFlow)
        {
            if (suddenDeathPath.Count > 0)
            {
                float slotDuration = suddenDeathPath.Count > 0
                    ? GetDropWindowDuration() / suddenDeathPath.Count
                    : 0f;

                LogFlow(
                    $"BuildClosingPath: totalSlots={suddenDeathPath.Count}, " +
                    $"existingSlots={existingIndestructibleSlotsInPath}, " +
                    $"emptySlots={emptySlotsInPath}, " +
                    $"slotDuration={slotDuration:0.000}, " +
                    $"reduced={IsReducedSuddenDeath()}, " +
                    $"pattern={selectedDropPattern}, startCorner={selectedStartCorner}, clockwise={selectedClockwise}, " +
                    $"first={suddenDeathPath[0]}, last={suddenDeathPath[suddenDeathPath.Count - 1]}");
            }
            else
            {
                LogWarning("BuildClosingPath: nenhum tile foi adicionado ao caminho.");
            }
        }
    }

    void AddCellIfValid(Vector3Int cell)
    {
        if (indestructibleTilemap == null)
            return;

        if (!scheduledOrPlacedCells.Add(cell))
            return;

        suddenDeathPath.Add(cell);

        if (HasBlockingIndestructibleAt(cell))
            existingIndestructibleSlotsInPath++;
        else
            emptySlotsInPath++;
    }

    bool HasBlockingIndestructibleAt(Vector3Int cell)
    {
        if (indestructibleTilemap == null)
            return false;

        TileBase tile = indestructibleTilemap.GetTile(cell);
        return tile != null && !IsReplaceableIndestructibleTile(tile);
    }

    bool IsReplaceableIndestructibleTile(TileBase tile)
    {
        if (tile == null || replaceableIndestructibleTiles == null)
            return false;

        for (int i = 0; i < replaceableIndestructibleTiles.Length; i++)
        {
            if (replaceableIndestructibleTiles[i] == tile)
                return true;
        }

        return false;
    }

    BoundsInt GetPlayableBounds()
    {
        if (!usePlayableAreaFromBounds)
        {
            int xMin = Mathf.Min(bottomLeftCell.x, topRightCell.x);
            int yMin = Mathf.Min(bottomLeftCell.y, topRightCell.y);
            int xMax = Mathf.Max(bottomLeftCell.x, topRightCell.x);
            int yMax = Mathf.Max(bottomLeftCell.y, topRightCell.y);

            int width = (xMax - xMin) + 1;
            int height = (yMax - yMin) + 1;

            return new BoundsInt(xMin, yMin, 0, width, height, 1);
        }

        if (indestructibleTilemap == null)
        {
            int xMin = Mathf.Min(bottomLeftCell.x, topRightCell.x);
            int yMin = Mathf.Min(bottomLeftCell.y, topRightCell.y);
            int xMax = Mathf.Max(bottomLeftCell.x, topRightCell.x);
            int yMax = Mathf.Max(bottomLeftCell.y, topRightCell.y);

            int width = (xMax - xMin) + 1;
            int height = (yMax - yMin) + 1;

            return new BoundsInt(xMin, yMin, 0, width, height, 1);
        }

        BoundsInt b = indestructibleTilemap.cellBounds;

        int autoXMin = b.xMin + 1;
        int autoXMax = b.xMax - 1;
        int autoYMin = b.yMin + 1;
        int autoYMax = b.yMax - 1;

        return new BoundsInt(autoXMin, autoYMin, 0, autoXMax - autoXMin, autoYMax - autoYMin, 1);
    }

    Tilemap FindIndestructibleTilemap()
    {
        Tilemap[] maps = FindObjectsByType<Tilemap>();

        for (int i = 0; i < maps.Length; i++)
        {
            if (maps[i] == null)
                continue;

            if (maps[i].CompareTag("Indestructibles"))
                return maps[i];

            if (maps[i].name == "Indestructibles")
                return maps[i];
        }

        return null;
    }

    Tilemap FindDestructibleTilemap()
    {
        Tilemap[] maps = FindObjectsByType<Tilemap>();

        for (int i = 0; i < maps.Length; i++)
        {
            if (maps[i] == null)
                continue;

            if (maps[i].CompareTag("Destructibles"))
                return maps[i];
        }

        for (int i = 0; i < maps.Length; i++)
        {
            if (maps[i] == null)
                continue;

            if (maps[i].name == "Destructibles")
                return maps[i];
        }

        for (int i = 0; i < maps.Length; i++)
        {
            if (maps[i] == null)
                continue;

            string lowerName = maps[i].name.ToLowerInvariant();
            if (lowerName.Contains("destruct") && !lowerName.Contains("indestruct"))
                return maps[i];
        }

        return null;
    }

    internal void UseTile(TileBase tile)
    {
        if (tile) currentStageIndestructibleTile = tile;
    }

    TileBase TryGetAnyExistingIndestructibleTile()
    {
        if (indestructibleTilemap == null)
            return null;

        BoundsInt bounds = indestructibleTilemap.cellBounds;
        foreach (Vector3Int pos in bounds.allPositionsWithin)
        {
            TileBase tile = indestructibleTilemap.GetTile(pos);
            if (tile != null)
                return tile;
        }

        return null;
    }

    void EnsureQueuedShadows(float currentTimelineElapsed, float dropWindowDuration)
    {
        if (!enableShadowVisual || indestructibleTilemap == null)
            return;

        for (int i = 0; i < suddenDeathPath.Count; i++)
        {
            Vector3Int cell = suddenDeathPath[i];

            if (scheduledShadowCells.Contains(cell))
                continue;

            if (HasBlockingIndestructibleAt(cell))
                continue;

            float dropElapsedTime = GetDropElapsedTimeForIndex(i, dropWindowDuration);
            float previewStartTime = Mathf.Max(0f, dropElapsedTime - shadowLeadTime);

            if (currentTimelineElapsed < previewStartTime)
                continue;

            Vector3 worldCenter = indestructibleTilemap.GetCellCenterWorld(cell);
            GameObject shadow = CreateShadowVisual(worldCenter + shadowWorldOffset);

            if (shadow == null)
            {
                LogShadow($"EnsureQueuedShadows: falha ao criar sombra antecipada para {cell}");
                continue;
            }

            scheduledShadowCells.Add(cell);

            queuedShadowVisuals[cell] = new QueuedShadowData
            {
                ShadowObject = shadow,
                DropElapsedTime = dropElapsedTime
            };

            LogShadow(
                $"EnsureQueuedShadows: sombra criada. cell={cell}, " +
                $"previewStart={previewStartTime:0.000}, dropElapsed={dropElapsedTime:0.000}, " +
                $"previewDuration={shadowLeadTime:0.000}, " +
                $"timelineElapsed={currentTimelineElapsed:0.000}");
        }
    }

    void UpdateQueuedShadows(float currentElapsedSinceDropsStarted)
    {
        if (!enableShadowVisual || queuedShadowVisuals.Count == 0)
            return;

        List<Vector3Int> keys = new List<Vector3Int>(queuedShadowVisuals.Keys);

        for (int i = 0; i < keys.Count; i++)
        {
            Vector3Int cell = keys[i];

            if (!queuedShadowVisuals.TryGetValue(cell, out QueuedShadowData data))
                continue;

            if (data.ShadowObject == null)
                continue;

            float previewStartTime = Mathf.Max(0f, data.DropElapsedTime - shadowLeadTime);
            float previewEndTime = data.DropElapsedTime + fallingDuration;
            float previewDuration = Mathf.Max(0.0001f, previewEndTime - previewStartTime);

            float t = Mathf.Clamp01((currentElapsedSinceDropsStarted - previewStartTime) / previewDuration);

            Transform shadowTransform = data.ShadowObject.transform;
            SpriteRenderer shadowRenderer = data.ShadowObject.GetComponent<SpriteRenderer>();

            if (shadowTransform != null)
            {
                float size = Mathf.Lerp(shadowStartSize, shadowEndSize, t);
                shadowTransform.localScale = new Vector3(size, size, 1f);
            }

            if (shadowRenderer != null)
            {
                float alpha = Mathf.Lerp(0f, shadowAlpha, t);
                shadowRenderer.color = new Color(0f, 0f, 0f, alpha);
            }
        }
    }

    void BuildSpiralPath(int left, int right, int bottom, int top)
    {
        while (left <= right && bottom <= top)
        {
            List<Vector3Int> ring = new List<Vector3Int>();
            AddRingCells(ring, left, right, bottom, top);

            ring = ReorderRingFromCorner(ring, left, right, bottom, top, selectedStartCorner, selectedClockwise);

            for (int i = 0; i < ring.Count; i++)
                AddCellIfValid(ring[i]);

            left++;
            right--;
            bottom++;
            top--;
        }
    }

    void BuildReducedClosingPath(int left, int right, int bottom, int top)
    {
        for (int ringIndex = 0;
             ringIndex < ReducedSuddenDeathRingCount &&
             left <= right &&
             bottom <= top;
             ringIndex++)
        {
            List<Vector3Int> ring = new List<Vector3Int>();
            AddRingCells(ring, left, right, bottom, top);

            ring = ReorderRingFromCorner(
                ring,
                left,
                right,
                bottom,
                top,
                selectedStartCorner,
                selectedClockwise);

            for (int i = 0; i < ring.Count; i++)
                AddCellIfValid(ring[i]);

            left++;
            right--;
            bottom++;
            top--;
        }
    }

    void BuildHorizontalPath(int left, int right, int bottom, int top)
    {
        bool startFromTop = selectedStartCorner == StartCorner.TopLeft || selectedStartCorner == StartCorner.TopRight;
        bool startLeftToRight = selectedStartCorner == StartCorner.TopLeft || selectedStartCorner == StartCorner.BottomLeft;

        while (bottom <= top)
        {
            bool takePrimarySideFirst = true;

            if (!selectedClockwise)
                takePrimarySideFirst = false;

            int firstRow;
            int secondRow;

            if (startFromTop)
            {
                firstRow = takePrimarySideFirst ? top : bottom;
                secondRow = takePrimarySideFirst ? bottom : top;
            }
            else
            {
                firstRow = takePrimarySideFirst ? bottom : top;
                secondRow = takePrimarySideFirst ? top : bottom;
            }

            bool firstRowLeftToRight = takePrimarySideFirst ? startLeftToRight : !startLeftToRight;
            bool secondRowLeftToRight = !firstRowLeftToRight;

            AddHorizontalRow(firstRow, left, right, firstRowLeftToRight);

            if (firstRow != secondRow)
                AddHorizontalRow(secondRow, left, right, secondRowLeftToRight);

            top--;
            bottom++;
        }
    }

    void BuildVerticalPath(int left, int right, int bottom, int top)
    {
        bool startFromLeft = selectedStartCorner == StartCorner.TopLeft || selectedStartCorner == StartCorner.BottomLeft;
        bool startTopToBottom = selectedStartCorner == StartCorner.TopLeft || selectedStartCorner == StartCorner.TopRight;

        while (left <= right)
        {
            bool takePrimarySideFirst = true;

            if (!selectedClockwise)
                takePrimarySideFirst = false;

            int firstCol;
            int secondCol;

            if (startFromLeft)
            {
                firstCol = takePrimarySideFirst ? left : right;
                secondCol = takePrimarySideFirst ? right : left;
            }
            else
            {
                firstCol = takePrimarySideFirst ? right : left;
                secondCol = takePrimarySideFirst ? left : right;
            }

            bool firstColTopToBottom = takePrimarySideFirst ? startTopToBottom : !startTopToBottom;
            bool secondColTopToBottom = !firstColTopToBottom;

            AddVerticalColumn(firstCol, bottom, top, firstColTopToBottom);

            if (firstCol != secondCol)
                AddVerticalColumn(secondCol, bottom, top, secondColTopToBottom);

            left++;
            right--;
        }
    }

    void AddRingCells(List<Vector3Int> ring, int left, int right, int bottom, int top)
    {
        for (int x = left; x <= right; x++)
            ring.Add(new Vector3Int(x, top, 0));

        for (int y = top - 1; y >= bottom; y--)
            ring.Add(new Vector3Int(right, y, 0));

        if (top > bottom)
        {
            for (int x = right - 1; x >= left; x--)
                ring.Add(new Vector3Int(x, bottom, 0));
        }

        if (left < right)
        {
            for (int y = bottom + 1; y < top; y++)
                ring.Add(new Vector3Int(left, y, 0));
        }
    }

    List<Vector3Int> ReorderRingFromCorner(
        List<Vector3Int> ring,
        int left,
        int right,
        int bottom,
        int top,
        StartCorner startCorner,
        bool clockwise)
    {
        if (ring == null || ring.Count == 0)
            return ring;

        Vector3Int startCell = startCorner switch
        {
            StartCorner.TopLeft => new Vector3Int(left, top, 0),
            StartCorner.TopRight => new Vector3Int(right, top, 0),
            StartCorner.BottomRight => new Vector3Int(right, bottom, 0),
            _ => new Vector3Int(left, bottom, 0),
        };

        int startIndex = ring.FindIndex(c => c == startCell);
        if (startIndex < 0)
            startIndex = 0;

        List<Vector3Int> ordered = new List<Vector3Int>(ring.Count);

        if (clockwise)
        {
            for (int i = 0; i < ring.Count; i++)
                ordered.Add(ring[(startIndex + i) % ring.Count]);
        }
        else
        {
            for (int i = 0; i < ring.Count; i++)
            {
                int index = startIndex - i;
                if (index < 0)
                    index += ring.Count;

                ordered.Add(ring[index]);
            }
        }

        return ordered;
    }

    void AddHorizontalRow(int y, int left, int right, bool leftToRight)
    {
        if (leftToRight)
        {
            for (int x = left; x <= right; x++)
                AddCellIfValid(new Vector3Int(x, y, 0));
        }
        else
        {
            for (int x = right; x >= left; x--)
                AddCellIfValid(new Vector3Int(x, y, 0));
        }
    }

    void AddVerticalColumn(int x, int bottom, int top, bool topToBottom)
    {
        if (topToBottom)
        {
            for (int y = top; y >= bottom; y--)
                AddCellIfValid(new Vector3Int(x, y, 0));
        }
        else
        {
            for (int y = bottom; y <= top; y++)
                AddCellIfValid(new Vector3Int(x, y, 0));
        }
    }

    float GetDropElapsedTimeForIndex(int index, float dropWindowDuration)
    {
        if (suddenDeathPath.Count <= 0)
            return shadowLeadTime;

        return shadowLeadTime + (((index + 1f) / suddenDeathPath.Count) * dropWindowDuration);
    }

    float GetDropWindowDuration()
    {
        return Mathf.Max(
            0.0001f,
            suddenDeathDropStartRemainingTime - suddenDeathDropEndRemainingTime);
    }

    static bool IsReducedSuddenDeath()
    {
        return BattleModeRules.Instance != null &&
               BattleModeRules.Instance.UseReducedSuddenDeath;
    }

    public void StopSuddenDeathAndClearVisuals()
    {
        if (!Application.isPlaying)
            return;

        LogFlow("StopSuddenDeathAndClearVisuals: interrompendo sudden death e limpando visuais/sombras.");

        StopAllCoroutines();

        suddenDeathStarted = false;
        suddenDeathDropsStarted = false;
        suddenDeathFinished = true;

        ClearAllQueuedShadowVisuals();
        ClearAllActiveDropVisuals();
        ClearAllDamageCoroutines();

        if (GameManager.Instance != null)
            GameManager.Instance.ClearPendingIndestructibleDrops();

        scheduledShadowCells.Clear();
        activeFallingCellApplyTimes.Clear();
    }

    void RegisterActiveShadow(GameObject shadow)
    {
        if (shadow == null)
            return;

        activeShadowVisuals.Add(shadow);
    }

    void RegisterActiveFallingVisual(GameObject visual)
    {
        if (visual == null)
            return;

        activeFallingVisuals.Add(visual);
    }

    void UnregisterActiveShadow(GameObject shadow)
    {
        if (shadow == null)
            return;

        activeShadowVisuals.Remove(shadow);
    }

    void UnregisterActiveFallingVisual(GameObject visual)
    {
        if (visual == null)
            return;

        activeFallingVisuals.Remove(visual);
    }

    void ClearAllActiveDropVisuals()
    {
        if (activeShadowVisuals.Count > 0)
        {
            foreach (GameObject shadow in activeShadowVisuals)
            {
                if (shadow != null)
                    Destroy(shadow);
            }

            activeShadowVisuals.Clear();
        }

        if (activeFallingVisuals.Count > 0)
        {
            foreach (GameObject visual in activeFallingVisuals)
            {
                if (visual != null)
                    Destroy(visual);
            }

            activeFallingVisuals.Clear();
        }

        LogVisual("ClearAllActiveDropVisuals: todos os visuais ativos de queda/sombra foram removidos.");
    }

    void ClearAllQueuedShadowVisuals()
    {
        if (queuedShadowVisuals.Count <= 0)
            return;

        foreach (QueuedShadowData queuedShadow in queuedShadowVisuals.Values)
        {
            if (queuedShadow.ShadowObject != null)
                Destroy(queuedShadow.ShadowObject);
        }

        queuedShadowVisuals.Clear();

        LogShadow("ClearAllQueuedShadowVisuals: todas as sombras agendadas foram removidas.");
    }

    void ClearAllDamageCoroutines()
    {
        if (damageCoroutines.Count <= 0)
            return;

        foreach (Coroutine routine in damageCoroutines.Values)
        {
            if (routine != null)
                StopCoroutine(routine);
        }

        damageCoroutines.Clear();

        LogFlow("ClearAllDamageCoroutines: todas as coroutines de dano foram interrompidas.");
    }

    void Log(string message)
    {
        if (!enableDebugLogs)
            return;

        Debug.Log($"[BattleSuddenDeathController] {message}", this);
    }

    void LogFlow(string message)
    {
        if (!enableDebugLogs || !logSuddenDeathFlow)
            return;

        Debug.Log($"[BattleSuddenDeathController] {message}", this);
    }

    void LogVisual(string message)
    {
        if (!enableDebugLogs || !logVisualFlow)
            return;

        Debug.Log($"[BattleSuddenDeathController][Visual] {message}", this);
    }

    void LogShadow(string message)
    {
        if (!enableDebugLogs || !logShadowFlow)
            return;

        Debug.Log($"[BattleSuddenDeathController][Shadow] {message}", this);
    }

    void LogWarning(string message)
    {
        if (!enableDebugLogs)
            return;

        Debug.LogWarning($"[BattleSuddenDeathController] {message}", this);
    }

    void LogError(string message)
    {
        if (!enableDebugLogs)
            return;

        Debug.LogError($"[BattleSuddenDeathController] {message}", this);
    }

    void OnEnable() => ComSceneObjects<BattleSuddenDeathController>.Invalidate();

    void OnDisable()
    {
        ComSceneObjects<BattleSuddenDeathController>.Invalidate();
        PublishNetworkSuddenDeath(true, false);
        StopAllCoroutines();
        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            foreach (var cell in activeFallingCellApplyTimes.Keys) NotifyGameManagerIndestructibleDropFinished(cell);
        ClearNetworkSuddenDeath();
        ClearAllQueuedShadowVisuals();
        ClearAllActiveDropVisuals();
        ClearAllDamageCoroutines();
        scheduledShadowCells.Clear();
        activeFallingCellApplyTimes.Clear();
    }

    void OnDestroy()
    {
        ClearNetworkSuddenDeath();
        ClearAllQueuedShadowVisuals();
        ClearAllActiveDropVisuals();
        ClearAllDamageCoroutines();
        scheduledShadowCells.Clear();
        activeFallingCellApplyTimes.Clear();
    }
}
