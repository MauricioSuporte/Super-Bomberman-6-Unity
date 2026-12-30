using System.Collections.Generic;
using UnityEngine;

// Counts the time and the enemies of a round where the game is decided, and asks for the next one.
public sealed class EndlessDirector : QuickDirector
{
    public static EndlessDirector Instance { get; private set; }

    // Late enemies are fast, so everybody gets time to look at the room.
    public const float SafeSeconds = 3f;

    int most, before; // The second one fell before the game was left.
    bool greeted;

    public bool Fighting => EndlessRun.State.Phase == EndlessPhase.Fight && !game.IntroIsRunning;
    public int Fallen => before + Mathf.Max(0, most - game.EnemiesAlive);

    public static void Create(GameManager game, CustomLayout map, Transform parent)
    {
        var director = game.gameObject.AddComponent<EndlessDirector>();
        Instance = director;
        director.Begin(game, map, parent);
    }

    // ----- A game that goes on -----

    protected override bool Endless => true;
    protected override bool Leaving => EndlessRun.State.leaving;
    protected override int Revision => EndlessRun.State.revision;
    protected override bool Playing => EndlessRun.State.Phase != EndlessPhase.Lost;

    protected override int Lives
    {
        get
        {
            int lives = 0;
            foreach (int id in EndlessRun.State.players) if (RogueDirector.Alive(id)) lives += 100 + RogueDirector.Life(id);
            return lives;
        }
    }

    internal override bool BringBack()
    {
        if (!base.BringBack()) return false;
        (greeted, before) = (back.greeted, back.summoned);
        return true;
    }

    protected override void PutBack(RogueSnapshot.Foe foe, GameObject body)
    {
        if (!body.TryGetComponent<CharacterHealth>(out var health)) return;
        health.life = foe.life;
        if (foe.safe > 0f) health.StartTemporaryInvulnerability(Mathf.Min(foe.safe, 3f));
    }

    public override RogueSnapshot Portray()
    {
        var state = EndlessRun.State;
        if (!Playing || state.leaving) return null;
        bool fight = state.Phase == EndlessPhase.Fight;
        var moment = new RogueSnapshot { state = new RogueState(), endless = state, greeted = greeted, summoned = fight ? Fallen : 0 };
        PortrayPeople(moment, state.players);
        if (moment.people.TrueForAll(person => person.down)) return null;
        if (fight)
        {
            foreach (var enemy in FrameObjectCache<EnemyMovementController>.Active())
                if (enemy && enemy.gameObject.layer == LayerMask.NameToLayer("Enemy") && Portray(enemy) is { } foe) moment.foes.Add(foe);
            if (EndlessRun.IsBoss)
            {
                // In the instant between the last blow and the way out, the moment before it stays.
                if (RogueDirector.Body(StageBoss.PlayerId) is not { } rival || !rival || rival.GetComponent<MovementController>().isDead) return null;
                var person = PortrayRival(rival);
                (person.life, person.safe) = (rival.GetComponent<CharacterHealth>().life, 0f);
                moment.people.Add(person);
            }
        }
        PortrayRoom(moment, fight);
        foreach (var (cell, item) in game.HiddenItems())
            moment.hidden.Add(new RogueSnapshot.Thing { type = (int)item, value = Cell(game.groundTilemap.GetCellCenterWorld(cell)) });
        if (!fight && FindAnyObjectByType<EndStagePortal>() is { } exit && exit) moment.gift = Cell(exit.transform.position);
        return moment;
    }

    // Null for one that is already gone. Who still has to fall apart comes back for a last blow.
    static RogueSnapshot.Foe Portray(EnemyMovementController enemy)
    {
        if (!enemy.TryGetComponent<CharacterHealth>(out var health)) return null;
        if ((health.IsDead || health.life <= 0) && !enemy.SplitsOnDeath) return null;
        return new RogueSnapshot.Foe { kind = enemy.name.Replace("(Clone)", ""), place = enemy.transform.position, life = Mathf.Max(1, health.life), safe = health.SafeSeconds };
    }

    // ----- The round -----

    void Start()
    {
        game.OnAllEnemiesDefeated += Cleared;
        if (back == null) return;
        LayItems();
        var hidden = new List<(Vector3Int, ItemType)>();
        foreach (var item in back.hidden) if (Known((int)item.value)) hidden.Add((Tile((int)item.value), (ItemType)item.type));
        game.HideAgain(hidden);
        if (EndlessRun.State.Phase != EndlessPhase.Clear) return;
        if (StageBlackout.Instance) StageBlackout.Instance.SetBlackoutActive(false);
        if (Known(back.gift)) game.PlacePortal(Tile(back.gift));
        else if (TryGetComponent<AdventureStage>(out var stage)) stage.PlaceExit();
    }

    void OnDestroy()
    {
        if (game) game.OnAllEnemiesDefeated -= Cleared;
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!EndlessRun.Active) return;
        if (EndlessRun.State.Phase == EndlessPhase.Lost) QuickRooms.Rest();
        most = Mathf.Max(most, game.EnemiesAlive);
        SendAway(EndlessRun.State.fallen);
        ReturnWhenReady();
        Follow();
        if (!greeted && Fighting) Greet();
        // Looking for more items after the fight takes time as well.
        if (EndlessRun.Ticking && !game.IntroIsRunning) EndlessRun.State.seconds += Time.deltaTime;
    }

    void Greet()
    {
        greeted = true;
        foreach (int id in EndlessRun.State.players)
            if (DebugItems.Body(id) is { } body && body && body.TryGetComponent<CharacterHealth>(out var health)) health.StartTemporaryInvulnerability(SafeSeconds);
    }

    void Cleared() => StartCoroutine(EndlessRun.Cleared(game, before + most));
}
