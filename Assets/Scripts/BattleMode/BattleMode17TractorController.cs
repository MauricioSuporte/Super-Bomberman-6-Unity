using Assets.Scripts.Netcode;
using Mirror;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class BattleMode17TractorController : MonoBehaviour
{
    [SerializeField] Sprite first;
    [SerializeField] Sprite second;
    [SerializeField] Sprite idleBomb;

    internal const byte LeftRoute = 9, RightRoute = 10;
    const float EntryY = 5.5f;
    const float ExitY = -9.75f;
    static readonly int[] FirstColumns = { 2, 4, 0, 2, 4 };
    static readonly int[] SecondColumns = { 10, 8, 12, 8, 10 };

    const int MaxCargo = 11;

    // The existing BattleFeedback path carries three prefab asset IDs per vector.
    // IDs survive despawn, unlike network instance IDs.
    internal static void WriteCargoId(Vector3Int[] path, int slot, uint id) =>
        path[slot / 3][slot % 3] = unchecked((int)id);

    internal static uint ReadCargoId(Vector3Int[] path, int slot) =>
        path != null && slot / 3 < path.Length ? unchecked((uint)path[slot / 3][slot % 3]) : 0;

    static Sprite IdleSprite(GameObject bomb)
    {
        if (bomb.TryGetComponent<AnimatedSpriteRenderer>(out var animation) && animation.idleSprite)
            return animation.idleSprite;
        return bomb.TryGetComponent<SpriteRenderer>(out var renderer) ? renderer.sprite : null;
    }

    sealed class Route
    {
        public int column = -1;
        public int count;
        public float bottom;
        public float nextSync;
        public SpriteRenderer driver;
        public readonly Sprite[] sprites = new Sprite[MaxCargo];
        public readonly Vector3Int[] prefabIds = new Vector3Int[(MaxCargo + 2) / 3];
        public readonly List<SpriteRenderer> cargo = new();
    }

    internal void UseArt(Sprite[] sprites)
    {
        first = sprites[0];
        second = sprites[1];
        idleBomb = sprites[2];
    }

    readonly Route[] routes = { new(), new() };
    readonly System.Random random = new();
    BattleSuddenDeathController suddenDeath;
    bool started;
    bool retiring;

    IReadOnlyList<int> lanes;

    // Custom stages only send tractors through columns without walls.
    int NextLane(int previous, int other)
    {
        var free = new List<int>();
        foreach (int lane in lanes) if (lane != other && (lane != previous || lanes.Count < 3)) free.Add(lane);
        return free.Count == 0 ? -1 : free[random.Next(free.Count)];
    }

    internal static bool IsEntry(int variant, int column) =>
        FirstColumns[variant] == column || SecondColumns[variant] == column;

    internal static int NextColumn(int previous, int other, System.Random rng)
    {
        // Even columns remain open through every layout.
        int choice = rng.Next(5);
        for (int x = 0; x <= 12; x += 2)
            if (x != previous && x != other && choice-- == 0) return x;
        return 12;
    }

    void Start()
    {
        suddenDeath = FindAnyObjectByType<BattleSuddenDeathController>();
    }

    void Update()
    {
        if (GamePauseController.IsPaused || Time.deltaTime <= 0f) return;
        bool authority = NetSync.ShouldSimulateLocally;
        if (authority && !started)
        {
            if (StageIntroTransition.Instance && StageIntroTransition.Instance.IntroRunning) return;
            if (suddenDeath && suddenDeath.SuddenDeathStarted) return;
            started = true;
            int variant = BattleArenaLayout.Current(gameObject.scene.name);
            lanes = variant == BattleArenaLayout.Custom ? CustomArena.Layout.TractorLanes : null;
            if (lanes != null)
            {
                Begin(0, NextLane(-1, -1), 0f);
                Begin(1, NextLane(-1, routes[0].column), 0.65f);
                return;
            }
            Begin(0, FirstColumns[variant], 0f);
            Begin(1, SecondColumns[variant], 0.65f);
        }

        if (suddenDeath && suddenDeath.SuddenDeathStarted) retiring = true;
        for (int i = 0; i < routes.Length; i++)
        {
            var route = routes[i];
            if (route.column < 0) continue;
            route.bottom -= Time.deltaTime;
            if (authority)
            {
                if (route.bottom <= ExitY)
                {
                    int column = retiring ? -1 : lanes != null ? NextLane(route.column, routes[1 - i].column) : NextColumn(route.column, routes[1 - i].column, random);
                    Begin(i, column, (float)random.NextDouble() * 0.85f);
                }
                else if (Collect(route) || Time.time >= route.nextSync)
                    Sync(i);
            }
            Draw(route);
        }
    }

    void Begin(int index, int column, float delay)
    {
        var route = routes[index];
        route.column = column;
        route.bottom = EntryY + delay;
        route.count = 0;
        System.Array.Clear(route.prefabIds, 0, route.prefabIds.Length);
        System.Array.Clear(route.sprites, 0, route.sprites.Length);
        Sync(index);
    }

    // Only the bottom edge of the last sprite can extend the train.
    internal static bool Touches(int column, float bottom, int count, Vector2 position)
    {
        float gap = bottom - count - position.y;
        return Mathf.Abs(position.x - (column - 7)) < 0.5f && gap >= -0.45f && gap <= 0.5f;
    }

    static bool Collect(Route route)
    {
        int previous = route.count;
        while (route.count < MaxCargo)
        {
            Bomb next = null;
            foreach (var bomb in Bomb.ActiveBombs)
            {
                if (!bomb || !bomb.Owner || bomb.HasExploded || bomb.SinkVisualActive ||
                    bomb.IsBeingHeldByPowerGlove || bomb.IsBeingPunched || bomb.IsBeingMovedByYellowLouie)
                    continue;
                if (!Touches(route.column, route.bottom, route.count, bomb.GetLogicalPosition())) continue;
                next = bomb;
                break;
            }
            // Despawning mutates ActiveBombs. Never do it inside the enumeration.
            if (!next) break;
            var sprite = IdleSprite(next.gameObject);
            uint id = next.TryGetComponent<NetworkIdentity>(out var identity) ? identity.assetId : 0;
            if (!next.Owner.TryCollectForTractor(next)) break;
            route.sprites[route.count] = sprite;
            WriteCargoId(route.prefabIds, route.count, id);
            route.count++;
        }
        return previous != route.count;
    }

    void Sync(int index)
    {
        var route = routes[index];
        route.nextSync = Time.time + 1f;
        // Periodic full state also covers spectators arriving during a pass.
        BombermanNetworkManager.SendBattleFeedback(index == 0 ? LeftRoute : RightRoute,
            cell: new Vector3Int(route.column, 0, 0), value: route.bottom, steps: route.count,
            path: route.count > 0 ? route.prefabIds : null);
    }

    internal void Present(BattleFeedback message)
    {
        var route = routes[message.kind == LeftRoute ? 0 : 1];
        route.column = message.cell.x;
        route.bottom = message.value;
        route.count = Mathf.Clamp(message.steps, 0, MaxCargo);
        for (int i = 0; i < route.count; i++)
        {
            uint id = ReadCargoId(message.path, i);
            route.sprites[i] = NetworkClient.prefabs.TryGetValue(id, out var prefab) && prefab
                ? IdleSprite(prefab) : null;
        }
        Draw(route);
    }

    SpriteRenderer CreateVisual(string label, Sprite sprite, int order)
    {
        var renderer = new GameObject(label, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
        renderer.transform.SetParent(transform, false);
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        return renderer;
    }

    void Draw(Route route)
    {
        if (Application.isBatchMode && !BombermanNetworkManager.IsCoopStage) return; // The peers of a co-op stage see what the server draws.
        if (!route.driver) route.driver = CreateVisual("Tractor", first, 21);
        float x = route.column - 7;
        float y = route.bottom;
        bool visible = route.column >= 0 && y <= EntryY && y > ExitY;
        route.driver.enabled = visible;
        int frame = Mathf.FloorToInt((EntryY - y) * 8f);
        route.driver.sprite = (frame & 1) == 0 ? first : second;
        float shake = (frame & 1) == 0 ? 0f : 1f / 16f;
        route.driver.transform.position = new Vector3(x, y + 18f / 16f + shake, 0);
        while (route.cargo.Count < route.count)
            route.cargo.Add(CreateVisual("Towed bomb", idleBomb, 20));
        for (int i = 0; i < route.cargo.Count; i++)
        {
            float center = y - i - 0.5f;
            var sprite = route.cargo[i];
            sprite.sprite = route.sprites[i] ? route.sprites[i] : idleBomb;
            sprite.enabled = visible && i < route.count && center >= -7.5f;
            sprite.transform.position = new Vector3(x, center, 0);
        }
    }
}
