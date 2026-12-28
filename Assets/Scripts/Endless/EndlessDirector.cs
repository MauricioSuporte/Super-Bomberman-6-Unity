using UnityEngine;

// Counts the time and the enemies of a round where the game is decided, and asks for the next one.
public sealed class EndlessDirector : MonoBehaviour
{
    public static EndlessDirector Instance { get; private set; }

    // Late enemies are fast, so everybody gets time to look at the room.
    const float SafeSeconds = 3f;

    GameManager game;
    int most;
    bool greeted;

    public bool Fighting => EndlessRun.State.Phase == EndlessPhase.Fight && !game.IntroIsRunning;
    public int Fallen => Mathf.Max(0, most - game.EnemiesAlive);

    public static void Create(GameManager game)
    {
        var director = game.gameObject.AddComponent<EndlessDirector>();
        director.game = game;
        Instance = director;
    }

    void Start() => game.OnAllEnemiesDefeated += Cleared;

    void OnDestroy()
    {
        if (game) game.OnAllEnemiesDefeated -= Cleared;
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (EndlessRun.State.Phase == EndlessPhase.Lost) QuickRooms.Rest();
        most = Mathf.Max(most, game.EnemiesAlive);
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

    void Cleared() => StartCoroutine(EndlessRun.Cleared(game, most));
}
