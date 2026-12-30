using System;
using Assets.Scripts.Netcode;
using UnityEngine;

public partial class GamePauseController
{
    [Serializable]
    public struct OnlinePauseState
    {
        public string scene;
        public bool paused;
        public int selection;
        public bool confirming;
        public int confirmation;
        public int target;
        public int song;
    }

    public OnlinePauseState CaptureOnlinePause()
    {
        return new OnlinePauseState { scene = CurrentSceneName, paused = IsPaused, selection = menuIndex,
            confirming = confirmReturn, confirmation = confirmIndex, target = (int)confirmTarget,
            song = EndlessRun.Active ? EndlessRun.State.song : 0 };
    }

    public void ApplyOnlinePause(OnlinePauseState state)
    {
        if (!NetSync.IsOnline || NetSync.IsServer || state.scene != CurrentSceneName) return;
        bool wasPaused = IsPaused;
        IsPaused = state.paused;
        Time.timeScale = state.paused ? 0f : 1f;
        menuIndex = state.selection;
        confirmReturn = state.confirming;
        confirmIndex = state.confirmation;
        confirmTarget = (PauseExitTarget)state.target;
        if (EndlessRun.Active) EndlessRun.State.song = state.song;
        if (state.paused)
        {
            // The native pause menu leaves stage music playing.
            RefreshPauseUI();
        }
        else if (wasPaused) ResumeGame();
    }

    internal void ApplyParticipantPauseRequest(bool paused)
    {
        if (paused != IsPaused && !confirmReturn) TogglePause();
    }

    bool RouteOnlinePauseExit(string sceneName)
    {
        if (!NetSync.IsOnline) return false;
        if (!NetSync.IsServer) return true;
        ForceUnpause();
        if (sceneName == titleSceneName)
        {
            if (Mirror.NetworkManager.singleton is BombermanNetworkManager manager && manager.IsDedicatedServer)
                BombermanNetworkManager.ServerDisconnectRoomAdmin();
            else BombermanNetworkManager.LeaveRoom();
        }
        else if (BombermanNetworkManager.IsCoopRoom && sceneName == worldMapSceneName)
            BombermanNetworkManager.RouteOnlineMenuScene(sceneName);
        else if (sceneName == battleModeMenuSceneName)
        {
            GameSession.Instance?.EndBattleMatch();
            BattleModeMenu.OpenDirectlyAtStageSelect = true;
            Mirror.NetworkManager.singleton.ServerChangeScene(BombermanNetworkManager.ConfigurationScene);
        }
        else BombermanNetworkManager.ServerStartNextRound();
        return true;
    }
}

namespace Assets.Scripts.Netcode
{
    public struct OnlinePauseRequest : Mirror.NetworkMessage { public string scene; public bool paused; }

    public partial class BombermanNetworkManager
    {
        GamePauseController.OnlinePauseState lastPauseView;
        bool hasPauseView;
        static bool IsOnlinePauseGameplay => IsBattleArena || IsCoopStage;

        internal static void TickParticipantPauseInput()
        {
            if (!IsOnlinePauseGameplay || IsRoomAdmin || LocalRoomPlayerId <= 0 ||
                OnlineVersionAuthenticator.RequestSpectator || OnlineChatOverlay.BlocksLocalInput || RogueHud.Reading ||
                !Mirror.NetworkClient.ready || Mirror.NetworkClient.localPlayer == null) return;

            bool pressed = PlayerInputManager.Instance != null &&
                PlayerInputManager.Instance.GetLocalInputDown(PlayerAction.Start);
#if ENABLE_INPUT_SYSTEM
            pressed |= UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true;
#endif
            if (pressed)
                Mirror.NetworkClient.Send(new OnlinePauseRequest
                {
                    scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                    paused = !GamePauseController.IsPaused
                });
        }

        void ReceiveParticipantPauseRequest(Mirror.NetworkConnectionToClient connection, OnlinePauseRequest request)
        {
            if (!IsOnlinePauseGameplay || !connection.isReady || connection.identity == null ||
                request.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ||
                !playerIdByConnection.ContainsKey(connection.connectionId) || IsSpectatorConnection(connection)) return;

            GamePauseController.Instance?.ApplyParticipantPauseRequest(request.paused);
        }

        void ReceiveOnlinePause(OnlinePauseMessage message)
        {
            if (IsBattleArena && OnlineVersionAuthenticator.RequestSpectator &&
                StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning)
            {
                if (message.state.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene().name)
                    spectatorPause = message.state;
                return;
            }
            GamePauseController.Instance?.ApplyOnlinePause(message.state);
        }

        void TickOnlinePauseBroadcast()
        {
            if (!Mirror.NetworkServer.active || GamePauseController.Instance == null) return;
            var state = GamePauseController.Instance.CaptureOnlinePause();
            if (hasPauseView && state.Equals(lastPauseView)) return;
            lastPauseView = state; hasPauseView = true;
            SendPresentationToRemoteReady(new OnlinePauseMessage { state = state });
        }
    }
}
