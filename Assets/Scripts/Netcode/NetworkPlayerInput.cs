using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    public struct NetworkInputFrame
    {
        public uint tick;
        public int held, pressed;
        public Vector2 bombPressPosition;
    }

    /// <summary>Bounded input history; sequence comparisons also handle uint rollover.</summary>
    public sealed class NetworkInputHistory
    {
        public const int Capacity = 128;
        readonly List<NetworkInputFrame> frames = new(Capacity);
        public int Count => frames.Count;
        public NetworkInputFrame this[int index] => frames[index];
        public static bool IsNewer(uint tick, uint previous) => unchecked((int)(tick - previous)) > 0;
        public void Clear() => frames.Clear();
        public void Add(NetworkInputFrame frame)
        {
            if (frames.Count == Capacity) frames.RemoveAt(0);
            frames.Add(frame);
        }
        public void DiscardThrough(uint tick)
        {
            int count = 0;
            while (count < frames.Count && !IsNewer(frames[count].tick, tick)) count++;
            if (count > 0) frames.RemoveRange(0, count);
        }
    }

    // Credits accrue from server physics time, never from incoming packet count.
    // Unused steps cover short delivery bursts; floods cannot increase sustained speed.
    public sealed class NetworkInputStepBudget
    {
        const int MaxCredits = 8;
        int credits;
        public void Advance() => credits = Mathf.Min(MaxCredits, credits + 1);
        public bool TryConsume()
        {
            if (credits == 0) return false;
            credits--;
            return true;
        }
        public void Reset() => credits = 0;
    }

    /// <summary>Ticked owner prediction with authoritative movement rollback and input replay.</summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(NetworkIdentity), typeof(NetworkPlayerSetup))]
    public partial class NetworkPlayerInput : NetworkBehaviour
    {
        static readonly PlayerAction[] Actions =
        {
            PlayerAction.MoveUp, PlayerAction.MoveDown, PlayerAction.MoveLeft,
            PlayerAction.MoveRight, PlayerAction.ActionA, PlayerAction.ActionB,
            PlayerAction.ActionC, PlayerAction.Select, PlayerAction.ActionL, PlayerAction.ActionR
        };
        internal const int EmoteModifierMask = 1 << 8; // ActionL in the network Actions array.
        const int ValidMask = (1 << 10) - 1;
        const int MaxQueuedTicks = 8;
        // A received frame plus, per action button, the tick its press came from: the frame's own tick unless the press was
        // merged in from an overflow-dropped frame. Ticks are kept per button so a merge never re-labels the frame's own presses.
        public struct QueuedInput
        {
            public NetworkInputFrame frame;
            public double receivedAt;
            public uint tickA, tickB, tickC, tickSelect; // 0 = frame.tick

            public uint EdgeTick(int bit)
            {
                uint tick = bit switch { 16 => tickA, 32 => tickB, 64 => tickC, 128 => tickSelect, _ => 0u };
                return tick != 0 ? tick : frame.tick;
            }

            public void SetEdgeTick(int bit, uint tick)
            {
                if (bit == 16) tickA = tick; else if (bit == 32) tickB = tick; else if (bit == 64) tickC = tick; else if (bit == 128) tickSelect = tick;
            }
        }
        readonly Queue<QueuedInput> serverInputs = new(MaxQueuedTicks);
        readonly NetworkInputHistory pending = new();
        readonly NetworkInputStepBudget serverStepBudget = new();
        NetworkPlayerSetup setup;
        MovementController movement;
        uint localTick, receivedTick, processedTick, movementTick;
        Vector2 pendingBombPosition;
        int sampledHeld, pendingPressed, serverHeldMask;
        int serverActionFrame = -1, serverFrameActionEdges;
        float nextSnapshot;
        uint lastSnapshotTick;
        Vector2 lastSnapshotPosition;
        int lastSnapshotPusherSource, lastSnapshotEnemySource;
        bool sentSnapshot;
        double lastServerInputAt = double.NegativeInfinity;
        const double HeldInputGraceSeconds = 0.1;
        bool receivedSnapshot, serverAllowsPrediction;
        public bool ServerAllowsMovementPrediction => receivedSnapshot && serverAllowsPrediction;
        public uint CurrentActionATick { get; private set; }
        public uint CurrentActionBTick { get; private set; }
        public uint CurrentSelectTick { get; private set; }
        public uint CurrentActionCTick { get; private set; }
        public uint CurrentInputTick => isServer ? processedTick : localTick;
        public uint CurrentMovementTick => isServer ? processedTick : movementTick;
        public int PendingInputCount => pending.Count;
        public int QueuedInputCount => serverInputs.Count;

        static bool Blocked => GamePauseController.IsPaused || BombermanNetworkManager.BattleStartPending ||
            (BombermanNetworkManager.IsCoopStage && StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning) ||
            (GameManager.Instance != null && GameManager.Instance.OnlineRoundPresentationActive);

        void Awake()
        {
            setup = GetComponent<NetworkPlayerSetup>();
            movement = GetComponent<MovementController>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            // Host-local hardware and server COM retain their normal offline simulation loop.
            if (connectionToClient != null && connectionToClient != NetworkServer.localConnection)
                movement.SetNetworkTickDriven(true);
        }

        public override void OnStartLocalPlayer()
        {
            base.OnStartLocalPlayer();
            if (isServer) return;
            ReceiveLaunchState(serverLaunch);
            movement.SetNetworkTickDriven(true);
            // PlayerNetworkTransform skips owner interpolation without disabling the
            // decoder: OnDisable would reset its reliable delta-compression origin.
            // Reconciliation/approved motion continues to own this player's root.
        }

        void Update()
        {
            if (!NetSync.IsOnline || setup == null || movement == null) return;
            if (GetComponent<NetworkPlayerState>()?.HasApprovedRevengeReturn == true) { sampledHeld = pendingPressed = 0; movement.SetPredictLocally(false); return; }
            var input = PlayerInputManager.Instance;
            if (isLocalPlayer && !isServer && input != null)
            {
                sampledHeld = 0;
                bool alreadyHasBombPress = (pendingPressed & 16) != 0;
                int pressedNow = 0;
                if (Blocked || OnlineChatOverlay.BlocksLocalInput || RogueHud.Reading) pendingPressed = 0;
                else for (int i = 0; i < Actions.Length; i++)
                {
                    if (input.Get(1, Actions[i])) sampledHeld |= 1 << i;
                    if ((i >= 4 || input.Get(1, PlayerAction.ActionL)) && input.GetDown(1, Actions[i])) { pendingPressed |= 1 << i; pressedNow |= 1 << i; }
                }
                if (Blocked) movement.SetPredictLocally(false);
                else
                {
                    var fx = GetComponent<NetworkBombFx>();
                    fx?.PredictBombAbilityInput(sampledHeld, pressedNow, unchecked(localTick + 1));
                    if ((pressedNow & 16) != 0 && !alreadyHasBombPress)
                    {
                        pendingBombPosition = transform.position;
                        fx?.TryPredictPlacement(unchecked(localTick + 1));
                    }
                    if ((pressedNow & 128) != 0) fx?.TryPredictDismount(sampledHeld, unchecked(localTick + 1));
                    if ((pressedNow & 64) != 0)
                    {
                        fx?.TryPredictGreenDash(sampledHeld, unchecked(localTick + 1));
                        fx?.TryPredictPinkJump(sampledHeld, unchecked(localTick + 1));
                        fx?.TryPredictRedPunch(sampledHeld, unchecked(localTick + 1));
                        fx?.TryPredictTankShot(sampledHeld, unchecked(localTick + 1));
                        fx?.TryPredictBlackDash(sampledHeld, unchecked(localTick + 1));
                        fx?.TryPredictMoleStartup(sampledHeld, unchecked(localTick + 1));
                        fx?.TryPredictLinePlacement(unchecked(localTick + 1), sampledHeld, true);
                    }
                }
            }
            if (!isServer || connectionToClient == null || connectionToClient == NetworkServer.localConnection) return;
            // Pause uses unscaled Update; stale gameplay inputs must not survive resume.
            if (Blocked)
            {
                serverInputs.Clear(); processedTick = receivedTick;
                serverHeldMask = RetainReleaseSensitiveActions(serverHeldMask); serverFrameActionEdges = 0;
                serverStepBudget.Reset();
                return;
            }
            ApplyServerControls(input, serverHeldMask, 0);
        }

        void FixedUpdate()
        {
            if (!NetSync.IsOnline || movement == null || movement.Rigidbody == null || GetComponent<NetworkPlayerState>()?.HasApprovedRevengeReturn == true) return;
            if (isLocalPlayer && !isServer && NetworkClient.ready)
            {
                var frame = new NetworkInputFrame { tick = ++localTick, bombPressPosition = pendingBombPosition,
                    held = Blocked || OnlineChatOverlay.BlocksLocalInput || RogueHud.Reading ? 0 : sampledHeld, pressed = Blocked || OnlineChatOverlay.BlocksLocalInput || RogueHud.Reading ? 0 : pendingPressed };
                pendingPressed = 0;
                MotionDiagnosticProbe.NetworkInput(gameObject, "input_send", frame.held, frame.pressed, commandTick: frame.tick);
                CmdControls(frame);
                // History retains the command actually sent. Rejection/completion
                // must be able to replay its original directional intent.
                frame = RecordLocalFrame(frame);
                bool predict = receivedSnapshot && serverAllowsPrediction && !Blocked && !ApprovedLaunchActive && !ApprovedCartActive && movement.CanPredictNetworkMovement && GetComponent<NetworkBombFx>()?.ClientPlayerMotionActive != true;
                movement.SetPredictLocally(predict);
                if (predict)
                {
                    movementTick = frame.tick;
                    var kickFx = GetComponent<NetworkBombFx>();
                    kickFx?.PrepareClientMovementTick(frame.tick, false, frame.held);
                    movement.RestorePredictedKickReference(kickFx != null ? kickFx.LastKickForTick(frame.tick) : null);
                    movement.SimulateNetworkMovementTick(frame.held);
                    kickFx?.TryPredictMountContact(frame.tick, frame.held);
                }
            }
            if (!isServer || connectionToClient == null || connectionToClient == NetworkServer.localConnection) return;
            serverStepBudget.Advance();
            if (Blocked)
            {
                serverInputs.Clear(); processedTick = receivedTick;
                serverHeldMask = RetainReleaseSensitiveActions(serverHeldMask); serverFrameActionEdges = 0;
                lastServerInputAt = double.NegativeInfinity;
                serverStepBudget.Reset();
                ApplyServerControls(PlayerInputManager.Instance, 0, 0);
                return;
            }
            int steps = 0;
            RecordServerActionEdges(default, Time.frameCount);
            while (steps < 4 && serverInputs.Count > 0 && serverStepBudget.TryConsume())
            {
                var queued = serverInputs.Dequeue();
                var frame = queued.frame;
                processedTick = frame.tick;
                serverHeldMask = frame.held;
                RecordServerActionEdges(queued, Time.frameCount);
                lastServerInputAt = Time.realtimeSinceStartupAsDouble;
                MotionDiagnosticProbe.TickApplied(gameObject,
                    (Time.realtimeSinceStartupAsDouble - queued.receivedAt) * 1000);
                // Each acknowledged tick gets its complete motor step. Immediate
                // motor positioning prevents MovePosition overwriting earlier steps
                // when a packet batch is replayed before the physics solver runs.
                ApplyServerControls(PlayerInputManager.Instance, serverHeldMask, 0);
                movement.SimulateNetworkMovementTick(serverHeldMask);
                steps++;
            }
            if (steps == 0 && !RetainHeldInput(Time.realtimeSinceStartupAsDouble - lastServerInputAt))
                serverHeldMask = RetainReleaseSensitiveActions(serverHeldMask);
            // Held buttons survive ordinary message gaps. Only transmitted action
            // edges become GetDown, once for the gameplay Update in this render frame.
            ApplyServerControls(PlayerInputManager.Instance, serverHeldMask, serverFrameActionEdges);
        }

        // Gameplay consumes one GetDown per rendered frame, even if physics drains
        // several packets/steps. Its confirmation must retain the FIRST press tick,
        // never the last press coalesced into that same GetDown (A/glove in particular).
        void RecordServerActionEdges(QueuedInput queued, int renderFrame)
        {
            if (serverActionFrame != renderFrame)
            {
                serverActionFrame = renderFrame;
                serverFrameActionEdges = 0;
            }
            int first = queued.frame.pressed & ~serverFrameActionEdges;
            if ((first & 16) != 0)
            {
                CurrentActionATick = queued.EdgeTick(16);
                GetComponent<BombController>()?.SetNetworkedPlacementOverride(queued.frame.bombPressPosition);
            }
            if ((first & 32) != 0) CurrentActionBTick = queued.EdgeTick(32);
            if ((first & 64) != 0) CurrentActionCTick = queued.EdgeTick(64);
            if ((first & 128) != 0) CurrentSelectTick = queued.EdgeTick(128);
            serverFrameActionEdges |= queued.frame.pressed;
        }

        public uint ResetForConfirmedRevengeReturn(uint acknowledged = 0)
        {
            serverInputs.Clear(); pending.Clear(); serverStepBudget.Reset();
            sampledHeld = pendingPressed = serverHeldMask = serverFrameActionEdges = 0;
            serverActionFrame = -1;
            CurrentActionATick = CurrentActionBTick = CurrentActionCTick = CurrentSelectTick = 0;
            lastServerInputAt = double.NegativeInfinity; receivedSnapshot = serverAllowsPrediction = false;
            sentSnapshot = false;
            if (isServer) processedTick = receivedTick;
            else if (NetworkInputHistory.IsNewer(acknowledged, localTick)) localTick = acknowledged;
            movement?.SetPredictLocally(false);
            PlayerInputManager.Instance?.ClearSyntheticPlayer(setup != null ? setup.PlayerId : 1);
            return isServer ? receivedTick : localTick;
        }

        public static bool RetainHeldInput(double ageSeconds) => ageSeconds >= 0 && ageSeconds <= HeldInputGraceSeconds;

        // Silence is not an A release: Power Glove throws on release. Keep only
        // that already-received hold until a fresh input frame supplies its state.
        // Movement/auto-punch still expire; pause, death/return and disconnect own
        // their usual simulation/actor cleanup. This never creates a GetDown.
        public static int RetainReleaseSensitiveActions(int held) => held & 16;

        void ApplyServerControls(PlayerInputManager input, int held, int pressed)
        {
            if (input == null) return;
            if (pressed != 0 && GameplayLatencyDiagnostics.Enabled)
            {
                var entry = GameplayLatencyDiagnostics.For("network_action_edge", movement,
                    detail: "explicit network press; held transitions never synthesize action edges");
                entry.held = held; entry.pressed = pressed;
                GameplayLatencyDiagnostics.Write(entry);
            }
            for (int i = 0; i < Actions.Length; i++)
            {
                input.SetSyntheticHeld(setup.PlayerId, Actions[i], (held & (1 << i)) != 0, explicitEdges: true);
                if ((pressed & (1 << i)) != 0) input.TapSynthetic(setup.PlayerId, Actions[i]);
            }
        }

        [Command]
        void CmdControls(NetworkInputFrame frame)
        {
            MotionDiagnosticProbe.NetworkInput(gameObject, "input_receive", frame.held, frame.pressed, Blocked, frame.tick);
            if (!NetworkInputHistory.IsNewer(frame.tick, receivedTick)) return;
            receivedTick = frame.tick;
            if (movement == null || movement.isDead || GetComponent<NetworkPlayerState>()?.HasApprovedRevengeReturn == true) { processedTick = receivedTick; return; }
            if (((frame.held | frame.pressed) & ValidMask) != 0)
            {
                BombermanNetworkManager.RegisterRoomActivity();
                if (connectionToClient != null && NetworkManager.singleton is BombermanNetworkManager manager)
                    manager.MarkParticipantActive(connectionToClient.connectionId);
            }
            if (Blocked) { processedTick = frame.tick; return; }
            frame.held &= ValidMask;
            // Direction edges are presentation commands only while L is part
            // of the same input. Held input after an outage never creates edges.
            frame.pressed &= ((frame.held | frame.pressed) & 256) != 0 ? ValidMask : ValidMask & ~15;
            // Bound queued time as well as memory after a network stall. Dropped ticks
            // are acknowledged only with the state of a later actually simulated tick.
            if (EnqueueBounded(serverInputs, frame, Time.realtimeSinceStartupAsDouble, MaxQueuedTicks, out uint droppedTick))
                MotionDiagnosticProbe.QueueEvent(gameObject, "queue_full_dropped_oldest_tick", droppedTick);
        }

        /// <summary>
        /// Enqueues a received frame, dropping the oldest one when the queue is full. The dropped frame's action edges move to
        /// the NEXT queued frame (not the newest) together with their original tick: held-transition gameplay such as
        /// PlayerManualDismount must still see the edge before the held-only frames that followed it, and the server must
        /// report the tick the owner predicted with (a burst after a stall once published a dismount with the previous
        /// dismount's tick, so the owner's prediction could not be matched). Each edge is still applied exactly once: the
        /// dropped frame never runs, an edge already present on the carrier (a second press of the same button) is not doubled,
        /// and the carrier's own presses keep their own tick. Old frames cannot come back: CmdControls only accepts newer ticks.
        /// Returns true when a frame was dropped.
        /// </summary>
        public static bool EnqueueBounded(Queue<QueuedInput> queue, NetworkInputFrame frame, double receivedAt, int capacity, out uint droppedTick)
        {
            droppedTick = 0;
            var incoming = new QueuedInput { frame = frame, receivedAt = receivedAt };
            bool dropped = queue.Count >= capacity && queue.Count > 0;
            if (dropped)
            {
                var oldest = queue.Dequeue();
                droppedTick = oldest.frame.tick;
                if (oldest.frame.pressed != 0 && queue.Count == 0) MergeEdges(oldest, ref incoming);
                else if (oldest.frame.pressed != 0)
                {
                    var kept = queue.ToArray();
                    queue.Clear();
                    MergeEdges(oldest, ref kept[0]);
                    foreach (var item in kept) queue.Enqueue(item);
                }
            }
            queue.Enqueue(incoming);
            return dropped;
        }

        static void MergeEdges(QueuedInput from, ref QueuedInput into)
        {
            for (int bit = 16; bit <= 128; bit <<= 1)
                if ((from.frame.pressed & bit) != 0) into.SetEdgeTick(bit, from.EdgeTick(bit)); // the earlier press is the one applied
            if ((from.frame.pressed & 16) != 0) into.frame.bombPressPosition = from.frame.bombPressPosition;
            into.frame.pressed |= from.frame.pressed;
        }

        void LateUpdate()
        {
            UpdateOwnerAuthorityPresentation();
            if (!isServer || Time.unscaledTime < nextSnapshot) return;
            nextSnapshot = Time.unscaledTime + 1f / 30f;
            SendMovementSnapshot(false);
        }

        [Server]
        public void ServerReconcileMovementNow()
        {
            nextSnapshot = Time.unscaledTime + 1f / 30f;
            SendMovementSnapshot(true);
        }

        void SendMovementSnapshot(bool force)
        {
            if (!isServer || connectionToClient == null || connectionToClient == NetworkServer.localConnection ||
                movement == null || movement.Rigidbody == null) return;
            // LateUpdate captures the result AFTER the physics step, never an unexecuted MovePosition.
            var state = movement.CaptureNetworkMovementState();
            state.canPredict &= !Blocked;
            state.continuousPresentation = authorityMotionToken != 0 && !state.canPredict;
            state.serverTime = NetworkTime.localTime;
            // A world force or its resolver can move a player without consuming
            // another input. Publish that state even when its acknowledgement repeats.
            if (!force && state.canPredict && sentSnapshot && processedTick == lastSnapshotTick &&
                state.position == lastSnapshotPosition && state.pusher.sourceId == 0 && lastSnapshotPusherSource == 0 &&
                state.enemyForce.sourceId == 0 && lastSnapshotEnemySource == 0) return;
            if (sentSnapshot && processedTick == lastSnapshotTick && state.position != lastSnapshotPosition && GameplayLatencyDiagnostics.Enabled)
            {
                var entry = GameplayLatencyDiagnostics.For("movement_world_snapshot", movement,
                    detail: "changed_position_with_same_input_ack");
                entry.delta = state.position - lastSnapshotPosition; entry.authoritativeTick = processedTick;
                GameplayLatencyDiagnostics.Write(entry);
            }
            sentSnapshot = true;
            lastSnapshotTick = processedTick;
            lastSnapshotPosition = state.position;
            lastSnapshotPusherSource = state.pusher.sourceId;
            lastSnapshotEnemySource = state.enemyForce.sourceId;
            var fx = GetComponent<NetworkBombFx>();
            TargetReconcile(connectionToClient, processedTick, state, fx?.CapturePlacementState() ?? default, fx?.CaptureMountActionState() ?? default);
        }

        NetworkInputFrame RecordLocalFrame(NetworkInputFrame frame)
        {
            pending.Add(frame);
            if (GetComponent<NetworkBombFx>()?.AbilityPredictionLocksMovement == true) frame.held &= ~15;
            return frame;
        }

        [TargetRpc]
        void TargetReconcile(NetworkConnectionToClient target, uint acknowledgedTick, MovementController.NetworkMovementState state, NetworkBombFx.PlacementState placement, NetworkBombFx.MountActionState mountActions)
            => ReceiveMovementState(acknowledgedTick, state, placement, mountActions);

        public void ReceiveMovementState(uint acknowledgedTick, MovementController.NetworkMovementState state, NetworkBombFx.PlacementState placement, NetworkBombFx.MountActionState mountActions)
        {
            if (isServer || !isLocalPlayer || movement == null || movement.Rigidbody == null) return;
            if (ApprovedCartActive) { cartMotorState = state; hasCartMotorState = true; }
            Vector2 before = movement.transform.position;
            receivedSnapshot = true;
            serverAllowsPrediction = state.canPredict;
            pending.DiscardThrough(acknowledgedTick);
            var kickFx = GetComponent<NetworkBombFx>();
            if (state.continuousPresentation && !state.canPredict)
                kickFx?.InterruptDashForAuthorityMotion();
            kickFx?.ReconcilePredictedKicks(acknowledgedTick);
            kickFx?.ReconcilePlacement(acknowledgedTick, placement);
            kickFx?.ReconcilePurpleLineCast(acknowledgedTick, state);
            kickFx?.RestoreClientKickPositions();
            movement.RestoreNetworkMovementState(state);
            kickFx?.ReconcileOwnerBoat(state);
            kickFx?.RestorePlayerBouncePosition();
            kickFx?.ReconcileGreenDash(acknowledgedTick, state);
            kickFx?.RestoreGreenDashPosition();
            kickFx?.ReconcilePinkJump(acknowledgedTick, state);
            kickFx?.RestorePinkJumpPosition();
            kickFx?.ReconcileMoleStartup(acknowledgedTick, state);
            kickFx?.ReconcileRedPunch(acknowledgedTick, state);
            kickFx?.ReconcileTankShot(acknowledgedTick, mountActions, state);
            kickFx?.ReconcileBlackDash(acknowledgedTick, state, mountActions);
            kickFx?.RestoreBlackDashPosition();
            kickFx?.ReconcileRiding(acknowledgedTick, state, mountActions);
            kickFx?.RestoreRidingPosition();
            lastLaunchAck = acknowledgedTick;
            ReconcileApprovedLaunch(state);
            SetOwnerAuthorityPresentation((state.continuousPresentation && !state.canPredict || ApprovedLaunchActive || ApprovedCartActive) &&
                !movement.isDead && !movement.IsEndingStage && kickFx?.ClientPlayerMotionActive != true);
            RecordOwnerMotion(state, before);
            // If an outage exceeded history, wait until the server catches up rather
            // than replaying a partial history as if no inputs had been lost.
            bool completeHistory = pending.Count == 0 || pending[0].tick == unchecked(acknowledgedTick + 1);
            bool predict = state.canPredict && completeHistory && !Blocked && !ApprovedLaunchActive && !ApprovedCartActive && movement.CanPredictNetworkMovement && GetComponent<NetworkBombFx>()?.ClientPlayerMotionActive != true;
            serverAllowsPrediction &= completeHistory;
            movement.SetPredictLocally(predict);
            if (predict) ReplayMovementHistory();
            kickFx?.RestoreClientKickPositions();
            kickFx?.RestoreRidingPosition();
            if (ownerAuthorityPresentation && (ownerMotionSamples.Count > 0 || ApprovedLaunchActive || ApprovedCartActive))
            {
                movement.Rigidbody.position = before;
                transform.position = new Vector3(before.x, before.y, transform.position.z);
            }
            RestoreApprovedLaunchPosition();
            kickFx?.RestorePausedBoatPosition(before);
            MotionDiagnosticProbe.Reconciliation(gameObject, before, acknowledgedTick, predict);
            MotionDiagnosticProbe.MovementReconciliation(gameObject, before, state.position, acknowledgedTick, predict);
        }

        void ReplayMovementHistory()
        {
            var kickFx = GetComponent<NetworkBombFx>();
            for (int i = 0; i < pending.Count; i++)
            {
                movementTick = pending[i].tick;
                int replayHeld = pending[i].held;
                if (kickFx?.AbilityPredictionLocksMovement == true) replayHeld &= ~15;
                kickFx?.PrepareClientMovementTick(movementTick, true, replayHeld);
                movement.RestorePredictedKickReference(kickFx != null ? kickFx.LastKickForTick(movementTick) : null);
                movement.SimulateNetworkMovementTick(replayHeld, replay: true);
            }
        }

        public override void OnStopServer()
        {
            serverInputs.Clear();
            lastServerInputAt = double.NegativeInfinity;
            serverStepBudget.Reset();
            sentSnapshot = false;
            if (setup != null) PlayerInputManager.Instance?.ClearSyntheticPlayer(setup.PlayerId);
            if (movement != null) movement.SetNetworkTickDriven(false);
            base.OnStopServer();
        }

        public override void OnStopClient()
        {
            ClearApprovedLaunchHistory();
            ClearApprovedCart();
            SetOwnerAuthorityPresentation(false);
            pending.Clear();
            if (!isServer && movement != null)
            {
                movement.SetPredictLocally(false); movement.SetNetworkTickDriven(false);
            }
            base.OnStopClient();
        }

        // Kicks stay authoritative; collision queries during replay never issue commands.
        public bool TryClientKickBomb(Bomb bomb, Vector2 dir, float tileSize, int obstacleMask) => false;
    }
}
