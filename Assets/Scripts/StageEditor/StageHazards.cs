using System;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using StageAssets;
using UnityEngine;
using UnityEngine.Tilemaps;
using Random = UnityEngine.Random;

// Gimmicks of the campaign and the special rules of custom stages. The server decides
// what happens and sends one short message. Every peer then draws it by itself.
[DisallowMultipleComponent]
public sealed partial class StageHazards : MonoBehaviour, IIndestructibleTileHandler, IDestructibleTileHandler
{
    internal const byte Feedback = 17;
    internal enum Act : byte { Crack, Sink, Mend, Slide, Shock, Rocket, Post, Barrel, Roof, Bolt, Gust, Quake, Fire, Farewell, Snow, Restore, Spring }

    internal const int ExplosiveRadius = 5;
    // Penguins and igloo roofs stand half a cell higher, as in stage 3-5.
    internal const float TallLift = 0.5f;
    // A snowball hangs over the upper wall. Only its lower 6 pixels reach the first row, where they show below the clock.
    internal const float SnowLift = 1.125f;
    const float ExplosiveDelay = 0.1f, SlideSeconds = 0.5f, HoleSeconds = 15f, FillFrame = 0.07f;
    const float ShockWarning = 1f, ShockSeconds = 2f;
    const float RocketRise = 1f, RocketImpact = 6f, PenguinPreparation = 1f, RocketNotice = 3f, MarkFlash = 1.25f;
    // The arms go up, the penguin ducks until the rocket is gone and opens the arms, then it stands.
    static readonly float[] penguinSeconds = { 0.5f, 0.07f, 1f, 0.1f };
    const float BarrelBounce = 0.7f, BarrelDrop = 3f, BarrelHeight = 0.75f, BarrelStun = 2f;

    public TileBase[] ice; // The fragile floor of an ice stage: whole, cracked and broken.
    public TileBase fragile, cracked, hole, push, pole, poleLit, explosive, rocketBlock, blocker;
    public TileBase[] barrelWhole, barrelBare, igloo;
    public Sprite[] lightning, rocketUp, rocketDown, rocketBoom, rocketTarget, penguinStand, penguinLaunch, penguinReload,
        dartSmoke, dartUp, dartDown, dartBoom, dartTarget, barrelRoll, torch, snow;
    public Sprite roof;
    public Sprite[] iglooFronts; // What the lower left and the lower right base show in the middle row.
    public SpringLauncher springboard; // The one of stage 2-3.
    public AudioClip crackSfx, shockSfx, launchSfx, descendSfx, boomSfx, barrelSfx, roofSfx, thunderSfx, quakeSfx, snowSfx;

    sealed class Floor { public bool hidden, cracked, sinking; public float mendAt; } // A hidden one looks like common floor and never mends.
    sealed class Shocker { public Vector3Int cell; public bool upright; public float nextAt, start = -10f; public SpriteRenderer spark; }
    sealed class Penguin { public Vector3Int cell; public float readyAt, start = -100f; public SpriteRenderer body; }
    sealed class Barrel { public Vector3Int cell; public bool left, right, falling; public float start; public SpriteRenderer body; public readonly HashSet<MonoBehaviour> crushed = new(); }
    sealed class Igloo { public Vector3Int cell; public SpriteRenderer roof; public SpriteRenderer[] fronts; public float start = -10f; }
    sealed class Ball { public Vector3Int cell; public bool held, rolling; public float start; public SpriteRenderer body; public AudioSource voice; }
    sealed class Shot { public Vector3 from, to; public bool dart, noticed; public float start; public int phase; public SpriteRenderer body, mark; public Puff[] puffs; public float nextPuffAt; public int nextPuff; }
    sealed class Puff { public SpriteRenderer body; public Vector3 from; public float start; }
    sealed class Slider { public Vector3Int from, to; public float start; public SpriteRenderer body; }

    readonly Dictionary<Vector3Int, Floor> floors = new();
    readonly List<Shocker> shockers = new();
    readonly List<Penguin> penguins = new();
    readonly List<Barrel> barrels = new();
    readonly List<Igloo> igloos = new();
    readonly List<Ball> balls = new();
    readonly Dictionary<Vector3Int, SpringLauncher> springs = new();
    readonly List<Shot> shots = new();
    readonly List<Slider> sliders = new();
    readonly HashSet<Vector3Int> explosives = new();
    readonly Dictionary<Vector3Int, float> lit = new();
    readonly List<Vector3Int> scratch = new();
    readonly Collider2D[] hits = new Collider2D[1];
    readonly Dictionary<MovementController, Vector3Int> feet = new();

    CustomLayout map;
    GameManager game;
    Tilemap walls, blocks, floor;
    ContactFilter2D occupants, flames;
    AudioSource speaker;
    float nextPenguin;

    static bool Server => NetSync.ShouldSimulateLocally;
    internal IReadOnlyCollection<Vector3Int> Explosives => explosives;

    static Vector3Int Cell(int x, int y) => BattleArenaLayout.Origin + new Vector3Int(x, -y, 0);
    static bool InBounds(Vector3Int cell) => CustomStage.InBounds(cell.x - BattleArenaLayout.Origin.x, BattleArenaLayout.Origin.y - cell.y);
    char Gimmick(Vector3Int cell) => map.Gimmick(cell.x - BattleArenaLayout.Origin.x, BattleArenaLayout.Origin.y - cell.y);
    Vector3 Center(Vector3Int cell) => floor.GetCellCenterWorld(cell);

