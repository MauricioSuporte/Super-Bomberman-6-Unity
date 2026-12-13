using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Mirror;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.Netcode
{
    [Serializable] public sealed class OnlineDirectorySettings { public string directoryUrl = ""; }
    [Serializable] public sealed class OnlineListedRoom
    {
        public string id, name, creator, uri, mode;
        public string[] playerNames;
        public bool[] activePlayers;
        public int maxPlayers;
        public int players, spectators, spectatorLimit;
        public bool Enterable => Joinable || Watchable;
        public bool Watchable => (players > 0 || spectators > 0) && spectators < spectatorLimit;
        public bool available, requiresPassword, inMatch;
        public bool Joinable => available && !inMatch && players < maxPlayers;
        public OnlineRoomMode Mode => Enum.TryParse(mode, out OnlineRoomMode parsed) && OnlineRoomRules.IsValid(parsed)
            ? parsed : OnlineRoomMode.BattleMode;
    }
    [Serializable] public sealed class OnlineDirectoryHealth { public bool ok; public int protocol; public string buildIdentity; public int capacity = 3; }
    [Serializable] public sealed class OnlineRoomListing { public OnlineListedRoom[] rooms; }

    [Serializable] public sealed class OnlineRoomAllocation
    {
        public int protocol;
        public string mode, buildIdentity, password, name, creator;
        public int maxPlayers;
        public bool isPrivate, allowSpectators;
    }

    // Clients discover and allocate rooms here; gameplay lives in dedicated processes.
    public sealed class OnlineRoomBrowser : MonoBehaviour
    {
        public readonly List<OnlineListedRoom> Rooms = new();
        public string DirectoryUrl => directoryUrl;
        string directoryUrl;
        public bool DirectoryConfigured => !string.IsNullOrEmpty(directoryUrl);
        public bool ListingLoaded { get; private set; }
        public bool DirectoryFailed { get; private set; }
        public bool BuildRejected { get; private set; }
        public bool VersionBlocked => BuildRejected || OnlineVersionAuthenticator.VersionRejected;
        public bool CompatibilityChecked { get; private set; }
        public bool CanUseOnline => CompatibilityChecked && !VersionBlocked;
        public bool RefreshRequested { get; set; }
        public bool Creating { get; private set; }
        public int RoomCapacity { get; private set; } = 3;
        public bool AtCapacity => Rooms.Count >= RoomCapacity;

        public static string CurrentRoomId { get; private set; }
        public string InviteLink => DirectoryConfigured && !string.IsNullOrEmpty(CurrentRoomId) ? directoryUrl + "/invite/" + CurrentRoomId : "";
        public static string PendingInvite;
        public static bool ValidInvite(string value) => value != null && System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[0-9a-f]{32}\z");
        static int inviteDirectoryPort;
        public static string CurrentJoinSecret { get; private set; }
        public static bool QueueInvite(string secret)
        {
            if (string.IsNullOrEmpty(secret) || secret.Length > 38) return false;
            var parts = secret.Split(':');
            if (!ValidInvite(parts[0]) || parts.Length > 2) return false;
            ushort port = 0;
            if (parts.Length == 2 && (!ushort.TryParse(parts[1], out port) || port == 0)) return false;
            PendingInvite = parts[0];
            inviteDirectoryPort = port;
            return true;
        }
        internal static void ClearJoinedRoom()
        {
            CurrentRoomId = CurrentJoinSecret = null;
            OnlineVersionAuthenticator.RequestSpectator = false;
        }
        static bool initialJoinUsed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetJoin() { initialJoinUsed = false; PendingInvite = null; inviteDirectoryPort = 0; ClearJoinedRoom(); }

        void Start()
        {
            if (NetworkManager.singleton is BombermanNetworkManager manager && manager.IsDedicatedServer)
            { enabled = false; return; }
#if UNITY_EDITOR || DEBUG
            // Offline UI/local host fixture: no directory requests or room allocation. The
            // production mismatch gate below remains unchanged.
            if (Debug.isDebugBuild && (LocalPredictionSmoke.UiPreview || LocalPredictionSmoke.LocalHostPlaytest))
            {
                directoryUrl = ""; CompatibilityChecked = true;
                return;
            }
#endif
            var config = Resources.Load<TextAsset>("OnlineRoomDirectory");
            var settings = config != null ? JsonUtility.FromJson<OnlineDirectorySettings>(config.text) : new();
            directoryUrl = OnlineRoomRules.DirectoryUrl(settings.directoryUrl);
            if (!Uri.TryCreate(directoryUrl, UriKind.Absolute, out var endpoint) ||
                (endpoint.Scheme != "https" && !(endpoint.Scheme == "http" &&
                    (endpoint.IsLoopback || endpoint.Host == "100.64.0.46" || endpoint.Host == "192.48.205.46")))) directoryUrl = "";
            var args = Environment.GetCommandLineArgs();
            int join = Array.IndexOf(args, "-online-join");
            string target = join >= 0 && join + 1 < args.Length ? args[join + 1] : null;
            // Development reconnect smoke only: after the first room ends, the browser joins the next room through
            // the same supported StartClient path. Without the flag every visit keeps the original behaviour.
            int rejoin = Array.IndexOf(args, "-load-test-rejoin");
            if (target != null && initialJoinUsed && Debug.isDebugBuild && rejoin >= 0 && rejoin + 1 < args.Length) target = args[rejoin + 1];
            if (!VersionBlocked && target != null && Uri.TryCreate(target, UriKind.Absolute, out var server) && server.Scheme == "kcp")
            {
                initialJoinUsed = true;
                NetworkManager.singleton.StartClient(server);
                return;
            }
            if (Application.isEditor || !VersionBlocked) StartCoroutine(RefreshLoop());
        }

        bool Browsing => SceneManager.GetActiveScene().name == NetworkLobby.SceneName &&
            !NetworkClient.active && !NetworkServer.active;

        IEnumerator RefreshLoop()
        {
            float next = 0;
            while (Application.isEditor || !VersionBlocked)
            {
                if (PendingInvite != null && inviteDirectoryPort > 0 && Browsing)
                {
                    directoryUrl = "http://127.0.0.1:" + inviteDirectoryPort;
                    inviteDirectoryPort = 0;
                    RefreshRequested = true;
                    Rooms.Clear();
                    CompatibilityChecked = false;
                    ListingLoaded = false;
                }
                if (DirectoryConfigured && Browsing && !Creating && (RefreshRequested || Time.unscaledTime >= next))
                {
                    RefreshRequested = false;
                    next = Time.unscaledTime + 5;
                    using var health = UnityWebRequest.Get(directoryUrl + "/health");
                    health.timeout = 5;
                    yield return health.SendWebRequest();
                    if (VersionBlocked && !Application.isEditor) break;
                    OnlineDirectoryHealth version = null;
                    if (health.result == UnityWebRequest.Result.Success)
                    {
                        try { version = JsonUtility.FromJson<OnlineDirectoryHealth>(health.downloadHandler.text); }
                        catch (ArgumentException) { }
                    }
                    ApplyDirectoryHealth(version);
                    if (VersionBlocked)
                    {
                        Rooms.Clear();
                        if (!Application.isEditor) break;
                        yield return new WaitForSecondsRealtime(0.5f);
                        continue;
                    }
                    if (!CompatibilityChecked)
                    {
                        DirectoryFailed = true;
                        Rooms.Clear();
                        yield return new WaitForSecondsRealtime(0.5f);
                        continue;
                    }
                    using var request = UnityWebRequest.Get(directoryUrl + "/rooms");
                    request.timeout = 5;
                    yield return request.SendWebRequest();
                    if (VersionBlocked) break;
                    DirectoryFailed = request.result != UnityWebRequest.Result.Success;
                    Rooms.Clear();
                    if (!DirectoryFailed)
                    {
                        OnlineRoomListing listing = null;
                        try { listing = JsonUtility.FromJson<OnlineRoomListing>(request.downloadHandler.text); }
                        catch (ArgumentException) { DirectoryFailed = true; }
                        ListingLoaded = listing?.rooms != null;
                        if (ListingLoaded)
                            foreach (var room in listing.rooms)
                                if (Valid(room)) Rooms.Add(room);
                    }
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            Rooms.Clear();
            RefreshRequested = false;
        }

        void ApplyDirectoryHealth(OnlineDirectoryHealth version)
        {
            CompatibilityChecked = version != null && version.ok;
            if (!CompatibilityChecked) return;
            RoomCapacity = version.capacity > 0 ? Mathf.Clamp(version.capacity, 1, 32) : 3;
            #if UNITY_EDITOR
            // Debug uses the deployed identity only after checking the wire protocol.
            // Release players keep exact identity matching and the updater workflow.
            bool compatible = version.protocol == OnlineVersionAuthenticator.ProtocolVersion &&
                !string.IsNullOrEmpty(version.buildIdentity) && version.buildIdentity.Length <= 64;
            BuildRejected = !compatible;
            if (compatible)
            {
                if (OnlineVersionAuthenticator.ConnectionBuildIdentity != version.buildIdentity)
                    Debug.LogWarning("[Online Editor] Debugging local build " + OnlineVersionAuthenticator.BuildIdentity +
                        " against deployed build " + version.buildIdentity + "; protocol=" + version.protocol +
                        ". Local gameplay changes still require compatible server logic.");
                OnlineVersionAuthenticator.SetEditorServerBuildIdentity(version.buildIdentity);
            }
            return;
#else
            // A rejection stays latched for this client session, including lobby returns.
            BuildRejected |= version.protocol != OnlineVersionAuthenticator.ProtocolVersion ||
                !string.Equals(version.buildIdentity, OnlineVersionAuthenticator.BuildIdentity, StringComparison.Ordinal);
#endif
        }

        static bool Valid(OnlineListedRoom room) => room != null && !string.IsNullOrEmpty(room.id) &&
            room.players >= 0 && room.players <= room.maxPlayers &&
            Enum.TryParse(room.mode, out OnlineRoomMode mode) && OnlineRoomRules.IsValid(mode) &&
            room.maxPlayers >= 2 && room.maxPlayers <= OnlineRoomRules.Capacity(mode) && Uri.TryCreate(room.uri, UriKind.Absolute, out var uri) &&
            uri.Scheme == "kcp" && uri.Port > 0;

        public void CreateRoom(OnlineRoomMode mode = OnlineRoomMode.BattleMode, string password = "", string roomName = "", int maxPlayers = 0, bool allowSpectators = false)
        {
            if (!CanUseOnline || !DirectoryConfigured || !Browsing || Creating || AtCapacity || !OnlineRoomRules.IsValid(mode) ||
                !OnlineVersionAuthenticator.ValidPlayerName(OnlineVersionAuthenticator.PlayerName)) return;
            StartCoroutine(Allocate(mode, password, roomName, maxPlayers, allowSpectators));
        }

        IEnumerator Allocate(OnlineRoomMode mode, string password, string roomName, int maxPlayers, bool allowSpectators)
        {
            if (!CanUseOnline) yield break;
            Creating = true;
            DirectoryFailed = false;
            using var request = new UnityWebRequest(directoryUrl + "/rooms", "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(
                JsonUtility.ToJson(new OnlineRoomAllocation { protocol = OnlineVersionAuthenticator.ProtocolVersion,
                    allowSpectators = allowSpectators, mode = mode.ToString(), name = roomName, creator = OnlineVersionAuthenticator.PlayerName,
                    maxPlayers = maxPlayers == 0 ? OnlineRoomRules.Capacity(mode) : Mathf.Clamp(maxPlayers, 2, OnlineRoomRules.Capacity(mode)), buildIdentity = OnlineVersionAuthenticator.ConnectionBuildIdentity, password = password, isPrivate = !string.IsNullOrEmpty(password) })));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = 10;
            yield return request.SendWebRequest();
            BuildRejected |= request.responseCode == 409;
            if (VersionBlocked) { Rooms.Clear(); Creating = false; yield break; }
            OnlineListedRoom allocated = null;
            if (request.result == UnityWebRequest.Result.Success)
            {
                try { allocated = JsonUtility.FromJson<OnlineListedRoom>(request.downloadHandler.text); }
                catch (ArgumentException) { }
            }
            if (!Valid(allocated) || allocated.Mode != mode)
            { DirectoryFailed = true; Creating = false; yield break; }
            float deadline = Time.realtimeSinceStartup + 45;
            while (!VersionBlocked && Browsing && Time.realtimeSinceStartup < deadline)
            {
                using var poll = UnityWebRequest.Get(directoryUrl + "/rooms/" + Uri.EscapeDataString(allocated.id));
                poll.timeout = 5;
                yield return poll.SendWebRequest();
                if (VersionBlocked || poll.result != UnityWebRequest.Result.Success) break;
                OnlineListedRoom room = null;
                try { room = JsonUtility.FromJson<OnlineListedRoom>(poll.downloadHandler.text); }
                catch (ArgumentException) { }
                if (Valid(room) && room.Mode == mode && room.available)
                {
                    Creating = false;
                    JoinRoom(room, password);
                    yield break;
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            DirectoryFailed = true;
            Creating = false;
        }

        public void JoinRoom(OnlineListedRoom room, string password = "", bool spectator = false)
        {
            if (!CanUseOnline || !Browsing || Creating || !Valid(room) || !(spectator ? room.Watchable : room.Joinable) || !OnlineVersionAuthenticator.ValidPlayerName(OnlineVersionAuthenticator.PlayerName)) return;
            CurrentRoomId = room.id;
            var directory = new Uri(directoryUrl);
            CurrentJoinSecret = directory.IsLoopback ? room.id + ":" + directory.Port : room.id;
            BombermanNetworkManager.PrepareClientRoom(room.Mode);
            OnlineVersionAuthenticator.RequestSpectator = spectator;
            OnlineVersionAuthenticator.RoomPassword = password;
            NetworkManager.singleton.StartClient(new Uri(room.uri));
        }
    }
}
