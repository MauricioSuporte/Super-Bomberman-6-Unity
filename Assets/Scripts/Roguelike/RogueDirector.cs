using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
    SpriteRenderer stall;

    public static void Create(GameManager game, CustomLayout map, Transform parent)
    {
        var director = game.gameObject.AddComponent<RogueDirector>();
        director.game = game;
        director.map = map;
        director.parent = parent;
        Instance = director;
        director.back = RogueSave.Take();
    }

    // ----- A run that goes on -----

    RogueSnapshot back; // Until everything is in its place again.
    const float KeepEvery = 3f, KeepGap = 1f;
    float keepClock;
    int keptLives, keptRevision;
    bool keptPause;

    // Where somebody stood in the kept run.
    public static Vector3? PlaceOf(int playerId) => Instance && Instance.back?.people.Find(person => person.id == playerId) is { } person ? person.place : null;

    // The blocks and the enemies, before the game counts them. False in a room that begins.
    internal bool BringBack()
    {
        if (back == null) return false;
        var names = new Dictionary<string, UnityEngine.Tilemaps.TileBase>();
        var stage = map.Stage;
        void Know(UnityEngine.Tilemaps.TileBase tile) { if (tile) names.TryAdd(tile.name, tile); }
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            Know(game.destructibleTilemap.GetTile(Tile(cell)));
            if (stage.blockCells[cell] is not (CustomStage.Empty or CustomStage.Clear)) Know(StageTiles.Block(stage.BlockTile(cell)));
        }
        Know(StageTiles.Block(stage.block));
        if (back.blocks.Length == CustomStage.Cells)
            for (int cell = 0; cell < CustomStage.Cells; cell++)
                game.destructibleTilemap.SetTile(Tile(cell), back.blocks[cell] is var name && name > 0 && name <= back.tiles.Count && names.TryGetValue(back.tiles[name - 1], out var tile) ? tile : null);
        if (game.Hazards && back.hazards.Length > 0) game.Hazards.Present(StageHazards.Act.Restore, default, default, 0f, back.hazards);
        (eliteClaimed, Harmed, greeted, summoned) = (back.eliteClaimed, back.harmed, back.greeted, back.summoned);
        foreach (var foe in back.foes)
        {
            if (foe.boss || RogueSave.Prefab(foe.kind) is not { } prefab) continue;
            if (AdventureStage.Spawn(prefab, foe.place, parent).TryGetComponent<RogueFoeBody>(out var body)) body.Return(foe);
        }
        return true;
    }

    static Vector3Int Tile(int cell) => BattleArenaLayout.Origin + new Vector3Int(cell % CustomStage.Width, -(cell / CustomStage.Width), 0);

    // What lies on the floor can be seen while the picture opens.
    void LayOut()
    {
        foreach (var item in back.items)
            if (AutoItemDatabase.Get((ItemType)item.type) is { } prefab && prefab) NetSpawn.Server(Instantiate(prefab, item.place, Quaternion.identity).gameObject);
        foreach (var coin in back.coins)
            coins.Add(new Coin { from = coin.place, place = coin.place, value = coin.value, age = CoinRises, picture = RogueArt.Draw("Coin", floor, coin.place, RogueArt.Money(coin.value, 0), Mathf.Max(6, MarkOrder + 1)) });
        if (RogueRun.State.Phase == RoguePhase.Prize && StageBlackout.Instance) StageBlackout.Instance.SetBlackoutActive(false);
    }

    // The rest needs everybody in the arena. Then the game waits in the pause, so nobody comes back into the middle of a fire.
    void GoOn()
    {
        var moment = back;
        back = null;
        foreach (var person in moment.people)
        {
            if (Body(person.id) is not { } body || !body || !body.TryGetComponent<MovementController>(out var walk)) continue;
            if (person.down) { walk.RemoveForBattleRevengeSwap(); continue; }
            if (person.id != StageBoss.PlayerId && person.safe > 0f && body.TryGetComponent<CharacterHealth>(out var health)) health.StartTemporaryInvulnerability(Mathf.Min(person.safe, 5f));
        }
        foreach (var bomb in moment.bombs)
        {
            // The bomb of somebody who has fallen lies there all the same.
            var body = Body(bomb.owner);
            if (!body || body.GetComponent<MovementController>().isDead) body = Source() is { } other ? other.gameObject : null;
            if (body && body.TryGetComponent<BombController>(out var hands)) hands.ReturnRogueBomb(bomb);
        }
        foreach (var trap in moment.traps) if (trap.cells.Length > 0 && Known(trap.cells[0])) LayBomb(Center(trap.cells[0]), Mathf.Clamp(trap.reach, 1, 9), Mathf.Clamp(trap.left, 0.05f, 9f));
        foreach (var strike in moment.strikes) StartCoroutine(Strike(new List<int>(System.Array.FindAll(strike.cells, Known)), Mathf.Clamp(strike.left, 0.05f, 9f)));
        foreach (var mount in moment.mounts)
            if (Source() is { } rider && rider.TryGetComponent<PlayerMountCompanion>(out var stable)) game.PlaceMount(stable.GetMountPrefabForType((MountedType)mount.type), (MountedType)mount.type, mount.place);
        if (game.Hazards) game.Hazards.Share(moment.hazards);
        if (RogueRun.State.doors.Count > 0) doorsAt = Time.time - 10f; // They were already open.
        if (GamePauseController.Instance) GamePauseController.Instance.WaitInPause();
    }

    static bool Known(int cell) => cell >= 0 && cell < CustomStage.Cells;

    // Runs all the time. A lost life counts at once, so nobody can go back to before it.
    void Follow()
    {
        if (back != null || leaving || game.IntroIsRunning) return;
        var state = RogueRun.State;
        bool open = state.Phase is RoguePhase.Fight or RoguePhase.Prize;
        if (!open || !FrameObjectCache<MovementController>.Active().Any(player => player && player.CompareTag("Player") && player.PlayerId != StageBoss.PlayerId && (!player.isDead || player.Rising)))
        {
            if (keptLives == int.MinValue) return;
            keptLives = int.MinValue;
            RogueSave.Drop();
            return;
        }
        int lives = 0;
        foreach (var build in state.players) lives += (Alive(build.id) ? 100 + Life(build.id) : 0) + build.shield + build.revives * 1000;
        bool pause = GamePauseController.IsPaused, hurt = lives < keptLives || keptLives == int.MinValue, stops = pause && !keptPause;
        keptPause = pause;
        keepClock += Time.unscaledDeltaTime;
        if (!hurt && !stops && (pause || keepClock < (state.revision != keptRevision ? KeepGap : KeepEvery))) { if (lives > keptLives) keptLives = lives; return; }
        keptLives = lives;
        Keep(false);
    }

    void OnApplicationQuit() => Keep(true);
    void OnApplicationPause(bool away) { if (away) Keep(true); }

    // Everything that a room needs to go on from here. Without a clear moment the last one stays.
    internal void Keep(bool now)
    {
        if (back != null || leaving || !RogueRun.Active || !NetSync.ShouldSimulateLocally || AdventureSession.Stage == null || !game || game.IntroIsRunning) return;
        if (Portray() is not { } moment) return;
        keepClock = 0f;
        keptRevision = RogueRun.State.revision;
        RogueSave.Keep(moment, now);
    }

    CustomStage keptStage;
    string keptDrawing = "";

    public RogueSnapshot Portray()
    {
        var state = RogueRun.State;
        if (state.Phase is not (RoguePhase.Fight or RoguePhase.Prize)) return null;
        bool fight = state.Phase == RoguePhase.Fight;
        var plan = RogueRun.Plan;
        var moment = new RogueSnapshot
        {
            state = state, elite = plan?.elite ?? -1, reward = plan?.reward ?? -1, doors = plan?.doors ?? System.Array.Empty<int>(), extraArmor = plan?.extraArmor ?? 0,
            eliteFoe = plan?.eliteFoe?.id ?? "", eliteClaimed = eliteClaimed, harmed = Harmed, greeted = greeted, summoned = summoned,
            gift = giftCell is { } hidden ? CellOf(game.groundTilemap.GetCellCenterWorld(hidden)) : -1, hazards = game.Hazards ? game.Hazards.Snapshot() ?? System.Array.Empty<Vector3Int>() : System.Array.Empty<Vector3Int>()
        };

        // A rival that has fallen does not come back with its room.
        var stage = AdventureSession.Stage;
        if (keptStage != stage || !fight && stage.boss != 0)
        {
            keptStage = stage;
            var drawing = stage.boss != 0 && !fight ? CustomStage.FromJson(stage.ToJson()) : stage;
            if (!fight) drawing.boss = 0;
            keptDrawing = drawing.ToJson();
        }
        moment.stage = keptDrawing;

        foreach (var build in state.players)
        {
            var body = Body(build.id);
            var walk = body ? body.GetComponent<MovementController>() : null;
            bool rising = walk && walk.Rising, up = walk && !walk.isDead;
            // Who is on the way back up already lost what they carried, but their book was written before that.
            var person = RogueSave.Portray(build.id, up ? PlayerPersistentStats.Capture(walk, body.GetComponent<BombController>()) : PlayerPersistentStats.Get(build.id));
            person.down = !up && !rising;
            if (body) person.place = body.transform.position;
            if (rising) (person.life, person.safe) = (1, 3f);
            else if (up && body.TryGetComponent<CharacterHealth>(out var health)) (person.life, person.safe) = (health.life, health.SafeSeconds);
            moment.people.Add(person);
        }
        if (moment.people.TrueForAll(person => person.down)) return null;

        if (fight)
        {
            foreach (var foe in RogueFoeBody.All) if (foe && foe.Portray() is { } kept) moment.foes.Add(kept);
            if (RogueRun.IsBoss)
            {
                // In the instant between the last blow and the prize, the moment before it stays.
                if (!moment.foes.Exists(foe => foe.boss) || Body(StageBoss.PlayerId) is not { } rival || !rival) return null;
                var person = RogueSave.Portray(StageBoss.PlayerId, PlayerPersistentStats.Capture(rival.GetComponent<MovementController>(), rival.GetComponent<BombController>()));
                person.place = rival.transform.position;
                moment.people.Add(person);
            }
        }

        moment.blocks = new int[CustomStage.Cells];
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            if (game.destructibleTilemap.GetTile(Tile(cell)) is not { } tile || !tile) continue;
            int name = moment.tiles.IndexOf(tile.name);
            if (name < 0) { name = moment.tiles.Count; moment.tiles.Add(tile.name); }
            moment.blocks[cell] = name + 1;
        }
        foreach (var item in FindObjectsByType<ItemPickup>()) if (Cell(item.transform.position) >= 0) moment.items.Add(new RogueSnapshot.Thing { type = (int)item.type, place = item.transform.position });
        foreach (var mount in FindObjectsByType<MountWorldPickup>()) if (mount.IsAvailable && Cell(mount.transform.position) >= 0) moment.mounts.Add(new RogueSnapshot.Thing { type = (int)mount.Type, place = mount.transform.position });
        foreach (var coin in coins) moment.coins.Add(new RogueSnapshot.Thing { value = coin.value, place = coin.place });
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (!bomb || bomb.HasExploded || !bomb.Owner || !bomb.Owner.TryGetComponent<PlayerIdentity>(out var owner)) continue;
            // The last bombs of a rival that has fallen go with it.
            if (!fight && owner.playerId == StageBoss.PlayerId) continue;
            int cell = Cell(bomb.transform.position);
            // One in the air comes down on the next open place.
            if (cell < 0 || !Open(cell % CustomStage.Width, cell / CustomStage.Width)) cell = FreeCell(bomb.transform.position, 0f, false);
            if (cell < 0) continue;
            var charge = bomb.Rogue;
            moment.bombs.Add(new RogueSnapshot.Charge
            {
                owner = owner.playerId, place = Center(cell), fuse = Mathf.Max(0.05f, bomb.RemainingFuseSeconds), rogue = charge != null, extra = bomb.IsExtra,
                first = (int)(charge?.first ?? 0), second = (int)(charge?.second ?? 0), fused = charge is { Fused: true }, levels = charge?.levels ?? System.Array.Empty<int>(),
                crit = charge?.blast is { crit: true }, solo = charge?.blast is { solo: true }
            });
        }
        if (fight) { moment.traps.AddRange(traps); moment.strikes.AddRange(strikes); }
        return moment;
    }

    // What the enemies have in the air: their bombs, and the fire that comes down.
    readonly List<RogueSnapshot.Trap> traps = new(), strikes = new();

    void OnDestroy()
    {
        if (game) { game.OnAllEnemiesDefeated -= Cleared; game.DestructibleDestroyed -= Broke; }
        if (Instance == this) Instance = null;
    }

    IEnumerator Start()
    {
        game.OnAllEnemiesDefeated += Cleared;
        game.DestructibleDestroyed += Broke;
        floor = new GameObject("RogueFloor").transform;
        floor.SetParent(parent, false);
        if (RogueRun.State.Stop == RogueStop.Shop) stall = RogueArt.Draw("Shop", floor, Center(CustomStage.Width + CustomStage.Width / 2), RogueArt.Shop(0), 3);
        var moment = back;
        if (moment != null) LayOut();
        if (moment != null && Known(moment.gift))
        {
            giftCell = Tile(moment.gift);
            if (!game.destructibleTilemap.HasTile(giftCell.Value)) StartCoroutine(ShowGift(giftCell.Value));
        }
        if (!RogueRun.IsBoss || RogueRun.State.Phase != RoguePhase.Fight) yield break;
        if (moment == null) HideGift();
        while (!Body(StageBoss.PlayerId)) yield return null;
        RogueFoeBody.AdoptBoss(Body(StageBoss.PlayerId), moment?.foes.Find(foe => foe.boss));
    }

    // One thing to fight for during a duel: it hides in one of the blocks. The rival wants it too.
    Vector3Int? giftCell;

    void HideGift()
    {
        var blocks = new List<Vector3Int>();
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            var tile = BattleArenaLayout.Origin + new Vector3Int(cell % CustomStage.Width, -(cell / CustomStage.Width), 0);
            if (game.destructibleTilemap.HasTile(tile)) blocks.Add(tile);
        }
        if (blocks.Count > 0) giftCell = blocks[Random.Range(0, blocks.Count)];
    }

    IEnumerator ShowGift(Vector3Int tile)
    {
        yield return new WaitForSeconds(0.45f); // The tile is still on its way out.
        giftCell = null;
        if (RogueRun.State.Phase != RoguePhase.Fight || !game.TryReserveItemSpawnCell(tile)) yield break;
        var gifts = new List<ItemType> { ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.SpeedIncrese };
        if (!RogueRun.WorldStats.Has(RogueStat.noHearts)) gifts.Add(ItemType.Heart);
        if (AutoItemDatabase.Get(gifts[Random.Range(0, gifts.Count)]) is { } prefab && prefab)
            NetSpawn.Server(Instantiate(prefab, game.groundTilemap.GetCellCenterWorld(tile), Quaternion.identity).gameObject);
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
    public static void Give(GameObject body, ItemType item, bool quiet = false)
    {
        var prefab = AutoItemDatabase.Get(item);
        if (!prefab || !body) return;
        var pickup = Instantiate(prefab, body.transform.position, Quaternion.identity);
        pickup.GiveTo(body, quiet);
    }

    // What only this mode has sounds like the items of the game: the pickup, and the voice when it is more than a bit of power.
    // The rest already came as an item, with the sounds of its own.
    public static void Sound(GameObject body, RogueOffer offer, bool grew)
    {
        if (!body || !body.TryGetComponent<AudioSource>(out var speaker) || RogueSounds.All is not { } sounds) return;
        if (offer.Prize == RoguePrize.Curse) { GameAudioSettings.PlaySfx(speaker, sounds.skull); GameAudioSettings.PlayVoiceSfx(speaker, sounds.skullVoice); }
        else if (offer.Prize == RoguePrize.Relic) { GameAudioSettings.PlaySfx(speaker, sounds.prize); GameAudioSettings.PlaySfx(speaker, RoguePages.InTune(sounds.relic)); }
        else if (offer.Prize is RoguePrize.Special or RoguePrize.Damage or RoguePrize.Coins or RoguePrize.Sparks)
        {
            GameAudioSettings.PlaySfx(speaker, sounds.prize);
            // A bomb that grows has a sound of its own, which every screen plays with its words.
            if (offer.Prize != RoguePrize.Damage && !grew) GameAudioSettings.PlayVoiceSfx(speaker, sounds.special);
        }
        if (offer.price > 0) GameAudioSettings.PlaySfx(speaker, sounds.coin, 0.7f);
    }

    // ----- Standing up again -----

    public const float RiseSeconds = 0.85f;

    // The fall is over and the body still lies there. Stars gather over it, a light opens, and they are back.
    public void Raise(MovementController player)
    {
        StartCoroutine(Rise());

        IEnumerator Rise()
        {
            var place = player.transform.position;
            int cell = Cell(place);
            // Never back into a hole or into a wall.
            if (cell < 0 || !Open(cell % CustomStage.Width, cell / CustomStage.Width) || map.HasFootprint(cell % CustomStage.Width, cell / CustomStage.Width))
                cell = FreeCell(place, 0f, false);
            if (cell >= 0) place = Center(cell);
            if (RogueSounds.All) Hear(RogueSounds.All.revive);
            const int order = 121;
            var gold = new Color32(255, 224, 96, 255);
            var glow = RogueArt.Draw("Glow", floor, place, RogueArt.Get(RogueArt.Mark.Fill), order);
            glow.transform.localScale = Vector3.zero;
            var stars = new SpriteRenderer[8];
            for (int i = 0; i < stars.Length; i++) stars[i] = RogueArt.Draw("Rise", floor, place, RogueArt.Get(i % 2 == 0 ? RogueArt.Mark.Star : RogueArt.Mark.Spark), order + 2);
            for (float age = 0f; age < RiseSeconds; age += Time.deltaTime)
            {
                float part = age / RiseSeconds, away = 1.9f * (1f - part * part);
                for (int i = 0; i < stars.Length; i++)
                {
                    float turn = (i / (float)stars.Length + part * 0.75f) * Mathf.PI * 2f;
                    stars[i].transform.position = place + new Vector3(Mathf.Cos(turn) * away, Mathf.Sin(turn) * away + part * 0.3f, 0f);
                    stars[i].transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, Mathf.Min(1f, part * 3f));
                }
                glow.color = new Color32(gold.r, gold.g, gold.b, (byte)(150f * part));
                glow.transform.position = place + Vector3.up * (1.6f * part);
                glow.transform.localScale = new Vector3(0.15f + 0.75f * part * part, 0.6f + 3.4f * part, 1f);
                yield return null;
            }
            foreach (var star in stars) Destroy(star.gameObject);
            if (player) player.RiseAgain(place);
            // The light closes and a ring runs out over the floor.
            var ring = RogueArt.Draw("Ring", floor, place, RogueArt.Get(RogueArt.Mark.Bubble), order + 1);
            for (float left = 0.35f; left > 0f; left -= Time.deltaTime)
            {
                float part = left / 0.35f;
                glow.color = new Color32(255, 250, 216, (byte)(200f * part));
                glow.transform.localScale = new Vector3(0.9f * part, 4f, 1f);
                ring.transform.localScale = Vector3.one * (1f + 3f * (1f - part));
                ring.color = new Color(1f, 0.95f, 0.6f, part);
                yield return null;
            }
            Destroy(glow.gameObject);
            Destroy(ring.gameObject);
        }
    }

    // ----- Coins -----

    sealed class Coin { public SpriteRenderer picture; public Vector3 from, place; public float value, age; }
    readonly List<Coin> coins = new();
    const float CoinRises = 0.35f;

    public void DropCoin(Vector3 from, float value)
    {
        if (value <= 0f || RogueRun.State.Phase != RoguePhase.Fight) return;
        int cell = Cell(from);
        // Close to where it fell, but not on top of the next one.
        var place = (cell < 0 ? from : Center(cell)) + new Vector3(Random.Range(-0.2f, 0.2f), Random.Range(-0.15f, 0.15f), 0f);
        coins.Add(new Coin { from = from, place = place, value = value, picture = RogueArt.Draw("Coin", floor, from, RogueArt.Money(value, 0), Mathf.Max(6, MarkOrder + 1)) });
    }

    void Broke(Vector3Int cell)
    {
        if (giftCell == cell)
        {
            StartCoroutine(ShowGift(cell));
            return;
        }
        var balance = RogueContent.Balance;
        if (RogueRun.State.Phase != RoguePhase.Fight || Random.value * 100f >= balance.goldChance) return;
        StartCoroutine(Later());

        IEnumerator Later()
        {
            var place = game.groundTilemap.GetCellCenterWorld(cell);
            yield return new WaitForSeconds(0.45f); // The tile is still on its way out.
            DropCoin(place, RogueRun.GoldOf(balance.goldTile));
        }
    }

    // One touch is enough. When the room is won they come by themselves.
    void MoveCoins()
    {
        if (coins.Count == 0) return;
        var players = Standing();
        float earned = 0f;
        for (int i = coins.Count - 1; i >= 0; i--)
        {
            var coin = coins[i];
            coin.age += Time.deltaTime;
            coin.picture.sprite = RogueArt.Money(coin.value, (int)(coin.age * 8f));
            float part = Mathf.Clamp01(coin.age / CoinRises);
            if (part < 1f) { coin.picture.transform.position = Vector3.Lerp(coin.from, coin.place, part) + Vector3.up * (Mathf.Sin(part * Mathf.PI) * 0.7f); continue; }
            MovementController near = null;
            float best = float.MaxValue;
            foreach (var player in players)
                if (((Vector2)(player.transform.position - coin.place)).sqrMagnitude is var far && far < best) (near, best) = (player, far);
            if (near && RogueRun.State.Phase == RoguePhase.Prize)
            {
                coin.place = Vector3.MoveTowards(coin.place, near.transform.position, Time.deltaTime * (6f + coin.age * 4f));
                best = ((Vector2)(near.transform.position - coin.place)).sqrMagnitude;
            }
            coin.picture.transform.position = coin.place;
            if (best > 0.4f) continue;
            earned += coin.value;
            Destroy(coin.picture.gameObject);
            coins.RemoveAt(i);
        }
        if (earned <= 0f) return;
        if (RogueSounds.All) Hear(RogueSounds.All.coin, 0.8f);
        RogueRun.AddGold(earned);
    }

    // Nobody loses what is still in the air when the door closes.
    void KeepCoins()
    {
        float earned = 0f;
        foreach (var coin in coins) { earned += coin.value; Destroy(coin.picture.gameObject); }
        coins.Clear();
        if (earned > 0f) RogueRun.AddGold(earned);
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
        return WaitsForElite(place) && (eliteClaimed = true);
    }

    public bool WaitsForElite(Vector3 place)
    {
        int cell = RogueRun.Plan?.elite ?? -1;
        return !eliteClaimed && cell >= 0 && ((Vector2)(Center(cell) - place)).sqrMagnitude <= 0.3f;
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
            if (enemy.TryGetComponent<RogueFoeBody>(out var body))
            {
                body.ComeForFree();
                if (small) body.BeSmall();
            }
            game.NotifyEnemySpawned();
        }
    }

    public void Blink(RogueFoeBody foe)
    {
        // Close to its prey, with a few steps to react. It used to land as far away as it could.
        var prey = EnemyTemper.Prey(foe.transform.position);
        int cell = FreeCell(prey ? prey.transform.position : foe.transform.position, 2.8f, !prey);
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
            foe.Movement.SettleAt(Center(cell));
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
        StartCoroutine(Strike(cells, 1.6f));
    }

    // A bomb of a strong enemy: the same picture, the same fuse, the same fire and the same sound as one of the players.
    public void LayBomb(Vector3 place, int reach, float left = 0f)
    {
        int middle = Cell(place);
        if (middle < 0 || !bombCells.Add(middle)) return;
        StartCoroutine(Burn());

        IEnumerator Burn()
        {
            float fuse = left > 0f ? left : Source() is { } owner ? owner.bombFuseTime : 2.3f, age = 0f;
            var note = new RogueSnapshot.Trap { cells = new[] { middle }, reach = reach, left = fuse };
            traps.Add(note);
            var bomb = RogueArt.Draw("Trap", floor, Center(middle), RogueBombs.Plain(0), MarkOrder + 1);
            if (RogueSounds.All) Hear(RogueSounds.All.bombSet);
            game.ArenaWarnings?.Announce(Vector2Int.RoundToInt((Vector2)Center(middle)), Time.time, fuse, 0.5f);
            while (age < fuse)
            {
                yield return null;
                age += Time.deltaTime;
                note.left = fuse - age;
                bomb.sprite = RogueBombs.Plain((int)(age / BombFrameSeconds));
                // Another fire sets it off, as with every bomb.
                if (age > 0.1f && Physics2D.OverlapPoint(Center(middle), LayerMask.GetMask("Explosion"))) break;
            }
            Destroy(bomb.gameObject);
            bombCells.Remove(middle);
            traps.Remove(note);
            if (RogueRun.State.Phase != RoguePhase.Fight || Source() is not { } source) yield break;
            RogueCombat.Hostile = true;
            try { source.SpawnExplosionCrossForEffectWithTileEffects(Center(middle), reach, false, speaker); }
            finally { RogueCombat.Hostile = false; }
        }
    }

    const float BombFrameSeconds = 0.25f;
    readonly HashSet<int> bombCells = new();

    // Nobody should fall to something they could not see or hear. A rocket comes down on each marked tile.
    // Then the fire shows on every tile that hurts.
    IEnumerator Strike(List<int> cells, float delay)
    {
        var note = new RogueSnapshot.Trap { cells = cells.ToArray(), left = delay };
        strikes.Add(note);
        var marks = new List<SpriteRenderer>();
        var falling = new List<SpriteRenderer>();
        var art = Rockets;
        foreach (int cell in cells)
        {
            marks.Add(RogueArt.Draw("Warning", floor, Center(cell), RogueArt.Get(RogueArt.Mark.Warning), MarkOrder));
            if (art) falling.Add(RogueArt.Draw("Meteor", floor, Center(cell) + Vector3.up * 14f, art.rocketDown[0], 125));
            game.ArenaWarnings?.Announce(Vector2Int.RoundToInt((Vector2)Center(cell)), Time.time, delay, 0.5f);
        }
        if (art) Hear(art.descendSfx, 0.7f);
        for (float left = delay; left > 0f; left -= Time.deltaTime)
        {
            note.left = left;
            for (int i = 0; i < falling.Count; i++)
            {
                falling[i].sprite = art.rocketDown[(int)(left * 12f) % art.rocketDown.Length];
                falling[i].transform.position = Center(cells[i]) + Vector3.up * (0.25f + 11f * left);
            }
            // Faster as it comes closer.
            int frame = (int)(left * (left < 0.5f ? 16f : 8f)) % 2;
            foreach (var mark in marks) mark.sprite = RogueArt.Get(RogueArt.Mark.Warning, frame);
            yield return null;
        }
        foreach (var mark in marks) Destroy(mark.gameObject);
        foreach (var rocket in falling) Destroy(rocket.gameObject);
        strikes.Remove(note);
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
            var lying = Instance.Lying();
            // One right above another hides it, so they keep a tile between them, even where the way to them is still blocked.
            foreach (var (tidy, spaced, free) in new[] { (true, true, true), (false, true, true), (false, true, false), (false, false, true) })
                if (Closest(cell => !lying.Contains(cell) && !Instance.Covered(cell) && !(tidy && Touches(cell, lying)) && !(spaced && Touches(cell, used)) &&
                    (!free || StaysReachable(cell, used, starts, (x, y) => Instance.Open(x, y) && !Instance.map.HasFootprint(x, y))), out int found)) return found;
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

    // Whoever stands below the leaves of a bush sees nothing of what lies there.
    bool Covered(int cell)
    {
        for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            int column = cell % CustomStage.Width + x, row = cell / CustomStage.Width + y;
            if (CustomStage.InBounds(column, row) && map.Gimmick(column, row) is StageGimmick.BushOpen or StageGimmick.BushClosed) return true;
        }
        return false;
    }

    // The items that wait on the floor.
    HashSet<int> Lying()
    {
        var cells = new HashSet<int>();
        foreach (var item in FindObjectsByType<ItemPickup>()) if (Cell(item.transform.position) is >= 0 and var cell) cells.Add(cell);
        return cells;
    }

    // ----- Doors -----

    // Nobody may walk into a door by accident. They open this far from everybody, in sight, and never on something to take.
    public const float DoorGap = 4f;

    public static void PlaceDoors(List<RogueOffer> doors, int[] drawn, HashSet<int> used)
    {
        // The quiet room keeps its places free, and nobody is inside while it is made.
        if (Instance && RogueRun.State.Stop == RogueStop.None) { Instance.Place(doors, drawn, used); return; }
        for (int i = 0; i < doors.Count; i++) doors[i].cell = i < drawn.Length ? drawn[i] : OpenCell(CustomStage.Width / 2, i * 3 - 3, used);
    }

    void Place(List<RogueOffer> doors, int[] drawn, HashSet<int> used)
    {
        var players = Standing();
        var starts = players.ConvertAll(player => CellOf(player.transform.position));
        var lying = Lying();
        int star = AdventureSession.Stage?.spawns[0] ?? -1, next = 0;
        bool Walks(int x, int y) => Open(x, y) && !map.HasFootprint(x, y);
        bool Fits(int cell, float gap) => cell != star && !used.Contains(cell) && !lying.Contains(cell) && !Covered(cell) &&
            Walks(cell % CustomStage.Width, cell / CustomStage.Width) && map.Reaches(cell % CustomStage.Width, cell / CustomStage.Width) &&
            players.TrueForAll(player => Vector2.Distance(player.transform.position, Center(cell)) >= gap);
        // Its own signs and those of the others stay in sight, and it covers nothing to take.
        bool Shows(int cell)
        {
            for (int i = 0; i < next; i++) if (Beside(doors[i].cell, cell)) return false;
            foreach (int item in used) if (Hides(cell, item)) return false;
            return !Hides(cell, star);
        }
        void Take(int cell) { doors[next++].cell = cell; used.Add(cell); }

        // The places of the drawing come first.
        foreach (int cell in drawn) if (next < doors.Count && Fits(cell, DoorGap) && !Touches(cell, used) && Shows(cell)) Take(cell);
        while (next < doors.Count)
        {
            int best = -1;
            // Rather a bit closer than out of reach or on top of another door. The last try takes any open place.
            foreach (var (gap, strict, shows) in new[] { (DoorGap, true, true), (DoorGap - 1f, true, true), (DoorGap - 1f, false, true), (DoorGap - 2f, false, true), (DoorGap - 1f, false, false), (DoorGap - 2f, false, false), (0f, false, false) })
            {
                float bestScore = float.MaxValue;
                for (int cell = 0; cell < CustomStage.Cells; cell++)
                {
                    if (!Fits(cell, gap)) continue;
                    float score = 0f;
                    foreach (int place in drawn) score = Mathf.Max(score, 0.001f / (0.01f + ((Vector2)(Center(place) - Center(cell))).sqrMagnitude));
                    score = -score;
                    if (score >= bestScore || shows && !Shows(cell) || strict && (Touches(cell, used) || !StaysReachable(cell, used, starts, Walks))) continue;
                    bestScore = score;
                    best = cell;
                }
                if (best >= 0) break;
            }
            if (best < 0) best = OpenCell(CustomStage.Width / 2, next * 3 - 3, used);
            Take(best);
        }
    }

    // A door carries its prize and a warning, two tiles above it. They need some room.
    const int SignRows = 2;
    public static bool Beside(int one, int two) => Mathf.Abs(one % CustomStage.Width - two % CustomStage.Width) <= 2 && Mathf.Abs(one / CustomStage.Width - two / CustomStage.Width) <= SignRows + 1;
    public static bool Hides(int door, int item) => door % CustomStage.Width == item % CustomStage.Width && door / CustomStage.Width - item / CustomStage.Width is > 0 and <= SignRows;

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
        while (FrameObjectCache<MovementController>.Active().Any(player => player && player.Rising)) yield return null;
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
        if (!RogueRun.Active) return;
        if (RogueRun.State.Phase is RoguePhase.Lost or RoguePhase.Won) QuickRooms.Rest();
        if (leaving) { Spin(); return; }
        if (back != null && !game.IntroIsRunning && BombermanNetworkManager.OnlineCoopPlayersReady) GoOn();
        Follow();
        if (!greeted && Fighting) Greet();
        if (!GamePauseController.IsPaused && !game.IntroIsRunning && RogueRun.State.Phase is RoguePhase.Fight or RoguePhase.Prize) RogueRun.State.seconds += Time.deltaTime;
        if (shownRevision != RogueRun.State.revision)
        {
            shownRevision = RogueRun.State.revision;
            Show();
            BombermanNetworkManager.ServerSendCoopSession();
        }
        MoveCoins();
        if (RogueRun.State.Phase == RoguePhase.Fight) CallBack();
        if (RogueRun.State.Phase != RoguePhase.Prize) return;
        OpenDoors();
        if (stall) stall.sprite = RogueArt.Shop((int)(shine * 1.6f) % 2);
        Spin();
        Touch();
    }

    void Spin()
    {
        shine += Time.deltaTime;
        foreach (var portal in portals) if (portal) portal.sprite = RogueArt.Get(RogueArt.Mark.Portal, (int)(shine * 8f) % 4);
    }

    // Time to look at the room before anything can hurt.
    public const float SafeSeconds = 2.5f;
    bool greeted;

    void Greet()
    {
        greeted = true;
        foreach (var player in Standing())
            if (player.TryGetComponent<CharacterHealth>(out var health)) health.StartTemporaryInvulnerability(SafeSeconds);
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
        void Sign(string key, int cell, Sprite sprite, int order, float up = 0f, float across = 0f)
        {
            used.Add(key);
            if (signs.TryGetValue(key, out var old) && old && old.TryGetComponent<AnimatedSpriteRenderer>(out _)) { Destroy(old.gameObject); signs.Remove(key); }
            if (!signs.TryGetValue(key, out var sign) || !sign) signs[key] = sign = RogueArt.Draw(key, floor, Vector3.zero, sprite, order);
            sign.sprite = sprite;
            sign.transform.position = Center(cell) + new Vector3(across, up, 0f);
        }
        // A small coin and the number, under the item.
        void Price(RogueOffer offer)
        {
            string digits = offer.price.ToString();
            const float Pixel = 1f / 16f;
            float left = -(7f + 4f * digits.Length) * 0.5f;
            Sign("Tag" + offer.cell, offer.cell, RogueArt.Get(RogueArt.Mark.SmallCoin), 6, -0.75f, (left + 3f) * Pixel);
            for (int n = 0; n < digits.Length; n++)
                Sign($"Tag{offer.cell}/{n}", offer.cell, RogueArt.Get(RogueArt.Mark.Digit, digits[n] - '0'), 7, -0.75f, (left + 9f + 4f * n) * Pixel);
        }
        // Towards the middle, unless another door stands there.
        int Side(int index)
        {
            int cell = state.doors[index].cell, x = cell % CustomStage.Width, inner = x < CustomStage.Width / 2 ? 1 : -1;
            foreach (int side in new[] { inner, -inner })
            {
                if (x + side * 2 < 0 || x + side * 2 >= CustomStage.Width) continue;
                if (!state.doors.Exists(other => other.cell != cell && Mathf.Abs(other.cell / CustomStage.Width - cell / CustomStage.Width) <= 1 &&
                    (other.cell % CustomStage.Width - x) * side is > 0 and <= 4)) return side;
            }
            return inner;
        }
        for (int i = 0; i < state.prizes.Count; i++)
        {
            // The same look as the items of the other modes.
            var offer = state.prizes[i];
            if (offer.Prize == RoguePrize.Egg) Moving("Prize" + offer.cell, offer.cell, Egg, 4, 0f);
            else
            {
                Moving("Border" + offer.cell, offer.cell, Border, 3, 0f);
                Sign("Prize" + offer.cell, offer.cell, RogueArt.Prize(offer), 4);
            }
            if (offer.Prize == RoguePrize.Curse) Sign("Eye" + offer.cell, offer.cell, RogueArt.Get(RogueArt.Mark.Curse), 5, 0.95f);
            if (offer.Prize == RoguePrize.Relic && RogueContent.Find(RogueContent.Relics, offer.item) is { } relic)
                Sign("Rarity" + offer.cell, offer.cell, RogueArt.Get(RogueArt.Mark.Rarity, Mathf.Clamp(relic.rarity, 1, 3) - 1), 5, 0.72f);
            if (offer.price > 0) Price(offer);
        }
        for (int i = 0; i < state.doors.Count; i++)
        {
            var door = state.doors[i];
            Sign("Door" + i, door.cell, RogueArt.Get(RogueArt.Mark.Portal), 2);
            // The panel of the players begins right above the first row, so there the warning goes to the side.
            bool top = door.cell < CustomStage.Width;
            float up = top ? 0.78f : 0.875f;
            if (door.Stop != RogueStop.None)
            {
                // First this, then that: the shop or the item, an arrow, and the rival behind them.
                int side = Side(i);
                Sign("Next" + i, door.cell, RogueArt.Door(door), 5, up);
                Sign("DangerArrow" + i, door.cell, RogueArt.Get(side > 0 ? RogueArt.Mark.ArrowRight : RogueArt.Mark.ArrowLeft), 5, up, side * 0.95f);
                Sign("Danger" + i, door.cell, RogueArt.Get(RogueArt.Mark.Boss), 5, up, side * 1.9f);
                continue;
            }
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
        if (RerollCell >= 0) Sign("Reroll", RerollCell, RogueArt.Get(RogueArt.Mark.Renew), 2);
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

    // Where the first player came in. The two arrows give other doors.
    public static int RerollCell => RogueRun.State.doors.Count > 0 && RogueRun.State.players.Exists(build => build.rerolls > 0)
        ? AdventureSession.Stage?.spawns[0] ?? -1 : -1;

    readonly HashSet<int> onStar = new();
    readonly Dictionary<int, int> refused = new(); // Who stands on something they can not pay.
    readonly Dictionary<int, int> surprised = new();
    float dealClock;
    HashSet<RogueOffer> offered = new();
    int starSeen = -1;

    void Touch()
    {
        var state = RogueRun.State;
        var players = Standing();
        bool changed = false;
        // What appears under somebody waits until they step away and come back.
        // The offer counts, not its place: what was there before somebody else took theirs is no surprise.
        var now = new HashSet<RogueOffer>(state.prizes);
        now.UnionWith(state.doors);
        foreach (var player in players)
        {
            int under = Cell(player.transform.position);
            foreach (var offer in now)
                if (offer.cell == under && !offered.Contains(offer)) surprised[player.PlayerId] = under;
            if (under >= 0 && under == RerollCell && starSeen != under) surprised[player.PlayerId] = under;
        }
        starSeen = RerollCell;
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
            if (prize != null && (prize.price > 0 || !build.picked))
            {
                if (RogueRun.Pick(build.id, prize, player.gameObject)) return;
                if (prize.price > 0 && (!refused.TryGetValue(build.id, out int last) || last != cell)) { refused[build.id] = cell; if (RogueSounds.All) Hear(RogueSounds.All.denied); }
            }
            if (prize == null) refused.Remove(build.id);
            if (cell != RerollCell) onStar.Remove(build.id);
            else if (onStar.Add(build.id) && RogueRun.Reroll(build.id)) return;
            int door = state.doors.FindIndex(offer => offer.cell == cell);
            if (door == build.door) continue;
            build.door = door;
            changed = true;
        }
        if (changed) RogueRun.Changed();
        if (state.doors.Count > 0 || !players.Exists(player => RogueRun.Player(player.PlayerId).picked)) dealClock = 0f;
        else if ((dealClock += Time.deltaTime) > DealSeconds) { RogueRun.CloseDeals(); return; }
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
        Keep(true); // Whoever closes the game during the dance comes back to these doors.
        leaving = true;
        KeepCoins();
        RogueRun.Refused();
        state.leaving = true;
        RogueRun.Changed();
        BombermanNetworkManager.ServerSendCoopSession();
        var chosen = state.doors[best];
        // The same end as a stage of the Normal Game, without its song.
        var first = players.Find(player => RogueRun.Player(player.PlayerId).door == best);
        EndStageVoiceSfx.ResetPlaybackState();
        bool nightmare = EndStage.SendPlayersOff(first, Center(chosen.cell));
        EndStageVoiceSfx.TryPlayVictoryVoice(first.GetComponent<AudioSource>(), nightmare, true, true, 1f, "RogueDoor");
        game.EndRogueRoom(() => RogueRun.NextRoom(chosen));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        kinds = null;
    }
}
