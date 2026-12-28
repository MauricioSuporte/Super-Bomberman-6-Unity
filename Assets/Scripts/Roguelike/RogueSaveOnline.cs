using System;
using System.Collections;
using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    // The room plays the run, and the machine of its owner keeps the moment. Empty data means that there is nothing to keep.
    public struct RogueRunKept : NetworkMessage { public byte[] data; public bool endless; }
    public struct RogueRunWanted : NetworkMessage { public bool endless; }
    // Shown to everybody in the menu of the mode: go on with the kept run, or begin a new one? In the endless mode the room is the round.
    public struct RogueRunAsked : NetworkMessage { public bool open, endless; public int room, stop; public float seconds; }
    public struct RogueRunAnswer : NetworkMessage { public bool goOn; }

    public partial class BombermanNetworkManager
    {
        const float RogueOfferSeconds = 4f;

        public static RogueRunAsked RogueAsked { get; private set; }
        RogueSnapshot offeredRun;
        bool rogueOffered;
        bool? rogueAnswer;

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
                if (IsRoomOwner(connection) && RogueAsked.open) rogueAnswer = message.goOn;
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

        // Asks the owner for a kept run of a group of this size and lets them choose. Null means a new run.
        internal static IEnumerator ServerOfferRogueRun(System.Collections.Generic.List<int> players, Action<RogueSnapshot> decided, bool endless = false)
        {
            RogueSnapshot found = null;
            if (NetworkServer.active && singleton is BombermanNetworkManager manager)
            {
                manager.rogueOffered = false;
                manager.offeredRun = null;
                manager.rogueAnswer = null;
                foreach (var peer in NetworkServer.connections.Values)
                    if (peer != null && peer.isAuthenticated && manager.IsRoomOwner(peer)) peer.Send(new RogueRunWanted { endless = endless });
                for (float left = RogueOfferSeconds; left > 0f && !manager.rogueOffered; left -= Time.unscaledDeltaTime) yield return null;
                manager.rogueOffered = true; // Too late counts as nothing.
                var run = manager.offeredRun;
                if (RogueSave.Seat(run, players))
                {
                    // Who enters the menu late has to see the question too.
                    for (float again = 0f; manager.rogueAnswer == null; again -= Time.unscaledDeltaTime)
                    {
                        if (again <= 0f)
                        {
                            Ask(endless ? new RogueRunAsked { open = true, endless = true, room = run.endless.round, seconds = run.endless.seconds }
                                : new RogueRunAsked { open = true, room = run.state.room, stop = run.state.stop, seconds = run.state.seconds });
                            again = 1f;
                        }
                        yield return null;
                    }
                    if (manager.rogueAnswer == true) found = run;
                    Ask(default);
                }
                manager.offeredRun = null;
            }
            decided(found);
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