    internal void Configure(GameManager manager, CustomLayout layout)
    {
        game = manager;
        map = layout;
        walls = manager.indestructibleTilemap;
        blocks = manager.destructibleTilemap;
        floor = manager.groundTilemap;
        manager.Hazards = this;
        if (map.Icy) (fragile, cracked, hole) = (ice[0], ice[1], ice[2]);
        occupants = new ContactFilter2D { useTriggers = true };
        occupants.SetLayerMask(LayerMask.GetMask("Player", "Louie", "Bomb", "Item", "Enemy"));
        flames = new ContactFilter2D { useTriggers = true };
        flames.SetLayerMask(LayerMask.GetMask("Explosion"));
        speaker = gameObject.AddComponent<AudioSource>();
        speaker.playOnAwake = false;

        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            var cell = Cell(x, y);
            switch (map.Gimmick(x, y))
            {
                case StageGimmick.Fragile:
                    floors.Add(cell, new Floor());
                    floor.SetTile(cell, fragile);
                    break;
                case StageGimmick.HiddenFragile: floors.Add(cell, new Floor { hidden = true }); break;
                case StageGimmick.Push: walls.SetTile(cell, push); break;
                case StageGimmick.Hole: walls.SetTile(cell, hole); break;
                case StageGimmick.Explosive: explosives.Add(cell); blocks.SetTile(cell, explosive); break;
                case StageGimmick.Rocket: blocks.SetTile(cell, rocketBlock); break;
                case StageGimmick.ShockAcross: AddShocker(cell, false); break;
                case StageGimmick.ShockUpright: AddShocker(cell, true); break;
                case StageGimmick.Torch:
                    walls.SetTile(cell, blocker);
                    var light = Draw("Torch", Center(cell) + Vector3.up * 0.25f, torch[0], 4);
                    light.transform.SetParent(transform, true);
                    torches.Add(light);
                    break;
                case StageGimmick.Penguin:
                    walls.SetTile(cell, blocker);
                    penguins.Add(new Penguin { cell = cell, readyAt = Random.Range(5f, 10f), body = Draw("Penguin", Center(cell) + Vector3.up * TallLift, penguinStand[0], 5) });
                    break;
                case StageGimmick.SnowBall:
                    balls.Add(new Ball { cell = cell, body = Draw("Snowball", Center(cell) + Vector3.up * SnowLift, snow[0], 5) });
                    break;
                case StageGimmick.Springboard: AddSpring(cell); break;
                case StageGimmick.Barrel:
                    for (int i = 0; i < 9; i++) walls.SetTile(cell + Around(i), barrelWhole[i]);
                    barrels.Add(new Barrel { cell = cell });
                    break;
                case StageGimmick.Igloo:
                    for (int i = 0; i < 9; i++) (i is 0 or 2 or 6 or 8 ? walls : floor).SetTile(cell + Around(i), igloo[i]);
                    igloos.Add(new Igloo { cell = cell, roof = Draw("Roof", Center(cell) + Vector3.up * TallLift, roof, 11),
                        fronts = new[] { Draw("Front", Center(cell + Vector3Int.left), iglooFronts[0], FrontOrder), Draw("Front", Center(cell + Vector3Int.right), iglooFronts[1], FrontOrder) } });
                    break;
            }
        }
        nextPenguin = Random.Range(4f, 6f);
        ConfigureRules();
    }

    static Vector3Int Around(int index) => new(index % 3 - 1, 1 - index / 3, 0);

    BoxCollider2D springBounds;

    // Its jumps cross the borders of the arena like the ones of the geysers.
    void AddSpring(Vector3Int cell)
    {
        if (!springBounds)
        {
            springBounds = new GameObject("Spring Bounds") { layer = LayerMask.NameToLayer("Ignore Raycast") }.AddComponent<BoxCollider2D>();
            springBounds.transform.SetParent(transform, false);
            springBounds.transform.position = (Center(Cell(0, 0)) + Center(Cell(CustomStage.Width - 1, CustomStage.Height - 1))) * 0.5f;
            springBounds.isTrigger = true;
            springBounds.size = new Vector2(CustomStage.Width, CustomStage.Height + 1.2f);
        }
        var spring = Instantiate(springboard, Center(cell), Quaternion.identity, transform);
        spring.name = "Springboard";
        spring.ConfigureArena(springBounds);
        spring.Launching += () => Raise(Act.Spring, cell);
        springs.Add(cell, spring);
    }

    void AddShocker(Vector3Int cell, bool upright)
    {
        var side = upright ? Vector3Int.up : Vector3Int.right;
        walls.SetTile(cell + side, pole);
        walls.SetTile(cell - side, pole);
        var spark = Draw("Shock", Center(cell), lightning[0], 10);
        if (upright) spark.transform.rotation = Quaternion.Euler(0, 0, 90);
        spark.enabled = false;
        shockers.Add(new Shocker { cell = cell, upright = upright, nextAt = Random.Range(5f, 10f), spark = spark });
    }

    // Who hides under a roof or in a bush has to see the mark as well.
    int MarkOrder(Vector3Int cell)
    {
        if (Gimmick(cell) is StageGimmick.BushOpen or StageGimmick.BushClosed) return 21;
        foreach (var igloo in igloos)
            if (Mathf.Abs(igloo.cell.x - cell.x) <= 1 && Mathf.Abs(igloo.cell.y - cell.y) <= 1) return 21;
        return 2;
    }

    SpriteRenderer Draw(string label, Vector3 position, Sprite sprite, int order)
    {
        var item = new GameObject(label).AddComponent<SpriteRenderer>();
        item.transform.SetParent(transform, false);
        item.transform.position = position;
        item.sprite = sprite;
        item.sortingOrder = order;
        return item;
    }

    void OnDestroy()
    {
        if (game && game.Hazards == this) game.Hazards = null;
        CalmCamera();
    }

    // ----- Messages -----

    void Raise(Act act, Vector3Int cell = default, Vector2 direction = default, float value = 0f, Vector3Int[] path = null)
    {
        if (!Server) return;
        Present(act, cell, direction, value, path);
        BombermanNetworkManager.SendBattleFeedback(Feedback, cell: cell, value: value, direction: direction, steps: (int)act, path: path);
    }

    internal void Present(Act act, Vector3Int cell, Vector2 direction, float value, Vector3Int[] path)
    {
        switch (act)
        {
            case Act.Crack:
                if (!floors.TryGetValue(cell, out var thin)) return;
                thin.cracked = true;
                floor.SetTile(cell, cracked);
                Play(crackSfx);
                break;
            case Act.Sink:
                walls.SetTile(cell, hole);
                if (floors.TryGetValue(cell, out var gone)) { gone.sinking = false; gone.cracked = true; gone.mendAt = gone.hidden ? 0f : Time.time + HoleSeconds; }
                Play(crackSfx);
                break;
            case Act.Mend:
                if (walls.GetTile(cell) == hole) walls.SetTile(cell, null);
                floor.SetTile(cell, fragile);
                if (floors.TryGetValue(cell, out var mended)) { mended.cracked = false; mended.mendAt = 0f; }
                break;
            case Act.Slide: StartSlide(cell, cell + Vector3Int.RoundToInt(direction)); break;
            case Act.Shock:
                foreach (var shocker in shockers) if (shocker.cell == cell) shocker.start = Time.time;
                break;
            case Act.Rocket:
                if (path is { Length: 1 }) Launch(cell, path[0], value > 0f);
                break;
            case Act.Post:
                foreach (var barrel in barrels) if (barrel.cell == cell) BreakPost(barrel, direction.x < 0f);
                break;
            case Act.Barrel:
                foreach (var barrel in barrels) if (barrel.cell == cell && !barrel.falling) Drop(barrel);
                break;
            case Act.Roof:
                foreach (var item in igloos) if (item.cell == cell) { item.start = Time.time; }
                break;
            case Act.Snow:
                foreach (var ball in balls) if (ball.cell == cell && !ball.rolling) Release(ball);
                break;
            case Act.Restore: Restore(path); break;
            case Act.Spring:
                if (!Server && springs.TryGetValue(cell, out var spring)) spring.ShowLaunch();
                break;
            default: PresentRule(act, cell, direction, value, path); break;
        }
    }

    void Play(AudioClip clip, float volume = 1f)
    {
        if (clip) BombermanNetworkManager.CoopMachineSound(clip, volume);
        if (clip && !Application.isBatchMode) speaker.PlayOneShot(clip, GameAudioSettings.ApplySfxVolume(volume));
    }

    // ----- What changed, for whoever starts watching later -----

    internal Vector3Int[] Snapshot()
    {
        scratch.Clear();
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            var cell = Cell(x, y);
            char symbol = map.Gimmick(x, y);
            var wall = walls.GetTile(cell);
            if (wall == push && symbol != StageGimmick.Push) scratch.Add(new Vector3Int(x, y, 1));
            else if (wall == hole && symbol != StageGimmick.Hole) scratch.Add(new Vector3Int(x, y, 2));
            else if (!wall && symbol is StageGimmick.Push or StageGimmick.Hole) scratch.Add(new Vector3Int(x, y, 3));
            else if (floors.TryGetValue(cell, out var thin) && thin.cracked) scratch.Add(new Vector3Int(x, y, 4));
        }
        for (int i = 0; i < barrels.Count; i++)
        {
            if (barrels[i].falling) scratch.Add(new Vector3Int(i, 0, 5));
            else if (barrels[i].left) scratch.Add(new Vector3Int(i, 0, 6));
            else if (barrels[i].right) scratch.Add(new Vector3Int(i, 0, 7));
        }
        for (int i = 0; i < balls.Count; i++) if (balls[i].rolling) scratch.Add(new Vector3Int(i, 0, 8));
        return scratch.Count == 0 ? null : scratch.ToArray();
    }

    // The same changes for the peers, who built the arena from its drawing.
    internal void Share(Vector3Int[] path)
    {
        if (path is { Length: > 0 }) BombermanNetworkManager.SendBattleFeedback(Feedback, cell: default, value: 0f, direction: default, steps: (int)Act.Restore, path: path);
    }

    void Restore(Vector3Int[] path)
    {
        if (path == null) return;
        foreach (var item in path)
        {
            if (item.z == 8)
            {
                if (item.x < balls.Count) LoseBall(balls[item.x]);
                continue;
            }
            if (item.z >= 5)
            {
                if (item.x >= barrels.Count) continue;
                var barrel = barrels[item.x];
                if (item.z == 5) { barrel.falling = true; barrel.start = -100f; ClearBarrel(barrel); }
                else BreakPost(barrel, item.z == 6);
                continue;
            }
            var cell = Cell(item.x, item.y);
            if (item.z == 4) { floors[cell].cracked = true; floor.SetTile(cell, cracked); }
            else walls.SetTile(cell, item.z == 1 ? push : item.z == 2 ? hole : null);
        }
    }

    // ----- Fire on the pieces -----

    public bool HandleExplosionHit(BombController source, Vector2 hitWorldPos, Vector3Int cell, TileBase tile)
    {
        if (!Server) return false;
        if (tile == push) { TryPush(cell, hitWorldPos); return true; }
        if (tile == blocker)
        {
            // A penguin that feels the fire shoots at once.
            foreach (var penguin in penguins)
                if (penguin.cell == cell && Time.time > penguin.start + 5f) { penguin.readyAt = 0f; nextPenguin = 0f; }
            return true;
        }
        foreach (var item in igloos)
        {
            var side = cell - item.cell;
            if (Mathf.Abs(side.x) > 1 || Mathf.Abs(side.y) > 1) continue;
            return true;
        }
        foreach (var barrel in barrels)
        {
            var offset = cell - barrel.cell;
            if (barrel.falling || Mathf.Abs(offset.x) != 1 || Mathf.Abs(offset.y) > 1) continue;
            if (offset.x < 0 ? barrel.left : barrel.right) continue;
            Raise(Act.Post, barrel.cell, new Vector2(offset.x, 0f));
            if (!barrel.left || !barrel.right) return true;
            Warn(barrel);
            Raise(Act.Barrel, barrel.cell);
            return true;
        }
        return false;
    }

    public bool HandleHit(BombController source, Vector2 worldPos, Vector3Int cell)
    {
        if (!Server || !source) return false;
        var tile = blocks.GetTile(cell);
        if (tile == explosive)
        {
            source.ClearDestructibleForEffect(worldPos, spawnDestructiblePrefab: false, spawnHiddenObject: false);
            lit[cell] = Time.time + ExplosiveDelay;
            return true;
        }
        if (tile != rocketBlock) return false;
        source.ClearDestructibleForEffect(worldPos, spawnDestructiblePrefab: false);
        if (TryPickTarget(out var target)) Raise(Act.Rocket, cell, path: new[] { target });
        return true;
    }

    // Mounts and enemies have a BombController too, but only a player tells the clients about the fire.
    static BombController AnySource()
    {
        foreach (var source in FrameObjectCache<BombController>.Active())
            if (source && source.CompareTag("Player") && (!NetSync.IsServer || source.TryGetComponent<NetworkBombFx>(out _))) return source;
        return null;
    }

    bool Occupied(Vector3Int cell, float size = 0.5f) => Physics2D.OverlapBox(Center(cell), Vector2.one * size, 0f, occupants, hits) > 0;

    // A cell may only turn solid when no body reaches into it. A step asks for a free
    // box of 0.6 tiles around the player, so a wall closer than 0.8 refuses every step and holds the player.
    // The fragile floor of the campaign waits the same way.
    internal static bool Clears(Vector2 player, Vector2 cell) => Mathf.Abs(player.x - cell.x) >= 0.82f || Mathf.Abs(player.y - cell.y) >= 0.82f;

    bool PlayerInTheWay(Vector3Int cell)
    {
        foreach (var player in World3RoomProgressionController.GetPlayers())
            if (player && !player.isDead && player.CompareTag("Player") && player.gameObject.activeInHierarchy &&
                !Clears(Position(player), Center(cell))) return true;
        return false;
    }

    void TryPush(Vector3Int cell, Vector2 hitFrom)
    {
        var away = (Vector2)Center(cell) - hitFrom;
        if (away.sqrMagnitude < 0.01f) return;
        var step = Mathf.Abs(away.x) >= Mathf.Abs(away.y) ? new Vector3Int(away.x > 0 ? 1 : -1, 0, 0) : new Vector3Int(0, away.y > 0 ? 1 : -1, 0);
        var to = cell + step;
        foreach (var slider in sliders) if (slider.to == cell || slider.to == to) return;
        if (!InBounds(to) || blocks.HasTile(to) || !floor.HasTile(to)) return;
        var wall = walls.GetTile(to);
        // Devices on the floor keep working, so nothing may stop on them.
        if (wall ? wall != hole : Gimmick(to) is not (CustomStage.Empty or StageGimmick.Push or StageGimmick.Hole) || Occupied(to) || PlayerInTheWay(to)) return;
        Raise(Act.Slide, cell, (Vector2Int)step);
    }

    void StartSlide(Vector3Int from, Vector3Int to)
    {
        if (walls.GetTile(from) == push) walls.SetTile(from, null);
        // The goal is solid from the start, so nobody steps in front of the block.
        if (!walls.HasTile(to)) walls.SetTile(to, blocker);
        sliders.Add(new Slider { from = from, to = to, start = Time.time, body = Draw("Sliding block", Center(from), StagePainter.Picture(push), 1) });
    }

    // ----- Every frame -----

    void Update()
    {
        if (map == null || GamePauseController.IsPaused) return;
        float now = Time.time;
        for (int i = sliders.Count - 1; i >= 0; i--) Slide(i, now);
        foreach (var shocker in shockers) Spark(shocker, now);
        foreach (var penguin in penguins) Pose(penguin, now);
        for (int i = shots.Count - 1; i >= 0; i--) Fly(i, now);
        foreach (var barrel in barrels) if (barrel.falling && barrel.body) Roll(barrel, now);
        foreach (var ball in balls) if (ball.rolling && ball.body) RollDown(ball, now);
        foreach (var item in igloos) Lift(item, now);
        for (int i = torches.Count - 1; i >= 0; i--)
        {
            // Sudden Death buries a torch, and its light with it.
            if (walls.GetTile(floor.WorldToCell(torches[i].transform.position)) != blocker) { torches[i].gameObject.SetActive(false); torches.RemoveAt(i); continue; }
            torches[i].sprite = torch[(int)(now * 10f + i) % torch.Length];
        }
        DrawRules(now);
        if (!Server) return;
        FirePenguins(now);
        BlowUp(now);
        TickRules(now);
    }

    void FixedUpdate()
    {
        if (map == null || !Server) return;
        if (floors.Count > 0) WatchFloors();
        foreach (var ball in balls)
        {
            if (ball.rolling || game.IntroIsRunning) continue;
            // Only the loss of the block right below lets it go, as in stage 3-5.
            bool held = blocks.HasTile(ball.cell);
            if (ball.held && !held) Raise(Act.Snow, ball.cell);
            ball.held = held;
        }
        foreach (var item in igloos)
            if (Time.time > item.start + RoofSeconds && BlewUpAt(Center(item.cell))) Raise(Act.Roof, item.cell);
    }

    readonly Collider2D[] fires = new Collider2D[8];

    // Only a bomb that goes off right here counts, not the fire that passes by.
    bool BlewUpAt(Vector2 place)
    {
        int count = Physics2D.OverlapBox(place, Vector2.one * 0.5f, 0f, flames, fires);
        for (int i = 0; i < count; i++)
            if (fires[i].GetComponentInParent<BombExplosion>() is { CurrentPart: BombExplosion.ExplosionPart.Start } fire &&
                ((Vector2)fire.transform.position - place).sqrMagnitude < 0.1f) return true;
        return false;
    }

    static bool OnFoot(MovementController player) => player && !player.isDead && player.CompareTag("Player") &&
        player.gameObject.activeInHierarchy && player.TryGetComponent<Collider2D>(out var body) && body.enabled;

    static Vector2 Position(MovementController player) => player.Rigidbody ? player.Rigidbody.position : (Vector2)player.transform.position;

    void WatchFloors()
    {
        foreach (var player in World3RoomProgressionController.GetPlayers())
        {
            if (!OnFoot(player)) continue;
            var cell = floor.WorldToCell(Position(player));
            if (feet.TryGetValue(player, out var last) && last == cell) continue;
            feet[player] = cell;
            if (!floors.TryGetValue(cell, out var thin) || walls.HasTile(cell)) continue;
            if (!thin.cracked) Raise(Act.Crack, cell);
            else thin.sinking = true;
        }
        foreach (var pair in floors)
        {
            var thin = pair.Value;
            if (thin.sinking) { if (!walls.HasTile(pair.Key) && !Occupied(pair.Key, 0.96f) && !PlayerInTheWay(pair.Key)) { scratch.Clear(); Raise(Act.Sink, pair.Key); return; } }
            else if (thin.mendAt > 0f && Time.time >= thin.mendAt)
            {
                // A block that fell in closes the hole for good, and so does Sudden Death.
                if (walls.GetTile(pair.Key) == hole) { Raise(Act.Mend, pair.Key); return; }
                thin.mendAt = 0f;
            }
        }
    }

    static Sprite[] fill;
    static Sprite[] Fill
    {
        get
        {
            if (fill != null && fill[0]) return fill;
            var sheet = Resources.Load<Texture2D>("StageEditor/FillHole");
            fill = new Sprite[sheet.width / 16];
            for (int i = 0; i < fill.Length; i++) fill[i] = Sprite.Create(sheet, new Rect(i * 16, 0, 16, 16), Vector2.one * 0.5f, 16f, 0, SpriteMeshType.FullRect);
            return fill;
        }
    }

    void Slide(int index, float now)
    {
        var slider = sliders[index];
        float progress = Mathf.Clamp01((now - slider.start) / SlideSeconds);
        slider.body.transform.position = Vector3.Lerp(Center(slider.from), Center(slider.to), progress);
        if (progress < 1f) return;
        var wall = walls.GetTile(slider.to);
        // It drops into the hole the way it does in stage 2-5.
        int frame = (int)((now - slider.start - SlideSeconds) / FillFrame);
        if (wall == hole && frame < Fill.Length) { slider.body.sprite = Fill[frame]; return; }
        Destroy(slider.body.gameObject);
        sliders.RemoveAt(index);
        if (wall == blocker) walls.SetTile(slider.to, push);
        else if (wall == hole)
        {
            walls.SetTile(slider.to, null);
            // The block became floor.
            floors.Remove(slider.to);
            int x = slider.to.x - BattleArenaLayout.Origin.x, y = BattleArenaLayout.Origin.y - slider.to.y;
            floor.SetTile(slider.to, StageTiles.Ground(map, x, y));
        }
    }

    void Spark(Shocker shocker, float now)
    {
        if (Server && now >= shocker.nextAt)
        {
            shocker.nextAt = now + Random.Range(8f, 14f);
            if (!walls.HasTile(shocker.cell))
            {
                game.ArenaWarnings?.Announce(Vector2Int.RoundToInt((Vector2)Center(shocker.cell)), now, ShockWarning, ShockSeconds);
                Raise(Act.Shock, shocker.cell);
            }
        }
        float age = now - shocker.start;
        bool warning = age < ShockWarning, live = age >= ShockWarning && age < ShockWarning + ShockSeconds;
        int frame = (int)(age * 10f) & 1;
        var side = shocker.upright ? Vector3Int.up : Vector3Int.right;
        var face = warning && frame == 0 ? poleLit : pole;
        foreach (var end in new[] { shocker.cell + side, shocker.cell - side })
        {
            var wall = walls.GetTile(end);
            if (wall != face && (wall == pole || wall == poleLit)) walls.SetTile(end, face);
        }
        if (live && !shocker.spark.enabled) Play(shockSfx);
        shocker.spark.enabled = live;
        if (!live) return;
        shocker.spark.sprite = lightning[frame];
        if (Server) Hurt(Center(shocker.cell), 0.45f);
    }

    static void Hurt(Vector2 center, float reach)
    {
        foreach (var player in World3RoomProgressionController.GetPlayers())
            if (player && !player.isDead && player.CompareTag("Player") && Vector2.Distance(Position(player), center) <= reach)
                PlayerMountCompanion.HurtPlayer(player, 1);
    }

    void BlowUp(float now)
    {
        // Sudden Death takes some of them away without fire.
        if (explosives.Count > 0 && Time.frameCount % 30 == 0) explosives.RemoveWhere(cell => blocks.GetTile(cell) != explosive && !lit.ContainsKey(cell));
        if (lit.Count == 0) return;
        scratch.Clear();
        foreach (var pair in lit) if (now >= pair.Value) scratch.Add(pair.Key);
        var ready = scratch.ToArray();
        foreach (var cell in ready)
        {
            lit.Remove(cell);
            explosives.Remove(cell);
            var source = AnySource();
            if (!source) continue;
            source.PlayExplosionSfxExclusive(speaker, ExplosiveRadius, pierce: true);
            source.SpawnExplosionCrossForEffect(Center(cell), ExplosiveRadius, pierce: true);
        }
    }

    internal float SecondsUntilLit(Vector3Int cell) => lit.TryGetValue(cell, out float at) ? Mathf.Max(0f, at - Time.time) : float.PositiveInfinity;

    // ----- Rockets -----

    bool TryPickTarget(out Vector3Int target)
    {
        scratch.Clear();
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
            if (!walls.HasTile(Cell(x, y))) scratch.Add(Cell(x, y));
        target = scratch.Count > 0 ? scratch[Random.Range(0, scratch.Count)] : default;
        return scratch.Count > 0;
    }

    void FirePenguins(float now)
    {
        if (penguins.Count == 0 || now < nextPenguin) return;
        Penguin chosen = null;
        int ready = 0;
        foreach (var penguin in penguins)
            if (now >= penguin.readyAt && walls.GetTile(penguin.cell) == blocker && Random.Range(0, ++ready) == 0) chosen = penguin;
        if (chosen == null || !TryPickTarget(out var target)) return;
        nextPenguin = now + Random.Range(3f, 5f);
        chosen.readyAt = now + Random.Range(10f, 16f);
        Raise(Act.Rocket, chosen.cell, value: 1f, path: new[] { target });
    }

    void Pose(Penguin penguin, float now)
    {
        if (walls.GetTile(penguin.cell) != blocker) { if (penguin.body) Destroy(penguin.body.gameObject); penguin.body = null; return; }
        if (!penguin.body) return;
        float age = now - penguin.start;
        if (age >= 5f) { penguin.body.sprite = (age < 9f ? penguinReload : penguinStand)[0]; return; }
        int pose = 0;
        while (pose < penguinSeconds.Length && age >= penguinSeconds[pose]) age -= penguinSeconds[pose++];
        penguin.body.sprite = penguinLaunch[pose];
    }

    // The same trail as in stage 3-5: each puff stays where the rocket left it and only sinks a little.
    void Smoke(Shot shot, float now, bool rising)
    {
        foreach (var puff in shot.puffs)
        {
            if (!puff.body.enabled) continue;
            float part = (now - puff.start) / RocketPenguinController.SmokeSeconds;
            puff.body.enabled = part < 1f;
            if (part >= 1f) continue;
            puff.body.sprite = dartSmoke[(int)(part * dartSmoke.Length)];
            puff.body.transform.position = puff.from + Vector3.down * (RocketPenguinController.SmokeSinkTiles * part);
        }
        float rise = shot.body.transform.position.y - shot.from.y;
        if (!rising || rise < shot.nextPuffAt) return;
        shot.nextPuffAt = rise + RocketPenguinController.SmokeGapTiles(rise);
        var next = shot.puffs[shot.nextPuff++ % shot.puffs.Length];
        next.start = now;
        next.body.enabled = true;
        next.body.sprite = dartSmoke[0];
        next.body.sortingOrder = rise < 3f ? 3 : shot.body.sortingOrder - 1; // The first one still touches the penguin, and stays behind it.
        next.body.transform.position = next.from = shot.body.transform.position + Vector3.down;
    }

    void Launch(Vector3Int from, Vector3Int to, bool dart)
    {
        foreach (var penguin in penguins) if (dart && penguin.cell == from) penguin.start = Time.time;
        shots.Add(new Shot
        {
            from = Center(from) + Vector3.up * (dart ? TallLift : 0.25f), to = Center(to), dart = dart, start = Time.time + (dart ? PenguinPreparation : 0f), phase = -1,
            body = Draw("Rocket", Center(from) + Vector3.up * (dart ? TallLift : 0.25f), (dart ? dartUp : rocketUp)[0], dart ? 4 : 12), mark = Draw("Target", Center(to), (dart ? dartTarget : rocketTarget)[0], MarkOrder(to))
        });
        shots[^1].mark.enabled = false;
        if (!dart) return;
        shots[^1].nextPuffAt = RocketPenguinController.FirstSmokeTiles;
        shots[^1].puffs = new Puff[RocketPenguinController.SmokePuffs];
        for (int i = 0; i < shots[^1].puffs.Length; i++)
        {
            shots[^1].puffs[i] = new Puff { body = Draw("Smoke", shots[^1].from, dartSmoke[0], 3) };
            shots[^1].puffs[i].body.enabled = false;
        }
    }

    static Sprite Frame(Sprite[] frames, float age, float speed = 10f) => frames[(int)(Mathf.Max(0f, age) * speed) % frames.Length];

    void Fly(int index, float now)
    {
        var shot = shots[index];
        float age = now - shot.start, boom = shot.dart ? 0.5f : 0.25f, show = shot.dart ? RocketPenguinController.ImpactSeconds : boom;
        int phase = age < 0f ? -1 : age < RocketRise ? 0 : age < RocketImpact - 1f ? 1 : age < RocketImpact ? 2 : age < RocketImpact + show ? 3 : 4;
        if (Server && !shot.noticed && age >= RocketImpact - RocketNotice)
        {
            // COMs only need the spot when it starts to matter.
            shot.noticed = true;
            game.ArenaWarnings?.Announce(Vector2Int.RoundToInt((Vector2)shot.to), now, RocketNotice, boom);
        }
        if (phase != shot.phase)
        {
            shot.phase = phase;
            shot.mark.enabled = phase is 1 or 2;
            shot.body.enabled = phase is not 1;
            if (phase == 0) Play(launchSfx, 0.6f);
            if (phase == 2) Play(descendSfx, 0.6f);
            if (phase == 3)
            {
                Play(boomSfx, 1.5f);
                if (Server && AnySource() is { } source && source) source.StrikeTileForEffect(shot.to, boom);
            }
            if (phase == 4)
            {
                Destroy(shot.body.gameObject);
                Destroy(shot.mark.gameObject);
                if (shot.puffs != null) foreach (var puff in shot.puffs) Destroy(puff.body.gameObject);
                shots.RemoveAt(index);
                return;
            }
        }
        // The cross of the penguin only flashes when the rocket is about to land.
        if (shot.mark.enabled) shot.mark.sprite = shot.dart ? dartTarget[age > RocketImpact - MarkFlash ? (int)(age * 14f) % dartTarget.Length : 0]
            : Frame(rocketTarget, age, age > RocketImpact - 2f ? 10f : 5f);
        if (phase == 0)
        {
            shot.body.sprite = Frame(shot.dart ? dartUp : rocketUp, age);
            float rise = 12f * age * age;
            shot.body.transform.position = shot.from + Vector3.up * rise;
            // It leaves from the back of the penguin, as in stage 3-5, and passes over the rest of the arena.
            if (rise > 2f) shot.body.sortingOrder = 12;
        }
        else if (phase == 2)
        {
            shot.body.sprite = Frame(shot.dart ? dartDown : rocketDown, age);
            shot.body.transform.position = shot.to + Vector3.up * (0.25f + 12f * (RocketImpact - age));
        }
        else if (phase == 3)
        {
            var frames = shot.dart ? dartBoom : rocketBoom;
            shot.body.sprite = frames[Mathf.Min(frames.Length - 1, (int)((age - RocketImpact) / show * frames.Length))];
            shot.body.transform.position = shot.to + Vector3.up * 0.25f;
        }
        if (shot.puffs != null) Smoke(shot, now, phase == 0);
    }

    // ----- Barrel -----

    void BreakPost(Barrel barrel, bool left)
    {
        if (left) barrel.left = true; else barrel.right = true;
        for (int i = left ? 0 : 2; i < 9; i += 3)
            if (walls.GetTile(barrel.cell + Around(i)) == barrelWhole[i]) walls.SetTile(barrel.cell + Around(i), barrelBare[i]);
        Play(crackSfx);
    }

    static int LastRow => BattleArenaLayout.Origin.y - CustomStage.Height;

    // The barrel bounces down the arena and leaves at the bottom.
    float BarrelY(Barrel barrel, float age) => Center(barrel.cell).y - age / BarrelBounce * BarrelDrop;

    void Warn(Barrel barrel)
    {
        if (game.ArenaWarnings == null) return;
        for (int y = barrel.cell.y; y > LastRow; y--)
        for (int x = -1; x <= 1; x++)
            game.ArenaWarnings.Announce(Vector2Int.RoundToInt((Vector2)Center(new Vector3Int(barrel.cell.x + x, y, 0))), Time.time,
                Mathf.Max(0f, (barrel.cell.y - y - 1) * BarrelBounce / BarrelDrop), 0.6f);
    }

    void ClearBarrel(Barrel barrel)
    {
        for (int i = 0; i < 9; i++)
        {
            var wall = walls.GetTile(barrel.cell + Around(i));
            if (wall && (wall == barrelBare[i] || wall == barrelWhole[i])) walls.SetTile(barrel.cell + Around(i), null);
        }
    }

    void Drop(Barrel barrel)
    {
        ClearBarrel(barrel);
        barrel.falling = true;
        barrel.start = Time.time;
        barrel.body = Draw("Barrel", Center(barrel.cell), barrelRoll[0], 13);
        Play(barrelSfx);
    }

    void Roll(Barrel barrel, float now)
    {
        float age = now - barrel.start, before = BarrelY(barrel, Mathf.Max(0f, age - Time.deltaTime)), y = BarrelY(barrel, age);
        float hop = Mathf.Repeat(age / BarrelBounce, 1f);
        if ((int)(age / BarrelBounce) != (int)(Mathf.Max(0f, age - Time.deltaTime) / BarrelBounce)) Play(barrelSfx);
        barrel.body.transform.position = new Vector3(Center(barrel.cell).x, y + 4f * BarrelHeight * hop * (1f - hop), 0f);
        barrel.body.sprite = Frame(barrelRoll, age);
        if (Server) Crush(barrel, y - 0.75f, before + 0.75f);
        if (y > Center(new Vector3Int(barrel.cell.x, LastRow, 0)).y) return;
        Destroy(barrel.body.gameObject);
        barrel.body = null;
    }

    void Crush(Barrel barrel, float bottom, float top)
    {
        float x = Center(barrel.cell).x;
        bool Under(Vector2 point) => Mathf.Abs(point.x - x) <= 1.25f && point.y >= bottom && point.y <= top;
        foreach (var player in World3RoomProgressionController.GetPlayers())
        {
            if (!OnFoot(player) || barrel.crushed.Contains(player) || !Under(Position(player))) continue;
            if (!player.TryGetComponent<StunReceiver>(out var stun)) stun = player.gameObject.AddComponent<StunReceiver>();
            if (stun.TryCrushStun(BarrelStun)) barrel.crushed.Add(player);
        }
        foreach (var enemy in FrameObjectCache<EnemyMovementController>.Active())
            if (enemy && !barrel.crushed.Contains(enemy) && Under(enemy.TryGetComponent<Rigidbody2D>(out var body) ? body.position : (Vector2)enemy.transform.position) &&
                enemy.TryBarrelCrushStun(BarrelStun)) barrel.crushed.Add(enemy);
        // The bombers that are bosses lose a life, as in stage 3-4.
        foreach (var boss in FrameObjectCache<MovementController>.Active())
            if (boss && !boss.CompareTag("Player") && !boss.isDead && !PlayerMountCompanion.IsRidden(boss) && !barrel.crushed.Contains(boss) && Under(Position(boss)) &&
                boss.TryGetComponent<CharacterHealth>(out var health) && !health.IsInvulnerable)
            {
                barrel.crushed.Add(boss);
                health.TakeDamage(1, fromExplosion: true);
            }
        BlowBombs(Under);
    }

    readonly List<Bomb> bombs = new();

    void BlowBombs(Predicate<Vector2> where)
    {
        bombs.Clear();
        foreach (var bomb in Bomb.ActiveBombs)
            if (bomb && bomb.isActiveAndEnabled && !bomb.HasExploded && !bomb.IsBeingHeldByPowerGlove && !bomb.IsBeingPunched && where(bomb.GetLogicalPosition()))
                bombs.Add(bomb);
        foreach (var bomb in bombs) if (bomb && !bomb.HasExploded && bomb.Owner) bomb.Owner.ExplodeBomb(bomb.gameObject);
        bombs.Clear();
    }

    // ----- Snowball -----

    const float SnowSpeed = 4f;
    static readonly Vector2 snowReach = new(0.9f, 0.75f);

    const float SnowGain = 3f;

    // The same roll as in stage 3-5: louder than its recording, over and over until the ball is gone.
    void Rumble(Ball ball)
    {
        if (!snowSfx) return;
        var item = new GameObject("Snowball roll");
        item.transform.SetParent(transform, false);
        var voice = ball.voice = item.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;
        voice.loop = true;
        var louder = SnowBallTrap.Louder(snowSfx, SnowGain);
        voice.clip = louder ? louder : snowSfx;
        voice.volume = GameAudioSettings.ApplySfxVolume(1f);
        BombermanNetworkManager.CoopStartEnvironmentLoop(voice, snowSfx, SnowGain);
        if (!Application.isBatchMode) voice.Play();
        item.AddComponent<SnowBallSfxTail>().Initialize(voice, louder, false);
    }

    void Release(Ball ball)
    {
        ball.rolling = true;
        ball.start = Time.time;
        ball.body.sortingOrder = 13;
        Rumble(ball);
        if (!Server || game.ArenaWarnings == null) return;
        for (int y = ball.cell.y; y > LastRow; y--)
            game.ArenaWarnings.Announce(Vector2Int.RoundToInt((Vector2)Center(new Vector3Int(ball.cell.x, y, 0))), Time.time, Mathf.Max(0f, (ball.cell.y + SnowLift - y - 1) / SnowSpeed), 0.5f);
    }

    void LoseBall(Ball ball)
    {
        ball.rolling = true;
        if (ball.body) Destroy(ball.body.gameObject);
        ball.body = null;
        if (!ball.voice) return;
        // The turn that has begun is heard until its end.
        ball.voice.loop = false;
        BombermanNetworkManager.CoopEndEnvironmentLoop(ball.voice, true);
        ball.voice = null;
    }

    void RollDown(Ball ball, float now)
    {
        var before = ball.body.transform.position;
        var place = Center(ball.cell) + Vector3.up * (SnowLift - (now - ball.start) * SnowSpeed);
        ball.body.transform.position = place;
        ball.body.sprite = Frame(snow, now - ball.start);
        if (Server) SnowBallTrap.Sweep(before, place, snowReach);
        if (place.y < Center(new Vector3Int(ball.cell.x, LastRow - 1, 0)).y) LoseBall(ball);
    }

    // ----- Igloo -----

    const float RoofGravity = 16f, RoofJump = 8f, RoofBounce = 0.5f;
    static readonly float roofJumpSeconds = 2f * Mathf.Sqrt(2f * RoofJump / RoofGravity), roofBounceSeconds = 2f * Mathf.Sqrt(2f * RoofBounce / RoofGravity);
    static float RoofSeconds => roofJumpSeconds + roofBounceSeconds;

    void Lift(Igloo item, float now)
    {
        if (!item.roof) return;
        // Sudden Death buries the igloo.
        if (walls.HasTile(item.cell))
        {
            Destroy(item.roof.gameObject);
            foreach (var front in item.fronts) Destroy(front.gameObject);
            return;
        }
        foreach (var front in item.fronts) Cover(front);
        float age = now - item.start, height = 0f;
        if (age < roofJumpSeconds) height = Arc(RoofJump, age / roofJumpSeconds);
        else if (age < RoofSeconds) height = Arc(RoofBounce, (age - roofJumpSeconds) / roofBounceSeconds);
        if (age - Time.deltaTime < roofJumpSeconds && age >= roofJumpSeconds) Play(roofSfx);
        item.roof.transform.position = Center(item.cell) + Vector3.up * (TallLift + height);
    }

    const int FrontOrder = 10, BehindOrder = 1;

    // The lower bases cover whoever walks behind them, but not whoever stands beside or in front of them.
    void Cover(SpriteRenderer front)
    {
        bool behind = false, before = false;
        Vector2 place = front.transform.position;
        foreach (var body in FrameObjectCache<MovementController>.Active())
        {
            if (!body || body.isDead) continue;
            var away = (Vector2)body.transform.position - place;
            if (Mathf.Abs(away.x) > 1.5f || Mathf.Abs(away.y) > 2f) continue;
            if (away.y >= -0.5f) behind = true; else before = true;
        }
        front.sortingOrder = before && !behind ? BehindOrder : FrontOrder;
    }

    static float Arc(float height, float progress) => 4f * height * progress * (1f - progress);
}
