using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public partial class BomberSkinSelectMenu : MonoBehaviour
{

    [Header("Auto Fix Layout")]
    [SerializeField] bool forceRootPanelStretchToParent = false;
    [SerializeField] bool forceBackgroundStretchToRootPanel = false;

    [Header("UI")]
    [SerializeField] GameObject root;
    [SerializeField] Image backgroundImage;

    [Header("Fade")]
    [SerializeField] Image fadeImage;
    [SerializeField] float fadeDuration = 1f;
    [SerializeField] float fadeOutOnConfirmDuration = 2f;

    [Header("Embedded Flow")]
    [SerializeField] bool useFadeTransitions = true;
    [SerializeField] bool manageSelectMusic = true;
    [SerializeField] bool useBattleModeComAssignment;

    [Header("Grid")]
    [SerializeField] Transform gridRoot;
    [SerializeField] Image skinItemPrefab;
    [SerializeField] int columns = 4;
    [SerializeField] Vector2 cellSize = new(120f, 120f);
    [SerializeField] Vector2 spacing = new(16f, 16f);
    [SerializeField, Min(0.1f)] float skinSpriteScaleMultiplier = 2f;
    [SerializeField] Color lockedTint = new(1f, 1f, 1f, 0.35f);
    [SerializeField] Color normalTint = Color.white;
    [SerializeField] Color selectedTint = Color.white;

    [Header("Input Timing")]
    [SerializeField, Min(0.01f)] float directionalRepeatInitialDelay = 0.22f;
    [SerializeField, Min(0.01f)] float directionalRepeatInterval = 0.12f;

    [Header("Cursor Prefab (RectTransform)")]
    [SerializeField] RectTransform skinCursorPrefab;

    [Header("Cursor Per Player")]
    [SerializeField] bool staggerCursorStartByPlayer = true;

    [Tooltip("Optional: override cursor sprite per player (index 0 = P1, ..., 5 = P6).")]
    [SerializeField] Sprite[] cursorSpriteByPlayer = new Sprite[GameSession.MaxPlayerId];
    [SerializeField] Vector2 cursorPadding = new(18f, 18f);
    [SerializeField] Vector2 cursorSizeMultiplier = new(0.9f, 0.9f);

    [Header("Background Sprite")]
    // Generated in Awake ("CHARACTER SELECT" in the current language); OpenModeSelection replaces it with the caller's theme.
    Sprite[] backgroundSprites;
    readonly Assets.Scripts.MenuBackgrounds.MenuBackgroundFrames characterSelectFrames = new();
    [SerializeField] float backgroundSwapInterval = 2f;
    [SerializeField] bool backgroundSwapLoop = true;

    int _backgroundSpriteIndex;
    float _backgroundSwapTimer;

    [Header("Resources")]
    [SerializeField] int idleFrameIndex = 2;

    [Header("Preview Animations")]
    [SerializeField] float downFrameTime = 0.22f;
    [SerializeField] float endStageFrameTime = 0.1f;
    [SerializeField, Min(0.01f)] float ladyBomberEndStageSpeedMultiplier = 1.5f;
    [SerializeField] int[] downFrames = new[] { 1, 0, 1, 2, 3, 4, 3, 2 };

    [Header("EndStage Offset + Stop")]
    [SerializeField] float endStageYOffset = 10f;
    [SerializeField] int endStageLoopsToStop = 1;

    [Header("Music")]
    [SerializeField] AudioClip selectMusic;
    [SerializeField] AudioClip selectMusicLoop;
    [SerializeField, Range(0f, 1f)] float selectMusicVolume = 1f;
    [SerializeField] bool loopSelectMusic = true;

    [Header("SFX")]
    [SerializeField] AudioClip moveCursorSfx;
    [SerializeField, Range(0f, 1f)] float moveCursorSfxVolume = 1f;
    [SerializeField] AudioClip confirmSfx;
    [SerializeField, Range(0f, 1f)] float confirmSfxVolume = 1f;
    [SerializeField] AudioClip lockedConfirmSfx;
    [SerializeField, Range(0f, 1f)] float lockedConfirmSfxVolume = 1f;

    [Header("SFX (Return)")]
    [FormerlySerializedAs("backToTitleSfx")]
    [SerializeField] AudioClip returnSfx;
    [FormerlySerializedAs("backToTitleSfxVolume")]
    [SerializeField, Range(0f, 1f)] float returnSfxVolume = 1f;

    [Header("Reference Frame (SafeFrame4x3)")]
    [SerializeField] RectTransform referenceRect;

    [Header("Layout Root")]
    [SerializeField] RectTransform rootPanel;

    [Header("Dynamic Scale (Pixel Perfect SNES)")]
    [SerializeField] bool dynamicScale = true;
    [SerializeField] int referenceWidth = 256;
    [SerializeField] int referenceHeight = 224;
    [SerializeField] bool useIntegerUpscale = true;
    [SerializeField, Min(1)] int designUpscale = 4;
    [SerializeField, Min(0.01f)] float extraScaleMultiplier = 1f;
    [SerializeField, Min(0.01f)] float minScale = 0.5f;
    [SerializeField, Min(0.01f)] float maxScale = 10f;

    [Header("Grid Position")]
    [SerializeField] Vector2 gridBaseAnchoredPos = new(0f, -10f);

    [Header("Unlock Hint Message UI")]
    [SerializeField] TextMeshProUGUI unlockHintText;
    [SerializeField] int unlockHintFontSize = 26;
    [SerializeField] float unlockHintBottomMargin = 18f;

    [Header("Unlock Hint Message Rect")]
    [SerializeField] float unlockHintWidth = 220f;
    [SerializeField] float unlockHintHeight = 48f;
    [SerializeField] float unlockHintMinHeight = 32f;

    [Header("Unlock Hint Message TMP")]
    [SerializeField] TMP_FontAsset unlockHintFontAsset;
    [SerializeField] Material unlockHintFontMaterialPreset;
    [SerializeField] bool forceUnlockHintBold = true;

    [Header("Unlock Hint Message Colors")]
    [SerializeField] Color unlockHintFaceColor = new Color32(231, 63, 48, 255);
    [SerializeField] Color unlockHintOutlineColor = Color.black;

    [Header("Unlock Hint Message TMP Outline")]
    [SerializeField] bool useUnlockHintOutline = true;
    [SerializeField, Range(0f, 1f)] float unlockHintOutlineWidth = 0.35f;
    [SerializeField, Range(0f, 1f)] float unlockHintOutlineSoftness = 0f;

    [Header("Unlock Hint Message TMP Face")]
    [SerializeField, Range(-1f, 1f)] float unlockHintFaceDilate = 0.2f;
    [SerializeField, Range(0f, 1f)] float unlockHintFaceSoftness = 0f;

    [Header("Unlock Hint Message TMP Underlay")]
    [SerializeField] bool enableUnlockHintUnderlay = true;
    [SerializeField] Color unlockHintUnderlayColor = new Color(0f, 0f, 0f, 1f);
    [SerializeField, Range(-1f, 1f)] float unlockHintUnderlayDilate = 0.1f;
    [SerializeField, Range(0f, 1f)] float unlockHintUnderlaySoftness = 0f;
    [SerializeField, Range(-2f, 2f)] float unlockHintUnderlayOffsetX = 0.25f;
    [SerializeField, Range(-2f, 2f)] float unlockHintUnderlayOffsetY = -0.25f;

    [Header("Unlock Hint Position")]
    [SerializeField, Range(0f, 0.25f)] float unlockHintBottomPercentOfReferenceHeight = 0.040179f;

    [Header("Selected Skins List")]
    [SerializeField] RectTransform selectedSkinsListRoot;
    [SerializeField] Vector2 selectedSkinsListBaseAnchoredPos = new(0f, 74f);
    [SerializeField] float selectedSkinEntryBaseSpacing = 12f;
    [Tooltip("Spacing used by the selected skins list when more than four players/cursors are visible. Negative values overlap entries so large player counts can fit inside the 4x3 safe frame.")]
    [SerializeField] float selectedSkinEntryCompactSpacing = -20f;
    const float selectedSkinSpriteYOffset = -8f;
    [SerializeField, Range(0.1f, 1f)] float selectedSkinsListSafeFrameWidthRatio = 0.96f;
    [SerializeField] float selectedSkinCurrentCursorAlpha = 0.45f;
    [SerializeField] float selectedSkinPendingCursorAlpha = 0.25f;
    [SerializeField] float selectedSkinPreviewAlpha = 0.55f;


    float _currentUiScale = 1f;
    int _currentBaseScaleInt = 1;

    int _lastScreenW = -1;
    int _lastScreenH = -1;
    Rect _lastRefPixelRect;
    Rect _lastCameraRect;

    Vector2 _baseCellSize;
    Vector2 _baseSpacing;
    Vector2 _baseCursorPadding;
    float _baseEndStageYOffset;
    bool _baseValuesCaptured;

    Coroutine fadeInCoroutine;
    public bool ReturnToTitleRequested { get; private set; }
    public bool ResumeBattleModeSelectionFromSavedSkins { get; set; }

    RectTransform unlockHintRect;
    Material unlockHintRuntimeMaterial;
    string _lastUnlockHintMessage = string.Empty;

    [Header("Characters (menu order)")]
    [SerializeField]
    List<BomberCharacter> selectableCharacters = new()
    {
        BomberCharacter.Bomberman,
        BomberCharacter.LadyBomber,
        BomberCharacter.TinyBomber
    };

    [Header("Palettes (L/R order)")]
    [SerializeField]
    List<BomberSkin> selectableSkins = new(BomberSkinResourceCatalog.BombermanSkins);

    [SerializeField] AudioClip changePaletteSfx;
    [SerializeField, Range(0f, 1f)] float changePaletteSfxVolume = 1f;

    // Sprite sheets are loaded only when a character/skin becomes visible.
    // This keeps opening time independent from the total number of registered skins.
    readonly HashSet<(BomberCharacter, BomberSkin)> fullPreviewSheets = new();
    readonly Dictionary<(BomberCharacter, BomberSkin), Sprite> idleCache = new();
    readonly Dictionary<(BomberCharacter, BomberSkin), Dictionary<int, Sprite>> sheetFrameCache = new();
    readonly Dictionary<(BomberCharacter, BomberSkin), bool> generatedSkinAvailabilityCache = new();
    readonly Dictionary<BomberCharacter, List<int>> randomSkinCandidateIndexCache = new();
    readonly HashSet<BomberCharacter> warmedRandomSkinCandidateCharacters = new();

    readonly List<RectTransform> slotRoots = new();
    readonly List<Image> slotImages = new();

    AudioClip previousClip;
    float previousVolume;
    bool previousLoop;
    bool capturedPreviousMusic;

    float downTimer;
    int downFrameIdx;

    sealed class EndStageState
    {
        public int slotIndex;
        public BomberCharacter character;
        public BomberSkin skin;
        public float timer;
        public int frameIdx;
        public int loopsDone;
        public bool stopped;
        public Vector2 baseAnchoredPos;
        public bool baseCaptured;
    }

    readonly Dictionary<int, EndStageState> endStageBySlot = new();

    int overlapZTick;

    int[] selectedBySlot;

    sealed class PlayerCursorState
    {
        public int playerId;
        public int inputPlayerId;
        public int index;
        public bool confirmed;
        public BomberCharacter selectedCharacter;
        public BomberSkin selected;
        public int selectedPaletteIndex;
        public int selectedIndex = -1;
        public bool battleComCursor;
        public RectTransform cursorRt;
        public BomberPortraitSelectionCursor portraitCursor;
        public float endStageTimer;
        public int endStageFrameIdx;
        public int endStageLoopsDone;
        public bool endStageStopped;
    }

    sealed class SelectedSkinStatusVisual
    {
        public RectTransform root;
        public Image cursorImage;
        public Image image;
    }

    readonly List<PlayerCursorState> players = new();
    readonly List<SelectedSkinStatusVisual> selectedStatusVisuals = new();
    readonly List<int> configuredPlayerIds = new(GameSession.MaxPlayerId);
    readonly List<int> battleSkinTargetPlayerIds = new(GameSession.MaxPlayerId);
    readonly List<int> battleComQueue = new(GameSession.MaxPlayerId);
    readonly bool[,] previousDirectionalHeld = new bool[GameSession.MaxPlayerId + 1, 4];
    readonly float[,] nextDirectionalRepeatTime = new float[GameSession.MaxPlayerId + 1, 4];
    readonly bool[] battleBackReleaseRequired = new bool[GameSession.MaxPlayerId + 1];
    readonly Dictionary<int, List<PlayerCursorState>> battleConfirmedByInput = new();
    int nextBattleComQueueIndex;
    Coroutine randomCandidateWarmupCoroutine;

    bool menuActive;
    int SelectableSlotCount => selectableCharacters != null ? selectableCharacters.Count : 0;
    // Two rows at most: a third one would reach the preview above the grid.
    int VisibleColumnCount => Mathf.Clamp(Mathf.Max(columns, (SelectableSlotCount + 1) / 2), 1, Mathf.Max(1, SelectableSlotCount));

    public static string PendingModeScene { get; set; }
    public static BomberSkinSelectMenu Embedded { get; private set; }

    // The character under the cursor of a player, or the one already chosen.
    public bool TryGetChoice(int playerId, out BomberCharacter character)
    {
        foreach (var player in players)
        {
            if (player.playerId != playerId) continue;
            int slot = player.confirmed ? player.selectedIndex : player.index;
            if (slot < 0 || slot >= SelectableSlotCount) break;
            character = GetCharacterAtSlot(slot);
            return true;
        }
        character = BomberCharacter.Bomberman;
        return false;
    }

    public static IEnumerator OpenModeSelection(string scene, RectTransform frame, Image fade, Sprite[] backgrounds,
        System.Action startMusic, System.Action selectionReady)
    {
        bool requested = PendingModeScene == scene;
        PendingModeScene = null;
        if (Assets.Scripts.Netcode.BombermanNetworkManager.IsMenuObserver)
        {
            while (true)
            {
                string view = Assets.Scripts.Netcode.BombermanNetworkManager.FlowView;
                if (view == SelectionView(scene)) break;
                if (!string.IsNullOrEmpty(view) && view.Contains("\"modeScene\":\"" + scene + "\"")) yield break;
                yield return null;
            }
        }
        else if (!requested) yield break;

        var panel = Instantiate(Resources.Load<GameObject>("ModeSkinSelect"), frame, false).GetComponent<BomberSkinSelectMenu>();
        Embedded = panel;
        panel.referenceRect = frame;
        if (fade != null) fade.gameObject.SetActive(false);
        panel.useFadeTransitions = false;
        panel.fadeImage = fade;
        panel.backgroundSprites = backgrounds;
        panel.ApplyCurrentBackgroundSprite();
        startMusic();
        yield return panel.SelectSkinRoutineWhenReady(selectionReady);
        if (!Assets.Scripts.Netcode.BombermanNetworkManager.IsMenuObserver)
        {
            if (panel.ReturnToTitleRequested)
            {
                TitleScreenSkip.SkipNextIntro = true;
                if (!Assets.Scripts.Netcode.BombermanNetworkManager.RouteOnlineMenuScene("TitleScreen"))
                    UnityEngine.SceneManagement.SceneManager.LoadScene("TitleScreen");
            }
            else
            {
                var ids = new System.Collections.Generic.List<int>();
                GameSession.Instance?.GetActivePlayerIds(ids);
                if (ids.Count == 0) ids.Add(GameSession.MinPlayerId);
                foreach (int id in ids)
                {
                    PlayerPersistentStats.Get(id).Character = panel.GetSelectedCharacter(id);
                    PlayerPersistentStats.Get(id).Skin = panel.GetSelectedSkin(id);
                    PlayerPersistentStats.SaveSelectedSkin(id);
                    PlayerBomberSkinController.PrefetchSheet(panel.GetSelectedCharacter(id), panel.GetSelectedSkin(id));
                }
                if (Assets.Scripts.Netcode.NetSync.IsOnline)
                    PlayerPersistentStats.ApplyOnlineSelections(SaveSystem.BattleConfigurationData);
            }
        }
        Assets.Scripts.Netcode.BombermanNetworkManager.EndEmbeddedSelectionInput();
        Embedded = null;
        Destroy(panel.gameObject);
    }

    public static string SelectionView(string scene) => "{\"selectSkins\":\"" + scene + "\"}";

    void Awake()
    {
        if (changePaletteSfx == null)
            changePaletteSfx = Resources.Load<AudioClip>("Sounds/Skin/change");

        if (root == null)
            root = gameObject;

        CaptureBaseValuesIfNeeded();
        ApplyAutoFixesIfEnabled();
        EnsureSelectableCharacters();
        ResetRandomSkinCandidateCache();
        StartRandomSkinCandidateWarmup();

        // Battle Mode and Achievements keep the grey Battle Mode look; the standalone skin select screen is green.
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        backgroundSprites = characterSelectFrames.CharacterSelect(sceneName == "BattleModeMenu" || sceneName == "Achievements"
            ? Assets.Scripts.MenuBackgrounds.MenuBackgroundStyle.BattleMode
            : Assets.Scripts.MenuBackgrounds.MenuBackgroundStyle.SkinSelect);
        ApplyCurrentBackgroundSprite();

        BuildGrid();
        ApplyDynamicScaleIfNeeded(true);
        EnsureUnlockHintText();

        // Battle Mode reopens the shared root before skin selection starts.
        // Keep the entire grid (including its frame images) hidden until then.
        if (gridRoot != null)
            gridRoot.gameObject.SetActive(false);

        if (root != null)
            root.SetActive(false);
    }

    void OnDestroy()
    {
        if (unlockHintRuntimeMaterial != null)
            Destroy(unlockHintRuntimeMaterial);

    }

    void Update()
    {
        if (!menuActive)
            return;

        ApplyDynamicScaleIfNeeded(false);

        TickBackgroundSpriteSwap();
        TickDownClock();
        TickEndStageClocks();
        UpdateSlotVisuals();
        UpdateUnlockHint();

    }

    void LateUpdate()
    {
        if (!menuActive)
            return;

        UpdateAllCursorsToSelected();
        CycleOverlappedCursors();
        UpdateSelectedSkinsListVisuals();

    }

    public void Hide()
    {
        menuActive = false;

        if (randomCandidateWarmupCoroutine != null)
        {
            StopCoroutine(randomCandidateWarmupCoroutine);
            randomCandidateWarmupCoroutine = null;
        }

        HideUnlockHintImmediate();

        RestoreAllSlotPositions();
        endStageBySlot.Clear();
        battleConfirmedByInput.Clear();
        battleSkinTargetPlayerIds.Clear();
        battleComQueue.Clear();
        nextBattleComQueueIndex = 0;

        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].cursorRt != null)
                Destroy(players[i].cursorRt.gameObject);
        }

        players.Clear();
        ClearSelectedSkinsListVisuals();

        if (gridRoot != null)
            gridRoot.gameObject.SetActive(false);

        if (root != null) root.SetActive(false);
        else gameObject.SetActive(false);
    }

    public IEnumerator SelectSkinRoutine() => SelectSkinRoutineWhenReady(null);

    IEnumerator SelectSkinRoutineWhenReady(System.Action selectionReady)
    {
        appliedOnlineCharacterJson = null;
        bool resumeFromSavedSkins = ResumeBattleModeSelectionFromSavedSkins;
        ResumeBattleModeSelectionFromSavedSkins = false;

        CanvasGroup temporaryHiddenCanvasGroup = null;
        float previousCanvasGroupAlpha = 1f;
        bool shouldRestoreCanvasGroupAlpha = false;

        if (root == null)
            root = gameObject;

        if ((resumeFromSavedSkins || selectionReady != null) && root != null)
        {
            temporaryHiddenCanvasGroup = root.GetComponent<CanvasGroup>();
            if (temporaryHiddenCanvasGroup == null)
                temporaryHiddenCanvasGroup = root.AddComponent<CanvasGroup>();

            previousCanvasGroupAlpha = temporaryHiddenCanvasGroup.alpha;
            temporaryHiddenCanvasGroup.alpha = 0f;
            shouldRestoreCanvasGroupAlpha = true;
        }

        root.transform.SetAsLastSibling();
        root.SetActive(true);

        ApplyAutoFixesIfEnabled();
        ApplyDynamicScaleIfNeeded(true);
        EnsureUnlockHintText();
        HideUnlockHintImmediate();

        if (gridRoot != null)
            gridRoot.gameObject.SetActive(true);

        if (useFadeTransitions && fadeImage != null)
        {
            fadeImage.gameObject.SetActive(true);
            fadeImage.transform.SetAsLastSibling();

            if (resumeFromSavedSkins)
            {
                SetFadeAlpha(0f);
                fadeImage.gameObject.SetActive(false);
            }
            else
            {
                SetFadeAlpha(1f);
            }
        }

        ResetBackgroundSpriteSwap();
        ApplyCurrentBackgroundSprite();

        EnsureSelectableCharacters();
        StartRandomSkinCandidateWarmup();

        if (slotImages.Count != SelectableSlotCount)
            BuildGrid();

        PlayerPersistentStats.EnsureSessionBooted();

        ReturnToTitleRequested = false;

        downTimer = 0f;
        downFrameIdx = 0;

        overlapZTick = 0;

        RestoreAllSlotPositions();
        endStageBySlot.Clear();

        selectedBySlot = new int[SelectableSlotCount];
        for (int i = 0; i < selectedBySlot.Length; i++)
            selectedBySlot[i] = 0;

        StartRandomSkinCandidateWarmup();

        if (manageSelectMusic)
            StartSelectMusic();

        var input = PlayerInputManager.Instance;

        if (useBattleModeComAssignment)
            PopulateBattleModeSkinSelectionIds(configuredPlayerIds);
        else
            PopulateConfiguredPlayerIds(configuredPlayerIds);

        ApplyDynamicScaleIfNeeded(true);

#if !UNITY_SERVER
        Canvas.ForceUpdateCanvases();
#endif
        if (gridRoot is RectTransform gridRtBefore)
            LayoutRebuilder.ForceRebuildLayoutImmediate(gridRtBefore);
#if !UNITY_SERVER
        Canvas.ForceUpdateCanvases();
#endif

        BuildPlayerCursors(configuredPlayerIds);
        RebuildSelectedSkinsListVisuals();

        if (!resumeFromSavedSkins)
        {
            for (int i = 0; i < configuredPlayerIds.Count; i++)
            {
                int p = configuredPlayerIds[i];
                while (input != null &&
                       (Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, p, PlayerAction.ActionA) ||
                        Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, p, PlayerAction.ActionB) ||
                        Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, p, PlayerAction.Start) ||
                        Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, p, PlayerAction.MoveLeft) ||
                        Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, p, PlayerAction.MoveRight) ||
                        Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, p, PlayerAction.MoveUp) ||
                        Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, p, PlayerAction.MoveDown)))
                {
                    yield return null;
                }
            }
        }

        for (int i = 0; i < players.Count; i++)
            InitializeCursorSelection(players[i]);

        if (resumeFromSavedSkins && !Assets.Scripts.Netcode.BombermanNetworkManager.InConfiguration)
            PreconfirmBattleModeSelectionFromSavedSkins();

        UpdateSlotVisuals();
        ApplyFinalEndStageVisualsImmediate();
        UpdateUnlockHint();

