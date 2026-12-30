using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.Netcode
{
    public enum OnlineRoomMode { BattleMode, NormalGame, BossRush, Roguelike, Endless }

    public struct OnlineLobbySlotRequest : NetworkMessage { public int slot; }

    public struct OnlineRoomMessage : NetworkMessage
    {
        public int playerId;
        public int maxPlayers;
        public int adminPlayerId;
        public bool dedicated, completed;
        public float completedTime;
        public float timeoutSeconds;
        public int[] players;
        public string[] names, spectatorNames;
        public int spectatorLimit;
        public ushort[] characterUnlocks;
        public OnlineRoomMode mode;
        public string settings;
        public string menu;
        public string characters;
        public string progress, flowView;
        public int bossDifficulty;
        public bool ownerModeLocked;
    }

    // Reliable messages carry null for unchanged presentation fields; empty clears them.
    public sealed class OnlineRoomPresentationCache
    {
        bool initialized;
        OnlineRoomMessage previous;
        float nextHeartbeat;

        static bool SameValues<T>(T[] a, T[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (!EqualityComparer<T>.Default.Equals(a[i], b[i])) return false;
            return true;
        }

        static bool SameState(OnlineRoomMessage a, OnlineRoomMessage b) =>
            a.playerId == b.playerId && a.adminPlayerId == b.adminPlayerId &&
            a.dedicated == b.dedicated && a.completed == b.completed && a.completedTime == b.completedTime &&
            a.maxPlayers == b.maxPlayers && a.mode == b.mode && a.bossDifficulty == b.bossDifficulty && a.ownerModeLocked == b.ownerModeLocked &&
            a.settings == b.settings && a.menu == b.menu && a.characters == b.characters &&
            a.progress == b.progress && a.flowView == b.flowView && SameValues(a.players, b.players) && SameValues(a.names, b.names) &&
            a.spectatorLimit == b.spectatorLimit && SameValues(a.spectatorNames, b.spectatorNames) && SameValues(a.characterUnlocks, b.characterUnlocks);

        public bool Prepare(ref OnlineRoomMessage message, float now)
        {
            bool initial = !initialized;
            if (!initial && SameState(message, previous) && now < nextHeartbeat) return false;
            initialized = true;
            nextHeartbeat = now + 1f;
            var snapshot = message;
            if (!initial)
            {
                if (message.settings == previous.settings && message.progress == previous.progress && message.bossDifficulty == previous.bossDifficulty) message.settings = null;
                if (message.menu == previous.menu) message.menu = null;
                if (message.characters == previous.characters) message.characters = null;
                if (message.progress == previous.progress && message.bossDifficulty == previous.bossDifficulty) message.progress = null;
                if (message.flowView == previous.flowView) message.flowView = null;
            }
            previous = snapshot;
            return true;
        }
    }

    public struct OnlineSelectionInputMessage : NetworkMessage
    {
        public int held;
        public int pressed;
        public string scene;
    }

    public struct OnlineConfigureRoomMessage : NetworkMessage { public string ownerSave; public int bossDifficulty; }
    public struct PersonalRosterChanged : NetworkMessage { public ushort mask, rogue; }
    public struct OnlineLeaveRoomMessage : NetworkMessage { }

    public struct OnlinePauseMessage : NetworkMessage
    {
        public GamePauseController.OnlinePauseState state;
    }

    public struct OnlineRoundPresentationFinishedMessage : NetworkMessage
    {
        public string scene;
    }

    public partial class BombermanNetworkManager
    {
        public static int LocalRoomPlayerId { get; private set; }
        public static int[] RoomPlayers { get; private set; } = Array.Empty<int>();
        public static OnlineRoomMode RoomMode { get; private set; } = OnlineRoomMode.BattleMode;
        public static bool AcceptingRoomPlayers => NetworkServer.active && !NetworkServer.isLoadingScene &&
            SceneManager.GetActiveScene().name == NetworkLobby.SceneName && singleton is BombermanNetworkManager manager && manager.playerIdByConnection.Count < RoomCapacity;
        bool IsSpectatorConnection(NetworkConnectionToClient connection) => authenticator is OnlineVersionAuthenticator auth && auth.IsSpectator(connection.connectionId);
        public static string[] RoomSpectators { get; private set; } = Array.Empty<string>();
        public static int RoomSpectatorLimit { get; private set; }
        internal static void PrepareClientRoom(OnlineRoomMode mode) => RoomMode = mode;
        static int roomPlayerLimit;
        public static int RoomCapacity => roomPlayerLimit >= 2 ? Mathf.Min(roomPlayerLimit, OnlineRoomRules.Capacity(RoomMode)) : OnlineRoomRules.Capacity(RoomMode);
        static ushort[] roomCharacterUnlocks = Array.Empty<ushort>();
        public static bool CanChooseCharacter(int playerId, BomberCharacter character)
        {
            int index = Array.IndexOf(RoomPlayers, playerId);
            ushort mask = index >= 0 && index < roomCharacterUnlocks.Length ? roomCharacterUnlocks[index] : (ushort)0;
            return UnlockProgress.CanSelectWithMask(character, mask);
        }

        OnlineVersionAuthenticator.ParticipantProfile GetSelectionProfile(int playerId)
        {
            foreach (var connection in playerIdByConnection)
                if (connection.Value == playerId && NetworkServer.connections.TryGetValue(connection.Key, out var peer))
                    return peer.authenticationData as OnlineVersionAuthenticator.ParticipantProfile;
            return null;
        }

        public static bool TryGetSelectionPreference(int playerId, out BomberCharacter character, out BomberSkin skin)
        {
            character = default;
            skin = default;
            if (singleton is not BombermanNetworkManager manager || !NetworkServer.active) return false;
            if (playerId == LocalRoomPlayerId && NetworkClient.active)
            {
                var personal = global::SaveSystem.PersonalProfile;
                character = (BomberCharacter)personal.player1SelectedCharacter;
                skin = (BomberSkin)personal.player1SelectedSkin;
                return true;
            }
            var profile = manager.GetSelectionProfile(playerId);
            if (profile == null) return false;
            character = (BomberCharacter)profile.character;
            skin = (BomberSkin)profile.skin;
            return true;
        }

        public static void RememberSelectionPreference(int playerId, BomberCharacter character, BomberSkin skin)
        {
            if (!NetworkServer.active || singleton is not BombermanNetworkManager manager) return;
            if (playerId == LocalRoomPlayerId && NetworkClient.active)
                global::SaveSystem.RememberPersonalSelection(character, skin);
            var profile = manager.GetSelectionProfile(playerId);
            if (profile == null) return;
            profile.character = (int)character;
            profile.skin = (int)skin;
        }

        public static string[] RoomPlayerNames { get; private set; } = Array.Empty<string>();
        public static string RoomPlayerName(int id)
        {
            int index = Array.IndexOf(RoomPlayers, id);
            return index >= 0 && index < RoomPlayerNames.Length ? RoomPlayerNames[index] : "";
        }
        public static bool RoomCompleted { get; private set; }
        public static float CompletedRunTime { get; private set; }
        public static int RoomAdminPlayerId { get; private set; }
        public static bool DedicatedRoom { get; private set; }
        public bool IsDedicatedServer => dedicatedServer;
        bool dedicatedInputApplied;
        public static string MenuView { get; private set; } = "";
        public static string CharacterView { get; private set; } = "";
        public const string ConfigurationScene = "BattleModeMenu";
        readonly Dictionary<int, int> selectionHeld = new();
        readonly Dictionary<int, int> selectionPressed = new();
        readonly Dictionary<int, float> selectionLastReceived = new();
        readonly Dictionary<int, OnlineRoomPresentationCache> roomPresentationByConnection = new();
        float nextRoomBroadcast, nextCoopSessionBroadcast;
        float nextSelectionSend;
        int lastSelectionHeld;
        bool leavingRoom;
        float roomDeadline;
        bool roomStarted;
        float receivedTimeoutAt, receivedTimeoutSeconds;
        public static float RoomTimeoutSeconds => singleton is BombermanNetworkManager manager
            ? Mathf.Max(0, NetworkServer.active ? manager.roomDeadline - Time.unscaledTime :
                manager.receivedTimeoutSeconds - (Time.unscaledTime - manager.receivedTimeoutAt)) : 0;

        public static void RegisterRoomActivity()
        {
            if (NetworkServer.active && singleton is BombermanNetworkManager manager && (manager.roomStarted || manager.playerIdByConnection.Count > 0))
                manager.roomDeadline = Time.unscaledTime + 300f;
        }

        void TickRoomTimeout()
        {
            if (!NetworkServer.active || leavingRoom) return;
            if (NetworkClient.active && !dedicatedServer && PlayerInputManager.Instance != null)
                for (int i = 0; i < 11; i++)
                    if (PlayerInputManager.Instance.Get(1, (PlayerAction)i) || PlayerInputManager.Instance.GetDown(1, (PlayerAction)i))
                    { RegisterRoomActivity(); break; }
            if (Time.unscaledTime >= roomDeadline) CloseRoomForEveryone();
        }

        public static System.Collections.IEnumerator WaitForOnlineSceneReady()
        {
            if (!NetworkServer.active || !NetSync.IsOnline) yield break;
            while (NetworkServer.active)
            {
                bool ready = !NetworkServer.isLoadingScene;
                foreach (var peer in NetworkServer.connections.Values)
                    if (peer != null && peer.isAuthenticated && !peer.isReady && !(singleton is BombermanNetworkManager manager && manager.IsSpectatorConnection(peer))) ready = false;
                if (ready) yield break;
                yield return null;
            }
        }

        public static bool InConfiguration => NetSync.IsOnline && SceneManager.GetActiveScene().name == ConfigurationScene;
        public static bool IsConnectedSlot(int playerId) => Array.IndexOf(RoomPlayers, playerId) >= 0;
        public static bool IsRoomAdmin => LocalRoomPlayerId > 0 && LocalRoomPlayerId == RoomAdminPlayerId;
        public static bool CanConfigure => NetSync.IsOnline &&
            (IsRoomAdmin || (NetworkServer.active && singleton is BombermanNetworkManager manager && manager.IsDedicatedServer));

        void InitializeRoomServer()
        {
            InitializeChatServer();
            InitializeBattleStartServer();
            InitializeRevengeServer();
            roomPresentationByConnection.Clear();
            participantActivity.Clear();
            returningAfterDeparture = false;
            roomStarted = false;
            roomDeadline = Time.unscaledTime + 300f;
            if (GameSession.Instance == null) new GameObject("GameSession").AddComponent<GameSession>();
            NetworkServer.RegisterHandler<OnlineRoundPresentationFinishedMessage>((connection, message) =>
            {
                if (!IsSpectatorConnection(connection) && message.scene == SceneManager.GetActiveScene().name)
                    finishedRoundPeers.Add(connection.connectionId);
            });
            global::SaveSystem.BeginOnlineBattleSettings();
            var modes = new BattleModePlayerControlMode[GameSession.MaxPlayerId];
            Array.Fill(modes, BattleModePlayerControlMode.Off);
            global::SaveSystem.SetBattleModePlayerControlModes(modes);
            OwnerModeLocked = false;
            RoomMode = OnlineRoomRules.ReadMode(System.Environment.GetCommandLineArgs());
            roomPlayerLimit = ReadDedicatedNumber(System.Environment.GetCommandLineArgs(), "-room-max-players", OnlineRoomRules.Capacity(RoomMode), 2, OnlineRoomRules.Capacity(RoomMode));
            RoomCompleted = false; CompletedRunTime = 0;
            RoomAdminPlayerId = 0;
            DedicatedRoom = dedicatedServer;
            NetworkServer.RegisterHandler<OnlineLeaveRoomMessage>((connection, _) =>
            {
                if (connection.isAuthenticated && playerIdByConnection.ContainsKey(connection.connectionId))
                connection.Disconnect();
            });
            NetworkServer.RegisterHandler<OnlineLobbySlotRequest>(ChangeLobbySlot);
            NetworkServer.RegisterHandler<RogueChoice>(HandleRogueChoice);
            InitializeRogueSaveServer();
            NetworkServer.RegisterHandler<DebugItemRequest>(HandleDebugItems);
            NetworkServer.RegisterHandler<OnlineConfigureRoomMessage>((connection, message) =>
            {
                if (dedicatedServer && InLobbyScene() && playerIdByConnection.Count >= 2 && connection.isAuthenticated &&
                    playerIdByConnection.TryGetValue(connection.connectionId, out int id) && id == RoomAdminPlayerId)
                {
                    if (!global::SaveSystem.ApplyRoomProgress(message.ownerSave, false)) return;
                    // Unlocks restrict the local creation picker, never participants or a replacement admin.
                    OwnerModeLocked = false;
                    BossRushProgress.SetSelectedDifficulty((BossRushDifficulty)Mathf.Clamp(message.bossDifficulty, 0, 3));
                    ownerFlowConfigured = true;
                    ServerBeginConfiguration();
                }
            });
            NetworkServer.RegisterHandler<PersonalRosterChanged>((peer, update) =>
            {
                if (peer.authenticationData is OnlineVersionAuthenticator.ParticipantProfile profile)
                    (profile.unlocks, profile.rogueUnlocks) = (update.mask, update.rogue);
            });
            NetworkServer.RegisterHandler<OnlinePauseRequest>(ReceiveParticipantPauseRequest);
            NetworkServer.RegisterHandler<OnlineSelectionInputMessage>(ReceiveSelectionInput);
        }

        public static void ServerAwardParticipants(PersonalAchievementEvent result, int battleWinner = 0)
        {
            if (!NetworkServer.active || singleton is not BombermanNetworkManager manager) return;
            foreach (var entry in manager.playerIdByConnection)
            {
                int player = entry.Value;
                if (GameSession.Instance == null || !GameSession.Instance.IsPlayerActive(player)) continue;
                if (result.action == AchievementAction.BattleMatchWin)
                {
                    var rules = BattleModeRules.Instance;
                    bool teammate = rules != null && rules.UsesTeams && GameSession.IsValidPlayerId(battleWinner) &&
                        rules.GetTeamForPlayer(player) == rules.GetTeamForPlayer(battleWinner);
                    if (!IsWinningHuman(player, battleWinner, teammate, global::SaveSystem.GetBattleModePlayerControlMode(player))) continue;
                    if (player == RoomAdminPlayerId && global::SaveSystem.HasOnlineCoopSettings)
                        result.ApplyTo(global::SaveSystem.Data);
                }
                if (NetworkServer.connections.TryGetValue(entry.Key, out var peer) && peer.isAuthenticated)
                    peer.Send(result);
            }
        }

        public static bool IsWinningHuman(int player, int winner, bool winningTeammate, BattleModePlayerControlMode mode)
        {
            return GameSession.IsValidPlayerId(winner) && mode == BattleModePlayerControlMode.Man &&
                (player == winner || winningTeammate);
        }

        void InitializeRoomClient()
        {
            if (GameSession.Instance == null) new GameObject("GameSession").AddComponent<GameSession>();
            global::SaveSystem.BeginOnlineBattleSettings();
            global::SaveSystem.BeginOnlineCoopSettings();
            InitializeCoopSessionClient();
            InitializeRevengeClient();
            InitializeWorldBombClient();
            NetworkClient.RegisterHandler<NetworkItemMotion>(message =>
            {
                if (!NetworkServer.active && message.scene == SceneManager.GetActiveScene().name &&
                    NetworkClient.spawned.TryGetValue(message.netId, out var identity) && identity.TryGetComponent<ItemPickup>(out var item))
                    item.ReceiveNetworkItemMotion(message);
            });
            NetworkClient.RegisterHandler<OnlineRoomMessage>(ReceiveRoom);
            NetworkClient.RegisterHandler<OnlinePauseMessage>(ReceiveOnlinePause);
            NetworkClient.RegisterHandler<BattleSpectatorSnapshot>(ApplyBattleSpectatorSnapshot);
        }

        static void ReceiveRoom(OnlineRoomMessage message)
        {
            if (singleton is BombermanNetworkManager manager)
            {
                manager.receivedTimeoutSeconds = message.timeoutSeconds;
                manager.receivedTimeoutAt = Time.unscaledTime;
            }
            LocalRoomPlayerId = message.playerId;
            OnlineVersionAuthenticator.RequestSpectator = message.playerId == 0;
            bool presenceChanged = RoomPlayers.Length != (message.players?.Length ?? 0) ||
                RoomAdminPlayerId != message.adminPlayerId || RoomMode != message.mode;
            RoomPlayers = message.players ?? Array.Empty<int>();
            roomCharacterUnlocks = message.characterUnlocks ?? Array.Empty<ushort>();
            RoomSpectators = message.spectatorNames ?? Array.Empty<string>();
            RoomSpectatorLimit = message.spectatorLimit;
            RoomPlayerNames = message.names ?? Array.Empty<string>();
            RoomCompleted = message.completed; CompletedRunTime = message.completedTime;
            RoomMode = message.mode;
            roomPlayerLimit = message.maxPlayers;
            if (!string.IsNullOrEmpty(message.progress)) global::SaveSystem.ApplyRoomProgress(message.progress, message.playerId == message.adminPlayerId);
            if (!string.IsNullOrEmpty(message.progress) && RoomMode == OnlineRoomMode.BossRush)
                BossRushProgress.ApplyOnlineSelection((BossRushDifficulty)message.bossDifficulty, message.playerId == message.adminPlayerId);
            OwnerModeLocked = message.ownerModeLocked;
            if (message.flowView != null) FlowView = message.flowView;
            RoomAdminPlayerId = message.adminPlayerId;
            DedicatedRoom = message.dedicated;
            if (presenceChanged) DiscordRichPresenceController.RefreshOnlinePresence();
            if (message.menu != null) MenuView = message.menu;
            if (message.characters != null) CharacterView = message.characters;
            global::SaveSystem.ApplyOnlineBattleSettings(message.settings);
            if (GameSession.Instance != null)
            {
                var active = new List<int>(RoomPlayers);
                if (InConfiguration || SceneManager.GetActiveScene().name == NetworkLobby.SceneName)
                    GameSession.Instance.EndBattleMatch();
                if (RoomMode == OnlineRoomMode.BattleMode && !InConfiguration && SceneManager.GetActiveScene().name != NetworkLobby.SceneName)
                {
                    var modes = global::SaveSystem.GetBattleModePlayerControlModes();
                    for (int i = 0; i < modes.Length; i++)
                        if (modes[i] == BattleModePlayerControlMode.Com) active.Add(i + 1);
                }
                GameSession.Instance.SetActivePlayerIds(active);
            }
        }

        public static string SelectionInputContext(string scene) =>
            BomberSkinSelectMenu.Embedded != null ? scene + "/characters" : scene;

        public static void EndEmbeddedSelectionInput()
        {
            if (!NetworkServer.active || singleton is not BombermanNetworkManager manager) return;
            manager.selectionHeld.Clear();
            manager.selectionPressed.Clear();
            manager.selectionLastReceived.Clear();
            manager.ClearDedicatedAdminInput();
        }

        void ReceiveSelectionInput(NetworkConnectionToClient connection, OnlineSelectionInputMessage message)
        {
            if (message.scene != SelectionInputContext(SceneManager.GetActiveScene().name) ||
                !playerIdByConnection.TryGetValue(connection.connectionId, out int id))
                return;
            if ((message.held | message.pressed) != 0)
            {
                MarkParticipantActive(connection.connectionId);
                RegisterRoomActivity();
            }
            if (InLobbyScene()) return;
            if (IsCoopStage && EndingScreenController.Instance is { Running: true } ending)
            {
                if ((message.pressed & (1 << (int)PlayerAction.Start)) != 0 && IsConnectedSlot(id))
                    ending.RequestOnlineAdvance();
                return;
            }
            bool adminInput = dedicatedServer && id == RoomAdminPlayerId && !InLobbyScene();
            if (!adminInput)
            {
                if (!InCharacterConfiguration) return;
                var menu = FindAnyObjectByType<BattleModeMenu>(FindObjectsInactive.Include);
                if (InConfiguration && (menu == null || !menu.OnlineCharacterSelectionActive)) return;
                var characters = FindAnyObjectByType<BomberSkinSelectMenu>(FindObjectsInactive.Include);
                if (characters == null || characters.ActiveOnlineSelectionPlayerId != id) return;
            }
            if (InAnyMenu) nextRoomBroadcast = 0;
            const int valid = (1 << 11) - 1;
            selectionHeld[id] = message.held & valid;
            selectionPressed[id] = (selectionPressed.TryGetValue(id, out int previous) ? previous : 0) | (message.pressed & valid);
            selectionLastReceived[id] = Time.unscaledTime;
        }

        public static bool SelectionHeld(PlayerInputManager input, int id, PlayerAction action)
        {
            var manager = singleton as BombermanNetworkManager;
            if (!InCharacterConfiguration || manager == null || id == LocalRoomPlayerId)
                return input != null && input.Get(InCharacterConfiguration ? 1 : id, action);
            return manager.selectionLastReceived.TryGetValue(id, out float received) &&
                Time.unscaledTime - received < 1f && manager.selectionHeld.TryGetValue(id, out int mask) && (mask & (1 << (int)action)) != 0;
        }

        public static bool SelectionDown(PlayerInputManager input, int id, PlayerAction action)
        {
            var manager = singleton as BombermanNetworkManager;
            if (!InCharacterConfiguration || manager == null || id == LocalRoomPlayerId)
                return input != null && input.GetDown(InCharacterConfiguration ? 1 : id, action);
            if (!manager.selectionPressed.TryGetValue(id, out int mask)) return false;
            int bit = 1 << (int)action;
            manager.selectionPressed[id] = mask & ~bit;
            return (mask & bit) != 0;
        }

        public override void LateUpdate()
        {
            base.LateUpdate();
            TickCoopWorld();
            TickBombAnimations();
            TickRevengePresentation();
            PresentOnlineSprites();
            TickOnlinePauseBroadcast();
            if (NetworkServer.active && Time.unscaledTime >= nextRoomBroadcast)
            {
                nextRoomBroadcast = Time.unscaledTime + (InAnyMenu ? 1f / 60f : IsCoopRoom ? 0.5f : 0.1f);
                // Poll at presentation speed; unchanged payloads are omitted per peer.
                BroadcastRoom();
            }
        }

        public override void Update()
        {
            base.Update();
            if (!leavingRoom && !NetworkServer.active && OnlineVersionAuthenticator.RequestSpectator &&
                NetworkClient.isConnected && NetworkClient.connection.isAuthenticated && !InLobbyScene() &&
                PlayerInputManager.Instance != null && PlayerInputManager.Instance.GetLocalInputDown(PlayerAction.Start))
            {
                LeaveRoomToBrowser();
                return;
            }
            TickBattleStart();
            TickRevengeUpdate();
            TickDedicatedProcess();
            TickRoomTimeout();
#if UNITY_EDITOR || DEBUG
            TickLocalLoadTest();
#endif
            TickDedicatedAdminInput();
            if (NetworkServer.active && RoomMode == OnlineRoomMode.BossRush && Time.unscaledTime >= nextCoopSessionBroadcast)
            {
                nextCoopSessionBroadcast = Time.unscaledTime + 0.1f;
                BroadcastCoopSession();
            }
            if (DedicatedRoom && InLobbyScene() && !NetworkServer.active && NetworkClient.isConnected &&
                LocalRoomPlayerId > 0 && Time.unscaledTime >= nextLobbyActivity && PlayerInputManager.Instance != null)
            {
                int actions = 0;
                for (int i = 0; i < 11; i++)
                    if (PlayerInputManager.Instance.Get(1, (PlayerAction)i) || PlayerInputManager.Instance.GetDown(1, (PlayerAction)i))
                        actions |= 1 << i;
                if (actions != 0)
                {
                    NetworkClient.Send(new OnlineSelectionInputMessage { held = actions, scene = NetworkLobby.SceneName });
                    nextLobbyActivity = Time.unscaledTime + 2f;
                }
            }
            bool credits = IsCoopStage && EndingScreenController.Instance is { Running: true };
            if ((credits || InCharacterConfiguration || (DedicatedRoom && IsRoomAdmin && !InLobbyScene())) &&
                !NetworkServer.active && NetworkClient.isConnected && NetworkClient.connection.isAuthenticated)
            {
                var input = PlayerInputManager.Instance;
                int held = 0, pressed = 0;
                for (int i = 0; i < 11; i++)
                {
                    if (input != null && input.Get(1, (PlayerAction)i)) held |= 1 << i;
                    if (input != null && input.GetDown(1, (PlayerAction)i)) pressed |= 1 << i;
                }
#if ENABLE_INPUT_SYSTEM
                if (!OnlineChatOverlay.BlocksLocalInput && DedicatedRoom && IsRoomAdmin && !InConfiguration &&
                    UnityEngine.InputSystem.Keyboard.current != null &&
                    UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
                    pressed |= 1 << (int)PlayerAction.Start;
#endif
                if (RogueHud.Reading) held = pressed = 0; // This screen reads the collection, and the pause behind it stays as it is.
                if (credits)
                {
                    held = 0;
                    pressed = input != null && input.GetLocalInputDown(PlayerAction.Start) ? 1 << (int)PlayerAction.Start : 0;
                }
                if (pressed != 0 || held != lastSelectionHeld || Time.unscaledTime >= nextSelectionSend)
                {
                    nextSelectionSend = Time.unscaledTime + 1f / 60f;
                    lastSelectionHeld = held;
                    NetworkClient.Send(new OnlineSelectionInputMessage
                        { held = held, pressed = pressed, scene = SelectionInputContext(SceneManager.GetActiveScene().name) });
                }
            }
        }

        public static int FindAvailableRoomSlot(ICollection<int> occupied, int capacity = GameSession.MaxPlayerId)
        {
            for (int id = GameSession.MinPlayerId; id <= Mathf.Clamp(capacity, GameSession.MinPlayerId, GameSession.MaxPlayerId); id++)
                if (!occupied.Contains(id)) return id;
            return 0;
        }

        public static int FindRoomAdmin(ICollection<int> occupied, int current = 0)
        {
            if (current > 0) return occupied.Contains(current) ? current : 0;
            int selected = 0;
            foreach (int id in occupied)
                if (id >= GameSession.MinPlayerId && id <= GameSession.MaxPlayerId &&
                    (selected == 0 || id < selected)) selected = id;
            return selected;
        }

        void ClearDedicatedAdminInput()
        {
            if (dedicatedInputApplied) PlayerInputManager.Instance?.ClearSyntheticPlayer(1);
            dedicatedInputApplied = false;
        }

        void TickDedicatedAdminInput()
        {
            if (!dedicatedServer || !NetworkServer.active) return;
            var menu = InConfiguration ? FindAnyObjectByType<BattleModeMenu>(FindObjectsInactive.Include) : null;
            bool configuring = (menu != null && !menu.OnlineCharacterSelectionActive) || (InOwnerMenu && BomberSkinSelectMenu.Embedded == null);
            bool playing = IsCoopStage || SceneManager.GetActiveScene().name.StartsWith("BattleMode_", StringComparison.Ordinal);
            if ((!configuring && !playing) || !selectionLastReceived.TryGetValue(RoomAdminPlayerId, out float received) ||
                Time.unscaledTime - received > 0.5f)
            { ClearDedicatedAdminInput(); return; }
            var input = PlayerInputManager.Instance;
            if (input == null) return;
            int held = selectionHeld.TryGetValue(RoomAdminPlayerId, out int heldMask) ? heldMask : 0;
            int pressed = selectionPressed.TryGetValue(RoomAdminPlayerId, out int pressedMask) ? pressedMask : 0;
            selectionPressed[RoomAdminPlayerId] = 0;
            for (int i = 0; i < 11; i++)
            {
                var action = (PlayerAction)i;
                // During gameplay only Start can open pause; gameplay input keeps its owner path.
                bool allowed = configuring || (IsCoopStage && NormalGameOverOverlay.IsTransitionActive) || GamePauseController.IsPaused || action == PlayerAction.Start ||
                    (IsCoopStage && SceneManager.GetActiveScene().name == global::StageAssets.World3HallPortalSelectionController.SceneName);
                if (allowed) input.SetSyntheticHeld(1, action, (held & (1 << i)) != 0);
                if (allowed && (pressed & (1 << i)) != 0) input.TapSynthetic(1, action);
            }
            dedicatedInputApplied = true;
        }

        public static void ServerDisconnectRoomAdmin()
        {
            if (singleton is not BombermanNetworkManager manager || !manager.dedicatedServer || !NetworkServer.active) return;
            foreach (var peer in NetworkServer.connections.Values)
                if (peer != null && manager.playerIdByConnection.TryGetValue(peer.connectionId, out int id) && id == RoomAdminPlayerId)
                { peer.Disconnect(); return; }
        }

        void BroadcastRoom()
        {
            RoomAdminPlayerId = FindRoomAdmin(playerIdByConnection.Values, RoomAdminPlayerId);
            RoomSpectators = authenticator is OnlineVersionAuthenticator auth ? auth.SpectatorNames() : Array.Empty<string>();
            RoomSpectatorLimit = OnlineVersionAuthenticator.SpectatorLimit;
            RoomPlayers = new List<int>(playerIdByConnection.Values).ToArray();
            Array.Sort(RoomPlayers);
            RoomPlayerNames = new string[RoomPlayers.Length];
            roomCharacterUnlocks = new ushort[RoomPlayers.Length];
            if (authenticator is OnlineVersionAuthenticator names)
                foreach (var connection in playerIdByConnection)
                {
                    int index = Array.IndexOf(RoomPlayers, connection.Value);
                    if (index < 0) continue;
                    RoomPlayerNames[index] = names.NameForConnection(connection.Key);
                    if (NetworkServer.connections.TryGetValue(connection.Key, out var peer) &&
                        peer.authenticationData is OnlineVersionAuthenticator.ParticipantProfile profile)
                        roomCharacterUnlocks[index] = RoomMode == OnlineRoomMode.Roguelike ? profile.rogueUnlocks : profile.unlocks;
                }
            var menu = InConfiguration ? FindAnyObjectByType<BattleModeMenu>(FindObjectsInactive.Include) : null;
            MenuView = menu != null ? menu.CaptureOnlineView() : "";
            var characters = InCharacterConfiguration ? FindAnyObjectByType<BomberSkinSelectMenu>(FindObjectsInactive.Include) : null;
            CharacterView = characters != null ? characters.CaptureOnlineView() : "";
            CaptureChangedRoomProgress();
            string progress = ownerFlowConfigured ? lastRoomProgress ?? "" : "";
            string flow = CaptureOwnerMenuView();
            string settings = global::SaveSystem.CaptureOnlineBattleSettings();
            foreach (var connection in NetworkServer.connections.Values)
            {
                if (connection == null || !connection.isAuthenticated || !connection.isReady ||
                    !playerIdByConnection.TryGetValue(connection.connectionId, out int id) && !IsSpectatorConnection(connection)) continue;
                if (connection == NetworkServer.localConnection)
                {
                    LocalRoomPlayerId = id;
                    OnlineVersionAuthenticator.RequestSpectator = IsSpectatorConnection(connection);
                    continue;
                }
                if (!roomPresentationByConnection.TryGetValue(connection.connectionId, out var cache))
                    roomPresentationByConnection[connection.connectionId] = cache = new OnlineRoomPresentationCache();
                var message = new OnlineRoomMessage { playerId = id, adminPlayerId = RoomAdminPlayerId,
                    dedicated = dedicatedServer, completed = RoomCompleted, completedTime = CompletedRunTime,
                    spectatorNames = RoomSpectators, spectatorLimit = RoomSpectatorLimit, players = RoomPlayers, names = RoomPlayerNames, characterUnlocks = roomCharacterUnlocks, mode = RoomMode, maxPlayers = RoomCapacity, timeoutSeconds = RoomTimeoutSeconds,
                    settings = settings, menu = MenuView, characters = CharacterView, progress = progress, flowView = flow, bossDifficulty = (int)BossRushProgress.GetSelectedDifficulty(), ownerModeLocked = OwnerModeLocked };
                if (cache.Prepare(ref message, Time.unscaledTime)) connection.Send(message);
            }
        }

        public static void SelectLobbySlot(int slot)
        {
            if (NetworkClient.isConnected && InLobbyScene())
                NetworkClient.Send(new OnlineLobbySlotRequest { slot = slot });
        }

        void ChangeLobbySlot(NetworkConnectionToClient peer, OnlineLobbySlotRequest request)
        {
            if (peer.isAuthenticated) MarkParticipantActive(peer.connectionId);
            if (leavingRoom || ownerFlowConfigured || NetworkServer.isLoadingScene || !InLobbyScene() ||
                !peer.isReady || authenticator is not OnlineVersionAuthenticator auth) return;
            int connection = peer.connectionId;
            playerIdByConnection.TryGetValue(connection, out int previous);
            if (previous == 0 && !auth.IsSpectator(connection)) return;
            int slot = request.slot;
            if (slot < 0)
            {
                if (!auth.TakeSpectatorSlot(connection, -slot)) return;
                playerIdByConnection.Remove(connection);
            }
            else
            {
                if (slot == 0 || slot > RoomCapacity || playerIdByConnection.ContainsValue(slot) ||
                    (previous == 0 && auth.ParticipantCount >= RoomCapacity)) return;
                auth.LeaveSpectatorSlot(connection);
                playerIdByConnection[connection] = slot;
                global::SaveSystem.SetBattleModePlayerControlMode(slot, BattleModePlayerControlMode.Man);
                if (previous > 0 && previous == RoomAdminPlayerId) RoomAdminPlayerId = slot;
            }
            if (previous > 0) global::SaveSystem.SetBattleModePlayerControlMode(previous, BattleModePlayerControlMode.Off);
            SyncActivePlayersToSession();
            BroadcastRoom();
        }

        public static void ServerBeginConfiguration()
        {
            if (RoomPlayers.Length < 2) return;
            if (!NetworkServer.active)
            {
                if (DedicatedRoom && IsRoomAdmin && NetworkClient.isConnected && InLobbyScene())
                    NetworkClient.Send(new OnlineConfigureRoomMessage { ownerSave = global::SaveSystem.CaptureRoomOwnerSave(RoomMode == OnlineRoomMode.BattleMode), bossDifficulty = (int)BossRushProgress.GetSelectedDifficulty() });
                return;
            }
            if (RoomMode != OnlineRoomMode.BattleMode)
            {
                if (singleton is BombermanNetworkManager coop && CanConfigure) coop.ServerBeginOwnerCoopFlow();
                return;
            }
            if (!CanConfigure || singleton is not BombermanNetworkManager manager) return;
            var modes = global::SaveSystem.GetBattleModePlayerControlModes();
            for (int i = 0; i < modes.Length; i++)
                modes[i] = IsConnectedSlot(i + 1) ? BattleModePlayerControlMode.Man :
                    modes[i] == BattleModePlayerControlMode.Com ? BattleModePlayerControlMode.Com : BattleModePlayerControlMode.Off;
            global::SaveSystem.SetBattleModePlayerControlModes(modes);
            manager.BroadcastRoom();
            singleton.ServerChangeScene(ConfigurationScene);
        }

        public static void ServerLaunchConfiguredBattle(string scene)
        {
            if (!CanConfigure || singleton is not BombermanNetworkManager manager || RoomPlayers.Length < 2) return;
            PlayerPersistentStats.ApplyOnlineSelections(global::SaveSystem.BattleConfigurationData);
            manager.BroadcastRoom();
            singleton.ServerChangeScene(scene);
        }

        readonly HashSet<int> finishedRoundPeers = new();
        readonly HashSet<int> roundSpawnedPlayerIds = new();
        bool roundPlayersReady;
        public static bool OnlineRoundPlayersReady => !NetSync.IsOnline ||
            (singleton is BombermanNetworkManager manager && manager.roundPlayersReady);

        void RegisterRoundPlayerSpawn(int id)
        {
            roundSpawnedPlayerIds.Add(id);
            var modes = global::SaveSystem.GetBattleModePlayerControlModes();
            int count = 0;
            for (int i = 0; i < modes.Length; i++)
            {
                if (modes[i] == BattleModePlayerControlMode.Off) continue;
                count++;
                if (!roundSpawnedPlayerIds.Contains(i + 1)) return;
            }
            roundPlayersReady = count >= 2;
        }

        public static void BeginOnlineRoundPresentation()
        {
            if (singleton is BombermanNetworkManager manager && NetSync.IsServer)
                manager.finishedRoundPeers.Clear();
        }

        public static System.Collections.IEnumerator CompleteOnlineRoundPresentation(bool matchComplete)
        {
            if (!NetSync.IsServer)
            {
                if (NetworkClient.isConnected)
                    NetworkClient.Send(new OnlineRoundPresentationFinishedMessage { scene = SceneManager.GetActiveScene().name });
                yield break;
            }
            if (singleton is not BombermanNetworkManager manager) yield break;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = true;
                foreach (var peer in NetworkServer.connections.Values)
                    if (peer != null && peer != NetworkServer.localConnection && !manager.IsSpectatorConnection(peer) && !manager.finishedRoundPeers.Contains(peer.connectionId))
                        ready = false;
                if (ready) break;
                yield return null;
            }
            if (matchComplete)
            {
                GameSession.Instance?.EndBattleMatch();
                BattleModeMenu.OpenDirectlyAtStageSelect = true;
                manager.BroadcastRoom();
                manager.ServerChangeScene(ConfigurationScene);
            }
            else ServerStartNextRound();
        }

        public static void LeaveRoom() => LeaveRoomToScene("TitleScreen");
        public static void LeaveRoomToBrowser() => LeaveRoomToScene(NetworkLobby.SceneName);

        static void LeaveRoomToScene(string destination)
        {
            if (singleton is not BombermanNetworkManager manager || manager.leavingRoom) return;
            manager.GetComponent<OnlineChatOverlay>()?.PrepareLocalDeparture();
            if (!OnlineVersionAuthenticator.RequestSpectator && NetworkClient.isConnected && NetworkClient.connection.isAuthenticated)
                NetworkClient.Send(new OnlineLeaveRoomMessage());
            manager.leavingRoom = true;
            if (NetworkServer.active && NetworkClient.active) manager.StopHost();
            else if (NetworkServer.active) manager.StopServer();
            else manager.StopClient();
            ClearRoom();
            if (destination != NetworkLobby.SceneName || SceneManager.GetActiveScene().name != NetworkLobby.SceneName)
                GameMusicController.Instance?.StopMusic();
            Destroy(manager.gameObject);
            OnlineVersionAuthenticator.RoomPassword = "";
            // Let the old singleton finish destruction before the lobby creates its replacement.
            SceneManager.LoadSceneAsync(destination);
        }

        static void ClearRoom()
        {
            OnlineRoomBrowser.ClearJoinedRoom();
            LocalRoomPlayerId = 0;
            OwnerModeLocked = false;
            BossRushProgress.ClearOnlineSelection();
            RoomCompleted = false; CompletedRunTime = 0;
            RoomAdminPlayerId = 0;
            DedicatedRoom = false;
            roomCharacterUnlocks = Array.Empty<ushort>();
            RoomPlayers = Array.Empty<int>(); RoomPlayerNames = Array.Empty<string>();
            roomPlayerLimit = 0;
            RoomSpectators = Array.Empty<string>(); RoomSpectatorLimit = 0;
            MenuView = CharacterView = FlowView = "";
            BossRushSession.CancelRun();
            RogueRun.End();
            EndlessRun.End();
            AdventureSession.End();
            global::SaveSystem.EndOnlineBattleSettings();
            global::SaveSystem.EndOnlineCoopSettings();
            PlayerPersistentStats.ResetSessionForReturnToTitle();
            for (int id = 1; id <= GameSession.MaxPlayerId; id++) PlayerInputManager.Instance?.ClearSyntheticPlayer(id);
            GameSession.Instance?.EndBattleMatch();
            GamePauseController.ClearPauseFlag();
            Time.timeScale = 1f;
            NetSync.IsNetworkedScene = false;
        }

        public override void OnServerReady(NetworkConnectionToClient connection)
        {
            bool newlyReady = !connection.isReady;
            base.OnServerReady(connection);
            if (!newlyReady || !IsSpectatorConnection(connection)) return;
            NetworkServer.SpawnObserversForConnection(connection);
            if (IsCoopRoom) connection.Send(CaptureCoopSession());
            BroadcastRoom();
            if (GamePauseController.Instance != null)
                connection.Send(new OnlinePauseMessage { state = GamePauseController.Instance.CaptureOnlinePause() });
            if (IsBattleArena) SendBattleSpectatorSnapshot(connection);
        }

        public override void OnServerConnect(NetworkConnectionToClient connection)
        {
            if (leavingRoom || (!IsSpectatorConnection(connection) && (!InLobbyScene() || playerIdByConnection.Count >= RoomCapacity)))
            {
                Debug.Log($"[Room] rejected connection={connection.connectionId} lobby={InLobbyScene()} players={playerIdByConnection.Count}");
                connection.Disconnect(); return;
            }
            base.OnServerConnect(connection);
            if (IsSpectatorConnection(connection)) BroadcastChatPresence(connection, true);
        }

        public override void OnClientDisconnect()
        {
            GetComponent<OnlineChatOverlay>()?.PrepareLocalDeparture();
            base.OnClientDisconnect();
            if (!leavingRoom && !NetworkServer.active) LeaveRoomToBrowser();
        }

        public override void OnServerSceneChanged(string sceneName)
        {
            base.OnServerSceneChanged(sceneName);
            if (sceneName == AdventureSession.SceneName)
            {
                if (AdventureSession.HasBomberBoss) SpawnComputer(StageBoss.PlayerId);
                return;
            }
            if (!sceneName.StartsWith("BattleMode_", StringComparison.Ordinal)) return;
            var modes = global::SaveSystem.GetBattleModePlayerControlModes();
            for (int i = 0; i < modes.Length; i++)
            {
                if (modes[i] != BattleModePlayerControlMode.Com) continue;
                SpawnComputer(i + 1);
            }
            SyncActivePlayersToSession();
        }

        void SpawnComputer(int id)
        {
            var player = Instantiate(playerPrefab, ResolveSpawnPosition(id), Quaternion.identity);
            if (player.TryGetComponent<NetworkPlayerSetup>(out var setup)) setup.ServerAssignPlayerId(id);
            PrepareOnlinePlayer(player, id, true);
            NetworkServer.Spawn(player);
            RegisterRoundPlayerSpawn(id);
        }

        public override void ServerChangeScene(string newSceneName)
        {
            // Mirror marks peers not ready before OnServerChangeScene. Deliver
            // the round seed first so clients have it when GameManager awakes.
            if (NetworkServer.active && BattleArenaLayout.Stage(newSceneName) != BattleArenaLayout.None)
            {
                global::SaveSystem.BeginOnlineArenaRound();
                BroadcastRoom();
            }
            base.ServerChangeScene(newSceneName);
        }

        public override void OnServerChangeScene(string newSceneName)
        {
            if (newSceneName == NetworkLobby.SceneName)
            {
                ownerFlowConfigured = false;
                lastRoomProgress = "";
                global::SaveSystem.EndOnlineCoopSettings();
                BossRushProgress.ClearOnlineSelection();
                RoomCompleted = false;
                CompletedRunTime = 0;
                BomberSkinSelectMenu.PendingModeScene = null;
                GamePauseController.ForceUnpause();
            }
            ResetBattleStart(newSceneName);
            RogueAsked = default;
            rogueLobby = newSceneName is RogueRun.HubScene or EndlessRun.HubScene;
            roomPresentationByConnection.Clear();
            Debug.Log($"[Room] scene={newSceneName} players={playerIdByConnection.Count} admin={RoomAdminPlayerId}");
            if (!roomStarted || newSceneName == NetworkLobby.SceneName)
                roomDeadline = Time.unscaledTime + 300f;
            roomStarted = newSceneName != NetworkLobby.SceneName;
            ClearDedicatedAdminInput();
            selectionHeld.Clear();
            selectionPressed.Clear();
            selectionLastReceived.Clear();
            roundPlayersReady = false;
            roundSpawnedPlayerIds.Clear();
            GetComponent<OnlineLobbyMenu>()?.ReleaseRoomEventSystem();
            if (newSceneName.StartsWith("Stage_", StringComparison.Ordinal))
                PlayerPersistentStats.ApplyOnlineSelections(global::SaveSystem.BattleConfigurationData);
            base.OnServerChangeScene(newSceneName);
        }

        public override void OnClientChangeScene(string newSceneName, SceneOperation operation, bool customHandling)
        {
            ResetBattleStart(newSceneName);
            if (newSceneName == NetworkLobby.SceneName)
            {
                global::SaveSystem.EndOnlineCoopSettings();
                BossRushProgress.ClearOnlineSelection();
                GamePauseController.ForceUnpause();
                BomberSkinSelectMenu.PendingModeScene = null;
            }
            MenuView = CharacterView = FlowView = "";
            GetComponent<OnlineLobbyMenu>()?.ReleaseRoomEventSystem();
            base.OnClientChangeScene(newSceneName, operation, customHandling);
        }

        void PrepareOnlinePlayer(GameObject player, int id, bool computer)
        {
            var spawner = FindAnyObjectByType<PlayersSpawner>();
            if (spawner != null) spawner.ConfigureBattleModeComController(player, id);
            PlayerPersistentStats.LoadInto(id, player.GetComponent<MovementController>(), player.GetComponent<BombController>());
            foreach (var skin in player.GetComponentsInChildren<PlayerBomberSkinController>(true)) skin.ApplyFromIdentity();
            if (player.TryGetComponent<PlayerMountCompanion>(out var companion)) companion.RestoreMountedFromPersistent();
            if (player.TryGetComponent<MovementController>(out var movement)) movement.SetPredictLocally(false);
            if (player.TryGetComponent<NetworkPlayerAnimation>(out var animation)) animation.syncDirection = SyncDirection.ServerToClient;
            if (player.TryGetComponent<NetworkTransformReliable>(out var transformSync)) transformSync.syncDirection = SyncDirection.ServerToClient;
        }
    }
}

namespace Assets.Scripts.Netcode
{
    public partial class BombermanNetworkManager
    {
        public static string FlowView { get; private set; } = "";
        bool ownerFlowConfigured;
        string lastRoomProgress;
        int lastRoomDifficulty = -1;
        public static bool OwnerModeLocked { get; private set; }
        public static bool InOwnerMenu => NetSync.IsOnline && IsOwnerMenuScene(SceneManager.GetActiveScene().name);
        public static bool InAnyMenu => InConfiguration || InOwnerMenu || (NetSync.IsOnline && SceneManager.GetActiveScene().name == "SkinSelect");
        public static bool InCharacterConfiguration => InConfiguration || (NetSync.IsOnline && BomberSkinSelectMenu.Embedded != null) || (NetSync.IsOnline && SceneManager.GetActiveScene().name == "SkinSelect");
        public static bool IsMenuObserver => NetSync.IsOnline && !NetworkServer.active;
        public static bool IsOwnerMenuScene(string scene) => scene is "SaveFileMenu" or "WorldMap" or "BossRush" or "END_SCREEN" or RogueRun.HubScene or EndlessRun.HubScene;

        void ServerBeginOwnerCoopFlow()
        {
            if (!NetworkServer.active || !InLobbyScene() || RoomPlayers.Length < 2 || !ownerFlowConfigured) return;
            visitedCoopStages.Clear();
            RoomCompleted = false; CompletedRunTime = 0;
            PlayerPersistentStats.EnsureSessionBooted();
            PlayerPersistentStats.ApplyOnlineSelections(global::SaveSystem.BattleConfigurationData);
            PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
            GameSession.Instance?.EndBattleMatch();
            GameSession.Instance?.SetActivePlayerIds(RoomPlayers);
            BossRushSession.CancelRun();
            BomberSkinSelectMenu.PendingModeScene = RoomMode switch
                { OnlineRoomMode.BossRush => "BossRush", OnlineRoomMode.Roguelike => RogueRun.HubScene, OnlineRoomMode.Endless => EndlessRun.HubScene, _ => "SaveFileMenu" };
            BroadcastRoom();
            ServerChangeScene(BomberSkinSelectMenu.PendingModeScene);
        }

        string CaptureChangedRoomProgress()
        {
            if (!ownerFlowConfigured) return "";
            string snapshot = global::SaveSystem.CaptureRoomProgress();
            int difficulty = (int)BossRushProgress.GetSelectedDifficulty();
            if (snapshot == lastRoomProgress && difficulty == lastRoomDifficulty) return "";
            lastRoomProgress = snapshot;
            lastRoomDifficulty = difficulty;
            return snapshot;
        }

        string CaptureOwnerMenuView()
        {
            if (!InOwnerMenu || rogueLobby) return "";
            string scene = SceneManager.GetActiveScene().name;
            if (BomberSkinSelectMenu.Embedded != null || BomberSkinSelectMenu.PendingModeScene == scene)
                return BomberSkinSelectMenu.SelectionView(scene);
            if (FindAnyObjectByType<SaveFileMenu>() is { } saves) return saves.CaptureOnlineView();
            if (FindAnyObjectByType<BossRushMenu>() is { } boss) return boss.CaptureOnlineView();
            if (FindAnyObjectByType<WorldMapController>() is { } map) return map.CaptureOnlineView();
            return "";
        }

        public static bool RouteOnlineMenuScene(string target)
        {
            if (!NetSync.IsOnline) return false;
            if (!NetworkServer.active) return true;
            if (target == "TitleScreen") { CloseRoomForEveryone(); return true; }
            if (singleton is BombermanNetworkManager manager)
            {
                if (target == "SkinSelect")
                {
                    if (RoomMode == OnlineRoomMode.BossRush) SkinSelectFlowRouter.SetReturnToBossRush("BossRush");
                    else SkinSelectFlowRouter.SetReturnToSaveFileMenu();
                }
                manager.BroadcastRoom();
                manager.BroadcastCoopSession();
                manager.ServerChangeScene(target);
            }
            return true;
        }

        public static void CloseRoomForEveryone()
        {
            if (!NetworkServer.active || singleton is not BombermanNetworkManager manager || manager.leavingRoom) return;
            if (!manager.dedicatedServer) { LeaveRoom(); return; }
            manager.BroadcastRoom();
            foreach (var peer in NetworkServer.connections.Values)
                if (peer != null && peer.isAuthenticated) manager.BroadcastChatPresence(peer, false);
            manager.leavingRoom = true;
            manager.StartCoroutine(manager.StopDedicatedRoomAfterDisconnect());
        }
    }
}
