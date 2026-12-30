using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum EndlessPhase { Fight, Clear, Lost }

// The state that every peer reads. The one who decides the game writes it and sends it whole.
[Serializable]
public sealed class EndlessState
{
    public int seed, round, phase, kills, revision; // The first round is 0.
    public int song; // 0 changes by itself, the others are the choice of the player.
    public bool leaving;
    public float seconds;
    public string room = "", boss = "";
    public List<string> recent = new();
    public List<int> players = new(), fallen = new(); // The second ones sit this round out.
    public bool easy; // Who falls comes back in the next round, and not only after a rival.
    public EndlessPhase Phase => (EndlessPhase)phase;
}

// What this machine remembers of the mode.
[Serializable]
public sealed class EndlessRecord
{
    public int solo, team, runs, kills; // Rounds that were cleared, alone and with friends.
    public float soloTime, teamTime;
    public bool easy; // The last choice for a group.
    public List<EndlessCounted> counted = new(); // The last games. One that goes on is still the same game.
    public int Best(bool together) => together ? team : solo;
}

[Serializable] public sealed class EndlessCounted { public int seed, kills; }

// One round after the other until everybody falls. The rules are the ones of the Normal Game:
// blocks hide the items, one explosion is one hit, and what was collected stays for the next round.
public static class EndlessRun
{
    public const string HubScene = "EndlessHub";
    public const int BossEvery = 10, ThemeEvery = 3, MostFoes = 12, LastKept = 100000;

    public static bool Active { get; private set; }
    public static EndlessState State { get; private set; } = new();
    public static bool Counted { get; private set; }
    public static bool NewRecord { get; private set; }

    public static int Round => State.round + 1;
    public static bool IsBoss => IsBossRound(State.round);
    public static bool Together => State.players.Count > 1;
    public static EndlessRecord Own => SaveSystem.PersonalProfile.endless ??= new EndlessRecord();
    public static bool Ticking => State.Phase != EndlessPhase.Lost && !State.leaving;
    static bool Decides => NetSync.ShouldSimulateLocally;

    // Common enemies learn as the rounds go by. See EnemyTemper.
    public static int Temper => Mathf.Min(2, State.round / 16);
    public static float Pace => PaceOf(State.round);
    public static float PaceOf(int round) => Mathf.Min(1.75f, 1f + 0.02f * round);
    public static bool IsBossRound(int round) => (round + 1) % BossEvery == 0;
    // From round 41 on the common enemies need more than one explosion.
    public static int ExtraLife => Mathf.Min(3, State.round / 40);

    // ----- Songs -----

    public const int Songs = 5; // The last one belongs to the rivals.
    public static StageSong HubSong => RogueRun.SongNamed("SongEndlessHub");
    static StageSong SongOf(int number) => RogueRun.SongNamed("SongEndless" + number);
    public static StageSong Song => SongOf(Playing);
    // By itself it changes with the place, and starts at another one in every game.
    public static int Playing => State.song > 0 ? State.song : IsBoss ? Songs : (State.seed % (Songs - 1) + State.round / ThemeEvery) % (Songs - 1) + 1;

    public static IEnumerable<AudioClip> Clips()
    {
        for (int i = 1; i <= Songs; i++)
            if (SongOf(i) is { } song && song) { yield return song.intro; yield return song.loop; }
    }

    // From the pause menu. The peers hear what the one who decides the game plays.
    public static void ChangeSong(int step)
    {
        int before = Playing;
        State.song = (State.song + step + Songs + 1) % (Songs + 1);
        if (Playing == before || Song is not { } song || !song || GameMusicController.Instance == null) return;
        GameMusicController.Instance.UseAdventureSong();
        GameMusicController.Instance.PlayMusicIntroThenLoop(song.intro, song.volume, song.loop, song.volume);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Active = Counted = NewRecord = false;
        State = new EndlessState();
        SceneManager.sceneLoaded -= SceneLoaded;
        Application.quitting -= Count;
    }

    internal static int CheckSeed; // The checks play a known game.

    public static void Begin(IReadOnlyList<int> players, int seed = 0, int round = 0, bool easy = false)
    {
        if (seed == 0) (seed, CheckSeed) = (CheckSeed, 0);
        Gather(players);
        RogueSave.Drop(true); // One game at a time.
        State = new EndlessState { seed = seed != 0 ? seed : UnityEngine.Random.Range(1, int.MaxValue), round = round, song = State.song, players = new List<int>(players), easy = easy };
        Active = true;
        ResetCount();
        Listen();
        Open();
    }

