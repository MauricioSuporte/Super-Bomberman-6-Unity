using System;
using System.Collections;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.Netcode
{
    public struct CoopSessionState : NetworkMessage { public string bossRush, adventure, rogue, endless; }

    public partial class BombermanNetworkManager
    {
        readonly System.Collections.Generic.HashSet<string> visitedCoopStages = new();

        public static bool HasAlreadyEnteredCoopStage(string scene)
        {
            return NetworkServer.active && IsCoopRoom && singleton is BombermanNetworkManager manager &&
                !manager.visitedCoopStages.Add(scene);
        }

        public static bool OnlineCoopPlayersReady
        {
            get
            {
                if (!IsCoopRoom || !NetworkServer.active) return true;
                if (singleton is not BombermanNetworkManager manager || manager.playerIdByConnection.Count == 0) return false;
                foreach (int id in manager.playerIdByConnection.Values)
                {
                    if (BossRushSession.IsActive && !BossRushSession.ShouldSpawnPlayer(id)) continue;
                    if (!manager.roundSpawnedPlayerIds.Contains(id)) return false;
                }
                return true;
            }
        }

        IEnumerator StopDedicatedRoomAfterDisconnect()
        {
            // KCP is iterating its connection collection during the disconnect callback.
            yield return new WaitForSecondsRealtime(0.25f);
            StopServer();
            Application.Quit();
        }

        // After a run the owner of the room picks between another one and the menu.
        void HandleRogueChoice(NetworkConnectionToClient connection, RogueChoice choice)
        {
            if (!playerIdByConnection.TryGetValue(connection.connectionId, out int id) || id != RoomAdminPlayerId) return;
            if (EndlessRun.Active)
            {
                if (EndlessRun.State.Phase != EndlessPhase.Lost) return;
                if (choice.again) EndlessRun.Again();
                else EndlessRun.Leave();
                return;
            }
            if (!RogueRun.Active || RogueRun.State.Phase is not (RoguePhase.Lost or RoguePhase.Won)) return;
            if (choice.again) RogueRun.Again();
            else RogueRun.Leave();
        }

        void InitializeCoopSessionClient()
        {
            InitializeCoopClient();
            InitializeRogueSaveClient();
            NetworkClient.RegisterHandler<DebugItemView>(message => DebugMenu.Receive(message.values));
            NetworkClient.RegisterHandler<CoopSessionState>(message =>
            {
                BossRushSession.ApplyOnlineState(message.bossRush);
                RogueRun.Apply(message.rogue);
                EndlessRun.Apply(message.endless);
                AdventureSession.ApplyOnlineState(message.adventure);
            });
        }

        void ServerStartCoop(string initialScene = null)
        {
            if (!NetworkServer.active || !InLobbyScene() || RoomPlayers.Length < 2 || !IsCoopRoom) return;
            visitedCoopStages.Clear();
            RoomCompleted = false; CompletedRunTime = 0;
            global::SaveSystem.BeginOnlineCoopSettings();
            PlayerPersistentStats.ResetGameplayPersistenceToBaseValues();
            PlayerPersistentStats.ApplyOnlineSelections(global::SaveSystem.BattleConfigurationData);
            GameSession.Instance?.EndBattleMatch();
            GameSession.Instance?.SetActivePlayerIds(RoomPlayers);
            PlayerPersistentStats.RollbackStage();
            BossRushSession.CancelRun();
            RogueRun.End();
            EndlessRun.End();
            AdventureSession.End();
            if (RoomMode == OnlineRoomMode.BossRush)
                BossRushSession.StartRun(BossRushDifficulty.NORMAL, new BossRushLoadoutPreset
                    { difficulty = BossRushDifficulty.NORMAL, life = 4, bombAmount = 3, explosionRadius = 3, speedUps = 2 });
            if (RoomMode == OnlineRoomMode.Roguelike)
            {
                RogueRun.Begin(RoomPlayers);
                BroadcastRoom();
                RogueRun.Load();
                return;
            }
            if (RoomMode == OnlineRoomMode.Endless)
            {
                EndlessRun.Begin(RoomPlayers);
                BroadcastRoom();
                EndlessRun.Load();
                return;
            }
            BroadcastCoopSession();
            BroadcastRoom();
            ServerChangeScene(initialScene ?? (RoomMode == OnlineRoomMode.BossRush ? BossRushSession.GetCurrentStageSceneName() : "Stage_1-1"));
        }

        static CoopSessionState CaptureCoopSession() => new()
            { bossRush = BossRushSession.CaptureOnlineState(), adventure = AdventureSession.CaptureOnlineState(), rogue = RogueRun.Capture(), endless = EndlessRun.Capture() };

        // The prizes, the doors and the builds of a roguelike run change in the middle of a room.
        public static void ServerSendCoopSession()
        {
            if (NetworkServer.active && singleton is BombermanNetworkManager manager) manager.BroadcastCoopSession();
        }

        void BroadcastCoopSession()
        {
            if (IsCoopRoom && NetworkServer.active)
                foreach (var peer in NetworkServer.connections.Values)
                    if (peer != null && peer.isAuthenticated && peer != NetworkServer.localConnection)
                        peer.Send(CaptureCoopSession());
        }

        // Used by existing campaign controllers; offline retains Unity's scene loading.
        public static bool RouteCoopScene(string target)
        {
            if (!IsCoopRoom) return false;
            if (!NetworkServer.active) return true;
            if (target == "END_SCREEN")
            {
                RoomCompleted = true;
                BossRushSession.CancelRun();
                if (StageIntroTransition.Instance != null && !StageIntroTransition.Instance.EndingRunning)
                    StageIntroTransition.Instance.StartEndingScreenSequence();
            }
            else if (target is "TitleScreen" or "BossRush" or "WorldMap" or "SkinSelect" or "SaveFileMenu" or RogueRun.HubScene or EndlessRun.HubScene)
                RouteOnlineMenuScene(target);
            else
            {
                if (singleton is BombermanNetworkManager manager) manager.BroadcastCoopSession();
                singleton.ServerChangeScene(target);
            }
            return true;
        }

        public static bool RouteCoopScene(int index) => RouteCoopScene(
            System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(index)));

        public static void CoopStageCompleted(GameManager game, string nextStage, string completedStage)
        {
            if (!IsCoopStage || !NetworkServer.active || singleton is not BombermanNetworkManager manager) return;
            manager.StartCoroutine(manager.CoopStageCompletedRoutine(game, nextStage, completedStage));
        }

        IEnumerator CoopStageCompletedRoutine(GameManager game, string nextStage, string completedStage)
        {
            // Keep the existing portal/death choreography on the authoritative scene.
            yield return new WaitForSecondsRealtime(3f);
            yield return new WaitForSecondsRealtime((float)(NetworkServer.sendInterval * Math.Max(2, NetworkClient.bufferTimeMultiplier) + .1));
            if (game == null || !NetworkServer.active || returningAfterDeparture || !IsCoopStage) yield break;
            if (AdventureSession.Active)
            {
                if (AdventureSession.Advance()) AdventureSession.Load();
                else
                {
                    BroadcastCoopSession();
                    yield return AdventureClear.Show();
                }
            }
            else if (RoomMode == OnlineRoomMode.BossRush)
            {
                BossRushSession.CapturePlayerSurvivalStateFromScene();
                BossRushSession.PauseTimer();
                if (BossRushSession.TryAdvanceToNextStage(out string next)) RouteCoopScene(next);
                else
                {
                    BossRushSession.CompleteRunAndStoreTime();
                    RoomCompleted = true; CompletedRunTime = BossRushSession.LastCompletedTime;
                    BossRushSession.ReturnToSelection("BossRush");
                }
            }
            else
            {
                string current = string.IsNullOrEmpty(completedStage) ? SceneManager.GetActiveScene().name : completedStage;
                bool cleared = StageUnlockProgress.IsCleared(current);
                ServerAwardParticipants(new PersonalAchievementEvent { action = AchievementAction.CampaignStageClear,
                    stage = current, difficulty = (int)global::SaveSystem.GetActiveNormalGameDifficulty() });
                StageUnlockProgress.UnlockCurrentAndNext(current);
                SaveFileMenu.SaveCurrentProgressToActiveSlot();
                if (global::StageAssets.World3HallChipAssemblyController.IsChipStage(current))
                {
                    global::StageAssets.World3HallChipAssemblyController.PrepareReturn(current, !cleared);
                    RouteCoopScene(global::StageAssets.World3HallPortalSelectionController.SceneName);
                }
                else if (string.IsNullOrEmpty(nextStage) || nextStage == "END_SCREEN")
                    RouteCoopScene("END_SCREEN");
                else if (cleared || game.IsCompletedWorldBoss(current))
                {
                    if (game.IsCompletedWorldBoss(current)) WorldMapController.FocusStageOnNextLoad(nextStage);
                    RouteCoopScene("WorldMap");
                }
                else RouteCoopScene(string.IsNullOrEmpty(nextStage) ? "END_SCREEN" : nextStage);
            }
        }
    }
}
