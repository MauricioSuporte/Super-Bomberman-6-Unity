using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(MovementController))]
[RequireComponent(typeof(CharacterHealth))]
[RequireComponent(typeof(AudioSource))]
public partial class BombController : MonoBehaviour
{
    // Raised before explosion hitboxes are spawned so enemies can begin evasion.
    public static event System.Action<Vector2, int> BombDetonating;

    private const int RevengeLaunchMinDistanceTiles = 3;
    private const int RevengeLaunchMaxDistanceTiles = 7;
    private const float RevengeLaunchMinArcHeightTiles = 2f;
    private const float RevengeLaunchMaxArcHeightTiles = 3f;
    private const float RevengeLaunchBounceArcHeightTiles = 1f;

    [Header("Player Id (only used if tagged Player)")]
    [SerializeField, Range(1, 6)] private int playerId = 1;
    public int PlayerId => playerId;

    [Header("Input")]
    public bool useAIInput = false;
    private bool bombRequested;

    [Header("Bomb Settings")]
    public GameObject bombPrefab;
    public GameObject pierceBombPrefab;
    public GameObject controlBombPrefab;
    public GameObject powerBombPrefab;
    public GameObject rubberBombPrefab;
    public GameObject magnetBombPrefab;
    public GameObject searchBombPrefab;
    public GameObject revengeBombPrefab;
    [Tooltip("Apply Search Bomb or Magnet Bomb to every placement instead of only the first active bomb.")]
    [SerializeField] private bool specialBombsOnEveryPlacement;
    public float bombFuseTime = 2.3f;
    public int bombAmout = 1;

    [Header("Chain Explosion")]
    private static readonly bool EnableBombChainRuntimeDiagnostics = false;
    [SerializeField] private float chainBombDelaySeconds = 0.1f;
    private readonly HashSet<GameObject> scheduledChainBombs = new();
    private readonly Dictionary<GameObject, Vector2> scheduledChainBombSnapPositions = new();

    private int bombsRemaining = 0;
    public int BombsRemaining => bombsRemaining;

    private readonly HashSet<int> _activeSpotlightIds = new();
    private int _nextSpotlightBaseId = 1;

    [Header("Control Bomb")]
    private readonly List<GameObject> plantedBombs = new();

    [Header("Power Bomb")]
    [SerializeField, Min(1)] private int powerBombRadius = 15;
    private GameObject activePowerBomb;

    [Header("Explosion Settings")]
    private const string ExplosionPrefabResourcesPath = "Explosions/BombExplosion";
    private static BombExplosion cachedExplosionPrefab;
    public BombExplosion explosionPrefab;
    public LayerMask explosionLayerMask;
    public float explosionDuration = 1f;
    public int explosionRadius = 2;

    [Header("Stage & Tiles")]
    public Tilemap groundTiles;
    public Tilemap stageBoundsTiles;

    [Header("Water (blocks explosion)")]
    [SerializeField] private Tilemap waterTiles;
    [SerializeField] private string waterTag = "Water";

    [Header("Hole (kills bomb)")]
    [SerializeField] private Tilemap holeTiles;
    [SerializeField] private string holeTag = "Hole";

    [Header("Destructible (resolved from GameManager)")]
    public Tilemap destructibleTiles;
    public Destructible destructiblePrefab;

    [Header("Destructible Tile Effects (Strategy B/2)")]
    [SerializeField] private DestructibleTileResolver destructibleTileResolver;

    [Header("Items")]
    public LayerMask itemLayerMask;

    [Header("SFX")]
    public AudioClip placeBombSfx;
    public AudioSource playerAudioSource;

    [Header("Water Destroy SFX")]
    [SerializeField] private AudioClip waterDestroySfx;
    [Range(0f, 1f)][SerializeField] private float waterDestroyVolume = 1f;

    [Header("Hole Destroy SFX")]
    [SerializeField] private AudioClip holeDestroySfx;
    [Range(0f, 1f)][SerializeField] private float holeDestroyVolume = 1f;

    [Header("Water Sink Animation")]
    private readonly float waterSinkSeconds = 0.55f;

    [Header("Hole Sink Animation")]
    private readonly float holeSinkSeconds = 0.55f;

    [Header("Water Sink Tint")]
    [SerializeField] private bool waterSinkApplyBlueTint = true;
    [SerializeField] private bool waterSinkTintAffectsChildren = true;
    [SerializeField] private Color waterSinkTint = new(0.45f, 0.75f, 1f, 1f);
    [SerializeField, Range(0f, 1f)] private float waterSinkTargetAlpha = 0.25f;

    [Header("Hole Sink Tint (darken to solid black)")]
    [SerializeField] private bool holeSinkApplyBlackTint = true;
    [SerializeField] private bool holeSinkTintAffectsChildren = true;
    [SerializeField] private Color holeSinkTint = new(0f, 0f, 0f, 1f);

    [Header("Explosion SFX By Radius (1..9, >=10 = last)")]
    public AudioClip[] explosionSfxByRadius = new AudioClip[10];
    [Range(0f, 1f)] public float explosionSfxVolume = 1f;

    private const int ExplosionSfxRadiusCount = 10;
    private const string DefaultExplosionSfxResourcesPath = "Sounds/Explosions/BombExplosion";
    private const string PierceExplosionSfxResourcesPath = "Sounds/Explosions/PierceBombExplosion";
    private const string CherryExplosionSfxResourcesPath = "Sounds/Explosions/CherryBombExplosion";
    private static AudioClip[] cachedDefaultExplosionSfx;
    private static AudioClip[] cachedPierceExplosionSfx;
    private static AudioClip[] cachedCherryExplosionSfx;
    private static bool explosionSfxPreloaded;
    private static AudioSource currentExplosionAudio;

    private GameManager _gm;
    private int lastTilemapDiscoveryFrame = -1;
    // Shared by every bomb owner: stages without a resolver made each owner search the
    // whole scene on every frame it exploded a bomb (1-1 and Battle Mode 1 have none).
    private static float nextDestructibleResolverSearch;
    private static float nextGroundResolverSearch;
    private static float nextIndestructibleResolverSearch;
    private static DestructibleTileResolver sharedDestructibleResolver;
    private static GroundTileResolver sharedGroundResolver;
    private static IndestructibleTileResolver sharedIndestructibleResolver;
    private static int stageLayerMask;
    private AudioSource _localAudio;
    private MovementController cachedMovement;
    private PlayerRidingController cachedRidingController;
    private AbilitySystem cachedAbilitySystem;
    private GreenLouieDashAbility cachedGreenLouieDashAbility;
    private BombKickAbility cachedBombKickAbility;
    private YellowLouieKickAbility cachedYellowLouieKickAbility;
    private MagnetBombAbility cachedMagnetBombAbility;
    private int bombLayer = -1;
    private int bombMask;
    private ContactFilter2D bombContactFilter;
    private int explosionLayer = -1;
    private int explosionMask;
    private ContactFilter2D explosionContactFilter;
    private bool queryCachesInitialized;

    private static readonly Collider2D[] _bombOverlapBuffer = new Collider2D[16];
    private static readonly Collider2D[] _explosionOverlapBuffer = new Collider2D[24];
    private static readonly List<Bomb> _activeBombSnapshot = new(64);

    private GameObject lastPlacedBomb;
    public GameObject GetLastPlacedBomb() => lastPlacedBomb;
    private float skullBombFuseMultiplier = 1f;
    private float skullBombFuseMultiplierUntil;
    private int skullExplosionRadiusOverride;
    private float skullExplosionRadiusOverrideUntil;
    private float skullBombPlacementBlockedUntil;

    [Header("Ground Tile Effects")]
    [SerializeField] private GroundTileResolver groundTileResolver;

    [Header("Indestructible Tile Effects")]
    [SerializeField] private IndestructibleTileResolver indestructibleTileResolver;

    private readonly HashSet<GameObject> _removedBombs = new(128);

    private struct ExplosionLineResult
    {
        public int Reach;
        public int IndestructibleStopDistance;
        public List<(Vector2 position, BombExplosion.ExplosionPart part)> Explosions;
    }

    public void SetPlayerId(int id)
    {
        playerId = Mathf.Clamp(id, 1, 6);
    }

    private void Awake()
    {
        _localAudio = GetComponent<AudioSource>();
        if (playerAudioSource == null)
            playerAudioSource = _localAudio;

        CacheRuntimeReferences();
        EnsureQueryCaches();
        ResolveExplosionPrefab();

        ResolveTilemaps();
        ResolveDestructibleTileResolver();
        ResolveGroundTileResolver();
        ResolveIndestructibleTileResolver();
    }

    private void Start()
    {
        ResolveTilemaps();
        ResolveDestructibleTileResolver();
        ResolveGroundTileResolver();
        ResolveIndestructibleTileResolver();
        WarmBombPaths();
    }

    // PortMaster (RK3326): IL2CPP sets up a method's metadata on its first call. The first
    // bomb of a stage spent about 8 ms placing and 12 ms tracing its blast lines, 26 to 35 ms
    // frames. Pay that while the stage starts: clone the bomb under an inactive holder, so no
    // Awake, OnEnable or registration runs, and trace one blast line far outside every stage,
    // where it finds no tile, collider or bomb and changes nothing.
    private static UnityEngine.SceneManagement.Scene warmedScene;

    private void WarmBombPaths()
    {
        if (!MobileControlsAutoBootstrap.IsPortMaster || warmedScene == gameObject.scene)
            return;
        warmedScene = gameObject.scene;

        if (bombPrefab != null)
        {
            var holder = new GameObject("Bomb warm-up");
            holder.SetActive(false);
            Instantiate(bombPrefab, holder.transform);
            if (_gm == null)
                _gm = FrameObjectCache<GameManager>.Any();
            Destructible blockPrefab = _gm != null ? _gm.GetDestructiblePrefab(null) : destructiblePrefab;
            if (blockPrefab != null)
                Instantiate(blockPrefab, holder.transform);
            Destroy(holder);
        }

        ExplodeAndCollect(new Vector2(-100000f, -100000f), Vector2.up, 2, false, null);
    }

    private void CacheRuntimeReferences()
    {
        cachedMovement ??= GetComponent<MovementController>();
        cachedRidingController ??= GetComponent<PlayerRidingController>();
        _ = GetCachedComponent(ref cachedAbilitySystem);
        _ = GetCachedComponent(ref cachedGreenLouieDashAbility);
        _ = GetCachedComponent(ref cachedBombKickAbility);
        _ = GetCachedComponent(ref cachedYellowLouieKickAbility);
        _ = GetCachedComponent(ref cachedMagnetBombAbility);
    }

    private void ApplyBaseBombFuse(GameObject prefabToUse, GameObject bomb)
    {
        bool isMagnetBomb = bomb != null && bomb.TryGetComponent<MagnetBomb>(out _);
        bool isSearchBomb = bomb != null && bomb.TryGetComponent<SearchBomb>(out _);
        bool shouldApplyNormalFuse = prefabToUse == bombPrefab && !isMagnetBomb && !isSearchBomb;

        if (shouldApplyNormalFuse)
            BombSheetSpriteSet.ApplyNormalBombFuse(bomb.GetComponent<AnimatedSpriteRenderer>());
    }

    private void EnsureQueryCaches()
    {
        if (queryCachesInitialized)
            return;

        bombLayer = LayerMask.NameToLayer("Bomb");
        bombMask = bombLayer >= 0 ? (1 << bombLayer) : 0;
        bombContactFilter = new ContactFilter2D { useLayerMask = true };
        bombContactFilter.SetLayerMask(bombMask);
        bombContactFilter.useTriggers = true;

        explosionLayer = LayerMask.NameToLayer("Explosion");
        explosionMask = explosionLayer >= 0 ? (1 << explosionLayer) : 0;
        explosionContactFilter = new ContactFilter2D { useLayerMask = true };
        explosionContactFilter.SetLayerMask(explosionMask);
        explosionContactFilter.useTriggers = true;

        queryCachesInitialized = true;
    }

    private T GetCachedComponent<T>(ref T component) where T : Component
    {
        if (component == null)
            TryGetComponent(out component);

        return component;
    }

    private MovementController GetMovement()
    {
        if (cachedMovement == null)
            cachedMovement = GetComponent<MovementController>();

        return cachedMovement;
    }

    private AbilitySystem GetAbilitySystem()
    {
        return GetCachedComponent(ref cachedAbilitySystem);
    }

    private bool IsDashActive()
    {
        var dashAbility = GetCachedComponent(ref cachedGreenLouieDashAbility);
        return dashAbility != null && dashAbility.DashActive;
    }

    private bool IsRidingTransitionActive()
    {
        return cachedRidingController != null && cachedRidingController.IsPlaying;
    }

    private static Vector2 GetBombPlantDirection(MovementController movement)
    {
        if (movement != null)
        {
            if (movement.Direction != Vector2.zero)
                return movement.Direction.normalized;

            if (movement.FacingDirection != Vector2.zero)
                return movement.FacingDirection.normalized;
        }

        return Vector2.down;
    }

    private bool resumingFromPortal;

    internal void ResumeAfterPortal()
    {
        // Unity invokes OnEnable synchronously. This is the same life and the same planted bombs.
        resumingFromPortal = true;
        try { enabled = true; }
        finally { resumingFromPortal = false; }
    }

    private void OnEnable()
    {
        if (resumingFromPortal) return;
        CacheRuntimeReferences();
        EnsureQueryCaches();
        ResolveExplosionPrefab();
        bombAmout = Mathf.Min(bombAmout, PlayerPersistentStats.MaxBombAmount);
        bombsRemaining = bombAmout;
        lastPlacedBomb = null;
        activePowerBomb = null;
        _nextSpotlightBaseId = 1;
        _removedBombs.Clear();
        scheduledChainBombs.Clear();
        CleanupNullBombs();
    }

    public void ResetRuntimeStateAfterRespawn()
    {
        CacheRuntimeReferences();
        EnsureQueryCaches();
        ResolveExplosionPrefab();

        bombAmout = Mathf.Min(bombAmout, PlayerPersistentStats.MaxBombAmount);
        bombsRemaining = bombAmout;
        lastPlacedBomb = null;
        activePowerBomb = null;
        _nextSpotlightBaseId = 1;
        _removedBombs.Clear();
        scheduledChainBombs.Clear();
        plantedBombs.Clear();
        CleanupNullBombs();
    }

    private void Update()
    {
        using var frameTiming = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.BombInput);
        // Online host-autoritativo: só o servidor decide colocar/detonar bombas.
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return;

        using var performanceSample = BattleModePerformanceMarkers.BombControllerUpdate.Auto();

        if (ClownMaskBoss.BossIntroRunning)
            return;

        if (StageIntroTransition.Instance != null &&
            (StageIntroTransition.Instance.IntroRunning || StageIntroTransition.Instance.EndingRunning))
            return;

        var movement = GetMovement();
        bool greenLouieDashActive = IsDashActive();
        if (movement != null &&
            ((movement.InputLocked && !greenLouieDashActive) || movement.isDead || movement.IsEndingStage))
            return;

        if (IsRidingTransitionActive())
            return;

        if (GamePauseController.IsPaused)
            return;