    // Goes on with a kept game, from the moment in which it was left.
    public static bool Resume(RogueSnapshot moment, IReadOnlyList<int> players)
    {
        if (!RogueSave.Seat(moment, players) || CustomStage.FromJson(moment.stage) is not { } stage) return false;
        Gather(players);
        State = moment.endless;
        State.leaving = false;
        State.fallen ??= new List<int>();
        State.revision++;
        Active = true;
        ResetCount();
        Listen();
        RogueSave.Prepare(moment);
        AdventureSession.OpenQuickRoom(stage, State.round, State.round + 1, "Endless");
        return true;
    }

    static void Gather(IReadOnlyList<int> players)
    {
        PlayerPersistentStats.EnsureSessionBooted();
        if (GameSession.Instance == null) new GameObject("GameSession").AddComponent<GameSession>(); // The hub opened without the title before it.
        GameSession.Instance.EndBattleMatch();
        GameSession.Instance.ResetNormalGameLivesSession();
        GameSession.Instance.SetActivePlayerIds(new List<int>(players));
        PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
    }

    static void ResetCount()
    {
        Counted = NewRecord = false;
        // Closing the game keeps what was reached, like leaving through the menu.
        Application.quitting -= Count;
        Application.quitting += Count;
    }

    static void Listen()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }

    static void Open()
    {
        var stage = EndlessRooms.Build(State.seed, State.round, State.players.Count, State.recent, out string room);
        if (stage == null) { Leave(); return; }
        State.room = room;
        State.boss = stage.boss == 0 ? "" : StageBoss.Name((BomberCharacter)stage.bossCharacter);
        State.recent.Add(room);
        if (State.recent.Count > 12) State.recent.RemoveAt(0);
        State.phase = (int)EndlessPhase.Fight;
        State.leaving = false;
        State.revision++;
        AdventureSession.OpenQuickRoom(stage, State.round, State.round + 1, "Endless");
    }

    public static void Load() => AdventureSession.Load();

    static void Changed()
    {
        State.revision++;
        BombermanNetworkManager.ServerSendCoopSession();
    }

    // The last enemy fell. The way out opens in the middle, and whoever wants more items takes their time.
    public static IEnumerator Cleared(GameManager game, int foes)
    {
        if (State.Phase != EndlessPhase.Fight) yield break;
        // Some enemies split when they fall. Their halves arrive a moment later and count too.
        do yield return new WaitForSeconds(0.4f);
        while (!game.AreAllEnemiesCleared());
        if (!Active || State.Phase != EndlessPhase.Fight || !AnybodyStands()) yield break;
        State.phase = (int)EndlessPhase.Clear;
        State.kills += foes;
        Changed();
        Reward(Round);
        // Nobody looks for a portal in the dark.
        if (StageBlackout.Instance) StageBlackout.Instance.SetBlackoutActive(false);
        if (game.TryGetComponent<AdventureStage>(out var stage)) stage.PlaceExit();
    }

    // Whoever fell in this round won it with the team.
    internal static void Reward(int round)
    {
        var won = new PersonalAchievementEvent { action = AchievementAction.EndlessRoundWin, stageIndex = round };
        if (NetSync.IsOnline) BombermanNetworkManager.ServerAwardParticipants(won);
        else won.RecordLocally();
    }

    // Somebody stepped into the portal. The next round begins for everybody.
    public static void Enter(GameManager game)
    {
        if (!Active || State.Phase != EndlessPhase.Clear || State.leaving) return;
        State.leaving = true;
        Changed();
        game.EndRogueRoom(NextRound, LeaveSeconds);
    }

    const float LeaveSeconds = 0.6f;

    static bool AnybodyStands()
    {
        foreach (var player in FrameObjectCache<MovementController>.Active())
            if (player && player.CompareTag("Player") && !player.isDead && State.players.Contains(player.PlayerId)) return true;
        return false;
    }

    static void NextRound()
    {
        State.fallen = QuickDirector.WhoStaysOut(State.players, State.easy || IsBoss);
        State.round++;
        Open();
        Load();
    }

    public static void Fail(int foes)
    {
        if (!Active || State.Phase == EndlessPhase.Lost) return;
        // A round that was already over still counts when somebody walks into the last flame.
        if (State.Phase == EndlessPhase.Clear) State.round++;
        else State.kills += foes;
        State.phase = (int)EndlessPhase.Lost;
        Changed();
    }

    // Everybody writes the result in their own book, once.
    public static void Count()
    {
        if (Counted || !Active) return;
        Counted = true;
        if (Application.isBatchMode && NetSync.IsServer) return;
        NewRecord = Write(Own, State);
        SaveSystem.SavePersonalProfile();
    }

    // True for a new record. With as many rounds as before, the faster one counts.
    public static bool Write(EndlessRecord book, EndlessState state)
    {
        bool together = state.players.Count > 1;
        int cleared = state.round + (state.Phase == EndlessPhase.Clear ? 1 : 0);
        // A game that was left and goes on is counted again with what is new in it only.
        var before = state.seed == 0 ? null : book.counted.Find(entry => entry.seed == state.seed);
        if (before == null) book.runs++;
        book.kills += Mathf.Max(0, state.kills - (before?.kills ?? 0));
        if (state.seed != 0)
        {
            book.counted.Remove(before);
            book.counted.Add(new EndlessCounted { seed = state.seed, kills = Mathf.Max(state.kills, before?.kills ?? 0) });
            if (book.counted.Count > 12) book.counted.RemoveAt(0);
        }
        int best = book.Best(together);
        float time = together ? book.teamTime : book.soloTime;
        if (cleared < best || cleared == 0 || cleared == best && time > 0f && state.seconds >= time) return false;
        if (together) { book.team = cleared; book.teamTime = state.seconds; }
        else { book.solo = cleared; book.soloTime = state.seconds; }
        return cleared > best;
    }

    // For a kept game that nobody goes on with. Normally it was counted when they left, but the game may have been cut off.
    internal static void CountLate(EndlessState old)
    {
        Write(Own, old);
        SaveSystem.SavePersonalProfile();
    }

    public static void Again()
    {
        if (!Decides) return;
        var ids = new List<int>(State.players);
        Count();
        PlayerPersistentStats.RollbackStage();
        Begin(ids, easy: State.easy);
        Load();
    }

    public static void Leave()
    {
        if (EndlessDirector.Instance) EndlessDirector.Instance.Keep(true);
        End();
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        if (NetSync.IsServer) BomberSkinSelectMenu.PendingModeScene = HubScene;
        if (!BombermanNetworkManager.RouteOnlineMenuScene(HubScene)) SceneManager.LoadScene(HubScene);
    }

    public static void End()
    {
        if (!Active) return;
        Count();
        Application.quitting -= Count;
        Active = false;
        SceneManager.sceneLoaded -= SceneLoaded;
        PlayerPersistentStats.RollbackStage();
        AdventureSession.End();
        PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
        PlayerPersistentStats.RestoreSelections();
    }

    static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        if (scene.name == AdventureSession.SceneName) EndlessHud.Create();
        else End();
    }

    // ----- Online -----

    public static string Capture() => Active ? JsonUtility.ToJson(State) : "";

    public static void Apply(string json)
    {
        if (NetSync.IsServer || !BombermanNetworkManager.IsCoopRoom) return;
        var next = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<EndlessState>(json);
        if (next == null) { End(); return; }
        if (!Active || next.seed != State.seed) ResetCount();
        Active = true;
        State = next;
        Listen();
        if (SceneManager.GetActiveScene().name == AdventureSession.SceneName) EndlessHud.Create();
        if (State.Phase == EndlessPhase.Lost) Count();
    }
}

