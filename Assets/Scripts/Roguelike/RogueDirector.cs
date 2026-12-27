using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;

// Runs one room where the game is decided: the fight, the prizes on the floor, the doors and the tricks of the bosses.
public sealed class RogueDirector : MonoBehaviour
{
    const float DoorSeconds = 3f, WaitSeconds = 10f, DealSeconds = 20f; // Friends get this long to follow, to make up their minds, and to accept a deal.
    static readonly Vector2Int[] ways = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

    public static RogueDirector Instance { get; private set; }
    public bool Harmed { get; set; }
    public bool Clearing => clearing;
    public bool Fighting => RogueRun.State.Phase == RoguePhase.Fight && !game.IntroIsRunning;

    GameManager game;
    CustomLayout map;
    Transform parent, floor;
    bool eliteClaimed, waiting, clearing, leaving;
    int shownRevision = -1, summoned;
    float clock, shine;
    readonly List<SpriteRenderer> portals = new();
    readonly Dictionary<string, SpriteRenderer> signs = new();
    static Dictionary<string, RogueFoe> kinds;

    public static void Create(GameManager game, CustomLayout map, Transform parent)
    {
        var director = game.gameObject.AddComponent<RogueDirector>();
        director.game = game;
        director.map = map;
        director.parent = parent;
        Instance = director;
    }

    void OnDestroy()
    {
        if (game) game.OnAllEnemiesDefeated -= Cleared;
        if (Instance == this) Instance = null;
    }

    IEnumerator Start()
    {
        game.OnAllEnemiesDefeated += Cleared;
        floor = new GameObject("RogueFloor").transform;
        floor.SetParent(parent, false);
        if (!RogueRun.IsBoss) yield break;
        while (!Body(StageBoss.PlayerId)) yield return null;
        RogueFoeBody.AdoptBoss(Body(StageBoss.PlayerId));
        yield return DropItems();
    }

    // Two things to fight for during a duel. The rival wants them too.
    public static readonly float[] ItemTimes = { 8f, 24f };

    IEnumerator DropItems()
    {
        var gifts = new List<ItemType> { ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.SpeedIncrese };
        if (!RogueRun.WorldStats.Has(RogueStat.noHearts)) gifts.Add(ItemType.Heart);
        float fought = 0f;
        foreach (float when in ItemTimes)
        {
            while (fought < when)
            {
                yield return null;
                if (Fighting) fought += Time.deltaTime;
            }
            int pick = Random.Range(0, gifts.Count);
            var prefab = AutoItemDatabase.Get(gifts[pick]);
            gifts.RemoveAt(pick);
            for (int tries = 0; prefab && tries < 12; tries++)
            {
                int cell = FreeCell(Vector3.zero, ItemGap, true);
                if (cell < 0) break;
                if (!game.TryReserveItemSpawnCell(BattleArenaLayout.Origin + new Vector3Int(cell % CustomStage.Width, -(cell / CustomStage.Width), 0))) continue;
                NetSpawn.Server(Instantiate(prefab, Center(cell), Quaternion.identity).gameObject);
                break;
            }
        }
    }

    // ----- People -----

    public static GameObject Body(int playerId)
    {
        foreach (var player in FrameObjectCache<MovementController>.Active())
            if (player && player.CompareTag("Player") && player.PlayerId == playerId) return player.gameObject;
        return null;
    }

    public static bool Alive(int playerId) => Body(playerId) is { } body && body && !body.GetComponent<MovementController>().isDead;
    public static int Life(int playerId) => Body(playerId) is { } body && body && body.TryGetComponent<CharacterHealth>(out var health) ? health.life : 1;
    public static bool Mounted(int playerId) => Body(playerId) is { } body && body && body.GetComponent<MovementController>().IsMounted;

    // The same way as touching the item on the floor.
    public static void Give(GameObject body, ItemType item)
    {
        var prefab = AutoItemDatabase.Get(item);
        if (!prefab || !body) return;
        var pickup = Instantiate(prefab, body.transform.position, Quaternion.identity);
        pickup.GiveTo(body);
    }

