using System;
using Assets.Scripts.Netcode;
using Assets.Scripts.SaveSystem;
using UnityEngine;
using UnityEngine.SceneManagement;

// Plays the stages of an adventure one after the other, with the rules of the Normal Game.
// It never touches the save slots of the campaign.
public static class AdventureSession
{
    public const string SceneName = "Stage_Custom";

    static CustomAdventure adventure;
    static CustomLayout layout;
    static string stageJson;
    static bool fromFirst, bossLent;
    static BomberCharacter lentCharacter;
    static BomberSkin lentSkin;

    public static bool Active { get; private set; }
    public static bool Cleared { get; private set; } // The last stage is over.
    public static int Index { get; private set; }
    public static int Count { get; private set; }
    public static int Retries { get; private set; }
    public static float Seconds { get; private set; }
    public static string Name { get; private set; } = "";
    public static NormalGameDifficulty Difficulty { get; private set; } = NormalGameDifficulty.Normal;

    public static CustomLayout Layout => layout;
    public static CustomStage Stage => layout?.Stage;
    public static bool Testing => Active && CustomArena.Testing;
    public static bool HasBomberBoss => Active && Stage.boss == (int)StageBoss.Kind.Bomber;
    public static bool HasGiantBoss => Active && StageBoss.IsGiant(Stage.boss);
    static bool HardRun => Difficulty is NormalGameDifficulty.Hard or NormalGameDifficulty.Hardcore;
    // A boss made for the hard level is always hard. The others follow the run, as in the campaign:
    // more life, more speed and the attacks that only exist there.
    public static bool HardGiant => HasGiantBoss && (Stage.bossLevel > 1 || HardRun);
    public static BattleModeComputerLevel BossLevel => HardRun ? BattleModeComputerLevel.Hard : (BattleModeComputerLevel)Stage.bossLevel;
    public static bool IsBoss(int playerId) => playerId == StageBoss.PlayerId && HasBomberBoss;
    // The bomber boss against the players. Players are companions of each other.
    public static bool AreRivals(int one, int other) => IsBoss(one) != IsBoss(other);
    public static StageSong Song => RogueRun.Active ? RogueRun.Song : EndlessRun.Active ? EndlessRun.Song : Active ? StageMusic.OfStage(Stage, Index) : null;
    public static bool IsLast => Index >= Count - 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Active = Cleared = false;
        adventure = null;
        layout = null;
        SceneManager.sceneLoaded -= SceneLoaded;
    }

    public static void Begin(CustomAdventure source, int first, NormalGameDifficulty difficulty)
    {
        if (source == null || source.stages.Count == 0) return;
        End();
        PlayerPersistentStats.EnsureSessionBooted();
        LendBoss();
        adventure = source.Copy();
        Name = adventure.name;
        Count = adventure.stages.Count;
        Difficulty = difficulty;
        Seconds = 0f;
        Retries = 0;
        Cleared = false;
        Active = true;
        CommunityPlay.Launched = false;
        Open(Mathf.Clamp(first, 0, Count - 1));
        fromFirst = Index == 0;
        Refresh();
        Remember();
        CommunityPlay.Started(Stage.community, fromFirst);
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }

    static void LendBoss()
    {
        var boss = PlayerPersistentStats.Get(StageBoss.PlayerId);
        lentCharacter = boss.Character;
        lentSkin = boss.Skin;
        bossLent = true;
    }

    // The roguelike and the endless mode draw their rooms one at a time and play them here.
    public static void OpenRogueRoom(CustomStage room, int index) => OpenQuickRoom(room, index, RogueRun.Rooms, "Roguelike");

    public static void OpenQuickRoom(CustomStage room, int index, int count, string name)
    {
        if (!Active)
        {
            LendBoss();
            Active = true;
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }
        adventure = null;
        Cleared = fromFirst = false;
        Name = name;
        Index = index;
        Count = count;
        Retries = 0;
        Seconds = 0f;
        Difficulty = NormalGameDifficulty.Normal;
        stageJson = room.ToJson();
        layout = new CustomLayout(CustomStage.FromJson(stageJson));
    }

    static void Open(int index)
    {
        Index = index;
        stageJson = adventure.stages[index].ToJson();
        layout = new CustomLayout(CustomStage.FromJson(stageJson));
    }

    static void Remember()
    {
        if (!CustomArena.Testing) SaveSystem.RememberAdventureStage(adventure.id, Index);
    }

    // The power of a player who starts from nothing: enough to break the first blocks in safety.
    static void Refresh()
    {
        GameSession.Instance?.ResetNormalGameLivesSession();
        PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
        if (Active) StageStart.Equip(adventure?.StartOf(Index));
    }

    public static void Load()
    {
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        StagePreIntroPlayersWalk.SkipOnNextLoad();
        if (!BombermanNetworkManager.RouteCoopScene(SceneName)) SceneManager.LoadScene(SceneName);
    }

    // The clock counts every try of the stage, but not the pauses.
    public static void AddTime()
    {
        if (Active && NetSync.ShouldSimulateLocally) Seconds += Time.timeSinceLevelLoad;
    }

    public static void Retry()
    {
        AddTime();
        Retries++;
    }

    // Continues after a game over, with new lives and empty pockets.
    public static void Continue()
    {
        Refresh();
        Load();
    }

    // True while there is another stage. The caller loads it.
    public static bool Advance()
    {
        AddTime();
        if (!IsLast)
        {
            Open(Index + 1);
            Remember();
            return true;
        }
        Cleared = true;
        CommunityPlay.Finished(Stage.community, Seconds);
        // The maker reached the end of every stage in one go. That is the ticket to publish them.
        if (fromFirst && Stage.community.Length == 0 && !Application.isBatchMode) CommunityBook.RememberProof(adventure, Seconds);
        if (!CustomArena.Testing) SaveSystem.RememberAdventureClear(adventure.id, (int)Difficulty, Seconds);
        return false;
    }

    // Back to where the adventure started.
    public static void Leave()
    {
        if (RogueRun.Active) { RogueRun.Leave(); return; }
        if (EndlessRun.Active) { EndlessRun.Leave(); return; }
        bool testing = CustomArena.Testing;
        PlayerPersistentStats.RollbackStage();
        End();
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        if (testing)
        {
            StageTestPlay.End();
            SceneManager.LoadScene(StageTestPlay.EditorScene);
            return;
        }
        if (CommunityPlay.Launched)
        {
            CommunityPlay.Launched = false;
            CommunityPlay.Returned = true;
            SceneManager.LoadScene(StageTestPlay.EditorScene);
            return;
        }
        SaveFileMenu.OpenAdventuresOnNextOpen = true;
        if (!BombermanNetworkManager.RouteOnlineMenuScene("SaveFileMenu")) SceneManager.LoadScene("SaveFileMenu");
    }

    public static void End()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        if (!Active) return;
        Active = false;
        if (bossLent)
        {
            bossLent = false;
            Refresh();
            var boss = PlayerPersistentStats.Get(StageBoss.PlayerId);
            boss.Character = lentCharacter;
            boss.Skin = lentSkin;
        }
        Active = Cleared = false;
        adventure = null;
        layout = null;
        stageJson = null;
    }

    static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single && scene.name != SceneName) End();
    }

    // Gives everybody their things before they appear.
    internal static void PrepareStage()
    {
        StageStart.Equip(Stage);
        if (HasBomberBoss) StageBoss.Equip(PlayerPersistentStats.Get(StageBoss.PlayerId), Stage);
        RogueSave.Dress();
        if (StageIntroTransition.Instance is not { } intro) return;
        intro.world = 0;
        intro.stageNumber = Index + 1;
    }

    // Pickups of a stage that leaves them to the game. Later stages are a little poorer.
    public static int[] UsualItems()
    {
        var result = new int[GameManager.BattleModeHiddenDropEntries.Length];
        for (int i = 0; i < result.Length; i++)
        {
            var entry = GameManager.BattleModeHiddenDropEntries[i];
            result[i] = entry.Kind == GameManager.BattleModeHiddenDropEntryKind.RandomEggsMax ? 1
                : entry.Kind != GameManager.BattleModeHiddenDropEntryKind.Item ? 0
                : entry.ItemType switch
                {
                    ItemType.ExtraBomb => 2, ItemType.BlastRadius => 2, ItemType.SpeedIncrese => 1, ItemType.BombKick => 1, ItemType.Heart => 1, _ => 0
                };
        }
        return result;
    }

    public static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return $"{total / 60:00}:{total % 60:00}";
    }

    // The room is on a server, but the count and the proof belong to the owner of the room.
    static void FinishOnline()
    {
        if (Stage.community.Length > 0) { CommunityPlay.Finished(Stage.community, Seconds); return; }
        if (!fromFirst || Application.isBatchMode || !BombermanNetworkManager.IsRoomAdmin) return;
        foreach (string code in SaveSystem.PersonalProfile.customAdventures)
            if (CustomAdventure.FromCode(code) is { } own && own.id == Stage.adventure) CommunityBook.RememberProof(own, Seconds);
    }

    [Serializable]
    sealed class OnlineState
    {
        public bool active, cleared;
        public int index, count, retries, difficulty;
        public float seconds;
        public string name = "", stage = "";
    }

    // Every peer needs the drawing to build the same arena.
    public static string CaptureOnlineState() => !Active ? "" : JsonUtility.ToJson(new OnlineState
    {
        active = true, cleared = Cleared, index = Index, count = Count, retries = Retries, difficulty = (int)Difficulty,
        seconds = Seconds, name = Name, stage = stageJson
    });

    public static void ApplyOnlineState(string json)
    {
        if (!BombermanNetworkManager.IsCoopRoom || NetSync.IsServer) return;
        var state = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<OnlineState>(json);
        var stage = state is { active: true } ? CustomStage.FromJson(state.stage) : null;
        if (stage == null || !stage.InAdventure) { End(); return; }
        bool begins = !Active, ends = state.cleared && !Cleared;
        Active = true;
        Cleared = state.cleared;
        Count = EndlessRun.Active ? Mathf.Max(1, state.count) : Mathf.Clamp(state.count, 1, Mathf.Max(CustomAdventure.MaxStages, RogueRun.Rooms));
        Index = Mathf.Clamp(state.index, 0, Count - 1);
        Retries = Mathf.Max(0, state.retries);
        Seconds = Mathf.Max(0f, state.seconds);
        Difficulty = (NormalGameDifficulty)Mathf.Clamp(state.difficulty, 0, 3);
        Name = CustomStage.Clean(state.name, CustomStage.MaxName);
        if (stageJson != state.stage || layout == null)
        {
            stageJson = state.stage;
            layout = new CustomLayout(stage);
        }
        if (begins) CommunityPlay.Started(Stage.community, fromFirst = Index == 0 && !Cleared);
        if (ends) FinishOnline();
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }
}
