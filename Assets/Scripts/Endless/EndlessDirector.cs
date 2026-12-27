using UnityEngine;

// Counts the time and the enemies of a round where the game is decided, and asks for the next one.
public sealed class EndlessDirector : MonoBehaviour
{
    public static EndlessDirector Instance { get; private set; }

    GameManager game;
    int most;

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
        most = Mathf.Max(most, game.EnemiesAlive);
        if (Fighting) EndlessRun.State.seconds += Time.deltaTime;
    }

    void Cleared() => StartCoroutine(EndlessRun.Cleared(game, most));
}
