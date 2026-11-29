using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(Collider2D))]
public sealed class MountWorldPickup : MonoBehaviour
{
    [Header("Pickup")]
    [SerializeField] string playerTag = "Player";

    [Header("Type")]
    [SerializeField] MountedType type = MountedType.None;

    bool consumed;
    Collider2D _col;
    internal Assets.Scripts.Netcode.NetworkWorldMount NetworkPresentation { get; set; }

    void Start()
    {
        // Covers revealed pickups, manual dismount and an interrupted mount arc.
        // Cooperative stages already present these actors through scene snapshots.
        if (Assets.Scripts.Netcode.NetSync.IsServer && !Assets.Scripts.Netcode.BombermanNetworkManager.IsCoopStage)
            Assets.Scripts.Netcode.NetworkWorldMount.Spawn(this);
    }

    public MountedType Type
    {
        get
        {
            if (type == MountedType.None)
                type = ResolveTypeFromNameFallback(gameObject.name);

            return type;
        }
    }

    public bool IsAvailable => !consumed && isActiveAndEnabled && Type != MountedType.None;

    public void Init(MountedType t) => type = t;

    void OnEnable() => ComSceneObjects<MountWorldPickup>.Register(this);

    void OnDisable() => ComSceneObjects<MountWorldPickup>.Unregister(this);

    void Awake()
    {
        _col = GetComponent<Collider2D>();
        if (_col != null)
            _col.enabled = true;

        if (string.Equals(
                SceneManager.GetActiveScene().name,
                "Stage_3-1",
                System.StringComparison.OrdinalIgnoreCase) &&
            !TryGetComponent<PlayerWaterSubmersionEffect>(out _))
        {
            gameObject.AddComponent<PlayerWaterSubmersionEffect>();
        }
    }

    static bool TryGetHeldPowerGlove(GameObject player, out PowerGloveAbility glove)
    {
        glove = null;

        if (player == null)
            return false;

        if (!player.TryGetComponent<AbilitySystem>(out var ab) || ab == null)
            return false;

        ab.RebuildCache();

        glove = ab.Get<PowerGloveAbility>(PowerGloveAbility.AbilityId);
        return glove != null && glove.IsEnabled && glove.IsHoldingBomb;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || !isActiveAndEnabled || consumed || other == null)
            return;

        if (!other.CompareTag(playerTag))
            return;

        var player = other.gameObject;

        if (!player.TryGetComponent<MovementController>(out var mv) || mv == null)
            return;

        if (mv.isDead || mv.IsEndingStage || GamePauseController.IsPaused)
            return;

        if (player.TryGetComponent<PlayerRidingController>(out var rider) && rider != null && rider.IsPlaying)
            return;

        if (!player.TryGetComponent<PlayerMountCompanion>(out var comp) || comp == null)
            return;

        bool alreadyMounted =
            (player.TryGetComponent<MovementController>(out var m2) && m2 != null && m2.IsMounted) ||
            (player.TryGetComponent<PlayerMountCompanion>(out var c2) && c2 != null && c2.HasMountedLouie());

        if (alreadyMounted)
            return;

        if (Type == MountedType.None)
            return;

        if (TryGetHeldPowerGlove(player, out var powerGlove))
            powerGlove.ThrowHeldBombForExternalTransition();

        consumed = true;

        if (TryGetComponent<DetachedLouieWorldInactivityLoop>(out var detachedLoop) && detachedLoop != null)
            detachedLoop.StopLoop();

        var worldQueue = GetComponent<MountEggQueue>();

        Vector3 startWorldPos = player.transform.position;
        Vector3 targetWorldPos = ResolveLandingWorldPosition();

        comp.TryMountExistingLouieFromWorldWithArc(
            louieWorldInstance: gameObject,
            louieType: Type,
            worldQueueToAdopt: worldQueue,
            startWorldPos: startWorldPos,
            targetWorldPos: targetWorldPos
        );
    }

    Vector3 ResolveLandingWorldPosition()
    {
        return ResolveLandingWorldPosition(_col != null ? _col.bounds.center : transform.position);
    }

    public static Vector3 ResolveLandingWorldPosition(Vector3 worldPos)
    {
        var tm = ResolveGroundTilemapNear(worldPos);
        if (tm != null)
        {
            Vector3Int cell = tm.WorldToCell(worldPos);
            Vector3 center = tm.GetCellCenterWorld(cell);
            center.z = 0f;
            return center;
        }

        worldPos.z = 0f;
        return worldPos;
    }

    static Tilemap ResolveGroundTilemapNear(Vector3 worldPos)
    {
        var tilemaps = Object.FindObjectsByType<Tilemap>();
        if (tilemaps == null || tilemaps.Length == 0)
            return null;

        for (int i = 0; i < tilemaps.Length; i++)
        {
            var tm = tilemaps[i];
            if (tm == null)
                continue;

            var cell = tm.WorldToCell(worldPos);
            if (tm.GetTile(cell) != null)
                return tm;
        }

        return null;
    }

    static MountedType ResolveTypeFromNameFallback(string n)
    {
        if (string.IsNullOrEmpty(n)) return MountedType.None;

        n = n.ToLowerInvariant();

        if (n.Contains("bluelouie")) return MountedType.Blue;
        if (n.Contains("blacklouie")) return MountedType.Black;
        if (n.Contains("purplelouie")) return MountedType.Purple;
        if (n.Contains("greenlouie")) return MountedType.Green;
        if (n.Contains("yellowlouie")) return MountedType.Yellow;
        if (n.Contains("pinklouie")) return MountedType.Pink;
        if (n.Contains("redlouie")) return MountedType.Red;
        if (n.Contains("mole")) return MountedType.Mole;
        if (n.Contains("tank")) return MountedType.Tank;

        return MountedType.None;
    }

}
