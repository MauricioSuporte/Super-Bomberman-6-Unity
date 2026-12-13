using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    /// <summary>
    /// F5a — anúncio de fim de round (host → clientes). kind: 0=vitória,
    /// 1=empate, 2=empate por tempo. winnerId válido só quando kind==0.
    /// </summary>
    public struct RoundOverMessage : NetworkMessage
    {
        public int winnerId;
        public byte kind;
        public bool matchComplete;
        public int[] survivingWinnerIds;
        public int[] activePlayerIds; // F5a-3: players na partida (linhas do placar)
        public int[] wins;            // F5a-3: vitórias por player (paralelo ao acima)
    }

    /// <summary>F5a — relógio de round replicado (host → clientes).</summary>
    public struct RoundTimerMessage : NetworkMessage
    {
        public float remaining;
        public bool hasLimit;
    }

    /// <summary>
    /// NetworkManager da POC de Battle Mode online (host-autoritativo).
    ///
    /// Responsabilidades:
    ///   - Manter <see cref="NetSync.Mode"/> coerente com o estado da rede.
    ///   - Atribuir um playerId (1..6) determinístico por conexão. O host
    ///     é sempre o player 1.
    ///   - Spawnar o Player na posição de spawn resolvida pelo PlayersSpawner
    ///     da cena (reaproveita o layout já existente do Battle Mode).
    ///   - Refletir os players ativos no GameSession para HUD/regras.
    ///
    /// Wiring no Editor: ver Docs/multiplayer/mirror-battlemode-poc.md.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public partial class BombermanNetworkManager : NetworkManager
    {
        // Conexão -> playerId atribuído (lado servidor).
        readonly Dictionary<int, int> playerIdByConnection = new();

        [Header("Servidor dedicado (F5d)")]
        [SerializeField] string dedicatedBattleScene = "BattleMode_1";
        [SerializeField] int minPlayersToAutoStart = 2;
        bool dedicatedServer;

        // ---- Ciclo de vida / modo ----------------------------------------

        public override void Awake()
        {
            if (singleton != null && singleton != this) { Destroy(gameObject); return; }
            base.Awake();
            if (singleton != this) return;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += CoopSceneLoaded;
            if (authenticator == null)
                authenticator = gameObject.AddComponent<OnlineVersionAuthenticator>();
            // A cena tem um NetworkManager → é destinada a rede. Impede o gameplay
            // (ex.: relógio de round) de rodar antes de clicar Host/Client.
            NetSync.IsNetworkedScene = true;
            dedicatedServer = HasArg("-server");
#if UNITY_SERVER
            dedicatedServer = true;
#if DEBUG
            // Explicit development-only loopback load generator, never a release role.
            if (Debug.isDebugBuild && HasArg("-load-test-client")) dedicatedServer = false;
#endif
#endif
            if (dedicatedServer)
            {
                try
                {
                    ConfigureDedicatedProcess();
                }
                catch (System.Exception error) when (error is System.ArgumentException || error is System.InvalidOperationException)
                {
                    enabled = false;
                    Debug.LogError("[Dedicated] " + error.Message);
                    Application.Quit(1);
                    return;
                }
            }
        }

        static bool HasArg(string arg)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], arg, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public override void OnDestroy()
        {
            // Só o singleton real limpa a flag. Ao recarregar a cena para o próximo
            // round (F5b), o Mirror cria um clone do NetworkManager (objeto de cena)
            // e o destrói via singleton; esse clone NÃO pode limpar a flag.
            if (NetworkManager.singleton == null || NetworkManager.singleton == this)
                NetSync.IsNetworkedScene = false;

            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= CoopSceneLoaded;
            ClearCoopWorld();
            DisposeDedicatedMetrics();
            base.OnDestroy(); // cleanup do Mirror (singleton/estáticos)
        }

        // F5c — host inicia a partida a partir do lobby (troca coordenada de cena).
        public static void ServerStartMatch(string battleSceneName)
        {
            if (!NetworkServer.active || singleton == null)
                return;
            if (string.IsNullOrWhiteSpace(battleSceneName) ||
                singleton is not BombermanNetworkManager manager || manager.playerIdByConnection.Count < 2)
                return;

            singleton.ServerChangeScene(battleSceneName);
        }

        // F5c — fim de partida: volta todos ao lobby (a sessão continua ativa).
        public static void ServerReturnToLobby()
        {
            if (!NetworkServer.active || singleton == null)
                return;

            if (singleton is BombermanNetworkManager manager)
            {
                manager.selectionHeld.Clear();
                manager.selectionPressed.Clear();
            }
            GameSession.Instance?.EndBattleMatch();
            if (IsCoopRoom) BossRushSession.CancelRun();
            BattleModeMenu.OpenDirectlyAtStageSelect = false;
            singleton.ServerChangeScene(NetworkLobby.SceneName);
        }

        // F5d — servidor dedicado: sem GUI pra clicar "Start", então iniciamos a
        // partida sozinhos quando há jogadores suficientes no lobby. Deferido
        // (Invoke) para não trocar de cena de dentro do OnServerAddPlayer.
        void TryDedicatedAutoStart()
        {
            if (!dedicatedServer || !HasArg("-server-autostart") || !InLobbyScene())
                return;
            if (playerIdByConnection.Count < minPlayersToAutoStart)
                return;

            CancelInvoke(nameof(DedicatedStartMatch));
            Invoke(nameof(DedicatedStartMatch), 1f);
        }

        void DedicatedStartMatch()
        {
            if (dedicatedServer && InLobbyScene() &&
                playerIdByConnection.Count >= Mathf.Max(2, minPlayersToAutoStart))
            {
                Debug.Log("[Net] servidor dedicado: " + playerIdByConnection.Count +
                          " jogadores — iniciando partida (" + dedicatedBattleScene + ")");
                ServerStartMatch(dedicatedBattleScene);
            }
        }

        static bool InLobbyScene()
        {
            return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == NetworkLobby.SceneName;
        }

        // F5b — inicia o próximo round: recarrega a cena atual de forma coordenada
        // (o Mirror leva os clientes junto e, com autoCreatePlayer, re-spawna os
        // players das conexões existentes — AllocatePlayerId devolve o mesmo id
        // porque playerIdByConnection sobrevive ao reload, NM é dontDestroyOnLoad).
        public static void ServerStartNextRound()
        {
            if (!NetworkServer.active || singleton == null)
                return;

            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            singleton.ServerChangeScene(scene);
        }

        public override void OnStartHost()
        {
            base.OnStartHost();
            NetSync.Mode = NetSync.NetMode.Host;
        }

        public override void OnStopHost()
        {
            base.OnStopHost();
            NetSync.Reset();
        }

        // OnStartClient roda tanto no host quanto no client puro; só forçamos
        // Client quando NÃO somos o servidor (host já foi setado acima).
        public override void OnStartClient()
        {
            base.OnStartClient();
            NetworkClient.RegisterHandler<PersonalAchievementEvent>(result => result.RecordLocally());
            InitializeChatClient();
            InitializeBattleStartClient();
            if (NetworkServer.active) InitializeCoopClient();
            if (!NetworkServer.active)
            {
                NetSync.Mode = NetSync.NetMode.Client;
                InitializeRoomClient();
                DestroyPreExistingLocalPlayers();
                // F5a — cliente puro escuta os anúncios do host.
                NetworkClient.RegisterHandler<RoundOverMessage>(message =>
                {
                    if (IsBattleArena && OnlineVersionAuthenticator.RequestSpectator &&
                        StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning)
                        spectatorRoundMessages.Add(message);
                    else
                        OnRoundOverMessage(message);
                });
                NetworkClient.RegisterHandler<RoundTimerMessage>(OnRoundTimerMessage);
            }
        }

        static void OnRoundOverMessage(RoundOverMessage msg)
        {
            if (msg.kind == 0) BattleModeHud.CaptureDisplayedVictorySnapshot();
            // F5a-3 — aplica players ativos + placar replicados antes do scoreboard
            // (o presenter lê do GameSession; o cliente não tinha esses dados).
            if (GameSession.Instance != null && msg.activePlayerIds != null)
            {
                GameSession.Instance.SetActivePlayerIds(new List<int>(msg.activePlayerIds));
                if (msg.wins != null)
                {
                    int n = Mathf.Min(msg.activePlayerIds.Length, msg.wins.Length);
                    for (int i = 0; i < n; i++)
                        GameSession.Instance.SetBattleMatchWins(msg.activePlayerIds[i], msg.wins[i]);
                }
            }

            if (GameManager.Instance != null)
                GameManager.Instance.PlayOnlineRoundOver(msg.winnerId, msg.kind, msg.matchComplete, msg.survivingWinnerIds);
        }

        static void OnRoundTimerMessage(RoundTimerMessage msg)
        {
            if (GameManager.Instance != null)
                GameManager.Instance.ApplyNetworkTimer(msg.remaining, msg.hasLimit);
        }

        // F5a — host replica o relógio de round aos clientes remotos.
        public static void ServerBroadcastTimer(float remaining, bool hasLimit)
        {
            if (!NetworkServer.active)
                return;

            var msg = new RoundTimerMessage { remaining = remaining, hasLimit = hasLimit };
            if (singleton is BombermanNetworkManager manager) manager.battleTimer = msg;
            foreach (var conn in NetworkServer.connections.Values)
            {
                if (conn == null || !conn.isAuthenticated || conn == NetworkServer.localConnection)
                    continue;
                conn.Send(msg);
            }
        }

        // F5a — host anuncia o fim de round APENAS aos clientes remotos (o host
        // já toca a apresentação localmente). Custom message evita depender de um
        // objeto de cena com NetworkIdentity.
        public static void ServerBroadcastRoundOver(int winnerId, byte kind, bool matchComplete = false, int[] survivingWinnerIds = null)
        {
            if (!NetworkServer.active)
                return;

            // F5a-3 — snapshot do placar do host (já pós-vitória) para o cliente.
            var idList = new List<int>();
            if (GameSession.Instance != null)
                GameSession.Instance.GetActivePlayerIds(idList);

            int[] activeIds = idList.ToArray();
            int[] wins = new int[activeIds.Length];
            if (GameSession.Instance != null)
                for (int i = 0; i < activeIds.Length; i++)
                    wins[i] = GameSession.Instance.GetBattleMatchWins(activeIds[i]);

            var msg = new RoundOverMessage
            {
                winnerId = winnerId,
                kind = kind,
                matchComplete = matchComplete,
                survivingWinnerIds = survivingWinnerIds,
                activePlayerIds = activeIds,
                wins = wins,
            };
            if (singleton is BombermanNetworkManager manager) manager.battleRoundMessages.Add(msg);

            foreach (var conn in NetworkServer.connections.Values)
            {
                if (conn == null || !conn.isAuthenticated || conn == NetworkServer.localConnection)
                    continue;
                conn.Send(msg);
            }
        }

        public override void OnStopClient()
        {
            ClearRevengeCarts(true);
            GetComponent<NetworkBombMotionLifetime>()?.Clear();
            if (!NetworkServer.active) ClearPortalMaskViews();
            base.OnStopClient();
            if (!NetworkServer.active)
                NetSync.Reset();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            // Servidor é a autoridade de simulação. Em host, OnStartHost também
            // seta isto; no servidor DEDICADO (StartServer, sem cliente local)
            // é AQUI que definimos o modo — senão o servidor não simularia.
            NetSync.Mode = NetSync.NetMode.Host;
            playerIdByConnection.Clear();
            InitializeRoomServer();
            DestroyPreExistingLocalPlayers();
        }

        // Remove players spawnados localmente (offline, via PlayersSpawner na
        // intro da fase) antes de entrar online, para não coexistirem com os
        // players replicados pela rede. Players já networked (com
        // NetworkIdentity) são preservados.
        static void DestroyPreExistingLocalPlayers()
        {
            var ids = FindObjectsByType<PlayerIdentity>(FindObjectsInactive.Include);
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == null)
                    continue;
                if (ids[i].GetComponent<NetworkIdentity>() != null)
                    continue;
                Destroy(ids[i].gameObject);
            }
        }

        public override void OnStopServer()
        {
            ClearRevengeCarts(true);
            roomPresentationByConnection.Clear();
            ClearDedicatedAdminInput();
            base.OnStopServer();
            playerIdByConnection.Clear();
            if (global::SaveSystem.HasOnlineCoopSettings) BossRushSession.CancelRun();
            global::SaveSystem.EndOnlineBattleSettings();
            global::SaveSystem.EndOnlineCoopSettings();
        }

        // ---- Spawn de players --------------------------------------------

        public override void OnServerAddPlayer(NetworkConnectionToClient conn)
        {
            if (IsSpectatorConnection(conn)) return;
            int playerId = AllocatePlayerId(conn);
            if (playerId == 0) { conn.Disconnect(); return; }
            global::SaveSystem.SetBattleModePlayerControlMode(playerId, BattleModePlayerControlMode.Man);

            // F5c — no lobby não spawnamos player (só registramos a conexão/id). O
            // player nasce quando a partida começa: o ServerChangeScene para a cena
            // de batalha deixa localPlayer == null e o Mirror re-chama OnServerAddPlayer
            // (autoCreatePlayer) já na cena certa.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == NetworkLobby.SceneName || InAnyMenu)
            {
                SyncActivePlayersToSession();
                BroadcastRoom();
                TryDedicatedAutoStart();
                return;
            }

            if (IsCoopRoom && BossRushSession.IsActive && !BossRushSession.ShouldSpawnPlayer(playerId)) return;
            Vector3 spawnPos = ResolveSpawnPosition(playerId);
            GameObject player = Instantiate(playerPrefab, spawnPos, Quaternion.identity);

            if (player.TryGetComponent<NetworkPlayerSetup>(out var setup))
                setup.ServerAssignPlayerId(playerId);
            else
                Debug.LogError("[Net] playerPrefab sem NetworkPlayerSetup.");

            PrepareOnlinePlayer(player, playerId, false);
            NetworkServer.AddPlayerForConnection(conn, player);
            RegisterRoundPlayerSpawn(playerId);

            SyncActivePlayersToSession();
        }

        public override void OnApplicationQuit()
        {
            // Shutdown disconnects every peer. Those callbacks must not route
            // the departing process back into the lobby or start new loads.
            leavingRoom = true;
            base.OnApplicationQuit();
        }

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            if (!leavingRoom) BroadcastChatPresence(conn, false);
            nextChatByConnection.Remove(conn.connectionId);
            participantActivity.Remove(conn.connectionId);
            roomPresentationByConnection.Remove(conn.connectionId);
            if (authenticator is OnlineVersionAuthenticator names) names.ReleaseName(conn.connectionId);
            bool ownerLeft = playerIdByConnection.TryGetValue(conn.connectionId, out int departedId) &&
                departedId == RoomAdminPlayerId;
            playerIdByConnection.Remove(conn.connectionId);

            if (departedId > 0) PlayerInputManager.Instance?.ClearSyntheticPlayer(departedId);
            Debug.Log($"[Room] disconnect connection={conn.connectionId} player={departedId} owner={ownerLeft}");
            base.OnServerDisconnect(conn); // destrói os objetos do player
            if (departedId == 0) { if (!leavingRoom) BroadcastRoom(); return; }
            SyncActivePlayersToSession();
            selectionHeld.Clear();
            selectionPressed.Clear();
            selectionLastReceived.Clear();
            ClearDedicatedAdminInput();
            if (leavingRoom || !NetworkServer.active) return;
            if (dedicatedServer && playerIdByConnection.Count == 0 &&
                !(authenticator is OnlineVersionAuthenticator spectators && spectators.SpectatorCount > 0))
            {
                leavingRoom = true;
                StartCoroutine(StopDedicatedRoomAfterDisconnect());
                return;
            }

            // Never publish the departing owner's save under the replacement admin's id.
            if (ownerLeft) ownerFlowConfigured = false;
            RegisterRoomActivity();
            if (!returningAfterDeparture && (!InLobbyScene() || NetworkServer.isLoadingScene))
                StartCoroutine(ReturnAfterDeparture());
            BroadcastRoom();
        }

        bool returningAfterDeparture;

        System.Collections.IEnumerator ReturnAfterDeparture()
        {
            returningAfterDeparture = true;
            // Finish KCP's disconnect iteration and any outstanding scene load first.
            yield return null;
            while (NetworkServer.active && !leavingRoom && NetworkServer.isLoadingScene) yield return null;
            if (NetworkServer.active && !leavingRoom && !InLobbyScene())
            {
                ServerReturnToLobby();
                while (NetworkServer.active && NetworkServer.isLoadingScene) yield return null;
            }
            returningAfterDeparture = false;
        }

        int AllocatePlayerId(NetworkConnectionToClient conn)
        {
            if (playerIdByConnection.TryGetValue(conn.connectionId, out int existing))
                return existing;

            int assigned = FindAvailableRoomSlot(new HashSet<int>(playerIdByConnection.Values), RoomCapacity);
            if (assigned == 0) return 0;
            playerIdByConnection[conn.connectionId] = assigned;
            MarkParticipantActive(conn.connectionId);
            chatDepartedConnections.Remove(conn.connectionId);
            BroadcastChatPresence(conn, true);
            Debug.Log($"[Room] join connection={conn.connectionId} player={assigned}");
            return assigned;
        }

        Vector3 ResolveSpawnPosition(int playerId)
        {
            var spawner = FindAnyObjectByType<PlayersSpawner>();
            if (spawner != null)
                return spawner.GetResolvedSpawnPosition(playerId);

            // Fallback simples se a cena não tiver PlayersSpawner.
            return new Vector3(playerId * 2f - 6f, 0f, 0f);
        }

        void SyncActivePlayersToSession()
        {
            if (GameSession.Instance == null)
                return;

            var ids = new List<int>(playerIdByConnection.Values);
            if (ids.Count == 0)
                ids.Add(GameSession.MinPlayerId);

            if (RoomMode == OnlineRoomMode.BattleMode && !InLobbyScene() && !InConfiguration)
            {
                var modes = global::SaveSystem.GetBattleModePlayerControlModes();
                for (int i = 0; i < modes.Length; i++)
                    if (modes[i] == BattleModePlayerControlMode.Com && !ids.Contains(i + 1)) ids.Add(i + 1);
            }
            GameSession.Instance.SetActivePlayerIds(ids);
        }
    }
}
