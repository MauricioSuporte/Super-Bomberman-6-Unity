using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StageAssets
{
    [DefaultExecutionOrder(10000)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class World3HallPortalSelectionController : MonoBehaviour
    {
        public const string SceneName = "Stage_World3Hall";
        private static string focusedStageSceneName;

        public static void FocusStageOnNextLoad(string sceneName)
        {
            focusedStageSceneName = sceneName;
        }

        [SerializeField] private World3HallPortal[] portals;
        [SerializeField] private SpriteRenderer cursor;
        [SerializeField] private SpriteRenderer exitCursor;
        [SerializeField] private Transform chipAnchor;
        [SerializeField] private AudioClip returnSfx;
        [SerializeField] private Text selectedStageLabel;
        [SerializeField] private StagePreIntroPlayersWalk portalWalk;
        [SerializeField] private World3HallStageSevenSequence stageSevenSequence;
        [SerializeField] private AudioClip confirmSfx;
        [SerializeField] private AudioClip cursorMoveSfx;
        [SerializeField] private AudioClip portalUnlockSfx;
        [SerializeField, Min(0.01f)] private float fadeDuration = 0.5f;

        private AudioSource audioSource;
        private WorldMapStageLabelStyle selectedStageLabelStyle;
        private int selectedIndex;
        private bool transitioning;
        private bool exitSelected;
        private bool selectionReady;
        private Vector3 exitCursorPosition;
        private bool ChipSelected => portals != null && selectedIndex == portals.Length;
        private bool ChipAvailable
        {
            get
            {
                return chipAnchor != null && StageUnlockProgress.IsUnlocked("Stage_3-8");
            }
        }
        private MovementController[] players;
        public bool PresentationBlocked { get; set; }

        public string SelectedStageSceneName => !selectionReady || exitSelected ? null :
            ChipSelected ? "Stage_3-8" : portals != null && selectedIndex >= 0 &&
            selectedIndex < portals.Length && portals[selectedIndex] != null
                ? portals[selectedIndex].DestinationScene : null;

        private bool TrySelectStage(string sceneName)
        {
            if (portals == null || !StageUnlockProgress.IsUnlocked(sceneName))
                return false;

            if (sceneName == "Stage_3-8" && ChipAvailable)
            {
                selectedIndex = portals.Length;
                return true;
            }

            for (int i = 0; i < portals.Length; i++)
            {
                if (portals[i] != null && portals[i].DestinationScene == sceneName)
                {
                    selectedIndex = i;
                    return true;
                }
            }
            return false;
        }

        private void SelectInitialStage(string worldMapStage)
        {
            if (!string.IsNullOrEmpty(worldMapStage) && TrySelectStage(worldMapStage))
                return;

            // Use saved unlocks, including portals awaiting their reveal animation.
            for (int stage = 1; stage <= 8; stage++)
            {
                string sceneName = $"Stage_3-{stage}";
                if (!StageUnlockProgress.IsCleared(sceneName) && TrySelectStage(sceneName))
                    return;
            }

            // Keep completed stages selectable when the entire world is cleared.
            for (int stage = 1; stage <= 8; stage++)
                if (TrySelectStage($"Stage_3-{stage}"))
                    return;
        }

        private void Awake()
        {
            PresentationBlocked = !BossRushSession.IsWorld3HallEncounter && World3HallChipAssemblyController.HasPendingReveal;
            if (exitCursor != null) exitCursorPosition = exitCursor.transform.position;
            string initialStage = focusedStageSceneName;
            focusedStageSceneName = null;
            if (portals != null && portals.Length > 0)
            {
                string pendingStage = World3HallChipAssemblyController.PendingRevealStage;
                foreach (var portal in portals)
                    if (portal != null)
                        portal.SetAvailable(!BossRushSession.IsWorld3HallEncounter && StageUnlockProgress.IsUnlocked(portal.DestinationScene) &&
                            (pendingStage == null || portal.UnlockedBeforeClear(pendingStage)));
            }

            if (!BossRushSession.IsWorld3HallEncounter)
                SelectInitialStage(initialStage);
            else
                transitioning = true;

            audioSource = GetComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            if (portalUnlockSfx == null)
                portalUnlockSfx = Resources.Load<AudioClip>("Sounds/Portal Unlock");
            if (cursor != null)
                cursor.enabled = false;
            if (exitCursor != null)
                exitCursor.enabled = false;
            if (selectedStageLabel != null)
            {
                selectedStageLabelStyle = selectedStageLabel.GetComponentInParent<WorldMapStageLabelStyle>();
                if (selectedStageLabelStyle != null)
                    selectedStageLabelStyle.gameObject.SetActive(false);
                else
                    selectedStageLabel.enabled = false;
            }
        }

        private IEnumerator Start()
        {
            if (!BossRushSession.IsWorld3HallEncounter)
                yield break;

            bool finalStage = BossRushSession.GetCurrentStageSceneName() == "Stage_3-8";
            if (stageSevenSequence == null || (finalStage ? !stageSevenSequence.CanPlayStageEight : !stageSevenSequence.CanPlay))
            {
                Debug.LogError("World3 Hall Boss Rush encounter is not configured.", this);
                yield break;
            }

            if (portals != null)
                foreach (var portal in portals)
                    if (portal != null)
                        portal.gameObject.SetActive(false);

            // Wait for spawning and fade-in, then start directly with the tile drop.
            yield return null;
            while (StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning)
                yield return null;

            stageSevenSequence.Play(finalStage);
        }

        private void LateUpdate()
        {
            KeepPlayersFacingUp();

            ApplyStageLabel(SelectedStageSceneName);
        }

        internal void ApplyStageLabel(string sceneName)
        {
            if (selectedStageLabel == null)
                return;

            if (string.IsNullOrEmpty(sceneName))
            {
                if (selectedStageLabelStyle != null)
                    selectedStageLabelStyle.gameObject.SetActive(false);
                else
                    selectedStageLabel.enabled = false;
                return;
            }

            string stage = sceneName.Replace("Stage_", "").Replace("-", " - ");
            LocalizedTmpFontFallback.Apply(selectedStageLabel);
            selectedStageLabel.text = GameTextDatabase.WorldMap.WorldPrefix + stage;
            selectedStageLabel.enabled = true;

            if (selectedStageLabelStyle != null)
            {
                selectedStageLabelStyle.gameObject.SetActive(true);
                selectedStageLabelStyle.ApplyStyle();
            }
        }

        private void KeepPlayersFacingUp()
        {
            if (transitioning)
                return;

            if (players == null || players.Length == 0)
                players = FrameObjectCache<MovementController>.Active();

            foreach (var player in players)
            {
                if (player == null || !player.gameObject.activeInHierarchy || player.isDead ||
                    !player.CompareTag("Player") || player.Direction != Vector2.zero)
                    continue;

                // Intro controllers can be disabled while their sprites are visible.
                // Preserve hidden entrance/fade states instead of revealing them early.
                bool visible = false;
                foreach (var sprite in player.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (sprite.enabled && sprite.gameObject.activeInHierarchy)
                    {
                        visible = true;
                        break;
                    }
                }
                if (visible)
                    player.ForceMountedUpExclusive();
            }
        }

        private void Update()
        {
            if (PresentationBlocked || transitioning || GamePauseController.IsPaused || portals == null || portals.Length == 0)
                return;

            var intro = StageIntroTransition.Instance;
            if (intro != null && intro.IntroRunning)
                return;

            if (!selectionReady)
            {
                selectionReady = true;
                RefreshCursor();
                // Ignore the key that completed the intro in this frame.
                return;
            }

            var input = PlayerInputManager.Instance;
            if (input == null)
                return;

            if (input.GetDown(1, PlayerAction.ActionB))
            {
                ReturnToWorldMap();
                return;
            }

            bool previousExitSelected = exitSelected;
            int previousIndex = selectedIndex;
            Vector2 direction = Vector2.zero;
            if (input.GetDown(1, PlayerAction.MoveDown)) direction = Vector2.down;
            else if (input.GetDown(1, PlayerAction.MoveUp)) direction = Vector2.up;
            else if (input.GetDown(1, PlayerAction.MoveLeft)) direction = Vector2.left;
            else if (input.GetDown(1, PlayerAction.MoveRight)) direction = Vector2.right;
            if (direction != Vector2.zero)
                MoveSelection(direction);

            if ((selectedIndex != previousIndex || exitSelected != previousExitSelected) && cursorMoveSfx != null)
                GameAudioSettings.PlaySfx(audioSource, cursorMoveSfx);

            RefreshCursor();

            if (input.GetDown(1, PlayerAction.ActionA) || input.GetDown(1, PlayerAction.Start))
            {
                if (exitSelected)
                    ReturnToWorldMap();
                else
                    ConfirmSelection();
            }
        }

        // Clockwise portals around the central chip. Explicit neighbors keep
        // navigation stable when the large chip selection overlaps their rows.
        private static int Neighbor(int stage, Vector2 direction)
        {
            if (direction == Vector2.left)
                return stage switch { 1 => 6, 2 => 1, 3 => 2, 4 => 7, 5 => 8, 6 => 8, 7 => 3, 8 => 1, _ => 1 };
            if (direction == Vector2.right)
                return stage switch { 1 => 8, 2 => 8, 3 => 7, 4 => 5, 5 => 6, 6 => 1, 7 => 4, 8 => 6, _ => 6 };
            if (direction == Vector2.up)
                return stage switch { 1 => 2, 2 => 3, 3 => 0, 4 => 0, 5 => 4, 6 => 5, 7 => 0, 8 => 7, _ => 8 };
            return stage switch { 1 => 0, 2 => 1, 3 => 2, 4 => 5, 5 => 6, 6 => 0, 7 => 8, 8 => 0, _ => 7 };
        }

        private static int SequentialNeighbor(int stage, Vector2 direction)
        {
            // Horizontal navigation follows the upper portal between 3-3 and 3-4.
            if (direction == Vector2.right)
                return stage switch { 3 => 7, 7 => 4, 6 => 0, _ => stage + 1 };
            if (direction == Vector2.left)
                return stage switch { 4 => 7, 7 => 3, 0 => 6, _ => stage - 1 };
            int step = direction == Vector2.up ? 1 : -1;
            // Exit is zero; the seven stage choices wrap around it.
            return (stage + step + 8) % 8;
        }

        private void MoveSelection(Vector2 direction)
        {
            int current = exitSelected ? 0 : ChipSelected ? 8 :
                int.Parse(portals[selectedIndex].DestinationScene.Substring("Stage_3-".Length));
            if (exitSelected && (direction == Vector2.left || direction == Vector2.right))
            {
                int destination = direction == Vector2.left ? 1 : 6;
                for (; destination >= 1; destination--)
                {
                    for (int i = 0; i < portals.Length; i++)
                        if (portals[i] != null && portals[i].Available && portals[i].DestinationScene == $"Stage_3-{destination}")
                        {
                            exitSelected = false;
                            selectedIndex = i;
                            return;
                        }
                    if (direction == Vector2.left) break;
                }
                return;
            }
            int next = current;
            bool chipAvailable = ChipAvailable;
            // Skip unavailable stages in the same direction without selecting
            // a locked portal or getting stuck in a cycle.
            for (int attempt = 0; attempt < 9; attempt++)
            {
                next = chipAvailable ? Neighbor(next, direction) : SequentialNeighbor(next, direction);
                if (next == current) return;
                if (next == 0 && exitCursor != null)
                {
                    exitSelected = true;
                    return;
                }
                if (next == 8 && chipAvailable)
                {
                    exitSelected = false;
                    selectedIndex = portals.Length;
                    return;
                }
                for (int i = 0; i < portals.Length; i++)
                    if (portals[i] != null && portals[i].Available && portals[i].DestinationScene == $"Stage_3-{next}")
                    {
                        exitSelected = false;
                        selectedIndex = i;
                        return;
                    }
            }
        }

        private void RefreshCursor()
        {
            if (exitCursor != null)
            {
                exitCursor.transform.position = ChipSelected && !exitSelected ? chipAnchor.position : exitCursorPosition;
                exitCursor.enabled = selectionReady && (exitSelected || ChipSelected);
                var animator = exitCursor.GetComponent<World3HallExitCursorAnimator>();
                if (animator != null)
                    animator.SetSelectionSize(ChipSelected && !exitSelected ? new Vector2(80f, 80f) : new Vector2(64f, 32f));
            }
            if (exitSelected || ChipSelected)
            {
                if (cursor != null)
                    cursor.enabled = false;
                return;
            }

            if (cursor == null || portals[selectedIndex] == null)
                return;

            cursor.transform.position = portals[selectedIndex].transform.position;
            cursor.enabled = true;
        }

        private void ReturnToWorldMap()
        {
            if (transitioning)
                return;

            transitioning = true;
            if (returnSfx != null)
                GameAudioSettings.PlaySfx(audioSource, returnSfx);
            StartCoroutine(ReturnToWorldMapRoutine());
        }

        private IEnumerator ReturnToWorldMapRoutine()
        {
            if (StageIntroTransition.Instance != null)
                StageIntroTransition.Instance.StartFadeOut(fadeDuration);
            yield return new WaitForSecondsRealtime(fadeDuration);
            if (GameMusicController.Instance != null)
                GameMusicController.Instance.StopMusic();
            if (!Assets.Scripts.Netcode.BombermanNetworkManager.RouteCoopScene("WorldMap"))
                SceneManager.LoadSceneAsync("WorldMap");
        }

        private void ConfirmSelection()
        {
            if (ChipSelected)
            {
                if (!ChipAvailable || stageSevenSequence == null || !stageSevenSequence.CanPlayStageEight)
                    return;
                BeginHallBattle(true);
                return;
            }
            var portal = portals[selectedIndex];
            if (portal == null || !portal.Available)
                return;

            if (portal.DestinationScene == "Stage_3-7")
            {
                if (stageSevenSequence == null || !stageSevenSequence.CanPlay)
                {
                    Debug.LogError("World3 Hall stage 3-7 sequence is not configured.", this);
                    return;
                }

                BeginHallBattle(false);
                return;
            }

            if (portalWalk == null)
                return;

            int destinationIndex = portal.DestinationBuildIndex;
            if (destinationIndex < 0 || !Application.CanStreamedLevelBeLoaded(destinationIndex))
            {
                Debug.LogError($"Portal destination for '{portal.name}' is unavailable.", portal);
                return;
            }

            transitioning = true;
            if (confirmSfx != null)
                GameAudioSettings.PlaySfx(audioSource, confirmSfx);

            foreach (var movement in FrameObjectCache<MovementController>.Active())
            {
                if (movement.CompareTag("Player") && !movement.isDead)
                    PlayerPersistentStats.StageCaptureFromRuntime(movement, movement.GetComponent<BombController>());
            }

            PlayerPersistentStats.CommitStage();
            StartCoroutine(EnterSelectedPortal(portal.transform.position, destinationIndex));
        }

#if SB6_PORTMASTER_FPS
        internal bool TryBenchmarkDuel(bool finalStage)
        {
            if (transitioning || !stageSevenSequence ||
                !(finalStage ? stageSevenSequence.CanPlayStageEight : stageSevenSequence.CanPlay))
                return false;
            BeginHallBattle(finalStage);
            return true;
        }
#endif

        private void BeginHallBattle(bool finalStage)
        {
            transitioning = true;
            selectionReady = false;
            if (confirmSfx != null) GameAudioSettings.PlaySfx(audioSource, confirmSfx);
            if (cursor != null) cursor.gameObject.SetActive(false);
            if (exitCursor != null) exitCursor.gameObject.SetActive(false);
            if (selectedStageLabelStyle != null) selectedStageLabelStyle.gameObject.SetActive(false);
            else if (selectedStageLabel != null) selectedStageLabel.enabled = false;
            StartCoroutine(EnterStageSeven(finalStage));
        }

        private IEnumerator EnterStageSeven(bool finalStage)
        {
            StartCoroutine(PlayPortalClosingSounds());
            var hidingPortals = new System.Collections.Generic.List<Coroutine>();
            foreach (var portal in portals)
                if (portal != null && portal.Available)
                    hidingPortals.Add(StartCoroutine(portal.Reveal(null, reverse: true)));
            foreach (var hiding in hidingPortals)
                yield return hiding;
            foreach (var portal in portals)
                if (portal != null)
                    portal.gameObject.SetActive(false);
            stageSevenSequence.Play(finalStage);
        }

        private IEnumerator PlayPortalClosingSounds()
        {
            if (portalUnlockSfx == null)
                yield break;
            if (portalUnlockSfx.loadState == AudioDataLoadState.Unloaded)
                portalUnlockSfx.LoadAudioData();
            while (portalUnlockSfx.loadState == AudioDataLoadState.Loading)
                yield return null;

            for (int i = 0; i < 3; i++)
            {
                var soundObject = new GameObject("Portal closing audio");
                soundObject.transform.SetParent(transform, false);
                var source = soundObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.pitch = portalUnlockSfx.length / World3HallPortal.RevealDuration;
                GameAudioSettings.PlaySfxClip(source, portalUnlockSfx);
                Destroy(soundObject, World3HallPortal.RevealDuration + 0.1f);
                if (i < 2)
                    yield return new WaitForSeconds(Random.Range(0.06f, 0.12f));
            }
        }

        public IEnumerator RevealUnlockedPortals()
        {
            if (portals == null)
                yield break;
            for (int i = 0; i < portals.Length; i++)
            {
                var portal = portals[i];
                if (portal == null || portal.Available || !StageUnlockProgress.IsUnlocked(portal.DestinationScene))
                    continue;
                yield return portal.Reveal(portalUnlockSfx);
            }
            RefreshCursor();
        }

        private IEnumerator EnterSelectedPortal(Vector2 portalCenter, int destinationIndex)
        {
            yield return portalWalk.PlayPortalEntry(portalCenter);

            if (cursor != null)
                cursor.enabled = false;

            if (StageIntroTransition.Instance != null)
                StageIntroTransition.Instance.StartFadeOut(fadeDuration);

            yield return new WaitForSecondsRealtime(fadeDuration);

            if (GameMusicController.Instance != null)
                GameMusicController.Instance.StopMusic();

            StagePreIntroPlayersWalk.SkipOnNextLoad();
            if (!Assets.Scripts.Netcode.BombermanNetworkManager.RouteCoopScene(destinationIndex))
                SceneManager.LoadSceneAsync(destinationIndex);
        }
    }
}