    // Moves a plain number of a player who may already be in the arena.
    public static void Shift(int playerId, GameObject body, RogueStat stat, int amount)
    {
        if (amount == 0 || stat is not (RogueStat.bombs or RogueStat.fire or RogueStat.speed or RogueStat.hearts)) return;
        var saved = PlayerPersistentStats.Get(playerId);
        if (!body)
        {
            switch (stat)
            {
                case RogueStat.bombs: saved.BombAmount = Mathf.Clamp(saved.BombAmount + amount, 1, PlayerPersistentStats.MaxBombAmount); break;
                case RogueStat.fire: saved.ExplosionRadius = Mathf.Clamp(saved.ExplosionRadius + amount, 1, PlayerPersistentStats.MaxExplosionRadius); break;
                case RogueStat.speed: saved.SpeedInternal = PlayerPersistentStats.ClampSpeedInternal(saved.SpeedInternal + amount * PlayerPersistentStats.SpeedStep); break;
                default: saved.Life = Mathf.Max(1, saved.Life + amount); break;
            }
            return;
        }
        var bombs = body.GetComponent<BombController>();
        switch (stat)
        {
            case RogueStat.bombs:
                int bombTarget = Mathf.Clamp(bombs.bombAmout + amount, 1, PlayerPersistentStats.MaxBombAmount);
                for (; bombs.bombAmout < bombTarget;) bombs.AddBomb();
                if (bombs.bombAmout > bombTarget) bombs.RemoveBombs(bombs.bombAmout - bombTarget);
                break;
            case RogueStat.fire: bombs.explosionRadius = Mathf.Clamp(bombs.explosionRadius + amount, 1, PlayerPersistentStats.MaxExplosionRadius); break;
            case RogueStat.speed: body.GetComponent<MovementController>().TryAddSpeedUp(amount * PlayerPersistentStats.SpeedStep); break;
            default:
                var health = body.GetComponent<CharacterHealth>();
                if (amount > 0) health.AddLife(amount);
                else health.life = Mathf.Max(1, health.life + amount);
                break;
        }
    }

    // ----- Enemies -----

    public static RogueFoe KindOf(string prefabName)
    {
        if (kinds == null)
        {
            kinds = new Dictionary<string, RogueFoe>();
            foreach (var list in new[] { RogueContent.Enemies, RogueContent.Elites })
                foreach (var foe in list)
                    if (StageFoe.Load(foe.id)?.prefab is { } prefab && prefab) kinds.TryAdd(prefab.name, foe);
        }
        return kinds.TryGetValue(prefabName, out var kind) ? kind : null;
    }

    // Only the first enemy on the marked place is the elite. Its helpers may walk over it later.
    public bool ClaimElite(Vector3 place, out RogueFoe kind)
    {
        kind = RogueRun.Plan?.eliteFoe;
        int cell = RogueRun.Plan?.elite ?? -1;
        if (eliteClaimed || cell < 0 || ((Vector2)(Center(cell) - place)).sqrMagnitude > 0.3f) return false;
        return eliteClaimed = true;
    }

    // Who may be called into the room of an elite or a boss. Every peer knows them before, to have their pictures ready.
    public static List<string> Helpers()
    {
        var result = new List<string>();
        if (!RogueRun.IsElite && !RogueRun.IsBoss) return result;
        var light = new List<RogueFoe>(System.Array.FindAll(RogueContent.Enemies, foe => System.Array.IndexOf(foe.worlds, RogueRun.World) >= 0 && foe.cost <= 2 && !foe.splits));
        var dice = RogueRooms.Dice(RogueRun.State.seed, RogueRun.State.room, 77);
        while (result.Count < 2 && light.Count > 0)
        {
            int pick = dice.Next(light.Count);
            if (StageFoe.Load(light[pick].id)) result.Add(light[pick].id);
            light.RemoveAt(pick);
        }
        return result;
    }

    public void Summon(Vector3 from, int count, bool small)
    {
        if (RogueRun.State.Phase != RoguePhase.Fight) return;
        // A fight that only grows is not a fight. Six at a time, twelve in a room.
        var light = Helpers();
        if (light.Count == 0) return;
        for (int i = 0; i < count && (small || RogueFoeBody.All.Count < 6 && summoned < 12); i++)
        {
            int cell = FreeCell(from, small ? 0f : 3f, !small);
            if (cell < 0) return;
            summoned++;
            var enemy = AdventureStage.Spawn(StageFoe.Load(light[Random.Range(0, light.Count)]).prefab, Center(cell), parent);
            if (small && enemy.TryGetComponent<RogueFoeBody>(out var body)) body.BeSmall();
            game.NotifyEnemySpawned();
        }
    }