        if (!useAIInput && CompareTag("Player"))
        {
            var input = PlayerInputManager.Instance;
            if (input == null)
                return;

            if (input.GetDown(playerId, PlayerAction.ActionA))
            {
                if (TryConsumePlacementOrigin(out var requestedOrigin))
                {
                    bool handled = TryGetComponent<LineBombAbility>(out var line) &&
                        line.TryUseOnExistingBomb(requestedOrigin);
                    if (!handled && bombsRemaining > 0)
                        PlaceBomb(requestedOrigin);
                }
            }

            if (!greenLouieDashActive && IsControlEnabled() && input.GetDown(playerId, PlayerAction.ActionB))
                TryExplodeOldestControlledBomb();
        }
        else
        {
            if (bombsRemaining <= 0)
                return;

            if (bombRequested)
            {
                PlaceBomb();
                bombRequested = false;
            }
        }
    }

    private void ResolveTilemaps()
    {
        if (_gm == null)
            _gm = FrameObjectCache<GameManager>.Any();

        if (_gm != null)
        {
            if (groundTiles == null) groundTiles = _gm.groundTilemap;
            if (destructibleTiles == null) destructibleTiles = _gm.destructibleTilemap;

            if (stageBoundsTiles == null)
                stageBoundsTiles = _gm.indestructibleTilemap != null ? _gm.indestructibleTilemap : _gm.groundTilemap;

            destructiblePrefab = _gm.destructiblePrefab;
        }

        if (groundTiles != null && stageBoundsTiles != null && destructibleTiles != null &&
            waterTiles != null && holeTiles != null)
            return;

        // A dry arena has no water or hole map. Reuse that result throughout this
        // frame, including every cell of a blast and synchronous chain reactions.
        if (Application.isPlaying && lastTilemapDiscoveryFrame == Time.frameCount)
            return;
        lastTilemapDiscoveryFrame = Time.frameCount;
        var tilemaps = FindObjectsByType<Tilemap>();

        if (groundTiles == null)
            groundTiles = FindTilemapByNameContains(tilemaps, "ground") ?? (tilemaps.Length > 0 ? tilemaps[0] : null);

        if (stageBoundsTiles == null)
            stageBoundsTiles = FindTilemapByNameContains(tilemaps, "indestruct") ?? groundTiles;

        if (destructibleTiles == null)
        {
            for (int i = 0; i < tilemaps.Length; i++)
            {
                var tm = tilemaps[i];
                if (tm != null && tm.CompareTag("Destructibles"))
                {
                    destructibleTiles = tm;
                    break;
                }
            }

            if (destructibleTiles == null)
                destructibleTiles = FindTilemapByNameContains(tilemaps, "destruct");
        }

        if (waterTiles == null)
        {
            for (int i = 0; i < tilemaps.Length; i++)
            {
                var tm = tilemaps[i];
                if (tm != null && tm.CompareTag(waterTag))
                {
                    waterTiles = tm;
                    break;
                }
            }

            if (waterTiles == null)
                waterTiles = FindTilemapByNameContains(tilemaps, "water");
        }

        if (holeTiles == null)
        {
            for (int i = 0; i < tilemaps.Length; i++)
            {
                var tm = tilemaps[i];
                if (tm != null && tm.CompareTag(holeTag))
                {
                    holeTiles = tm;
                    break;
                }
            }

            if (holeTiles == null)
                holeTiles = FindTilemapByNameContains(tilemaps, "hole");
        }
    }

    private Tilemap FindTilemapByNameContains(Tilemap[] tilemaps, string containsLower)
    {
        for (int i = 0; i < tilemaps.Length; i++)
        {
            var tm = tilemaps[i];
            if (tm == null) continue;

            if (tm.name.IndexOf(containsLower, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return tm;
        }
        return null;
    }

    // Arenas without a resolver would repeat the scene search for every blast cell, so a
    // missing resolver is searched for again at most every five seconds and once per scene load.
    private static bool BeginResolverSearch(ref float next)
    {
        if (!Application.isPlaying)
            return true;
        if (Time.unscaledTime < next)
            return false;

        next = Time.unscaledTime + 5f;
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetResolverSearches()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnResolverSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnResolverSceneLoaded;
        OnResolverSceneLoaded(default, default);
    }

    private static void OnResolverSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        nextDestructibleResolverSearch = nextGroundResolverSearch = nextIndestructibleResolverSearch = 0f;
    }

    private static int StageLayerMask =>
        stageLayerMask != 0 ? stageLayerMask : stageLayerMask = LayerMask.GetMask("Stage");

    private void ResolveDestructibleTileResolver()
    {
        if (destructibleTileResolver != null)
            return;
        if (sharedDestructibleResolver != null)
        {
            destructibleTileResolver = sharedDestructibleResolver;
            return;
        }
        // Resolvers register themselves; the scene search below only finds an inactive one.
        destructibleTileResolver = FrameObjectCache<DestructibleTileResolver>.AnyTracked();
        if (destructibleTileResolver == null && !BeginResolverSearch(ref nextDestructibleResolverSearch))
            return;

        if (destructibleTileResolver == null && destructibleTiles != null)
            destructibleTileResolver = destructibleTiles.GetComponentInParent<DestructibleTileResolver>(true);

        if (destructibleTileResolver == null)
        {
            var stage = GameObject.Find("Stage");
            if (stage != null)
                destructibleTileResolver = stage.GetComponentInChildren<DestructibleTileResolver>(true);
        }

        if (Application.isPlaying)
            sharedDestructibleResolver = destructibleTileResolver;
    }

    private void ResolveGroundTileResolver()
    {
        if (groundTileResolver != null)
            return;
        if (sharedGroundResolver != null)
        {
            groundTileResolver = sharedGroundResolver;
            return;
        }
        // Resolvers register themselves; the scene search below only finds an inactive one.
        groundTileResolver = FrameObjectCache<GroundTileResolver>.AnyTracked();
        if (groundTileResolver == null && !BeginResolverSearch(ref nextGroundResolverSearch))
            return;

        if (groundTileResolver == null && groundTiles != null)
            groundTileResolver = groundTiles.GetComponentInParent<GroundTileResolver>(true);

        if (groundTileResolver == null)
        {
            var stage = GameObject.Find("Stage");
            if (stage != null)
                groundTileResolver = stage.GetComponentInChildren<GroundTileResolver>(true);
        }

        if (Application.isPlaying)
            sharedGroundResolver = groundTileResolver;
    }

    private void ResolveIndestructibleTileResolver()
    {
        if (indestructibleTileResolver != null)
            return;
        if (sharedIndestructibleResolver != null)
        {
            indestructibleTileResolver = sharedIndestructibleResolver;
            return;
        }
        // Resolvers register themselves; the scene search below only finds an inactive one.
        indestructibleTileResolver = FrameObjectCache<IndestructibleTileResolver>.AnyTracked();
        if (indestructibleTileResolver == null && !BeginResolverSearch(ref nextIndestructibleResolverSearch))
            return;

        if (indestructibleTileResolver == null && stageBoundsTiles != null)
            indestructibleTileResolver = stageBoundsTiles.GetComponentInParent<IndestructibleTileResolver>(true);

        if (indestructibleTileResolver == null)
        {
            var stage = GameObject.Find("Stage");
            if (stage != null)
                indestructibleTileResolver = stage.GetComponentInChildren<IndestructibleTileResolver>(true);
        }

        if (Application.isPlaying)
            sharedIndestructibleResolver = indestructibleTileResolver;
    }

    private void ResolveExplosionPrefab()
    {
        BombExplosion.PreloadPierceSprites();
        PreloadExplosionSfx();

        if (explosionPrefab != null)
            return;

        if (cachedExplosionPrefab == null)
            cachedExplosionPrefab = Resources.Load<BombExplosion>(ExplosionPrefabResourcesPath);

        explosionPrefab = cachedExplosionPrefab;
    }

    private void ApplyExplosionSource(BombExplosion explosion, Bomb sourceBomb)
    {
        if (explosion == null)
            return;

        BombController ownerController = this;
        int sourcePlayerId = 0;
        bool isRevengeBomb = false;

        if (sourceBomb != null)
        {
            if (sourceBomb.Owner != null)
            {
                ownerController = sourceBomb.Owner;
                sourcePlayerId = sourceBomb.Owner.PlayerId;
            }

            isRevengeBomb = sourceBomb.IsRevengeBomb;
        }

        explosion.SetSource(ownerController, sourcePlayerId, isRevengeBomb);
        if (sourceBomb != null && sourceBomb.Rogue != null) explosion.Blast = sourceBomb.Rogue.blast;
    }

    // Online (host): quando não-nulo, SpawnExplosionVisual coleta as células
    // visuais da explosão em curso para replicar aos clientes via ClientRpc.
    private System.Collections.Generic.List<Assets.Scripts.Netcode.ExplosionFx> _netFxCollector;
    // Online (host): células destrutíveis destruídas nesta explosão, para replicar.
    private System.Collections.Generic.List<Vector3Int> _netDestroyedCells;

    private BombExplosion SpawnExplosionVisual(
        Vector2 position,
        BombExplosion.ExplosionPart part,
        Vector2 direction,
        Vector2 origin,
        Bomb sourceBomb = null)
    {
        BombExplosion explosion = BombExplosion.Spawn(explosionPrefab, position, Quaternion.identity);
        ApplyExplosionSource(explosion, sourceBomb);
        explosion.Play(part, direction, 0f, BlastSeconds(sourceBomb), origin, sourceBomb != null && sourceBomb.IsPierceBomb, sourceBomb != null && sourceBomb.IsCherryBomb);

        if (_netFxCollector != null)
            _netFxCollector.Add(new Assets.Scripts.Netcode.ExplosionFx { pos = position, part = (byte)part, dir = direction });

        return explosion;
    }

    // Chamado no CLIENTE (via NetworkBombFx) para recriar o visual da explosão
    // sem dano (o dano é resolvido só no host).
    public BombExplosion GetNetworkExplosionVisualPrefab()
    {
        ResolveExplosionPrefab();
        return explosionPrefab;
    }

    public void PlayNetworkExplosionVisual(Vector2 position, byte part, Vector2 direction, Vector2 origin, float duration, bool pierce, bool cherry = false)
        => PlayApprovedExplosionVisual(GetNetworkExplosionVisualPrefab(), position, part, direction, origin, duration, pierce, cherry);

    public static void PlayApprovedExplosionVisual(BombExplosion prefab, Vector2 position, byte part, Vector2 direction, Vector2 origin, float duration, bool pierce, bool cherry = false)
    {
        if (prefab == null) return;
        BombExplosion explosion = BombExplosion.Spawn(prefab, position, Quaternion.identity);
        if (explosion == null)
            return;

        explosion.Play((BombExplosion.ExplosionPart)part, direction, 0f, duration, origin, pierce, cherry);
        explosion.SetCollisionEnabled(false);
    }

    // Chamado no CLIENTE (via NetworkBombFx) para recriar a animação de quebra
    // do bloco destrutível numa célula (visual; o estado do tile vem no RPC).
    public void PlayNetworkDestructibleBreak(Vector3Int cell)
    {
        ResolveTilemaps();
        GameManager manager = _gm != null ? _gm : GameManager.Instance;
        Tilemap tiles = destructibleTiles != null ? destructibleTiles : manager != null ? manager.destructibleTilemap : null;
        Destructible prefab = manager != null && tiles != null
            ? manager.GetDestructiblePrefab(tiles.GetTile(cell))
            : destructiblePrefab;
        if (prefab == null)
            return;

        Tilemap tm = destructibleTiles;
        if (tm == null && _gm != null)
            tm = _gm.destructibleTilemap;
        if (tm == null && GameManager.Instance != null)
            tm = GameManager.Instance.destructibleTilemap;
        if (tm == null)
            return;

        Destructible.Spawn(prefab, tm.GetCellCenterWorld(cell), tm.transform);
    }

    private BombExplosion SpawnExplosionDamageHitbox(
        Vector2 position,
        Vector2 origin,
        Bomb sourceBomb = null)
    {
        BombExplosion explosion = BombExplosion.Spawn(explosionPrefab, position, Quaternion.identity);
        if (explosion == null)
            return null;

        ApplyExplosionSource(explosion, sourceBomb);
        explosion.PlayDamageOnly(BlastSeconds(sourceBomb), origin);
        return explosion;
    }

    public void AddBomb()
    {
        if (bombAmout >= PlayerPersistentStats.MaxBombAmount)
            return;

        bombAmout++;
        bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);
    }

    public void RemoveBombs(int amount)
    {
        bombAmout = Mathf.Max(1, bombAmout - amount);
        bombsRemaining = Mathf.Min(bombsRemaining, bombAmout);
    }

    public void RefundBombSlot()
    {
        bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);
    }

    // Measured in Power Bomberman: the fire of a cherry bomb stays about 1.7 times as long as the usual one.
    public const float CherryBlastFactor = 1.75f;
    private static GameObject cherryBombPrefab;
    private static GameObject CherryBombPrefab => cherryBombPrefab ? cherryBombPrefab : cherryBombPrefab = Resources.Load<GameObject>("Bombs/CherryBomb");

    /// <summary>How long the fire of this bomb stays.</summary>
    public float BlastSeconds(Bomb bomb) => bomb == null || !bomb.IsCherryBomb ? explosionDuration
        : bomb.Rogue != null ? RogueBombs.CherrySeconds(bomb.Rogue.Level(RogueBombs.Kind.Cherry)) : explosionDuration * CherryBlastFactor;

    private bool IsCherryEnabled()
    {
        var abilitySystem = GetAbilitySystem();
        return abilitySystem != null && abilitySystem.IsEnabled(CherryBombAbility.AbilityId);
    }

    private bool IsPierceEnabled()
    {
        var abilitySystem = GetAbilitySystem();
        return abilitySystem != null && abilitySystem.IsEnabled(PierceBombAbility.AbilityId);
    }

    /// <summary>
    /// Prediz se a PRÓXIMA bomba plantada seria pierce, respeitando a mesma
    /// precedência usada no plantio real (power > control > pierce). Usado por
    /// diagnósticos da IA para saber se o blast atravessará blocos.
    /// </summary>
    public bool WillNextBombBePierce()
    {
        bool canUsePowerNow = CanUsePowerBombNow();
        bool controlEnabled = !canUsePowerNow && IsControlEnabled();
        return !canUsePowerNow && !controlEnabled && IsPierceEnabled();
    }

    private bool IsControlEnabled()
    {
        if (RogueRun.Active && RogueRun.Player(playerId) is { } build) return build.Bomb(RogueBombs.Kind.Control) != null;
        var abilitySystem = GetAbilitySystem();
        return abilitySystem != null && abilitySystem.IsEnabled(ControlBombAbility.AbilityId);
    }

    private bool IsRubberEnabled()
    {
        var abilitySystem = GetAbilitySystem();
        return abilitySystem != null && abilitySystem.IsEnabled(RubberBombAbility.AbilityId);
    }

    private bool IsFullFireEnabled()
    {
        var abilitySystem = GetAbilitySystem();
        return abilitySystem != null && abilitySystem.IsEnabled(FullFireAbility.AbilityId);
    }

    /// <summary>
    /// Retorna o raio de explosão efetivo que esta bomba usará ao detonar,
    /// considerando PowerBomb, FullFire e qualquer override explícito.
    /// Espelha exatamente a lógica de TriggerExplosion para que a IA possa
    /// prever o alcance real antes da explosão ocorrer.
    /// </summary>
    /// <summary>
    /// Raio que uma NOVA bomba plantada agora teria (PowerBomb/FullFire inclusos).
    /// Usado pela IA para planejar plantios e fugas com o raio REAL — planejar com
    /// o raio base fazia a IA se acertar com a própria explosão quando tinha FullFire.
    /// </summary>
    public int GetPlannedExplosionRadius()
    {
        if (nextRogue != null)
        {
            int reach = IsFullFireEnabled() ? PlayerPersistentStats.MaxExplosionRadius : Mathf.Max(1, explosionRadius);
            return nextRogue.Has(RogueBombs.Kind.Power) ? Mathf.Max(reach, RogueBombs.PowerReach(nextRogue.Level(RogueBombs.Kind.Power))) : reach;
        }

        if (CanUsePowerBombNow())
            return Mathf.Max(1, powerBombRadius);

        return IsFullFireEnabled()
            ? PlayerPersistentStats.MaxExplosionRadius
            : Mathf.Max(1, explosionRadius);
    }

    public int GetPredictedBlastRadius(Bomb bomb)
    {
        if (bomb != null && bomb.ExplosionRadiusOverride > 0)
            return bomb.ExplosionRadiusOverride;

        if (bomb != null && bomb.IsPowerBomb)
            return Mathf.Max(1, powerBombRadius);

        return IsFullFireEnabled()
            ? PlayerPersistentStats.MaxExplosionRadius
            : explosionRadius;
    }

    private bool IsMagnetBombEnabled()
    {
        var abilitySystem = GetAbilitySystem();
        return abilitySystem != null && abilitySystem.IsEnabled(MagnetBombAbility.AbilityId);
    }

    private Tilemap GetSnapTilemapForGround()
    {
        return groundTiles != null ? groundTiles : stageBoundsTiles;
    }

    private Vector2 SnapToTileCenter(Tilemap tm, Vector2 worldPos, out Vector3Int cell, out Vector2 center)
    {
        if (tm == null)
        {
            cell = default;
            center = new Vector2(Mathf.Round(worldPos.x), Mathf.Round(worldPos.y));
            return center;
        }

        cell = tm.WorldToCell(worldPos);
        Vector3 c = tm.GetCellCenterWorld(cell);
        center = new Vector2(c.x, c.y);
        return center;
    }

    private Vector2 SnapToTileCenter(Tilemap tm, Vector2 worldPos)
    {
        return SnapToTileCenter(tm, worldPos, out _, out _);
    }

    private bool TryGetAnyBombColliderAt(Vector2 position, float size, out Collider2D bombCol)
    {
        EnsureQueryCaches();

        if (bombMask == 0)
        {
            bombCol = null;
            return false;
        }

        int count = Physics2D.OverlapBox(position, Vector2.one * size, 0f, bombContactFilter, _bombOverlapBuffer);

        for (int i = 0; i < count; i++)
        {
            var c = _bombOverlapBuffer[i];
            _bombOverlapBuffer[i] = null;

            if (c == null)
                continue;

            bombCol = c;
            return true;
        }

        bombCol = null;
        return false;
    }

    private bool TileHasBomb(Vector2 position)
    {
        return TryGetAnyBombColliderAt(position, 0.6f, out _);
    }

    private bool HasActiveExplosionAt(Vector2 position)
    {
        EnsureQueryCaches();

        if (explosionMask == 0)
            return false;

        var hit = Physics2D.OverlapBox(
            position,
            Vector2.one * 0.6f,
            0f,
            explosionMask
        );

        return hit != null;
    }

    private void ExplodeAnyBombAt(Vector2 position)
    {
        EnsureQueryCaches();

        if (bombMask == 0)
            return;

        int count = Physics2D.OverlapBox(position, Vector2.one * 0.6f, 0f, bombContactFilter, _bombOverlapBuffer);
        if (count <= 0)
            return;

        for (int i = 0; i < count; i++)
        {
            var hit = _bombOverlapBuffer[i];
            _bombOverlapBuffer[i] = null;

            if (hit == null)
                continue;

            GameObject bombGo = hit.attachedRigidbody != null
                ? hit.attachedRigidbody.gameObject
                : hit.gameObject;

            if (bombGo == null)
                continue;

            ExplodeBomb(bombGo);
        }
    }

    private readonly List<Collider2D> explosionBarrierHits = new();

    // Battle arena geysers let the fire through, so nobody is safe while charging on one.
    // They still refuse bombs and items, and campaign geysers keep stopping the fire.
    private bool HasIndestructibleAt(Vector2 worldPos, bool forFire = false)
    {
        if (GeyserLauncherBootstrap.MayHaveExplosionBarriers)
        {
            var filter = new ContactFilter2D { useTriggers = true, useLayerMask = false };
            Physics2D.OverlapPoint(worldPos, filter, explosionBarrierHits);
            foreach (var hit in explosionBarrierHits)
                if (hit != null && hit.GetComponentInParent<GeyserLauncherBootstrap>() is { } geyser && geyser &&
                    !(forFire && geyser.TryGetComponent(out SpringLauncher launcher) && launcher.InArena))
                    return true;
        }

        if (stageBoundsTiles == null)
            return false;

        Vector3Int cell = stageBoundsTiles.WorldToCell(worldPos);
        return stageBoundsTiles.GetTile(cell) != null;
    }

    private bool HasWaterAt(Vector2 worldPos)
    {
        if (waterTiles == null)
        {
            ResolveTilemaps();
            if (waterTiles == null)
                return false;
        }

        Vector3Int cell = waterTiles.WorldToCell(worldPos);
        return waterTiles.GetTile(cell) != null;
    }

    private bool HasHoleAt(Vector2 worldPos)
    {
        if (holeTiles == null)
        {
            ResolveTilemaps();
            if (holeTiles == null)
                return false;
        }

        Vector3Int cell = holeTiles.WorldToCell(worldPos);
        return holeTiles.GetTile(cell) != null;
    }

    private bool HasDestructibleAt(Vector2 worldPos)
    {
        if (destructibleTiles == null)
            return false;

        Vector3Int cell = destructibleTiles.WorldToCell(worldPos);
        TileBase tile = destructibleTiles.GetTile(cell);
        if (tile == null)
            return false;

        ResolveDestructibleTileResolver();
        if (destructibleTileResolver != null &&
            !destructibleTileResolver.IsRegisteredDestructibleTile(tile))
            return false;

        return true;
    }

    private bool TryGetDestructibleTileAt(Vector2 worldPos, out Vector3Int cell, out TileBase tile)
    {
        cell = default;
        tile = null;

        if (destructibleTiles == null)
        {
            return false;
        }

        cell = destructibleTiles.WorldToCell(worldPos);
        tile = destructibleTiles.GetTile(cell);
        if (tile == null)
        {
            return false;
        }

        ResolveDestructibleTileResolver();
        if (destructibleTileResolver != null &&
            !destructibleTileResolver.IsRegisteredDestructibleTile(tile))
        {
            tile = null;
            return false;
        }

        return true;
    }

    private bool HasGroundAt(Vector2 worldPos)
    {
        if (groundTiles == null)
            return false;

        Vector3Int cell = groundTiles.WorldToCell(worldPos);
        return groundTiles.GetTile(cell) != null;
    }

    private bool HasDestroyingDestructibleAt(Vector2 worldPos)
    {
        int mask = StageLayerMask;

        Collider2D hit = Physics2D.OverlapBox(
            worldPos,
            Vector2.one * 0.6f,
            0f,
            mask
        );

        if (hit == null)
            return false;

        Destructible destructible = hit.GetComponent<Destructible>();
        return destructible != null;
    }

    private bool TryHandleActiveDestructibleHitByExplosion(
        Vector2 worldPos,
        BombExplosion.ExplosionPart explosionPart = BombExplosion.ExplosionPart.Middle)
    {
        int mask = StageLayerMask;

        Collider2D hit = Physics2D.OverlapBox(
            worldPos,
            Vector2.one * 0.6f,
            0f,
            mask
        );

        if (hit == null)
            return false;

        CoreMechanismsDestructible coreMechanisms = hit.GetComponent<CoreMechanismsDestructible>();
        if (coreMechanisms == null)
            coreMechanisms = hit.GetComponentInParent<CoreMechanismsDestructible>();

        if (coreMechanisms == null)
        {
            IExplosionDestructible explosionDestructible = hit.GetComponent<IExplosionDestructible>();
            if (explosionDestructible == null)
                explosionDestructible = hit.GetComponentInParent<IExplosionDestructible>();

            return explosionDestructible != null && explosionDestructible.TryDestroyByExplosion(explosionPart);
        }

        coreMechanisms.PlayDeath();
        return true;
    }

    public bool CanSpawnTileEffectAt(Vector2 worldPos)
    {
        if (!HasGroundAt(worldPos))
            return false;

        if (HasIndestructibleAt(worldPos))
            return false;

        return true;
    }

    private bool CanPlaceBombAt(Vector2 worldPos)
    {
        if (BattleMode7PortalController.BlocksBombPlanting(worldPos))
            return false;

        if (!HasGroundAt(worldPos))
            return false;

        if (HasIndestructibleAt(worldPos))
            return false;

        if (HasWaterAt(worldPos))
            return false;

        if (HasHoleAt(worldPos))
            return false;

        return true;
    }

    public void ApplyTemporarySkullBombFuseMultiplier(float multiplier, float durationSeconds)
    {
        skullBombFuseMultiplier = Mathf.Max(0.01f, multiplier);
        skullBombFuseMultiplierUntil = Time.time + Mathf.Max(0.01f, durationSeconds);
    }

    public void ApplyTemporarySkullExplosionRadiusOverride(int radius, float durationSeconds)
    {
        skullExplosionRadiusOverride = Mathf.Max(1, radius);
        skullExplosionRadiusOverrideUntil = Time.time + Mathf.Max(0.01f, durationSeconds);
    }

    public void ApplyTemporarySkullBombPlacementBlock(float durationSeconds)
    {
        skullBombPlacementBlockedUntil = Time.time + Mathf.Max(0.01f, durationSeconds);
    }

    public void ClearTemporarySkullBombModifiers()
    {
        skullBombFuseMultiplier = 1f;
        skullBombFuseMultiplierUntil = 0f;
        skullExplosionRadiusOverride = 0;
        skullExplosionRadiusOverrideUntil = 0f;
        skullBombPlacementBlockedUntil = 0f;
    }

    bool IsSkullBombPlacementBlocked()
    {
        return Time.time < skullBombPlacementBlockedUntil;
    }

    float GetSkullModifiedBombFuseTime(float baseFuseSeconds)
    {
        if (Time.time >= skullBombFuseMultiplierUntil)
            return baseFuseSeconds;

        return baseFuseSeconds * skullBombFuseMultiplier;
    }

    int GetSkullExplosionRadiusOverride()
    {
        if (Time.time >= skullExplosionRadiusOverrideUntil)
            return 0;

        return skullExplosionRadiusOverride;
    }

    private Vector2 _netPlacementOverridePos;
    private bool _netPlacementPending;

    public void SetNetworkedPlacementOverride(Vector2 worldPos)
    {
        _netPlacementOverridePos = worldPos;
        _netPlacementPending = (worldPos - (Vector2)transform.position).sqrMagnitude <= 1f;
    }

    bool TryConsumePlacementOrigin(out Vector2? origin)
    {
        origin = null;
        if (!TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerInput>(out var remote) || !remote.isServer ||
            remote.connectionToClient == null || remote.connectionToClient == Mirror.NetworkServer.localConnection) return true;
        if (!_netPlacementPending) return false;
        _netPlacementPending = false;
        ResolveTilemaps();
        origin = SnapToTileCenter(GetSnapTilemapForGround(), _netPlacementOverridePos);
        return true;
    }

    private void CaptureExplosionRadiusAtPlanting(Bomb bombComponent)
    {
        if (bombComponent == null)
            return;

        int skullRadiusOverride = GetSkullExplosionRadiusOverride();
        bombComponent.ExplosionRadiusOverride = skullRadiusOverride > 0
            ? skullRadiusOverride
            : GetPlannedExplosionRadius();
    }

    // ----- Roguelike mode -----

    RogueBombs.Charge nextRogue, twinOf;

    // Called once the bomb is complete and before the other peers hear of it.
    void PrepareRogueBomb(Bomb bomb)
    {
        if (!RogueRun.Active) return;
        bomb.SetFuseSeconds(RogueCombat.Fuse(playerId, bomb.FuseSeconds));
        if (nextRogue == null) return;
        bomb.Rogue = nextRogue;
        bomb.IsCherryBomb = nextRogue.Has(RogueBombs.Kind.Cherry); // Also when a fused one has the body of its other half.
        bomb.IsExtra = twinOf != null;
        if (bomb.TryGetComponent<MagnetBomb>(out var magnet)) magnet.SetReach(RogueBombs.MagnetReach(nextRogue.Level(RogueBombs.Kind.Magnet)));
        if (bomb.TryGetComponent<SearchBomb>(out var search)) search.SetPower(RogueBombs.SearchReach(nextRogue.Level(RogueBombs.Kind.Search)), RogueBombs.SearchSpeed(nextRogue.Level(RogueBombs.Kind.Search), nextRogue.Fused));
        RogueBombs.Dress(bomb, nextRogue.Look);
    }

    bool HasRogueBombOut(RogueBombs.Kind kind)
    {
        foreach (var bomb in Bomb.ActiveBombs)
            if (bomb && !bomb.HasExploded && bomb.Owner == this && bomb.Rogue != null && bomb.Rogue.first == kind) return true;
        return false;
    }

    internal void LeaveRogueTwin(Bomb bomb, Vector2 place)
    {
        if (!bomb.Rogue.Fused || bomb.IsExtra || !Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        var charge = bomb.Rogue;
        twinOf = new RogueBombs.Charge { first = charge.first, second = charge.second, Fused = true, levels = charge.levels, player = charge.player };
        try
        {
            TryPlaceBombAtIgnoringInputLock(place, out _, consumeBomb: false, playSfx: false, trackOwnerBombTraversal: false);
        }
        finally { twinOf = null; }
    }

    // A bomb of a run that goes on: the same powers and what was left of its fuse.
    internal bool ReturnRogueBomb(RogueSnapshot.Charge kept)
    {
        if (!kept.rogue) twinOf = null;
        else
        {
            twinOf = new RogueBombs.Charge { first = (RogueBombs.Kind)kept.first, second = (RogueBombs.Kind)kept.second, Fused = kept.fused, player = playerId };
            for (int i = 0; i < Mathf.Min(kept.levels.Length, twinOf.levels.Length); i++) twinOf.levels[i] = kept.levels[i];
        }
        GameObject placed;
        try
        {
            if (!TryPlaceBombAtIgnoringInputLock(kept.place, out placed, consumeBomb: !kept.extra, playSfx: false,
                trackOwnerBombTraversal: ((Vector2)transform.position - kept.place).sqrMagnitude < 1f)) return false;
        }
        finally { twinOf = null; }
        if (!placed || !placed.TryGetComponent<Bomb>(out var bomb)) return false;
        bomb.IsExtra = kept.extra;
        if (kept.rogue && bomb.Rogue is { blast: { } blast }) (blast.crit, blast.solo) = (kept.crit, kept.solo);
        if (kept.fuse > 0f) bomb.SetFuseSeconds(kept.fuse);
        return true;
    }

    // The button only wakes the bomb up. It blinks for a moment and then goes off.
    IEnumerator ArmRogueBomb(Bomb bomb)
    {
        bomb.Rogue.arming = true;
        RogueBombs.Dress(bomb, bomb.Rogue.Look);
        yield return new WaitForSeconds(RogueBombs.ControlDelay(bomb.Rogue.Level(RogueBombs.Kind.Control)));
        while (bomb && !bomb.HasExploded && bomb.IsBeingPunched) yield return null;
        if (bomb && !bomb.HasExploded) ExplodeBomb(bomb.gameObject);
    }

    private GameObject ResolvePlacementPrefab(out bool canUsePowerNow, out bool controlEnabled,
        out bool pierceEnabled, out bool rubberEnabled, out bool shouldMakeBombMagnetic, out bool shouldMakeBombSearch,
        bool assumeActiveBomb = false)
    {
        nextRogue = null;
        if (RogueRun.Active && RogueRun.Player(playerId) is { } build)
        {
            // A twin repeats the bomb that left it. Everything else asks the build of the player.
            nextRogue = twinOf ?? RogueBombs.Next(build, HasRogueBombOut);
            if (assumeActiveBomb && twinOf == null)
            {
                var before = nextRogue.first;
                nextRogue = RogueBombs.Next(build, kind => kind == before || HasRogueBombOut(kind));
            }
            nextRogue.blast = RogueCombat.NewBlast(playerId, !HasAnyAliveBombOwnedByMe());
            canUsePowerNow = nextRogue.Has(RogueBombs.Kind.Power);
            controlEnabled = nextRogue.Has(RogueBombs.Kind.Control);
            pierceEnabled = nextRogue.Has(RogueBombs.Kind.Pierce);
            rubberEnabled = nextRogue.Has(RogueBombs.Kind.Rubber);
            shouldMakeBombMagnetic = nextRogue.Has(RogueBombs.Kind.Magnet);
            shouldMakeBombSearch = nextRogue.Has(RogueBombs.Kind.Search);
            return shouldMakeBombSearch ? searchBombPrefab != null ? searchBombPrefab : Resources.Load<GameObject>("Bombs/SearchBomb")
                : shouldMakeBombMagnetic && magnetBombPrefab != null ? magnetBombPrefab
                : canUsePowerNow && powerBombPrefab != null ? powerBombPrefab
                : controlEnabled && controlBombPrefab != null ? controlBombPrefab
                : pierceEnabled && pierceBombPrefab != null ? pierceBombPrefab
                : rubberEnabled && rubberBombPrefab != null ? rubberBombPrefab
                : nextRogue.Has(RogueBombs.Kind.Cherry) && CherryBombPrefab != null ? CherryBombPrefab : bombPrefab;
        }

        canUsePowerNow = !assumeActiveBomb && CanUsePowerBombNow();

        controlEnabled = !canUsePowerNow && IsControlEnabled();
        pierceEnabled = !canUsePowerNow && !controlEnabled && IsPierceEnabled();
        rubberEnabled = !canUsePowerNow && !controlEnabled && !pierceEnabled && IsRubberEnabled();
        shouldMakeBombMagnetic = IsMagnetBombEnabled() &&
            (specialBombsOnEveryPlacement || (!assumeActiveBomb && !HasAnyAliveBombOwnedByMe()));
        shouldMakeBombSearch = GetCachedComponent(ref cachedAbilitySystem) != null &&
            cachedAbilitySystem.IsEnabled(SearchBombAbility.AbilityId) &&
            (specialBombsOnEveryPlacement || (!assumeActiveBomb && !HasAnyAliveBombOwnedByMe()));

        return
            (shouldMakeBombSearch ? (searchBombPrefab != null ? searchBombPrefab :
                Resources.Load<GameObject>("Bombs/SearchBomb")) : null) ??
            ((shouldMakeBombMagnetic && magnetBombPrefab != null) ? magnetBombPrefab :
            (canUsePowerNow && powerBombPrefab != null) ? powerBombPrefab :
            (controlEnabled && controlBombPrefab != null) ? controlBombPrefab :
            (pierceEnabled && pierceBombPrefab != null) ? pierceBombPrefab :
            (rubberEnabled && rubberBombPrefab != null) ? rubberBombPrefab :
            (IsCherryEnabled() && !canUsePowerNow && !controlEnabled && !pierceEnabled && !rubberEnabled && CherryBombPrefab != null) ? CherryBombPrefab :
            bombPrefab);

    }

    public GameObject GetNetworkPlacementPrefab() => ResolvePlacementPrefab(out _, out _, out _, out _, out _, out _);
    // Subsequent members of a line/pending group already have an active owner
    // bomb. Resolve its appearance without spawning or touching real inventory.
    public GameObject GetNetworkPlacementContinuationPrefab() =>
        ResolvePlacementPrefab(out _, out _, out _, out _, out _, out _, assumeActiveBomb: true);

    public bool NetworkPlacementAllowed => isActiveAndEnabled && bombsRemaining > 0 && !IsSkullBombPlacementBlocked() && !IsRidingTransitionActive() &&
        !GamePauseController.IsPaused && !ClownMaskBoss.BossIntroRunning &&
        !(StageIntroTransition.Instance != null && (StageIntroTransition.Instance.IntroRunning || StageIntroTransition.Instance.EndingRunning)) &&
        GetMovement() != null && !GetMovement().isDead && !GetMovement().IsEndingStage && (!GetMovement().InputLocked || IsDashActive());

    // Read-only geometry for a visual proxy. No fuse, stock or world mutation.
    public bool TryGetNetworkPlacementPosition(out Vector2 position)
    {
        ResolveTilemaps();
        position = SnapToTileCenter(GetSnapTilemapForGround(), transform.position);
        return CanPlaceBombAt(position) && !HasDestructibleAt(position) &&
            (!TileHasBomb(position) || HasActiveExplosionAt(position));
    }

    public bool TryPreviewNetworkPlacementAt(Vector2 worldPosition, out Vector2 position)
    {
        ResolveTilemaps();
        position = SnapToTileCenter(GetSnapTilemapForGround(), worldPosition, out _, out _);
        return CanPlaceBombAt(position) && !TileHasBomb(position) && !HasDestructibleAt(position) && !HasActiveExplosionAt(position);
    }

    // A dedicated client sees flame expiry after the server. Keep a short history of
    // this owner's flame cells for suit chains, without extending their damage colliders.
    readonly Queue<(Vector2 cell, float end)> recentFlames = new();

    public void RecordExpiredSuitFlame(Vector2 cell)
    {
        if (!Assets.Scripts.Netcode.NetSync.IsServer || !TryGetComponent<InvincibleSuitAbility>(out var suit) || !suit.IsEnabled) return;
        TrimExpiredFlames();
        recentFlames.Enqueue((cell, Time.time));
    }

    void TrimExpiredFlames()
    {
        while (recentFlames.Count > 0 && Time.time - recentFlames.Peek().end > 0.10f) recentFlames.Dequeue();
    }

    bool HasRecentSuitFlame(Vector2 position)
    {
        TrimExpiredFlames();
        if (recentFlames.Count == 0 || !TryGetComponent<InvincibleSuitAbility>(out var suit) || !suit.IsEnabled) return false;
        foreach (var flame in recentFlames)
            if ((flame.cell - position).sqrMagnitude < 0.01f) return true;
        return false;
    }

    private void PlaceBomb(Vector2? requestedOrigin = null)
    {
        using var frameTiming = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.BombPlacement);
        if (ClownMaskBoss.BossIntroRunning)
            return;

        if (StageIntroTransition.Instance != null &&
            (StageIntroTransition.Instance.IntroRunning || StageIntroTransition.Instance.EndingRunning))
            return;

        var movement = GetMovement();
        if (movement != null &&
            ((movement.InputLocked && !IsDashActive()) || movement.isDead || movement.IsEndingStage))
            return;

        if (IsRidingTransitionActive())
            return;

        if (GamePauseController.IsPaused)
            return;

        if (IsSkullBombPlacementBlocked())
            return;

        ResolveTilemaps();

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 position = requestedOrigin ?? SnapToTileCenter(snapTm, transform.position);

        if (!CanPlaceBombAt(position))
            return;

        bool explosionAlreadyHere = HasActiveExplosionAt(position) || (requestedOrigin.HasValue && HasRecentSuitFlame(position));

        if (TileHasBomb(position))
        {
            if (!explosionAlreadyHere)
                return;

            ExplodeAnyBombAt(position);
        }

        if (HasDestructibleAt(position))
            return;

        GameObject prefabToUse = ResolvePlacementPrefab(out bool canUsePowerNow, out bool controlEnabled,
            out bool pierceEnabled, out bool rubberEnabled, out bool shouldMakeBombMagnetic, out bool shouldMakeBombSearch);
        if (prefabToUse == null)
            return;

        PlayPlaceBombSfx();

        GameObject bomb = Instantiate(prefabToUse, position, Quaternion.identity);
        lastPlacedBomb = bomb;
        GameplayPerformanceCapture.RecordPlacement(playerId, position, "Normal");
        bombsRemaining--;

        ApplyBaseBombFuse(prefabToUse, bomb);

        if (!bomb.TryGetComponent<Bomb>(out var bombComponent))
            bombComponent = bomb.AddComponent<Bomb>();

        bombComponent.IsPowerBomb = canUsePowerNow;
        bombComponent.IsControlBomb = controlEnabled;
        bombComponent.IsPierceBomb = pierceEnabled;
        bombComponent.IsRubberBomb = rubberEnabled;
        bombComponent.IsCherryBomb = prefabToUse == cherryBombPrefab;
        CaptureExplosionRadiusAtPlanting(bombComponent);

        if (canUsePowerNow)
            TrackNewActivePowerBomb(bomb);

        bombComponent.SetStageBoundsTilemap(stageBoundsTiles);
        bombComponent.SetFuseSeconds(GetSkullModifiedBombFuseTime(bombFuseTime));
        if (shouldMakeBombSearch)
        {
            bombComponent.SetFuseSeconds(GetSkullModifiedBombFuseTime(3f));
            if (!bomb.TryGetComponent<SearchBomb>(out _))
                bomb.AddComponent<SearchBomb>();
        }
        bombComponent.Initialize(this);

        if (shouldMakeBombMagnetic)
        {
            if (!bomb.TryGetComponent<MagnetBomb>(out var magnetBomb) || magnetBomb == null)
                magnetBomb = bomb.AddComponent<MagnetBomb>();

            magnetBomb.SetTargetLayer("Enemy");
        }

        PrepareRogueBomb(bombComponent);

        if (!bomb.TryGetComponent<BombAtGroundTileNotifier>(out var notifier))
            notifier = bomb.AddComponent<BombAtGroundTileNotifier>();

        notifier.Initialize(this);

        TryHandleGroundBombAt(position, bomb);

        if (TryDestroyBombIfOnWater(bomb, position, refund: true))
            return;

        if (TryDestroyBombIfOnHole(bomb, position, refund: true))
            return;

        if (bomb.TryGetComponent<Collider2D>(out var bombCollider))
            bombCollider.isTrigger = true;

        // Online (host): replica a bomba para os clientes. No-op offline.
        Assets.Scripts.Netcode.NetSpawn.Server(bomb);
        if (Assets.Scripts.Netcode.NetSync.IsServer && TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var placementFx) && placementFx.isServer)
            placementFx.ServerConfirmPlacement(bomb);

        if (controlEnabled)
            RegisterBomb(bomb);

        if (explosionAlreadyHere)
        {
            ExplodeBomb(bomb);
            return;
        }

        if (!controlEnabled)
            bombComponent.BeginFuse();

        Vector2 plantDir = GetBombPlantDirection(movement);

        if (bombComponent == null || !bombComponent.IsRevengeBomb)
        {
            movement?.NotifyBombPlanted(bombComponent, plantDir);

            var kickAbility = GetCachedComponent(ref cachedBombKickAbility);
            if (kickAbility != null)
                kickAbility.NotifyBombPlanted(bombComponent, plantDir);
        }
    }

    private bool TryDestroyBombIfOnWater(GameObject bombGo, Vector2 worldPos, bool refund)
    {
        if (bombGo == null)
            return false;

        if (_removedBombs.Contains(bombGo))
            return true;

        if (waterTiles == null)
        {
            ResolveTilemaps();
            if (waterTiles == null)
                return false;
        }

        Vector3Int waterCell = waterTiles.WorldToCell(worldPos);
        TileBase waterTile = waterTiles.GetTile(waterCell);
        if (waterTile == null)
            return false;

        _removedBombs.Add(bombGo);

        Vector3 wc = waterTiles.GetCellCenterWorld(waterCell);
        Vector2 sinkPos = new(Mathf.Round(wc.x), Mathf.Round(wc.y));

        if (bombGo.TryGetComponent<Bomb>(out var bomb) && bomb != null)
        {
            bomb.LockWorldPosition(sinkPos);
            bomb.ForceStopExternalMovementAndSnap(sinkPos);
            bomb.MarkAsExploded();
        }

        if (bombGo.TryGetComponent<Bomb>(out var b) && b != null && b.IsPowerBomb)
            ClearActivePowerBombIfMatches(bombGo);

        PlayWaterDestroySfx();
        UnregisterBomb(bombGo);

        if (refund)
            bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);

        StartSafeCoroutine(WaterSinkAndDestroyRoutine(bombGo, sinkPos));
        return true;
    }

    private bool TryDestroyBombIfOnHole(GameObject bombGo, Vector2 worldPos, bool refund)
    {
        if (bombGo == null)
            return false;

        if (_removedBombs.Contains(bombGo))
            return true;

        if (holeTiles == null)
        {
            ResolveTilemaps();
            if (holeTiles == null)
                return false;
        }

        Vector3Int holeCell = holeTiles.WorldToCell(worldPos);
        TileBase holeTile = holeTiles.GetTile(holeCell);
        if (holeTile == null)
            return false;

        _removedBombs.Add(bombGo);

        Vector3 hc = holeTiles.GetCellCenterWorld(holeCell);
        Vector2 sinkPos = new(Mathf.Round(hc.x), Mathf.Round(hc.y));

        if (bombGo.TryGetComponent<Bomb>(out var bomb) && bomb != null)
        {
            bomb.StopAllCoroutines();
            bomb.LockWorldPosition(sinkPos);
            bomb.ForceStopExternalMovementAndSnap(sinkPos);
        }

        if (bombGo.TryGetComponent<Bomb>(out var b) && b != null && b.IsPowerBomb)
            ClearActivePowerBombIfMatches(bombGo);

        PlayHoleDestroySfx();
        UnregisterBomb(bombGo);

        if (refund)
            bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);

        StartSafeCoroutine(HoleSinkAndDestroyRoutine(bombGo, sinkPos));
        return true;
    }

    private IEnumerator WaterSinkAndDestroyRoutine(GameObject bombGo, Vector2 sinkWorldPos)
    {
        if (bombGo == null)
            yield break;

        var t = bombGo.transform;

        if (bombGo.TryGetComponent<Bomb>(out var bombComp) && bombComp != null)
        {
            bombComp.BeginSinkVisual();
            bombComp.LockWorldPosition(sinkWorldPos);
            bombComp.ForceStopExternalMovementAndSnap(sinkWorldPos);
        }

        if (t != null)
            t.position = new Vector3(sinkWorldPos.x, sinkWorldPos.y, t.position.z);

        if (bombGo.TryGetComponent<Rigidbody2D>(out var rb) && rb != null)
        {
            rb.position = sinkWorldPos;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = false;
            rb.interpolation = RigidbodyInterpolation2D.None;
        }

        Physics2D.SyncTransforms();

        if (bombGo.TryGetComponent<BombAtGroundTileNotifier>(out var notifier) && notifier != null)
            notifier.enabled = false;

        if (bombGo.TryGetComponent<Collider2D>(out var col) && col != null)
            col.enabled = false;

        if (bombGo.TryGetComponent<AnimatedSpriteRenderer>(out var ar) && ar != null)
        {
            ar.SetFrozen(true);
            ar.enabled = true;
        }

        SpriteRenderer[] srs = null;
        Color[] originalColors = null;

        if (waterSinkApplyBlueTint)
        {
            srs = waterSinkTintAffectsChildren
                ? bombGo.GetComponentsInChildren<SpriteRenderer>(true)
                : bombGo.GetComponents<SpriteRenderer>();

            if (srs != null && srs.Length > 0)
            {
                originalColors = new Color[srs.Length];
                for (int i = 0; i < srs.Length; i++)
                {
                    var sr = srs[i];
                    originalColors[i] = sr != null ? sr.color : Color.white;
                }
            }
        }

        Vector3 startScale = t != null ? t.localScale : Vector3.one;

        float elapsed = 0f;

        while (elapsed < waterSinkSeconds)
        {
            if (bombGo == null)
                yield break;

            elapsed += Time.deltaTime;
            float a = Mathf.Clamp01(elapsed / waterSinkSeconds);

            if (t != null)
                t.localScale = Vector3.Lerp(startScale, Vector3.zero, a);

            if (waterSinkApplyBlueTint && srs != null && originalColors != null)
            {
                float alpha = Mathf.Lerp(1f, waterSinkTargetAlpha, a);

                Color target = waterSinkTint;
                target.a = alpha;

                for (int r = 0; r < srs.Length; r++)
                {
                    var sr = srs[r];
                    if (sr == null) continue;

                    sr.color = Color.Lerp(originalColors[r], target, a);
                }
            }

            yield return null;
        }

        if (t != null)
            t.localScale = Vector3.zero;

        if (waterSinkApplyBlueTint && srs != null && originalColors != null)
        {
            for (int r = 0; r < srs.Length; r++)
            {
                var sr = srs[r];
                if (sr == null) continue;

                Color final = waterSinkTint;
                final.a = waterSinkTargetAlpha;
                sr.color = final;
            }
        }

        DisableBombDrivers(bombGo);

        if (bombGo.TryGetComponent<Bomb>(out var bombScript) && bombScript != null)
            bombScript.enabled = false;

        if (bombGo != null)
            Assets.Scripts.Netcode.NetSpawn.Despawn(bombGo);
    }

    private IEnumerator HoleSinkAndDestroyRoutine(GameObject bombGo, Vector2 sinkWorldPos)
    {
        if (bombGo == null)
            yield break;

        var t = bombGo.transform;

        if (bombGo.TryGetComponent<Bomb>(out var bombComp) && bombComp != null)
        {
            bombComp.LockWorldPosition(sinkWorldPos);
            bombComp.ForceStopExternalMovementAndSnap(sinkWorldPos);
        }

        if (t != null)
            t.position = new Vector3(sinkWorldPos.x, sinkWorldPos.y, t.position.z);

        if (bombGo.TryGetComponent<Rigidbody2D>(out var rb) && rb != null)
        {
            rb.position = sinkWorldPos;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = false;
            rb.interpolation = RigidbodyInterpolation2D.None;
        }

        Physics2D.SyncTransforms();

        if (bombGo.TryGetComponent<BombAtGroundTileNotifier>(out var notifier) && notifier != null)
            notifier.enabled = false;

        if (bombGo.TryGetComponent<Collider2D>(out var col) && col != null)
            col.enabled = false;

        if (bombGo.TryGetComponent<AnimatedSpriteRenderer>(out var ar) && ar != null)
        {
            ar.SetFrozen(true);
            ar.enabled = true;
        }

        SpriteRenderer[] srs = null;
        Color[] originalColors = null;

        if (holeSinkApplyBlackTint)
        {
            srs = holeSinkTintAffectsChildren
                ? bombGo.GetComponentsInChildren<SpriteRenderer>(true)
                : bombGo.GetComponents<SpriteRenderer>();

            if (srs != null && srs.Length > 0)
            {
                originalColors = new Color[srs.Length];
                for (int i = 0; i < srs.Length; i++)
                {
                    var sr = srs[i];
                    originalColors[i] = sr != null ? sr.color : Color.white;
                }
            }
        }

        Vector3 startScale = t != null ? t.localScale : Vector3.one;

        float elapsed = 0f;

        while (elapsed < holeSinkSeconds)
        {
            if (bombGo == null)
                yield break;

            elapsed += Time.deltaTime;
            float a = Mathf.Clamp01(elapsed / holeSinkSeconds);

            if (t != null)
                t.localScale = Vector3.Lerp(startScale, Vector3.zero, a);

            if (holeSinkApplyBlackTint && srs != null && originalColors != null)
            {
                for (int r = 0; r < srs.Length; r++)
                {
                    var sr = srs[r];
                    if (sr == null) continue;

                    sr.color = Color.Lerp(originalColors[r], holeSinkTint, a);
                }
            }

            yield return null;
        }

        if (t != null)
            t.localScale = Vector3.zero;

        if (holeSinkApplyBlackTint && srs != null && originalColors != null)
        {
            for (int r = 0; r < srs.Length; r++)
            {
                var sr = srs[r];
                if (sr == null) continue;

                sr.color = holeSinkTint;
            }
        }

        DisableBombDrivers(bombGo);

        if (bombGo.TryGetComponent<Bomb>(out var bombScript) && bombScript != null)
            bombScript.enabled = false;

        if (bombGo != null)
            Destroy(bombGo);
    }

    private void DisableBombDrivers(GameObject bombGo)
    {
        if (bombGo == null)
            return;

        if (bombGo.TryGetComponent<BombAtGroundTileNotifier>(out var notifier) && notifier != null)
            notifier.enabled = false;

        if (bombGo.TryGetComponent<AnimatedSpriteRenderer>(out var anim) && anim != null)
            anim.enabled = false;
    }

    public void ExplodeBomb(GameObject bomb)
    {
        using var frameTiming = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.BombExplosion);
        if (bomb == null)
            return;

        if (_removedBombs.Contains(bomb))
            return;

        bomb.TryGetComponent<Bomb>(out var bombComp);

        if (bombComp != null && bombComp.IsPowerBomb)
            ClearActivePowerBombIfMatches(bomb);

        BombController realOwner = bombComp != null ? bombComp.Owner : null;
        if (realOwner != null && realOwner != this)
        {
            realOwner.ExplodeBomb(bomb);
            return;
        }

        if (bombComp != null && bombComp.IsControlBomb && bombComp.IsBeingPunched)
            return;

        UnregisterBomb(bomb);

        Vector2 logicalPos = bombComp != null
            ? bombComp.GetLogicalPosition()
            : (Vector2)bomb.transform.position;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 snapped = SnapToTileCenter(snapTm, logicalPos, out _, out _);

        bomb.transform.position = snapped;

        if (bomb.TryGetComponent<Rigidbody2D>(out var rb))
            rb.position = snapped;

        if (bombComp != null)
        {
            if (bombComp.HasExploded)
                return;

            bombComp.MarkAsExploded();
            bombComp.ForceSetLogicalPosition(snapped);
        }

        int effectiveRadius;

        if (bombComp != null && bombComp.ExplosionRadiusOverride > 0)
            effectiveRadius = bombComp.ExplosionRadiusOverride;
        else if (bombComp != null && bombComp.IsPowerBomb)
            effectiveRadius = Mathf.Max(1, powerBombRadius);
        else
            effectiveRadius = IsFullFireEnabled()
                ? PlayerPersistentStats.MaxExplosionRadius
                : explosionRadius;

        bool pierce = bombComp != null && bombComp.IsPierceBomb;
        if (bombComp != null && bombComp.Rogue != null)
        {
            bombComp.Rogue.blast.origin = snapped;
            bombComp.Rogue.blast.moved = bombComp.WasMovedByKickOrPunch;
            CountLine(bombComp);
        }

        TryApplyGroundExplosionModifiers(snapped, ref effectiveRadius, ref pierce);

        BombDetonating?.Invoke(snapped, effectiveRadius);

        HideBombVisuals(bomb);

        if (bomb.TryGetComponent<AudioSource>(out var explosionAudio))
        {
            if (currentExplosionAudio != null && currentExplosionAudio.isPlaying)
                currentExplosionAudio.Stop();

            currentExplosionAudio = explosionAudio;
            PlayExplosionSfx(currentExplosionAudio, effectiveRadius, pierce, bombComp != null && bombComp.IsCherryBomb);
        }

        TryHandleGroundExplosionHit(snapped);

        ResolveExplosionPrefab();
        if (explosionPrefab == null)
        {
            if (Assets.Scripts.Netcode.NetSync.IsOnline)
                Assets.Scripts.Netcode.NetSpawn.Despawn(bomb);
            else
                Destroy(bomb);
            bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);
            return;
        }

        int bombSpotlightId = AllocateSpotlightBaseId();

        // Online (host): coletar as células visuais desta explosão para replicar.
        _netFxCollector = Assets.Scripts.Netcode.NetSync.IsServer
            ? new System.Collections.Generic.List<Assets.Scripts.Netcode.ExplosionFx>(32)
            : null;
        _netDestroyedCells = Assets.Scripts.Netcode.NetSync.IsServer
            ? new System.Collections.Generic.List<Vector3Int>(16)
            : null;

        SpawnExplosionVisual(
            snapped,
            BombExplosion.ExplosionPart.Start,
            Vector2.zero,
            snapped,
            bombComp);
        TryHandleActiveDestructibleHitByExplosion(snapped, BombExplosion.ExplosionPart.Start);

        ExplosionLineResult up = ExplodeAndCollect(snapped, Vector2.up, effectiveRadius, pierce, bombComp);
        ExplosionLineResult down = ExplodeAndCollect(snapped, Vector2.down, effectiveRadius, pierce, bombComp);
        ExplosionLineResult left = ExplodeAndCollect(snapped, Vector2.left, effectiveRadius, pierce, bombComp);
        ExplosionLineResult right = ExplodeAndCollect(snapped, Vector2.right, effectiveRadius, pierce, bombComp);

        RegisterBlackoutSpotlightsForExplosion(
            bombSpotlightId,
            snapped,
            up,
            down,
            left,
            right);

        float spotlightDuration = Mathf.Max(0.01f, BlastSeconds(bombComp));
        StartSafeCoroutine(AnimateBlackoutSpotlights(bombSpotlightId, spotlightDuration));

        float destroyDelay = 0.1f;

        AudioClip destroyDelaySfx = GetExplosionSfx(effectiveRadius, pierce, bombComp != null && bombComp.IsCherryBomb);
        if (destroyDelaySfx != null)
        {
            destroyDelay = destroyDelaySfx.length;
        }
        else if (explosionAudio != null && explosionAudio.clip != null)
        {
            destroyDelay = explosionAudio.clip.length;
        }

        // Online (host): envia o visual coletado + as células destruídas.
        if ((_netFxCollector != null && _netFxCollector.Count > 0) ||
            (_netDestroyedCells != null && _netDestroyedCells.Count > 0))
        {
            if (TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx))
            {
                if (_netFxCollector != null && _netFxCollector.Count > 0)
                    fx.ServerEmit(snapped, _netFxCollector.ToArray(), pierce, BlastSeconds(bombComp), bombComp != null && bombComp.IsCherryBomb);
                if (_netDestroyedCells != null && _netDestroyedCells.Count > 0)
                    fx.ServerEmitDestroyed(_netDestroyedCells.ToArray());
            }
        }
        _netFxCollector = null;
        _netDestroyedCells = null;

        // Online: HideBombVisuals já ocultou a bomba; despawn imediato replica
        // o sumiço. Offline mantém o delay para o SFX tocar da própria bomba.
        if (Assets.Scripts.Netcode.NetSync.IsOnline)
            Assets.Scripts.Netcode.NetSpawn.Despawn(bomb);
        else
            Destroy(bomb, destroyDelay);
        if (bombComp == null || !bombComp.IsExtra) bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);
        ExplodeLineOf(bombComp);
    }

    // Bombs of one line go off in the same moment, so no fire runs from one to the next. In a run they still count as a chain:
    // from the bomb closest to the player to the farthest one, after whatever set off the line.
    void CountLine(Bomb first)
    {
        if (first.LineCounted || first.Line is not { Count: > 1 } line) return;
        var together = line.FindAll(bomb => bomb && bomb.Rogue != null && (bomb == first || bomb.GoesOffWithLine));
        if (together.Count < 2) return;
        int before = 0;
        foreach (var bomb in together)
        {
            bomb.LineCounted = true;
            before = Mathf.Max(before, bomb.Rogue.blast.chain);
        }
        var order = RogueCombat.ChainOrder(together.ConvertAll(bomb => bomb.GetLogicalPosition()), transform.position);
        for (int i = 0; i < order.Count; i++) together[order[i]].Rogue.blast.chain = before + i;
        RogueRun.State.tally.chain = Mathf.Max(RogueRun.State.tally.chain, before + order.Count);
    }

    // Line Bomb and Purple Louie: the whole line in the same moment, also when somebody presses the button of a control bomb.
    void ExplodeLineOf(Bomb first)
    {
        if (first == null || first.Line is not { } line) return;
        first.LeaveLine();
        foreach (var bomb in line.ToArray())
        {
            if (!bomb || bomb.HasExploded) continue;
            if (!bomb.GoesOffWithLine) { bomb.LeaveLine(); continue; }
            if (bomb.IsBeingKicked) bomb.ForceStopExternalMovementAndSnap(bomb.GetLogicalPosition());
            ExplodeBomb(bomb.gameObject);
        }
    }

    /// <summary>
    /// Called when one of this player's bombs starts its fuse. Pays the first-use costs of
    /// its blast while the fuse burns instead of in the detonation frame: the explosion
    /// pool grows a few instances a frame and the blast sound is decoded now.
    /// </summary>
    internal void PrepareForBlast(Bomb bomb)
    {
        ResolveExplosionPrefab();
        if (explosionPrefab == null)
            return;

        int parts = 0;
        foreach (Bomb armed in Bomb.ActiveBombs)
        {
            if (armed == null || armed.HasExploded)
                continue;
            BombController owner = armed.Owner != null ? armed.Owner : this;
            // Start plus four arms, each tile a visual or a damage-only hitbox.
            parts += 1 + 4 * Mathf.Max(1, owner.GetPredictedBlastRadius(armed));
        }
        BombExplosion.ReserveWhileFusing(explosionPrefab, Mathf.Min(parts, MaxReservedExplosionParts));

        if (bomb == null)
            return;
        AudioClip clip = GetExplosionSfx(GetPredictedBlastRadius(bomb), bomb.IsPierceBomb, bomb.IsCherryBomb);
        if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
            clip.LoadAudioData();
    }

    private const int MaxReservedExplosionParts = 200;

    private void PreloadExplosionSfx()
    {
        if (explosionSfxPreloaded)
            return;

        cachedDefaultExplosionSfx = LoadExplosionSfxSet(DefaultExplosionSfxResourcesPath, "Explosion", "Exposion");
        cachedPierceExplosionSfx = LoadExplosionSfxSet(PierceExplosionSfxResourcesPath, "PierceExplosion", "PierceExposion");
        cachedCherryExplosionSfx = LoadExplosionSfxSet(CherryExplosionSfxResourcesPath, "CherryExplosion", "CherryExplosion");
        explosionSfxPreloaded = true;
    }

    private static AudioClip[] LoadExplosionSfxSet(string resourcesPath, string clipNamePrefix, string fallbackClipNamePrefix)
    {
        AudioClip[] clips = new AudioClip[ExplosionSfxRadiusCount];
        for (int i = 0; i < clips.Length; i++)
        {
            int radius = i + 1;
            clips[i] = Resources.Load<AudioClip>($"{resourcesPath}/{clipNamePrefix}{radius}");
            if (clips[i] == null && !string.Equals(clipNamePrefix, fallbackClipNamePrefix, System.StringComparison.Ordinal))
                clips[i] = Resources.Load<AudioClip>($"{resourcesPath}/{fallbackClipNamePrefix}{radius}");
        }

        return clips;
    }

    private AudioClip GetExplosionSfx(int radius, bool pierce, bool cherry = false)
    {
        PreloadExplosionSfx();

        AudioClip[] sfxSet = cherry ? cachedCherryExplosionSfx : pierce ? cachedPierceExplosionSfx : cachedDefaultExplosionSfx;
        AudioClip clip = GetExplosionSfxFromSet(sfxSet, radius);
        if (clip != null)
            return clip;

        if (!pierce)
            return GetExplosionSfxFromSet(explosionSfxByRadius, radius);

        return null;
    }

    private static AudioClip GetExplosionSfxFromSet(AudioClip[] sfxSet, int radius)
    {
        if (sfxSet == null || sfxSet.Length == 0)
            return null;

        int index = Mathf.Clamp(radius - 1, 0, sfxSet.Length - 1);
        return sfxSet[index];
    }

    private void TryHandleItemHitByExplosion(Collider2D itemHit, Vector2 direction, Bomb sourceBomb = null)
    {
        if (itemHit == null)
            return;

        var item = itemHit.GetComponent<ItemPickup>() ?? itemHit.GetComponentInParent<ItemPickup>();
        if (item == null)
            return;

        if (item.TryBounceSkull(direction, 1f, itemHit, BlastSeconds(sourceBomb) + 0.05f))
            return;

        item.DestroyWithExplosionAnimation();
    }

    private ExplosionLineResult ExplodeAndCollect(Vector2 origin, Vector2 direction, int length, bool pierce, Bomb sourceBomb)
    {
        ExplosionLineResult result = new()
        {
            Reach = 0,
            Explosions = new List<(Vector2 position, BombExplosion.ExplosionPart part)>(length)
        };
        // How many blocks the fire still goes through.
        int through = !pierce ? 0 : sourceBomb != null && sourceBomb.Rogue != null ? RogueBombs.PierceBlocks(sourceBomb.Rogue.Level(RogueBombs.Kind.Pierce), sourceBomb.Rogue.Fused) : int.MaxValue;

        if (length <= 0)
            return result;

        Vector2 position = origin;
        Tilemap snapTm = GetSnapTilemapForGround();

        for (int i = 0; i < length; i++)
        {
            Vector2 nextPosition;
            if (!StageAssets.Stage32Room1VerticalWrap.TryWrapExplosionStep(
                    position,
                    direction,
                    out nextPosition))
            {
                nextPosition = position + direction;
                nextPosition = SnapToTileCenter(snapTm, nextPosition);
            }

            if (HasBlockingExplosionPartAt(nextPosition))
                break;

            position = nextPosition;

            bool isMaxRangeTile = i == length - 1;

            if (HasWaterAt(position))
                break;

            if (HasHoleAt(position))
                break;

            if (HasIndestructibleAt(position, forFire: true))
            {
                bool passThrough = TryHandleIndestructibleTileHit(position, origin);

                if (passThrough)
                {
                    BombExplosion.ExplosionPart passThroughPart =
                        isMaxRangeTile
                            ? BombExplosion.ExplosionPart.End
                            : BombExplosion.ExplosionPart.Middle;

                    result.Explosions.Add((position, passThroughPart));
                    result.Reach = Mathf.Max(result.Reach, i + 1);
                    continue;
                }

                result.IndestructibleStopDistance = i + 1;
                break;
            }

            if (YellowLouieKickAbility.TryHandleMovingDestructibleExplosion(
                    this,
                    position,
                    pierce,
                    out bool movingDestructibleBlocksExplosion))
            {
                SpawnExplosionDamageHitbox(position, origin, sourceBomb);
                result.Reach = Mathf.Max(result.Reach, i + 1);

                if (movingDestructibleBlocksExplosion)
                    break;

                continue;
            }

            var itemHit = Physics2D.OverlapBox(position, Vector2.one * 0.5f, 0f, itemLayerMask);
            if (itemHit != null)
            {
                TryHandleItemHitByExplosion(itemHit, direction, sourceBomb);

                if (pierce)
                {
                    result.Explosions.Add((position, BombExplosion.ExplosionPart.Middle));
                    result.Reach = Mathf.Max(result.Reach, i + 1);
                    continue;
                }

                break;
            }

            if (TryGetDestructibleTileAt(position, out var cell, out var tile))
            {
                SpawnExplosionDamageHitbox(position, origin, sourceBomb);
                result.Reach = Mathf.Max(result.Reach, i + 1);

                bool handled = TryHandleDestructibleTileEffect(position, cell, tile);

                if (!handled)
                    ClearDestructibleForEffect(position);

                if (through-- <= 0)
                    break;

                continue;
            }

            if (HasDestroyingDestructibleAt(position))
            {
                TryHandleActiveDestructibleHitByExplosion(position);
                SpawnExplosionDamageHitbox(position, origin, sourceBomb);
                result.Reach = Mathf.Max(result.Reach, i + 1);

                if (!pierce)
                    break;

                continue;
            }

            if (TryGetAnyBombColliderAt(position, 0.6f, out var bombHit))
            {
                GameObject otherBombGo = bombHit.attachedRigidbody != null
                    ? bombHit.attachedRigidbody.gameObject
                    : bombHit.gameObject;

                if (otherBombGo != null)
                {
                    LogBombChainRuntime(
                        "HIT",
                        otherBombGo,
                        position,
                        $"origin:{FormatBombChainTile(origin)} dir:{direction} sourceOwner:P{playerId}");

                    if (sourceBomb != null && sourceBomb.Rogue != null && otherBombGo.TryGetComponent<Bomb>(out var linked) && linked.Rogue != null && !linked.HasExploded && !linked.LineCounted)
                    {
                        linked.Rogue.blast.chain = Mathf.Max(linked.Rogue.blast.chain, sourceBomb.Rogue.blast.chain + 1);
                        RogueRun.State.tally.chain = Mathf.Max(RogueRun.State.tally.chain, linked.Rogue.blast.chain + 1);
                    }

                    if (otherBombGo.TryGetComponent<Bomb>(out var otherBomb) && otherBomb != null && otherBomb.Owner != null)
                        otherBomb.Owner.ExplodeBombChained(otherBombGo, position);
                    else
                        ExplodeBombChained(otherBombGo, position);

                    _removedBombs.Remove(otherBombGo);
                }

                break;
            }

            BombExplosion.ExplosionPart defaultPart =
                isMaxRangeTile
                    ? BombExplosion.ExplosionPart.End
                    : BombExplosion.ExplosionPart.Middle;

            result.Explosions.Add((position, defaultPart));
            result.Reach = Mathf.Max(result.Reach, i + 1);
        }

        for (int i = 0; i < result.Explosions.Count; i++)
        {
            Vector2 p = result.Explosions[i].position;
            BombExplosion.ExplosionPart part = result.Explosions[i].part;

            TryHandleGroundExplosionHit(p);

            SpawnExplosionVisual(p, part, direction, origin, sourceBomb);
        }

        return result;
    }

    private void LogBombChainRuntime(string key, GameObject bomb, Vector2 worldPosition, string detail)
    {
        if (!EnableBombChainRuntimeDiagnostics)
            return;

        string bombName = bomb != null ? bomb.name : "null";
        Debug.Log(
            $"[BombChainRuntime][P{playerId}] frame:{Time.frameCount} t:{Time.time:F2} " +
            $"key:{key} tile:{FormatBombChainTile(worldPosition)} world:{worldPosition} " +
            $"bomb:{bombName} {detail}");
    }

    private string FormatBombChainTile(Vector2 worldPosition)
    {
        Tilemap tilemap = GetSnapTilemapForGround();
        if (tilemap == null)
            return $"({Mathf.RoundToInt(worldPosition.x)}, {Mathf.RoundToInt(worldPosition.y)})";

        Vector3Int cell = tilemap.WorldToCell(worldPosition);
        Vector3 center = tilemap.GetCellCenterWorld(cell);
        return $"({Mathf.RoundToInt(center.x)}, {Mathf.RoundToInt(center.y)})";
    }

    public void ExplodeBombChained(GameObject bomb)
    {
        ExplodeBombChained(bomb, null);
    }

    public void ExplodeBombChained(GameObject bomb, Vector2 chainHitWorldPosition)
    {
        ExplodeBombChained(bomb, (Vector2?)chainHitWorldPosition);
    }

    private void ExplodeBombChained(GameObject bomb, Vector2? chainHitWorldPosition)
    {
        if (bomb == null)
            return;

        if (_removedBombs.Contains(bomb))
        {
            LogBombChainRuntime(
                "SKIP_REMOVED",
                bomb,
                chainHitWorldPosition ?? bomb.transform.position,
                $"owner:P{playerId}");
            return;
        }

        Bomb bombComp = null;
        bomb.TryGetComponent(out bombComp);

        if (bombComp != null && bombComp.HasExploded)
        {
            LogBombChainRuntime(
                "SKIP_EXPLODED",
                bomb,
                chainHitWorldPosition ?? bomb.transform.position,
                $"owner:P{playerId}");
            return;
        }

        if (!scheduledChainBombs.Add(bomb))
        {
            LogBombChainRuntime(
                "SKIP_ALREADY_SCHEDULED",
                bomb,
                chainHitWorldPosition ?? bomb.transform.position,
                $"owner:P{playerId}");
            return;
        }

        if (chainHitWorldPosition.HasValue && bombComp != null && bombComp.IsBeingKicked)
        {
            Tilemap snapTm = GetSnapTilemapForGround();
            scheduledChainBombSnapPositions[bomb] = SnapToTileCenter(snapTm, chainHitWorldPosition.Value);
        }

        // Each hit already follows its source explosion. Simultaneous hits share one step.
        float delay = Mathf.Max(0f, chainBombDelaySeconds);
        if (bombComp != null)
            delay = Mathf.Max(delay, bombComp.chainStepDelay);

        LogBombChainRuntime(
            "SCHEDULE",
            bomb,
            chainHitWorldPosition ?? bomb.transform.position,
            $"delay:{delay:F2}s owner:P{playerId}");

        StartSafeCoroutine(ExplodeBombAfterDelay(bomb, delay));
    }

    private IEnumerator ExplodeBombAfterDelay(GameObject bomb, float delay)
    {
        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        scheduledChainBombs.Remove(bomb);
        bool hasSnapPosition = scheduledChainBombSnapPositions.TryGetValue(bomb, out var snapPosition);
        scheduledChainBombSnapPositions.Remove(bomb);

        if (bomb == null)
            yield break;

        if (_removedBombs.Contains(bomb))
            yield break;

        if (bomb.TryGetComponent<Bomb>(out var bombComp))
        {
            if (bombComp.HasExploded)
                yield break;

            if (bombComp.IsBeingKicked && hasSnapPosition)
                bombComp.ForceStopExternalMovementAndSnap(snapPosition);
        }

        ExplodeBomb(bomb);
    }

    private void Explode(Vector2 origin, Vector2 direction, int length, bool pierce)
    {
        if (length <= 0)
            return;

        List<(Vector2 position, BombExplosion.ExplosionPart part)> explosionsToSpawn = new(length);
        Vector2 position = origin;

        Tilemap snapTm = GetSnapTilemapForGround();

        for (int i = 0; i < length; i++)
        {
            Vector2 nextPosition;
            if (!StageAssets.Stage32Room1VerticalWrap.TryWrapExplosionStep(
                    position,
                    direction,
                    out nextPosition))
            {
                nextPosition = position + direction;
                nextPosition = SnapToTileCenter(snapTm, nextPosition);
            }

            if (HasBlockingExplosionPartAt(nextPosition))
                break;

            position = nextPosition;

            bool isMaxRangeTile = i == length - 1;

            if (HasWaterAt(position))
                break;

            if (HasHoleAt(position))
                break;

            if (HasIndestructibleAt(position, forFire: true))
            {
                bool passThrough = TryHandleIndestructibleTileHit(position, origin);

                if (passThrough)
                {
                    BombExplosion.ExplosionPart passThroughPart =
                        isMaxRangeTile
                            ? BombExplosion.ExplosionPart.End
                            : BombExplosion.ExplosionPart.Middle;

                    explosionsToSpawn.Add((position, passThroughPart));
                    continue;
                }

                break;
            }

            if (YellowLouieKickAbility.TryHandleMovingDestructibleExplosion(
                    this,
                    position,
                    pierce,
                    out bool movingDestructibleBlocksExplosion))
            {
                SpawnExplosionDamageHitbox(position, origin);

                if (movingDestructibleBlocksExplosion)
                    break;

                continue;
            }

            var itemHit = Physics2D.OverlapBox(position, Vector2.one * 0.5f, 0f, itemLayerMask);
            if (itemHit != null)
            {
                TryHandleItemHitByExplosion(itemHit, direction);

                if (pierce)
                {
                    explosionsToSpawn.Add((position, BombExplosion.ExplosionPart.Middle));
                    continue;
                }

                break;
            }

            if (TryGetDestructibleTileAt(position, out var cell, out var tile))
            {
                SpawnExplosionDamageHitbox(position, origin);

                if (!TryHandleDestructibleTileEffect(position, cell, tile))
                    ClearDestructibleForEffect(position);

                if (!pierce)
                    break;

                continue;
            }

            if (HasDestroyingDestructibleAt(position))
            {
                TryHandleActiveDestructibleHitByExplosion(position);
                SpawnExplosionDamageHitbox(position, origin);

                if (!pierce)
                    break;

                continue;
            }

            if (TryGetAnyBombColliderAt(position, 0.6f, out var bombHit))
            {
                GameObject otherBombGo = bombHit.attachedRigidbody != null
                    ? bombHit.attachedRigidbody.gameObject
                    : bombHit.gameObject;

                if (otherBombGo != null)
                {
                    LogBombChainRuntime(
                        "HIT",
                        otherBombGo,
                        position,
                        $"origin:{FormatBombChainTile(origin)} dir:{direction} sourceOwner:P{playerId}");

                    if (otherBombGo.TryGetComponent<Bomb>(out var otherBomb) && otherBomb != null && otherBomb.Owner != null)
                        otherBomb.Owner.ExplodeBombChained(otherBombGo, position);
                    else
                        ExplodeBombChained(otherBombGo, position);

                    _removedBombs.Remove(otherBombGo);
                }

                break;
            }

            BombExplosion.ExplosionPart defaultPart =
                isMaxRangeTile
                    ? BombExplosion.ExplosionPart.End
                    : BombExplosion.ExplosionPart.Middle;

            explosionsToSpawn.Add((position, defaultPart));
        }

        for (int i = 0; i < explosionsToSpawn.Count; i++)
        {
            Vector2 p = explosionsToSpawn[i].position;
            BombExplosion.ExplosionPart part = explosionsToSpawn[i].part;

            TryHandleGroundExplosionHit(p);

            BombExplosion explosion = BombExplosion.Spawn(explosionPrefab, p, Quaternion.identity);
            explosion.Play(part, direction, 0f, explosionDuration, origin, pierce);
            _netFxCollector?.Add(new Assets.Scripts.Netcode.ExplosionFx
            {
                pos = p, part = (byte)part, dir = direction
            });
        }
    }

    private bool TryHandleDestructibleTileEffect(Vector2 worldPos, Vector3Int cell, TileBase tile)
    {
        ResolveDestructibleTileResolver();

        if (destructibleTileResolver == null)
            return false;

        if (!destructibleTileResolver.TryGetHandler(tile, out var handler))
            return false;

        return handler.HandleHit(this, worldPos, cell);
    }

    /// <summary>
    /// Applies the normal destructible-tile destruction flow without spawning
    /// an explosion visual, hitbox, or explosion sound.
    /// </summary>
    public bool TriggerDestructibleTileEffectWithoutExplosion(Vector2 worldPos)
    {
        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 position = SnapToTileCenter(snapTm, worldPos, out _, out _);

        if (TryGetDestructibleTileAt(position, out var cell, out var tile))
        {
            if (!TryHandleDestructibleTileEffect(position, cell, tile))
                ClearDestructibleForEffect(position);

            return true;
        }

        if (HasDestroyingDestructibleAt(position))
        {
            TryHandleActiveDestructibleHitByExplosion(position);
            return true;
        }

        return false;
    }

    public void ClearDestructibleForEffect(
        Vector2 position,
        bool spawnDestructiblePrefab = true,
        bool spawnHiddenObject = true)
    {
        if (destructibleTiles == null)
            return;

        Vector3Int cell = destructibleTiles.WorldToCell(position);
        TileBase tile = destructibleTiles.GetTile(cell);

        if (tile == null)
            return;

        if (_gm == null)
            _gm = FrameObjectCache<GameManager>.Any();

        Transform parent = destructibleTiles != null ? destructibleTiles.transform : null;
        Vector3 spawnWorldPosition = destructibleTiles.GetCellCenterWorld(cell);
        Destructible destructionPrefab = _gm != null
            ? _gm.GetDestructiblePrefab(tile)
            : destructiblePrefab;

        if (spawnDestructiblePrefab && destructionPrefab != null)
            Destructible.Spawn(destructionPrefab, spawnWorldPosition, parent);

        if (spawnHiddenObject && _gm != null)
        {
            GameObject spawnPrefab = _gm.GetSpawnForDestroyedBlock(cell);
            if (spawnPrefab != null)
            {
                float delay = GetDestructibleDestroyTime(destructionPrefab);
                StartSafeCoroutine(SpawnHiddenObjectAfterDelay(spawnPrefab, cell, parent, delay));
            }
        }

        destructibleTiles.SetTile(cell, null);

        if (_netDestroyedCells != null)
            _netDestroyedCells.Add(cell);

        if (_gm != null)
            _gm.OnDestructibleDestroyed(cell);
    }

    private IEnumerator SpawnHiddenObjectAfterDelay(GameObject prefab, Vector3Int cell, Transform parent, float delay)
    {
        if (prefab == null)
            yield break;

        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        if (_gm == null)
            _gm = FrameObjectCache<GameManager>.Any();

        if (destructibleTiles == null || _gm == null)
        {
            _gm?.ReleasePendingHiddenItemCell(cell);
            yield break;
        }

        Vector3 spawnWorldPosition = destructibleTiles.GetCellCenterWorld(cell);

        _gm.ReleasePendingHiddenItemCell(cell);

        // A Sudden Death block may have landed here while the old one was breaking.
        if (HasIndestructibleAt(spawnWorldPosition) || !_gm.TryReserveItemSpawnCell(cell))
            yield break;

        // Online: cria o item na RAIZ (sem o parent do Tilemap). Assim o Awake
        // do AnimatedSpriteRenderer o trata como "standalone root" (offsets
        // desligados) e ele permanece na world position; como está na raiz,
        // a localPosition que o Mirror replica no spawn == world, então o item
        // fica alinhado ao grid tanto no host quanto no cliente. (Offline mantém
        // o parent do Tilemap, comportamento inalterado.)
        Transform spawnParent = Assets.Scripts.Netcode.NetSync.IsOnline ? null : parent;
        GameObject spawned = spawnParent != null
            ? Instantiate(prefab, spawnWorldPosition, Quaternion.identity, spawnParent)
            : Instantiate(prefab, spawnWorldPosition, Quaternion.identity);

        _gm.PrepareSpawnedHiddenObject(spawned, prefab, spawnWorldPosition);

        // Online (host): replica o item revelado para os clientes.
        Assets.Scripts.Netcode.NetSpawn.Server(spawned);
    }

    private float GetDestructibleDestroyTime(Destructible destructionPrefab)
    {
        if (destructionPrefab != null)
            return Mathf.Max(0f, destructionPrefab.destructionTime);

        return 0.5f;
    }

    private void HideBombVisuals(GameObject bomb)
    {
        if (bomb == null)
            return;

        if (bomb.TryGetComponent<SpriteRenderer>(out var sprite))
            sprite.enabled = false;

        if (bomb.TryGetComponent<Collider2D>(out var collider))
            collider.enabled = false;

        if (bomb.TryGetComponent<AnimatedSpriteRenderer>(out var anim))
            anim.enabled = false;

        if (bomb.TryGetComponent<Bomb>(out var bombScript))
            bombScript.enabled = false;

        var mbs = bomb.GetComponents<MonoBehaviour>();
        for (int i = 0; i < mbs.Length; i++)
        {
            var mb = mbs[i];
            if (mb == null) continue;
            mb.enabled = false;
        }
    }

    private void PlayExplosionSfx(AudioSource source, int radius, bool pierce, bool cherry)
    {
        if (source == null)
            return;

        AudioClip clip = GetExplosionSfx(radius, pierce, cherry);

        if (clip != null)
            GameAudioSettings.PlaySfx(source, clip, explosionSfxVolume, exclusiveExplosion: true);
    }

    public void PlayExplosionSfxExclusive(AudioSource source, int radius, bool pierce = false)
    {
        if (source == null)
            return;

        AudioClip clip = GetExplosionSfx(radius, pierce);
        PlayExplosionSfxExclusive(source, clip);
    }

    public void PlayExplosionSfxExclusive(AudioSource source, AudioClip clip)
    {
        if (source == null)
            return;

        if (clip == null)
            return;

        if (currentExplosionAudio != null && currentExplosionAudio.isPlaying)
            currentExplosionAudio.Stop();

        currentExplosionAudio = source;
        GameAudioSettings.PlaySfx(currentExplosionAudio, clip, explosionSfxVolume, exclusiveExplosion: true);
    }

    // Rede: toca o SOM da explosão no CLIENTE (o VFX já vem replicado pelo
    // NetworkBombFx.RpcPlay). Uma vez por explosão, usando o raio atual do player
    // (replicado por NetworkPlayerState) e o AudioSource do player.
    public void PlayExplosionSfxNetworked(bool pierce)
    {
        AudioSource src = playerAudioSource != null ? playerAudioSource : _localAudio;
        PlayExplosionSfxExclusive(src, explosionRadius, pierce);
    }

    private void PlayPlaceBombSfx()
    {
        if (placeBombSfx == null)
            return;

        AudioSource src = playerAudioSource != null ? playerAudioSource : _localAudio;
        if (src == null)
            return;

        if (Assets.Scripts.Netcode.NetSync.IsServer && TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx) && fx.isServer && fx.netId != 0)
            fx.ServerPlacementSound();
        else GameAudioSettings.PlaySfx(src, placeBombSfx);
    }

    private void PlayWaterDestroySfx()
    {
        if (waterDestroySfx == null)
            return;

        AudioSource src = playerAudioSource != null ? playerAudioSource : _localAudio;
        if (src == null)
            return;

        GameAudioSettings.PlaySfx(src, waterDestroySfx, waterDestroyVolume);
    }

    private void PlayHoleDestroySfx()
    {
        if (holeDestroySfx == null)
            return;

        AudioSource src = playerAudioSource != null ? playerAudioSource : _localAudio;
        if (src == null)
            return;

        GameAudioSettings.PlaySfx(src, holeDestroySfx, holeDestroyVolume);
    }

    private void TryApplyGroundExplosionModifiers(Vector2 worldPos, ref int radius, ref bool pierce)
    {
        ResolveGroundTileResolver();

        if (groundTileResolver == null)
            return;

        if (!TryGetGroundTileAt(worldPos, out _, out var groundTile))
            return;

        if (!groundTileResolver.TryGetHandler(groundTile, out var handler))
            return;

        handler.TryModifyExplosion(this, worldPos, groundTile, ref radius, ref pierce);
    }

    private bool TryGetGroundTileAt(Vector2 worldPos, out Vector3Int cell, out TileBase tile)
    {
        cell = default;
        tile = null;

        if (groundTiles == null)
            return false;

        cell = groundTiles.WorldToCell(worldPos);
        tile = groundTiles.GetTile(cell);
        return tile != null;
    }

    private bool TryGetIndestructibleTileAt(Vector2 worldPos, out Vector3Int cell, out TileBase tile)
    {
        cell = default;
        tile = null;

        if (stageBoundsTiles == null)
            return false;

        cell = stageBoundsTiles.WorldToCell(worldPos);
        tile = stageBoundsTiles.GetTile(cell);
        return tile != null;
    }

    private bool TryHandleIndestructibleTileHit(Vector2 indestructibleWorldPos, Vector2 hitFromWorldPos)
    {
        ResolveIndestructibleTileResolver();

        if (indestructibleTileResolver == null)
            return false;

        if (!TryGetIndestructibleTileAt(indestructibleWorldPos, out var cell, out var tile))
            return false;

        if (!indestructibleTileResolver.TryGetHandler(tile, out var handler))
            return false;

        handler.HandleExplosionHit(this, hitFromWorldPos, cell, tile);

        return handler is IIndestructibleExplosionPassThroughHandler passThroughHandler &&
               passThroughHandler.AllowsExplosionPassThrough(this, hitFromWorldPos, cell, tile);
    }

    private void TryHandleGroundBombAt(Vector2 worldPos, GameObject bomb)
    {
        ResolveGroundTileResolver();

        if (groundTileResolver == null || bomb == null)
            return;

        if (!TryGetGroundTileAt(worldPos, out var cell, out var groundTile))
            return;

        if (!groundTileResolver.TryGetHandler(groundTile, out var handler) || handler == null)
            return;

        if (handler is IGroundTileBombAtHandler bombAtHandler)
            bombAtHandler.OnBombAt(this, worldPos, cell, groundTile, bomb);
    }

    private void TryHandleGroundExplosionHit(Vector2 worldPos)
    {
        ResolveGroundTileResolver();

        if (groundTileResolver == null)
            return;

        if (!TryGetGroundTileAt(worldPos, out var cell, out var groundTile))
            return;

        if (!groundTileResolver.TryGetHandler(groundTile, out var handler) || handler == null)
            return;

        if (handler is IGroundTileExplosionHitHandler hitHandler)
            hitHandler.OnExplosionHit(this, worldPos, cell, groundTile);
    }

    private void RegisterBomb(GameObject bomb)
    {
        if (bomb == null)
            return;

        plantedBombs.Add(bomb);
    }

    public void UnregisterBomb(GameObject bomb)
    {
        if (bomb == null)
            return;

        plantedBombs.Remove(bomb);
    }

    private void CleanupNullBombs()
    {
        for (int i = plantedBombs.Count - 1; i >= 0; i--)
        {
            if (plantedBombs[i] == null)
                plantedBombs.RemoveAt(i);
        }
    }

    /// <summary>
    /// Retorna (sem detonar) a ControlBomb que TryExplodeOldestControlledBomb
    /// detonaria agora — a mais antiga ainda válida. Usado pela IA para decidir
    /// se vale apertar ActionB.
    /// </summary>
    public Bomb PeekOldestControlledBomb()
    {
        CleanupNullBombs();

        for (int i = 0; i < plantedBombs.Count; i++)
        {
            var b = plantedBombs[i];
            if (b == null)
                continue;

            if (!b.TryGetComponent<Bomb>(out var bombComp) || bombComp == null || !bombComp.IsControlBomb)
                continue;

            if (bombComp.IsBeingPunched)
                continue;

            return bombComp;
        }

        return null;
    }

    public bool TryExplodeOldestControlledBomb()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
        CleanupNullBombs();

        for (int i = 0; i < plantedBombs.Count; i++)
        {
            var b = plantedBombs[i];
            if (b == null)
            {
                plantedBombs.RemoveAt(i);
                i--;
                continue;
            }

            if (!b.TryGetComponent<Bomb>(out var bombComp) || bombComp == null || !bombComp.IsControlBomb)
            {
                plantedBombs.RemoveAt(i);
                i--;
                continue;
            }

            if (bombComp.IsBeingPunched)
                continue;

            TraceControlledDetonation(bombComp, "oldest", true);
            plantedBombs.RemoveAt(i);
            if (bombComp.Rogue != null) StartSafeCoroutine(ArmRogueBomb(bombComp));
            else ExplodeBomb(b);
            return true;
        }

        TraceControlledDetonation(null, "oldest_empty", false);
        return false;
    }

    void TraceControlledDetonation(Bomb target, string selection, bool accepted)
    {
        if (!GameplayLatencyDiagnostics.Enabled) return;
        var entry = GameplayLatencyDiagnostics.For("control_detonation_validate", GetMovement(), target, selection);
        entry.inputTick = TryGetComponent<Assets.Scripts.Netcode.NetworkPlayerInput>(out var input) ? input.CurrentActionBTick : 0;
        entry.pressed = 32; entry.accepted = accepted; GameplayLatencyDiagnostics.Write(entry);
    }

    public void ClearPlantedBombsOnStageEnd(bool explodeInstead = false)
    {
        CleanupNullBombs();

        for (int i = 0; i < plantedBombs.Count; i++)
        {
            var b = plantedBombs[i];
            if (b == null)
                continue;

            if (explodeInstead)
                ExplodeBomb(b);
            else
                Destroy(b);
        }

        plantedBombs.Clear();
    }

    /// <summary>
    /// Removes every still-armed bomb during an in-stage room transition.
    /// Each owned bomb is removed through its owner so the player's available
    /// bomb count is restored instead of being lost with the GameObject.
    /// </summary>
    public static void ClearAllArmedBombsForRoomTransition()
    {
        _activeBombSnapshot.Clear();
        foreach (Bomb bomb in Bomb.ActiveBombs)
        {
            if (bomb != null)
                _activeBombSnapshot.Add(bomb);
        }

        for (int i = 0; i < _activeBombSnapshot.Count; i++)
        {
            Bomb bomb = _activeBombSnapshot[i];
            if (bomb == null || bomb.HasExploded)
                continue;

            BombController owner = bomb.Owner;
            if (owner != null)
                owner.DestroyBombExternally(bomb.gameObject, refund: true);
            else
                Object.Destroy(bomb.gameObject);
        }

        _activeBombSnapshot.Clear();
    }

    public static void ExplodeAllControlBombsInStage()
    {
        if (Bomb.ActiveBombs.Count == 0)
            return;

        _activeBombSnapshot.Clear();
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (bomb != null)
                _activeBombSnapshot.Add(bomb);
        }

        for (int i = 0; i < _activeBombSnapshot.Count; i++)
        {
            var b = _activeBombSnapshot[i];
            if (b == null)
                continue;

            if (!b.IsControlBomb)
                continue;

            if (b.HasExploded)
                continue;

            var owner = b.Owner;
            if (owner != null)
                owner.ExplodeBomb(b.gameObject);
            else
                Object.Destroy(b.gameObject);
        }

        _activeBombSnapshot.Clear();
    }

    public void NotifyBombAt(Vector2 worldPos, GameObject bombGo)
    {
        if (bombGo == null)
            return;

        if (_removedBombs.Contains(bombGo))
            return;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 snapped = SnapToTileCenter(snapTm, worldPos, out _, out _);

        TryHandleGroundBombAt(snapped, bombGo);

        if (TryDestroyBombIfOnWater(bombGo, snapped, refund: true))
            return;

        TryDestroyBombIfOnHole(bombGo, snapped, refund: true);
    }

    public void SpawnExplosionCrossForEffect(Vector2 origin, int radius, bool pierce)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        ResolveExplosionPrefab();
        if (explosionPrefab == null)
            return;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 p = SnapToTileCenter(snapTm, origin, out _, out _);

        var previousFx = _netFxCollector;
        var previousCells = _netDestroyedCells;
        _netFxCollector = Assets.Scripts.Netcode.NetSync.IsServer ? new(16) : null;
        _netDestroyedCells = Assets.Scripts.Netcode.NetSync.IsServer ? new(8) : null;
        try
        {
            BombExplosion centerExp = BombExplosion.Spawn(explosionPrefab, p, Quaternion.identity);
            centerExp.Play(BombExplosion.ExplosionPart.Start, Vector2.zero, 0f, explosionDuration, p, pierce);
            _netFxCollector?.Add(new Assets.Scripts.Netcode.ExplosionFx { pos = p, part = (byte)BombExplosion.ExplosionPart.Start });
            Explode(p, Vector2.up, radius, pierce);
            Explode(p, Vector2.down, radius, pierce);
            Explode(p, Vector2.left, radius, pierce);
            Explode(p, Vector2.right, radius, pierce);
            EmitAbilityExplosionFx(p, pierce);
        }
        finally
        {
            // Nested chain reactions must retain their parent's collection scope.
            _netFxCollector = previousFx;
            _netDestroyedCells = previousCells;
        }
    }

    public void SpawnExplosionAreaForEffect(Vector2 origin, int radius, bool pierce)
    {
        ResolveExplosionPrefab();
        if (explosionPrefab == null)
            return;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 p = SnapToTileCenter(snapTm, origin, out var originCell, out _);
        int effectiveRadius = Mathf.Max(0, radius);

        for (int y = effectiveRadius; y >= -effectiveRadius; y--)
        {
            for (int x = -effectiveRadius; x <= effectiveRadius; x++)
            {
                Vector3Int cell = originCell + new Vector3Int(x, y, 0);
                Vector2 tileWorld = snapTm != null
                    ? snapTm.GetCellCenterWorld(cell)
                    : p + new Vector2(x, y);

                SpawnExplosionAreaTileForEffect(
                    snapTm,
                    originCell,
                    cell,
                    tileWorld,
                    p,
                    x,
                    y,
                    effectiveRadius,
                    pierce);
            }
        }
    }

    /// <summary>
    /// Applies the normal explosion interactions to only the origin tile, while
    /// leaving its visual presentation to the caller.
    /// </summary>
    // The same single tile, for hazards of a battle. Clients also hear about the block it breaks.
    internal void StrikeTileForEffect(Vector2 origin, float damageDuration)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        var previousFx = _netFxCollector;
        var previousCells = _netDestroyedCells;
        _netFxCollector = Assets.Scripts.Netcode.NetSync.IsServer ? new(2) : null;
        _netDestroyedCells = Assets.Scripts.Netcode.NetSync.IsServer ? new(1) : null;
        try
        {
            SpawnSingleTileExplosionDamageForEffect(origin, damageDuration);
            EmitAbilityExplosionFx(origin, false);
        }
        finally
        {
            _netFxCollector = previousFx;
            _netDestroyedCells = previousCells;
        }
    }

    public void SpawnSingleTileExplosionDamageForEffect(Vector2 origin, float damageDuration)
    {
        ResolveExplosionPrefab();
        if (explosionPrefab == null)
            return;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 p = SnapToTileCenter(snapTm, origin, out _, out _);
        if (!TryGetAreaExplosionSkipReason(p, out _))
            return;

        Vector2 direction = Vector2.zero;
        Collider2D itemHit = Physics2D.OverlapBox(p, Vector2.one * 0.5f, 0f, itemLayerMask);
        if (itemHit != null)
            TryHandleItemHitByExplosion(itemHit, direction);

        if (TryGetDestructibleTileAt(p, out Vector3Int destructibleCell, out TileBase tile))
        {
            SpawnExplosionDamageHitbox(p, p)?.PlayDamageOnly(damageDuration, p);
            if (!TryHandleDestructibleTileEffect(p, destructibleCell, tile))
                ClearDestructibleForEffect(p);
            return;
        }

        if (HasDestroyingDestructibleAt(p))
        {
            TryHandleActiveDestructibleHitByExplosion(p);
            SpawnExplosionDamageHitbox(p, p)?.PlayDamageOnly(damageDuration, p);
            return;
        }

        if (TryGetAnyBombColliderAt(p, 0.6f, out Collider2D bombHit))
        {
            GameObject bombObject = bombHit.attachedRigidbody != null
                ? bombHit.attachedRigidbody.gameObject
                : bombHit.gameObject;
            if (bombObject != null)
                ExplodeBombChained(bombObject, p);
        }

        TryHandleGroundExplosionHit(p);
        SpawnExplosionDamageHitbox(p, p)?.PlayDamageOnly(damageDuration, p);
    }

    private void SpawnExplosionAreaTileForEffect(
        Tilemap snapTm,
        Vector3Int originCell,
        Vector3Int cell,
        Vector2 position,
        Vector2 origin,
        int offsetX,
        int offsetY,
        int radius,
        bool pierce)
    {
        if (!TryGetAreaExplosionSkipReason(position, out _))
        {
            return;
        }

        BombExplosion.ExplosionPart part = GetAreaExplosionPart(
            snapTm,
            originCell,
            cell,
            origin,
            offsetX,
            offsetY,
            radius,
            out var direction);

        var itemHit = Physics2D.OverlapBox(position, Vector2.one * 0.5f, 0f, itemLayerMask);
        if (itemHit != null)
            TryHandleItemHitByExplosion(itemHit, direction);

        if (TryGetDestructibleTileAt(position, out var destructibleCell, out var tile))
        {
            SpawnExplosionDamageHitbox(position, origin);

            if (!TryHandleDestructibleTileEffect(position, destructibleCell, tile))
                ClearDestructibleForEffect(position);

            return;
        }

        if (HasDestroyingDestructibleAt(position))
        {
            TryHandleActiveDestructibleHitByExplosion(position);
            SpawnExplosionDamageHitbox(position, origin);
            return;
        }

        if (TryGetAnyBombColliderAt(position, 0.6f, out var bombHit))
        {
            GameObject otherBombGo = bombHit.attachedRigidbody != null
                ? bombHit.attachedRigidbody.gameObject
                : bombHit.gameObject;

            if (otherBombGo != null)
            {
                LogBombChainRuntime(
                    "HIT",
                    otherBombGo,
                    position,
                    $"origin:{FormatBombChainTile(origin)} dir:{direction} sourceOwner:P{playerId}");

                if (otherBombGo.TryGetComponent<Bomb>(out var otherBomb) && otherBomb != null && otherBomb.Owner != null)
                    otherBomb.Owner.ExplodeBombChained(otherBombGo, position);
                else
                    ExplodeBombChained(otherBombGo, position);

                _removedBombs.Remove(otherBombGo);
            }
        }

        TryHandleGroundExplosionHit(position);

        BombExplosion explosion = BombExplosion.Spawn(explosionPrefab, position, Quaternion.identity);
        explosion.Play(part, direction, 0f, explosionDuration, origin, pierce);
    }

    private bool TryGetAreaExplosionSkipReason(Vector2 position, out string reason)
    {
        if (!HasGroundAt(position))
        {
            reason = "missing ground";
            return false;
        }

        if (HasWaterAt(position))
        {
            reason = "water";
            return false;
        }

        if (HasHoleAt(position))
        {
            reason = "hole";
            return false;
        }

        if (HasIndestructibleAt(position))
        {
            reason = "indestructible";
            return false;
        }

        reason = null;
        return true;
    }

    private BombExplosion.ExplosionPart GetAreaExplosionPart(
        Tilemap snapTm,
        Vector3Int originCell,
        Vector3Int cell,
        Vector2 origin,
        int offsetX,
        int offsetY,
        int radius,
        out Vector2 direction)
    {
        bool up = IsAreaExplosionCellAvailable(snapTm, originCell, cell + Vector3Int.up, origin, radius);
        bool down = IsAreaExplosionCellAvailable(snapTm, originCell, cell + Vector3Int.down, origin, radius);
        bool left = IsAreaExplosionCellAvailable(snapTm, originCell, cell + Vector3Int.left, origin, radius);
        bool right = IsAreaExplosionCellAvailable(snapTm, originCell, cell + Vector3Int.right, origin, radius);

        int horizontalConnections = (left ? 1 : 0) + (right ? 1 : 0);
        int verticalConnections = (up ? 1 : 0) + (down ? 1 : 0);
        int totalConnections = horizontalConnections + verticalConnections;

        if (totalConnections > 2)
        {
            direction = Vector2.zero;
            return BombExplosion.ExplosionPart.Start;
        }

        direction = GetAreaExplosionMiddleDirection(horizontalConnections, verticalConnections, offsetX, offsetY);
        return BombExplosion.ExplosionPart.Middle;
    }

    private bool IsAreaExplosionCellAvailable(Tilemap snapTm, Vector3Int originCell, Vector3Int cell, Vector2 origin, int radius)
    {
        Vector3Int delta = cell - originCell;
        if (Mathf.Abs(delta.x) > radius || Mathf.Abs(delta.y) > radius)
            return false;

        Vector2 position = snapTm != null
            ? snapTm.GetCellCenterWorld(cell)
            : origin + new Vector2(delta.x, delta.y);

        return TryGetAreaExplosionSkipReason(position, out _);
    }

    private static Vector2 GetAreaExplosionMiddleDirection(
        int horizontalConnections,
        int verticalConnections,
        int offsetX,
        int offsetY)
    {
        if (horizontalConnections > verticalConnections)
            return Vector2.right;

        if (verticalConnections > horizontalConnections)
            return Vector2.up;

        if (Mathf.Abs(offsetX) >= Mathf.Abs(offsetY))
            return Vector2.right;

        return Vector2.up;
    }

    // Asset-only lookup for renderer-only network presentation; never spawns an explosion.
    public AnimatedSpriteRenderer GetRevengeMuzzleVisualTemplate()
    {
        ResolveExplosionPrefab();
        return explosionPrefab != null ? explosionPrefab.end : null;
    }

    public bool SpawnRevengeLaunchMuzzleVisual(
        Vector2 launchWorldPos,
        Vector2 direction,
        float duration,
        int orderInLayer,
        Transform parent)
    {
        ResolveExplosionPrefab();
        if (explosionPrefab == null)
            return false;

        direction = direction == Vector2.zero ? Vector2.right : direction.normalized;

        Vector2 position = launchWorldPos;

        BombExplosion flash = BombExplosion.Spawn(explosionPrefab, position, Quaternion.identity);
        if (flash == null)
            return false;

        if (parent != null)
            flash.transform.SetParent(parent, true);

        SetSortingOrder(flash, orderInLayer);
        flash.SetCollisionEnabled(false);

        flash.Play(
            BombExplosion.ExplosionPart.End,
            direction,
            0f,
            Mathf.Max(0.01f, duration),
            position);

        return true;
    }

    private static void SetSortingOrder(BombExplosion explosion, int orderInLayer)
    {
        if (explosion == null)
            return;

        SpriteRenderer[] renderers = explosion.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].sortingOrder = orderInLayer;
        }
    }

    public void SpawnExplosionCrossForEffectWithTileEffects(
        Vector2 origin,
        int radius,
        bool pierce,
        AudioSource sfxSource = null)
    {
        ResolveExplosionPrefab();
        if (explosionPrefab == null)
            return;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 p = SnapToTileCenter(snapTm, origin, out _, out _);

        int effectiveRadius = Mathf.Max(0, radius);
        bool effectivePierce = pierce;

        TryApplyGroundExplosionModifiers(p, ref effectiveRadius, ref effectivePierce);

        var previousFx = _netFxCollector;
        var previousCells = _netDestroyedCells;
        _netFxCollector = Assets.Scripts.Netcode.NetSync.IsServer ? new(16) : null;
        _netDestroyedCells = Assets.Scripts.Netcode.NetSync.IsServer ? new(8) : null;

        if (sfxSource != null)
            PlayExplosionSfxExclusive(sfxSource, effectiveRadius, effectivePierce);

        BombExplosion centerExp = BombExplosion.Spawn(explosionPrefab, p, Quaternion.identity);
        centerExp.Play(BombExplosion.ExplosionPart.Start, Vector2.zero, 0f, explosionDuration, p, effectivePierce);
        _netFxCollector?.Add(new Assets.Scripts.Netcode.ExplosionFx { pos = p, part = (byte)BombExplosion.ExplosionPart.Start });

        Explode(p, Vector2.up, effectiveRadius, effectivePierce);
        Explode(p, Vector2.down, effectiveRadius, effectivePierce);
        Explode(p, Vector2.left, effectiveRadius, effectivePierce);
        Explode(p, Vector2.right, effectiveRadius, effectivePierce);
        EmitAbilityExplosionFx(p, effectivePierce);
        _netFxCollector = previousFx;
        _netDestroyedCells = previousCells;
    }

    /// <summary>
    /// Spawns a single bomb-equivalent explosion line. This shares the same
    /// propagation and tile-effect handling as a normal bomb, without adding
    /// the three perpendicular branches of an explosion cross.
    /// </summary>
    public void SpawnExplosionLineForEffectWithTileEffects(
        Vector2 origin,
        Vector2 direction,
        int length,
        bool pierce,
        AudioSource sfxSource = null)
    {
        ResolveExplosionPrefab();
        if (explosionPrefab == null || length <= 0)
            return;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 p = SnapToTileCenter(snapTm, origin, out _, out _);

        int effectiveLength = Mathf.Max(0, length);
        bool effectivePierce = pierce;
        TryApplyGroundExplosionModifiers(p, ref effectiveLength, ref effectivePierce);

        var previousFx = _netFxCollector;
        var previousCells = _netDestroyedCells;
        _netFxCollector = Assets.Scripts.Netcode.NetSync.IsServer ? new(16) : null;
        _netDestroyedCells = Assets.Scripts.Netcode.NetSync.IsServer ? new(8) : null;

        if (sfxSource != null)
            PlayExplosionSfxExclusive(sfxSource, effectiveLength, effectivePierce);

        Vector2 cardinalDirection = Mathf.Abs(direction.x) >= Mathf.Abs(direction.y)
            ? (direction.x >= 0f ? Vector2.right : Vector2.left)
            : (direction.y >= 0f ? Vector2.up : Vector2.down);

        Explode(p, cardinalDirection, effectiveLength, effectivePierce);
        EmitAbilityExplosionFx(p, effectivePierce);
        _netFxCollector = previousFx;
        _netDestroyedCells = previousCells;
    }

    void EmitAbilityExplosionFx(Vector2 origin, bool pierce)
    {
        if (!Assets.Scripts.Netcode.NetSync.IsServer || !Mirror.NetworkServer.active || !TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var fx)) return;
        if (_netFxCollector != null && _netFxCollector.Count > 0) fx.ServerEmit(origin, _netFxCollector.ToArray(), pierce, explosionDuration);
        if (_netDestroyedCells != null && _netDestroyedCells.Count > 0) fx.ServerEmitDestroyed(_netDestroyedCells.ToArray());
    }

    public bool LaunchRevengeBomb(Vector2 launchWorldPos, Vector2 direction, int distanceTiles, int forcedRadius)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return false;

        ResolveTilemaps();

        GameObject prefabToUse = revengeBombPrefab != null
            ? revengeBombPrefab
            : bombPrefab;

        if (prefabToUse == null)
            return false;

        direction = direction == Vector2.zero ? Vector2.right : direction.normalized;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 position = SnapToTileCenter(snapTm, launchWorldPos, out _, out _);

        GameObject bomb = Instantiate(prefabToUse, position, Quaternion.identity);
        if (bomb == null)
            return false;

        ApplyBaseBombFuse(prefabToUse, bomb);

        lastPlacedBomb = bomb;

        if (!bomb.TryGetComponent<Bomb>(out var bombComponent))
            bombComponent = bomb.AddComponent<Bomb>();

        bombComponent.IsPowerBomb = false;
        bombComponent.IsControlBomb = false;
        bombComponent.IsPierceBomb = false;
        bombComponent.IsRubberBomb = false;
        bombComponent.IsRevengeBomb = true;
        bombComponent.ExplosionRadiusOverride = Mathf.Max(1, forcedRadius);

        bombComponent.SetStageBoundsTilemap(stageBoundsTiles);
        bombComponent.SetFuseSeconds(bombFuseTime);
        bombComponent.Initialize(this);
        bombComponent.BeginFuse();

        if (bomb.TryGetComponent<Collider2D>(out var bombCollider) && bombCollider != null)
            bombCollider.isTrigger = true;

        float launchTileSize = 1f;
        LayerMask launchObstacleMask = LayerMask.GetMask("Stage", "Bomb");

        if (cachedMovement == null)
            cachedMovement = GetComponent<MovementController>();

        if (cachedMovement != null)
        {
            launchTileSize = Mathf.Max(0.01f, cachedMovement.tileSize);
            launchObstacleMask = cachedMovement.obstacleMask;
        }

        int launchDistanceTiles = Mathf.Max(1, distanceTiles);
        float distanceT = Mathf.InverseLerp(
            RevengeLaunchMinDistanceTiles,
            RevengeLaunchMaxDistanceTiles,
            launchDistanceTiles);
        float launchArcHeight = Mathf.Lerp(
            RevengeLaunchMinArcHeightTiles,
            RevengeLaunchMaxArcHeightTiles,
            distanceT) * launchTileSize;
        float launchBounceArcHeight = RevengeLaunchBounceArcHeightTiles * launchTileSize;

        // Spawn must precede the first arc RPC: receivers resolve it by netId.
        Assets.Scripts.Netcode.NetSpawn.Server(bomb);

        if (!bombComponent.StartPunch(
            direction,
            launchTileSize,
            launchDistanceTiles,
            launchObstacleMask,
            destructibleTiles,
            arcHeightOverride: launchArcHeight,
            bounceArcHeightOverride: launchBounceArcHeight,
            motionKind: Assets.Scripts.Netcode.NetworkBombFx.BombMotionKind.Revenge))
        {
            Assets.Scripts.Netcode.NetSpawn.Despawn(bomb);

            if (lastPlacedBomb == bomb)
                lastPlacedBomb = null;

            return false;
        }

        return true;
    }

    public bool TryPlaceBombAtIgnoringInputLock(
        Vector2 worldPos,
        out GameObject placedBomb,
        bool consumeBomb = true,
        bool playSfx = true,
        bool trackOwnerBombTraversal = true)
    {
        using var frameTiming = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.BombPlacement);
        placedBomb = null;

        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return false;

        if (ClownMaskBoss.BossIntroRunning)
            return false;

        if (StageIntroTransition.Instance != null &&
            (StageIntroTransition.Instance.IntroRunning || StageIntroTransition.Instance.EndingRunning))
            return false;

        if (GamePauseController.IsPaused)
            return false;

        var movement = GetMovement();
        if (movement != null && (movement.isDead || movement.IsEndingStage))
            return false;

        if (IsRidingTransitionActive())
            return false;

        if (consumeBomb && bombsRemaining <= 0)
            return false;

        ResolveTilemaps();

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 position = SnapToTileCenter(snapTm, worldPos, out _, out _);

        if (!CanPlaceBombAt(position))
            return false;

        bool explosionAlreadyHere = HasActiveExplosionAt(position);

        if (TileHasBomb(position))
        {
            if (!explosionAlreadyHere)
                return false;

            ExplodeAnyBombAt(position);
        }

        if (HasDestructibleAt(position))
            return false;

        GameObject prefabToUse = ResolvePlacementPrefab(out bool canUsePowerNow, out bool controlEnabled,
            out bool pierceEnabled, out bool rubberEnabled, out bool shouldMakeBombMagnetic, out bool shouldMakeBombSearch);
        if (prefabToUse == null)
            return false;

        if (playSfx)
            PlayPlaceBombSfx();

        GameObject bomb = Instantiate(prefabToUse, position, Quaternion.identity);
        placedBomb = bomb;
        lastPlacedBomb = bomb;

        ApplyBaseBombFuse(prefabToUse, bomb);

        if (consumeBomb)
            bombsRemaining--;

        if (!bomb.TryGetComponent<Bomb>(out var bombComponent))
            bombComponent = bomb.AddComponent<Bomb>();

        bombComponent.IsPowerBomb = canUsePowerNow;
        bombComponent.IsControlBomb = controlEnabled;
        bombComponent.IsPierceBomb = pierceEnabled;
        bombComponent.IsRubberBomb = rubberEnabled;
        bombComponent.IsCherryBomb = prefabToUse == cherryBombPrefab;
        CaptureExplosionRadiusAtPlanting(bombComponent);

        if (canUsePowerNow)
            TrackNewActivePowerBomb(bomb);

        bombComponent.SetStageBoundsTilemap(stageBoundsTiles);
        bombComponent.SetFuseSeconds(bombFuseTime);
        if (shouldMakeBombSearch)
        {
            bombComponent.SetFuseSeconds(GetSkullModifiedBombFuseTime(3f));
            if (!bomb.TryGetComponent<SearchBomb>(out _))
                bomb.AddComponent<SearchBomb>();
        }
        bombComponent.Initialize(this);

        if (shouldMakeBombMagnetic)
        {
            var magnetAbility = GetCachedComponent(ref cachedMagnetBombAbility);
            if (magnetAbility != null)
                magnetAbility.ApplyToBomb(bomb);
            else
            {
                if (!bomb.TryGetComponent<MagnetBomb>(out var magnetBomb) || magnetBomb == null)
                    magnetBomb = bomb.AddComponent<MagnetBomb>();

                magnetBomb.SetTargetLayer("Enemy");
            }
        }

        PrepareRogueBomb(bombComponent);

        if (!bomb.TryGetComponent<BombAtGroundTileNotifier>(out var notifier))
            notifier = bomb.AddComponent<BombAtGroundTileNotifier>();

        notifier.Initialize(this);

        TryHandleGroundBombAt(position, bomb);

        if (TryDestroyBombIfOnWater(bomb, position, refund: consumeBomb))
        {
            placedBomb = null;
            return false;
        }

        if (TryDestroyBombIfOnHole(bomb, position, refund: consumeBomb))
        {
            placedBomb = null;
            return false;
        }

        if (bomb.TryGetComponent<Collider2D>(out var bombCollider))
            bombCollider.isTrigger = true;

        if (controlEnabled)
            RegisterBomb(bomb);

        Assets.Scripts.Netcode.NetSpawn.Server(bomb);

        if (explosionAlreadyHere)
        {
            ExplodeBomb(bomb);
            return true;
        }

        if (!controlEnabled)
            bombComponent.BeginFuse();

        Vector2 plantDir = GetBombPlantDirection(movement);
        if (trackOwnerBombTraversal)
            movement?.NotifyBombPlanted(bombComponent, plantDir);

        var kickAbility = GetCachedComponent(ref cachedBombKickAbility);
        if (kickAbility != null)
            kickAbility.NotifyBombPlanted(bombComponent, plantDir);

        var yellowKickAbility = GetCachedComponent(ref cachedYellowLouieKickAbility);
        if (yellowKickAbility != null)
            yellowKickAbility.NotifyBombPlanted(bombComponent, plantDir);

        return true;
    }

    public bool TryPlaceBombAtIgnoringInputLock(Vector2 worldPos)
    {
        return TryPlaceBombAtIgnoringInputLock(worldPos, out _, consumeBomb: true);
    }

    public void NotifyBombAtHoleWithVisualOffset(Vector2 holeCheckWorldPos, GameObject bombGo, float visualYOffsetTiles, bool refund = true)
    {
        if (bombGo == null)
            return;

        if (_removedBombs.Contains(bombGo))
            return;

        Tilemap snapTm = GetSnapTilemapForGround();
        Vector2 snappedCheck = SnapToTileCenter(snapTm, holeCheckWorldPos, out _, out _);

        if (!HasHoleAt(snappedCheck))
        {
            TryHandleGroundBombAt(snappedCheck, bombGo);
            if (TryDestroyBombIfOnWater(bombGo, snappedCheck, refund))
                return;

            TryDestroyBombIfOnHole(bombGo, snappedCheck, refund);
            return;
        }

        ResolveTilemaps();
        if (holeTiles == null)
            return;

        Vector3Int holeCell = holeTiles.WorldToCell(snappedCheck);
        TileBase holeTile = holeTiles.GetTile(holeCell);
        if (holeTile == null)
            return;

        _removedBombs.Add(bombGo);

        Vector3 hc = holeTiles.GetCellCenterWorld(holeCell);
        float tile = 1f;

        Vector2 sinkPos = new(
            Mathf.Round(hc.x),
            Mathf.Round(hc.y) + (Mathf.RoundToInt(visualYOffsetTiles) * tile)
        );

        if (bombGo.TryGetComponent<Bomb>(out var bomb) && bomb != null)
        {
            bomb.StopAllCoroutines();
            bomb.LockWorldPosition(sinkPos);
            bomb.ForceStopExternalMovementAndSnap(sinkPos);
        }

        PlayHoleDestroySfx();
        UnregisterBomb(bombGo);

        if (refund)
            bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);

        StartSafeCoroutine(HoleSinkAndDestroyRoutine(bombGo, sinkPos));
    }

    private bool IsPowerBombEnabled()
    {
        var abilitySystem = GetAbilitySystem();
        return abilitySystem != null && abilitySystem.IsEnabled(PowerBombAbility.AbilityId);
    }

    private bool HasActivePowerBombAlive()
    {
        if (activePowerBomb == null)
            return false;

        if (!activePowerBomb.TryGetComponent<Bomb>(out var b) || b == null)
        {
            activePowerBomb = null;
            return false;
        }

        if (b.HasExploded)
        {
            activePowerBomb = null;
            return false;
        }

        return true;
    }

    private void TrackNewActivePowerBomb(GameObject bombGo)
    {
        activePowerBomb = bombGo;
    }

    private void ClearActivePowerBombIfMatches(GameObject bombGo)
    {
        if (bombGo == null)
            return;

        if (bombGo == activePowerBomb)
        {
            activePowerBomb = null;
        }
    }

    private bool HasAnyAliveBombOwnedByMe()
    {
        foreach (var b in Bomb.ActiveBombs)
        {
            if (b == null) continue;
            if (b.HasExploded) continue;
            if (b.Owner != this) continue;

            return true;
        }

        return false;
    }

    private bool CanUsePowerBombNow()
    {
        if (!IsPowerBombEnabled())
            return false;

        if (HasAnyAliveBombOwnedByMe())
            return false;

        if (HasActivePowerBombAlive())
            return false;

        return true;
    }

    internal bool TryCollectForTractor(Bomb bomb)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || !bomb || bomb.Owner != this ||
            bomb.HasExploded || _removedBombs.Contains(bomb.gameObject)) return false;

        var instance = bomb.gameObject;
        RemoveExternalBomb(instance, !bomb.IsRevengeBomb);
        if (instance.TryGetComponent<Collider2D>(out var collider)) collider.enabled = false;
        Assets.Scripts.Netcode.NetSpawn.Despawn(instance);
        return true;
    }

    public void DestroyBombExternally(GameObject bombGo, bool refund = true)
    {
        if (bombGo == null || _removedBombs.Contains(bombGo)) return;
        RemoveExternalBomb(bombGo, refund);
        Destroy(bombGo);
    }

    void RemoveExternalBomb(GameObject bombGo, bool refund)
    {
        _removedBombs.Add(bombGo);

        UnregisterBomb(bombGo);

        if (bombGo.TryGetComponent<Bomb>(out var bomb) && bomb != null)
        {
            if (bomb.IsPowerBomb)
                ClearActivePowerBombIfMatches(bombGo);

            if (!bomb.HasExploded)
                bomb.MarkAsExploded();

            bomb.ForceStopExternalMovementAndSnap(bomb.GetLogicalPosition());
        }

        if (refund)
            bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);
    }

    public bool TryExplodeAllControlledBombs()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
        CleanupNullBombs();

        bool any = false;

        for (int i = plantedBombs.Count - 1; i >= 0; i--)
        {
            var b = plantedBombs[i];
            if (b == null)
            {
                plantedBombs.RemoveAt(i);
                continue;
            }

            if (!b.TryGetComponent<Bomb>(out var bombComp)
                || bombComp == null
                || !bombComp.IsControlBomb)
            {
                plantedBombs.RemoveAt(i);
                continue;
            }

            if (bombComp.IsBeingPunched)
                continue;

            TraceControlledDetonation(bombComp, "all", true);
            plantedBombs.RemoveAt(i);
            ExplodeBomb(b);
            any = true;
        }

        if (!any) TraceControlledDetonation(null, "all_empty", false);
        return any;
    }

    public void NotifyBombDestroyedExternally(GameObject bomb)
    {
        if (bomb == null)
            return;

        if (_removedBombs.Contains(bomb))
            return;

        _removedBombs.Add(bomb);

        UnregisterBomb(bomb);

        bombsRemaining = Mathf.Min(bombsRemaining + 1, bombAmout);
    }

    private int GetSpotlightSubId(int baseId, int offset)
    {
        return (baseId * 10) + offset;
    }

    private int AllocateSpotlightBaseId()
    {
        if (_nextSpotlightBaseId > int.MaxValue / 10)
            _nextSpotlightBaseId = 1;

        return _nextSpotlightBaseId++;
    }

    private void RegisterBlackoutSpotlightsForExplosion(
        int baseSpotlightId,
        Vector2 center,
        ExplosionLineResult up,
        ExplosionLineResult down,
        ExplosionLineResult left,
        ExplosionLineResult right)
    {
        if (StageBlackout.Instance == null)
            return;

        float upReach = StageBlackout.Instance.GetExplosionLightReach(up.Reach, up.IndestructibleStopDistance);
        float downReach = StageBlackout.Instance.GetExplosionLightReach(down.Reach, down.IndestructibleStopDistance);
        float leftReach = StageBlackout.Instance.GetExplosionLightReach(left.Reach, left.IndestructibleStopDistance);
        float rightReach = StageBlackout.Instance.GetExplosionLightReach(right.Reach, right.IndestructibleStopDistance);

        int centerId = GetSpotlightSubId(baseSpotlightId, 0);
        StageBlackout.Instance.RegisterExplosionSpotlight(centerId, center, new Vector2(0.5f, 0.5f));
        StageBlackout.Instance.UpdateExplosionSpotlight(centerId, 0f);
        _activeSpotlightIds.Add(centerId);

        if (upReach > 0)
        {
            int id = GetSpotlightSubId(baseSpotlightId, 1);
            Vector2 boxCenter = center + (Vector2.up * (upReach * 0.5f));
            Vector2 halfSize = new Vector2(0.5f, upReach * 0.5f);
            StageBlackout.Instance.RegisterExplosionSpotlight(id, boxCenter, halfSize);
            StageBlackout.Instance.UpdateExplosionSpotlight(id, 0f);
            _activeSpotlightIds.Add(id);
        }

        if (downReach > 0)
        {
            int id = GetSpotlightSubId(baseSpotlightId, 2);
            Vector2 boxCenter = center + (Vector2.down * (downReach * 0.5f));
            Vector2 halfSize = new Vector2(0.5f, downReach * 0.5f);
            StageBlackout.Instance.RegisterExplosionSpotlight(id, boxCenter, halfSize);
            StageBlackout.Instance.UpdateExplosionSpotlight(id, 0f);
            _activeSpotlightIds.Add(id);
        }

        if (leftReach > 0)
        {
            int id = GetSpotlightSubId(baseSpotlightId, 3);
            Vector2 boxCenter = center + (Vector2.left * (leftReach * 0.5f));
            Vector2 halfSize = new Vector2(leftReach * 0.5f, 0.5f);
            StageBlackout.Instance.RegisterExplosionSpotlight(id, boxCenter, halfSize);
            StageBlackout.Instance.UpdateExplosionSpotlight(id, 0f);
            _activeSpotlightIds.Add(id);
        }

        if (rightReach > 0)
        {
            int id = GetSpotlightSubId(baseSpotlightId, 4);
            Vector2 boxCenter = center + (Vector2.right * (rightReach * 0.5f));
            Vector2 halfSize = new Vector2(rightReach * 0.5f, 0.5f);
            StageBlackout.Instance.RegisterExplosionSpotlight(id, boxCenter, halfSize);
            StageBlackout.Instance.UpdateExplosionSpotlight(id, 0f);
            _activeSpotlightIds.Add(id);
        }
    }

    private IEnumerator AnimateBlackoutSpotlights(int baseSpotlightId, float duration)
    {
        duration = Mathf.Max(0.01f, duration);
        float elapsed = 0f;

        int[] ids =
        {
        GetSpotlightSubId(baseSpotlightId, 0),
        GetSpotlightSubId(baseSpotlightId, 1),
        GetSpotlightSubId(baseSpotlightId, 2),
        GetSpotlightSubId(baseSpotlightId, 3),
        GetSpotlightSubId(baseSpotlightId, 4)
    };

        while (elapsed < duration)
        {
            if (StageBlackout.Instance == null)
                yield break;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            float intensity;
            if (t <= 0.5f)
            {
                float riseT = t / 0.5f;
                intensity = Mathf.SmoothStep(0f, 1f, riseT);
            }
            else
            {
                float fallT = (t - 0.5f) / 0.5f;
                intensity = Mathf.SmoothStep(1f, 0f, fallT);
            }

            for (int i = 0; i < ids.Length; i++)
            {
                if (_activeSpotlightIds.Contains(ids[i]))
                    StageBlackout.Instance.UpdateExplosionSpotlight(ids[i], intensity);
            }

            yield return null;
        }

        if (StageBlackout.Instance != null)
        {
            for (int i = 0; i < ids.Length; i++)
            {
                if (_activeSpotlightIds.Remove(ids[i]))
                {
                    StageBlackout.Instance.UpdateExplosionSpotlight(ids[i], 0f);
                    StageBlackout.Instance.UnregisterExplosionSpotlight(ids[i]);
                }
            }
        }
    }

    private void OnDisable()
    {
        ClearAllBlackoutSpotlights();
    }

    private void OnDestroy()
    {
        ClearAllBlackoutSpotlights();
    }

    private void ClearAllBlackoutSpotlights()
    {
        if (StageBlackout.Instance != null)
        {
            foreach (int spotlightId in _activeSpotlightIds)
                StageBlackout.Instance.UnregisterExplosionSpotlight(spotlightId);
        }

        _activeSpotlightIds.Clear();
    }

    private bool HasBlockingExplosionPartAt(Vector2 worldPos)
    {
        EnsureQueryCaches();

        if (explosionMask == 0)
            return false;

        int hitCount = Physics2D.OverlapBox(
            worldPos,
            Vector2.one * 0.6f,
            0f,
            explosionContactFilter,
            _explosionOverlapBuffer);

        if (hitCount <= 0)
            return false;

        for (int i = 0; i < hitCount; i++)
        {
            var hit = _explosionOverlapBuffer[i];
            _explosionOverlapBuffer[i] = null;
            if (hit == null)
                continue;

            BombExplosion explosion =
                hit.GetComponent<BombExplosion>() ??
                hit.GetComponentInParent<BombExplosion>() ??
                hit.GetComponentInChildren<BombExplosion>();

            if (explosion != null &&
                (explosion.CurrentPart == BombExplosion.ExplosionPart.Start ||
                 explosion.CurrentPart == BombExplosion.ExplosionPart.End))
                return true;
        }

        return false;
    }

    private Coroutine StartSafeCoroutine(IEnumerator routine)
    {
        if (routine == null)
            return null;

        if (isActiveAndEnabled && gameObject.activeInHierarchy)
            return StartCoroutine(routine);

        return BombCoroutineRunner.Run(routine);
    }
}
