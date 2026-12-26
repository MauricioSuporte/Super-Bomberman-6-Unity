using System;
using System.Collections;
using System.Threading;
using Assets.Scripts.SaveSystem;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class DiscordRichPresenceController : MonoBehaviour
{
    const string ApplicationId = "1514671580762869981";
    const string LargeImageKey = "sb6_cover_v2";
    const string LargeImageText = "Super Bomberman 6";
    const string SmallImageKey = "sb6_logo";
    const string SmallImageText = "Super Bomberman 6";
    const float RefreshSeconds = 15f;

    // De quanto em quanto tempo a worker thread reavalia a conexão (caso o Discord
    // seja aberto depois). Não afeta a main thread — roda toda em background.
    const int WorkerReconnectPollMs = 5000;

    static DiscordRichPresenceController instance;

    DiscordIpcClient client;
    long startedAtUnixSeconds;

    // ===== Ponte main thread -> worker thread =====
    // A main thread monta a activity (lendo estado do jogo) e a entrega aqui.
    // A worker thread consome e faz TODO o I/O bloqueante do named pipe.
    readonly object gate = new object();
    DiscordRichPresenceActivity pendingActivity;
    bool activityDirty;
    volatile bool workerRunning;
    Thread workerThread;
    AutoResetEvent workerSignal;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null)
            return;

        var go = new GameObject(nameof(DiscordRichPresenceController));
        instance = go.AddComponent<DiscordRichPresenceController>();
        DontDestroyOnLoad(go);
    }

    internal static string IncomingInvite;

    void Update()
    {
        string id = Interlocked.Exchange(ref IncomingInvite, null);
        if (Mirror.NetworkClient.active || Mirror.NetworkServer.active || !OnlineRoomBrowser.QueueInvite(id)) return;
        if (SceneManager.GetActiveScene().name != NetworkLobby.SceneName)
            SceneManager.LoadScene(NetworkLobby.SceneName);
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        startedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        client = new DiscordIpcClient(ApplicationId);

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR && !UNITY_SERVER
        if (!Application.isBatchMode)
        {
            try
            {
                string executable = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                foreach (string scheme in new[] { "sb6", "discord-" + ApplicationId })
                {
                    using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + scheme);
                    key.SetValue("", "URL:Super Bomberman 6");
                    key.SetValue("URL Protocol", "");
                    using var command = key.CreateSubKey(@"shell\open\command");
                    command.SetValue("", "\"" + executable + "\" \"%1\"");
                }
            }
            catch (Exception ex) { Debug.LogWarning("Room invite registration: " + ex.Message); }
        }
