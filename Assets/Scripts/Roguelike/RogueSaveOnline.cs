using System;
using System.Collections;
using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    // The room plays the run, and the machine of its owner keeps the moment. Empty data means that there is nothing to keep.
    public struct RogueRunKept : NetworkMessage { public byte[] data; public bool endless; }
    public struct RogueRunWanted : NetworkMessage { public bool endless; }
    // The menu of the mode is open for the whole room until its owner starts. Kept: there is a run to go on with. In the endless mode the room is the round.
    public struct RogueRunAsked : NetworkMessage { public bool open, endless, kept; public int room, stop; public float seconds; }
    // The upgrades are the ones that the owner has at this moment, because the workshop is open too.
    public struct RogueRunAnswer : NetworkMessage { public bool goOn, easy; public string upgrades; }
    public struct RogueFaceWanted : NetworkMessage { public byte character, skin; }

    public partial class BombermanNetworkManager
    {
        const float RogueOfferSeconds = 4f;

        public static RogueRunAsked RogueAsked { get; private set; }
        RogueSnapshot offeredRun;
        bool rogueOffered;
        RogueRunAnswer? rogueAnswer;
        bool rogueLobby; // Nobody chooses characters for the endless mode before its menu is done.

        void InitializeRogueSaveServer()
        {
            NetworkServer.RegisterHandler<RogueRunKept>((connection, message) =>
            {
                if (!IsRoomOwner(connection) || rogueOffered) return;
                rogueOffered = true;
                offeredRun = RogueSave.Read(message.data, message.endless);
            });
            NetworkServer.RegisterHandler<RogueRunAnswer>((connection, message) =>
            {
                if (IsRoomOwner(connection) && RogueAsked.open) rogueAnswer = message;
            });
            NetworkServer.RegisterHandler<RogueFaceWanted>((connection, message) =>
            {
                if (RogueAsked is { open: true, endless: false } && playerIdByConnection.TryGetValue(connection.connectionId, out int id) && Array.IndexOf(RoomPlayers, id) >= 0)
                    ServerWear(id, (BomberCharacter)message.character, (BomberSkin)message.skin);
            });
        }

        static void InitializeRogueSaveClient()
        {
            RogueAsked = default;
            NetworkClient.RegisterHandler<RogueRunKept>(message => RogueSave.Store(message.data, message.endless));
            NetworkClient.RegisterHandler<RogueRunWanted>(message => NetworkClient.Send(new RogueRunKept { data = RogueSave.Load(true, message.endless), endless = message.endless }));
            NetworkClient.RegisterHandler<RogueRunAsked>(message => RogueAsked = message);
        }

        bool IsRoomOwner(NetworkConnectionToClient connection) =>
            playerIdByConnection.TryGetValue(connection.connectionId, out int id) && id == RoomAdminPlayerId;

        internal static void ServerSendRogueRun(byte[] data, bool endless)
        {
            if (!NetworkServer.active || singleton is not BombermanNetworkManager manager) return;
            foreach (var peer in NetworkServer.connections.Values)
                if (peer != null && peer.isAuthenticated && manager.IsRoomOwner(peer)) peer.Send(new RogueRunKept { data = data, endless = endless });
        }

        // Two players never look the same. The next free colour takes the place of one that is worn.
        void ServerWear(int id, BomberCharacter character, BomberSkin skin)
        {
            if (!BomberSkinResourceCatalog.IsAvailableCharacter(character) || !CanChooseCharacter(id, character)) (character, skin) = (BomberCharacter.Bomberman, (BomberSkin)id);
            skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, skin);
            bool Worn() => Array.Exists(RoomPlayers, other => other != id && PlayerPersistentStats.Get(other).Character == character && PlayerPersistentStats.Get(other).Skin == skin);
            for (int i = 0; i < RoomPlayers.Length && Worn(); i++) skin = (BomberSkin)StageBoss.NextSkin((int)character, (int)skin, 1);
            var saved = PlayerPersistentStats.Get(id);
            (saved.Character, saved.Skin) = (character, skin);
            PlayerPersistentStats.SaveSelectedSkin(id);
            nextRoomBroadcast = 0;
        }

        // Opens the menu of the mode for the whole room, with the kept run of a group of this size, and waits for the owner. Null means a new run.
        internal static IEnumerator ServerOpenRogueLobby(System.Collections.Generic.List<int> players, Action<RogueSnapshot, bool> decided, bool endless = false)
        {
            RogueSnapshot found = null;
            bool easy = false;
            if (NetworkServer.active && singleton is BombermanNetworkManager manager)
            {
                manager.rogueLobby = true;
                if (!endless) foreach (int id in players) manager.ServerWear(id, PlayerPersistentStats.Get(id).Character, PlayerPersistentStats.Get(id).Skin);
                manager.rogueOffered = false;
                manager.offeredRun = null;
                manager.rogueAnswer = null;
                foreach (var peer in NetworkServer.connections.Values)
                    if (peer != null && peer.isAuthenticated && manager.IsRoomOwner(peer)) peer.Send(new RogueRunWanted { endless = endless });
                for (float left = RogueOfferSeconds; left > 0f && !manager.rogueOffered; left -= Time.unscaledDeltaTime) yield return null;
                manager.rogueOffered = true; // Too late counts as nothing.
                var run = manager.offeredRun;
                if (!RogueSave.Seat(run, players)) run = null;
                // Who enters the menu late has to see it too.
                for (float again = 0f; manager.rogueAnswer == null; again -= Time.unscaledDeltaTime)
                {
                    if (again <= 0f)
                    {
                        Ask(run == null ? new RogueRunAsked { open = true, endless = endless }
                            : endless ? new RogueRunAsked { open = true, endless = true, kept = true, room = run.endless.round, seconds = run.endless.seconds }
                            : new RogueRunAsked { open = true, kept = true, room = run.state.room, stop = run.state.stop, seconds = run.state.seconds });
                        again = 1f;
                    }
                    yield return null;
                }
                var answer = manager.rogueAnswer.Value;
                if (answer.goOn) found = run;
                easy = answer.easy;
                if (!endless) RogueRun.Lend(answer.upgrades);
                Ask(default);
                manager.offeredRun = null;
                manager.rogueLobby = false;
            }
            decided(found, easy);
        }

        static void Ask(RogueRunAsked question)
        {
            RogueAsked = question;
            NetworkServer.SendToReady(question);
        }

        // The faces of the kept run become the choice of the room, so every scene shows them.
        internal static void ServerUseFaces(RogueSnapshot run)
        {
            foreach (var person in run.people)
            {
                if (person.id == StageBoss.PlayerId) continue;
                RogueSave.Face(person, PlayerPersistentStats.Get(person.id));
                PlayerPersistentStats.SaveSelectedSkin(person.id);
            }
            if (singleton is BombermanNetworkManager manager) manager.BroadcastRoom();
        }
    }
}