// The modes that go from room to room without the ceremony of a stage: no presentation, no portal, no dance.
public static class QuickRooms
{
    public static bool Active => RogueRun.Active || EndlessRun.Active;

    // The floor of the swamp arena. Everybody in it stands in water up to the knees.
    public const string SwampGround = "8";
    public static bool Swamp => Active && AdventureSession.Stage?.ground == SwampGround;
    // Where the water reaches, from the middle of the tile. Louies are taller.
    public const float Knees = -0.08f, MountKnees = 0.05f;

    // The game is over: the enemies and the machines of the arena stand still behind the result.
    // Every peer has its own machines. The enemies move only where the game is decided.
    static GameManager rested;

    public static void Rest()
    {
        if (NetSync.ShouldSimulateLocally)
            foreach (var enemy in FrameObjectCache<EnemyMovementController>.Active())
                if (enemy && enemy.enabled && enemy.gameObject.layer == LayerMask.NameToLayer("Enemy")) enemy.Rest();
        if (rested && rested == GameManager.Instance) return;
        rested = GameManager.Instance;
        CustomArena.Rest();
        if (!NetSync.ShouldSimulateLocally) return;
        foreach (var bomber in FrameObjectCache<MovementController>.Active())
            if (bomber && AdventureSession.IsBoss(bomber.PlayerId) && !bomber.isDead) bomber.SetInputLocked(true, true);
    }

    public static void Wade(EnemyMovementController enemy)
    {
        if (!Swamp || enemy.TryGetComponent<PlayerWaterSubmersionEffect>(out _)) return;
        enemy.gameObject.AddComponent<PlayerWaterSubmersionEffect>();
    }
}