    public void Blink(RogueFoeBody foe)
    {
        int cell = FreeCell(foe.transform.position, 4f, true);
        if (cell < 0 || !foe.Movement) return;
        StartCoroutine(Jump());

        IEnumerator Jump()
        {
            // The place shows first, so nobody is surprised by it.
            var mark = RogueArt.Draw("Blink", floor, Center(cell), RogueArt.Get(RogueArt.Mark.Portal), 3);
            for (float left = 0.8f; left > 0f; left -= Time.deltaTime)
            {
                mark.sprite = RogueArt.Get(RogueArt.Mark.Portal, (int)(left * 12f) % 4);
                yield return null;
            }
            Destroy(mark.gameObject);
            if (!foe || !foe.Health || foe.Health.IsDead) yield break;
            foe.transform.position = Center(cell);
            if (foe.TryGetComponent<Rigidbody2D>(out var body)) body.position = Center(cell);
            foe.Movement.RefreshPathAfterExternalTeleport();
        }
    }

    // ----- Fire from above -----

    public void Meteor()
    {
        // One of them always looks for a player. The rest cuts off the usual ways out.
        var cells = new List<int>();
        var targets = Standing();
        if (targets.Count > 0) cells.Add(Cell(targets[Random.Range(0, targets.Count)].transform.position));
        for (int i = 0; i < 2 + RogueRun.World; i++)
        {
            int cell = FreeCell(Vector3.zero, 0f, false);
            if (cell >= 0 && !cells.Contains(cell)) cells.Add(cell);
        }
        StartCoroutine(Strike(cells, 1.6f, true));
    }

    public void Cross(Vector3 place, int reach, float delay)
    {
        int middle = Cell(place);
        if (middle < 0) return;
        var cells = new List<int> { middle };
        foreach (var way in ways)
            for (int step = 1; step <= reach; step++)
            {
                int x = middle % CustomStage.Width + way.x * step, y = middle / CustomStage.Width + way.y * step;
                if (!Open(x, y)) break;
                cells.Add(y * CustomStage.Width + x);
            }
        StartCoroutine(Strike(cells, delay, false));
    }

    // Nobody should fall to something they could not see or hear. A rocket comes down on each marked tile,
    // or a bomb burns in the middle of them. Then the fire shows on every tile that hurts.
    IEnumerator Strike(List<int> cells, float delay, bool fromAbove)
    {
        var marks = new List<SpriteRenderer>();
        var falling = new List<SpriteRenderer>();
        var art = Rockets;
        foreach (int cell in cells)
        {
            marks.Add(RogueArt.Draw("Warning", floor, Center(cell), RogueArt.Get(RogueArt.Mark.Warning), MarkOrder));
            if (fromAbove && art) falling.Add(RogueArt.Draw("Meteor", floor, Center(cell) + Vector3.up * 14f, art.rocketDown[0], 125));
            game.ArenaWarnings?.Announce(Vector2Int.RoundToInt((Vector2)Center(cell)), Time.time, delay, 0.5f);
        }
        var bomb = fromAbove ? null : RogueArt.Draw("Trap", floor, Center(cells[0]), RogueBombs.Plain(0), MarkOrder + 1);
        if (fromAbove && art) Hear(art.descendSfx, 0.7f);
        else if (RogueSounds.All) Hear(RogueSounds.All.bombSet);
        for (float left = delay; left > 0f; left -= Time.deltaTime)
        {
            for (int i = 0; i < falling.Count; i++)
            {
                falling[i].sprite = art.rocketDown[(int)(left * 12f) % art.rocketDown.Length];
                falling[i].transform.position = Center(cells[i]) + Vector3.up * (0.25f + 11f * left);
            }
            if (bomb) bomb.sprite = RogueBombs.Plain((int)(left * (left < 0.5f ? 12f : 6f)));
            // Faster as it comes closer.
            int frame = (int)(left * (left < 0.5f ? 16f : 8f)) % 2;
            foreach (var mark in marks) mark.sprite = RogueArt.Get(RogueArt.Mark.Warning, frame);
            yield return null;
        }
        foreach (var mark in marks) Destroy(mark.gameObject);
        foreach (var rocket in falling) Destroy(rocket.gameObject);
        if (bomb) Destroy(bomb.gameObject);
        if (RogueRun.State.Phase != RoguePhase.Fight || Source() is not { } source) yield break;
        RogueCombat.Hostile = true;
        try { foreach (int cell in cells) source.StrikeTileForEffect(Center(cell), BlastSeconds); }
        finally { RogueCombat.Hostile = false; }
        if (!art) yield break;
        Hear(art.boomSfx, 1.2f);
        var fires = new List<SpriteRenderer>();
        foreach (int cell in cells) fires.Add(RogueArt.Draw("Fire", floor, Center(cell) + Vector3.up * 0.25f, art.rocketBoom[0], 21));
        for (float age = 0f; age < BlastSeconds; age += Time.deltaTime)
        {
            foreach (var fire in fires) fire.sprite = art.rocketBoom[Mathf.Min(art.rocketBoom.Length - 1, (int)(age / BlastSeconds * art.rocketBoom.Length))];
            yield return null;
        }
        foreach (var fire in fires) Destroy(fire.gameObject);
    }

