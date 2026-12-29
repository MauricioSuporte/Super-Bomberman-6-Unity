using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Netcode;
using UnityEngine;

// What the directors of the roguelike and of the endless mode share: they keep the room as it stands, and put it back.
public abstract class QuickDirector : MonoBehaviour
{
    protected GameManager game;
    protected CustomLayout map;
    protected Transform parent;
    protected RogueSnapshot back; // Until everything is in its place again.
    const float KeepEvery = 3f, KeepGap = 1f;
    float keepClock;
    int keptLives, keptRevision;
    bool keptPause;

    static QuickDirector current;

    protected void Begin(GameManager game, CustomLayout map, Transform parent)
    {
        (this.game, this.map, this.parent) = (game, map, parent);
        current = this;
        back = RogueSave.Take();
    }

    // Where somebody stood in the kept run.
    public static Vector3? PlaceOf(int playerId) => current && current.back?.people.Find(person => person.id == playerId) is { } person ? person.place : null;

    // Who does not take part in the next room. Somebody has to be there, and whoever stays out keeps a life to come back with.
    public static List<int> WhoStaysOut(List<int> players, bool everybodyRises)
    {
        foreach (int id in players) PlayerPersistentStats.Get(id).Life = Mathf.Max(1, PlayerPersistentStats.Get(id).Life);
        return WhoStaysOut(players, everybodyRises, id => RogueDirector.Body(id) is { } body && body && body.TryGetComponent<MovementController>(out var walk) && (!walk.isDead || walk.Rising));
    }

    public static List<int> WhoStaysOut(List<int> players, bool everybodyRises, System.Predicate<int> stands)
    {
        var down = everybodyRises ? new List<int>() : players.FindAll(id => !stands(id));
        return down.Count == players.Count ? new List<int>() : down;
    }

    bool sentAway;

    // The arena brings everybody in. The ones who have fallen leave it before anything happens.
    protected void SendAway(List<int> fallen)
    {
        if (sentAway || game.IntroIsRunning || !BombermanNetworkManager.OnlineCoopPlayersReady) return;
        sentAway = true;
        foreach (int id in fallen)
            if (RogueDirector.Body(id) is { } body && body && body.TryGetComponent<MovementController>(out var walk) && !walk.isDead) walk.RemoveForBattleRevengeSwap();
    }

    protected abstract bool Playing { get; } // Between the first moment of a room and its end.
    protected abstract bool Leaving { get; }
    protected abstract int Revision { get; }
    protected abstract int Lives { get; } // Grows with everything that can be lost.
    protected abstract bool Endless { get; }
    public abstract RogueSnapshot Portray();
    protected abstract void PutBack(RogueSnapshot.Foe foe, GameObject body);
    protected virtual MovementController Hands() => FrameObjectCache<MovementController>.Active().FirstOrDefault(player => player && player.CompareTag("Player") && !player.isDead);

    // ----- Going back -----

