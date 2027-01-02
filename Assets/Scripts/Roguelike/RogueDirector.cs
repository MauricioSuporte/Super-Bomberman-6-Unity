using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Netcode;
using UnityEngine;

// Runs one room where the game is decided: the fight, the prizes on the floor, the doors and the tricks of the bosses.
public sealed class RogueDirector : QuickDirector
{
    const float DoorSeconds = 3f, WaitSeconds = 10f, DealSeconds = 20f; // Friends get this long to follow, to make up their minds, and to accept a deal.
    static readonly Vector2Int[] ways = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

    public static RogueDirector Instance { get; private set; }
    public bool Harmed { get; set; }
    public bool Clearing => clearing;
    public bool Fighting => RogueRun.State.Phase == RoguePhase.Fight && !game.IntroIsRunning;

    Transform floor;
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
        Instance = director;
        director.Begin(game, map, parent);
    }

    // ----- A run that goes on -----

    protected override bool Endless => false;
    protected override bool Leaving => leaving;
    protected override int Revision => RogueRun.State.revision;
    protected override bool Playing => RogueRun.State.Phase is RoguePhase.Fight or RoguePhase.Prize;
    protected override MovementController Hands() => Source() is { } hands ? hands.GetComponent<MovementController>() : null;

    protected override int Lives
    {
        get
        {
            int lives = 0;
            foreach (var build in RogueRun.State.players) lives += (Alive(build.id) ? 100 + Life(build.id) : 0) + build.shield + build.revives * 1000;
            return lives;
        }
    }

    internal override bool BringBack()
    {
        if (!base.BringBack()) return false;
        (eliteClaimed, Harmed, greeted, summoned) = (back.eliteClaimed, back.harmed, back.greeted, back.summoned);
        return true;
    }

    protected override void PutBack(RogueSnapshot.Foe foe, GameObject body)
    {
        if (body.TryGetComponent<RogueFoeBody>(out var life)) life.Return(foe);
    }

    // What lies on the floor can be seen while the picture opens.
    void LayOut()
    {
        LayItems();
        foreach (var coin in back.coins)
            coins.Add(new Coin { from = coin.place, place = coin.place, value = coin.value, owner = coin.type, age = CoinRises, picture = RogueArt.Draw("Coin", floor, coin.place, RogueArt.Money(coin.value, 0), Mathf.Max(6, MarkOrder + 1)) });
        if (RogueRun.State.Phase == RoguePhase.Prize && StageBlackout.Instance) StageBlackout.Instance.SetBlackoutActive(false);
    }

    protected override void GoOn(RogueSnapshot moment)
    {
        base.GoOn(moment);
        foreach (var trap in moment.traps) if (trap.cells.Length > 0 && Known(trap.cells[0])) LayBomb(Center(trap.cells[0]), Mathf.Clamp(trap.reach, 1, 9), Mathf.Clamp(trap.left, 0.05f, 9f));
        foreach (var strike in moment.strikes) StartCoroutine(Strike(new List<int>(System.Array.FindAll(strike.cells, Known)), Mathf.Clamp(strike.left, 0.05f, 9f)));
        if (RogueRun.State.doors.Count > 0) doorsAt = Time.time - 10f; // They were already open.
    }

    public override RogueSnapshot Portray()
    {
        var state = RogueRun.State;
        if (state.Phase is not (RoguePhase.Fight or RoguePhase.Prize)) return null;
        bool fight = state.Phase == RoguePhase.Fight;
        var plan = RogueRun.Plan;
        var moment = new RogueSnapshot
        {
            state = state, elite = plan?.elite ?? -1, reward = plan?.reward ?? -1, doors = plan?.doors ?? System.Array.Empty<int>(), extraArmor = plan?.extraArmor ?? 0,
            eliteFoe = plan?.eliteFoe?.id ?? "", eliteClaimed = eliteClaimed, harmed = Harmed, greeted = greeted, summoned = summoned,
            gift = giftCell is { } hidden ? CellOf(game.groundTilemap.GetCellCenterWorld(hidden)) : -1
        };

        PortrayPeople(moment, state.players.Select(build => build.id));
        if (moment.people.TrueForAll(person => person.down)) return null;

        if (fight)
        {
            foreach (var foe in RogueFoeBody.All) if (foe && foe.Portray() is { } kept) moment.foes.Add(kept);
            if (RogueRun.IsBoss)
            {
                // In the instant between the last blow and the prize, the moment before it stays.
                if (!moment.foes.Exists(foe => foe.boss) || Body(StageBoss.PlayerId) is not { } rival || !rival) return null;
                moment.people.Add(PortrayRival(rival));
            }
        }

        PortrayRoom(moment, fight);
        foreach (var coin in coins) moment.coins.Add(new RogueSnapshot.Thing { type = coin.owner, value = coin.value, place = coin.place });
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
    // How many steps of speed a player has. A skull that hurries or slows them for a while does not count.
    public static int SpeedUps(int playerId)
    {
        int speed = NetSync.ShouldSimulateLocally && Body(playerId) is { } body && body && body.TryGetComponent<MovementController>(out var move)
            ? move.LastingSpeedInternal : PlayerPersistentStats.Get(playerId).SpeedInternal;
        return Mathf.Clamp((speed - PlayerPersistentStats.BaseSpeedNormal) / PlayerPersistentStats.SpeedStep, 0, PlayerPersistentStats.MaxSpeedUps);
    }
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
            yield return Frames(RogueArt.Effect.Gather, place, RiseSeconds);
            if (player) player.RiseAgain(place);
            // The light closes and stars run out over the floor.
            yield return Frames(RogueArt.Effect.Risen, place, 0.42f);
        }
    }

    // ----- Coins -----

    sealed class Coin { public SpriteRenderer picture; public Vector3 from, place; public float value, age; public int owner; } // The owner: whose purse it fell out of.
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

    // ----- Relics and curses that live in the room -----

    // Only the one who decides the game knows these. They begin again in every room.
    public const float RushSeconds = 15f, StreakSeconds = 4f, PaybackSeconds = 6f, PopReach = 1.6f, PlagueReach = 2.6f, SkyAfter = 40f, SkyEvery = 10f;
    float fightSeconds, nextSky = SkyAfter, lastFall = -99f;
    int streak, tiles;
    readonly Dictionary<int, float> struckAt = new();

    public bool Early => fightSeconds < RushSeconds;
    public int Streak => fightSeconds - lastFall < StreakSeconds ? Mathf.Min(streak, RogueCombat.MostStreak) : 0;
    public int Tiles => Mathf.Min(tiles, RogueCombat.MostTiles);
    public bool StruckLately(int player) => struckAt.TryGetValue(player, out float at) && fightSeconds - at < PaybackSeconds;

    void Watch()
    {
        if (!Fighting || clearing || GamePauseController.IsPaused) return;
        fightSeconds += Time.deltaTime;
        if (fightSeconds < nextSky || !RogueRun.WorldStats.Has(RogueStat.skyfall)) return;
        nextSky = fightSeconds + SkyEvery;
        Meteor();
    }

    // Somebody was hit, with or without a shield.
    public void Struck(CharacterHealth target, RoguePlayer build)
    {
        struckAt[build.id] = fightSeconds;
        var stats = RogueRun.Stats(build.id);
        if (stats.Has(RogueStat.wail))
        {
            foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) foe.TryStun(stats[RogueStat.wail] * (foe.Boss ? 0.5f : 1f));
            Play(RogueArt.Effect.Ice, target.transform.position, RogueSounds.All ? RogueSounds.All.ice : null);
        }
        int lost = Mathf.Min(build.Coins, stats.Whole(RogueStat.spill));
        if (lost <= 0) return;
        build.gold -= lost;
        // They roll away, but they still belong to whoever lost them.
        foreach (int part in lost > 2 ? new[] { lost - lost / 2, lost / 2 } : new[] { lost })
            if (FreeCell(target.transform.position + new Vector3(Random.Range(-2f, 2f), Random.Range(-2f, 2f), 0f), 1.8f, false) is >= 0 and var cell)
                coins.Add(new Coin { from = target.transform.position, place = Center(cell), value = part, owner = build.id, picture = RogueArt.Draw("Coin", floor, target.transform.position, RogueArt.Money(part, 0), Mathf.Max(6, MarkOrder + 1)) });
        RogueRun.Changed();
    }

    public void Fallen(RogueFoeBody foe, bool free)
    {
        if (RogueRun.State.Phase != RoguePhase.Fight) return;
        streak = fightSeconds - lastFall < StreakSeconds ? streak + 1 : 1;
        lastFall = fightSeconds;
        if (foe.Boss) return;
        var place = foe.transform.position;
        if (RogueRun.Player(foe.LastBy) is { } build)
        {
            var stats = RogueRun.Stats(build.id);
            if (stats.Has(RogueStat.pop)) StartCoroutine(Pop(place, Mathf.RoundToInt(stats[RogueStat.pop] * RogueRun.HpScale), build.id));
            if (stats.Has(RogueStat.plague) && foe.Burning)
            {
                Play(RogueArt.Effect.Plague, place);
                foreach (var other in RogueFoeBody.All) if (other != foe && Vector2.Distance(other.transform.position, place) <= PlagueReach) other.CatchFire(foe);
            }
            int meal = stats.Whole(RogueStat.feast);
            if (meal > 0 && !free && ++build.feed >= meal)
            {
                build.feed = 0;
                Give(Body(build.id), ItemType.Heart);
            }
        }
        var world = RogueRun.WorldStats;
        if (world.Has(RogueStat.vendetta))
            foreach (var other in RogueFoeBody.All) if (other != foe && other.Health && !other.Health.IsDead) other.Anger(world[RogueStat.vendetta]);
        if (!free && Random.value * 100f < world[RogueStat.grudge]) LayBomb(place, 2);
    }

    // Whoever falls bursts, a moment later, and takes the neighbours along. It hurts no player.
    IEnumerator Pop(Vector3 place, int points, int by)
    {
        yield return new WaitForSeconds(0.2f);
        Play(RogueArt.Effect.Pop, place, Rockets ? Rockets.boomSfx : null);
        foreach (var other in new List<RogueFoeBody>(RogueFoeBody.All))
            if (other && Vector2.Distance(other.transform.position, place) <= PopReach) other.Hurt(points, by);
    }

    // One of the drawn effects, once. The other peers get its frames like the rest of the arena.
    public void Play(RogueArt.Effect effect, Vector3 place, AudioClip clip = null)
    {
        if (clip) Hear(clip, 0.8f);
        StartCoroutine(Frames(effect, place, 0.42f));
    }

    IEnumerator Frames(RogueArt.Effect effect, Vector3 place, float seconds)
    {
        var picture = RogueArt.Draw(effect.ToString(), floor, RogueArt.Snap(place), RogueArt.Frame(effect, 0), 121);
        for (float age = 0f; age < seconds; age += Time.deltaTime)
        {
            picture.sprite = RogueArt.Frame(effect, (int)(age / seconds * RogueArt.EffectFrames));
            yield return null;
        }
        Destroy(picture.gameObject);
    }

    void Broke(Vector3Int cell)
    {
        if (RogueRun.State.Phase == RoguePhase.Fight) tiles++;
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
        bool picked = false;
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
            if (near && (RogueRun.State.Phase == RoguePhase.Prize || RogueRun.Stats(near.PlayerId)[RogueStat.coinPull] is > 0f and var pull && best <= pull * pull))
            {
                coin.place = Vector3.MoveTowards(coin.place, near.transform.position, Time.deltaTime * (6f + coin.age * 4f));
                best = ((Vector2)(near.transform.position - coin.place)).sqrMagnitude;
            }
            coin.picture.transform.position = coin.place;
            if (best > 0.4f) continue;
            if (Owned(coin)) picked = true;
            else earned += coin.value;
            Destroy(coin.picture.gameObject);
            coins.RemoveAt(i);
        }
        if (earned <= 0f && !picked) return;
        if (RogueSounds.All) Hear(RogueSounds.All.coin, 0.8f);
        if (earned > 0f) RogueRun.AddGold(earned);
        else RogueRun.Changed();
    }

    // What fell out of a purse goes back into it, whoever picks it up. It is not a new find.
    static bool Owned(Coin coin)
    {
        if (coin.owner == 0 || RogueRun.Player(coin.owner) is not { } build) return false;
        build.gold += coin.value;
        return true;
    }

    // Nobody loses what is still in the air when the door closes.
    void KeepCoins()
    {
        float earned = 0f;
        foreach (var coin in coins) { if (!Owned(coin)) earned += coin.value; Destroy(coin.picture.gameObject); }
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

    // The marks wait as long as the ones of the volcano. The whistle belongs to the last part of the fall.
    const float MeteorSeconds = 3f, WhistleSeconds = 1.6f;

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
        StartCoroutine(Strike(cells, MeteorSeconds));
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
        bool whistled = !art;
        for (float left = delay; left > 0f; left -= Time.deltaTime)
        {
            note.left = left;
            if (!whistled && left <= WhistleSeconds) { whistled = true; Hear(art.descendSfx, 0.7f); }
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
    public const float ItemGap = 5f;

    // What a place costs for being too close to the players. More for every tile that is missing.
    public static float Crowd(int cell, List<Vector2> players)
    {
        float cost = 0f;
        foreach (var player in players)
            cost += Mathf.Max(0f, ItemGap - Vector2.Distance(player, Center(cell))) * 400f;
        return cost;
    }

    // Where the prizes of a room lie. All of them are chosen together, so the first ones never shut the player in or close the way to the last.
    public static List<int> PrizeCells(int middle, int[] shifts)
    {
        if (Instance && Instance.Standing() is { Count: > 0 } standing)
        {
            var room = Instance;
            var lying = room.Lying();
            var players = standing.ConvertAll(player => (Vector2)player.transform.position);
            var map = room.map;
            if (Scatter(middle, shifts, room.Starts(standing),
                room.Walks, room.Breaks,
                (cell, tidy) => map.Reaches(cell % CustomStage.Width, cell / CustomStage.Width) && !map.HasFootprint(cell % CustomStage.Width, cell / CustomStage.Width) && !lying.Contains(cell) && !room.Covered(cell) && !(tidy && Touches(cell, lying)),
                cell => Crowd(cell, players)) is { } cells) return cells;
        }
        var used = new HashSet<int>();
        return new List<int>(System.Array.ConvertAll(shifts, shift => OpenCell(middle, shift, used, apart: true)));
    }

    // Where the ways of everybody begin. Between two springs or another mechanic somebody stands on a few tiles of their own, and only the
    // mechanic takes them away from there. Their ways are those of the entrance.
    List<int> Starts(List<MovementController> players)
    {
        var spawn = map.Spawn(0);
        return players.ConvertAll(player => Start(CellOf(player.transform.position), spawn.y * CustomStage.Width + spawn.x, Breaks));
    }

    public const int Islet = 12;
    public static int Start(int cell, int entrance, System.Func<int, int, bool> breaks) => Around(cell, new HashSet<int>(), breaks).Count < Islet ? entrance : cell;

    // Every player reaches every prize without a step on another one. Where the blocks around somebody leave no room for that, all of them
    // lie beyond those blocks, never one inside and another outside. Null when even that has no place.
    public static List<int> Scatter(int middle, int[] shifts, List<int> starts, System.Func<int, int, bool> walks, System.Func<int, int, bool> breaks,
        System.Func<int, bool, bool> fits, System.Func<int, float> cost)
    {
        const int width = CustomStage.Width;
        var none = new HashSet<int>();
        var rooms = starts.ConvertAll(start => Around(start, none, walks));
        var everywhere = new HashSet<int>();
        HashSet<int> largest = null;
        foreach (var room in rooms)
        {
            everywhere.UnionWith(room);
            if (largest == null || room.Count > largest.Count) largest = room;
        }
        var pockets = new HashSet<int>(everywhere);
        pockets.ExceptWith(largest);

        // How the way there is judged, whether the prizes may split the floor, and what stays free of them.
        foreach (var (way, whole, shut) in new[] { (walks, true, none), (walks, false, none), (breaks, true, pockets), (breaks, true, everywhere), (breaks, false, everywhere) })
        foreach (bool tidy in new[] { true, false })
        {
            if (shut == pockets && pockets.Count == 0) continue;
            // On a few tiles between blocks the prizes themselves would hold the player, so there they lie beyond the blocks.
            if (way == walks && rooms.Exists(room => room.Count < Islet)) continue;
            var used = new HashSet<int>();
            var cells = new List<int>();
            foreach (int shift in shifts)
            {
                int wantX = Mathf.Clamp(middle % width + shift, 0, width - 1), wantY = middle / width, best = -1;
                float bestScore = float.MaxValue;
                for (int cell = 0; cell < CustomStage.Cells; cell++)
                {
                    int x = cell % width, y = cell / width;
                    if (!walks(x, y) || used.Contains(cell) || shut.Contains(cell) || starts.Contains(cell) || !fits(cell, tidy) || Touches(cell, used)) continue;
                    float score = (x - wantX) * (x - wantX) + (y - wantY) * (y - wantY) * 1.1f + cost(cell);
                    if (score >= bestScore || !starts.TrueForAll(start => StaysReachable(cell, used, new List<int> { start }, way)) || whole && !Whole(cell)) continue;
                    bestScore = score;
                    best = cell;
                }
                if (best < 0) break;
                used.Add(best);
                cells.Add(best);
            }
            if (cells.Count == shifts.Length) return cells;

            bool Whole(int cell)
            {
                var taken = new HashSet<int>(used) { cell };
                for (int i = 0; i < starts.Count; i++)
                {
                    int left = Around(starts[i], taken, walks).Count;
                    foreach (int one in taken) if (rooms[i].Contains(one)) left++;
                    if (left < rooms[i].Count) return false;
                }
                return true;
            }
        }
        return null;
    }

    // The floor somebody walks on from here without a step on what is taken.
    static HashSet<int> Around(int start, HashSet<int> taken, System.Func<int, int, bool> walks)
    {
        const int width = CustomStage.Width;
        var seen = new HashSet<int> { start };
        var queue = new Queue<int>(seen);
        while (queue.Count > 0)
        {
            int here = queue.Dequeue(), x = here % width, y = here / width;
            foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                if (nx >= 0 && ny >= 0 && nx < width && ny < CustomStage.Height && walks(nx, ny) && !taken.Contains(ny * width + nx) && seen.Add(ny * width + nx)) queue.Enqueue(ny * width + nx);
        }
        return seen;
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
        var starts = Starts(players);
        var lying = Lying();
        bool Fits(int cell, float gap) => !lying.Contains(cell) && !Covered(cell) &&
            Walks(cell % CustomStage.Width, cell / CustomStage.Width) && map.Reaches(cell % CustomStage.Width, cell / CustomStage.Width) &&
            players.TrueForAll(player => Vector2.Distance(player.transform.position, Center(cell)) >= gap);
        var cells = Gates(doors.Count, drawn, used, starts, Walks, Breaks, Fits);
        for (int i = 0; i < doors.Count; i++) doors[i].cell = i < cells.Count ? cells[i] : OpenCell(CustomStage.Width / 2, i * 3 - 3, used);
    }

    bool Walks(int x, int y) => Open(x, y) && !map.HasFootprint(x, y);

    // Where somebody can walk once the blocks are gone.
    bool Breaks(int x, int y) => map.Reaches(x, y) && !map.HasFootprint(x, y) && !game.indestructibleTilemap.HasTile(BattleArenaLayout.Origin + new Vector3Int(x, -y, 0));

    // How free the ways stay with something more to touch on the floor. 2: everybody walks to all of it. 1: some of it waits behind blocks,
    // but nothing is lost and no wall keeps anything in for good. 0: something would be shut in, so only when there is no other place.
    public static int Freedom(int cell, HashSet<int> others, List<int> starts, System.Func<int, int, bool> walks, System.Func<int, int, bool> breaks)
    {
        var with = new HashSet<int>(others) { cell };
        bool all = true;
        foreach (int start in starts)
        {
            var now = Met(start, with, walks);
            if (now.Count == with.Count) continue;
            all = false;
            var before = Met(start, others, walks);
            before.ExceptWith(now);
            if (before.Count > 0 || Met(start, with, breaks).Count < with.Count) return 0;
        }
        return all ? 2 : 1;
    }

    // What somebody touches first on every way from here.
    public static HashSet<int> Met(int start, HashSet<int> things, System.Func<int, int, bool> open)
    {
        const int width = CustomStage.Width;
        var met = new HashSet<int>();
        var way = Around(start, things, open);
        foreach (int thing in things)
        {
            int x = thing % width, y = thing / width;
            if (open(x, y) && (x > 0 && way.Contains(thing - 1) || x < width - 1 && way.Contains(thing + 1) || way.Contains(thing - width) || way.Contains(thing + width))) met.Add(thing);
        }
        return met;
    }

    // Whoever touches a door leaves, so no door may stand between a player and a prize or another door.
    public static List<int> Gates(int count, int[] drawn, HashSet<int> used, List<int> starts, System.Func<int, int, bool> walks, System.Func<int, int, bool> breaks,
        System.Func<int, float, bool> fits)
    {
        var cells = new List<int>();
        var known = new Dictionary<int, int>(); // It changes with every door.
        int Free(int cell) => known.TryGetValue(cell, out int free) ? free : known[cell] = Freedom(cell, used, starts, walks, breaks);
        // Its own signs and those of the others stay in sight, and it covers nothing to take.
        bool Shows(int cell)
        {
            foreach (int door in cells) if (Beside(door, cell)) return false;
            foreach (int item in used) if (Hides(cell, item)) return false;
            return true;
        }
        void Take(int cell) { cells.Add(cell); used.Add(cell); known.Clear(); }

        // The places of the drawing come first.
        foreach (int cell in drawn) if (cells.Count < count && !used.Contains(cell) && fits(cell, DoorGap) && !Touches(cell, used) && Shows(cell) && Free(cell) > 0) Take(cell);
        while (cells.Count < count)
        {
            int best = -1;
            // Rather a bit closer or beside another door than in the way of something. The last tries take any open place.
            foreach (var (gap, free, apart, shows) in new[] { (DoorGap, 2, true, true), (DoorGap - 1f, 2, true, true), (DoorGap, 1, true, true), (DoorGap - 1f, 1, true, true), (DoorGap - 2f, 1, true, true),
                (DoorGap - 1f, 1, false, true), (DoorGap - 2f, 1, false, true), (DoorGap - 1f, 1, false, false), (DoorGap - 2f, 1, false, false), (DoorGap - 1f, 0, false, false), (DoorGap - 2f, 0, false, false), (0f, 0, false, false) })
            {
                float bestScore = float.MaxValue;
                for (int cell = 0; cell < CustomStage.Cells; cell++)
                {
                    if (used.Contains(cell) || !fits(cell, gap)) continue;
                    float score = 0f;
                    foreach (int place in drawn) score = Mathf.Max(score, 0.001f / (0.01f + ((Vector2)(Center(place) - Center(cell))).sqrMagnitude));
                    score = -score;
                    if (score >= bestScore || shows && !Shows(cell) || apart && Touches(cell, used) || Free(cell) < free) continue;
                    bestScore = score;
                    best = cell;
                }
                if (best >= 0) break;
            }
            if (best < 0) break;
            Take(best);
        }
        return cells;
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
        SendAway(RogueRun.State.fallen);
        ReturnWhenReady();
        Follow();
        if (!greeted && Fighting) Greet();
        if (!GamePauseController.IsPaused && !game.IntroIsRunning && RogueRun.State.Phase is RoguePhase.Fight or RoguePhase.Prize) RogueRun.State.seconds += Time.deltaTime;
        if (shownRevision != RogueRun.State.revision)
        {
            PlaceStar();
            shownRevision = RogueRun.State.revision;
            Show();
            BombermanNetworkManager.ServerSendCoopSession();
        }
        Watch();
        MoveCoins();
        if (RogueRun.State.Phase == RoguePhase.Fight) CallBack();
        if (RogueRun.State.Phase != RoguePhase.Prize) return;
        if (stall) stall.sprite = RogueArt.Shop((int)(shine * 1.6f) % 2);
        Spin();
        OpenDoors();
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
            // The hole opens in drawn frames, and its signs come when it is open.
            bool hole = sign.Key.StartsWith("Door", System.StringComparison.Ordinal);
            sign.Value.enabled = hole ? part > 0f : part >= 1f;
            if (hole && part < 1f) sign.Value.sprite = RogueArt.Frame(RogueArt.Effect.Doorway, (int)(part * RogueArt.EffectFrames));
        }
    }

    // The two arrows give other doors. Whoever uses them has to want to: they lie away from everybody
    // and beside the ways to the doors and the prizes, never on them.
    public const float RerollGap = 5f;

    // How many tiles longer the way gets for whoever passes over this place.
    public static float Detour(Vector2 place, Vector2 from, Vector2 to) => Vector2.Distance(from, place) + Vector2.Distance(place, to) - Vector2.Distance(from, to);

    void PlaceStar()
    {
        var state = RogueRun.State;
        if (state.reroll >= 0 || state.doors.Count == 0 || !state.players.Exists(build => build.rerolls > 0)) return;
        var people = Standing().ConvertAll(player => (Vector2)player.transform.position);
        if (people.Count == 0) return;
        var used = new HashSet<int>(state.doors.ConvertAll(door => door.cell));
        foreach (var prize in state.prizes) used.Add(prize.cell);
        var starts = Starts(Standing());
        var lying = Lying();
        // The distance is the last thing to give up. Behind closed blocks no place keeps every way open, so that goes first, but the arrows shut nothing in while there is another place.
        foreach (var (gap, detour, free) in new[] { (RerollGap, 3f, 2), (RerollGap, 1.5f, 2), (RerollGap, 3f, 1), (RerollGap, 1.5f, 1), (RerollGap, -1f, 1), (RerollGap - 1f, -1f, 1), (RerollGap - 2f, -1f, 1), (RerollGap, -1f, 0), (RerollGap - 2f, -1f, 0) })
        {
            float best = float.MaxValue;
            for (int cell = 0; cell < CustomStage.Cells; cell++)
            {
                int x = cell % CustomStage.Width, y = cell / CustomStage.Width;
                if (!Walks(x, y) || !map.Reaches(x, y) || used.Contains(cell) || lying.Contains(cell) || Covered(cell) || Touches(cell, used)) continue;
                Vector2 place = Center(cell);
                float near = float.MaxValue, aside = float.MaxValue;
                foreach (var person in people)
                {
                    near = Mathf.Min(near, Vector2.Distance(person, place));
                    foreach (int goal in used) aside = Mathf.Min(aside, Detour(place, person, Center(goal)));
                }
                if (near < gap || aside < detour || near >= best || state.doors.Exists(door => Hides(door.cell, cell)) || free > 0 && Freedom(cell, used, starts, Walks, Breaks) < free) continue;
                best = near;
                state.reroll = cell;
            }
            if (state.reroll < 0) continue;
            RogueRun.Changed();
            return;
        }
    }

    public static int RerollCell => RogueRun.State.doors.Count > 0 && RogueRun.State.players.Exists(build => build.rerolls > 0)
        ? RogueRun.State.reroll : -1;

    readonly HashSet<int> onStar = new();
    readonly Dictionary<int, int> refused = new(); // Who stands on something they can not pay.
    readonly Dictionary<int, int> surprised = new();
    float dealClock;
    HashSet<RogueOffer> offered = new();
    // Whoever still runs from the fight and steps on a new prize or door did not choose it.
    const float SurpriseSeconds = 1f;
    readonly Dictionary<RogueOffer, float> since = new();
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
        foreach (var offer in now) if (!offered.Contains(offer)) since[offer] = Time.time;
        foreach (var player in players)
        {
            int under = Cell(player.transform.position);
            foreach (var offer in now)
                if (offer.cell == under && (!since.TryGetValue(offer, out float from) || Time.time - from < SurpriseSeconds)) surprised[player.PlayerId] = under;
            if (under >= 0 && under == RerollCell && starSeen != under) surprised[player.PlayerId] = under;
        }
        starSeen = RerollCell;
        offered = now;
        foreach (var player in players)
        {
            // Passing over in a teleporter, a spring or a jump is not stepping on it.
            if (!player.TryGetComponent<Collider2D>(out var body) || !body.enabled) continue;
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
            if (prize != null && (prize.price > 0 || !build.picked && !build.taken.Contains(cell)))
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
        // The same end as a stage of the Normal Game, without its song, its wait and the voice the short wait would cut.
        var first = players.Find(player => RogueRun.Player(player.PlayerId).door == best);
        EndStage.SendPlayersOff(first, Center(chosen.cell));
        game.EndRogueRoom(() => RogueRun.NextRoom(chosen));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        kinds = null;
    }
}
