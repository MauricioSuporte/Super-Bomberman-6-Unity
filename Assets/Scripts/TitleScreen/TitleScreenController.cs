using System.Collections;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class TitleScreenController : MonoBehaviour
{
    [Header("Menu Box (BASE @ designUpscale)")]
    [SerializeField] Vector2 menuBoxSize = new(520f, 260f);

    Coroutine _stabilizedRefreshRoutine;

    int _lastScreenWidth = -1;
    int _lastScreenHeight = -1;
    Vector2 _lastReferenceRectSize = new(-1f, -1f);

    [Header("Menu SFX")]
    public AudioClip moveOptionSfx;
    [Range(0f, 1f)] public float moveOptionVolume = 1f;

    public AudioClip selectOptionSfx;
    [Range(0f, 1f)] public float selectOptionVolume = 1f;

    [Header("Back SFX")]
    [SerializeField] AudioClip backOptionSfx;
    [SerializeField, Range(0f, 1f)] float backOptionVolume = 1f;

    [Header("Denied SFX")]
    [SerializeField] AudioClip deniedOptionSfx;
    [SerializeField, Range(0f, 1f)] float deniedOptionVolume = 1f;

    [Header("Reset Save SFX")]
    [SerializeField] AudioClip resetSaveCompletedSfx;
    [SerializeField, Range(0f, 1f)] float resetSaveCompletedVolume = 1f;

    [Header("Reset Save Message")]
    [SerializeField] string resetSaveCompletedMessage = "SAVE DATA ERASED";
    [SerializeField] float resetSaveCompletedShowSeconds = 2f;

    [Header("UI / Title")]
    public RawImage titleScreenRawImage;

    [Tooltip("Sprite 256x224 para a tela de título (pixel perfect).")]
    [SerializeField] Sprite titleScreenSprite;

    [Header("Menu Text (TMP)")]
    public TMP_Text menuText;

    [Header("Localized Font Fallback")]
    [SerializeField] TMP_FontAsset japaneseFallbackFontAsset;
    [SerializeField] string[] japaneseFallbackOsFontNames =
    {
        "Yu Gothic",
        "Yu Gothic UI",
        "Yu Mincho",
        "Meiryo",
        "Meiryo UI",
        "MS Gothic",
        "MS UI Gothic",
        "MS Mincho",
        "Noto Sans CJK JP",
        "Noto Sans JP",
        "Segoe UI",
        "Arial",
        "Liberation Sans"
    };
    [SerializeField, Min(16)] int japaneseFallbackSamplingPointSize = 90;

    [Header("Reference Frame (SafeFrame4x3)")]
    [SerializeField] RectTransform referenceRect;

    [Header("Layout Root (use SafeFrame4x3)")]
    [SerializeField] RectTransform layoutRoot;

    [Header("Menu Layout (BASE @ designUpscale)")]
    [SerializeField] Vector2 menuAnchoredPos = new(-91.2f, 60f);
    [SerializeField] int menuFontSize = 46;

    [Header("Extra Offsets (BASE @ designUpscale)")]
    [SerializeField] float menuExtraYOffset = -180f;
    [SerializeField] float pushStartExtraYOffset = 0f;

    [Header("Menu Centering")]
    [SerializeField] bool forceMenuCenterX = true;

    [Header("Dynamic Scale (relative ao layoutRoot)")]
    [SerializeField] bool dynamicScale = true;
    [SerializeField] int referenceWidth = 256;
    [SerializeField] int referenceHeight = 224;
    [SerializeField, Min(1)] int designUpscale = 4;
    [SerializeField, Min(0.01f)] float extraScaleMultiplier = 1f;
    [SerializeField, Min(0.01f)] float minScale = 0.5f;
    [SerializeField, Min(0.01f)] float maxScale = 10f;

    [Header("Text Style (SB5-like)")]
    [SerializeField] bool forceBold = true;

    [Header("Outline (TMP SDF)")]
    [SerializeField] Color outlineColor = Color.black;
    [SerializeField, Range(0f, 1f)] float outlineWidth = 0.35f;
    [SerializeField, Range(0f, 1f)] float outlineSoftness = 0.05f;

    [Header("Face Thickness (TMP SDF)")]
    [SerializeField, Range(-1f, 1f)] float faceDilate = 0.18f;
    [SerializeField, Range(0f, 1f)] float faceSoftness = 0.02f;

    [Header("Underlay (Shadow)")]
    [SerializeField] bool enableUnderlay = false;
    [SerializeField] Color underlayColor = new(0f, 0f, 0f, 1f);
    [SerializeField, Range(-1f, 1f)] float underlayDilate = 0.05f;
    [SerializeField, Range(0f, 1f)] float underlaySoftness = 0.2f;
    [SerializeField, Range(-2f, 2f)] float underlayOffsetX = 0f;
    [SerializeField, Range(-2f, 2f)] float underlayOffsetY = -0.2f;

    [Header("Video Settings")]
    [SerializeField] bool allowVideoMenu = true;
    [SerializeField] bool defaultFullscreen = true;
    [SerializeField] int defaultWindowSizeMultiplier = 4;
    [SerializeField] int[] windowSizeMultipliers = new[] { 2, 3, 4, 5, 6, 7, 8 };

    [Header("Video Values (Separate TMP)")]
    [SerializeField] TextMeshProUGUI videoValuesText;
    [SerializeField] float videoValuesRightPadding = 100f;

    [Header("Audio")]
    public AudioClip titleMusic;
    [Range(0f, 1f)] public float titleMusicVolume = 1f;

    [Header("Exit")]
    public float exitDelayRealtime = 1f;

    [Header("Start Game Timing")]
    [SerializeField] float startGameFadeOutDuration = 0.25f;

    [Header("Cursor")]
    public AnimatedSpriteRenderer cursorRenderer;
    [SerializeField] TitleScreenCursorEyeIdle cursorEyeIdle;
    [SerializeField] TitleScreenCursorConfirmAnimator cursorConfirmAnimator;
    [SerializeField] TitleScreenCursorDeniedAnimator cursorDeniedAnimator;
    [SerializeField] Image cursorHeadImage;
    [SerializeField] Sprite cursorDefaultHead;
    [SerializeField] Sprite[] cursorConfirmHeadFrames;
    [SerializeField] Vector2 cursorOffset = new(-28f, 5f);

    [Header("Cursor Scaling")]
    [SerializeField] bool scaleCursorWithUi = true;

    [Header("Push Start (TMP)")]
    [SerializeField] TextMeshProUGUI pushStartText;
    [SerializeField] string pushStartLabel = "PUSH START BUTTON";
    [SerializeField] string pushStartHex = "#FFA621";
    [SerializeField] int pushStartFontSize = 46;
    [SerializeField] float pushStartBlinkInterval = 1f;
    [SerializeField] float pushStartYOffset = 18f;

    [Header("Footer Message (TMP)")]
    [SerializeField] TextMeshProUGUI footerText;
    [SerializeField] int footerFontSize = 36;
    [SerializeField] float footerOffsetFromLastLineY = -40f;

    [Header("Version Label (TMP)")]
    [SerializeField] bool showVersionLabel = true;
    [SerializeField] TextMeshProUGUI versionText;
    [Tooltip("{0} é substituído por Application.version (bundleVersion em Project Settings).")]
    [SerializeField] string versionLabelFormat = "DEMO v{0}";
    [Tooltip("Cor RGB do rótulo (sem #). Combina com o menu (FFFFE7 = branco quente).")]
    [SerializeField] string versionLabelRgb = "FFFFE7";
    [SerializeField, Range(0f, 1f)] float versionLabelAlpha = 0.9f;
    [SerializeField] int versionLabelFontSize = 26;
    [Tooltip("Margem inferior (usa Y; X é ignorado quando centralizado), em unidades BASE @ designUpscale.")]
    [SerializeField] Vector2 versionLabelMargin = new(14f, 12f);

    [Header("Boss Rush Lock")]
    [SerializeField] bool forceBossRushUnlocked = true;
    [SerializeField, Range(0.05f, 1f)] float bossRushLockedAlpha = 0.35f;
    [SerializeField] string bossRushLockedMessage = "UNLOCKED BY CLEARING ALL STAGES";
    [SerializeField] string bossRushLockedMessageHex = "#FF3B30";
    [SerializeField] TextMeshProUGUI bossRushLockedText;
    [SerializeField] int bossRushLockedFontSize = 34;
    [SerializeField] float bossRushLockedBottomMargin = 64f;
    [SerializeField] float bossRushLockedShowSeconds = 2f;

    [Header("Controls Scene")]
    [SerializeField] string controlsSceneName = "ControlsMenu";

    [Header("Mouse / Touch")]
    [SerializeField] bool allowMouseInteraction = true;
    [SerializeField] bool allowRightClickBack = true;

    [Header("Title Intro")]
    [SerializeField] TitleScreenVerticalPanIntro titleIntroPan;
    [SerializeField] TitleScreenDropIntro titleLogoIntro;
    [SerializeField] bool hideMenuAfterIntro = false;

    public bool ControlsRequested { get; private set; }
    public bool Running { get; private set; }
    public bool NormalGameRequested { get; private set; }
    public bool BossRushRequested { get; private set; }
    public bool BattleModeRequested { get; private set; }
    public bool RogueRequested { get; private set; }
    public bool EndlessRequested { get; private set; }
    public bool StageCreatorRequested { get; private set; }
    public bool OnlineRequested { get; private set; }
    public bool AchievementsRequested { get; private set; }
    public bool ExitRequested { get; private set; }
    public bool DemoRequested { get; private set; }

    bool bossRushInspectorDefaultUnlocked;
    public bool BossRushInspectorOverrideUnlocked => bossRushInspectorDefaultUnlocked;
    bool IsVideoMenuAvailable => allowVideoMenu;

    Vector2 _lastMouseScreenPosition;
    bool _hasLastMouseScreenPosition;

    enum MenuMode
    {
        Main = 0,
        PlayerCount = 1,
        Options = 2,
        Video = 3,
        ResetSaveConfirm = 4,
        GameModes = 5,
        Language = 6,
        Sound = 7, Online, Chat, Battle
    }

    enum StartFlowMode
    {
        None = 0,
        Normal = 1,
        BossRush = 2
    }

    struct PointerState
    {
        public bool valid;
        public Vector2 screenPosition;
        public bool pressedThisFrame;
        public bool secondaryPressedThisFrame;
    }

    MenuMode menuMode = MenuMode.Main;
    StartFlowMode pendingStartFlow = StartFlowMode.None;

    const int MAIN_IDX_GAME_MODES = 0;
    const int MAIN_IDX_ACHIEVEMENTS = 1;
    const int MAIN_IDX_OPTIONS = 2;

    const int GAME_MODE_IDX_NORMAL = 0;
    const int GAME_MODE_IDX_BATTLE = 1;
    const int GAME_MODE_IDX_ROGUE = 2;
    const int GAME_MODE_IDX_ENDLESS = 3;
    const int GAME_MODE_IDX_BOSS_RUSH = 4;
    const int GAME_MODE_IDX_STAGE_CREATOR = 5;
    const int GAME_MODE_IDX_ONLINE = 6;

    const int OPTIONS_IDX_CONTROLS = 0;
    const int OPTIONS_IDX_LANGUAGE = 1;
    const int OPTIONS_IDX_SOUND = 2;
    int OptionsVideoIndex => IsVideoMenuAvailable ? 3 : -1;
    int OptionsDiscordIndex => IsVideoMenuAvailable ? 4 : 3;
    int OptionsOnlineIndex => OptionsDiscordIndex + 1;
    int OptionsResetSaveIndex => OptionsOnlineIndex + 1;

    const int VIDEO_IDX_FULLSCREEN = 0;
    const int VIDEO_IDX_WINDOWSIZE = 1;

    const int SOUND_IDX_MASTER = 0;
    const int SOUND_IDX_MUSIC = 1;
    const int SOUND_IDX_SFX = 2;
    const int SOUND_IDX_VOICES = 3;
    const float SOUND_VOLUME_STEP = 0.1f;

    const int RESET_SAVE_IDX_CANCEL = 0;
    const int RESET_SAVE_IDX_CONFIRM = 1;
    const int RESET_SAVE_SELECTABLE_LINE_START = 8;

    int menuIndex;
    bool updateAvailable;
    bool locked;
    bool ignoreStartKeyUntilRelease;
    bool bootedSession;

    Material runtimeMenuMat;
    bool warnedMissingJapaneseFallback;
    RectTransform menuRect;

    Coroutine pushStartRoutine;
    bool pushStartVisible = true;
    RectTransform pushStartRect;

    Coroutine footerRoutine;
    RectTransform footerRect;

    Coroutine bossRushLockedRoutine;
    RectTransform bossRushLockedRect;

    RectTransform videoValuesRect;

    RectTransform versionRect;

    Vector3 _cursorBaseLocalScale = Vector3.one;
    bool _cursorBaseScaleCaptured;

    bool _videoFullscreen;
    int _videoWindowMult;
    int _videoWindowMultWindowed;

    const string ControlsFlowLogPrefix = "[TitleScreen.ControlsFlow]";

    Coroutine _postResolutionRefreshRoutine;
    Coroutine _fullscreenWatchdog;

    float _currentUiScale = 1f;

    int ScaledFont(int baseSize) => Mathf.Clamp(Mathf.RoundToInt(baseSize * _currentUiScale), 10, 500);
    float ScaledFloat(float baseValue) => baseValue * _currentUiScale;
    Vector2 ScaledVec(Vector2 v) => v * _currentUiScale;

    int MenuFontSizeScaled => ScaledFont(Mathf.Max(10, menuFontSize - (menuMode == MenuMode.Video ? 4 : 0)));
    int PushStartFontSizeScaled => ScaledFont(pushStartFontSize);
    float PushStartYOffsetScaled => ScaledFloat(pushStartYOffset);
    Vector2 MenuAnchoredPosScaled => ScaledVec(menuAnchoredPos);
    Vector2 CursorOffsetScaled => ScaledVec(cursorOffset);
    int FooterFontSizeScaled => ScaledFont(footerFontSize);
    float FooterOffsetFromLastLineYScaled => ScaledFloat(footerOffsetFromLastLineY);
    int BossRushLockedFontSizeScaled => ScaledFont(bossRushLockedFontSize);
    float BossRushLockedBottomMarginScaled => ScaledFloat(bossRushLockedBottomMargin);
    float MenuExtraYOffsetScaled => ScaledFloat(menuExtraYOffset);
    float PushStartExtraYOffsetScaled => ScaledFloat(pushStartExtraYOffset);
    int VersionFontSizeScaled => ScaledFont(versionLabelFontSize);
    Vector2 VersionMarginScaled => ScaledVec(versionLabelMargin);

    public void SetBossRushUnlocked(bool unlocked)
    {
        forceBossRushUnlocked = unlocked;

        if (menuText != null && menuText.gameObject.activeInHierarchy)
            RefreshMenuText();
    }

    void Awake()
    {
        bossRushInspectorDefaultUnlocked = forceBossRushUnlocked;

        if (titleIntroPan == null && titleScreenRawImage != null)
            titleIntroPan = titleScreenRawImage.GetComponent<TitleScreenVerticalPanIntro>();

        if (menuText != null)
            menuRect = menuText.rectTransform;

        if (referenceRect == null)
            referenceRect = ResolveReferenceRect();

        if (layoutRoot == null)
            layoutRoot = ResolveLayoutRoot();

        if (titleLogoIntro != null)
            titleLogoIntro.SetLayoutRoot(GetEffectiveLayoutRoot());

        if (cursorRenderer != null)
        {
            RectTransform root = GetEffectiveLayoutRoot();
            if (root != null)
                cursorRenderer.transform.SetParent(root, false);

            if (cursorConfirmAnimator == null)
            {
                cursorConfirmAnimator = cursorRenderer.GetComponent<TitleScreenCursorConfirmAnimator>();
                if (cursorConfirmAnimator == null)
                {
                    cursorConfirmAnimator = cursorRenderer.gameObject.AddComponent<TitleScreenCursorConfirmAnimator>();
                }
            }

            cursorConfirmAnimator.Configure(
                cursorRenderer,
                cursorEyeIdle,
                cursorHeadImage,
                cursorDefaultHead,
                cursorConfirmHeadFrames);

            _cursorBaseLocalScale = cursorRenderer.transform.localScale;
            _cursorBaseScaleCaptured = true;
        }

        LoadVideoPrefs();
        ApplyVideoSettingsImmediate();

        EnsurePushStartText();
        EnsureFooterText();
        EnsureBossRushLockedText();
        EnsureVideoValuesText();
        EnsureVersionText();

        ForceHide();
    }

    void Start()
    {
        RequestStabilizedLayoutRefresh("Start");
        StartCoroutine(Assets.Scripts.Netcode.GameUpdateController.CheckAvailability(available =>
        {
            if (updateAvailable == available) return;
            if (menuMode == MenuMode.Main && menuIndex >= 3)
                menuIndex += available ? 1 : -1;
            updateAvailable = available;
            RefreshMenuText();
        }));
    }

    void OnEnable()
    {
        EnhancedTouchSupport.Enable();
        RequestStabilizedLayoutRefresh("OnEnable");
    }

    void OnDisable()
    {
        if (EnhancedTouchSupport.enabled)
            EnhancedTouchSupport.Disable();
    }

    void OnDestroy()
    {
        if (runtimeMenuMat != null)
            Destroy(runtimeMenuMat);
    }

    RectTransform ResolveReferenceRect()
    {
        if (referenceRect != null)
            return referenceRect;

        Canvas canvas = GetRootCanvas();
        if (canvas != null)
        {
            Transform t = canvas.transform.Find("SafeFrame4x3");
            if (t is RectTransform rt)
                return rt;
        }

        if (menuText != null && menuText.transform.parent is RectTransform p)
            return p;

        return transform as RectTransform;
    }

    RectTransform ResolveLayoutRoot()
    {
        if (layoutRoot != null)
            return layoutRoot;

        if (referenceRect == null)
            referenceRect = ResolveReferenceRect();

        if (referenceRect != null)
            return referenceRect;

        Canvas canvas = GetRootCanvas();
        if (canvas != null)
            return canvas.transform as RectTransform;

        return transform as RectTransform;
    }

    Canvas GetRootCanvas()
    {
        if (menuText != null && menuText.canvas != null)
            return menuText.canvas;

        return GetComponentInParent<Canvas>();
    }

    RectTransform GetEffectiveLayoutRoot()
    {
        if (layoutRoot == null)
            layoutRoot = ResolveLayoutRoot();

        return layoutRoot;
    }

    void LoadVideoPrefs()
    {
        SavedVideoSettings saved = SaveSystem.GetVideoSettings();

        _videoFullscreen = saved != null ? saved.fullscreen : defaultFullscreen;

        int fallback = defaultWindowSizeMultiplier;
        if (windowSizeMultipliers != null && windowSizeMultipliers.Length > 0)
        {
            int fallbackIdx = IndexOf(windowSizeMultipliers, defaultWindowSizeMultiplier);
            if (fallbackIdx < 0)
                fallbackIdx = 0;

            fallback = windowSizeMultipliers[Mathf.Clamp(fallbackIdx, 0, windowSizeMultipliers.Length - 1)];
        }

        _videoWindowMultWindowed = saved != null ? saved.windowSizeMultiplier : fallback;

        if (windowSizeMultipliers != null && windowSizeMultipliers.Length > 0)
        {
            int idx = IndexOf(windowSizeMultipliers, _videoWindowMultWindowed);
            if (idx < 0)
                _videoWindowMultWindowed = fallback;
        }
        else
        {
            _videoWindowMultWindowed = Mathf.Max(1, _videoWindowMultWindowed);
        }

        _videoWindowMult = _videoFullscreen
            ? GetBestWindowMultiplierForCurrentMonitor()
            : _videoWindowMultWindowed;
    }

    void SaveVideoPrefs()
    {
        SaveSystem.SetVideoSettings(_videoFullscreen, Mathf.Max(1, _videoWindowMultWindowed));
    }

    int GetBestWindowMultiplierForCurrentMonitor()
    {
        int rw = Mathf.Max(1, referenceWidth);
        int rh = Mathf.Max(1, referenceHeight);

        Resolution res = Screen.currentResolution;
        float sx = res.width / (float)rw;
        float sy = res.height / (float)rh;

        int target = Mathf.Max(1, Mathf.RoundToInt(Mathf.Min(sx, sy)));

        if (windowSizeMultipliers == null || windowSizeMultipliers.Length == 0)
            return target;

        int best = windowSizeMultipliers[0];
        int bestDist = Mathf.Abs(best - target);

        for (int i = 1; i < windowSizeMultipliers.Length; i++)
        {
            int m = windowSizeMultipliers[i];
            int d = Mathf.Abs(m - target);
            if (d < bestDist)
            {
                bestDist = d;
                best = m;
            }
        }

        return Mathf.Max(1, best);
    }

    void ApplyVideoSettingsImmediate()
    {
        if (!IsVideoMenuAvailable)
            return;

        // Android presents a native surface. Window size and scaling belong to its viewport.
        if (Application.platform == RuntimePlatform.Android)
        {
            ForceRecomputeLayoutAfterResolutionChange();
            return;
        }

        Resolution curRes = Screen.currentResolution;

        if (_videoFullscreen)
        {
            _videoWindowMult = GetBestWindowMultiplierForCurrentMonitor();

            int w = Mathf.Max(64, curRes.width);
            int h = Mathf.Max(64, curRes.height);

            Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
            Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
            Screen.fullScreen = true;
        }
        else
        {
            _videoWindowMult = Mathf.Max(1, _videoWindowMultWindowed);

            int w = Mathf.Max(64, referenceWidth * _videoWindowMult);
            int h = Mathf.Max(64, referenceHeight * _videoWindowMult);

            Screen.SetResolution(w, h, FullScreenMode.Windowed);
            Screen.fullScreenMode = FullScreenMode.Windowed;
            Screen.fullScreen = false;
        }

        ForceRecomputeLayoutAfterResolutionChange();
        StartFullscreenWatchdogIfNeeded();
    }

    void StartFullscreenWatchdogIfNeeded()
    {
        if (_fullscreenWatchdog != null)
            StopCoroutine(_fullscreenWatchdog);

        _fullscreenWatchdog = StartCoroutine(FullscreenWatchdogRoutine());
    }

    IEnumerator FullscreenWatchdogRoutine()
    {
        for (int i = 0; i < 12; i++)
        {
            yield return null;

            bool fsOk = Screen.fullScreen == _videoFullscreen;
            bool modeOk = _videoFullscreen
                ? Screen.fullScreenMode == FullScreenMode.FullScreenWindow
                : Screen.fullScreenMode == FullScreenMode.Windowed;

            if (fsOk && modeOk)
            {
                _fullscreenWatchdog = null;
                yield break;
            }

            if (_videoFullscreen)
            {
                Resolution r = Screen.currentResolution;
                Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
                Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
                Screen.fullScreen = true;
            }
        }

        _fullscreenWatchdog = null;
    }

    void ForceRecomputeLayoutAfterResolutionChange()
    {
        if (_postResolutionRefreshRoutine != null)
            StopCoroutine(_postResolutionRefreshRoutine);

        _postResolutionRefreshRoutine = StartCoroutine(PostResolutionRefreshRoutine());
    }

    IEnumerator PostResolutionRefreshRoutine()
    {
        yield return null;
        RequestStabilizedLayoutRefresh("PostResChange");
        _postResolutionRefreshRoutine = null;
    }

    static int IndexOf(int[] arr, int value)
    {
        if (arr == null) return -1;
        for (int i = 0; i < arr.Length; i++)
            if (arr[i] == value) return i;
        return -1;
    }

    float ComputeUiScaleFromLayoutRoot()
    {
        RectTransform root = GetEffectiveLayoutRoot();
        if (root == null)
            return 1f;

        Rect r = root.rect;
        float usedW = Mathf.Max(1f, r.width);
        float usedH = Mathf.Max(1f, r.height);

        if (!dynamicScale)
            return 1f;

        float sx = usedW / Mathf.Max(1f, referenceWidth);
        float sy = usedH / Mathf.Max(1f, referenceHeight);
        float baseScaleRaw = Mathf.Min(sx, sy);

        float ui = (baseScaleRaw / Mathf.Max(1f, designUpscale)) * Mathf.Max(0.01f, extraScaleMultiplier);
        ui = Mathf.Clamp(ui, minScale, maxScale);
        return ui;
    }

    void ApplyResolvedLayout(string where)
    {
        if (!isActiveAndEnabled)
            return;

        if (referenceRect == null)
            referenceRect = ResolveReferenceRect();

        if (layoutRoot == null)
            layoutRoot = ResolveLayoutRoot();

        if (menuRect == null && menuText != null)
            menuRect = menuText.rectTransform;

        Canvas.ForceUpdateCanvases();

        _currentUiScale = ComputeUiScaleFromLayoutRoot();

        ApplyMenuAnchoredPosition();
        ApplyCursorScale();

        EnsurePushStartText();
        EnsureFooterText();
        EnsureBossRushLockedText();
        EnsureVideoValuesText();
        EnsureVersionText();

        ApplyScaledFontSettings();
        RefreshMenuTextInternal();
        RefreshResetPanel();
        UpdateCursorPosition();
        UpdatePushStartPosition();
        UpdateFooterPosition();
        UpdateBossRushLockedPosition();
        UpdateVideoValuesPosition();
        UpdateVersionPosition();

        if (titleLogoIntro != null)
        {
            RectTransform root = GetEffectiveLayoutRoot();
            float logoPixelScale = ComputeFramePixelScale();

            titleLogoIntro.SetLayoutRoot(root);
            titleLogoIntro.SetPixelFrameScale(logoPixelScale);
        }
    }

    void ApplyScaledFontSettings()
    {
        if (menuText != null)
        {
            menuText.fontSize = MenuFontSizeScaled;
            menuText.extraPadding = true;
            menuText.textWrappingMode = TextWrappingModes.NoWrap;
            menuText.overflowMode = TextOverflowModes.Overflow;
        }

        if (pushStartText != null)
            pushStartText.fontSize = PushStartFontSizeScaled;

        if (footerText != null)
            footerText.fontSize = FooterFontSizeScaled;

        if (bossRushLockedText != null)
            bossRushLockedText.fontSize = BossRushLockedFontSizeScaled;

        if (videoValuesText != null)
            videoValuesText.fontSize = MenuFontSizeScaled;

        if (versionText != null)
            versionText.fontSize = VersionFontSizeScaled;
    }

    void ApplyCursorScale()
    {
        if (!scaleCursorWithUi || cursorRenderer == null)
            return;

        if (!_cursorBaseScaleCaptured)
        {
            _cursorBaseLocalScale = cursorRenderer.transform.localScale;
            _cursorBaseScaleCaptured = true;
        }

        float s = _currentUiScale;
        Vector3 baseScale = _cursorBaseLocalScale;
        cursorRenderer.transform.localScale = new Vector3(baseScale.x * s, baseScale.y * s, baseScale.z);
    }

    void EnsureBootSession()
    {
        if (bootedSession)
            return;

        PlayerPersistentStats.EnsureSessionBooted();
        bootedSession = true;
    }

    public void SetIgnoreStartKeyUntilRelease()
    {
        ignoreStartKeyUntilRelease = true;
    }

    void SetupMenuTextMaterial()
    {
        if (menuText == null)
            return;

        menuText.richText = true;
        menuText.textWrappingMode = TextWrappingModes.NoWrap;
        menuText.overflowMode = TextOverflowModes.Overflow;
        menuText.extraPadding = true;

        if (forceBold)
            menuText.fontStyle |= FontStyles.Bold;

        menuText.alignment = TextAlignmentOptions.Center;

        Material baseMat = menuText.fontMaterial;
        if (baseMat == null)
            baseMat = menuText.fontSharedMaterial;
        if (baseMat == null && menuText.font != null)
            baseMat = menuText.font.material;
        if (baseMat == null)
            return;

        if (runtimeMenuMat != null)
            Destroy(runtimeMenuMat);

        runtimeMenuMat = new Material(baseMat);

        TrySetColor(runtimeMenuMat, "_OutlineColor", outlineColor);
        TrySetFloat(runtimeMenuMat, "_OutlineWidth", outlineWidth);
        TrySetFloat(runtimeMenuMat, "_OutlineSoftness", outlineSoftness);

        TrySetFloat(runtimeMenuMat, "_FaceDilate", faceDilate);
        TrySetFloat(runtimeMenuMat, "_FaceSoftness", faceSoftness);

        if (enableUnderlay)
        {
            TrySetFloat(runtimeMenuMat, "_UnderlayDilate", underlayDilate);
            TrySetFloat(runtimeMenuMat, "_UnderlaySoftness", underlaySoftness);
            TrySetFloat(runtimeMenuMat, "_UnderlayOffsetX", underlayOffsetX);
            TrySetFloat(runtimeMenuMat, "_UnderlayOffsetY", underlayOffsetY);
            TrySetColor(runtimeMenuMat, "_UnderlayColor", underlayColor);
        }
        else
        {
            TrySetFloat(runtimeMenuMat, "_UnderlayDilate", 0f);
            TrySetFloat(runtimeMenuMat, "_UnderlaySoftness", 0f);
            TrySetFloat(runtimeMenuMat, "_UnderlayOffsetX", 0f);
            TrySetFloat(runtimeMenuMat, "_UnderlayOffsetY", 0f);
        }

        menuText.fontMaterial = runtimeMenuMat;
        menuText.UpdateMeshPadding();
        menuText.SetVerticesDirty();

        if (pushStartText != null) pushStartText.fontMaterial = runtimeMenuMat;
        if (footerText != null) footerText.fontMaterial = runtimeMenuMat;
        if (bossRushLockedText != null) bossRushLockedText.fontMaterial = runtimeMenuMat;
        if (videoValuesText != null) videoValuesText.fontMaterial = runtimeMenuMat;
        if (versionText != null) versionText.fontMaterial = runtimeMenuMat;
    }

    void ApplyMenuAnchoredPosition()
    {
        if (menuRect == null)
            menuRect = menuText != null ? menuText.rectTransform : null;

        RectTransform root = GetEffectiveLayoutRoot();
        if (menuRect == null || root == null)
            return;

        Rect r = root.rect;
        float relX = r.width / Mathf.Max(1f, referenceWidth * Mathf.Max(1, designUpscale));
        float relY = r.height / Mathf.Max(1f, referenceHeight * Mathf.Max(1, designUpscale));

        Vector2 pos = new Vector2(
            menuAnchoredPos.x * relX,
            menuAnchoredPos.y * relY
        );

        if (forceMenuCenterX)
            pos.x = 0f;

        pos.y += menuExtraYOffset * relY;
        // The longest list keeps the size of its letters and brings its lines closer, between the logo and the heads.
        if (menuText != null) menuText.lineSpacing = menuMode == MenuMode.GameModes ? -23f : 0f;
        if (menuMode == MenuMode.GameModes) pos.y += 11f * relY;

        menuRect.anchorMin = new Vector2(0.5f, 0.5f);
        menuRect.anchorMax = new Vector2(0.5f, 0.5f);
        menuRect.pivot = new Vector2(0.5f, 0.5f);

        menuRect.sizeDelta = new Vector2(
            Mathf.Round(menuBoxSize.x * _currentUiScale),
            Mathf.Round(menuBoxSize.y * _currentUiScale)
        );

        if (menuMode == MenuMode.ResetSaveConfirm)
        {
            menuRect.sizeDelta = new Vector2(r.width * 0.84f, r.height * 0.72f);
            pos = Vector2.zero;
        }

        menuRect.anchoredPosition = new Vector2(
            Mathf.Round(pos.x),
            Mathf.Round(pos.y)
        );
    }

    static void TrySetFloat(Material m, string prop, float value)
    {
        if (m != null && m.HasProperty(prop))
            m.SetFloat(prop, value);
    }

    static void TrySetColor(Material m, string prop, Color value)
    {
        if (m != null && m.HasProperty(prop))
            m.SetColor(prop, value);
    }

    RectTransform GetUiRootForGeneratedText()
    {
        RectTransform root = GetEffectiveLayoutRoot();
        if (root != null)
            return root;

        if (referenceRect != null)
            return referenceRect;

        Canvas canvas = GetRootCanvas();
        if (canvas != null)
            return canvas.transform as RectTransform;

        return null;
    }

    void EnsureVideoValuesText()
    {
        if (menuText == null)
            return;

        if (videoValuesText == null)
        {
            GameObject go = new("VideoValuesText", typeof(RectTransform));
            RectTransform root = GetUiRootForGeneratedText();
            if (root != null) go.transform.SetParent(root, false);
            else go.transform.SetParent(menuText.transform, false);

            videoValuesText = go.AddComponent<TextMeshProUGUI>();
            videoValuesText.raycastTarget = false;
        }

        RectTransform valueRoot = GetUiRootForGeneratedText();
        if (valueRoot != null && videoValuesText.transform.parent != valueRoot)
            videoValuesText.transform.SetParent(valueRoot, false);

        videoValuesRect = videoValuesText.rectTransform;
        videoValuesRect.anchorMin = new Vector2(1f, 0.5f);
        videoValuesRect.anchorMax = new Vector2(1f, 0.5f);
        videoValuesRect.pivot = new Vector2(1f, 1f);
        videoValuesRect.sizeDelta = Vector2.zero;
        videoValuesRect.localScale = Vector3.one;

        videoValuesText.richText = false;
        videoValuesText.font = menuText.font;
        videoValuesText.fontStyle = menuText.fontStyle;
        videoValuesText.fontSize = MenuFontSizeScaled;
        videoValuesText.textWrappingMode = TextWrappingModes.NoWrap;
        videoValuesText.overflowMode = TextOverflowModes.Overflow;
        videoValuesText.extraPadding = true;
        videoValuesText.fontMaterial = runtimeMenuMat != null ? runtimeMenuMat : menuText.fontMaterial;
        videoValuesText.alignment = TextAlignmentOptions.TopRight;
        videoValuesText.color = Color.white;
        videoValuesText.gameObject.SetActive(false);
    }

    void EnsureVersionText()
    {
        if (menuText == null)
            return;

        if (!showVersionLabel)
        {
            if (versionText != null)
                versionText.gameObject.SetActive(false);
            return;
        }

        bool justCreated = false;

        if (versionText == null)
        {
            GameObject go = new("VersionText", typeof(RectTransform));
            RectTransform root = GetUiRootForGeneratedText();
            if (root != null) go.transform.SetParent(root, false);
            else go.transform.SetParent(menuText.transform, false);

            versionText = go.AddComponent<TextMeshProUGUI>();
            versionText.raycastTarget = false;
            justCreated = true;
        }

        RectTransform versionRoot = GetUiRootForGeneratedText();
        if (versionRoot != null && versionText.transform.parent != versionRoot)
            versionText.transform.SetParent(versionRoot, false);

        versionRect = versionText.rectTransform;
        versionRect.anchorMin = new Vector2(0.5f, 0f);
        versionRect.anchorMax = new Vector2(0.5f, 0f);
        versionRect.pivot = new Vector2(0.5f, 0f);
        versionRect.sizeDelta = Vector2.zero;
        versionRect.localScale = Vector3.one;

        versionText.richText = true;
        versionText.font = menuText.font;
        versionText.fontStyle = menuText.fontStyle;
        versionText.fontSize = VersionFontSizeScaled;
        versionText.textWrappingMode = TextWrappingModes.NoWrap;
        versionText.overflowMode = TextOverflowModes.Overflow;
        versionText.extraPadding = true;
        versionText.fontMaterial = runtimeMenuMat != null ? runtimeMenuMat : menuText.fontMaterial;
        versionText.alignment = TextAlignmentOptions.Bottom;
        versionText.text = BuildVersionLabel();

        UpdateVersionPosition();

        if (justCreated)
            versionText.gameObject.SetActive(false);
    }

    string BuildVersionLabel()
    {
        string version = Application.version;
        if (string.IsNullOrEmpty(version))
            version = "?";

        string label;
        if (string.IsNullOrEmpty(versionLabelFormat))
        {
            label = version;
        }
        else
        {
            try
            {
                label = string.Format(versionLabelFormat, version);
            }
            catch (System.FormatException)
            {
                label = versionLabelFormat;
            }
        }

        string rgb = string.IsNullOrEmpty(versionLabelRgb)
            ? "FFFFE7"
            : versionLabelRgb.Replace("#", "");

        return $"<color={ColorWithAlpha(rgb, versionLabelAlpha)}>{label}</color>";
    }

    void UpdateVersionPosition()
    {
        if (versionText == null || versionRect == null)
            return;

        versionText.fontSize = VersionFontSizeScaled;

        Vector2 margin = VersionMarginScaled;
        versionRect.anchoredPosition = new Vector2(
            0f,
            Mathf.Round(margin.y)
        );
    }

    void EnsurePushStartText()
    {
        if (menuText == null)
            return;

        if (pushStartText == null)
        {
            GameObject go = new("PushStartText", typeof(RectTransform));
            RectTransform root = GetUiRootForGeneratedText();
            if (root != null) go.transform.SetParent(root, false);
            else go.transform.SetParent(menuText.transform, false);

            pushStartText = go.AddComponent<TextMeshProUGUI>();
            pushStartText.raycastTarget = false;
        }

        pushStartRect = pushStartText.rectTransform;
        pushStartRect.anchorMin = new Vector2(0f, 0.5f);
        pushStartRect.anchorMax = new Vector2(1f, 0.5f);
        pushStartRect.pivot = new Vector2(0.5f, 0.5f);
        pushStartRect.sizeDelta = Vector2.zero;
        pushStartRect.localScale = Vector3.one;

        pushStartText.richText = true;
        pushStartText.font = menuText.font;
        pushStartText.fontSize = PushStartFontSizeScaled;
        pushStartText.fontStyle = menuText.fontStyle;
        pushStartText.textWrappingMode = TextWrappingModes.NoWrap;
        pushStartText.overflowMode = TextOverflowModes.Overflow;
        pushStartText.extraPadding = true;
        pushStartText.fontMaterial = runtimeMenuMat != null ? runtimeMenuMat : menuText.fontMaterial;
        pushStartText.alignment = TextAlignmentOptions.Center;
        pushStartText.color = Color.white;
        string label = GameTextDatabase.Title?.PushStart;
        if (string.IsNullOrEmpty(label))
            label = pushStartLabel;

        pushStartText.text = $"<color={pushStartHex}>{label}</color>";
        pushStartText.gameObject.SetActive(false);
    }

    void EnsureFooterText()
    {
        if (menuText == null)
            return;

        if (footerText == null)
        {
            GameObject go = new("FooterText", typeof(RectTransform));
            RectTransform root = GetUiRootForGeneratedText();
            if (root != null) go.transform.SetParent(root, false);
            else go.transform.SetParent(menuText.transform, false);

            footerText = go.AddComponent<TextMeshProUGUI>();
            footerText.raycastTarget = false;
        }

        footerRect = footerText.rectTransform;
        footerText.richText = true;
        footerText.font = menuText.font;
        footerText.fontSize = FooterFontSizeScaled;
        footerText.fontStyle = menuText.fontStyle;
        footerText.textWrappingMode = TextWrappingModes.NoWrap;
        footerText.overflowMode = TextOverflowModes.Overflow;
        footerText.extraPadding = true;
        footerText.fontMaterial = runtimeMenuMat != null ? runtimeMenuMat : menuText.fontMaterial;
        footerText.alignment = TextAlignmentOptions.Center;
        footerText.color = Color.white;
        footerText.text = "";
        footerText.gameObject.SetActive(false);
    }

    void EnsureBossRushLockedText()
    {
        if (menuText == null)
            return;

        if (bossRushLockedText == null)
        {
            GameObject go = new("BossRushLockedText", typeof(RectTransform));
            RectTransform root = GetUiRootForGeneratedText();
            if (root != null) go.transform.SetParent(root, false);
            else go.transform.SetParent(menuText.transform, false);

            bossRushLockedText = go.AddComponent<TextMeshProUGUI>();
            bossRushLockedText.raycastTarget = false;
        }

        bossRushLockedRect = bossRushLockedText.rectTransform;
        bossRushLockedText.richText = true;
        bossRushLockedText.font = menuText.font;
        bossRushLockedText.fontStyle = menuText.fontStyle;
        bossRushLockedText.fontSize = BossRushLockedFontSizeScaled;
        bossRushLockedText.textWrappingMode = TextWrappingModes.NoWrap;
        bossRushLockedText.overflowMode = TextOverflowModes.Overflow;
        bossRushLockedText.extraPadding = true;
        bossRushLockedText.fontMaterial = runtimeMenuMat != null ? runtimeMenuMat : menuText.fontMaterial;
        bossRushLockedText.alignment = TextAlignmentOptions.Center;
        bossRushLockedText.text = "";
        bossRushLockedText.gameObject.SetActive(false);

        bossRushLockedRect.anchorMin = new Vector2(0f, 0f);
        bossRushLockedRect.anchorMax = new Vector2(1f, 0f);
        bossRushLockedRect.pivot = new Vector2(0.5f, 0f);
        bossRushLockedRect.anchoredPosition = new Vector2(0f, BossRushLockedBottomMarginScaled);
        bossRushLockedRect.sizeDelta = Vector2.zero;
        bossRushLockedRect.localScale = Vector3.one;
    }

    void UpdateBossRushLockedPosition()
    {
        if (bossRushLockedRect == null || bossRushLockedText == null)
            return;

        if (!bossRushLockedText.gameObject.activeSelf)
            return;

        bossRushLockedText.fontSize = BossRushLockedFontSizeScaled;
        bossRushLockedRect.anchoredPosition = new Vector2(0f, Mathf.Round(BossRushLockedBottomMarginScaled));
    }

    void UpdateVideoValuesPosition()
    {
        if (videoValuesText == null || videoValuesRect == null || menuText == null)
            return;

        bool showVideoValues = menuMode == MenuMode.Video && IsVideoMenuAvailable;
        bool showSoundValues = menuMode is MenuMode.Sound or MenuMode.Chat;
        bool show = showVideoValues || showSoundValues;
        if (!show)
        {
            if (videoValuesText.gameObject.activeSelf)
                videoValuesText.gameObject.SetActive(false);
            return;
        }

        videoValuesText.fontSize = MenuFontSizeScaled;
        videoValuesText.font = menuText.font;
        videoValuesText.fontStyle = menuText.fontStyle;
        videoValuesText.fontMaterial = runtimeMenuMat != null ? runtimeMenuMat : menuText.fontMaterial;

        menuText.ForceMeshUpdate();
        TMP_TextInfo ti = menuText.textInfo;
        if (ti == null || ti.lineCount <= 0)
            return;

        RectTransform root = GetUiRootForGeneratedText();
        if (root == null)
            return;

        int valueLine = 0;
        TMP_LineInfo li0 = ti.lineInfo[Mathf.Clamp(valueLine, 0, ti.lineCount - 1)];
        float yTopMenuLocal = li0.ascender;

        Vector3 world = menuText.rectTransform.TransformPoint(new Vector3(0f, yTopMenuLocal, 0f));
        Vector3 rootLocal = root.InverseTransformPoint(world);

        float rightPadding = videoValuesRightPadding;
        float x = -Mathf.Round(ScaledFloat(rightPadding));
        float y = Mathf.Round(rootLocal.y);

        videoValuesRect.anchoredPosition = new Vector2(x, y);

        if (showVideoValues)
        {
            // Reserve the longest choice, so changing a value never pushes it into
            // the label or makes the label column jump between choices.
            TitleScreenText labels = GameTextDatabase.Title;
            float reservedWidth = videoValuesText.GetPreferredValues(videoValuesText.text).x;
            foreach (string choice in labels.DisplayModes)
                reservedWidth = Mathf.Max(reservedWidth, videoValuesText.GetPreferredValues(choice).x);
            foreach (string choice in labels.VideoBackgrounds)
                reservedWidth = Mathf.Max(reservedWidth, videoValuesText.GetPreferredValues(choice).x);
            foreach (string choice in labels.ScreenFilters)
                reservedWidth = Mathf.Max(reservedWidth, videoValuesText.GetPreferredValues(choice).x);
            reservedWidth = Mathf.Max(reservedWidth,
                videoValuesText.GetPreferredValues($"{labels.BackgroundImage} 09").x);
            float reservedRootWidth = root.InverseTransformVector(
                videoValuesRect.TransformVector(Vector3.right * reservedWidth)).x;
            float labelRight = float.MinValue;
            for (int i = 0; i < ti.lineCount; i++)
                labelRight = Mathf.Max(labelRight, root.InverseTransformPoint(
                    menuText.transform.TransformPoint(new Vector3(ti.lineInfo[i].lineExtents.max.x, 0f, 0f))).x);
            float shift = Mathf.Min(0f,
                root.rect.xMax + x - reservedRootWidth - ScaledFloat(32f) - labelRight);
            if (shift < 0f)
            {
                menuText.rectTransform.position += root.TransformVector(new Vector3(Mathf.Floor(shift), 0f, 0f));
                UpdateCursorPosition();
            }
        }

        if (!videoValuesText.gameObject.activeSelf)
            videoValuesText.gameObject.SetActive(true);
    }

    public void ForceHide()
    {
        Running = false;
        locked = false;

        NormalGameRequested = false;
        BossRushRequested = false;
        BattleModeRequested = RogueRequested = EndlessRequested = StageCreatorRequested = false;
        OnlineRequested = false;
        AchievementsRequested = false;
        ExitRequested = DemoRequested = false;
        ControlsRequested = false;

        menuMode = MenuMode.Main;
        pendingStartFlow = StartFlowMode.None;

        _hasLastMouseScreenPosition = false;
        _lastMouseScreenPosition = Vector2.zero;

        StopPushStartBlink();
        HideFooterMessageImmediate();
        HideBossRushLockedMessageImmediate();

        if (titleScreenRawImage != null) titleScreenRawImage.gameObject.SetActive(false);
        if (menuText != null) menuText.gameObject.SetActive(false);
        if (cursorRenderer != null) cursorRenderer.gameObject.SetActive(false);
        if (pushStartText != null) pushStartText.gameObject.SetActive(false);
        if (footerText != null) footerText.gameObject.SetActive(false);
        if (bossRushLockedText != null) bossRushLockedText.gameObject.SetActive(false);
        if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
        if (versionText != null) versionText.gameObject.SetActive(false);

        if (titleLogoIntro != null)
            titleLogoIntro.HideImmediate();
    }

    void ApplyTitleVisualNow()
    {
        if (titleScreenRawImage == null)
            return;

        titleScreenRawImage.gameObject.SetActive(true);

        if (titleIntroPan != null)
        {
            titleIntroPan.PrepareStaticBottomFrame();
            return;
        }

        if (titleScreenSprite != null)
        {
            Texture tex = titleScreenSprite.texture;
            if (tex != null)
            {
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                titleScreenRawImage.texture = tex;
                titleScreenRawImage.uvRect = new Rect(0f, 0f, 1f, 1f);
            }
        }
    }

    void ShowTitleScreenNow()
    {
        if (menuText != null)
        {
            menuText.gameObject.SetActive(true);
            SetupMenuTextMaterial();
        }

        EnsurePushStartText();
        EnsureFooterText();
        EnsureBossRushLockedText();
        EnsureVideoValuesText();
        EnsureVersionText();

        if (versionText != null)
            versionText.gameObject.SetActive(showVersionLabel);

        if (cursorRenderer != null)
        {
            cursorRenderer.gameObject.SetActive(true);
            cursorRenderer.RefreshFrame();
        }

        if (titleLogoIntro != null)
        {
            titleLogoIntro.SetLayoutRoot(GetEffectiveLayoutRoot());
            titleLogoIntro.SetPixelFrameScale(ComputeFramePixelScale());
        }

        ApplyResolvedLayout("ShowTitleScreenNow");
    }

    bool TryGetAnyPlayerDown(PlayerAction action, out int pid)
    {
        pid = 1;

        PlayerInputManager input = PlayerInputManager.Instance;
        if (input == null) return false;

        for (int p = 1; p <= 4; p++)
        {
            if (input.GetDown(p, action))
            {
                NotifyCursorInput();
                pid = p;
                return true;
            }
        }

        return false;
    }

    void NotifyCursorInput()
    {
        if (cursorDeniedAnimator != null)
            cursorDeniedAnimator.Cancel();

        if (cursorEyeIdle != null)
            cursorEyeIdle.NotifyInput();
    }

    IEnumerator PlayCursorConfirm()
    {
        if (cursorConfirmAnimator != null)
            yield return cursorConfirmAnimator.Play();
        else
            yield return new WaitForSecondsRealtime(0.5f);
    }

    bool TryGetAnyPlayerDownEither(PlayerAction a, PlayerAction b, out int pid)
    {
        if (TryGetAnyPlayerDown(a, out pid)) return true;
        if (TryGetAnyPlayerDown(b, out pid)) return true;
        pid = 1;
        return false;
    }

    bool AnyPlayerHeld(PlayerAction action)
    {
        PlayerInputManager input = PlayerInputManager.Instance;
        if (input == null) return false;

        for (int p = 1; p <= 4; p++)
        {
            if (input.Get(p, action))
                return true;
        }

        return false;
    }

    bool AnyPlayerHeldAnyMenuKey()
    {
        return AnyPlayerHeld(PlayerAction.ActionA) ||
               AnyPlayerHeld(PlayerAction.ActionB) ||
               AnyPlayerHeld(PlayerAction.ActionC) ||
               AnyPlayerHeld(PlayerAction.Start) ||
               AnyPlayerHeld(PlayerAction.MoveUp) ||
               AnyPlayerHeld(PlayerAction.MoveDown) ||
               AnyPlayerHeld(PlayerAction.MoveLeft) ||
               AnyPlayerHeld(PlayerAction.MoveRight);
    }

    PointerState GetPointerState()
    {
        PointerState state = default;

        if (!allowMouseInteraction)
            return state;

        if (Touchscreen.current != null)
        {
            var touches = Touchscreen.current.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (!touch.press.isPressed && !touch.press.wasPressedThisFrame)
                    continue;

                state.valid = true;
                state.screenPosition = touch.position.ReadValue();
                state.pressedThisFrame = touch.press.wasPressedThisFrame;
                state.secondaryPressedThisFrame = false;
                NotifyCursorInput();
                return state;
            }
        }

        if (Mouse.current != null)
        {
            Vector2 currentMousePosition = Mouse.current.position.ReadValue();

            bool movedThisFrame = !_hasLastMouseScreenPosition ||
                                  (currentMousePosition - _lastMouseScreenPosition).sqrMagnitude > 0.0001f;

            _lastMouseScreenPosition = currentMousePosition;
            _hasLastMouseScreenPosition = true;

            state.valid = movedThisFrame ||
                          Mouse.current.leftButton.wasPressedThisFrame ||
                          (allowRightClickBack && Mouse.current.rightButton.wasPressedThisFrame);

            if (!state.valid)
                return state;

            NotifyCursorInput();

            state.screenPosition = currentMousePosition;
            state.pressedThisFrame = Mouse.current.leftButton.wasPressedThisFrame;
            state.secondaryPressedThisFrame = allowRightClickBack && Mouse.current.rightButton.wasPressedThisFrame;
            return state;
        }

        return state;
    }

    bool TryGetPointerHoveredMenuIndex(Vector2 screenPosition, out int hoveredIndex)
    {
        hoveredIndex = -1;

        if (menuText == null)
            return false;

        RectTransform textRect = menuText.rectTransform;
        Canvas canvas = GetRootCanvas();
        Camera cam = null;

        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            cam = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(textRect, screenPosition, cam, out Vector2 localPoint))
            return false;

        menuText.ForceMeshUpdate();
        TMP_TextInfo ti = menuText.textInfo;
        if (ti == null || ti.lineCount <= 0)
            return false;

        int firstSelectableLine = 0;
        int selectableCount = GetMenuItemCount();

        if (menuMode == MenuMode.ResetSaveConfirm)
            firstSelectableLine = RESET_SAVE_SELECTABLE_LINE_START;

        float padX = ScaledFloat(24f);
        float padY = ScaledFloat(8f);

        // Lines that stand close share a strip; it belongs to the nearest one.
        float nearest = float.MaxValue;
        for (int i = 0; i < selectableCount; i++)
        {
            int lineIndex = firstSelectableLine + i;
            if (lineIndex < 0 || lineIndex >= ti.lineCount)
                continue;

            TMP_LineInfo li = ti.lineInfo[lineIndex];

            float top = li.ascender + padY;
            float bottom = li.descender - padY;
            float left = li.lineExtents.min.x - padX;
            float right = li.lineExtents.max.x + padX;

            if (menuMode == MenuMode.Video ||
                menuMode is MenuMode.Sound or MenuMode.Chat)
            {
                right += Mathf.Max(40f, ScaledFloat(videoValuesRightPadding + 40f));
            }

            if (localPoint.x >= left && localPoint.x <= right &&
                localPoint.y >= bottom && localPoint.y <= top && Mathf.Abs(localPoint.y - (top + bottom) * 0.5f) < nearest)
            {
                nearest = Mathf.Abs(localPoint.y - (top + bottom) * 0.5f);
                hoveredIndex = i;
            }
        }

        return hoveredIndex >= 0;
    }

    bool TryHandlePointerHover()
    {
        PointerState pointer = GetPointerState();
        if (!pointer.valid)
            return false;

        if (!TryGetPointerHoveredMenuIndex(pointer.screenPosition, out int hovered))
            return false;

        if (hovered == menuIndex)
            return false;

        menuIndex = hovered;
        PlayMoveSfx();
        HideFooterMessageImmediate();
        HideBossRushLockedMessageImmediate();
        RefreshMenuText();
        return true;
    }

    bool IsPointerConfirmPressedOnCurrentSelection()
    {
        PointerState pointer = GetPointerState();
        if (!pointer.valid || !pointer.pressedThisFrame)
            return false;

        if (!TryGetPointerHoveredMenuIndex(pointer.screenPosition, out int hovered))
            return false;

        if (hovered != menuIndex)
        {
            menuIndex = hovered;
            RefreshMenuText();
        }

        return true;
    }

    bool IsPointerBackPressed()
    {
        PointerState pointer = GetPointerState();
        return pointer.valid && pointer.secondaryPressedThisFrame;
    }

    public IEnumerator Play(Image fadeToHideOptional)
    {
        EnsureBootSession();

        ForceHide();

        Running = true;
        locked = false;

        menuMode = MenuMode.Main;
        menuIndex = 0;
        pendingStartFlow = StartFlowMode.None;

        NormalGameRequested = false;
        BossRushRequested = false;
        BattleModeRequested = RogueRequested = EndlessRequested = StageCreatorRequested = false;
        OnlineRequested = false;
        AchievementsRequested = false;
        ExitRequested = DemoRequested = false;
        ControlsRequested = false;

        if (fadeToHideOptional != null)
        {
            fadeToHideOptional.gameObject.SetActive(true);
            fadeToHideOptional.transform.SetAsLastSibling();
        }

        yield return StartCoroutine(StabilizeLayoutBeforeShow());

        ApplyTitleVisualNow();

        if (fadeToHideOptional != null)
            fadeToHideOptional.gameObject.SetActive(false);

        if (!TitleScreenSkip.ConsumeIntro())
        {
            SkipRemainingTitleIntroToEnd();
        }
        else
        {
            yield return StartCoroutine(PlayTitleIntroIfAny());

            bool skippedDuringPan = titleIntroPan != null && titleIntroPan.Skipped;

            if (skippedDuringPan)
            {
                SkipRemainingTitleIntroToEnd();
            }
            else
            {
                yield return StartCoroutine(PlayTitleLogoIntroIfAny());

                if (titleLogoIntro != null && titleLogoIntro.Skipped && titleIntroPan != null)
                    titleIntroPan.StopPanStartSfx();
            }
        }

        ShowTitleScreenNow();
        Assets.Scripts.Netcode.GameUpdateController.ConfirmPortBoot();

        if (hideMenuAfterIntro)
        {
            if (menuText != null) menuText.gameObject.SetActive(false);
            if (cursorRenderer != null) cursorRenderer.gameObject.SetActive(false);
            if (pushStartText != null) pushStartText.gameObject.SetActive(false);
            if (footerText != null) footerText.gameObject.SetActive(false);
            if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
            if (versionText != null) versionText.gameObject.SetActive(false);

            while (Running)
                yield return null;

            yield break;
        }

        if (ignoreStartKeyUntilRelease ||
            AnyPlayerHeld(PlayerAction.Start) ||
            AnyPlayerHeld(PlayerAction.ActionA))
        {
            ignoreStartKeyUntilRelease = false;

            while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                yield return null;

            yield return null;
        }

        if (TitleScreenSkip.OpenStageCreator)
        {
            menuMode = MenuMode.GameModes;
            menuIndex = GAME_MODE_IDX_STAGE_CREATOR;
        }
        TitleScreenSkip.OpenStageCreator = false;

        RefreshMenuText();
        StartPushStartBlink();

        if (titleMusic != null && GameMusicController.Instance != null)
            GameMusicController.Instance.PlayMusic(titleMusic, titleMusicVolume, true);

        if (titleLogoIntro != null)
            titleLogoIntro.BeginIdleAlternatePoses();

        TitleDemo.StartWaiting();
        while (Running && !locked)
        {
            if (Assets.Scripts.Netcode.GameUpdateController.IsOpen) { TitleDemo.StartWaiting(); yield return null; continue; }
            if (TitleDemo.Waited(menuMode == MenuMode.Main))
            {
                locked = DemoRequested = true;
                yield return StartSelectedGameFlow();
                yield break;
            }
            int itemCount = GetMenuItemCount();

            TryHandlePointerHover();

            if (TryGetAnyPlayerDown(PlayerAction.MoveUp, out _))
            {
                menuIndex = Wrap(menuIndex - 1, itemCount);
                PlayMoveSfx();
                HideFooterMessageImmediate();
                HideBossRushLockedMessageImmediate();
                RefreshMenuText();
            }

            if (TryGetAnyPlayerDown(PlayerAction.MoveDown, out _))
            {
                menuIndex = Wrap(menuIndex + 1, itemCount);
                PlayMoveSfx();
                HideFooterMessageImmediate();
                HideBossRushLockedMessageImmediate();
                RefreshMenuText();
            }

            bool backPressedByPad =
                (menuMode == MenuMode.PlayerCount || menuMode == MenuMode.GameModes || menuMode == MenuMode.Options || menuMode == MenuMode.Video || menuMode == MenuMode.Sound || menuMode == MenuMode.Online || menuMode == MenuMode.Chat || menuMode == MenuMode.Language || menuMode == MenuMode.ResetSaveConfirm) &&
                TryGetAnyPlayerDown(PlayerAction.ActionB, out _);

            bool backPressedByMouse =
                (menuMode == MenuMode.PlayerCount || menuMode == MenuMode.GameModes || menuMode == MenuMode.Options || menuMode == MenuMode.Video || menuMode == MenuMode.Sound || menuMode == MenuMode.Online || menuMode == MenuMode.Chat || menuMode == MenuMode.Language || menuMode == MenuMode.ResetSaveConfirm) &&
                IsPointerBackPressed();

            if (backPressedByPad || backPressedByMouse)
            {
                PlayBackSfx();

                if (menuMode == MenuMode.PlayerCount)
                {
                    menuIndex = GetGameModeIndexForPendingStartFlow();
                    menuMode = MenuMode.GameModes;
                    pendingStartFlow = StartFlowMode.None;
                }
                else if (menuMode == MenuMode.GameModes)
                {
                    menuMode = MenuMode.Main;
                    menuIndex = MAIN_IDX_GAME_MODES;
                    pendingStartFlow = StartFlowMode.None;
                }
                else if (menuMode == MenuMode.Options)
                {
                    menuMode = MenuMode.Main;
                    menuIndex = MAIN_IDX_OPTIONS;
                }
                else if (menuMode == MenuMode.Video)
                {
                    menuMode = MenuMode.Options;
                    menuIndex = Mathf.Max(0, OptionsVideoIndex);
                }
                else if (menuMode == MenuMode.Chat)
                {
                    menuMode = MenuMode.Online;
                    menuIndex = 0;
                }
                else if (menuMode == MenuMode.Online)
                {
                    menuMode = MenuMode.Options;
                    menuIndex = OptionsOnlineIndex;
                }
                else if (menuMode == MenuMode.Sound)
                {
                    menuMode = MenuMode.Options;
                    menuIndex = OPTIONS_IDX_SOUND;
                }
                else if (menuMode == MenuMode.Language)
                {
                    menuMode = MenuMode.Options;
                    menuIndex = OPTIONS_IDX_LANGUAGE;
                }
                else if (menuMode == MenuMode.ResetSaveConfirm)
                {
                    menuMode = MenuMode.Options;
                    menuIndex = OptionsResetSaveIndex;
                }

                HideFooterMessageImmediate();
                HideBossRushLockedMessageImmediate();
                RefreshMenuText();

                while (AnyPlayerHeld(PlayerAction.ActionB))
                    yield return null;

                yield return null;
                continue;
            }

            if (menuMode == MenuMode.Language)
            {
                bool confirm = TryGetAnyPlayerDownEither(PlayerAction.Start, PlayerAction.ActionA, out _) || IsPointerConfirmPressedOnCurrentSelection();

                if (confirm)
                {
                    GameLanguage[] languages = GameTextDatabase.SupportedLanguages;
                    if (languages != null && menuIndex >= 0 && menuIndex < languages.Length)
                    {
                        locked = true;
                        PlaySelectSfx();

                        if (cursorRenderer != null)
                            yield return PlayCursorConfirm();

                        SaveSystem.SetLanguage(languages[menuIndex]);
                        menuMode = MenuMode.Options;
                        menuIndex = OPTIONS_IDX_LANGUAGE;
                        locked = false;

                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();
                    }

                    while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                        yield return null;

                    yield return null;
                    continue;
                }

                yield return null;
                continue;
            }

            if (menuMode is MenuMode.Sound or MenuMode.Chat or MenuMode.Online)
            {
                bool left = TryGetAnyPlayerDown(PlayerAction.MoveLeft, out _);
                bool right = TryGetAnyPlayerDown(PlayerAction.MoveRight, out _);
                bool confirm = TryGetAnyPlayerDownEither(PlayerAction.Start, PlayerAction.ActionA, out _) || IsPointerConfirmPressedOnCurrentSelection();

                if (left || right || confirm)
                {
                    bool changed = false;

                    if (menuMode == MenuMode.Online)
                    {
                        if (confirm)
                        {
                            menuMode = MenuMode.Chat;
                            changed = true;
                        }
                    }
                    else if (menuMode == MenuMode.Chat)
                    {
                        Assets.Scripts.Netcode.OnlineChatOverlay.AdjustSetting(menuIndex == 0, left ? -1 : 1);
                        changed = true;
                    }
                    else if (menuIndex == SOUND_IDX_MASTER)
                    {
                        GameAudioSettings.SetMasterVolume(GameAudioSettings.MasterVolume + (left ? -SOUND_VOLUME_STEP : SOUND_VOLUME_STEP));
                        changed = true;
                    }
                    else if (menuIndex == SOUND_IDX_MUSIC)
                    {
                        float delta = left ? -SOUND_VOLUME_STEP : SOUND_VOLUME_STEP;
                        GameAudioSettings.SetMusicVolume(GameAudioSettings.MusicVolume + delta);
                        changed = true;
                    }
                    else if (menuIndex == SOUND_IDX_SFX)
                    {
                        float delta = left ? -SOUND_VOLUME_STEP : SOUND_VOLUME_STEP;
                        GameAudioSettings.SetSfxVolume(GameAudioSettings.SfxVolume + delta);
                        changed = true;
                    }
                    else if (menuIndex == SOUND_IDX_VOICES)
                    {
                        GameAudioSettings.SetVoicesEnabled(!GameAudioSettings.VoicesEnabled);
                        changed = true;
                    }

                    if (changed)
                    {
                        PlaySelectSfx();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA) ||
                               AnyPlayerHeld(PlayerAction.MoveLeft) || AnyPlayerHeld(PlayerAction.MoveRight))
                            yield return null;

                        yield return null;
                        continue;
                    }
                }

                yield return null;
                continue;
            }

            if (menuMode == MenuMode.Video)
            {
                bool left = TryGetAnyPlayerDown(PlayerAction.MoveLeft, out _);
                bool right = TryGetAnyPlayerDown(PlayerAction.MoveRight, out _);
                bool confirm = TryGetAnyPlayerDownEither(PlayerAction.Start, PlayerAction.ActionA, out _) || IsPointerConfirmPressedOnCurrentSelection();

                if (left || right || confirm)
                {
                    bool changed = false;

                    if (menuIndex == VIDEO_IDX_FULLSCREEN)
                    {
                        _videoFullscreen = !_videoFullscreen;
                        _videoWindowMult = _videoFullscreen
                            ? GetBestWindowMultiplierForCurrentMonitor()
                            : Mathf.Max(1, _videoWindowMultWindowed);
                        changed = true;
                    }
                    else if (menuIndex == VIDEO_IDX_WINDOWSIZE)
                    {
                        if (!_videoFullscreen)
                        {
                            int idx = IndexOf(windowSizeMultipliers, _videoWindowMultWindowed);
                            if (idx < 0) idx = 0;

                            if (left) idx--;
                            else idx++;

                            idx = Wrap(idx, windowSizeMultipliers.Length);

                            _videoWindowMultWindowed = windowSizeMultipliers[idx];
                            _videoWindowMult = _videoWindowMultWindowed;
                            changed = true;
                        }
                        else
                        {
                            PlayDeniedSfx();
                        }
                    }

                    if (menuIndex == 2 || menuIndex == 3)
                    {
                        SavedVideoSettings settings = SaveSystem.GetVideoSettings();
                        int step = left ? -1 : 1;
                        SaveSystem.SetVideoPresentation(
                            menuIndex == 2 ? Wrap(settings.displayMode + step, 3) : settings.displayMode,
                            menuIndex == 3 ? Wrap(settings.background + step, 11) : settings.background);
                        changed = true;
                    }

                    if (menuIndex == 4 || menuIndex == 5)
                    {
                        SavedVideoSettings settings = SaveSystem.GetVideoSettings();
                        int step = left ? -1 : 1;
                        SaveSystem.SetVideoFilter(
                            menuIndex == 4 ? Wrap(settings.screenFilter + step, SavedVideoSettings.ScreenFilterCount) : settings.screenFilter,
                            menuIndex == 5 ? Wrap(settings.filterIntensity / 25 + step, 5) * 25 : settings.filterIntensity);
                        changed = true;
                    }

                    if (changed)
                    {
                        PlaySelectSfx();
                        if (menuIndex < 2)
                        {
                            SaveVideoPrefs();
                            ApplyVideoSettingsImmediate();
                        }
                        else
                            ForceRecomputeLayoutAfterResolutionChange();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA) ||
                               AnyPlayerHeld(PlayerAction.MoveLeft) || AnyPlayerHeld(PlayerAction.MoveRight))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    if (confirm && menuIndex == VIDEO_IDX_WINDOWSIZE && _videoFullscreen)
                    {
                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }
                }

                yield return null;
                continue;
            }

            bool confirmByPad = TryGetAnyPlayerDownEither(PlayerAction.Start, PlayerAction.ActionA, out _);
            bool confirmByMouse = IsPointerConfirmPressedOnCurrentSelection();

            if (confirmByPad || confirmByMouse)
            {
                if (menuMode == MenuMode.Main)
                {
                    if (menuIndex == MAIN_IDX_GAME_MODES)
                    {
                        locked = true;
                        PlaySelectSfx();

                        if (cursorRenderer != null)
                            yield return PlayCursorConfirm();

                        menuMode = MenuMode.GameModes;
                        menuIndex = 0;
                        pendingStartFlow = StartFlowMode.None;
                        locked = false;

                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    if (menuIndex == MAIN_IDX_OPTIONS)
                    {
                        locked = true;
                        PlaySelectSfx();

                        if (cursorRenderer != null)
                            yield return PlayCursorConfirm();

                        menuMode = MenuMode.Options;
                        menuIndex = 0;
                        locked = false;

                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    if (menuIndex == MAIN_IDX_ACHIEVEMENTS)
                    {
                        locked = true;
                        PlaySelectSfx();

                        if (cursorRenderer != null)
                            yield return PlayCursorConfirm();

                        AchievementsRequested = true;
                        yield return StartSelectedGameFlow();
                        yield break;
                    }

                    locked = true;
                    PlaySelectSfx();

                    if (cursorRenderer != null)
                        yield return PlayCursorConfirm();

                    if (updateAvailable && menuIndex == 3)
                    {
                        Assets.Scripts.Netcode.GameUpdateController.Run();
                        locked = false;
                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA)) yield return null;
                        continue;
                    }

                    ExitRequested = true;
                    yield return ExitGame();
                    yield break;
                }

                if (menuMode == MenuMode.GameModes)
                {
                    if (menuIndex == GAME_MODE_IDX_BOSS_RUSH && !forceBossRushUnlocked)
                    {
                        PlayDeniedSfx();
                        ShowBossRushLockedMessage(GetLocalizedBossRushLockedMessage(), bossRushLockedMessageHex, bossRushLockedShowSeconds);

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    locked = true;
                    PlaySelectSfx();

                    if (cursorRenderer != null)
                        yield return PlayCursorConfirm();

                    if (menuIndex is GAME_MODE_IDX_BATTLE or GAME_MODE_IDX_ROGUE or GAME_MODE_IDX_ENDLESS or GAME_MODE_IDX_STAGE_CREATOR)
                    {
                        BattleModeRequested = menuIndex == GAME_MODE_IDX_BATTLE;
                        RogueRequested = menuIndex == GAME_MODE_IDX_ROGUE;
                        EndlessRequested = menuIndex == GAME_MODE_IDX_ENDLESS;
                        StageCreatorRequested = menuIndex == GAME_MODE_IDX_STAGE_CREATOR;
                        yield return StartSelectedGameFlow();
                        yield break;
                    }

                    if (menuIndex == GAME_MODE_IDX_ONLINE)
                    {
                        OnlineRequested = true;
                        yield return StartSelectedGameFlow();
                        yield break;
                    }

                    if (menuIndex == GAME_MODE_IDX_NORMAL)
                        pendingStartFlow = StartFlowMode.Normal;
                    else
                        pendingStartFlow = StartFlowMode.BossRush;

                    menuMode = MenuMode.PlayerCount;
                    menuIndex = 0;
                    locked = false;

                    HideFooterMessageImmediate();
                    HideBossRushLockedMessageImmediate();
                    RefreshMenuText();

                    while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                        yield return null;

                    yield return null;
                    continue;
                }

                if (menuMode == MenuMode.Options)
                {
                    locked = true;
                    PlaySelectSfx();

                    if (cursorRenderer != null)
                        yield return PlayCursorConfirm();

                    if (menuIndex == OPTIONS_IDX_CONTROLS)
                    {
                        ControlsRequested = true;

                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        StopPushStartBlink();

                        if (!string.IsNullOrEmpty(controlsSceneName))
                        {
                            yield return StartControlsSceneFlow();
                            SceneManager.LoadScene(controlsSceneName);
                            yield break;
                        }

                        ControlsRequested = false;
                        locked = false;

                        while (AnyPlayerHeldAnyMenuKey())
                            yield return null;

                        yield return null;
                        continue;
                    }

                    if (menuIndex == OPTIONS_IDX_LANGUAGE)
                    {
                        locked = false;

                        menuMode = MenuMode.Language;
                        menuIndex = GetCurrentLanguageIndex();
                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    if (menuIndex == OPTIONS_IDX_SOUND || menuIndex == OptionsOnlineIndex)
                    {
                        locked = false;

                        menuMode = menuIndex == OptionsOnlineIndex ? MenuMode.Online : MenuMode.Sound;
                        menuIndex = 0;
                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    if (IsVideoMenuAvailable && menuIndex == OptionsVideoIndex)
                    {
                        locked = false;

                        menuMode = MenuMode.Video;
                        menuIndex = 0;
                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    if (menuIndex == OptionsDiscordIndex)
                    {
                        locked = false;
                        Assets.Scripts.Netcode.GameUpdateController.OpenDiscord();
                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA)) yield return null;
                        continue;
                    }

                    if (menuIndex == OptionsResetSaveIndex)
                    {
                        menuMode = MenuMode.ResetSaveConfirm;
                        menuIndex = RESET_SAVE_IDX_CANCEL;
                        locked = false;

                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }
                }

                if (menuMode == MenuMode.ResetSaveConfirm)
                {
                    if (menuIndex == RESET_SAVE_IDX_CANCEL)
                    {
                        PlayBackSfx();

                        menuMode = MenuMode.Options;
                        menuIndex = OptionsResetSaveIndex;
                        locked = false;

                        HideFooterMessageImmediate();
                        HideBossRushLockedMessageImmediate();
                        RefreshMenuText();

                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;

                        yield return null;
                        continue;
                    }

                    locked = true;
                    PlaySelectSfx();

                    if (cursorRenderer != null)
                        yield return PlayCursorConfirm();

                    if (!ResetEntireSaveFile())
                    {
                        locked = false;
                        menuMode = MenuMode.Options;
                        menuIndex = OptionsResetSaveIndex;
                        RefreshMenuText();
                        ShowBossRushLockedMessage(GameTextDatabase.Title.ResetFailed, bossRushLockedMessageHex, resetSaveCompletedShowSeconds);
                        while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                            yield return null;
                        continue;
                    }
                    forceBossRushUnlocked = bossRushInspectorDefaultUnlocked;

                    PlayResetSaveCompletedSfx();
                    if (cursorEyeIdle != null)
                        cursorEyeIdle.ShowResetCompleteEye();

                    menuMode = MenuMode.Options;
                    menuIndex = OptionsResetSaveIndex;
                    locked = false;

                    HideFooterMessageImmediate();
                    RefreshMenuText();

                    ShowBossRushLockedMessage(
                        GetLocalizedResetSaveCompletedMessage(),
                        bossRushLockedMessageHex,
                        resetSaveCompletedShowSeconds
                    );

                    while (AnyPlayerHeld(PlayerAction.Start) || AnyPlayerHeld(PlayerAction.ActionA))
                        yield return null;

                    yield return null;
                    continue;
                }

                if (menuMode == MenuMode.PlayerCount)
                {
                    int chosenCount = menuIndex + 1;

                    if (GameSession.Instance != null)
                        GameSession.Instance.SetActivePlayerCount(chosenCount);

                    locked = true;
                    PlaySelectSfx();

                    if (cursorRenderer != null)
                        yield return PlayCursorConfirm();

                    if (pendingStartFlow == StartFlowMode.BossRush)
                    {
                        BossRushRequested = true;
                        yield return StartSelectedGameFlow();
                        yield break;
                    }

                    NormalGameRequested = true;
                    yield return StartSelectedGameFlow();
                    yield break;
                }
            }

            yield return null;
        }
    }

    int GetMenuItemCount()
    {
        if (menuMode == MenuMode.PlayerCount) return 4;
        if (menuMode == MenuMode.GameModes) return GAME_MODE_IDX_ONLINE + 1;
        if (menuMode == MenuMode.Options) return OptionsResetSaveIndex + 1;
        if (menuMode == MenuMode.Language) return GameTextDatabase.SupportedLanguages.Length;
        if (menuMode == MenuMode.Sound) return 4;
        if (menuMode == MenuMode.Online) return 1;
        if (menuMode == MenuMode.Chat) return 2;
        if (menuMode == MenuMode.Video) return 6;
        if (menuMode == MenuMode.ResetSaveConfirm) return 2;
        return updateAvailable ? 5 : 4;
    }

    int GetCurrentLanguageIndex()
    {
        GameLanguage current = SaveSystem.GetLanguage();
        GameLanguage[] languages = GameTextDatabase.SupportedLanguages;

        for (int i = 0; i < languages.Length; i++)
        {
            if (languages[i] == current)
                return i;
        }

        return 0;
    }

    string GetLocalizedBossRushLockedMessage()
    {
        string message = GameTextDatabase.Title?.BossRushLocked;
        return string.IsNullOrEmpty(message) ? bossRushLockedMessage : message;
    }

    string GetLocalizedResetSaveCompletedMessage()
    {
        string message = GameTextDatabase.Title?.SaveDataErased;
        return string.IsNullOrEmpty(message) ? resetSaveCompletedMessage : message;
    }

    int GetGameModeIndexForPendingStartFlow()
    {
        return pendingStartFlow switch
        {
            StartFlowMode.BossRush => GAME_MODE_IDX_BOSS_RUSH,
            _ => GAME_MODE_IDX_NORMAL
        };
    }

    IEnumerator StartSelectedGameFlow()
    {
        float d = Mathf.Max(0.01f, startGameFadeOutDuration);

        StageIntroTransition transition = StageIntroTransition.Instance;
        if (transition != null)
            transition.StartFadeOut(d, false);

        yield return new WaitForSecondsRealtime(d);

        if (GameMusicController.Instance != null)
            GameMusicController.Instance.StopMusic();

        if (titleScreenRawImage != null) titleScreenRawImage.gameObject.SetActive(false);
        if (menuText != null) menuText.gameObject.SetActive(false);
        if (cursorRenderer != null) cursorRenderer.gameObject.SetActive(false);
        if (pushStartText != null) pushStartText.gameObject.SetActive(false);
        if (footerText != null) footerText.gameObject.SetActive(false);
        if (bossRushLockedText != null) bossRushLockedText.gameObject.SetActive(false);
        if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
        if (versionText != null) versionText.gameObject.SetActive(false);
        if (titleLogoIntro != null) titleLogoIntro.HideImmediate();

        StopPushStartBlink();
        HideBossRushLockedMessageImmediate();
        Running = false;
    }

    IEnumerator StartControlsSceneFlow()
    {
        float d = Mathf.Max(0.01f, startGameFadeOutDuration);

        StageIntroTransition transition = StageIntroTransition.Instance;
        if (transition != null)
        {
            transition.StartFadeOut(d, false);
        }

        yield return new WaitForSecondsRealtime(d);

        if (GameMusicController.Instance != null)
            GameMusicController.Instance.StopMusic();

        if (titleScreenRawImage != null) titleScreenRawImage.gameObject.SetActive(false);
        if (menuText != null) menuText.gameObject.SetActive(false);
        if (cursorRenderer != null) cursorRenderer.gameObject.SetActive(false);
        if (pushStartText != null) pushStartText.gameObject.SetActive(false);
        if (footerText != null) footerText.gameObject.SetActive(false);
        if (bossRushLockedText != null) bossRushLockedText.gameObject.SetActive(false);
        if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
        if (versionText != null) versionText.gameObject.SetActive(false);
        if (titleLogoIntro != null) titleLogoIntro.HideImmediate();

        StopPushStartBlink();
        HideBossRushLockedMessageImmediate();
        Running = false;
    }

    IEnumerator ExitGame()
    {
        float wait = Mathf.Max(0f, exitDelayRealtime);
        if (wait > 0f)
            yield return new WaitForSecondsRealtime(wait);

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif

        StopPushStartBlink();
        HideBossRushLockedMessageImmediate();
        Running = false;
    }

    static string ColorWithAlpha(string rgbHexNoAlpha, float alpha01)
    {
        int a = Mathf.Clamp(Mathf.RoundToInt(alpha01 * 255f), 0, 255);
        return $"#{rgbHexNoAlpha}{a:X2}";
    }

    RectTransform resetPanel;

    void RefreshResetPanel()
    {
        if (menuMode != MenuMode.ResetSaveConfirm || menuText == null)
        {
            if (resetPanel != null)
                resetPanel.gameObject.SetActive(false);
            return;
        }

        RectTransform label = menuText.rectTransform;
        if (resetPanel == null)
        {
            var panel = new GameObject("ResetSavePanel", typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Outline));
            resetPanel = panel.GetComponent<RectTransform>();
            resetPanel.SetParent(label.parent, false);
            resetPanel.SetSiblingIndex(label.GetSiblingIndex());
            Image background = panel.GetComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.88f);
            background.raycastTarget = false;
            var border = panel.GetComponent<UnityEngine.UI.Outline>();
            border.effectColor = new Color(0.88f, 0.84f, 0.68f, 1f);
            border.effectDistance = new Vector2(2f, -2f);
        }

        resetPanel.gameObject.SetActive(true);
        menuText.ForceMeshUpdate();
        Bounds bounds = menuText.textBounds;
        float padding = MenuFontSizeScaled;
        resetPanel.localRotation = label.localRotation;
        resetPanel.localScale = label.localScale;
        resetPanel.sizeDelta = new Vector2(bounds.size.x + 3f * padding, Mathf.Max(bounds.size.y, 2f * Mathf.Max(Mathf.Abs(bounds.max.y), Mathf.Abs(bounds.min.y))) + padding);
        resetPanel.position = label.TransformPoint(label.rect.center);
    }

    // The long lists reach the logo and need the line of the prompt.
    bool HidesPushStart => menuMode is MenuMode.ResetSaveConfirm or MenuMode.Video or MenuMode.GameModes or MenuMode.Options;

    public void RefreshMenuText()
    {
        // Video may shift the label column. Always start from the authored layout,
        // including when returning to Options, Sound or the main title menu.
        ApplyMenuAnchoredPosition();
        RefreshMenuTextInternal();
        RefreshResetPanel();
        UpdateCursorPosition();

        if (HidesPushStart)
            StopPushStartBlink();
        else if (Running && pushStartRoutine == null)
            StartPushStartBlink();

        UpdatePushStartPosition();
        UpdateFooterPosition();
        UpdateBossRushLockedPosition();
        UpdateVideoValuesPosition();
    }

    void RefreshMenuTextInternal()
    {
        if (menuText == null)
            return;

        ApplyLanguageFontFallback();

        const string baseRgb = "FFFFE7";
        const string warnRgb = "#FF5A4A";
        int size = MenuFontSizeScaled;
        TitleScreenText text = GameTextDatabase.Title;

        if (pushStartText != null)
            pushStartText.text = $"<color={pushStartHex}>{text.PushStart}</color>";

        if (menuMode == MenuMode.Main)
        {
            string gameModes = $"<color=#{baseRgb}FF>{text.GameModes}</color>";
            string achievements = $"<color=#{baseRgb}FF>{text.Achievements}</color>";
            string options = $"<color=#{baseRgb}FF>{text.Options}</color>";
            string exit = $"<color=#{baseRgb}FF>{text.Exit}</color>";

            menuText.text =
                "<align=left>" +
                $"<size={size}>{gameModes}</size>\n" +
                $"<size={size}>{achievements}</size>\n" +
                $"<size={size}>{options}</size>\n" +
                (updateAvailable ? $"<size={size}><color=#FFD86AFF>{GameTextDatabase.Online.UpdateGame}</color></size>\n" : "") +
                $"<size={size}>{exit}</size>" +
                "</align>";

            if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
            return;
        }

        if (menuMode == MenuMode.GameModes)
        {
            string normal = $"<color=#{baseRgb}FF>{text.NormalGame}</color>";
            string bossRush = forceBossRushUnlocked
                ? $"<color=#{baseRgb}FF>{text.BossRush}</color>"
                : $"<color={ColorWithAlpha(baseRgb, bossRushLockedAlpha)}>{text.BossRush}</color>";
            string battleMode = $"<color=#{baseRgb}FF>{text.BattleMode}</color>";
            string online = $"<color=#{baseRgb}FF>{GameTextDatabase.Online.Online}</color>";

            menuText.text =
                "<align=left>" +
                $"<size={size}>{normal}</size>\n" +
                $"<size={size}>{battleMode}</size>\n" +
                $"<size={size}><color=#{baseRgb}FF>{RogueText.Get("Title")}</color></size>\n" +
                $"<size={size}><color=#{baseRgb}FF>{EndlessText.Get("Title")}</color></size>\n" +
                $"<size={size}>{bossRush}</size>\n" +
                $"<size={size}><color=#{baseRgb}FF>{StageText.StageCreator}</color></size>\n" +
                $"<size={size}>{online}</size>" +
                "</align>";

            if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
            return;
        }

        if (menuMode == MenuMode.Options)
        {
            string controls = $"<color=#{baseRgb}FF>{text.Controls}</color>";
            string language = $"<color=#{baseRgb}FF>{text.Language}</color>";
            string sound = $"<color=#{baseRgb}FF>{TitleLabel(text.Sound, "SOM")}</color>";
            string resetSave = $"<color={warnRgb}>{text.ResetSave}</color>";

            if (IsVideoMenuAvailable)
            {
                string video = $"<color=#{baseRgb}FF>{text.Video}</color>";

                menuText.text =
                    "<align=left>" +
                    $"<size={size}>{controls}</size>\n" +
                    $"<size={size}>{language}</size>\n" +
                    $"<size={size}>{sound}</size>\n" +
                    $"<size={size}>{video}</size>\n" +
                    $"<size={size}>DISCORD</size>\n" +
                    $"<size={size}>{GameTextDatabase.Online.Online}</size>\n" +
                    $"<size={size}>{resetSave}</size>" +
                    "</align>";
            }
            else
            {
                menuText.text =
                    "<align=left>" +
                    $"<size={size}>{controls}</size>\n" +
                    $"<size={size}>{language}</size>\n" +
                    $"<size={size}>{sound}</size>\n" +
                    $"<size={size}>DISCORD</size>\n" +
                    $"<size={size}>{GameTextDatabase.Online.Online}</size>\n" +
                    $"<size={size}>{resetSave}</size>" +
                    "</align>";
            }

            if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
            return;
        }

        if (menuMode == MenuMode.Online)
        {
            menuText.text = $"<align=left><size={size}>{GameTextDatabase.Online.ChatButton}</size></align>";
            if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
            return;
        }

        if (menuMode == MenuMode.Chat)
        {
            var labels = GameTextDatabase.Online;
            menuText.text = $"<align=left><size={size}>{labels.ChatSize}</size>\n<size={size}>{labels.ChatOpacity}</size></align>";
            EnsureVideoValuesText();
            if (videoValuesText != null)
                videoValuesText.text = $"{Assets.Scripts.Netcode.OnlineChatOverlay.ChatSize}px\n{Assets.Scripts.Netcode.OnlineChatOverlay.Opacity}%";
            return;
        }

        if (menuMode == MenuMode.Sound)
        {
            menuText.text =
                "<align=left>" +
                $"<size={size}>{GameTextDatabase.Online.MasterVolume}</size>\n" +
                $"<size={size}>{TitleLabel(text.MusicVolume, "MUSICA")}</size>\n" +
                $"<size={size}>{TitleLabel(text.SfxVolume, "SFX")}</size>\n" +
                $"<size={size}>{TitleLabel(text.Voices, "VOZES")}</size>" +
                "</align>";

            EnsureVideoValuesText();

            if (videoValuesText != null)
            {
                string music = $"{GameAudioSettings.VolumePercent(GameAudioSettings.MusicVolume)}%";
                string sfx = $"{GameAudioSettings.VolumePercent(GameAudioSettings.SfxVolume)}%";
                string voices = GameAudioSettings.VoicesEnabled ? text.On : text.Off;
                videoValuesText.text = $"{GameAudioSettings.VolumePercent(GameAudioSettings.MasterVolume)}%\n{music}\n{sfx}\n{voices}";
            }

            return;
        }

        if (menuMode == MenuMode.Language)
        {
            GameLanguage current = SaveSystem.GetLanguage();
            GameLanguage[] languages = GameTextDatabase.SupportedLanguages;
            string body = "<align=left>";

            for (int i = 0; i < languages.Length; i++)
            {
                GameLanguage language = languages[i];
                string color = language == current ? pushStartHex : $"#{baseRgb}FF";
                body += $"<size={size}><color={color}>{GameTextDatabase.GetLanguageNativeName(language)}</color></size>";
                if (i < languages.Length - 1)
                    body += "\n";
            }

            menuText.text = body + "</align>";

            if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
            return;
        }

        if (menuMode == MenuMode.PlayerCount)
        {
            string p1 = $"<color=#{baseRgb}FF>{text.Player1}</color>";
            string p2 = $"<color=#{baseRgb}FF>{text.Player2}</color>";
            string p3 = $"<color=#{baseRgb}FF>{text.Player3}</color>";
            string p4 = $"<color=#{baseRgb}FF>{text.Player4}</color>";

            menuText.text =
                "<align=left>" +
                $"<size={size}>{p1}</size>\n" +
                $"<size={size}>{p2}</size>\n" +
                $"<size={size}>{p3}</size>\n" +
                $"<size={size}>{p4}</size>" +
                "</align>";

            if (videoValuesText != null) videoValuesText.gameObject.SetActive(false);
            return;
        }

        if (menuMode == MenuMode.ResetSaveConfirm)
        {
            size = Mathf.Min(size, Mathf.Max(10, Mathf.FloorToInt(menuText.rectTransform.rect.width / 39f)));
            string l2 = $"<color={warnRgb}>{text.ResetWarning}</color>";
            string l3 = $"<color={pushStartHex}>{text.ResetNormalSaves}</color>";
            string l4 = $"<color={pushStartHex}>{text.ResetUnlocks}</color>";
            string l5 = $"<color={pushStartHex}>{text.ResetBossRushRecords}</color>";
            string l6 = $"<color={pushStartHex}>{text.ResetControls}</color>";
            string cancel = $"<color=#{baseRgb}FF>{text.Cancel}</color>";
            string confirm = $"<color={warnRgb}>{text.ResetSave}</color>";

            menuText.text =
                "<align=center>" +
                $"<size={size}>{l2}</size>\n" +
                $"<size={size}>{l3}</size>\n" +
                $"<size={size}>{l4}</size>\n" +
                $"<size={size}>{l5}</size>\n" +
                $"<size={size}>{l6}</size>\n" +
                $"<size={size}>{text.ResetAchievementsLanguage}</size>\n" +
                $"<size={size}><color={warnRgb}>{text.ResetPermanent}</color></size>\n" +
                "\n" +
                $"<size={size}>{cancel}</size>\n" +
                $"<size={size}>{confirm}</size>" +
                "</align>";

            if (videoValuesText != null)
                videoValuesText.gameObject.SetActive(false);

            return;
        }

        if (_videoFullscreen)
            _videoWindowMult = GetBestWindowMultiplierForCurrentMonitor();
        else
            _videoWindowMult = Mathf.Max(1, _videoWindowMultWindowed);

        menuText.text =
            "<align=left>" +
            $"<size={size}>{text.Fullscreen}</size>\n" +
            $"<size={size}>{text.WindowSize}</size>\n" +
            $"<size={size}>{text.DisplayMode}</size>\n" +
            $"<size={size}>{text.VideoBackground}</size>\n" +
            $"<size={size}>{text.ScreenFilter}</size>\n" +
            $"<size={size}>{text.FilterIntensity}</size>" +
            "</align>";

        EnsureVideoValuesText();

        if (videoValuesText != null)
        {
            string fs = _videoFullscreen ? text.On : text.Off;
            string ws = $"{Mathf.Max(1, _videoWindowMult)}x";
            SavedVideoSettings settings = SaveSystem.GetVideoSettings();
            string mode = text.DisplayModes[Mathf.Clamp(settings.displayMode, 0, 2)];
            int background = Mathf.Clamp(settings.background, 0, 10);
            string backdrop = background < 2 ? text.VideoBackgrounds[background] : $"{text.BackgroundImage} {background - 1:00}";
            string filter = text.ScreenFilters[settings.screenFilter];
            videoValuesText.text = $"{fs}\n{ws}\n{mode}\n{backdrop}\n{filter}\n{settings.filterIntensity}%";
        }
    }

    static string TitleLabel(string localized, string fallback)
    {
        return string.IsNullOrWhiteSpace(localized) ? fallback : localized;
    }

    void ApplyLanguageFontFallback()
    {
        GameLanguage language = SaveSystem.GetLanguage();
        if (language == GameLanguage.English && menuMode != MenuMode.Language)
            return;

        char probeCharacter = GetFallbackProbeCharacter(language);
        if (LocalizedTmpFontFallback.AllDraw(probeCharacter, menuText != null ? menuText.font : null,
                pushStartText != null ? pushStartText.font : null, footerText != null ? footerText.font : null,
                bossRushLockedText != null ? bossRushLockedText.font : null,
                videoValuesText != null ? videoValuesText.font : null))
            return;

        TMP_FontAsset fallback = ResolveJapaneseFallbackFontAsset(probeCharacter);
        if (fallback == null)
            return;

        AddFallbackFont(menuText != null ? menuText.font : null, fallback);
        AddFallbackFont(pushStartText != null ? pushStartText.font : null, fallback);
        AddFallbackFont(footerText != null ? footerText.font : null, fallback);
        AddFallbackFont(bossRushLockedText != null ? bossRushLockedText.font : null, fallback);
        AddFallbackFont(videoValuesText != null ? videoValuesText.font : null, fallback);
    }

    char GetFallbackProbeCharacter(GameLanguage language)
    {
        if (menuMode == MenuMode.Language || language == GameLanguage.Japanese)
            return '日';

        return language == GameLanguage.Spanish ? 'ñ' : 'ç';
    }

    TMP_FontAsset ResolveJapaneseFallbackFontAsset(char probeCharacter)
    {
        if (japaneseFallbackFontAsset != null)
        {
            if (japaneseFallbackFontAsset.HasCharacter(probeCharacter, true, true))
                return japaneseFallbackFontAsset;

            if (!warnedMissingJapaneseFallback)
            {
                warnedMissingJapaneseFallback = true;
                Debug.LogWarning($"[TitleScreen] Assigned fallback font [{japaneseFallbackFontAsset.name}] does not contain required character [{probeCharacter}].");
            }
        }

        TMP_FontAsset created = LocalizedTmpFontFallback.FindOsFallback(japaneseFallbackOsFontNames, probeCharacter,
            Mathf.Max(16, japaneseFallbackSamplingPointSize));
        if (created != null)
            return created;

        if (!warnedMissingJapaneseFallback)
        {
            warnedMissingJapaneseFallback = true;
            Debug.LogWarning($"[TitleScreen] No TMP fallback font was found for required character [{probeCharacter}]. Assign japaneseFallbackFontAsset or install a compatible OS font.");
        }

        return null;
    }

    static void AddFallbackFont(TMP_FontAsset source, TMP_FontAsset fallback)
    {
        if (source == null || fallback == null || source == fallback)
            return;

        if (source.fallbackFontAssetTable == null)
            source.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();

        if (!source.fallbackFontAssetTable.Contains(fallback))
            source.fallbackFontAssetTable.Add(fallback);
    }

    void StartPushStartBlink()
    {
        EnsurePushStartText();

        if (pushStartText == null)
            return;

        if (HidesPushStart)
        {
            pushStartText.gameObject.SetActive(false);
            return;
        }

        StopPushStartBlink();

        pushStartVisible = true;
        pushStartText.gameObject.SetActive(true);
        UpdatePushStartPosition();

        pushStartRoutine = StartCoroutine(PushStartBlinkRoutine());
    }

    void StopPushStartBlink()
    {
        if (pushStartRoutine != null)
        {
            StopCoroutine(pushStartRoutine);
            pushStartRoutine = null;
        }

        if (pushStartText != null)
            pushStartText.gameObject.SetActive(false);
    }

    IEnumerator PushStartBlinkRoutine()
    {
        WaitForSecondsRealtime wait = new(Mathf.Max(0.05f, pushStartBlinkInterval));

        while (Running)
        {
            if (menuMode == MenuMode.ResetSaveConfirm || menuMode == MenuMode.Video)
            {
                if (pushStartText != null)
                    pushStartText.gameObject.SetActive(false);

                pushStartRoutine = null;
                yield break;
            }

            pushStartVisible = !pushStartVisible;

            if (pushStartText != null)
                pushStartText.gameObject.SetActive(pushStartVisible);

            yield return wait;
        }

        pushStartRoutine = null;
    }

    void UpdatePushStartPosition()
    {
        if (menuText == null || pushStartRect == null)
            return;

        RectTransform root = GetUiRootForGeneratedText();
        if (root == null)
            return;

        menuText.ForceMeshUpdate();
        TMP_TextInfo ti = menuText.textInfo;
        if (ti == null || ti.lineCount <= 0)
            return;

        TMP_LineInfo first = ti.lineInfo[0];
        float yMenuLocal = first.ascender + PushStartYOffsetScaled + PushStartExtraYOffsetScaled;

        Vector3 world = menuText.rectTransform.TransformPoint(new Vector3(0f, yMenuLocal, 0f));
        Vector3 yRootLocal = root.InverseTransformPoint(world);
        float y = Mathf.Round(yRootLocal.y);

        pushStartRect.anchoredPosition = new Vector2(0f, y);
    }

    void UpdateFooterPosition()
    {
        if (menuText == null || footerRect == null || footerText == null)
            return;

        if (!footerText.gameObject.activeSelf)
            return;

        menuText.ForceMeshUpdate();
        TMP_TextInfo ti = menuText.textInfo;
        if (ti == null || ti.lineCount <= 0)
            return;

        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;

        for (int i = 0; i < ti.lineCount; i++)
        {
            TMP_LineInfo li = ti.lineInfo[i];
            minX = Mathf.Min(minX, li.lineExtents.min.x);
            maxX = Mathf.Max(maxX, li.lineExtents.max.x);
        }

        float centerX = (minX + maxX) * 0.5f;
        TMP_LineInfo last = ti.lineInfo[ti.lineCount - 1];
        float y = last.descender + FooterOffsetFromLastLineYScaled;

        footerRect.localPosition = new Vector3(Mathf.Round(centerX), Mathf.Round(y), 0f);
    }

    void ShowBossRushLockedMessage(string msg, string hex, float seconds)
    {
        EnsureBossRushLockedText();
        if (bossRushLockedText == null)
            return;

        if (bossRushLockedRoutine != null)
        {
            StopCoroutine(bossRushLockedRoutine);
            bossRushLockedRoutine = null;
        }

        bossRushLockedText.fontSize = BossRushLockedFontSizeScaled;
        bossRushLockedText.text = $"<color={hex}>{msg}</color>";
        bossRushLockedText.gameObject.SetActive(true);
        UpdateBossRushLockedPosition();

        bossRushLockedRoutine = StartCoroutine(BossRushLockedRoutine(seconds));
    }

    IEnumerator BossRushLockedRoutine(float seconds)
    {
        float t = Mathf.Max(0.05f, seconds);
        yield return new WaitForSecondsRealtime(t);
        HideBossRushLockedMessageImmediate();
    }

    void PlayResetSaveCompletedSfx()
    {
        if (resetSaveCompletedSfx == null || GameMusicController.Instance == null)
            return;

        GameMusicController.Instance.PlaySfx(resetSaveCompletedSfx, resetSaveCompletedVolume);
    }

    void ShowFooterMessage(string msg, string hex, float seconds)
    {
        EnsureFooterText();
        if (footerText == null)
            return;

        if (footerRoutine != null)
        {
            StopCoroutine(footerRoutine);
            footerRoutine = null;
        }

        footerText.fontSize = FooterFontSizeScaled;
        footerText.text = $"<color={hex}>{msg}</color>";
        footerText.gameObject.SetActive(true);
        UpdateFooterPosition();

        footerRoutine = StartCoroutine(FooterMessageRoutine(seconds));
    }

    IEnumerator FooterMessageRoutine(float seconds)
    {
        float t = Mathf.Max(0.05f, seconds);
        yield return new WaitForSecondsRealtime(t);
        HideFooterMessageImmediate();
    }

    void HideFooterMessageImmediate()
    {
        if (footerRoutine != null)
        {
            StopCoroutine(footerRoutine);
            footerRoutine = null;
        }

        if (footerText != null)
            footerText.gameObject.SetActive(false);
    }

    void PlayMoveSfx()
    {
        if (moveOptionSfx == null || GameMusicController.Instance == null)
            return;

        GameMusicController.Instance.PlaySfx(moveOptionSfx, moveOptionVolume);
    }

    void PlaySelectSfx()
    {
        if (selectOptionSfx == null || GameMusicController.Instance == null)
            return;

        GameMusicController.Instance.PlaySfx(selectOptionSfx, selectOptionVolume);
    }

    void PlayBackSfx()
    {
        if (backOptionSfx == null || GameMusicController.Instance == null)
            return;

        GameMusicController.Instance.PlaySfx(backOptionSfx, backOptionVolume);
    }

    void PlayDeniedSfx()
    {
        if (cursorDeniedAnimator != null)
            cursorDeniedAnimator.Play();

        if (GameMusicController.Instance == null)
            return;

        if (deniedOptionSfx != null)
            GameMusicController.Instance.PlaySfx(deniedOptionSfx, deniedOptionVolume);
        else if (backOptionSfx != null)
            GameMusicController.Instance.PlaySfx(backOptionSfx, backOptionVolume);
        else if (selectOptionSfx != null)
            GameMusicController.Instance.PlaySfx(selectOptionSfx, selectOptionVolume);
    }

    int Wrap(int v, int count)
    {
        if (count <= 0) return 0;
        v %= count;
        if (v < 0) v += count;
        return v;
    }

    void UpdateCursorPosition()
    {
        if (menuText == null || cursorRenderer == null)
            return;

        RectTransform root = GetEffectiveLayoutRoot();
        if (root == null)
            return;

        menuText.ForceMeshUpdate();
        TMP_TextInfo ti = menuText.textInfo;
        if (ti == null || ti.lineCount <= 0)
            return;

        int line = GetCursorVisualLineIndex(ti.lineCount);
        TMP_LineInfo li = ti.lineInfo[line];

        float yLocalMenu = (li.ascender + li.descender) * 0.5f;
        float xLocalMenu = li.lineExtents.min.x;

        Vector2 offs = CursorOffsetScaled;

        Vector3 world = menuText.rectTransform.TransformPoint(
            new Vector3(xLocalMenu + offs.x, yLocalMenu + offs.y, 0f)
        );

        Vector3 rootLocal = root.InverseTransformPoint(world);
        rootLocal.x = Mathf.Round(rootLocal.x);
        rootLocal.y = Mathf.Round(rootLocal.y);
        rootLocal.z = 0f;

        cursorRenderer.SetExternalBaseLocalPosition(rootLocal);
    }

    int GetCursorVisualLineIndex(int lineCount)
    {
        if (menuMode == MenuMode.ResetSaveConfirm)
            return Mathf.Clamp(RESET_SAVE_SELECTABLE_LINE_START + menuIndex, 0, lineCount - 1);

        return Mathf.Clamp(menuIndex, 0, lineCount - 1);
    }

    bool ResetEntireSaveFile()
    {
        try
        {
            string filePath = SaveSystem.SaveFilePath;
            if (File.Exists(filePath))
                File.Delete(filePath);
        }
        catch (System.Exception error)
        {
            Debug.LogWarning($"Save reset failed: {error.Message}");
            return false;
        }

        SaveSystem.Reload();
        SaveSystem.LoadControlsIntoInputManager();
        return true;
    }

    void HideBossRushLockedMessageImmediate()
    {
        if (bossRushLockedRoutine != null)
        {
            StopCoroutine(bossRushLockedRoutine);
            bossRushLockedRoutine = null;
        }

        if (bossRushLockedText != null)
            bossRushLockedText.gameObject.SetActive(false);
    }

    void RequestStabilizedLayoutRefresh(string context)
    {
        if (!isActiveAndEnabled)
            return;

        if (_stabilizedRefreshRoutine != null)
            StopCoroutine(_stabilizedRefreshRoutine);

        _stabilizedRefreshRoutine = StartCoroutine(StabilizedLayoutRefreshRoutine(context));
    }

    IEnumerator StabilizedLayoutRefreshRoutine(string context)
    {
        if (referenceRect == null)
            referenceRect = ResolveReferenceRect();

        Vector2 prev = Vector2.zero;
        int stableFrames = 0;

        for (int i = 0; i < 12; i++)
        {
            yield return null;
            Canvas.ForceUpdateCanvases();

            if (referenceRect == null)
                yield break;

            Vector2 current = referenceRect.rect.size;

            if ((current - prev).sqrMagnitude < 0.01f)
                stableFrames++;
            else
                stableFrames = 0;

            prev = current;

            if (stableFrames >= 2)
                break;
        }

        ApplyResolvedLayout(context);
        _stabilizedRefreshRoutine = null;
    }

    IEnumerator StabilizeLayoutBeforeShow()
    {
        if (referenceRect == null)
            referenceRect = ResolveReferenceRect();

        if (layoutRoot == null)
            layoutRoot = ResolveLayoutRoot();

        ForceApplySafeFrameViewportNow();
        Canvas.ForceUpdateCanvases();

        Vector2 prev = Vector2.zero;
        int stableFrames = 0;

        for (int i = 0; i < 12; i++)
        {
            yield return null;

            ForceApplySafeFrameViewportNow();
            Canvas.ForceUpdateCanvases();

            if (referenceRect == null)
                yield break;

            Vector2 current = referenceRect.rect.size;

            if ((current - prev).sqrMagnitude < 0.01f)
                stableFrames++;
            else
                stableFrames = 0;

            prev = current;

            if (stableFrames >= 2)
                break;
        }

        ApplyResolvedLayout("StabilizeLayoutBeforeShow");
    }

    void ForceApplySafeFrameViewportNow()
    {
        if (referenceRect == null)
            return;

        UICameraViewportFitterPixelRect fitter = referenceRect.GetComponent<UICameraViewportFitterPixelRect>();
        if (fitter == null)
            return;

        fitter.ForceApplyNow();
    }

    void Update()
    {
        WatchForRuntimeLayoutChanges();
    }

    void WatchForRuntimeLayoutChanges()
    {
        if (!isActiveAndEnabled)
            return;

        bool changed = false;
        string reason = "";

        if (Screen.width != _lastScreenWidth || Screen.height != _lastScreenHeight)
        {
            reason += $"Screen({_lastScreenWidth}x{_lastScreenHeight} -> {Screen.width}x{Screen.height}) ";
            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;
            changed = true;
        }

        if (referenceRect == null)
            referenceRect = ResolveReferenceRect();

        if (referenceRect != null)
        {
            Vector2 currentRefSize = referenceRect.rect.size;
            if ((currentRefSize - _lastReferenceRectSize).sqrMagnitude > 0.01f)
            {
                reason += $"RefSize({_lastReferenceRectSize} -> {currentRefSize}) ";
                _lastReferenceRectSize = currentRefSize;
                changed = true;
            }
        }

        if (changed)
            RequestStabilizedLayoutRefresh("RuntimeResolutionChange");
    }

    float ComputeFramePixelScale()
    {
        RectTransform root = GetEffectiveLayoutRoot();
        if (root == null)
            return 1f;

        Rect r = root.rect;

        float sx = r.width / Mathf.Max(1f, referenceWidth);
        float sy = r.height / Mathf.Max(1f, referenceHeight);

        return Mathf.Min(sx, sy);
    }

    IEnumerator PlayTitleIntroIfAny()
    {
        if (titleScreenRawImage == null)
            yield break;

        titleScreenRawImage.gameObject.SetActive(true);

        if (titleIntroPan != null)
        {
            yield return titleIntroPan.PlayIntro();
            yield break;
        }

        ApplyTitleVisualNow();
    }

    IEnumerator PlayTitleLogoIntroIfAny()
    {
        if (titleLogoIntro == null)
            yield break;

        RectTransform root = GetEffectiveLayoutRoot();

        titleLogoIntro.SetLayoutRoot(root);
        titleLogoIntro.SetPixelFrameScale(ComputeFramePixelScale());
        titleLogoIntro.PrepareAboveTop();

        yield return titleLogoIntro.PlayIntro();
    }

    void SkipRemainingTitleIntroToEnd()
    {
        if (titleScreenRawImage != null)
            titleScreenRawImage.gameObject.SetActive(true);

        if (titleIntroPan != null)
            titleIntroPan.PrepareStaticTopFrame();

        if (titleLogoIntro != null)
        {
            titleLogoIntro.SetLayoutRoot(GetEffectiveLayoutRoot());
            titleLogoIntro.SetPixelFrameScale(ComputeFramePixelScale());
            titleLogoIntro.CompleteImmediate();
        }
    }

    void OnRectTransformDimensionsChange()
    {
        if (!isActiveAndEnabled)
            return;

        RequestStabilizedLayoutRefresh("OnRectTransformDimensionsChange");
    }
}
