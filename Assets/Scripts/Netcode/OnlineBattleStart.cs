using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Assets.Scripts.Netcode
{
    public struct BattleScreenReady : NetworkMessage { public string scene; }
    public struct BattleStartSchedule : NetworkMessage { public string scene; public double releaseTime; }
    public struct BattleDestructibleCell
    {
        public Vector3Int position;
        public string tile;
    }

    public struct BattleSpectatorSnapshot : NetworkMessage
    {
        public string scene;
        public BattleDestructibleCell[] destructibles;
        public byte deadPlayers;
    }

    public partial class BombermanNetworkManager
    {
        readonly HashSet<int> battleScreenReadyPeers = new();
        double battleReleaseTime;
        string battleStartScene;
        GamePauseController.OnlinePauseState? spectatorPause;
        readonly List<RoundOverMessage> spectatorRoundMessages = new();
        readonly List<RoundOverMessage> battleRoundMessages = new();
        RoundTimerMessage? battleTimer;

        public static bool IsBattleArena => NetSync.IsOnline && RoomMode == OnlineRoomMode.BattleMode &&
            SceneManager.GetActiveScene().name.StartsWith("BattleMode_", System.StringComparison.Ordinal);
        public static double BattleReleaseTime => singleton is BombermanNetworkManager manager &&
            manager.battleStartScene == SceneManager.GetActiveScene().name ? manager.battleReleaseTime : 0;
        public static bool BattleStartPending => IsBattleArena && (BattleReleaseTime == 0 || NetworkTime.time < BattleReleaseTime);

        void ResetBattleStart(string scene)
        {
            battleScreenReadyPeers.Clear();
            spectatorPause = null;
            spectatorRoundMessages.Clear();
            battleRoundMessages.Clear();
            battleTimer = null;
            battleReleaseTime = 0;
            battleStartScene = System.IO.Path.GetFileNameWithoutExtension(scene);
        }

        void SendBattleSpectatorSnapshot(NetworkConnectionToClient peer)
        {
            var map = GameManager.Instance != null ? GameManager.Instance.destructibleTilemap : null;
            var destructibles = new List<BattleDestructibleCell>();
            if (map != null)
                foreach (var cell in map.cellBounds.allPositionsWithin)
                {
                    var tile = map.GetTile(cell);
                    if (tile != null) destructibles.Add(new BattleDestructibleCell { position = cell, tile = tile.name });
                }

            byte dead = 0;
            foreach (var identity in NetworkServer.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent<NetworkPlayerSetup>(out var player)) continue;
                if (!identity.gameObject.activeSelf)
                {
                    // Mirror skips inactive objects when a peer becomes ready. Retain the
                    // eliminated player's identity so a later Revenge return can reach this peer.
                    NetworkServer.RebuildObservers(identity, initialize: true);
                    dead |= (byte)(1 << (player.PlayerId - 1));
                }
                else if (identity.TryGetComponent<MovementController>(out var movement) && movement.isDead)
                    dead |= (byte)(1 << (player.PlayerId - 1));
            }
            peer.Send(new BattleSpectatorSnapshot
            {
                scene = SceneManager.GetActiveScene().name,
                destructibles = map != null ? destructibles.ToArray() : null,
                deadPlayers = dead
            });

            if (GameManager.Instance && GameManager.Instance.Hazards && GameManager.Instance.Hazards.Snapshot() is { } changes)
                peer.Send(new BattleFeedback { scene = SceneManager.GetActiveScene().name, kind = StageHazards.Feedback,
                    steps = (int)StageHazards.Act.Restore, path = changes });
            if (battleTimer.HasValue) peer.Send(battleTimer.Value);
            if (battleReleaseTime > 0)
                peer.Send(new BattleStartSchedule { scene = battleStartScene, releaseTime = battleReleaseTime });
            foreach (var result in battleRoundMessages) peer.Send(result);
        }

        void ApplyBattleSpectatorSnapshot(BattleSpectatorSnapshot snapshot)
        {
            if (!IsBattleArena || !OnlineVersionAuthenticator.RequestSpectator ||
                snapshot.scene != SceneManager.GetActiveScene().name) return;

            var game = GameManager.Instance;
            if (game != null && game.destructibleTilemap != null && snapshot.destructibles != null)
            {
                ApplyBattleDestructibles(game.destructibleTilemap, game.shadowDestructibleTile,
                    snapshot.destructibles, game.OnDestructibleDestroyed);
                game.ApplyDestructibleShadows();
            }

            var hud = FindAnyObjectByType<BattleModeHud>();
            if (hud == null) return;
            for (int i = 0; i < GameSession.MaxPlayerId; i++)
                if ((snapshot.deadPlayers & (1 << i)) != 0) hud.OnPlayerDied(i + 1);
        }

        internal static void ApplyBattleDestructibles(Tilemap map, TileBase shadow, BattleDestructibleCell[] cells,
            System.Action<Vector3Int> removed)
        {
            var palette = new Dictionary<string, TileBase>(System.StringComparer.Ordinal);
            if (shadow != null) palette.Add(shadow.name, shadow);
            var occupied = new HashSet<Vector3Int>();
            foreach (var entry in cells) occupied.Add(entry.position);

            var stale = new List<Vector3Int>();
            foreach (var cell in map.cellBounds.allPositionsWithin)
            {
                var tile = map.GetTile(cell);
                if (tile == null) continue;
                palette.TryAdd(tile.name, tile);
                if (!occupied.Contains(cell)) stale.Add(cell);
            }
            foreach (var cell in stale)
            {
                map.SetTile(cell, null);
                removed(cell);
            }
            foreach (var entry in cells)
                if (entry.tile != null && palette.TryGetValue(entry.tile, out var tile) && map.GetTile(entry.position) != tile)
                    map.SetTile(entry.position, tile);
        }

        public static void ApplySpectatorBattlePresentation()
        {
            if (singleton is not BombermanNetworkManager manager) return;
            if (manager.spectatorPause.HasValue)
                GamePauseController.Instance?.ApplyOnlinePause(manager.spectatorPause.Value);
            manager.spectatorPause = null;
            foreach (var message in manager.spectatorRoundMessages) OnRoundOverMessage(message);
            manager.spectatorRoundMessages.Clear();
        }

        void InitializeBattleStartServer()
        {
            NetworkServer.RegisterHandler<BattleScreenReady>((peer, message) =>
            {
                if (!IsBattleArena || message.scene != SceneManager.GetActiveScene().name ||
                    !peer.isAuthenticated || !peer.isReady || !playerIdByConnection.ContainsKey(peer.connectionId)) return;
                battleScreenReadyPeers.Add(peer.connectionId);
            });
        }

        void InitializeBattleStartClient()
        {
            NetworkClient.RegisterHandler<BattleStartSchedule>(message =>
            {
                if (message.scene != SceneManager.GetActiveScene().name) return;
                battleStartScene = message.scene;
                battleReleaseTime = message.releaseTime;
            });
        }

        public static void AcknowledgeBattleScreen()
        {
            if (IsBattleArena && NetworkClient.ready && !OnlineVersionAuthenticator.RequestSpectator)
                NetworkClient.Send(new BattleScreenReady { scene = SceneManager.GetActiveScene().name });
        }

        public static bool HasAllBattlePlayerViews()
        {
            if (!IsBattleArena) return true;
            if (!NetworkClient.ready || (NetworkClient.localPlayer == null && !OnlineVersionAuthenticator.RequestSpectator)) return false;
            var modes = global::SaveSystem.GetBattleModePlayerControlModes();
            var found = new HashSet<int>();
            foreach (var identity in NetworkClient.spawned.Values)
                if (identity != null && identity.TryGetComponent<NetworkPlayerSetup>(out var player)) found.Add(player.PlayerId);
            for (int i = 0; i < modes.Length; i++)
                if (modes[i] != BattleModePlayerControlMode.Off && !found.Contains(i + 1)) return false;
            return true;
        }

        void TickBattleStart()
        {
            if (!NetworkServer.active || !IsBattleArena || !roundPlayersReady || battleReleaseTime != 0) return;
            if (!AreBattleScreensReady(NetworkServer.connections.Values, battleScreenReadyPeers)) return;
            battleStartScene = SceneManager.GetActiveScene().name;
            battleReleaseTime = NetworkTime.time + StageIntroTransition.BattleCountdownSeconds;
            NetworkServer.SendToReady(new BattleStartSchedule { scene = battleStartScene, releaseTime = battleReleaseTime });
        }

        static bool AreBattleScreensReady(IEnumerable<NetworkConnectionToClient> peers, HashSet<int> presented)
        {
            int humans = 0;
            foreach (var peer in peers)
            {
                if (peer == null || !peer.isAuthenticated || (singleton is BombermanNetworkManager manager && manager.IsSpectatorConnection(peer))) continue;
                humans++;
                if (!peer.isReady || !presented.Contains(peer.connectionId)) return false;
            }
            return humans > 0;
        }
    }
}