#endif
        StartWorker();
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        StartCoroutine(PresenceLoop());
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    void OnApplicationQuit()
    {
        StopWorker();
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        StopWorker();
    }

    void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        PostPresence(scene.name);
    }

    // Atualiza a presença periodicamente (player count, timestamps podem mudar).
    // Apenas monta o estado e sinaliza a worker — nunca toca no pipe.
    IEnumerator PresenceLoop()
    {
        var wait = new WaitForSecondsRealtime(RefreshSeconds);

        while (true)
        {
            PostPresence(SceneManager.GetActiveScene().name);
            yield return wait;
        }
    }

    // === Main thread: monta a activity (lê APIs do Unity) e entrega à worker ===
    public static void RefreshOnlinePresence()
    {
        if (instance != null) instance.PostPresence(SceneManager.GetActiveScene().name);
    }

    void PostPresence(string sceneName)
    {
        if (client == null)
            return;

        DiscordRichPresenceActivity activity = BuildActivity(sceneName);

        lock (gate)
        {
            pendingActivity = activity;
            activityDirty = true;
        }

        workerSignal?.Set();
    }

    // ===== Worker thread: TODO o I/O bloqueante do Discord acontece aqui =====
    void StartWorker()
    {
        workerSignal = new AutoResetEvent(false);
        workerRunning = true;
        workerThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "DiscordIpcWorker"
        };
        workerThread.Start();
    }

    void WorkerLoop()
    {
        while (workerRunning)
        {
            // Acorda por novo estado (Set) ou por timeout (reavaliar reconexão).
            workerSignal.WaitOne(WorkerReconnectPollMs);

            if (!workerRunning)
                break;

            DiscordRichPresenceActivity activity;
            bool dirty;
            lock (gate)
            {
                activity = pendingActivity;
                dirty = activityDirty;
            }

            if (activity == null)
                continue;

            bool wasConnected = client.IsConnected;
            if (!wasConnected)
                client.TryConnect(); // barato quando o Discord está fechado (guard de pipe)

            // Envia quando há mudança nova, ou logo após uma (re)conexão.
            if (client.IsConnected && (dirty || !wasConnected))
            {
                client.SetActivity(activity);

                lock (gate)
                {
                    if (pendingActivity == activity)
                        activityDirty = false;
                }
            }
        }

        // Encerramento limpo — ainda fora da main thread.
        try { client?.ClearActivity(); } catch { /* Discord pode já estar fechado */ }
        try { client?.Dispose(); } catch { /* idem */ }
    }

    void StopWorker()
    {
        if (workerThread == null)
            return;

        workerRunning = false;
        workerSignal?.Set();

        // Dá um tempo para a worker enviar o "clear" e desconectar. Sendo background
        // thread, mesmo que estoure o timeout o processo encerra normalmente.
        workerThread.Join(1000);
        workerThread = null;

        workerSignal?.Dispose();
        workerSignal = null;
    }

    DiscordRichPresenceActivity BuildActivity(string sceneName)
    {
        int partyMax = GetPartyMax(sceneName);
        int playerCount = GetActivePlayerCount(partyMax);
        string playerText = playerCount == 1 ? "1 player" : playerCount + " players";

        var activity = new DiscordRichPresenceActivity
        {
            Details = "Playing Super Bomberman 6",
            State = "Getting ready to play",
            StartTimestamp = startedAtUnixSeconds,
            LargeImageKey = LargeImageKey,
            LargeImageText = LargeImageText,
            SmallImageKey = SmallImageKey,
            SmallImageText = SmallImageText,
            PartyId = "local-session",
            PartySize = partyMax > 0 ? playerCount : 0,
            PartyMax = partyMax
        };

        if (string.IsNullOrWhiteSpace(sceneName))
            return activity;

        if (sceneName == NetworkLobby.SceneName)
        {
            bool connected = Mirror.NetworkClient.isConnected || Mirror.NetworkServer.active;
            activity.Details = "Online Lobby";
            activity.State = "Browsing online rooms";
            if (connected)
            {
                string mode = BombermanNetworkManager.RoomMode switch
                {
                    OnlineRoomMode.NormalGame => "Normal Game",
                    OnlineRoomMode.BossRush => "Boss Rush",
                    _ => "Battle Mode"
                };
                activity.State = mode + " - Waiting for players";
                activity.PartyId = OnlineRoomBrowser.CurrentRoomId;
                activity.JoinSecret = OnlineRoomBrowser.CurrentJoinSecret;
                activity.PartySize = Mathf.Max(1, BombermanNetworkManager.RoomPlayers.Length);
                activity.PartyMax = BombermanNetworkManager.RoomCapacity;
            }
            return activity;
        }

        if (sceneName.StartsWith("Stage_", StringComparison.Ordinal))
        {
            activity.Details = AdventureSession.Active
                ? "Adventure - " + FormatNormalGameDifficulty(AdventureSession.Difficulty)
                : BossRushSession.IsActive
                ? "Boss Rush - " + FormatBossRushDifficulty(BossRushSession.CurrentDifficulty)
                : "Normal Game - " + FormatNormalGameDifficulty(SaveSystem.GetActiveNormalGameDifficulty());
            activity.State = (AdventureSession.Active ? $"Stage {AdventureSession.Index + 1}/{AdventureSession.Count}" : FormatStageName(sceneName)) + " - " + playerText;
            return activity;
        }

        if (sceneName.StartsWith("BattleMode_", StringComparison.Ordinal))
        {
            activity.Details = FormatBattleModeDetails();
            activity.State = FormatBattleModeName(sceneName) + " - " + playerText;
            return activity;
        }

        switch (sceneName)
        {
            case "TitleScreen":
                activity.Details = "At the title screen";
                activity.State = "Getting ready to play";
                break;

            case "SaveFileMenu":
                activity.Details = "Choosing a save file";
                activity.State = playerText;
                break;

            case "SkinSelect":
                activity.Details = "Choosing bombers";
                activity.State = playerText;
                break;

            case "WorldMap":
                activity.Details = "On the world map";
                activity.State = playerText;
                break;

            case "BossRush":
                activity.Details = "Boss Rush";
                activity.State = "Preparing a run";
                break;

            case "BattleModeMenu":
                activity.Details = "Battle Mode";
                activity.State = "Setting up a match";
                break;

            case StageTestPlay.EditorScene:
                activity.Details = "Creating a stage";
                activity.State = "Stage Creator";
                break;

            case "ControlsMenu":
                activity.Details = "Configuring controls";
                activity.State = "Editing input settings";
                break;

            case "Achievements":
                activity.Details = "Checking achievements";
                activity.State = "Viewing progress";
                break;
        }

        return activity;
    }

    static int GetActivePlayerCount(int partyMax)
    {
        int playerCount;

        if (BossRushSession.IsActive)
            playerCount = BossRushSession.RunPlayerCount;
        else
            playerCount = GameSession.Instance != null
                ? GameSession.Instance.ActivePlayerCount
                : 1;

        if (partyMax <= 0)
            return playerCount;

        return Mathf.Clamp(playerCount, 1, partyMax);
    }

    static int GetPartyMax(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            return 0;

        if (sceneName.StartsWith("BattleMode_", StringComparison.Ordinal) ||
            string.Equals(sceneName, "BattleModeMenu", StringComparison.Ordinal))
            return GameSession.MaxPlayerId;

        if (sceneName.StartsWith("Stage_", StringComparison.Ordinal) ||
            string.Equals(sceneName, "SkinSelect", StringComparison.Ordinal) ||
            string.Equals(sceneName, "SaveFileMenu", StringComparison.Ordinal) ||
            string.Equals(sceneName, "WorldMap", StringComparison.Ordinal) ||
            string.Equals(sceneName, "BossRush", StringComparison.Ordinal))
            return 4;

        return 0;
    }

    static string FormatStageName(string sceneName)
    {
        return "Stage " + sceneName.Substring("Stage_".Length);
    }

    static string FormatBattleModeName(string sceneName)
    {
        if (sceneName == "BattleMode_" + BattleArenaLayout.CustomStage) return "Custom Stage";
        return "Battle Stage " + sceneName.Substring("BattleMode_".Length);
    }

    static string FormatNormalGameDifficulty(NormalGameDifficulty difficulty)
    {
        return difficulty switch
        {
            NormalGameDifficulty.Easy => "Easy",
            NormalGameDifficulty.Hard => "Hard",
            NormalGameDifficulty.Hardcore => "Hardcore",
            _ => "Normal"
        };
    }

    static string FormatBossRushDifficulty(BossRushDifficulty difficulty)
    {
        return difficulty switch
        {
            BossRushDifficulty.EASY => "Easy",
            BossRushDifficulty.HARD => "Hard",
            BossRushDifficulty.NIGHTMARE => "Nightmare",
            _ => "Normal"
        };
    }

    static string FormatBattleModeDetails()
    {
        if (!HasBattleModeComPlayer())
            return "Battle Mode";

        BattleModeComputerLevel level = BattleModeRules.Instance != null
            ? BattleModeRules.Instance.CurrentComputerLevel
            : SaveSystem.GetBattleModeComputerLevel();

        return "Battle Mode - COM: " + FormatBattleModeComputerLevel(level);
    }

    static bool HasBattleModeComPlayer()
    {
        BattleModePlayerControlMode[] modes = SaveSystem.GetBattleModePlayerControlModes();
        for (int i = 0; i < modes.Length; i++)
        {
            if (modes[i] == BattleModePlayerControlMode.Com)
                return true;
        }

        return false;
    }

    static string FormatBattleModeComputerLevel(BattleModeComputerLevel level)
    {
        return level switch
        {
            BattleModeComputerLevel.Easy => "Easy",
            BattleModeComputerLevel.Hard => "Hard",
            _ => "Normal"
        };
    }
}
