using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    /// <summary>Checks compatibility before Mirror admits a connection to the room.</summary>
    public sealed class OnlineVersionAuthenticator : NetworkAuthenticator
    {
        // Bump when wire messages, network prefabs or gameplay content become incompatible.
        public const int ProtocolVersion = 103;
        public static string BuildIdentity
        {
            get
            {
                var stamp = Resources.Load<TextAsset>("OnlineBuildIdentity");
                return stamp != null ? stamp.text.Trim() : "local-development";
            }
        }

        // Editor debug can run local changes against the deployed build of the same
        // wire protocol. Keep BuildIdentity local for diagnostic provenance.
#if UNITY_EDITOR
        static string editorServerBuildIdentity;
        public static void SetEditorServerBuildIdentity(string identity)
        {
            editorServerBuildIdentity = identity;
            VersionRejected = false;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEditorServerBuildIdentity() => editorServerBuildIdentity = null;
#endif
        public static string ConnectionBuildIdentity
        {
            get
            {
#if UNITY_EDITOR
                if (!NetworkServer.active && !string.IsNullOrEmpty(editorServerBuildIdentity)) return editorServerBuildIdentity;
#endif
                return BuildIdentity;
            }
        }

        public static string RoomPassword { get; set; } = "";
        public const int MaxPlayerNameLength = 16;
        public static string PlayerName
        {
            get => PlayerPrefs.GetString("OnlinePlayerName", "");
            set { PlayerPrefs.SetString("OnlinePlayerName", NormalizePlayerName(value)); PlayerPrefs.Save(); }
        }
        public static bool NameRejected { get; private set; }
        public static void ClearNameRejection() => NameRejected = false;
        public static bool RequestSpectator;
        readonly Dictionary<int, int> spectators = new();
        public bool IsSpectator(int id) => spectators.ContainsKey(id);
        internal bool TakeSpectatorSlot(int connectionId, int slot)
        {
            if (slot < 1 || slot > SpectatorLimit || spectators.ContainsValue(slot)) return false;
            spectators[connectionId] = slot;
            return true;
        }
        internal void LeaveSpectatorSlot(int connectionId) => spectators.Remove(connectionId);
        public int SpectatorCount => spectators.Count;
        public int ParticipantCount => admittedNames.Count - spectators.Count;
        public string[] SpectatorNames()
        {
            var names = new string[SpectatorLimit];
            foreach (var entry in spectators) names[entry.Value - 1] = NameForConnection(entry.Key);
            return names;
        }
        public static int SpectatorLimit => Environment.GetEnvironmentVariable("SB6_SPECTATORS") == "2" ? 2 : 0;
        readonly Dictionary<int, string> admittedNames = new();
        public static string NormalizePlayerName(string name)
        {
            if (name == null || name.Length > 64) return "";
            try { return name.Trim().Normalize(System.Text.NormalizationForm.FormKC); }
            catch (ArgumentException) { return ""; }
        }
        public static bool IsPlayerNameCharacter(char c) => char.IsLetterOrDigit(c) || " _-'!@#$%&*()+.,:;=?[]{}~^|/".IndexOf(c) >= 0;

        public static bool ValidPlayerName(string name)
        {
            string normalized = NormalizePlayerName(name);
            if (normalized.Length < 1 || normalized.Length > MaxPlayerNameLength) return false;
            foreach (char c in normalized)
                if (!IsPlayerNameCharacter(c)) return false;
            return true;
        }
        public bool NameAvailable(string name)
        {
            if (!ValidPlayerName(name)) return false;
            string normalized = NormalizePlayerName(name);
            foreach (string other in admittedNames.Values)
                if (string.Equals(other, normalized, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
        public string NameForConnection(int id) => admittedNames.TryGetValue(id, out var name) ? name : "";
        public void ReleaseName(int id) { admittedNames.Remove(id); spectators.Remove(id); }

        public static bool PasswordRejected { get; private set; }
        readonly Dictionary<string, (float until, int failures)> passwordFailures = new();

        public static bool PasswordMatches(string salt, string expectedHash, string password)
        {
            if (string.IsNullOrEmpty(expectedHash)) return true;
            if (password == null || password.Length != 6) return false;
            foreach (char digit in password) if (digit < '0' || digit > '9') return false;
            using var sha = System.Security.Cryptography.SHA256.Create();
            byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(salt + password));
            string actual = System.BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            int difference = actual.Length ^ expectedHash.Length;
            for (int i = 0; i < actual.Length && i < expectedHash.Length; i++) difference |= actual[i] ^ expectedHash[i];
            return difference == 0;
        }

        readonly HashSet<NetworkConnectionToClient> pending = new();
        public static bool VersionRejected { get; private set; }

        internal sealed class ParticipantProfile
        {
            public ushort unlocks, rogueUnlocks; // The Roguelike mode opens its own characters.
            public int character, skin;
        }

        public struct Request : NetworkMessage
        {
            public string gameVersion;
            public string buildIdentity, password, playerName;
            public int protocol;
            public ushort characterUnlocks, rogueUnlocks;
            public int preferredCharacter, preferredSkin;
            public bool spectator;
        }

        public struct Response : NetworkMessage { public bool compatible, passwordRejected, nameRejected, spectator; }

        public static bool Compatible(string localVersion, string remoteVersion, int remoteProtocol) =>
            !string.IsNullOrEmpty(remoteVersion) && remoteVersion.Length <= 64 &&
            string.Equals(localVersion, remoteVersion, StringComparison.Ordinal) &&
            remoteProtocol == ProtocolVersion;

        public static bool Compatible(string localVersion, string remoteVersion, int remoteProtocol,
            string localBuild, string remoteBuild) =>
            Compatible(localVersion, remoteVersion, remoteProtocol) &&
            !string.IsNullOrEmpty(localBuild) && localBuild.Length <= 64 &&
            string.Equals(localBuild, remoteBuild, StringComparison.Ordinal);

        public override void OnStartServer() => NetworkServer.RegisterHandler<Request>(OnRequest, false);

        public override void OnStopServer()
        {
            NetworkServer.UnregisterHandler<Request>();
            StopAllCoroutines();
            pending.Clear(); admittedNames.Clear(); spectators.Clear();
        }

        public override void OnServerAuthenticate(NetworkConnectionToClient connection)
        {
            pending.Add(connection);
            StartCoroutine(Timeout(connection));
        }

        IEnumerator Timeout(NetworkConnectionToClient connection)
        {
            yield return new WaitForSecondsRealtime(10);
            if (pending.Remove(connection) && !connection.isAuthenticated) ServerReject(connection);
        }

        void OnRequest(NetworkConnectionToClient connection, Request request)
        {
            if (!pending.Remove(connection)) return;
            bool compatible = Compatible(Application.version, request.gameVersion, request.protocol, BuildIdentity, request.buildIdentity);
            if (!compatible) Debug.LogWarning($"[Room] rejected incompatible connection={connection.connectionId} protocol={request.protocol}");
            bool passwordRejected = false;
            if (compatible)
            {
                string address = connection.address ?? "";
                passwordFailures.TryGetValue(address, out var attempts);
                if (Time.unscaledTime >= attempts.until) attempts = (Time.unscaledTime + 60f, 0);
                passwordRejected = attempts.failures >= 6 || !PasswordMatches(
                    Environment.GetEnvironmentVariable("SB6_ROOM_PASSWORD_SALT") ?? "",
                    Environment.GetEnvironmentVariable("SB6_ROOM_PASSWORD_HASH") ?? "", request.password);
                if (passwordRejected) passwordFailures[address] = (attempts.until, attempts.failures + 1);
                compatible = !passwordRejected;
            }
            bool nameRejected = compatible && !NameAvailable(request.playerName);
            compatible &= !nameRejected;
            if (compatible)
            {
                request.spectator |= !BombermanNetworkManager.AcceptingRoomPlayers || ParticipantCount >= BombermanNetworkManager.RoomCapacity;
                if (request.spectator && spectators.Count >= SpectatorLimit)
                { ServerReject(connection); return; }
                if (request.spectator) TakeSpectatorSlot(connection.connectionId, spectators.ContainsValue(1) ? 2 : 1);
                admittedNames[connection.connectionId] = NormalizePlayerName(request.playerName);
                connection.authenticationData = new ParticipantProfile
                {
                    unlocks = request.characterUnlocks,
                    rogueUnlocks = request.rogueUnlocks,
                    character = request.preferredCharacter,
                    skin = request.preferredSkin
                };
            }
            connection.Send(new Response { spectator = request.spectator, compatible = compatible, passwordRejected = passwordRejected, nameRejected = nameRejected });
            if (compatible) ServerAccept(connection);
            else StartCoroutine(Reject(connection));
        }

        IEnumerator Reject(NetworkConnectionToClient connection)
        {
            yield return new WaitForSecondsRealtime(0.3f);
            ServerReject(connection);
        }

        public override void OnStartClient()
        {
            VersionRejected = false;
            PasswordRejected = false; NameRejected = false;
            NetworkClient.RegisterHandler<Response>(OnResponse, false);
        }

        public override void OnStopClient() => NetworkClient.UnregisterHandler<Response>();

        public override void OnClientAuthenticate()
        {
            string name = PlayerName;
#if UNITY_EDITOR || DEBUG
            name = ResolveDiagnosticPlayerName(name, System.Environment.GetCommandLineArgs(), Debug.isDebugBuild);
#endif
            var profile = global::SaveSystem.PersonalProfile;
            NetworkClient.Send(new Request
            {
                spectator = RequestSpectator, gameVersion = Application.version, protocol = ProtocolVersion, buildIdentity = ConnectionBuildIdentity, password = RoomPassword, playerName = name,
                characterUnlocks = global::SaveSystem.PersonalCharacterUnlockMask,
                rogueUnlocks = RogueRun.Own.CharacterMask(),
                preferredCharacter = profile.player1SelectedCharacter,
                preferredSkin = profile.player1SelectedSkin
            });
        }

#if UNITY_EDITOR || DEBUG
        // Local development harness only; never persists a test identity to PlayerPrefs.
        public static string ResolveDiagnosticPlayerName(string savedName, string[] args, bool development)
        {
            if (!development || args == null) return savedName;
            int index = System.Array.IndexOf(args, "-local-diagnostic-name");
            if (index < 0 || index + 1 >= args.Length || !ValidPlayerName(args[index + 1])) return savedName;
            return NormalizePlayerName(args[index + 1]);
        }
#endif

        void OnResponse(Response response)
        {
            if (response.compatible) { RequestSpectator = response.spectator; ClientAccept(); }
            else { PasswordRejected = response.passwordRejected; NameRejected = response.nameRejected; VersionRejected = !PasswordRejected && !NameRejected; ClientReject(); }
        }
    }
}