#if !UNITY_SERVER
        Canvas.ForceUpdateCanvases();
#endif
        if (gridRoot is RectTransform gridRtAfter)
            LayoutRebuilder.ForceRebuildLayoutImmediate(gridRtAfter);
#if !UNITY_SERVER
        Canvas.ForceUpdateCanvases();
#endif

        UpdateSlotVisuals();
        ApplyFinalEndStageVisualsImmediate();
        UpdateAllCursorsToSelected();
        CycleOverlappedCursors();

#if !UNITY_SERVER
        Canvas.ForceUpdateCanvases();
#endif

        selectionReady?.Invoke();
        if (shouldRestoreCanvasGroupAlpha && temporaryHiddenCanvasGroup != null)
            temporaryHiddenCanvasGroup.alpha = previousCanvasGroupAlpha;

        menuActive = true;
        ResetDirectionalRepeatState();

        if (useFadeTransitions && fadeInCoroutine != null)
            StopCoroutine(fadeInCoroutine);

        if (useFadeTransitions && !resumeFromSavedSkins)
            fadeInCoroutine = StartCoroutine(FadeInRoutine());
        else if (fadeImage != null)
        {
            SetFadeAlpha(0f);
            fadeImage.gameObject.SetActive(false);
        }

        yield return null;

        bool done = false;
        while (!done)
        {
            if (Assets.Scripts.Netcode.BombermanNetworkManager.InCharacterConfiguration && !Assets.Scripts.Netcode.NetSync.IsServer)
            {
                ApplyOnlineCursorView();
                if (Embedded == this && Assets.Scripts.Netcode.BombermanNetworkManager.FlowView != SelectionView(gameObject.scene.name))
                    done = true;
                var onlineView = BattleModeMenu.ReadOnlineView();
                if (Assets.Scripts.Netcode.BombermanNetworkManager.InConfiguration && onlineView != null && !onlineView.characters) done = true;
                yield return null;
                continue;
            }

            bool anyReturnToTitle = false;

            if (useBattleModeComAssignment && HandleCompletedBattleModeBackInputs(input))
            {
                PlaySfx(returnSfx, returnSfxVolume);
                UpdateSlotVisuals();
                UpdateSelectedSkinsListVisuals();
                UpdateUnlockHint();
                yield return null;
                continue;
            }

            PlayerCursorState ps = GetActiveSelectionCursor();

            if (ps == null)
            {
                if (AllPlayersConfirmed())
                {
                    fadeDuration = fadeOutOnConfirmDuration;
                    done = true;
                }

                yield return null;
                continue;
            }

            int pid = GetCursorInputPlayerId(ps);

            bool upDown = DirectionalPressed(input, pid, PlayerAction.MoveUp);
            bool downDown = DirectionalPressed(input, pid, PlayerAction.MoveDown);
            bool leftDown = DirectionalPressed(input, pid, PlayerAction.MoveLeft);
            bool rightDown = DirectionalPressed(input, pid, PlayerAction.MoveRight);
            bool aDown = input != null && Assets.Scripts.Netcode.BombermanNetworkManager.SelectionDown(input, pid, PlayerAction.ActionA);
            bool cDown = input != null && Assets.Scripts.Netcode.BombermanNetworkManager.SelectionDown(input, pid, PlayerAction.ActionC);
            bool bDown = useBattleModeComAssignment
                ? BattleModeBackPressed(input, pid)
                : input != null && Assets.Scripts.Netcode.BombermanNetworkManager.SelectionDown(input, pid, PlayerAction.ActionB);
            bool lDown = input != null && Assets.Scripts.Netcode.BombermanNetworkManager.SelectionDown(input, pid, PlayerAction.ActionL);
            bool rDown = input != null && Assets.Scripts.Netcode.BombermanNetworkManager.SelectionDown(input, pid, PlayerAction.ActionR);
            bool startDown = input != null && Assets.Scripts.Netcode.BombermanNetworkManager.SelectionDown(input, pid, PlayerAction.Start);

            bool moved = false;
            int nextIndex = ps.index;

            if (leftDown) { nextIndex = MoveLeftWrap(ps.index); moved = true; }
            else if (rightDown) { nextIndex = MoveRightWrap(ps.index); moved = true; }
            else if (upDown) { nextIndex = MoveUpWrap(ps.index); moved = true; }
            else if (downDown) { nextIndex = MoveDownWrap(ps.index); moved = true; }

            bool confirmPressed = startDown || aDown;
            bool randomConfirmPressed = cDown;
            bool backPressed = bDown;

            if (moved)
            {
                if (nextIndex != ps.index)
                {
                    ps.index = nextIndex;
                    ps.selectedCharacter = GetCharacterAtSlot(ps.index);
                    PlaySfx(moveCursorSfx, moveCursorSfxVolume);
                    UpdateSlotVisuals();
                    UpdateSelectedSkinsListVisuals();
                    UpdateUnlockHint();
                }
            }
            else if (lDown || rDown)
            {
                if (CyclePalette(ps, rDown ? 1 : -1))
                {
                    PlaySfx(changePaletteSfx, changePaletteSfxVolume);
                    UpdateSlotVisuals();
                    UpdateSelectedSkinsListVisuals();
                    UpdateUnlockHint();
                }
            }
            else if (backPressed)
            {
                if (HandleSequentialBack(ps))
                {
                    PlaySfx(returnSfx, returnSfxVolume);
                    UpdateSlotVisuals();
                    UpdateSelectedSkinsListVisuals();
                    UpdateUnlockHint();
                    continue;
                }

                anyReturnToTitle = true;
            }
            else if (randomConfirmPressed)
            {
                TryConfirmRandom(ps);
                UpdateSlotVisuals();
                UpdateSelectedSkinsListVisuals();
                UpdateUnlockHint();

                if (AllPlayersConfirmed())
                {
                    fadeDuration = fadeOutOnConfirmDuration;
                    done = true;
                }
            }
            else if (confirmPressed)
            {
                TryConfirm(ps);
                UpdateSlotVisuals();
                UpdateSelectedSkinsListVisuals();
                UpdateUnlockHint();

                if (AllPlayersConfirmed())
                {
                    fadeDuration = fadeOutOnConfirmDuration;
                    done = true;
                }
            }

            if (anyReturnToTitle)
            {
                ReturnToTitleRequested = true;
                PlaySfx(returnSfx, returnSfxVolume);
                done = true;
            }

            yield return null;
        }

        if (!ReturnToTitleRequested)
        {
            // The last confirmation's victory animation (one loop in ConfirmCelebrationSeconds) finishes before moving on.
            float hold = 0f;
            float duration = ConfirmCelebrationSeconds;
            while (hold < duration)
            {
                hold += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        if (fadeInCoroutine != null)
        {
            StopCoroutine(fadeInCoroutine);
            fadeInCoroutine = null;
        }

        if (useFadeTransitions || (Embedded == this && ReturnToTitleRequested))
            yield return FadeOutRoutine();

        if (manageSelectMusic)
            StopSelectMusicAndRestorePrevious(restorePrevious: ReturnToTitleRequested);

        Hide();

        if (useFadeTransitions && fadeImage != null)
            fadeImage.gameObject.SetActive(false);
    }

    public BomberSkin GetSelectedSkin(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);

        for (int i = 0; i < players.Count; i++)
            if (players[i].playerId == playerId)
                return players[i].selected;

        return PlayerPersistentStats.Get(playerId).Skin;
    }

    void EnsureSelectableCharacters()
    {
        selectableCharacters ??= new List<BomberCharacter>();

        selectableCharacters.Clear();
        selectableCharacters.AddRange(BomberSkinResourceCatalog.GetAvailableCharacters());

        selectableSkins ??= new List<BomberSkin>();
        selectableSkins.Clear();
        for (int id = 1; id <= 2 * BomberSkinResourceCatalog.CossackPalettesPerForm; id++)
            selectableSkins.Add((BomberSkin)id);
    }

    void ResetRandomSkinCandidateCache()
    {
        randomSkinCandidateIndexCache.Clear();
        warmedRandomSkinCandidateCharacters.Clear();

        if (randomCandidateWarmupCoroutine != null)
        {
            StopCoroutine(randomCandidateWarmupCoroutine);
            randomCandidateWarmupCoroutine = null;
        }
    }

    void StartRandomSkinCandidateWarmup()
    {
        if (!isActiveAndEnabled || selectableCharacters == null || selectableCharacters.Count <= 0)
            return;

        if (randomCandidateWarmupCoroutine != null)
            StopCoroutine(randomCandidateWarmupCoroutine);

        randomCandidateWarmupCoroutine = StartCoroutine(WarmRandomSkinCandidateCacheRoutine());
    }

    IEnumerator WarmRandomSkinCandidateCacheRoutine()
    {
        const float frameBudgetSeconds = 0.004f;
        float frameStartTime = Time.realtimeSinceStartup;

        for (int c = 0; c < selectableCharacters.Count; c++)
        {
            BomberCharacter character = selectableCharacters[c];
            if (warmedRandomSkinCandidateCharacters.Contains(character))
            {
                continue;
            }

            List<int> indices = GetOrCreateRandomCandidateList(character);
            indices.Clear();

            if (selectableSkins != null)
            {
                for (int s = 0; s < selectableSkins.Count; s++)
                {
                    BomberSkin skin = selectableSkins[s];
                    if (IsGeneratedSkinCached(character, skin))
                        indices.Add(s);

                    if (Time.realtimeSinceStartup - frameStartTime >= frameBudgetSeconds)
                    {
                        yield return null;
                        frameStartTime = Time.realtimeSinceStartup;
                    }
                }
            }

            warmedRandomSkinCandidateCharacters.Add(character);
            yield return null;
            frameStartTime = Time.realtimeSinceStartup;
        }

        randomCandidateWarmupCoroutine = null;
    }

    List<int> GetOrCreateRandomCandidateList(BomberCharacter character)
    {
        if (!randomSkinCandidateIndexCache.TryGetValue(character, out List<int> indices) || indices == null)
        {
            indices = new List<int>();
            randomSkinCandidateIndexCache[character] = indices;
        }

        return indices;
    }

    List<int> GetRandomCandidateIndices(BomberCharacter character)
    {
        if (warmedRandomSkinCandidateCharacters.Contains(character) &&
            randomSkinCandidateIndexCache.TryGetValue(character, out List<int> warmedIndices) &&
            warmedIndices != null)
        {
            return warmedIndices;
        }

        return null;
    }

    BomberCharacter GetCharacterAtSlot(int slot)
    {
        if (selectableCharacters == null || selectableCharacters.Count == 0)
            return BomberCharacter.Bomberman;

        return selectableCharacters[Mathf.Clamp(slot, 0, selectableCharacters.Count - 1)];
    }

    BomberSkin GetCursorPalette(PlayerCursorState cursor)
    {
        if (cursor == null)
            return BomberSkin.Palette1;

        if (selectableSkins == null || selectableSkins.Count == 0)
            return BomberSkin.Palette1;

        cursor.selectedPaletteIndex = Mathf.Clamp(cursor.selectedPaletteIndex, 0, selectableSkins.Count - 1);
        cursor.selectedPaletteIndex = FindAvailablePaletteIndex(GetCharacterAtSlot(cursor.index), cursor.selectedPaletteIndex, 1);
        cursor.selected = selectableSkins[cursor.selectedPaletteIndex];
        return cursor.selected;
    }

    int GetPaletteIndex(BomberSkin skin, int playerId)
    {
        if (selectableSkins == null || selectableSkins.Count == 0)
            return 0;

        int index = selectableSkins.IndexOf(skin);
        if (index >= 0)
            return index;

        BomberSkin fallback = PlayerPersistentStats.GetDefaultSkinForPlayer(playerId);
        index = selectableSkins.IndexOf(fallback);
        return index >= 0 ? index : 0;
    }

    bool CyclePalette(PlayerCursorState cursor, int direction)
    {
        if (cursor == null || selectableSkins == null || selectableSkins.Count == 0)
            return false;

        int next = FindAvailablePaletteIndex(GetCharacterAtSlot(cursor.index), cursor.selectedPaletteIndex + direction, direction);

        if (next == cursor.selectedPaletteIndex)
            return false;

        cursor.selectedPaletteIndex = next;
        cursor.selected = selectableSkins[next];
        return true;
    }

    int FindAvailablePaletteIndex(BomberCharacter character, int startIndex, int direction)
    {
        if (selectableSkins == null || selectableSkins.Count == 0)
            return 0;

        int count = selectableSkins.Count;
        int step = direction < 0 ? -1 : 1;
        int index = startIndex % count;
        if (index < 0)
            index += count;

        for (int attempts = 0; attempts < count; attempts++)
        {
            BomberSkin candidate = selectableSkins[index];
            if (IsGeneratedSkinCached(character, candidate))
                return index;

            index = (index + step) % count;
            if (index < 0)
                index += count;
        }

        return 0;
    }

    bool IsGeneratedSkinCached(BomberCharacter character, BomberSkin skin)
    {
        var key = (character, skin);
        if (!generatedSkinAvailabilityCache.TryGetValue(key, out bool isGenerated))
        {
            isGenerated = BomberSkinResourceCatalog.IsGeneratedSkin(character, skin);
            generatedSkinAvailabilityCache[key] = isGenerated;
        }

        return isGenerated;
    }

    bool IsSelectableCharacterUnlocked(BomberCharacter character, PlayerCursorState chooser = null)
    {
        if (Assets.Scripts.Netcode.NetSync.IsOnline)
            return Assets.Scripts.Netcode.BombermanNetworkManager.CanChooseCharacter(
                GetCursorInputPlayerId(chooser ?? GetActiveSelectionCursor()), character);
        return UnlockProgress.IsCharacterUnlocked(character);
    }

    bool IsSelectableSkinUnlocked(BomberCharacter character, BomberSkin skin, PlayerCursorState chooser)
    {
        return IsSelectableCharacterUnlocked(character, chooser) &&
               IsGeneratedSkinCached(character, skin);
    }

    bool IsSelectionAlreadyTaken(BomberCharacter character, BomberSkin skin, PlayerCursorState exceptCursor = null)
    {
        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState cursor = players[i];
            if (cursor == null || !cursor.confirmed || ReferenceEquals(cursor, exceptCursor))
                continue;

            if (cursor.selectedCharacter == character && cursor.selected == skin)
                return true;
        }

        return false;
    }

    bool IsSelectionAvailable(BomberCharacter character, BomberSkin skin, PlayerCursorState exceptCursor = null)
    {
        return IsSelectableSkinUnlocked(character, skin, exceptCursor) &&
               !IsSelectionAlreadyTaken(character, skin, exceptCursor);
    }

    BomberSkin GetPreviewSkinForSlot(int slot)
    {
        PlayerCursorState active = GetActiveSelectionCursor();
        if (active != null && !active.confirmed && active.index == slot)
            return GetCursorPalette(active);

        int owner = GetSelectedOwner(slot);
        if (owner != 0)
            return PlayerPersistentStats.Get(owner).Skin;

        return selectableSkins != null && selectableSkins.Count > 0
            ? selectableSkins[0]
            : BomberSkin.Palette1;
    }

    // Selection confirmation: attachment frames 7, 6, 8, 6, twice.
    static readonly int[] BombermanPalette2SelectionVictoryFrames =
    {
        109, 108, 110, 108, 109, 108, 110, 108
    };

    int[] GetEndStageFrames(BomberCharacter character, BomberSkin skin)
    {
        if (character == BomberCharacter.Bomberman && skin == BomberSkin.Palette2)
            return BombermanPalette2SelectionVictoryFrames;

        return PlayerBomberSkinController.GetEndStageFrames(character, skin);
    }

    static bool ShouldLoopEndStage(BomberCharacter character)
    {
        return character == BomberCharacter.LadyBomber;
    }

    int GetEndStageFrame(BomberCharacter character, BomberSkin skin, int frameIndex)
    {
        int[] frames = GetEndStageFrames(character, skin);
        if (frames == null || frames.Length == 0)
            return idleFrameIndex;

        int index = ShouldLoopEndStage(character)
            ? Mathf.Abs(frameIndex) % frames.Length
            : Mathf.Clamp(frameIndex, 0, frames.Length - 1);

        return frames[index];
    }

    float GetEndStageFrameTime(BomberCharacter character)
    {
        float baseTime = Mathf.Max(0.001f, endStageFrameTime);
        if (character != BomberCharacter.LadyBomber)
            return baseTime;

        return baseTime / Mathf.Max(0.01f, ladyBomberEndStageSpeedMultiplier);
    }

    float GetSelectedSkinConfirmFrameTime(BomberCharacter character, BomberSkin skin)
    {
        int[] frames = GetEndStageFrames(character, skin);
        int frameCount = frames != null && frames.Length > 0 ? frames.Length : 1;
        return Mathf.Max(0.001f, ConfirmCelebrationSeconds / frameCount);
    }

    public BomberCharacter GetSelectedCharacter(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);

        for (int i = 0; i < players.Count; i++)
            if (players[i].playerId == playerId)
                return players[i].selectedCharacter;

        return PlayerPersistentStats.Get(playerId).Character;
    }

    public Sprite GetBattleModeTeamPreviewSprite(int playerId, int frameIndex)
    {
        var state = PlayerPersistentStats.Get(playerId);
        return GetBattleModeTeamPreviewSprite(state.Character, state.Skin, frameIndex);
    }

    public Sprite GetBattleModeTeamPreviewSprite(BomberSkin skin, int frameIndex)
    {
        return GetBattleModeTeamPreviewSprite(BomberCharacter.Bomberman, skin, frameIndex);
    }

    public Sprite GetBattleModeTeamPreviewSprite(BomberCharacter character, BomberSkin skin, int frameIndex)
    {
        int frame = idleFrameIndex;
        if (downFrames != null && downFrames.Length > 0)
            frame = downFrames[Mathf.Abs(frameIndex) % downFrames.Length];

        return GetSpriteByFrame(character, skin, frame) ?? GetIdleSprite(character, skin);
    }

    /// <summary>
    /// The victory animation played once over <see cref="ConfirmCelebrationSeconds"/> whatever its frame count:
    /// <paramref name="progress"/> 0..1 maps to its frames (1 = last frame).
    /// </summary>
    public Sprite GetBattleModeTeamCelebrationSpriteAt(int playerId, float progress)
    {
        var state = PlayerPersistentStats.Get(playerId);
        return GetBattleModeTeamCelebrationSpriteAt(state.Character, state.Skin, progress);
    }

    public Sprite GetBattleModeTeamCelebrationSpriteAt(BomberCharacter character, BomberSkin skin, float progress)
    {
        int[] frames = GetEndStageFrames(character, skin);
        int count = frames != null && frames.Length > 0 ? frames.Length : 1;
        int index = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(progress) * count), 0, count - 1);
        int frame = frames != null && frames.Length > 0 ? frames[index] : idleFrameIndex;
        return GetSpriteByFrame(character, skin, frame) ?? GetIdleSprite(character, skin);
    }

    readonly Dictionary<(BomberCharacter, BomberSkin), Rect> teamMemberBoundsCache = new();

    /// <summary>
    /// Union, in sprite pixels relative to the pivot, of the drawn (tight mesh) area of every frame the Team
    /// Members screen can show for this character: walking preview, idle and the whole victory animation.
    /// Laying members out with this box keeps every pose inside the lane and next to the same feet line.
    /// </summary>
    public Rect GetBattleModeTeamMemberPixelBounds(BomberCharacter character, BomberSkin skin)
    {
        if (teamMemberBoundsCache.TryGetValue((character, skin), out var cached))
            return cached;

        bool any = false;
        Vector2 min = Vector2.zero, max = Vector2.zero;
        void Include(Sprite sprite)
        {
            if (sprite == null) return;
            float ppu = Mathf.Max(0.0001f, sprite.pixelsPerUnit);
            var vertices = sprite.vertices;
            if (vertices == null || vertices.Length == 0) return;
            foreach (var v in vertices)
            {
                Vector2 p = v * ppu;
                if (!any) { min = max = p; any = true; continue; }
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
        }

        Include(GetIdleSprite(character, skin));
        if (downFrames != null)
            for (int i = 0; i < downFrames.Length; i++)
                Include(GetBattleModeTeamPreviewSprite(character, skin, i));
        int[] frames = GetEndStageFrames(character, skin);
        if (frames != null)
            for (int i = 0; i < frames.Length; i++)
                Include(GetSpriteByFrame(character, skin, frames[i]));

        var bounds = any ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : new Rect(-8f, 0f, 16f, 24f);
        teamMemberBoundsCache[(character, skin)] = bounds;
        return bounds;
    }

    public Rect GetBattleModeTeamMemberPixelBounds(int playerId)
    {
        var state = PlayerPersistentStats.Get(playerId);
        return GetBattleModeTeamMemberPixelBounds(state.Character, state.Skin);
    }

    // Every character's confirm (victory) animation plays exactly once in this time, and the screen moves on
    // this long after the last player confirms.
    public const float ConfirmCelebrationSeconds = 0.5f;

    public Sprite GetBattleModeTeamCelebrationSprite(int playerId, int frameIndex)
    {
        var state = PlayerPersistentStats.Get(playerId);
        return GetBattleModeTeamCelebrationSprite(state.Character, state.Skin, frameIndex);
    }

    public Sprite GetBattleModeTeamCelebrationSprite(BomberSkin skin, int frameIndex)
    {
        return GetBattleModeTeamCelebrationSprite(BomberCharacter.Bomberman, skin, frameIndex);
    }

    public Sprite GetBattleModeTeamCelebrationSprite(BomberCharacter character, BomberSkin skin, int frameIndex)
    {
        int frame = idleFrameIndex;
        int[] frames = PlayerBomberSkinController.GetEndStageFrames(character, skin);
        if (frames != null && frames.Length > 0)
        {
            if (ShouldLoopEndStage(character) && frameIndex == int.MaxValue)
                frameIndex = Mathf.FloorToInt(Time.unscaledTime / GetEndStageFrameTime(character));
            else if (character == BomberCharacter.LadyBomber)
                frameIndex = Mathf.FloorToInt(frameIndex * Mathf.Max(0.01f, ladyBomberEndStageSpeedMultiplier));

            int index = ShouldLoopEndStage(character)
                ? Mathf.Abs(frameIndex) % frames.Length
                : Mathf.Clamp(frameIndex, 0, frames.Length - 1);

            frame = frames[index];
        }

        return GetSpriteByFrame(character, skin, frame) ?? GetIdleSprite(character, skin);
    }

    void TryConfirm(int playerId)
    {
        var ps = GetPlayerState(playerId);
        if (ps == null)
            return;

        TryConfirm(ps);
    }

    void TryConfirm(PlayerCursorState ps)
    {
        if (ps == null)
            return;

        int slot = Mathf.Clamp(ps.index, 0, SelectableSlotCount - 1);
        BomberCharacter selectedCharacter = GetCharacterAtSlot(slot);
        BomberSkin skin = GetCursorPalette(ps);

        if (!IsSelectionAvailable(selectedCharacter, skin, ps))
        {
            PlaySfx(lockedConfirmSfx, lockedConfirmSfxVolume);
            return;
        }

        selectedBySlot[slot] = ps.playerId;

        ps.selectedCharacter = selectedCharacter;
        ps.selected = skin;
        ps.selectedIndex = slot;
        ps.confirmed = true;

        PlayerPersistentStats.Get(ps.playerId).Character = selectedCharacter;
        PlayerPersistentStats.Get(ps.playerId).Skin = skin;
        PlayerPersistentStats.SaveSelectedSkin(ps.playerId);
        PlayerBomberSkinController.PrefetchSheet(selectedCharacter, skin);
        if (!ps.battleComCursor)
            Assets.Scripts.Netcode.BombermanNetworkManager.RememberSelectionPreference(ps.playerId, selectedCharacter, skin);

        if (useBattleModeComAssignment)
            PushBattleConfirmedCursor(ps);

        StartEndStageForCursor(ps);

        PlaySfx(confirmSfx, confirmSfxVolume);
    }

    void TryConfirmRandom(PlayerCursorState ps)
    {
        if (ps == null)
            return;

        if (!TryChooseRandomAvailableSelection(ps, out int slot, out BomberCharacter character, out BomberSkin skin, out int paletteIndex))
        {
            PlaySfx(lockedConfirmSfx, lockedConfirmSfxVolume);
            return;
        }

        ps.index = slot;
        ps.selectedCharacter = character;
        ps.selectedPaletteIndex = paletteIndex;
        ps.selected = skin;

        TryConfirm(ps);
    }

    bool TryChooseRandomAvailableSelection(
        PlayerCursorState ps,
        out int slot,
        out BomberCharacter character,
        out BomberSkin skin,
        out int paletteIndex)
    {
        slot = -1;
        character = BomberCharacter.Bomberman;
        skin = BomberSkin.Palette1;
        paletteIndex = 0;

        if (selectableCharacters == null || selectableCharacters.Count <= 0 ||
            selectableSkins == null || selectableSkins.Count <= 0)
        {
            return false;
        }

        int availableCharacterCount = 0;
        List<int> characterSlots = new();
        for (int i = 0; i < selectableCharacters.Count; i++)
        {
            BomberCharacter candidateCharacter = selectableCharacters[i];
            if (!IsSelectableCharacterUnlocked(candidateCharacter, ps))
                continue;

            availableCharacterCount++;
            characterSlots.Add(i);
        }

        if (characterSlots.Count <= 0)
        {
            return false;
        }

        List<int> skinIndices = new();
        while (characterSlots.Count > 0)
        {
            int characterCandidateIndex = Random.Range(0, characterSlots.Count);
            slot = characterSlots[characterCandidateIndex];
            character = selectableCharacters[slot];

            skinIndices.Clear();
            List<int> cachedSkinIndices = GetRandomCandidateIndices(character);
            if (cachedSkinIndices == null)
            {
                characterSlots.RemoveAt(characterCandidateIndex);
                continue;
            }

            for (int i = 0; i < cachedSkinIndices.Count; i++)
            {
                int candidateSkinIndex = cachedSkinIndices[i];
                if (candidateSkinIndex < 0 || candidateSkinIndex >= selectableSkins.Count)
                    continue;

                BomberSkin candidateSkin = selectableSkins[candidateSkinIndex];
                if (!IsSelectionAlreadyTaken(character, candidateSkin, ps))
                    skinIndices.Add(candidateSkinIndex);
            }

            if (skinIndices.Count > 0)
                break;

            characterSlots.RemoveAt(characterCandidateIndex);
        }

        if (skinIndices.Count <= 0)
        {
            return false;
        }

        paletteIndex = skinIndices[Random.Range(0, skinIndices.Count)];
        skin = selectableSkins[paletteIndex];
        return true;
    }

    void DeselectPlayer(int playerId)
    {
        var ps = GetPlayerState(playerId);
        if (ps == null)
            return;

        UnconfirmCursor(ps);
    }

    void UnconfirmCursor(PlayerCursorState ps)
    {
        if (ps == null || !ps.confirmed || ps.selectedIndex < 0)
        {
            return;
        }

        int slot = ps.selectedIndex;

        ps.confirmed = false;
        ps.selectedIndex = -1;
        StopEndStageForCursor(ps);
        RebuildSelectedSlotOwner(slot);

    }

    PlayerCursorState GetActiveSelectionCursor()
    {
        return GetLowestUnconfirmedCursor();
    }

    bool IsActiveSelectionCursor(PlayerCursorState ps)
    {
        PlayerCursorState active = GetActiveSelectionCursor();
        return active != null && ReferenceEquals(active, ps);
    }

    bool HandleSequentialBack(PlayerCursorState activeCursor)
    {
        if (activeCursor == null)
            return false;

        if (useBattleModeComAssignment)
        {
            PlayerCursorState previousBattleCursor = GetHighestConfirmedBefore(activeCursor.playerId);
            if (previousBattleCursor == null)
                return false;

            RemoveBattleConfirmedCursorFromStack(previousBattleCursor);
            UnconfirmCursor(previousBattleCursor);

            if (previousBattleCursor.cursorRt != null)
                previousBattleCursor.cursorRt.gameObject.SetActive(true);

            return true;
        }

        PlayerCursorState previous = GetHighestConfirmedBefore(activeCursor.playerId);
        if (previous == null)
            return false;

        UnconfirmCursor(previous);
        return true;
    }

    PlayerCursorState GetHighestConfirmedBefore(int playerId)
    {
        PlayerCursorState best = null;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState ps = players[i];
            if (ps == null || !ps.confirmed || ps.playerId >= playerId)
                continue;

            if (best == null || ps.playerId > best.playerId)
                best = ps;
        }

        return best;
    }

    PlayerCursorState GetPlayerState(int playerId)
    {
        for (int i = 0; i < players.Count; i++)
            if (players[i].playerId == playerId)
                return players[i];

        return null;
    }

    int GetSelectedOwner(int slotIndex)
    {
        if (selectedBySlot == null || slotIndex < 0 || slotIndex >= selectedBySlot.Length)
            return 0;

        return selectedBySlot[slotIndex];
    }

    bool IsSlotSelected(int slotIndex)
    {
        return GetSelectedOwner(slotIndex) != 0;
    }

    void RebuildSelectedSlotOwner(int slotIndex)
    {
        if (selectedBySlot == null || slotIndex < 0 || slotIndex >= selectedBySlot.Length)
            return;

        selectedBySlot[slotIndex] = 0;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState cursor = players[i];
            if (cursor == null || !cursor.confirmed || cursor.selectedIndex != slotIndex)
                continue;

            selectedBySlot[slotIndex] = cursor.playerId;
            return;
        }
    }

    void StartEndStageForSlot(int slotIndex, BomberCharacter character, BomberSkin skin)
    {
        if (!endStageBySlot.TryGetValue(slotIndex, out var st) || st == null)
        {
            st = new EndStageState();
            endStageBySlot[slotIndex] = st;
        }

        st.slotIndex = slotIndex;
        st.character = character;
        st.skin = skin;
        st.timer = 0f;
        st.frameIdx = 0;
        st.loopsDone = 0;
        st.stopped = false;
        st.baseCaptured = false;
    }

    void StartEndStageForCursor(PlayerCursorState cursor)
    {
        if (cursor == null)
            return;

        cursor.endStageTimer = 0f;
        cursor.endStageFrameIdx = 0;
        cursor.endStageLoopsDone = 0;
        cursor.endStageStopped = false;
    }

    void StopEndStageForCursor(PlayerCursorState cursor)
    {
        if (cursor == null)
            return;

        cursor.endStageTimer = 0f;
        cursor.endStageFrameIdx = 0;
        cursor.endStageLoopsDone = 0;
        cursor.endStageStopped = false;
    }

    void StartEndStageFinalForSlot(int slotIndex, BomberCharacter character, BomberSkin skin)
    {
        if (!endStageBySlot.TryGetValue(slotIndex, out var st) || st == null)
        {
            st = new EndStageState();
            endStageBySlot[slotIndex] = st;
        }

        int[] frames = GetEndStageFrames(character, skin);
        bool loopEndStage = ShouldLoopEndStage(character);
        int finalFrameIndex = 0;
        if (frames != null && frames.Length > 0)
            finalFrameIndex = loopEndStage ? 0 : frames.Length - 1;

        st.slotIndex = slotIndex;
        st.character = character;
        st.skin = skin;
        st.timer = 0f;
        st.frameIdx = finalFrameIndex;
        st.loopsDone = loopEndStage ? 0 : Mathf.Max(1, endStageLoopsToStop);
        st.stopped = !loopEndStage;

        if (slotIndex >= 0 && slotIndex < slotImages.Count)
        {
            Image img = slotImages[slotIndex];
            if (img != null && img.rectTransform != null)
            {
                st.baseAnchoredPos = Vector2.zero;
                st.baseCaptured = true;

                img.rectTransform.anchoredPosition = st.baseAnchoredPos + new Vector2(0f, endStageYOffset);

                if (frames != null && frames.Length > 0)
                {
                    int frame = frames[Mathf.Clamp(finalFrameIndex, 0, frames.Length - 1)];
                    img.sprite = GetSpriteByFrame(character, skin, frame) ?? GetIdleSprite(character, skin);
                }
                else
                {
                    img.sprite = GetIdleSprite(character, skin);
                }

                img.color = selectedTint;
                img.enabled = img.sprite != null;
            }
        }
        else
        {
            st.baseCaptured = false;
        }
    }

    void ApplyFinalEndStageVisualsImmediate()
    {
        UpdateSlotVisuals();
    }

    void StopEndStageForSlot(int slotIndex)
    {
        if (endStageBySlot.TryGetValue(slotIndex, out var st) && st != null)
        {
            if (slotIndex >= 0 && slotIndex < slotImages.Count)
            {
                var img = slotImages[slotIndex];
                if (img != null && img.rectTransform != null)
                    img.rectTransform.anchoredPosition = st.baseCaptured ? st.baseAnchoredPos : Vector2.zero;
            }
        }

        endStageBySlot.Remove(slotIndex);
    }

    bool AllPlayersConfirmed()
    {
        if (useBattleModeComAssignment)
            return AllBattleModeTargetsConfirmed();

        for (int i = 0; i < players.Count; i++)
            if (!players[i].confirmed)
                return false;

        return players.Count > 0;
    }

    bool AllBattleModeTargetsConfirmed()
    {
        if (battleSkinTargetPlayerIds.Count <= 0)
            return false;

        for (int i = 0; i < battleSkinTargetPlayerIds.Count; i++)
        {
            int targetPlayerId = battleSkinTargetPlayerIds[i];
            bool found = false;

            for (int p = 0; p < players.Count; p++)
            {
                if (players[p].playerId == targetPlayerId && players[p].confirmed)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
                return false;
        }

        for (int i = 0; i < players.Count; i++)
        {
            if (!players[i].confirmed)
                return false;
        }

        return true;
    }

    void TickDownClock()
    {
        if (downFrames == null || downFrames.Length == 0)
            return;

        float ft = Mathf.Max(0.001f, downFrameTime);
        downTimer += Time.unscaledDeltaTime;

        while (downTimer >= ft)
        {
            downTimer -= ft;
            downFrameIdx = (downFrameIdx + 1) % downFrames.Length;
        }
    }

    void TickEndStageClocks()
    {
        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState cursor = players[i];
            if (cursor == null || !cursor.confirmed || cursor.endStageStopped)
                continue;

            int[] frames = GetEndStageFrames(cursor.selectedCharacter, cursor.selected);
            if (frames == null || frames.Length == 0)
                continue;

            float ft = GetSelectedSkinConfirmFrameTime(cursor.selectedCharacter, cursor.selected);
            cursor.endStageTimer += Time.unscaledDeltaTime;

            while (cursor.endStageTimer >= ft)
            {
                cursor.endStageTimer -= ft;
                int next = cursor.endStageFrameIdx + 1;

                if (next >= frames.Length)
                {
                    cursor.endStageLoopsDone++;
                    cursor.endStageStopped = true;
                    cursor.endStageFrameIdx = frames.Length - 1;
                    break;
                }

                cursor.endStageFrameIdx = next;
            }
        }
        foreach (var kv in endStageBySlot)
        {
            var st = kv.Value;
            if (st == null || st.stopped)
                continue;

            int[] frames = GetEndStageFrames(st.character, st.skin);
            if (frames == null || frames.Length == 0)
                continue;

            float ft = GetEndStageFrameTime(st.character);
            st.timer += Time.unscaledDeltaTime;

            while (st.timer >= ft)
            {
                st.timer -= ft;

                int next = st.frameIdx + 1;

                if (next >= frames.Length)
                {
                    if (ShouldLoopEndStage(st.character))
                    {
                        st.loopsDone++;
                        next = 0;
                    }
                    else
                    {
                        st.loopsDone++;

                        if (st.loopsDone >= Mathf.Max(1, endStageLoopsToStop))
                        {
                            st.stopped = true;
                            st.frameIdx = frames.Length - 1;
                            break;
                        }

                        next = 0;
                    }
                }

                st.frameIdx = next;
            }
        }
    }

    void UpdateSlotVisuals()
    {
        if (SelectableSlotCount == 0)
            return;

        for (int i = 0; i < slotImages.Count; i++)
        {
            var img = slotImages[i];
            if (img == null)
                continue;

            BomberCharacter slotCharacter = GetCharacterAtSlot(i);
            BomberSkin skin = GetPreviewSkinForSlot(i);
            bool unlocked = IsSelectableCharacterUnlocked(slotCharacter);
            bool activeCursorHere = IsActiveCursorOnSlot(i);

            if (!unlocked)
                img.color = lockedTint;
            else if (activeCursorHere)
                img.color = selectedTint;
            else
                img.color = normalTint;

            if (img.rectTransform != null)
                img.rectTransform.anchoredPosition = Vector2.zero;

            int expression = unlocked && activeCursorHere ? 1 : 0;
            img.sprite = HudCharacterPortraitCatalog.LoadSelection(slotCharacter, skin, expression);

            img.enabled = img.sprite != null;
        }
    }

    bool IsActiveCursorOnSlot(int slotIndex)
    {
        PlayerCursorState active = GetActiveSelectionCursor();
        return active != null && !active.confirmed && active.index == slotIndex;
    }

    void RestoreAllSlotPositions()
    {
        for (int i = 0; i < slotImages.Count; i++)
        {
            var img = slotImages[i];
            if (img != null && img.rectTransform != null)
                img.rectTransform.anchoredPosition = Vector2.zero;
        }
    }

    void BuildPlayerCursors(List<int> activePlayerIds)
    {
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].cursorRt != null)
                Destroy(players[i].cursorRt.gameObject);
        }

        players.Clear();

        if (activePlayerIds == null || activePlayerIds.Count <= 0)
            return;

        activePlayerIds.Sort();

        for (int i = 0; i < activePlayerIds.Count; i++)
        {
            int p = Mathf.Clamp(activePlayerIds[i], GameSession.MinPlayerId, GameSession.MaxPlayerId);
            bool isBattleCom = useBattleModeComAssignment && IsBattleModeComPlayer(p);
            int inputPlayerId = isBattleCom ? GameSession.MinPlayerId : p;
            var st = CreateCursorState(inputPlayerId, p, isBattleCom);
            players.Add(st);
        }
    }

    bool DirectionalPressed(PlayerInputManager input, int playerId, PlayerAction action)
    {
        int directionIndex = action switch
        {
            PlayerAction.MoveUp => 0,
            PlayerAction.MoveDown => 1,
            PlayerAction.MoveLeft => 2,
            PlayerAction.MoveRight => 3,
            _ => -1
        };

        int clampedPlayerId = Mathf.Clamp(playerId, GameSession.MinPlayerId, GameSession.MaxPlayerId);
        if (input == null || directionIndex < 0)
            return false;

        bool held = Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, clampedPlayerId, action);
        if (!held)
        {
            previousDirectionalHeld[clampedPlayerId, directionIndex] = false;
            nextDirectionalRepeatTime[clampedPlayerId, directionIndex] = 0f;
            return false;
        }

        float now = Time.unscaledTime;
        if (!previousDirectionalHeld[clampedPlayerId, directionIndex])
        {
            previousDirectionalHeld[clampedPlayerId, directionIndex] = true;
            nextDirectionalRepeatTime[clampedPlayerId, directionIndex] =
                now + Mathf.Max(0.01f, directionalRepeatInitialDelay);
            return true;
        }

        if (now < nextDirectionalRepeatTime[clampedPlayerId, directionIndex])
            return false;

        nextDirectionalRepeatTime[clampedPlayerId, directionIndex] =
            now + Mathf.Max(0.01f, directionalRepeatInterval);
        return true;
    }

    void ResetDirectionalRepeatState()
    {
        System.Array.Clear(battleBackReleaseRequired, 0, battleBackReleaseRequired.Length);

        for (int playerId = 0; playerId <= GameSession.MaxPlayerId; playerId++)
        {
            for (int directionIndex = 0; directionIndex < 4; directionIndex++)
            {
                previousDirectionalHeld[playerId, directionIndex] = false;
                nextDirectionalRepeatTime[playerId, directionIndex] = 0f;
            }
        }
    }

    PlayerCursorState CreateCursorState(int inputPlayerId, int targetPlayerId, bool battleComCursor)
    {
        int input = Mathf.Clamp(inputPlayerId, GameSession.MinPlayerId, GameSession.MaxPlayerId);
        int target = Mathf.Clamp(targetPlayerId, GameSession.MinPlayerId, GameSession.MaxPlayerId);
        var st = new PlayerCursorState
        {
            playerId = target,
            inputPlayerId = input,
            battleComCursor = battleComCursor
        };

        GameObject cursorObject = new($"PortraitCursor_P{target}", typeof(RectTransform));
        st.cursorRt = cursorObject.GetComponent<RectTransform>();
        st.cursorRt.SetParent(gridRoot, false);
        st.portraitCursor = cursorObject.AddComponent<BomberPortraitSelectionCursor>();
        st.portraitCursor.Initialize(target);
        cursorObject.SetActive(false);

        return st;
    }

    void PopulateBattleModeSkinSelectionIds(List<int> results)
    {
        if (results == null)
            return;

        results.Clear();
        battleSkinTargetPlayerIds.Clear();
        battleComQueue.Clear();
        battleConfirmedByInput.Clear();
        nextBattleComQueueIndex = 0;

        BattleModePlayerControlMode[] modes = SaveSystem.GetBattleModePlayerControlModes();
        for (int i = 0; i < modes.Length && i < GameSession.MaxPlayerId; i++)
        {
            int playerId = i + 1;
            BattleModePlayerControlMode mode = modes[i];

            if (mode == BattleModePlayerControlMode.Off)
                continue;

            battleSkinTargetPlayerIds.Add(playerId);
            results.Add(playerId);

            if (mode == BattleModePlayerControlMode.Com)
                battleComQueue.Add(playerId);
        }

        if (battleSkinTargetPlayerIds.Count <= 0)
            battleSkinTargetPlayerIds.Add(GameSession.MinPlayerId);

        if (results.Count <= 0)
            results.AddRange(battleSkinTargetPlayerIds);

        for (int i = 0; i < results.Count; i++)
            battleComQueue.Remove(results[i]);
    }

    bool IsBattleModeComPlayer(int playerId)
    {
        if (!useBattleModeComAssignment)
            return false;

        BattleModePlayerControlMode[] modes = SaveSystem.GetBattleModePlayerControlModes();
        int index = Mathf.Clamp(playerId, GameSession.MinPlayerId, GameSession.MaxPlayerId) - 1;

        return modes != null &&
               index >= 0 &&
               index < modes.Length &&
               modes[index] == BattleModePlayerControlMode.Com;
    }

    int GetCursorInputPlayerId(PlayerCursorState ps)
    {
        if (ps == null)
            return GameSession.MinPlayerId;

        int input = ps.inputPlayerId != 0 ? ps.inputPlayerId : ps.playerId;
        return Mathf.Clamp(input, GameSession.MinPlayerId, GameSession.MaxPlayerId);
    }

    void PushBattleConfirmedCursor(PlayerCursorState ps)
    {
        int inputPlayerId = GetCursorInputPlayerId(ps);

        if (!battleConfirmedByInput.TryGetValue(inputPlayerId, out var stack) || stack == null)
        {
            stack = new List<PlayerCursorState>();
            battleConfirmedByInput[inputPlayerId] = stack;
        }

        if (!stack.Contains(ps))
            stack.Add(ps);

    }

    void RemoveBattleConfirmedCursorFromStack(PlayerCursorState ps)
    {
        if (ps == null)
            return;

        int inputPlayerId = GetCursorInputPlayerId(ps);
        if (!battleConfirmedByInput.TryGetValue(inputPlayerId, out var stack) || stack == null)
            return;

        stack.Remove(ps);
    }

    void AssignNextBattleComCursor(int inputPlayerId)
    {
        if (!useBattleModeComAssignment)
            return;

        if (nextBattleComQueueIndex < 0 || nextBattleComQueueIndex >= battleComQueue.Count)
            return;

        int targetPlayerId = battleComQueue[nextBattleComQueueIndex++];
        var cursor = CreateCursorState(inputPlayerId, targetPlayerId, battleComCursor: true);
        InitializeCursorSelection(cursor);
        players.Add(cursor);

        UpdateAllCursorsToSelected();
    }

    bool HandleBattleModeBack(PlayerCursorState activeCursor)
    {
        if (activeCursor == null)
            return false;

        int inputPlayerId = GetCursorInputPlayerId(activeCursor);
        return HandleBattleModeBack(inputPlayerId, activeCursor);
    }

    bool HandleBattleModeBack(int inputPlayerId, PlayerCursorState activeCursor)
    {
        inputPlayerId = Mathf.Clamp(inputPlayerId, GameSession.MinPlayerId, GameSession.MaxPlayerId);

        if (!battleConfirmedByInput.TryGetValue(inputPlayerId, out var stack) || stack == null || stack.Count <= 0)
        {
            return false;
        }

        PlayerCursorState previous = stack[stack.Count - 1];
        stack.RemoveAt(stack.Count - 1);

        UnconfirmCursor(previous);
        previous.inputPlayerId = inputPlayerId;

        if (previous.cursorRt != null)
            previous.cursorRt.gameObject.SetActive(true);

        return true;
    }

    bool HandleCompletedBattleModeBackInputs(PlayerInputManager input)
    {
        if (input == null)
            return false;

        if (GetActiveSelectionCursor() != null)
            return false;

        for (int playerId = GameSession.MinPlayerId; playerId <= GameSession.MaxPlayerId; playerId++)
        {
            if (!BattleModeBackPressed(input, playerId))
                continue;

            if (HasActiveUnconfirmedCursorForInput(playerId))
                continue;

            if (HandleBattleModeBack(playerId, null))
                return true;
        }

        return false;
    }

    bool HasActiveUnconfirmedCursorForInput(int inputPlayerId)
    {
        inputPlayerId = Mathf.Clamp(inputPlayerId, GameSession.MinPlayerId, GameSession.MaxPlayerId);

        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState ps = players[i];
            if (ps == null || ps.confirmed)
                continue;

            if (GetCursorInputPlayerId(ps) == inputPlayerId)
                return true;
        }

        return false;
    }

    void RemoveCursor(PlayerCursorState cursor)
    {
        if (cursor == null)
            return;

        if (cursor.cursorRt != null)
            Destroy(cursor.cursorRt.gameObject);

        players.Remove(cursor);
    }

    void InitializeCursorSelection(PlayerCursorState cursor)
    {
        if (!TryInitializeOnlinePreference(cursor)) ApplySavedSkinToCursor(cursor);
    }

    void PreconfirmBattleModeSelectionFromSavedSkins()
    {
        if (!useBattleModeComAssignment)
            return;

        if (battleSkinTargetPlayerIds == null || battleSkinTargetPlayerIds.Count <= 0)
            return;

        int inputPlayerId = GetDefaultBattleModeResumeInputPlayerId();
        int lastTargetIndex = battleSkinTargetPlayerIds.Count - 1;

        nextBattleComQueueIndex = 0;

        for (int i = 0; i < battleSkinTargetPlayerIds.Count; i++)
        {
            int targetPlayerId = battleSkinTargetPlayerIds[i];
            bool shouldLeaveUnconfirmed = i == lastTargetIndex;

            PlayerCursorState cursor = GetPlayerState(targetPlayerId);

            if (cursor == null)
            {
                cursor = CreateCursorState(inputPlayerId, targetPlayerId, battleComCursor: true);
                players.Add(cursor);
                nextBattleComQueueIndex++;
            }

            cursor.inputPlayerId = cursor.battleComCursor ? inputPlayerId : cursor.playerId;

            ApplySavedSkinToCursor(cursor);

            if (shouldLeaveUnconfirmed)
            {
                cursor.confirmed = false;
                cursor.selectedIndex = -1;

                if (cursor.cursorRt != null)
                    cursor.cursorRt.gameObject.SetActive(true);

                continue;
            }

            ForceConfirmCursorWithoutSfx(cursor);
        }

        UpdateNextBattleComQueueIndexFromCreatedComCursors();
    }

    int GetDefaultBattleModeResumeInputPlayerId()
    {
        if (configuredPlayerIds != null && configuredPlayerIds.Count > 0)
            return Mathf.Clamp(configuredPlayerIds[0], GameSession.MinPlayerId, GameSession.MaxPlayerId);

        BattleModePlayerControlMode[] modes = SaveSystem.GetBattleModePlayerControlModes();

        if (modes != null)
        {
            for (int i = 0; i < modes.Length && i < GameSession.MaxPlayerId; i++)
            {
                if (modes[i] == BattleModePlayerControlMode.Man)
                    return i + 1;
            }
        }

        return GameSession.MinPlayerId;
    }

    void ApplySavedSkinToCursor(PlayerCursorState cursor)
    {
        if (cursor == null)
            return;

        var state = PlayerPersistentStats.Get(cursor.playerId);
        BomberCharacter savedCharacter = state.Character;
        BomberSkin requestedSkin = state.Skin;
        int index = selectableCharacters.IndexOf(savedCharacter);

        if (index < 0)
        {
            savedCharacter = BomberCharacter.Bomberman;
            index = selectableCharacters.IndexOf(savedCharacter);
        }

        if (index < 0)
            index = 0;

        if (!staggerCursorStartByPlayer)
        {
            index = 0;
            savedCharacter = GetCharacterAtSlot(index);
        }

        BomberSkin savedSkin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(
            savedCharacter,
            UnlockProgress.ClampToUnlocked(requestedSkin, PlayerPersistentStats.GetDefaultSkinForPlayer(cursor.playerId)));

        cursor.index = index;
        cursor.selectedCharacter = savedCharacter;
        cursor.selected = savedSkin;
        cursor.selectedPaletteIndex = GetPaletteIndex(savedSkin, cursor.playerId);
        cursor.selectedPaletteIndex = FindAvailablePaletteIndex(savedCharacter, cursor.selectedPaletteIndex, 1);
        cursor.selected = selectableSkins != null && selectableSkins.Count > 0
            ? selectableSkins[cursor.selectedPaletteIndex]
            : savedSkin;
        cursor.selectedIndex = -1;
        cursor.confirmed = false;
    }

    void ForceConfirmCursorWithoutSfx(PlayerCursorState cursor)
    {
        if (cursor == null)
            return;

        int slot = Mathf.Clamp(cursor.index, 0, SelectableSlotCount - 1);
        BomberCharacter selectedCharacter = GetCharacterAtSlot(slot);
        BomberSkin skin = GetCursorPalette(cursor);

        if (!IsSelectableSkinUnlocked(selectedCharacter, skin, cursor))
            return;

        selectedBySlot[slot] = cursor.playerId;

        cursor.selectedCharacter = selectedCharacter;
        cursor.selected = skin;
        cursor.selectedIndex = slot;
        cursor.confirmed = true;

        PlayerPersistentStats.Get(cursor.playerId).Character = selectedCharacter;
        PlayerPersistentStats.Get(cursor.playerId).Skin = skin;
        PlayerBomberSkinController.PrefetchSheet(selectedCharacter, skin);

        PushBattleConfirmedCursor(cursor);

        StartEndStageForCursor(cursor);

        if (cursor.cursorRt != null)
            cursor.cursorRt.gameObject.SetActive(true);
    }

    void UpdateNextBattleComQueueIndexFromCreatedComCursors()
    {
        int createdComCursors = 0;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState cursor = players[i];
            if (cursor != null && cursor.battleComCursor)
                createdComCursors++;
        }

        nextBattleComQueueIndex = Mathf.Clamp(createdComCursors, 0, battleComQueue.Count);
    }

    void PopulateConfiguredPlayerIds(List<int> results)
    {
        if (results == null)
            return;

        results.Clear();

        if (GameSession.Instance != null)
            GameSession.Instance.GetActivePlayerIds(results);

        if (results.Count <= 0)
            results.Add(GameSession.MinPlayerId);
    }

    void BuildGrid()
    {
        slotRoots.Clear();
        slotImages.Clear();

        if (gridRoot == null || skinItemPrefab == null)
            return;

        if (gridRoot.TryGetComponent<GridLayoutGroup>(out var grid))
        {
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = VisibleColumnCount;
            grid.cellSize = cellSize;
            grid.spacing = spacing;
        }

        for (int i = gridRoot.childCount - 1; i >= 0; i--)
        {
            var child = gridRoot.GetChild(i);
            if (child == null)
                continue;
            if (skinItemPrefab != null && child == skinItemPrefab.transform)
                continue;
            if (skinCursorPrefab != null && child == skinCursorPrefab.transform)
                continue;
            Destroy(child.gameObject);
        }

        skinItemPrefab.gameObject.SetActive(false);

        for (int i = 0; i < SelectableSlotCount; i++)
        {
            var slotGo = new GameObject($"SkinSlot_{i}", typeof(RectTransform));
            var slotRt = slotGo.GetComponent<RectTransform>();
            slotRt.SetParent(gridRoot, false);
            slotRt.localScale = Vector3.one;
            slotRt.localRotation = Quaternion.identity;
            slotRt.anchorMin = new Vector2(0.5f, 0.5f);
            slotRt.anchorMax = new Vector2(0.5f, 0.5f);
            slotRt.pivot = new Vector2(0.5f, 0.5f);

            var img = Instantiate(skinItemPrefab, slotRt);
            img.gameObject.SetActive(true);
            img.preserveAspect = true;
            img.enabled = false;

            var imgRt = img.rectTransform;
            imgRt.anchorMin = new Vector2(0.5f, 0.5f);
            imgRt.anchorMax = new Vector2(0.5f, 0.5f);
            imgRt.pivot = new Vector2(0.5f, 0.5f);
            imgRt.anchoredPosition = Vector2.zero;
            imgRt.sizeDelta = cellSize;
            imgRt.localScale = Vector3.one;
            imgRt.localRotation = Quaternion.identity;

            GameObject frameObject = new("PortraitFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            frameObject.transform.SetParent(slotRt, false);
            Image frameImage = frameObject.GetComponent<Image>();
            frameImage.sprite = Resources.Load<Sprite>("Sprites/CharacterSelect/Cursor/Frame");
            frameImage.raycastTarget = false;
            RectTransform frameRect = frameImage.rectTransform;
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = frameRect.offsetMax = Vector2.zero;

            slotRoots.Add(slotRt);
            slotImages.Add(img);
        }
    }

    void EnsureSelectedSkinsListRoot()
    {
        if (selectedSkinsListRoot != null)
            return;

        Transform parent = rootPanel != null
            ? rootPanel
            : root != null
                ? root.transform
                : transform;

        GameObject go = new("SelectedSkinsList", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        selectedSkinsListRoot = go.GetComponent<RectTransform>();
        selectedSkinsListRoot.anchorMin = new Vector2(0.5f, 0.5f);
        selectedSkinsListRoot.anchorMax = new Vector2(0.5f, 0.5f);
        selectedSkinsListRoot.pivot = new Vector2(0.5f, 0.5f);
    }

    void RebuildSelectedSkinsListVisuals()
    {
        EnsureSelectedSkinsListRoot();

        for (int i = selectedStatusVisuals.Count - 1; i >= 0; i--)
        {
            if (selectedStatusVisuals[i]?.root != null)
                Destroy(selectedStatusVisuals[i].root.gameObject);
        }

        selectedStatusVisuals.Clear();

        if (selectedSkinsListRoot == null)
            return;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState cursor = players[i];
            if (cursor == null)
                continue;

            GameObject entryGo = new($"SelectedSkin_P{cursor.playerId}", typeof(RectTransform));
            entryGo.transform.SetParent(selectedSkinsListRoot, false);
            RectTransform entryRt = entryGo.GetComponent<RectTransform>();

            GameObject cursorGo = new("Cursor", typeof(RectTransform), typeof(Image));
            cursorGo.transform.SetParent(entryRt, false);
            Image cursorImage = cursorGo.GetComponent<Image>();
            cursorImage.raycastTarget = false;
            cursorImage.preserveAspect = true;
            cursorImage.sprite = GetCursorSpriteForPlayer(cursor.playerId);

            GameObject imageGo = new("Character", typeof(RectTransform), typeof(Image));
            imageGo.transform.SetParent(entryRt, false);
            Image image = imageGo.GetComponent<Image>();
            image.raycastTarget = false;
            image.preserveAspect = true;

            selectedStatusVisuals.Add(new SelectedSkinStatusVisual
            {
                root = entryRt,
                cursorImage = cursorImage,
                image = image
            });
        }
    }

    void ClearSelectedSkinsListVisuals()
    {
        for (int i = selectedStatusVisuals.Count - 1; i >= 0; i--)
        {
            if (selectedStatusVisuals[i]?.root != null)
                Destroy(selectedStatusVisuals[i].root.gameObject);
        }

        selectedStatusVisuals.Clear();

        if (selectedSkinsListRoot != null)
            selectedSkinsListRoot.gameObject.SetActive(false);
    }

    void UpdateSelectedSkinsListVisuals()
    {
        EnsureSelectedSkinsListRoot();

        if (selectedSkinsListRoot == null)
            return;

        int count = Mathf.Min(players.Count, selectedStatusVisuals.Count);
        selectedSkinsListRoot.gameObject.SetActive(count > 0);

        float scale = Mathf.Max(0.01f, _currentUiScale);
        Vector2 cursorSize = GetGridCursorDisplaySize();
        Vector2 spriteSize = GetSkinSpriteDisplaySize();
        Vector2 entrySize = new(
            Mathf.Max(cursorSize.x, spriteSize.x),
            Mathf.Max(cursorSize.y, spriteSize.y)
        );
        float spacingPx = GetSelectedSkinsListSpacing(count, entrySize.x, scale);
        float totalWidth = count * entrySize.x + Mathf.Max(0, count - 1) * spacingPx;
        float startX = -totalWidth * 0.5f + entrySize.x * 0.5f;

        selectedSkinsListRoot.anchoredPosition = selectedSkinsListBaseAnchoredPos * scale;
        selectedSkinsListRoot.sizeDelta = new Vector2(totalWidth, entrySize.y);

        PlayerCursorState active = GetActiveSelectionCursor();

        for (int i = 0; i < count; i++)
        {
            PlayerCursorState cursor = players[i];
            SelectedSkinStatusVisual visual = selectedStatusVisuals[i];
            if (cursor == null || visual == null || visual.root == null)
                continue;

            bool isActive = active != null && ReferenceEquals(active, cursor);
            BomberCharacter character = cursor.confirmed
                ? cursor.selectedCharacter
                : GetCharacterAtSlot(cursor.index);
            BomberSkin skin = cursor.confirmed
                ? cursor.selected
                : GetCursorPalette(cursor);

            int frame = idleFrameIndex;
            if (cursor.confirmed)
            {
                int[] frames = GetEndStageFrames(character, skin);
                if (frames != null && frames.Length > 0)
                {
                    int frameIndex = Mathf.Clamp(cursor.endStageFrameIdx, 0, frames.Length - 1);
                    frame = frames[frameIndex];
                }
            }
            else if (isActive && IsSelectableCharacterUnlocked(character) && downFrames != null && downFrames.Length > 0)
            {
                frame = downFrames[Mathf.Clamp(downFrameIdx, 0, downFrames.Length - 1)];
            }

            visual.root.gameObject.SetActive(true);
            visual.root.anchorMin = new Vector2(0.5f, 0.5f);
            visual.root.anchorMax = new Vector2(0.5f, 0.5f);
            visual.root.pivot = new Vector2(0.5f, 0.5f);
            visual.root.anchoredPosition = new Vector2(startX + i * (entrySize.x + spacingPx), 0f);
            visual.root.sizeDelta = entrySize;
            visual.root.localScale = Vector3.one;

            if (visual.cursorImage != null)
            {
                RectTransform cursorRt = visual.cursorImage.rectTransform;
                cursorRt.anchorMin = new Vector2(0.5f, 0.5f);
                cursorRt.anchorMax = new Vector2(0.5f, 0.5f);
                cursorRt.pivot = new Vector2(0.5f, 0.5f);
                cursorRt.anchoredPosition = Vector2.zero;
                cursorRt.sizeDelta = cursorSize;

                visual.cursorImage.sprite = GetCursorSpriteForPlayer(cursor.playerId);
                Color cursorColor = Color.white;
                if (!cursor.confirmed)
                    cursorColor.a = isActive ? selectedSkinCurrentCursorAlpha : selectedSkinPendingCursorAlpha;
                visual.cursorImage.color = cursorColor;
                visual.cursorImage.enabled = visual.cursorImage.sprite != null;
            }

            if (visual.image != null)
            {
                RectTransform imageRt = visual.image.rectTransform;
                imageRt.anchorMin = new Vector2(0.5f, 0.5f);
                imageRt.anchorMax = new Vector2(0.5f, 0.5f);
                imageRt.pivot = new Vector2(0.5f, 0.5f);
                imageRt.anchoredPosition = new Vector2(0f, selectedSkinSpriteYOffset * scale);
                imageRt.sizeDelta = spriteSize;

                bool showPreview = cursor.confirmed || isActive;
                if (showPreview)
                    visual.image.sprite = GetSpriteByFrame(character, skin, frame) ?? GetIdleSprite(character, skin);
                Color imageColor = Color.white;
                if (!cursor.confirmed)
                    imageColor.a = selectedSkinPreviewAlpha;
                visual.image.color = imageColor;
                visual.image.enabled = showPreview && visual.image.sprite != null;
            }
        }
    }

    bool BattleModeBackPressed(PlayerInputManager input, int playerId)
    {
        int clampedPlayerId = Mathf.Clamp(playerId, GameSession.MinPlayerId, GameSession.MaxPlayerId);
        if (input == null)
            return false;

        bool held = Assets.Scripts.Netcode.BombermanNetworkManager.SelectionHeld(input, clampedPlayerId, PlayerAction.ActionB);
        if (!held)
        {
            battleBackReleaseRequired[clampedPlayerId] = false;
            return false;
        }

        if (battleBackReleaseRequired[clampedPlayerId])
            return false;

        if (!Assets.Scripts.Netcode.BombermanNetworkManager.SelectionDown(input, clampedPlayerId, PlayerAction.ActionB))
            return false;

        battleBackReleaseRequired[clampedPlayerId] = true;
        return true;
    }

    float GetSelectedSkinsListSpacing(int count, float entryWidth, float scale)
    {
        bool useCompactSpacing = count > 4;
        float defaultSpacing = useCompactSpacing
            ? selectedSkinEntryCompactSpacing
            : selectedSkinEntryBaseSpacing;
        float requestedSpacingPx = defaultSpacing * scale;

        if (!useCompactSpacing)
            return Mathf.Max(0f, requestedSpacingPx);

        float maxWidth = GetSelectedSkinsListMaxWidth();
        if (maxWidth <= 0f)
            return requestedSpacingPx;

        float maxSpacingToFit = (maxWidth - (count * entryWidth)) / Mathf.Max(1, count - 1);
        float finalSpacingPx = Mathf.Min(requestedSpacingPx, maxSpacingToFit);

        return finalSpacingPx;
    }

    float GetSelectedSkinsListMaxWidth()
    {
        RectTransform safeFrame = referenceRect != null
            ? referenceRect
            : rootPanel != null
                ? rootPanel
                : root != null
                    ? root.GetComponent<RectTransform>()
                    : null;

        if (safeFrame == null)
            return 0f;

        return Mathf.Max(1f, safeFrame.rect.width * Mathf.Clamp01(selectedSkinsListSafeFrameWidthRatio));
    }

    Sprite GetCursorSpriteForPlayer(int playerId)
    {
        int spriteIdx = Mathf.Clamp(playerId, GameSession.MinPlayerId, GameSession.MaxPlayerId) - 1;

        if (cursorSpriteByPlayer != null &&
            spriteIdx >= 0 &&
            spriteIdx < cursorSpriteByPlayer.Length &&
            cursorSpriteByPlayer[spriteIdx] != null)
        {
            return cursorSpriteByPlayer[spriteIdx];
        }

        return skinCursorPrefab != null && skinCursorPrefab.TryGetComponent(out Image prefabImage)
            ? prefabImage.sprite
            : null;
    }

    void UpdateAllCursorsToSelected()
    {
        PlayerCursorState activeCursor = GetActiveSelectionCursor();

        for (int i = 0; i < players.Count; i++)
        {
            var ps = players[i];
            if (ps.cursorRt == null)
                continue;

            if (activeCursor == null || !ReferenceEquals(activeCursor, ps))
            {
                ps.cursorRt.gameObject.SetActive(false);
                continue;
            }

            int idx = ps.index;

            if (idx < 0 || idx >= slotRoots.Count || slotRoots[idx] == null)
            {
                ps.cursorRt.gameObject.SetActive(false);
                continue;
            }

            var slotRt = slotRoots[idx];

            ps.cursorRt.gameObject.SetActive(true);
            ps.cursorRt.SetParent(slotRt, false);
            ps.cursorRt.SetAsLastSibling();

            ps.cursorRt.anchorMin = new Vector2(0.5f, 0.5f);
            ps.cursorRt.anchorMax = new Vector2(0.5f, 0.5f);
            ps.cursorRt.pivot = new Vector2(0.5f, 0.5f);
            ps.cursorRt.anchoredPosition = Vector2.zero;
            ps.cursorRt.sizeDelta = slotRt.rect.size;
            ps.portraitCursor.Refresh(GetCharacterAtSlot(idx), GetCursorPalette(ps), slotRt.rect.size);
            ps.cursorRt.localScale = Vector3.one;
            ps.cursorRt.localRotation = Quaternion.identity;
        }
    }

    void CycleOverlappedCursors()
    {
        overlapZTick++;

        for (int slot = 0; slot < slotRoots.Count; slot++)
        {
            var slotRt = slotRoots[slot];
            if (slotRt == null)
                continue;

            List<PlayerCursorState> here = null;

            for (int i = 0; i < players.Count; i++)
            {
                var ps = players[i];
                if (ps.cursorRt == null)
                    continue;
                if (!ps.cursorRt.gameObject.activeSelf)
                    continue;

                int idx = ps.confirmed ? ps.selectedIndex : ps.index;
                if (idx != slot)
                    continue;

                here ??= new List<PlayerCursorState>(4);
                here.Add(ps);
            }

            if (here == null || here.Count <= 1)
                continue;

            int n = here.Count;
            int shift = overlapZTick % n;

            for (int k = 0; k < n; k++)
            {
                int pick = (k + shift) % n;
                var ps = here[pick];
                if (ps.cursorRt == null)
                    continue;
                ps.cursorRt.SetSiblingIndex(1 + k);
            }
        }
    }

    void PlaySfx(AudioClip clip, float volume)
    {
        RecordOnlineSound(clip, volume);
        if (clip == null)
            return;

        var music = GameMusicController.Instance;
        if (music == null)
            return;

        music.PlaySfx(clip, volume);
    }

    void StartSelectMusic()
    {
        var music = GameMusicController.Instance;
        if (music == null || selectMusic == null)
            return;

        if (!capturedPreviousMusic)
        {
            var src = music.GetComponent<AudioSource>();
            if (src != null)
            {
                previousClip = src.clip;
                previousVolume = src.volume;
                previousLoop = src.loop;
                capturedPreviousMusic = true;
            }
        }

        PreloadSelectMusic();

        if (selectMusicLoop != null)
        {
            music.PlayMusicIntroThenLoop(
                selectMusic,
                selectMusicVolume,
                selectMusicLoop,
                selectMusicVolume);
            return;
        }

        music.PlayMusic(selectMusic, selectMusicVolume, loopSelectMusic);
    }

    void PreloadSelectMusic()
    {
        if (selectMusic != null && selectMusic.loadState == AudioDataLoadState.Unloaded)
            selectMusic.LoadAudioData();

        if (selectMusicLoop != null && selectMusicLoop.loadState == AudioDataLoadState.Unloaded)
            selectMusicLoop.LoadAudioData();
    }

    void StopSelectMusicAndRestorePrevious(bool restorePrevious)
    {
        var music = GameMusicController.Instance;
        if (music == null)
            return;

        if (!restorePrevious)
        {
            music.StopMusic();
            return;
        }

        if (!capturedPreviousMusic)
        {
            music.StopMusic();
            return;
        }

        if (previousClip != null)
            music.PlayMusic(previousClip, previousVolume, previousLoop);
        else
            music.StopMusic();
    }

    Sprite GetIdleSprite(BomberCharacter character, BomberSkin skin)
    {
        var key = (character, skin);
        if (idleCache.TryGetValue(key, out var cached))
            return cached;

        var s = GetSpriteByFrame(character, skin, idleFrameIndex);
        idleCache[key] = s;
        return s;
    }

    Sprite GetSpriteByFrame(BomberCharacter character, BomberSkin skin, int frameIndex)
    {
        var map = GetOrBuildFrameMap(character, skin);
        if (map == null)
            return null;

        if (map.TryGetValue(frameIndex, out var sprite))
            return sprite;

        // Custom scene animation frames can still refer to the complete sheet.
        map = GetOrBuildFrameMap(character, skin, true);
        return map.TryGetValue(frameIndex, out sprite) ? sprite : null;
    }

    Dictionary<int, Sprite> GetOrBuildFrameMap(BomberCharacter character, BomberSkin skin, bool fullSheet = false)
    {
        var cacheKey = (character, skin);
        if ((!fullSheet || fullPreviewSheets.Contains(cacheKey)) &&
            sheetFrameCache.TryGetValue(cacheKey, out var map))
            return map;

        string spritesResourcesPath = BomberSkinResourceCatalog.GetGeneratedResourcesPath(character);
        string sheetName = BomberSkinResourceCatalog.GetSheetName(character, skin);
        string sheetPath = $"{spritesResourcesPath}/{sheetName}";
        var sprites = fullSheet ? null : Resources.LoadAll<Sprite>($"SelectionPreviews/{sheetName}");
        if (sprites == null || sprites.Length == 0)
        {
            // Generated palette sheets import as one sprite: take the frames the players use.
            fullPreviewSheets.Add(cacheKey);
            map = new Dictionary<int, Sprite>();
            foreach (var frame in PlayerBomberSkinController.GetSheetFrames(sheetPath))
                if (frame.Value != null)
                    map[frame.Key] = frame.Value;
            sheetFrameCache[cacheKey] = map;
            return map;
        }

        map = new Dictionary<int, Sprite>();

        if (sprites != null && sprites.Length > 0)
        {
            for (int i = 0; i < sprites.Length; i++)
            {
                var sp = sprites[i];
                if (sp == null)
                    continue;

                string n = sp.name;
                int u = n.LastIndexOf('_');

                if (u < 0 || u >= n.Length - 1)
                    continue;

                if (int.TryParse(n.Substring(u + 1), out int idx))
                {
                    if (!map.ContainsKey(idx))
                        map.Add(idx, sp);
                }
            }
        }

        sheetFrameCache[cacheKey] = map;
        return map;
    }

    void SetFadeAlpha(float a)
    {
        if (fadeImage == null)
            return;

        var c = fadeImage.color;
        c.a = a;
        fadeImage.color = c;
    }

    void OnValidate()
    {
        EnsureSelectableCharacters();
    }

    IEnumerator FadeInRoutine()
    {
        yield return Assets.Scripts.Netcode.BombermanNetworkManager.WaitForOnlineSceneReady();
        if (Assets.Scripts.Netcode.BombermanNetworkManager.IsMenuObserver) yield break;
        if (fadeImage == null)
            yield break;

        float duration = Mathf.Max(0.001f, fadeDuration);
        float t = 0f;

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float a = 1f - Mathf.Clamp01(t / duration);
            SetFadeAlpha(a);
            yield return null;
        }

        SetFadeAlpha(0f);
        fadeImage.gameObject.SetActive(false);
    }

    IEnumerator FadeOutRoutine()
    {
        if (fadeImage == null)
            yield break;

        fadeImage.gameObject.SetActive(true);
        fadeImage.transform.SetAsLastSibling();
        SetFadeAlpha(0f);

        float duration = Mathf.Max(0.001f, fadeDuration);
        float t = 0f;

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float a = Mathf.Clamp01(t / duration);
            SetFadeAlpha(a);
            yield return null;
        }

        SetFadeAlpha(1f);
    }

    int MoveLeftWrap(int current)
    {
        int columnCount = VisibleColumnCount;
        int col = current % columnCount;
        int rowStart = current - col;

        if (col > 0)
            return current - 1;

        int lastInRow = Mathf.Min(rowStart + (columnCount - 1), SelectableSlotCount - 1);
        return lastInRow;
    }

    int MoveRightWrap(int current)
    {
        int columnCount = VisibleColumnCount;
        int col = current % columnCount;
        int rowStart = current - col;
        int rowEnd = Mathf.Min(rowStart + (columnCount - 1), SelectableSlotCount - 1);

        if (current < rowEnd)
            return current + 1;

        return rowStart;
    }

    int MoveUpWrap(int current)
    {
        int columnCount = VisibleColumnCount;
        int col = current % columnCount;
        int count = SelectableSlotCount;

        int prev = current - columnCount;
        if (prev >= 0)
            return prev;

        int lastRowStart = ((count - 1) / columnCount) * columnCount;
        int candidate = lastRowStart + col;

        while (candidate >= count)
            candidate -= columnCount;

        return Mathf.Clamp(candidate, 0, count - 1);
    }

    int MoveDownWrap(int current)
    {
        int columnCount = VisibleColumnCount;
        int col = current % columnCount;
        int count = SelectableSlotCount;

        int next = current + columnCount;
        if (next < count)
            return next;

        int candidate = col;

        while (candidate >= count)
            candidate -= columnCount;

        return Mathf.Clamp(candidate, 0, count - 1);
    }

    Canvas GetRootCanvas()
    {
        if (root != null)
            return root.GetComponentInParent<Canvas>();

        return GetComponentInParent<Canvas>();
    }

    Camera GetMainCameraSafe()
    {
        var cam = Camera.main;
        if (cam != null)
            return cam;

        var any = FindAnyObjectByType<Camera>();
        return any;
    }

    Rect GetReferencePixelRect(out string source)
    {
        var canvas = GetRootCanvas();
        if (canvas == null)
        {
            source = "NO_CANVAS";
            return new Rect(0, 0, Screen.width, Screen.height);
        }

        RectTransform rt = referenceRect;
        if (rt == null)
        {
            if (rootPanel != null) rt = rootPanel;
            else if (root != null) rt = root.GetComponent<RectTransform>();
        }

        if (rt == null)
        {
            source = "FALLBACK_SCREEN";
            return new Rect(0, 0, Screen.width, Screen.height);
        }

        source = rt.name;

        Rect px = RectTransformUtility.PixelAdjustRect(rt, canvas);
        if (px.width <= 1f || px.height <= 1f)
        {
            var r = rt.rect;
            px = new Rect(0, 0, r.width, r.height);
            source += "+rt.rect";
        }
        else
        {
            source += "+PixelAdjustRect";
        }

        return px;
    }

    float ComputeUiScaleForRect(float usedW, float usedH, out int baseScaleInt)
    {
        baseScaleInt = 1;

        if (!dynamicScale)
            return 1f;

        float sx = usedW / Mathf.Max(1f, referenceWidth);
        float sy = usedH / Mathf.Max(1f, referenceHeight);

        float baseScaleRaw = Mathf.Min(sx, sy);
        float baseScaleForUi = useIntegerUpscale ? Mathf.Floor(baseScaleRaw) : baseScaleRaw;
        if (baseScaleForUi < 1f)
            baseScaleForUi = 1f;

        baseScaleInt = Mathf.Max(1, Mathf.RoundToInt(baseScaleForUi));

        float normalized = baseScaleInt / Mathf.Max(1f, designUpscale);
        float ui = normalized * Mathf.Max(0.01f, extraScaleMultiplier);
        ui = Mathf.Clamp(ui, minScale, maxScale);
        return ui;
    }

    static bool ApproximatelyRect(Rect a, Rect b)
    {
        return
            Mathf.Abs(a.x - b.x) < 0.01f &&
            Mathf.Abs(a.y - b.y) < 0.01f &&
            Mathf.Abs(a.width - b.width) < 0.01f &&
            Mathf.Abs(a.height - b.height) < 0.01f;
    }

    void CaptureBaseValuesIfNeeded()
    {
        if (_baseValuesCaptured)
            return;

        _baseCellSize = cellSize;
        _baseSpacing = spacing;
        _baseCursorPadding = cursorPadding;
        _baseEndStageYOffset = endStageYOffset;
        _baseValuesCaptured = true;
    }

    void ApplyDynamicScaleIfNeeded(bool force = false)
    {
        CaptureBaseValuesIfNeeded();
        ApplyAutoFixesIfEnabled();

        int sw = Screen.width;
        int sh = Screen.height;

        var cam = GetMainCameraSafe();
        Rect camRect = cam != null ? cam.rect : new Rect(0, 0, 1, 1);

        Rect refPx = GetReferencePixelRect(out string refSource);

        bool changed =
            force ||
            sw != _lastScreenW ||
            sh != _lastScreenH ||
            camRect != _lastCameraRect ||
            !ApproximatelyRect(refPx, _lastRefPixelRect);

        if (!changed)
            return;

        _lastScreenW = sw;
        _lastScreenH = sh;
        _lastCameraRect = camRect;
        _lastRefPixelRect = refPx;

        _currentUiScale = ComputeUiScaleForRect(refPx.width, refPx.height, out _currentBaseScaleInt);

        cellSize = _baseCellSize * _currentUiScale;
        spacing = _baseSpacing * _currentUiScale;
        cursorPadding = _baseCursorPadding * _currentUiScale;
        endStageYOffset = _baseEndStageYOffset * _currentUiScale;

        ApplyScaledLayout();
        ApplyUnlockHintVisualStyle();

        float bottomOffset;
        if (referenceRect != null)
            bottomOffset = referenceRect.rect.height * unlockHintBottomPercentOfReferenceHeight;
        else
            bottomOffset = unlockHintBottomMargin * _currentUiScale;

        if (unlockHintRect != null)
        {
            unlockHintRect.anchoredPosition = new Vector2(0f, bottomOffset);
            unlockHintRect.sizeDelta = new Vector2(
                unlockHintWidth * _currentUiScale,
                unlockHintHeight * _currentUiScale
            );
        }

    }

    void ApplyScaledLayout()
    {
        if (gridRoot == null)
            return;

        if (gridRoot.TryGetComponent<GridLayoutGroup>(out var grid))
        {
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = VisibleColumnCount;
            grid.cellSize = cellSize;
            grid.spacing = spacing;
        }

        ApplySkinSpriteDisplaySizes();

        var gridRt = gridRoot as RectTransform;
        if (gridRt != null)
        {
            gridRt.anchorMin = new Vector2(0.5f, 0.5f);
            gridRt.anchorMax = new Vector2(0.5f, 0.5f);
            gridRt.pivot = new Vector2(0.5f, 0.5f);
            gridRt.anchoredPosition = gridBaseAnchoredPos * _currentUiScale;

            int visibleColumns = VisibleColumnCount;
            int rows = Mathf.CeilToInt(SelectableSlotCount / (float)visibleColumns);
            float totalW = visibleColumns * cellSize.x + (visibleColumns - 1) * spacing.x;
            float totalH = rows * cellSize.y + (rows - 1) * spacing.y;

            gridRt.sizeDelta = new Vector2(totalW, totalH);
        }
    }

    Vector2 GetSkinSpriteDisplaySize()
    {
        return cellSize * Mathf.Max(0.1f, skinSpriteScaleMultiplier);
    }

    public float GetPreviewMovementFrameSeconds()
    {
        return Mathf.Max(0.01f, downFrameTime);
    }

    public Vector2 GetPreviewSkinDisplaySize()
    {
        ApplyDynamicScaleIfNeeded();
        return GetSkinSpriteDisplaySize();
    }

    Vector2 GetGridCursorDisplaySize()
    {
        return new Vector2(
            cellSize.x * cursorSizeMultiplier.x,
            cellSize.y * cursorSizeMultiplier.y
        ) + cursorPadding;
    }

    void ApplySkinSpriteDisplaySizes()
    {
        Vector2 displaySize = cellSize;

        for (int i = 0; i < slotImages.Count; i++)
        {
            Image img = slotImages[i];
            if (img == null || img.rectTransform == null)
                continue;

            RectTransform imgRt = img.rectTransform;
            imgRt.anchorMin = new Vector2(0.5f, 0.5f);
            imgRt.anchorMax = new Vector2(0.5f, 0.5f);
            imgRt.pivot = new Vector2(0.5f, 0.5f);
            imgRt.sizeDelta = displaySize;
        }
    }

    void ApplyAutoFixesIfEnabled()
    {
        if (forceRootPanelStretchToParent && rootPanel != null)
            StretchToParent(rootPanel);

        if (forceBackgroundStretchToRootPanel && backgroundImage != null)
            StretchToParent(backgroundImage.rectTransform);
    }

    static void StretchToParent(RectTransform rt)
    {
        if (rt == null)
            return;

        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
    }

    void ResetBackgroundSpriteSwap()
    {
        _backgroundSpriteIndex = 0;
        _backgroundSwapTimer = 0f;
    }

    void TickBackgroundSpriteSwap()
    {
        if (backgroundImage == null)
            return;

        if (backgroundSprites == null || backgroundSprites.Length == 0)
            return;

        if (backgroundSprites.Length == 1)
        {
            if (backgroundImage.sprite != backgroundSprites[0])
                backgroundImage.sprite = backgroundSprites[0];
            return;
        }

        _backgroundSwapTimer += Time.unscaledDeltaTime;

        if (_backgroundSwapTimer < Mathf.Max(0.01f, backgroundSwapInterval))
            return;

        _backgroundSwapTimer = 0f;
        _backgroundSpriteIndex++;

        if (_backgroundSpriteIndex >= backgroundSprites.Length)
        {
            if (backgroundSwapLoop)
                _backgroundSpriteIndex = 0;
            else
                _backgroundSpriteIndex = backgroundSprites.Length - 1;
        }

        ApplyCurrentBackgroundSprite();
    }

    void ApplyCurrentBackgroundSprite()
    {
        if (backgroundImage == null)
            return;

        if (backgroundSprites == null || backgroundSprites.Length == 0)
            return;

        _backgroundSpriteIndex = Mathf.Clamp(_backgroundSpriteIndex, 0, backgroundSprites.Length - 1);

        if (backgroundSprites[_backgroundSpriteIndex] != null)
            backgroundImage.sprite = backgroundSprites[_backgroundSpriteIndex];
    }

    void EnsureUnlockHintText()
    {
        if (root == null)
            return;

        if (unlockHintText == null)
        {
            GameObject go = new GameObject("UnlockHintText", typeof(RectTransform));
            go.transform.SetParent(root.transform, false);

            unlockHintText = go.AddComponent<TextMeshProUGUI>();
            unlockHintText.raycastTarget = false;

        }

        unlockHintRect = unlockHintText.rectTransform;

        unlockHintRect.anchorMin = new Vector2(0.5f, 0f);
        unlockHintRect.anchorMax = new Vector2(0.5f, 0f);
        unlockHintRect.pivot = new Vector2(0.5f, 0f);

        float bottomOffset = 0f;

        if (referenceRect != null)
            bottomOffset = referenceRect.rect.height * unlockHintBottomPercentOfReferenceHeight;
        else
            bottomOffset = unlockHintBottomMargin * _currentUiScale;

        unlockHintRect.anchoredPosition = new Vector2(0f, bottomOffset);
        unlockHintRect.sizeDelta = new Vector2(
            unlockHintWidth * _currentUiScale,
            unlockHintHeight * _currentUiScale
        );
        unlockHintRect.localScale = Vector3.one;

        if (unlockHintFontAsset == null)
            unlockHintFontAsset = Resources.Load<TMP_FontAsset>("Font/Retro Gaming SDF");

        ApplyUnlockHintVisualStyle();

        unlockHintText.text = string.Empty;
        unlockHintText.gameObject.SetActive(false);
        _lastUnlockHintMessage = string.Empty;

    }

    void ApplyUnlockHintVisualStyle()
    {
        if (unlockHintText == null)
            return;

        if (unlockHintFontAsset == null)
            unlockHintFontAsset = Resources.Load<TMP_FontAsset>("Font/Retro Gaming SDF");

        if (unlockHintFontAsset != null)
            unlockHintText.font = unlockHintFontAsset;

        unlockHintText.alignment = TextAlignmentOptions.Center;
        unlockHintText.textWrappingMode = TextWrappingModes.Normal;
        unlockHintText.overflowMode = TextOverflowModes.Overflow;
        unlockHintText.extraPadding = true;
        unlockHintText.fontSize = Mathf.Clamp(Mathf.RoundToInt(unlockHintFontSize * _currentUiScale), 8, 300);
        unlockHintText.color = unlockHintFaceColor;
        unlockHintText.margin = Vector4.zero;
        unlockHintText.raycastTarget = false;

        if (forceUnlockHintBold)
            unlockHintText.fontStyle |= FontStyles.Bold;
        else
            unlockHintText.fontStyle &= ~FontStyles.Bold;

        Material runtimeMat = GetOrCreateUnlockHintRuntimeMaterial();
        ApplyUnlockHintMaterialStyle(runtimeMat);

        if (runtimeMat != null)
            unlockHintText.fontMaterial = runtimeMat;

        unlockHintText.UpdateMeshPadding();
        unlockHintText.ForceMeshUpdate();
        unlockHintText.SetVerticesDirty();
    }

    Material GetOrCreateUnlockHintRuntimeMaterial()
    {
        if (unlockHintText == null)
            return null;

        if (unlockHintRuntimeMaterial != null)
            return unlockHintRuntimeMaterial;

        Material baseMat = null;

        if (unlockHintFontMaterialPreset != null)
            baseMat = unlockHintFontMaterialPreset;
        else if (unlockHintText.fontSharedMaterial != null)
            baseMat = unlockHintText.fontSharedMaterial;
        else if (unlockHintText.font != null)
            baseMat = unlockHintText.font.material;

        if (baseMat == null)
            return null;

        unlockHintRuntimeMaterial = new Material(baseMat);
        unlockHintRuntimeMaterial.name = baseMat.name + "_SkinUnlockHintRuntime";
        return unlockHintRuntimeMaterial;
    }

    void ApplyUnlockHintMaterialStyle(Material mat)
    {
        if (mat == null)
            return;

        TrySetColor(mat, "_FaceColor", unlockHintFaceColor);

        if (useUnlockHintOutline)
        {
            TrySetColor(mat, "_OutlineColor", unlockHintOutlineColor);
            TrySetFloat(mat, "_OutlineWidth", unlockHintOutlineWidth);
            TrySetFloat(mat, "_OutlineSoftness", unlockHintOutlineSoftness);
        }
        else
        {
            TrySetFloat(mat, "_OutlineWidth", 0f);
            TrySetFloat(mat, "_OutlineSoftness", 0f);
        }

        TrySetFloat(mat, "_FaceDilate", unlockHintFaceDilate);
        TrySetFloat(mat, "_FaceSoftness", unlockHintFaceSoftness);

        if (enableUnlockHintUnderlay)
        {
            TrySetColor(mat, "_UnderlayColor", unlockHintUnderlayColor);
            TrySetFloat(mat, "_UnderlayDilate", unlockHintUnderlayDilate);
            TrySetFloat(mat, "_UnderlaySoftness", unlockHintUnderlaySoftness);
            TrySetFloat(mat, "_UnderlayOffsetX", unlockHintUnderlayOffsetX);
            TrySetFloat(mat, "_UnderlayOffsetY", unlockHintUnderlayOffsetY);
        }
        else
        {
            TrySetFloat(mat, "_UnderlayDilate", 0f);
            TrySetFloat(mat, "_UnderlaySoftness", 0f);
            TrySetFloat(mat, "_UnderlayOffsetX", 0f);
            TrySetFloat(mat, "_UnderlayOffsetY", 0f);
        }
    }

    void ShowUnlockHint(string message)
    {
        EnsureUnlockHintText();

        if (unlockHintText == null)
            return;

        if (string.IsNullOrWhiteSpace(message))
        {
            HideUnlockHintImmediate();
            return;
        }

        ApplyUnlockHintVisualStyle();

        LocalizedTmpFontFallback.Apply(unlockHintText);
        unlockHintText.text = message;
        unlockHintText.gameObject.SetActive(true);
        unlockHintText.transform.SetAsLastSibling();

        if (unlockHintRect != null)
        {
            float width = unlockHintWidth * _currentUiScale;
            float baseHeight = unlockHintHeight * _currentUiScale;

            unlockHintRect.sizeDelta = new Vector2(width, baseHeight);

            unlockHintText.ForceMeshUpdate();

            float preferredHeight = unlockHintText.GetPreferredValues(message, width, 0f).y;
            float minHeight = unlockHintMinHeight * _currentUiScale;
            float finalHeight = Mathf.Max(minHeight, preferredHeight);

            unlockHintRect.sizeDelta = new Vector2(width, finalHeight);

        }

        _lastUnlockHintMessage = message;
    }

    void HideUnlockHintImmediate()
    {
        if (unlockHintText == null)
            return;

        unlockHintText.text = string.Empty;
        unlockHintText.gameObject.SetActive(false);
        _lastUnlockHintMessage = string.Empty;
    }

    PlayerCursorState GetLowestUnconfirmedCursor()
    {
        if (players == null || players.Count == 0)
            return null;

        PlayerCursorState lowest = null;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerCursorState ps = players[i];

            if (ps == null)
                continue;

            if (ps.confirmed)
                continue;

            if (ps.index < 0 || ps.index >= SelectableSlotCount)
                continue;

            if (lowest == null || ps.playerId < lowest.playerId)
                lowest = ps;
        }

        return lowest;
    }

    void UpdateUnlockHint()
    {
        if (unlockHintText == null)
            return;

        PlayerCursorState hintCursor = GetLowestUnconfirmedCursor();

        if (hintCursor == null)
        {
            HideUnlockHintImmediate();
            return;
        }

        int index = hintCursor.index;

        if (index < 0 || index >= SelectableSlotCount)
        {
            HideUnlockHintImmediate();
            return;
        }

        BomberCharacter character = GetCharacterAtSlot(index);

        if (IsSelectableCharacterUnlocked(character))
        {
            HideUnlockHintImmediate();
            return;
        }

        string hint = SkinUnlockHintCatalog.GetHint(BomberSkinResourceCatalog.GetCharacterFolderName(character));

        if (string.IsNullOrWhiteSpace(hint))
        {
            HideUnlockHintImmediate();
            return;
        }

        if (_lastUnlockHintMessage == hint && unlockHintText.gameObject.activeSelf)
            return;

        ShowUnlockHint(hint);
    }

    static void TrySetFloat(Material mat, string prop, float value)
    {
        if (mat != null && mat.HasProperty(prop))
            mat.SetFloat(prop, value);
    }

    static void TrySetColor(Material mat, string prop, Color value)
    {
        if (mat != null && mat.HasProperty(prop))
            mat.SetColor(prop, value);
    }

}