    // The blocks and the enemies, before the game counts them. False in a room that begins.
    internal virtual bool BringBack()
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
        foreach (var foe in back.foes)
            if (!foe.boss && RogueSave.Prefab(foe.kind) is { } prefab) PutBack(foe, AdventureStage.Spawn(prefab, foe.place, parent));
        return true;
    }

    protected void LayItems()
    {
        foreach (var item in back.items)
            if (AutoItemDatabase.Get((ItemType)item.type) is { } prefab && prefab) NetSpawn.Server(Instantiate(prefab, item.place, Quaternion.identity).gameObject);
    }

    // The rest needs everybody in the arena. Then the game waits in the pause, so nobody comes back into the middle of a fire.
    protected virtual void GoOn(RogueSnapshot moment)
    {
        foreach (var person in moment.people)
        {
            if (RogueDirector.Body(person.id) is not { } body || !body || !body.TryGetComponent<MovementController>(out var walk)) continue;
            if (person.down) { walk.RemoveForBattleRevengeSwap(); continue; }
            if (person.id != StageBoss.PlayerId && person.safe > 0f && body.TryGetComponent<CharacterHealth>(out var health)) health.StartTemporaryInvulnerability(Mathf.Min(person.safe, 5f));
        }
        foreach (var bomb in moment.bombs)
        {
            // The bomb of somebody who has fallen lies there all the same.
            var body = RogueDirector.Body(bomb.owner);
            if (!body || body.GetComponent<MovementController>().isDead) body = Hands() is { } other ? other.gameObject : null;
            if (body && body.TryGetComponent<BombController>(out var hands)) hands.ReturnRogueBomb(bomb);
        }
        foreach (var mount in moment.mounts)
            if (Hands() is { } rider && rider.TryGetComponent<PlayerMountCompanion>(out var stable)) game.PlaceMount(stable.GetMountPrefabForType((MountedType)mount.type), (MountedType)mount.type, mount.place);
        if (game.Hazards) game.Hazards.Share(moment.hazards);
    }

    protected void ReturnWhenReady()
    {
        if (back == null || game.IntroIsRunning || !BombermanNetworkManager.OnlineCoopPlayersReady) return;
        var moment = back;
        back = null;
        GoOn(moment);
        if (GamePauseController.Instance) GamePauseController.Instance.WaitInPause();
    }

    // ----- Keeping -----

    // Runs all the time. A lost life counts at once, so nobody can go back to before it.
    protected void Follow()
    {
        if (back != null || Leaving || game.IntroIsRunning) return;
        if (!Playing || !FrameObjectCache<MovementController>.Active().Any(player => player && player.CompareTag("Player") && player.PlayerId != StageBoss.PlayerId && (!player.isDead || player.Rising)))
        {
            if (keptLives == int.MinValue) return;
            keptLives = int.MinValue;
            RogueSave.Drop(Endless);
            return;
        }
        int lives = Lives;
        bool pause = GamePauseController.IsPaused, hurt = lives < keptLives || keptLives == int.MinValue, stops = pause && !keptPause;
        keptPause = pause;
        keepClock += Time.unscaledDeltaTime;
        if (!hurt && !stops && (pause || keepClock < (Revision != keptRevision ? KeepGap : KeepEvery))) { if (lives > keptLives) keptLives = lives; return; }
        keptLives = lives;
        Keep(false);
    }

    void OnApplicationQuit() => Keep(true);
    void OnApplicationPause(bool away) { if (away) Keep(true); }

    // Everything that a room needs to go on from here. Without a clear moment the last one stays.
    internal void Keep(bool now)
    {
        if (back != null || Leaving || !QuickRooms.Active || !NetSync.ShouldSimulateLocally || AdventureSession.Stage == null || !game || game.IntroIsRunning) return;
        if (Portray() is not { } moment) return;
        keepClock = 0f;
        keptRevision = Revision;
        RogueSave.Keep(moment, now);
    }

    // The drawing of the room. A rival that has fallen does not come back with it.
    CustomStage keptStage;
    string keptDrawing = "";

    protected string Drawing(bool fight)
    {
        var stage = AdventureSession.Stage;
        if (keptStage != stage || !fight && stage.boss != 0)
        {
            keptStage = stage;
            var drawing = stage.boss != 0 && !fight ? CustomStage.FromJson(stage.ToJson()) : stage;
            if (!fight) drawing.boss = 0;
            keptDrawing = drawing.ToJson();
        }
        return keptDrawing;
    }

    protected void PortrayPeople(RogueSnapshot moment, IEnumerable<int> players)
    {
        foreach (int id in players)
        {
            var body = RogueDirector.Body(id);
            var walk = body ? body.GetComponent<MovementController>() : null;
            bool rising = walk && walk.Rising, up = walk && !walk.isDead;
            // Who is on the way back up already lost what they carried, but their book was written before that.
            var person = RogueSave.Portray(id, up ? PlayerPersistentStats.Capture(walk, body.GetComponent<BombController>()) : PlayerPersistentStats.Get(id));
            person.down = !up && !rising;
            if (body) person.place = body.transform.position;
            if (rising) (person.life, person.safe) = (1, 3f);
            else if (up && body.TryGetComponent<CharacterHealth>(out var health)) (person.life, person.safe) = (health.life, health.SafeSeconds);
            moment.people.Add(person);
        }
    }

    protected static RogueSnapshot.Person PortrayRival(GameObject rival)
    {
        var person = RogueSave.Portray(StageBoss.PlayerId, PlayerPersistentStats.Capture(rival.GetComponent<MovementController>(), rival.GetComponent<BombController>()));
        person.place = rival.transform.position;
        return person;
    }

    protected void PortrayRoom(RogueSnapshot moment, bool fight)
    {
        moment.stage = Drawing(fight);
        moment.hazards = game.Hazards ? game.Hazards.Snapshot() ?? System.Array.Empty<Vector3Int>() : System.Array.Empty<Vector3Int>();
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
        foreach (var bomb in Bomb.ActiveBombs)
        {
            if (!bomb || bomb.HasExploded || !bomb.Owner || !bomb.Owner.TryGetComponent<PlayerIdentity>(out var owner)) continue;
            // The last bombs of a rival that has fallen go with it.
            if (!fight && owner.playerId == StageBoss.PlayerId) continue;
            int cell = Cell(bomb.transform.position);
            // One in the air comes down on the next open place.
            if (cell < 0 || !Open(cell % CustomStage.Width, cell / CustomStage.Width)) cell = Landing(bomb.transform.position);
            if (cell < 0) continue;
            var charge = bomb.Rogue;
            moment.bombs.Add(new RogueSnapshot.Charge
            {
                owner = owner.playerId, place = Center(cell), fuse = Mathf.Max(0.05f, bomb.RemainingFuseSeconds), rogue = charge != null, extra = bomb.IsExtra,
                first = (int)(charge?.first ?? 0), second = (int)(charge?.second ?? 0), fused = charge is { Fused: true }, levels = charge?.levels ?? System.Array.Empty<int>(),
                crit = charge?.blast is { crit: true }, solo = charge?.blast is { solo: true }
            });
        }
    }

    // ----- Places -----

    protected static Vector3Int Tile(int cell) => BattleArenaLayout.Origin + new Vector3Int(cell % CustomStage.Width, -(cell / CustomStage.Width), 0);
    protected static bool Known(int cell) => cell >= 0 && cell < CustomStage.Cells;
    protected static Vector3 Center(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);

    protected static int Cell(Vector3 place)
    {
        var way = place - BattleArenaLayout.CellCenter(0, 0);
        int x = Mathf.RoundToInt(way.x), y = -Mathf.RoundToInt(way.y);
        return x < 0 || y < 0 || x >= CustomStage.Width || y >= CustomStage.Height ? -1 : y * CustomStage.Width + x;
    }

    protected bool Open(int x, int y)
    {
        if (x < 0 || y < 0 || x >= CustomStage.Width || y >= CustomStage.Height || map.IsWall(x, y)) return false;
        var tile = BattleArenaLayout.Origin + new Vector3Int(x, -y, 0);
        return !game.indestructibleTilemap.HasTile(tile) && !game.destructibleTilemap.HasTile(tile);
    }

    int Landing(Vector3 from)
    {
        int best = -1;
        float bestGap = float.MaxValue;
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            int x = cell % CustomStage.Width, y = cell / CustomStage.Width;
            float gap = ((Vector2)(from - Center(cell))).sqrMagnitude;
            if (gap >= bestGap || !Open(x, y) || map.HasFootprint(x, y) || !map.Reaches(x, y)) continue;
            bestGap = gap;
            best = cell;
        }
        return best;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCurrent() => current = null;
}