    const float BlastSeconds = 0.5f;
    static StageHazards rockets;
    static StageHazards Rockets => rockets ? rockets : rockets = Resources.Load<StageHazards>("StageEditor/Mechanics/Mechanic 23");
    AudioSource speaker;

    // In a dark room the marks shine over the darkness.
    static int MarkOrder => AdventureSession.Stage is { } stage && (stage.Has(CustomStage.Effect.Night) || stage.Has(CustomStage.Effect.Darkness)) ? 117 : 3;

    // Played where the game is decided and heard by every peer.
    void Hear(AudioClip clip, float volume = 1f)
    {
        if (!speaker)
        {
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
        }
        GameAudioSettings.PlaySfx(speaker, clip, volume);
    }

    static BombController Source()
    {
        foreach (var source in FrameObjectCache<BombController>.Active())
            if (source && source.CompareTag("Player") && (!NetSync.IsServer || source.TryGetComponent<NetworkBombFx>(out _))) return source;
        return null;
    }

    public void Frost(Vector3 from)
    {
        StartCoroutine(Breathe());

        IEnumerator Breathe()
        {
            int middle = Cell(from);
            if (middle < 0) yield break;
            var marks = new List<SpriteRenderer>();
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                int column = middle % CustomStage.Width + x, row = middle / CustomStage.Width + y;
                if (Open(column, row)) marks.Add(RogueArt.Draw("Frost", floor, Center(row * CustomStage.Width + column), RogueArt.Get(RogueArt.Mark.Frost), MarkOrder));
            }
            if (RogueSounds.All) Hear(RogueSounds.All.iceWarning);
            for (float left = 1.2f; left > 0f; left -= Time.deltaTime)
            {
                foreach (var mark in marks) mark.enabled = (int)(left * 10f) % 2 == 0;
                yield return null;
            }
            if (RogueSounds.All) Hear(RogueSounds.All.ice);
            foreach (var player in Standing())
                foreach (var mark in marks)
                    if (((Vector2)(player.transform.position - mark.transform.position)).sqrMagnitude < 0.36f && player.TryGetComponent<StunReceiver>(out var stun)) { stun.Stun(0.6f); break; }
            // The ice stays white and still for a moment, so it is clear when it bites.
            foreach (var mark in marks) mark.enabled = true;
            yield return new WaitForSeconds(0.25f);
            foreach (var mark in marks) Destroy(mark.gameObject);
        }
    }

    // As high as a bar can go without hiding behind the panel of the players.
    public static float TopEdge => Center(0).y + 1.2f;

    public static bool Inside(Vector2 place) => Cell(place) >= 0;

    List<MovementController> Standing()
    {
        var list = new List<MovementController>();
        foreach (var player in FrameObjectCache<MovementController>.Active())
            if (player && player.CompareTag("Player") && !player.isDead && RogueRun.Player(player.PlayerId) != null) list.Add(player);
        return list;
    }

    // ----- Places -----

    static Vector3 Center(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);

    static int Cell(Vector3 place)
    {
        var way = place - BattleArenaLayout.CellCenter(0, 0);
        int x = Mathf.RoundToInt(way.x), y = -Mathf.RoundToInt(way.y);
        return x < 0 || y < 0 || x >= CustomStage.Width || y >= CustomStage.Height ? -1 : y * CustomStage.Width + x;
    }

    bool Open(int x, int y)
    {
        if (x < 0 || y < 0 || x >= CustomStage.Width || y >= CustomStage.Height || map.IsWall(x, y)) return false;
        var tile = BattleArenaLayout.Origin + new Vector3Int(x, -y, 0);
        return !game.indestructibleTilemap.HasTile(tile) && !game.destructibleTilemap.HasTile(tile);
    }

    int FreeCell(Vector3 from, float farFromPlayers, bool anywhere)
    {
        var players = Standing();
        int best = -1;
        float bestScore = float.MaxValue;
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            int x = cell % CustomStage.Width, y = cell / CustomStage.Width;
            if (!Open(x, y) || map.HasFootprint(x, y) || !map.Reaches(x, y)) continue;
            bool near = false;
            foreach (var player in players) near |= ((Vector2)(player.transform.position - Center(cell))).sqrMagnitude < farFromPlayers * farFromPlayers;
            if (near) continue;
            float score = anywhere || from == Vector3.zero ? Random.value : ((Vector2)(from - Center(cell))).sqrMagnitude + Random.value * 0.5f;
            if (score >= bestScore) continue;
            bestScore = score;
            best = cell;
        }
        return best;
    }

    // Nothing to take may appear under somebody or on the next steps of who is walking.
    public const float ItemGap = 3f;

    // What a place costs for being too close to the players. More for every tile that is missing.
    public static float Crowd(int cell, List<Vector2> players)
    {
        float cost = 0f;
        foreach (var player in players)
            cost += Mathf.Max(0f, ItemGap - Vector2.Distance(player, Center(cell))) * 400f;
        return cost;
    }

    // The closest open place, away from the ones already taken and from the players.
    public static int OpenCell(int middle, int shift, HashSet<int> used, bool apart = false)
    {
        if (apart && Instance)
        {
            var starts = new List<int>();
            foreach (var player in Instance.Standing()) starts.Add(Instance.CellOf(player.transform.position));
            foreach (bool spaced in new[] { true, false })
                if (Closest(cell => !(spaced && Touches(cell, used)) && StaysReachable(cell, used, starts, (x, y) => Instance.Open(x, y) && !Instance.map.HasFootprint(x, y)), out int found)) return found;
        }
        Closest(_ => true, out int any);
        return any;

        bool Closest(System.Predicate<int> fits, out int best)
        {
        var players = new List<Vector2>();
        if (Instance) foreach (var player in Instance.Standing()) players.Add(player.transform.position);
        int width = CustomStage.Width, wantX = Mathf.Clamp(middle % width + shift, 0, width - 1), wantY = middle / width;
        best = middle;
        float bestScore = float.MaxValue;
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            int x = cell % width, y = cell / width;
            if (used.Contains(cell) || Instance && (!Instance.Open(x, y) || Instance.map.HasFootprint(x, y) || !Instance.map.Reaches(x, y))) continue;
            float score = (x - wantX) * (x - wantX) + (y - wantY) * (y - wantY) * 1.1f + Crowd(cell, players);
            if (score >= bestScore || !fits(cell)) continue;
            bestScore = score;
            best = cell;
        }
        if (bestScore == float.MaxValue) return false;
        used.Add(best);
        return true;
        }
    }

    int CellOf(Vector3 place)
    {
        var tile = game.groundTilemap.WorldToCell(place) - BattleArenaLayout.Origin;
        return Mathf.Clamp(-tile.y, 0, CustomStage.Height - 1) * CustomStage.Width + Mathf.Clamp(tile.x, 0, CustomStage.Width - 1);
    }

    public static bool Touches(int cell, IEnumerable<int> others)
    {
        foreach (int other in others)
            if (Mathf.Abs(other % CustomStage.Width - cell % CustomStage.Width) <= 1 && Mathf.Abs(other / CustomStage.Width - cell / CustomStage.Width) <= 1) return true;
        return false;
    }

    // True when somebody can walk to this cell and to all the others without stepping on any of them on the way.
    public static bool StaysReachable(int cell, HashSet<int> others, List<int> starts, System.Func<int, int, bool> open)
    {
        const int width = CustomStage.Width;
        var seen = new HashSet<int>(starts);
        var queue = new Queue<int>(starts);
        int left = others.Count + 1;
        var met = new HashSet<int>();
        while (queue.Count > 0)
        {
            int here = queue.Dequeue(), x = here % width, y = here / width;
            foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
            {
                int next = ny * width + nx;
                if (nx < 0 || ny < 0 || nx >= width || ny >= CustomStage.Height || !open(nx, ny) || !seen.Add(next)) continue;
                if (next == cell || others.Contains(next)) met.Add(next);
                else queue.Enqueue(next);
            }
        }
        return met.Count == left;
    }

    // ----- After the fight -----

    void Cleared()
    {
        if (waiting || RogueRun.State.Phase != RoguePhase.Fight) return;
        waiting = true;
        StartCoroutine(Reward());
    }

    IEnumerator Reward()
    {
        // Some enemies split at the end of their fall. Nothing is over while one is still on its way down.
        float calm = 0f;
        while (calm < 0.35f)
        {
            yield return null;
            bool busy = !game.AreAllEnemiesCleared() || RogueFoeBody.All.Exists(foe => foe && !foe.Boss);
            clearing = !RogueFoeBody.All.Exists(foe => foe && !foe.Boss && foe.Health && !foe.Health.IsDead) && game.AreAllEnemiesCleared();
            calm = busy ? 0f : calm + Time.deltaTime;
        }
        clearing = true;
        if (Standing().Count == 0) yield break;
        if (!Harmed) RogueRun.State.tally.flawless++;
        foreach (var player in Standing())
        {
            var build = RogueRun.Player(player.PlayerId);
            int every = RogueRun.Stats(build.id).Whole(RogueStat.healRooms);
            if (every <= 0 || ++build.healSteps < every) continue;
            build.healSteps = 0;
            Give(player.gameObject, ItemType.Heart);
        }
        // The prizes and the doors have to be seen from anywhere.
        if (StageBlackout.Instance) StageBlackout.Instance.SetBlackoutActive(false);
        RogueRun.Clear();
        if (RogueRun.State.Phase == RoguePhase.Won) game.EndRogueRoom(null);
    }

    void Update()
    {
        if (!RogueRun.Active || leaving) return;
        if (!GamePauseController.IsPaused && !game.IntroIsRunning && RogueRun.State.Phase is RoguePhase.Fight or RoguePhase.Prize) RogueRun.State.seconds += Time.deltaTime;
        if (shownRevision != RogueRun.State.revision)
        {
            shownRevision = RogueRun.State.revision;
            Show();
            BombermanNetworkManager.ServerSendCoopSession();
        }
        if (RogueRun.State.Phase == RoguePhase.Fight) CallBack();
        if (RogueRun.State.Phase != RoguePhase.Prize) return;
        shine += Time.deltaTime;
        OpenDoors();
        foreach (var portal in portals) if (portal) portal.sprite = RogueArt.Get(RogueArt.Mark.Portal, (int)(shine * 8f) % 4);
        Touch();
    }

    // An enemy that was pushed or charged out of the arena would leave the room without an end.
    void CallBack()
    {
        foreach (var foe in RogueFoeBody.All)
        {
            if (!foe || foe.Boss || !foe.Movement || !foe.Health || foe.Health.IsDead || Cell(foe.transform.position) >= 0) { if (foe) foe.Astray = 0f; continue; }
            if ((foe.Astray += Time.deltaTime) < 6f) continue;
            foe.Astray = 0f;
            Blink(foe);
        }
    }

    // Everything on the floor is drawn here and copied to the other peers like the rest of the arena.
    void Show()
    {
        var state = RogueRun.State;
        var used = new HashSet<string>();
        void Sign(string key, int cell, Sprite sprite, int order, float up = 0f)
        {
            used.Add(key);
            if (signs.TryGetValue(key, out var old) && old && old.TryGetComponent<AnimatedSpriteRenderer>(out _)) { Destroy(old.gameObject); signs.Remove(key); }
            if (!signs.TryGetValue(key, out var sign) || !sign) signs[key] = sign = RogueArt.Draw(key, floor, Vector3.zero, sprite, order);
            sign.sprite = sprite;
            sign.transform.position = Center(cell) + Vector3.up * up;
        }
        for (int i = 0; i < state.prizes.Count; i++)
        {
            // The same look as the items of the other modes.
            var offer = state.prizes[i];
            if (offer.Prize == RoguePrize.Egg) Moving("Prize" + i, offer.cell, Egg, 4, 0f);
            else
            {
                Moving("Border" + i, offer.cell, Border, 3, 0f);
                Sign("Prize" + i, offer.cell, RogueArt.Prize(offer), 4);
            }
            if (offer.Prize == RoguePrize.Curse) Sign("Eye" + i, offer.cell, RogueArt.Get(RogueArt.Mark.Curse), 5, 0.95f);
        }
        for (int i = 0; i < state.doors.Count; i++)
        {
            var door = state.doors[i];
            Sign("Door" + i, door.cell, RogueArt.Get(RogueArt.Mark.Portal), 2);
            // The panel of the players begins right above the first row, so there the warning goes to the side.
            bool top = door.cell < CustomStage.Width;
            float up = top ? 0.78f : 0.875f;
            if (door.Prize == RoguePrize.Egg && !door.rare) Moving("Next" + i, door.cell, Egg, 5, up);
            else Sign("Next" + i, door.cell, RogueArt.Door(door), 5, up);
            if (RogueArt.Ahead(door) is { } ahead && ahead) Sign("Danger" + i, top ? door.cell + (door.cell < CustomStage.Width / 2 ? 1 : -1) : door.cell, ahead, 6, top ? up : 1.75f);
        }
        // A picture that moves by itself, taken from an item of the game.
        void Moving(string key, int cell, AnimatedSpriteRenderer model, int order, float up)
        {
            if (!model) return;
            if (signs.TryGetValue(key, out var old) && old && !old.TryGetComponent<AnimatedSpriteRenderer>(out _)) { Destroy(old.gameObject); signs.Remove(key); }
            used.Add(key);
            if (!signs.TryGetValue(key, out var sign) || !sign)
            {
                signs[key] = sign = RogueArt.Draw(key, floor, Center(cell), model.idleSprite, order);
                sign.gameObject.SetActive(false);
                var copy = sign.gameObject.AddComponent<AnimatedSpriteRenderer>();
                copy.idleSprite = model.idleSprite;
                copy.animationSprite = model.animationSprite;
                copy.animationTime = model.animationTime;
                copy.useSequenceDuration = model.useSequenceDuration;
                copy.sequenceDuration = model.sequenceDuration;
                copy.frameDurations = model.frameDurations;
                copy.loop = true;
                copy.idle = false;
                sign.transform.position = Center(cell) + Vector3.up * up;
                sign.gameObject.SetActive(true);
            }
        }
        if (RerollCell >= 0) Sign("Reroll", RerollCell, RogueArt.Get(RogueArt.Mark.Star), 2);
        portals.Clear();
        foreach (var key in new List<string>(signs.Keys))
        {
            if (!used.Contains(key))
            {
                if (signs[key]) Destroy(signs[key].gameObject);
                signs.Remove(key);
            }
            else if (key.StartsWith("Door", System.StringComparison.Ordinal)) portals.Add(signs[key]);
        }
    }

    static AnimatedSpriteRenderer Border => Pickup(ItemType.ExtraBomb)?.transform.Find("BorderAnimation")?.GetComponent<AnimatedSpriteRenderer>();
    static AnimatedSpriteRenderer Egg => Pickup(ItemType.RandomLouieEgg)?.idleRenderer;
    static ItemPickup Pickup(ItemType item) => AutoItemDatabase.Get(item);

    // The doors open one after the other, a moment after the last enemy.
    public const float DoorsAfter = 0.55f;
    float doorsAt = -1f;

    void OpenDoors()
    {
        if (RogueRun.State.doors.Count == 0) { doorsAt = -1f; return; }
        if (doorsAt < 0f) doorsAt = Time.time + DoorsAfter;
        foreach (var sign in signs)
        {
            if (!sign.Value) continue;
            if (!sign.Key.StartsWith("Door", System.StringComparison.Ordinal) && !sign.Key.StartsWith("Next", System.StringComparison.Ordinal) && !sign.Key.StartsWith("Danger", System.StringComparison.Ordinal)) continue;
            float part = Mathf.Clamp01((Time.time - doorsAt - (sign.Key[^1] - '0') * 0.12f) / 0.3f);
            // A little too big for a moment, then its size.
            float size = part >= 1f ? 1f : part <= 0f ? 0f : 1f + 2.4f * Mathf.Pow(part - 1f, 3f) + 1.4f * Mathf.Pow(part - 1f, 2f);
            if (sign.Value.transform.localScale.x != size) sign.Value.transform.localScale = new Vector3(size, size, 1f);
        }
    }

    // Where the first player came in. The star gives other doors.
    public static int RerollCell => RogueRun.State.doors.Count > 0 && RogueRun.State.players.Exists(build => build.rerolls > 0)
        ? AdventureSession.Stage?.spawns[0] ?? -1 : -1;

    readonly HashSet<int> onStar = new();
    readonly Dictionary<int, int> surprised = new();
    float dealClock;
    HashSet<int> offered = new();

    void Touch()
    {
        var state = RogueRun.State;
        var players = Standing();
        bool changed = false;
        // What appears under somebody waits until they step away and come back.
        var now = new HashSet<int>();
        foreach (var offer in state.prizes) now.Add(offer.cell);
        foreach (var offer in state.doors) now.Add(offer.cell);
        if (RerollCell >= 0) now.Add(RerollCell);
        foreach (var player in players)
            if (Cell(player.transform.position) is var under && now.Contains(under) && !offered.Contains(under)) surprised[player.PlayerId] = under;
        offered = now;
        foreach (var player in players)
        {
            var build = RogueRun.Player(player.PlayerId);
            int cell = Cell(player.transform.position);
            if (surprised.TryGetValue(build.id, out int hidden))
            {
                if (cell == hidden) continue;
                surprised.Remove(build.id);
            }
            // Close to the middle, so nobody takes what they only walk by.
            if (cell < 0 || ((Vector2)(player.transform.position - Center(cell))).sqrMagnitude > 0.16f) continue;
            var prize = state.prizes.Find(offer => offer.cell == cell);
            if (prize != null && !build.picked && RogueRun.Pick(build.id, prize, player.gameObject)) return;
            if (cell != RerollCell) onStar.Remove(build.id);
            else if (onStar.Add(build.id) && RogueRun.Reroll(build.id)) return;
            int door = state.doors.FindIndex(offer => offer.cell == cell);
            if (door == build.door) continue;
            build.door = door;
            changed = true;
        }
        if (changed) RogueRun.Changed();
        if (state.doors.Count == 0 && players.Exists(player => RogueRun.Player(player.PlayerId).picked) && (dealClock += Time.deltaTime) > DealSeconds) { RogueRun.CloseDeals(); return; }
        if (state.doors.Count == 0 || players.Count == 0) return;

        var votes = new int[state.doors.Count];
        int waiting = 0, best = 0;
        foreach (var player in players)
            if (RogueRun.Player(player.PlayerId) is { door: >= 0 } build && build.door < votes.Length) { votes[build.door]++; waiting++; }
        for (int i = 1; i < votes.Length; i++) if (votes[i] > votes[best]) best = i;
        // Alone it opens at once. In a group most of them must agree, and the others get a moment to come along.
        bool all = votes[best] == players.Count;
        // One alone still gets somewhere, only later.
        float patience = votes[best] == 0 || all ? 0f : votes[best] * 2 > players.Count || waiting == players.Count ? DoorSeconds : WaitSeconds;
        clock = patience <= 0f ? 0f : Mathf.Max(0f, Mathf.Min(clock <= 0f ? patience : clock, patience) - Time.deltaTime);
        float shown = Mathf.Ceil(clock);
        if (shown != state.doorTimer) { state.doorTimer = shown; RogueRun.Changed(); }
        if (votes[best] == 0 || clock > 0f) return;
        leaving = true;
        RogueRun.Refused();
        state.leaving = true;
        RogueRun.Changed();
        BombermanNetworkManager.ServerSendCoopSession();
        var chosen = state.doors[best];
        game.EndRogueRoom(() => RogueRun.NextRoom(chosen));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        kinds = null;
    }
}
