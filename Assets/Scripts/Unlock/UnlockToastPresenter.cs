using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class UnlockToastPresenter : MonoBehaviour
{
    const string RootName = "__UnlockToastPresenter";
    const string ToastRootName = "UnlockToastRoot";
    const string BackgroundName = "Background";
    const string IconName = "Icon";
    const string TitleName = "Title";
    const string SubtitleName = "Subtitle";
    const string UnlockSfxResourcesPath = "Sounds/LifeUp";
    public const string UnlockSfxSourceName = "TempUnlockToastSfx";
    static readonly bool EnableSurgicalLogs = false;
    static readonly bool EnableUnlockSfxLogs = false;

    static UnlockToastPresenter instanceInScene;

    [Header("Resources")]
    [SerializeField] string backgroundSpriteResourcePath = "UI/Unlocks/ToastBackground";
    [SerializeField] TMP_FontAsset fontAsset;
    [SerializeField] Material fontMaterial;

    [Header("Toast Duration")]
    private readonly float fadeInDuration = 0.16f;
    private readonly float visibleDuration = 5f;
    private readonly float fadeOutDuration = 0.20f;
    private readonly float queueGapDuration = 0.05f;
    private readonly float unlockSfxDebounceSeconds = 0.20f;

    [Header("Dynamic Scale (Pixel Perfect friendly)")]
    [SerializeField] bool dynamicScale = true;
    [SerializeField] int referenceWidth = 256;
    [SerializeField] int referenceHeight = 224;
    [SerializeField] bool useIntegerUpscale = true;
    [SerializeField, Min(1)] int designUpscale = 4;
    [SerializeField, Min(0.01f)] float extraScaleMultiplier = 1f;
    [SerializeField, Min(0.01f)] float minScale = 0.5f;
    [SerializeField, Min(0.01f)] float maxScale = 10f;

    [Header("Toast Design Size")]
    [SerializeField, Min(1)] float baseToastWidthAtDesign = 160f;
    [SerializeField, Min(1)] float baseToastHeightAtDesign = 48f;
    [SerializeField] Vector2 anchoredOffsetAtDesign = new(-8f, -8f);

    [Header("Toast Extra Scaling")]
    [SerializeField, Min(0.5f)] float toastScaleMultiplier = 1.75f;
    [SerializeField, Min(0.5f)] float textScaleMultiplier = 1.10f;
    [SerializeField, Range(0.20f, 0.90f)] float maxToastWidthPercentOfRoot = 0.70f;

    [Header("Layout")]
    [SerializeField, Min(1)] float baseLeftPadding = 8f;
    [SerializeField, Min(1)] float baseRightPadding = 8f;
    [SerializeField, Min(1)] float baseTopPadding = 8f;
    [SerializeField, Min(1)] float baseBottomPadding = 8f;
    [SerializeField, Min(1)] float baseIconSize = 32f;
    [SerializeField, Min(0)] float baseGapAfterIcon = 8f;
    [SerializeField, Min(0)] float baseTextVerticalOffset = 0f;
    [SerializeField, Min(1)] int baseTitleFontSizeAtDesign = 16;
    [SerializeField, Min(1)] int baseSubtitleFontSizeAtDesign = 12;
    [SerializeField, Min(0)] float baseLineSpacing = 2f;
    [SerializeField, Min(0)] float baseSafetyRightPadding = 6f;

    [Header("TMP Auto Size")]
    [SerializeField, Range(0.4f, 1f)] float titleMinScaleRatio = 0.72f;
    [SerializeField, Range(0.4f, 1f)] float subtitleMinScaleRatio = 0.78f;

    [Header("Colors")]
    [SerializeField] Color backgroundColor = new(1f, 1f, 1f, 1f);
    [SerializeField] Color iconColor = Color.white;
    [SerializeField] Color titleColor = new(0.98f, 0.90f, 0.36f, 1f);
    [SerializeField] Color subtitleColor = new(0.45f, 0.87f, 1f, 1f);
    [SerializeField] Color outlineColor = new(0.11f, 0.11f, 0.11f, 1f);
    [SerializeField, Range(0f, 1f)] float outlineWidth = 0.22f;

    RectTransform targetRoot;
    RectTransform persistentCanvasRoot;
    RectTransform toastRoot;
    Image backgroundImage;
    Image iconImage;
    TMP_Text titleText;
    TMP_Text subtitleText;
    CanvasGroup canvasGroup;
    Canvas persistentCanvas;
    GraphicRaycaster persistentRaycaster;
    CanvasScaler persistentCanvasScaler;
    AudioClip unlockSfx;
    float lastUnlockSfxRealtime = -999f;

    Material runtimeTitleMaterial;
    Material runtimeSubtitleMaterial;

    readonly Queue<ToastRequest> queue = new();
    Coroutine playRoutine;

    float lastUiScale = -999f;
    int lastBaseScaleInt = -999;
    Rect lastCamPixelRect;
    Rect lastCamViewportRect;
    Vector2 lastRootSize = new(float.MinValue, float.MinValue);

    readonly Vector3[] targetWorldCorners = new Vector3[4];

    sealed class ToastRequest
    {
        public string Title;
        public string Subtitle;
        public Sprite Icon;
    }

    public static void EnsureInScene()
    {
        if (instanceInScene != null && instanceInScene.gameObject != null)
        {
            instanceInScene.RefreshTargetRoot();
            instanceInScene.EnsureBuilt();
            SLog($"EnsureInScene | reused cached instance | activeInHierarchy={instanceInScene.gameObject.activeInHierarchy}");
            return;
        }

        UnlockToastPresenter existing = FindAnyPresenter();
        if (existing != null)
        {
            instanceInScene = existing;
            instanceInScene.RefreshTargetRoot();
            instanceInScene.EnsureBuilt();
            SLog($"EnsureInScene | found existing presenter | activeInHierarchy={instanceInScene.gameObject.activeInHierarchy}");
            return;
        }

        GameObject root = new GameObject(RootName, typeof(RectTransform));
        root.SetActive(true);
        DontDestroyOnLoad(root);

        instanceInScene = root.AddComponent<UnlockToastPresenter>();
        instanceInScene.EnsureBuilt();

        SLog("EnsureInScene | created persistent presenter");
    }

    public static void ShowAchievement(AchievementCatalog.AchievementInfo entry)
    {
        EnsureInScene();
        instanceInScene?.Enqueue(entry.Name, entry.RewardText, entry.LoadIcon?.Invoke());
    }

    public static void ShowCharacterUnlocked(string skin)
    {
        EnsureInScene();

        if (instanceInScene == null)
        {
            SLog($"ShowCharacterUnlocked aborted | instance null | skin={skin}");
            return;
        }

        var info = UnlockToastCatalog.Get(skin);
        Sprite icon = UnlockToastCatalog.LoadIcon(skin);

        SLog($"ShowCharacterUnlocked | skin={skin} | title={info.Title} | subtitle={info.Subtitle} | iconLoaded={(icon != null)}");

        instanceInScene.Enqueue(info.Title, info.Subtitle, icon);
    }

    public static void ShowBossRushUnlocked()
    {
        EnsureInScene();

        if (instanceInScene == null)
        {
            SLog("ShowBossRushUnlocked aborted | instance null");
            return;
        }

        var info = UnlockToastCatalog.GetBossRush();
        Sprite icon = UnlockToastCatalog.LoadBossRushIcon();

        SLog($"ShowBossRushUnlocked | title={info.Title} | subtitle={info.Subtitle} | iconLoaded={(icon != null)}");

        instanceInScene.Enqueue(info.Title, info.Subtitle, icon);
    }

    public static void ShowBattleModeStage11Unlocked()
    {
        ShowBattleModeStageUnlocked(11);
    }

    public static void ShowHardcoreUnlocked()
    {
        EnsureInScene();

        if (instanceInScene == null)
        {
            SLog("ShowHardcoreUnlocked aborted | instance null");
            return;
        }

        var info = UnlockToastCatalog.GetHardcore();
        Sprite icon = UnlockToastCatalog.LoadHardcoreIcon();

        SLog($"ShowHardcoreUnlocked | title={info.Title} | subtitle={info.Subtitle} | iconLoaded={(icon != null)}");

        instanceInScene.Enqueue(info.Title, info.Subtitle, icon);
    }

    public static void ShowBattleModeStageUnlocked(int stageIndex)
    {
        EnsureInScene();

        if (instanceInScene == null)
        {
            SLog($"ShowBattleModeStageUnlocked aborted | instance null | stage={stageIndex}");
            return;
        }

        var info = UnlockToastCatalog.GetBattleModeStage(stageIndex);
        Sprite icon = UnlockToastCatalog.LoadBattleModeStageIcon(stageIndex);

        SLog($"ShowBattleModeStageUnlocked | stage={stageIndex} | title={info.Title} | subtitle={info.Subtitle} | iconLoaded={(icon != null)}");

        instanceInScene.Enqueue(info.Title, info.Subtitle, icon);
    }

    void Awake()
    {
        if (instanceInScene != null && instanceInScene != this)
        {
            SLog("Awake | duplicate presenter destroyed");
            Destroy(gameObject);
            return;
        }

        instanceInScene = this;
        DontDestroyOnLoad(gameObject);

        SLog("Awake | persistent presenter ready");

        EnsureBuilt();
    }

    void OnEnable()
    {
        UnlockProgress.OnCharacterUnlocked -= HandleCharacterUnlocked;
        UnlockProgress.OnCharacterUnlocked += HandleCharacterUnlocked;

        UnlockProgress.OnBossRushUnlocked -= HandleBossRushUnlocked;
        UnlockProgress.OnBossRushUnlocked += HandleBossRushUnlocked;

        UnlockProgress.OnHardcoreUnlocked -= HandleHardcoreUnlocked;
        UnlockProgress.OnHardcoreUnlocked += HandleHardcoreUnlocked;

        UnlockProgress.OnBattleModeStage11Unlocked -= HandleBattleModeStage11Unlocked;
        UnlockProgress.OnBattleModeStage11Unlocked += HandleBattleModeStage11Unlocked;
        UnlockProgress.OnBattleModeStageUnlocked -= HandleBattleModeStageUnlocked;
        UnlockProgress.OnBattleModeStageUnlocked += HandleBattleModeStageUnlocked;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        lastUiScale = -999f;
        lastBaseScaleInt = -999;
        lastCamPixelRect = default;
        lastCamViewportRect = default;
        lastRootSize = new Vector2(float.MinValue, float.MinValue);

        EnsureBuilt();
        HideImmediatelyIfIdle();
        SLog("OnEnable");
    }

    void OnDisable()
    {
        UnlockProgress.OnCharacterUnlocked -= HandleCharacterUnlocked;
        UnlockProgress.OnBossRushUnlocked -= HandleBossRushUnlocked;
        UnlockProgress.OnHardcoreUnlocked -= HandleHardcoreUnlocked;
        UnlockProgress.OnBattleModeStage11Unlocked -= HandleBattleModeStage11Unlocked;
        UnlockProgress.OnBattleModeStageUnlocked -= HandleBattleModeStageUnlocked;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SLog("OnDisable");
    }

    void OnDestroy()
    {
        if (instanceInScene == this)
            instanceInScene = null;

        if (runtimeTitleMaterial != null)
            Destroy(runtimeTitleMaterial);

        if (runtimeSubtitleMaterial != null)
            Destroy(runtimeSubtitleMaterial);

        SLog("OnDestroy");
    }

    void Update()
    {
        RefreshTargetRootIfNeeded();
        ApplyRectScaleIfNeeded();
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (this == null)
            return;

        RefreshTargetRoot();
        EnsureBuilt();
        ApplyRectScaleIfNeeded(force: true);
        HideImmediatelyIfIdle();

        SLog($"OnSceneLoaded | scene={scene.name} | mode={mode}");
    }

    void HandleCharacterUnlocked(string skin)
    {
        SLog($"HandleCharacterUnlocked received | skin={skin}");
        ShowCharacterUnlocked(skin);
    }

    void HandleBossRushUnlocked()
    {
        SLog("HandleBossRushUnlocked received");
        ShowBossRushUnlocked();
    }

    void HandleHardcoreUnlocked()
    {
        SLog("HandleHardcoreUnlocked received");
        ShowHardcoreUnlocked();
    }

    void HandleBattleModeStage11Unlocked()
    {
        SLog("HandleBattleModeStage11Unlocked received");
        ShowBattleModeStageUnlocked(11);
    }

    void HandleBattleModeStageUnlocked(int stageIndex)
    {
        if (stageIndex == 11)
            return;

        SLog($"HandleBattleModeStageUnlocked received | stage={stageIndex}");
        ShowBattleModeStageUnlocked(stageIndex);
    }

    void Enqueue(string title, string subtitle, Sprite icon)
    {
        queue.Enqueue(new ToastRequest
        {
            Title = title,
            Subtitle = subtitle,
            Icon = icon
        });

        SLog($"Enqueue | title={title} | queueCount={queue.Count} | playRoutineNull={playRoutine == null} | activeInHierarchy={gameObject.activeInHierarchy}");

        if (playRoutine != null)
            return;

        playRoutine = StartCoroutine(PlayQueue());
        SLog("Enqueue | started PlayQueue coroutine");
    }

    IEnumerator PlayQueue()
    {
        SLog($"PlayQueue started | initialCount={queue.Count}");

        while (queue.Count > 0)
        {
            ToastRequest request = queue.Dequeue();

            SLog($"PlayQueue dequeue | title={request.Title} | remaining={queue.Count}");

            RefreshTargetRoot();
            EnsureBuilt();
            ApplyToast(request);

            yield return AnimateToast(0f, 1f, fadeInDuration);
            yield return new WaitForSecondsRealtime(visibleDuration);
            yield return AnimateToast(1f, 0f, fadeOutDuration);

            if (queueGapDuration > 0f)
                yield return new WaitForSecondsRealtime(queueGapDuration);
        }

        playRoutine = null;
        HideImmediatelyIfIdle();
        SLog("PlayQueue finished");
    }

    IEnumerator AnimateToast(float from, float to, float duration)
    {
        if (canvasGroup == null || toastRoot == null)
        {
            SLog($"AnimateToast aborted | canvasGroupNull={canvasGroup == null} | toastRootNull={toastRoot == null}");
            yield break;
        }

        float t = 0f;
        Vector2 shown = GetShownPosition();
        Vector2 hidden = GetHiddenPosition();

        SLog($"AnimateToast start | from={from} | to={to} | duration={duration:0.000} | shown={shown} | hidden={hidden}");

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float p = duration <= 0f ? 1f : Mathf.Clamp01(t / duration);
            float eased = 1f - Mathf.Pow(1f - p, 3f);

            canvasGroup.alpha = Mathf.Lerp(from, to, eased);
            toastRoot.anchoredPosition = Vector2.Lerp(
                from < to ? hidden : shown,
                from < to ? shown : hidden,
                eased);

            yield return null;
        }

        canvasGroup.alpha = to;
        toastRoot.anchoredPosition = to > 0.001f ? shown : hidden;

        SLog($"AnimateToast end | finalAlpha={canvasGroup.alpha:0.000} | finalPos={toastRoot.anchoredPosition}");
    }

    void ApplyToast(ToastRequest request)
    {
        if (titleText == null || subtitleText == null || iconImage == null || canvasGroup == null)
        {
            SLog($"ApplyToast aborted | titleNull={titleText == null} | subtitleNull={subtitleText == null} | iconNull={iconImage == null} | canvasGroupNull={canvasGroup == null}");
            return;
        }

        titleText.text = request.Title ?? "";
        subtitleText.text = request.Subtitle ?? "";
        TryPlayUnlockSfx();

        if (request.Icon != null)
        {
            iconImage.sprite = request.Icon;
            iconImage.enabled = true;
            iconImage.color = iconColor;
        }
        else
        {
            iconImage.sprite = null;
            iconImage.enabled = false;
        }

        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        ApplyRectScaleIfNeeded(force: true);
        toastRoot.anchoredPosition = GetHiddenPosition();

        SLog($"ApplyToast | title={titleText.text} | subtitle={subtitleText.text} | iconEnabled={iconImage.enabled} | toastSize={(toastRoot != null ? toastRoot.sizeDelta.ToString() : "null")} | hiddenPos={toastRoot.anchoredPosition}");
    }

    void TryPlayUnlockSfx()
    {
        float now = Time.unscaledTime;
        UnlockSfxLog($"TryPlayUnlockSfx requested | now={now:0.000} | last={lastUnlockSfxRealtime:0.000} | listenerPaused={AudioListener.pause} | activeScene={SceneManager.GetActiveScene().name}");

        if (now - lastUnlockSfxRealtime < unlockSfxDebounceSeconds)
        {
            UnlockSfxLog($"TryPlayUnlockSfx skipped by debounce | elapsed={(now - lastUnlockSfxRealtime):0.000} | debounce={unlockSfxDebounceSeconds:0.000}");
            SLog($"TryPlayUnlockSfx skipped by debounce | elapsed={(now - lastUnlockSfxRealtime):0.000}");
            return;
        }

        lastUnlockSfxRealtime = now;
        PlayUnlockSfx();
    }

    void PlayUnlockSfx()
    {
        if (unlockSfx == null)
        {
            unlockSfx = Resources.Load<AudioClip>(UnlockSfxResourcesPath);
            UnlockSfxLog($"PlayUnlockSfx loaded resource | path={UnlockSfxResourcesPath} | found={(unlockSfx != null)}");
        }

        if (unlockSfx == null)
        {
            UnlockSfxLog($"PlayUnlockSfx aborted | missing resource={UnlockSfxResourcesPath}");
            SLog($"PlayUnlockSfx aborted | missing resource={UnlockSfxResourcesPath}");
            return;
        }

        GameObject temp = new GameObject(UnlockSfxSourceName);
        DontDestroyOnLoad(temp);

        AudioSource source = temp.AddComponent<AudioSource>();
        source.loop = false;
        source.playOnAwake = false;
        source.ignoreListenerPause = true;

        AudioSource musicSource = GameMusicController.Instance != null
            ? GameMusicController.Instance.GetMusicSource()
            : null;

        if (musicSource != null)
            source.outputAudioMixerGroup = musicSource.outputAudioMixerGroup;

        GameAudioSettings.PlaySfxClip(source, unlockSfx);

        Destroy(temp, unlockSfx.length + 0.1f);
        UnlockSfxLog($"PlayUnlockSfx via protected temporary AudioSource | source='{temp.name}' | clip='{unlockSfx.name}' | length={unlockSfx.length:0.000} | listenerPaused={AudioListener.pause} | isPlaying={source.isPlaying}");
        SLog("PlayUnlockSfx via temporary AudioSource");
    }

    static void UnlockSfxLog(string message)
    {
        if (!EnableUnlockSfxLogs)
            return;

        Debug.Log($"[UnlockToastSfx] {message}");
    }

    void EnsureBuilt()
    {
        EnsurePersistentCanvas();
        RefreshTargetRoot();

        RectTransform rootRect = transform as RectTransform;
        ApplyRootStretch(rootRect);

        transform.SetAsLastSibling();

        if (toastRoot == null)
        {
            GameObject toastGo = new GameObject(ToastRootName, typeof(RectTransform), typeof(CanvasGroup));
            toastGo.transform.SetParent(transform, false);
            toastRoot = toastGo.GetComponent<RectTransform>();
            canvasGroup = toastGo.GetComponent<CanvasGroup>();

            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            SLog("EnsureBuilt | created toastRoot + canvasGroup");
        }

        if (backgroundImage == null)
        {
            GameObject bgGo = new GameObject(BackgroundName, typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(toastRoot, false);
            backgroundImage = bgGo.GetComponent<Image>();
            backgroundImage.raycastTarget = false;
            SLog("EnsureBuilt | created background image");
        }

        if (iconImage == null)
        {
            GameObject iconGo = new GameObject(IconName, typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(toastRoot, false);
            iconImage = iconGo.GetComponent<Image>();
            iconImage.raycastTarget = false;
            iconImage.preserveAspect = true;
            SLog("EnsureBuilt | created icon image");
        }

        if (titleText == null)
        {
            GameObject titleGo = new GameObject(TitleName, typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(toastRoot, false);
            titleText = titleGo.GetComponent<TextMeshProUGUI>();
            SLog("EnsureBuilt | created title text");
        }

        if (subtitleText == null)
        {
            GameObject subtitleGo = new GameObject(SubtitleName, typeof(RectTransform), typeof(TextMeshProUGUI));
            subtitleGo.transform.SetParent(toastRoot, false);
            subtitleText = subtitleGo.GetComponent<TextMeshProUGUI>();
            SLog("EnsureBuilt | created subtitle text");
        }

        if (fontAsset == null)
            fontAsset = Resources.Load<TMP_FontAsset>("Fonts/PressStart2P-Regular SDF");

        SetupText(titleText, true);
        SetupText(subtitleText, false);

        Sprite bgSprite = null;
        if (!string.IsNullOrWhiteSpace(backgroundSpriteResourcePath))
            bgSprite = Resources.Load<Sprite>(backgroundSpriteResourcePath);

        backgroundImage.sprite = bgSprite;
        backgroundImage.type = bgSprite != null ? Image.Type.Sliced : Image.Type.Simple;
        backgroundImage.color = backgroundColor;

        ApplyRectScaleIfNeeded(force: true);
        HideImmediatelyIfIdle();

        SLog($"EnsureBuilt | targetRoot={(targetRoot != null ? targetRoot.name : "null")} | fontLoaded={(fontAsset != null)} | bgLoaded={(bgSprite != null)}");
    }

    void EnsurePersistentCanvas()
    {
        if (persistentCanvas == null)
            persistentCanvas = gameObject.GetComponent<Canvas>();

        if (persistentCanvas == null)
            persistentCanvas = gameObject.AddComponent<Canvas>();

        if (persistentCanvasScaler == null)
            persistentCanvasScaler = gameObject.GetComponent<CanvasScaler>();

        if (persistentCanvasScaler == null)
            persistentCanvasScaler = gameObject.AddComponent<CanvasScaler>();

        if (persistentRaycaster == null)
            persistentRaycaster = gameObject.GetComponent<GraphicRaycaster>();

        if (persistentRaycaster == null)
            persistentRaycaster = gameObject.AddComponent<GraphicRaycaster>();

        persistentCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        persistentCanvas.sortingOrder = 32760;
        persistentCanvas.pixelPerfect = true;
        persistentCanvas.overrideSorting = true;
        persistentCanvas.gameObject.name = RootName;

        persistentCanvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        persistentCanvasScaler.scaleFactor = 1f;
        persistentCanvasScaler.referencePixelsPerUnit = 16f;

        if (persistentRaycaster != null)
            persistentRaycaster.enabled = false;

        RectTransform selfRt = transform as RectTransform;
        if (selfRt != null)
        {
            selfRt.anchorMin = Vector2.zero;
            selfRt.anchorMax = Vector2.one;
            selfRt.pivot = new Vector2(0.5f, 0.5f);
            selfRt.offsetMin = Vector2.zero;
            selfRt.offsetMax = Vector2.zero;
            selfRt.anchoredPosition = Vector2.zero;
            selfRt.localScale = Vector3.one;
        }

        persistentCanvasRoot = transform as RectTransform;

        SLog("EnsurePersistentCanvas | configured persistent overlay canvas on presenter root");
    }

    void HideImmediatelyIfIdle()
    {
        if (toastRoot == null || canvasGroup == null)
            return;

        if (playRoutine != null || queue.Count > 0)
            return;

        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        toastRoot.anchoredPosition = GetHiddenPosition();

        if (iconImage != null)
        {
            iconImage.sprite = null;
            iconImage.enabled = false;
        }

        if (titleText != null)
            titleText.text = string.Empty;

        if (subtitleText != null)
            subtitleText.text = string.Empty;
    }

    void SetupText(TMP_Text text, bool isTitle)
    {
        if (text == null)
            return;

        if (fontAsset != null)
            text.font = fontAsset;

        Material sourceMaterial = null;
        if (fontMaterial != null)
            sourceMaterial = fontMaterial;
        else if (text.font != null && text.font.material != null)
            sourceMaterial = text.font.material;

        if (sourceMaterial != null)
        {
            Material runtimeMaterial = new Material(sourceMaterial);
            ApplyMaterialColors(runtimeMaterial, isTitle ? titleColor : subtitleColor);

            if (isTitle)
            {
                if (runtimeTitleMaterial != null)
                    Destroy(runtimeTitleMaterial);

                runtimeTitleMaterial = runtimeMaterial;
                text.fontSharedMaterial = runtimeTitleMaterial;
            }
            else
            {
                if (runtimeSubtitleMaterial != null)
                    Destroy(runtimeSubtitleMaterial);

                runtimeSubtitleMaterial = runtimeMaterial;
                text.fontSharedMaterial = runtimeSubtitleMaterial;
            }
        }

        text.raycastTarget = false;
        text.alignment = TextAlignmentOptions.Left;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        text.enableAutoSizing = true;
        text.color = isTitle ? titleColor : subtitleColor;
        LocalizedTmpFontFallback.Apply(text);

        SLog($"SetupText | isTitle={isTitle} | hasFont={(text.font != null)} | hasMaterial={(sourceMaterial != null)}");
    }

    void ApplyMaterialColors(Material mat, Color faceColor)
    {
        if (mat == null)
            return;

        if (mat.HasProperty("_FaceColor"))
            mat.SetColor("_FaceColor", faceColor);

        if (mat.HasProperty("_OutlineColor"))
            mat.SetColor("_OutlineColor", outlineColor);

        if (mat.HasProperty("_OutlineWidth"))
            mat.SetFloat("_OutlineWidth", outlineWidth);
    }

    void RefreshTargetRoot()
    {
        targetRoot = FindTargetRoot();
    }

    void RefreshTargetRootIfNeeded()
    {
        if (targetRoot == null || !targetRoot.gameObject.scene.isLoaded)
        {
            RefreshTargetRoot();
            ApplyRectScaleIfNeeded(force: true);
            HideImmediatelyIfIdle();
            SLog($"RefreshTargetRootIfNeeded | currentRoot={(targetRoot != null ? targetRoot.name : "null")}");
            return;
        }

        Vector2 rootSize = targetRoot.rect.size;
        if (rootSize != lastRootSize)
        {
            lastRootSize = rootSize;
            ApplyRectScaleIfNeeded(force: true);
            HideImmediatelyIfIdle();
            SLog($"RefreshTargetRootIfNeeded | root size changed to {rootSize}");
        }
    }

    static UnlockToastPresenter FindAnyPresenter()
    {
        UnlockToastPresenter[] presenters = FindObjectsByType<UnlockToastPresenter>(FindObjectsInactive.Include);

        if (presenters == null || presenters.Length == 0)
            return null;

        UnlockToastPresenter first = presenters[0];

        for (int i = 1; i < presenters.Length; i++)
        {
            if (presenters[i] != null && presenters[i] != first)
            {
                SLog($"FindAnyPresenter | destroying duplicate presenter={presenters[i].name}");
                Destroy(presenters[i].gameObject);
            }
        }

        return first;
    }

    static RectTransform FindTargetRoot()
    {
        GameObject safeFrameGo = GameObject.Find("SafeFrame4x3");
        if (safeFrameGo != null &&
            safeFrameGo.activeInHierarchy &&
            safeFrameGo.TryGetComponent<RectTransform>(out RectTransform safeFrameRt))
        {
            SLog("FindTargetRoot | using active SafeFrame4x3");
            return safeFrameRt;
        }

        UICameraViewportFitter[] fitters = FindObjectsByType<UICameraViewportFitter>(FindObjectsInactive.Include);
        for (int i = 0; i < fitters.Length; i++)
        {
            if (fitters[i] == null || !fitters[i].gameObject.activeInHierarchy)
                continue;

            RectTransform rt = fitters[i].transform as RectTransform;
            if (rt != null && rt.gameObject.activeInHierarchy)
            {
                SLog($"FindTargetRoot | using active UICameraViewportFitter root={rt.name}");
                return rt;
            }
        }

        SLog("FindTargetRoot | no scene safe root found, using overlay canvas");
        return null;
    }

    Rect GetMainCameraViewportRect()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return new Rect(0f, 0f, 1f, 1f);

        return cam.rect;
    }

    Rect GetMainCameraPixelRect()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return new Rect(0f, 0f, Screen.width, Screen.height);

        return cam.pixelRect;
    }

    Rect GetTargetScreenRect()
    {
        if (targetRoot != null)
        {
            targetRoot.GetWorldCorners(targetWorldCorners);

            Vector3 bl = RectTransformUtility.WorldToScreenPoint(null, targetWorldCorners[0]);
            Vector3 tr = RectTransformUtility.WorldToScreenPoint(null, targetWorldCorners[2]);

            Rect rect = Rect.MinMaxRect(bl.x, bl.y, tr.x, tr.y);
            return rect;
        }

        return GetMainCameraPixelRect();
    }

    float UiScale
    {
        get
        {
            float canvasScale = 1f;
            if (persistentCanvas != null)
                canvasScale = Mathf.Max(0.01f, persistentCanvas.scaleFactor);

            if (!dynamicScale)
            {
                float fallback = 1f / canvasScale;
                lastBaseScaleInt = -1;
                lastUiScale = fallback;
                return fallback;
            }

            float usedW;
            float usedH;

            if (targetRoot != null)
            {
                Vector2 rootSize = targetRoot.rect.size;
                usedW = Mathf.Max(1f, rootSize.x);
                usedH = Mathf.Max(1f, rootSize.y);
            }
            else
            {
                Rect camPixelRect = GetMainCameraPixelRect();
                usedW = camPixelRect.width;
                usedH = camPixelRect.height;
            }

            float sx = usedW / Mathf.Max(1f, referenceWidth);
            float sy = usedH / Mathf.Max(1f, referenceHeight);
            float baseScaleRaw = Mathf.Min(sx, sy);

            float baseScaleForUi = useIntegerUpscale ? Mathf.Round(baseScaleRaw) : baseScaleRaw;
            if (baseScaleForUi < 1f)
                baseScaleForUi = 1f;

            int baseScaleInt = Mathf.Max(1, Mathf.RoundToInt(baseScaleForUi));

            float normalized = baseScaleInt / Mathf.Max(1f, designUpscale);
            float ui = normalized * Mathf.Max(0.01f, extraScaleMultiplier);

            ui /= canvasScale;
            ui = Mathf.Clamp(ui, minScale, maxScale);

            lastBaseScaleInt = baseScaleInt;
            lastUiScale = ui;

            return ui;
        }
    }

    int TextS(int baseSize)
    {
        return Mathf.Clamp(Mathf.RoundToInt(baseSize * UiScale * textScaleMultiplier), 8, 300);
    }

    float ToastPx(float basePx)
    {
        return Mathf.Round(basePx * UiScale * toastScaleMultiplier);
    }

    float TextPx(float basePx)
    {
        return Mathf.Round(basePx * UiScale * textScaleMultiplier);
    }

    void ApplyRootStretch(RectTransform rootRect)
    {
        if (rootRect == null)
            return;

        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        rootRect.anchoredPosition = Vector2.zero;
        rootRect.localScale = Vector3.one;
    }

    void ApplyRectScaleIfNeeded(bool force = false)
    {
        if (toastRoot == null || backgroundImage == null || iconImage == null || titleText == null || subtitleText == null)
            return;

        Rect camPixelRect = GetMainCameraPixelRect();
        Rect camViewportRect = GetMainCameraViewportRect();
        float uiScale = UiScale;
        Vector2 rootSize = targetRoot != null ? targetRoot.rect.size : new Vector2(Screen.width, Screen.height);

        bool changed =
            force ||
            camPixelRect != lastCamPixelRect ||
            camViewportRect != lastCamViewportRect ||
            Mathf.Abs(lastUiScale - uiScale) > 0.001f ||
            rootSize != lastRootSize;

        if (!changed)
            return;

        lastCamPixelRect = camPixelRect;
        lastCamViewportRect = camViewportRect;
        lastRootSize = rootSize;

        ApplyRootStretch(transform as RectTransform);

        float left = ToastPx(baseLeftPadding);
        float right = ToastPx(baseRightPadding + baseSafetyRightPadding);
        float top = ToastPx(baseTopPadding);
        float bottom = ToastPx(baseBottomPadding);
        float iconSize = ToastPx(baseIconSize);
        float gap = ToastPx(baseGapAfterIcon);
        float textOffsetY = TextPx(baseTextVerticalOffset);
        float lineSpacing = TextPx(baseLineSpacing);

        int titleMaxSize = TextS(baseTitleFontSizeAtDesign);
        int subtitleMaxSize = TextS(baseSubtitleFontSizeAtDesign);

        titleText.enableAutoSizing = true;
        titleText.fontSizeMax = titleMaxSize;
        titleText.fontSizeMin = Mathf.Max(8, Mathf.RoundToInt(titleMaxSize * titleMinScaleRatio));
        titleText.textWrappingMode = TextWrappingModes.Normal;
        titleText.overflowMode = TextOverflowModes.Overflow;

        subtitleText.enableAutoSizing = true;
        subtitleText.fontSizeMax = subtitleMaxSize;
        subtitleText.fontSizeMin = Mathf.Max(8, Mathf.RoundToInt(subtitleMaxSize * subtitleMinScaleRatio));
        subtitleText.textWrappingMode = TextWrappingModes.Normal;
        subtitleText.overflowMode = TextOverflowModes.Overflow;

        float minWidth = ToastPx(baseToastWidthAtDesign);
        float minHeight = ToastPx(baseToastHeightAtDesign);

        float maxWidthFromRoot = rootSize.x > 0f
            ? Mathf.Floor(rootSize.x * maxToastWidthPercentOfRoot)
            : minWidth;

        if (maxWidthFromRoot < minWidth)
            maxWidthFromRoot = minWidth;

        float availableTextWidthAtMax = Mathf.Max(16f, maxWidthFromRoot - left - iconSize - gap - right);

        float measureHeight = Mathf.Max(200f, rootSize.y > 0f ? rootSize.y : 200f);
        titleText.rectTransform.sizeDelta = new Vector2(availableTextWidthAtMax, measureHeight);
        subtitleText.rectTransform.sizeDelta = new Vector2(availableTextWidthAtMax, measureHeight);

        titleText.ForceMeshUpdate();
        subtitleText.ForceMeshUpdate();

        float preferredTextWidth = Mathf.Max(titleText.preferredWidth, subtitleText.preferredWidth);
        float contentWidth = left + iconSize + gap + preferredTextWidth + right;
        float finalWidth = Mathf.Clamp(Mathf.Ceil(contentWidth), minWidth, maxWidthFromRoot);
        float finalTextWidth = Mathf.Max(16f, finalWidth - left - iconSize - gap - right);

        titleText.rectTransform.sizeDelta = new Vector2(finalTextWidth, measureHeight);
        subtitleText.rectTransform.sizeDelta = new Vector2(finalTextWidth, measureHeight);
        titleText.ForceMeshUpdate();
        subtitleText.ForceMeshUpdate();

        float titleHeight = Mathf.Ceil(Mathf.Max(titleMaxSize + TextPx(6f), titleText.preferredHeight + TextPx(4f)));
        float subtitleHeight = Mathf.Ceil(Mathf.Max(subtitleMaxSize + TextPx(6f), subtitleText.preferredHeight + TextPx(4f)));
        float contentTextHeight = top + bottom + titleHeight + lineSpacing + subtitleHeight;
        float contentIconHeight = top + bottom + iconSize;
        float contentHeight = Mathf.Max(minHeight, contentTextHeight, contentIconHeight);
        float finalHeight = Mathf.Ceil(contentHeight);

        toastRoot.anchorMin = new Vector2(1f, 1f);
        toastRoot.anchorMax = new Vector2(1f, 1f);
        toastRoot.pivot = new Vector2(1f, 1f);
        toastRoot.sizeDelta = new Vector2(finalWidth, finalHeight);
        toastRoot.anchoredPosition = canvasGroup != null && canvasGroup.alpha > 0.001f ? GetShownPosition() : GetHiddenPosition();

        RectTransform bgRt = backgroundImage.rectTransform;
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;

        RectTransform iconRt = iconImage.rectTransform;
        iconRt.anchorMin = new Vector2(0f, 0.5f);
        iconRt.anchorMax = new Vector2(0f, 0.5f);
        iconRt.pivot = new Vector2(0f, 0.5f);
        iconRt.sizeDelta = new Vector2(iconSize, iconSize);
        iconRt.anchoredPosition = new Vector2(left, 0f);
        iconImage.preserveAspect = true;

        float textLeft = left + iconSize + gap;
        float textRightInset = right;

        RectTransform titleRt = titleText.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0f, 1f);
        titleRt.offsetMin = new Vector2(textLeft, -(top + titleHeight + textOffsetY));
        titleRt.offsetMax = new Vector2(-textRightInset, -(top + textOffsetY));

        RectTransform subtitleRt = subtitleText.rectTransform;
        subtitleRt.anchorMin = new Vector2(0f, 1f);
        subtitleRt.anchorMax = new Vector2(1f, 1f);
        subtitleRt.pivot = new Vector2(0f, 1f);
        subtitleRt.offsetMin = new Vector2(textLeft, -(top + titleHeight + lineSpacing + subtitleHeight + textOffsetY));
        subtitleRt.offsetMax = new Vector2(-textRightInset, -(top + titleHeight + lineSpacing + textOffsetY));
    }

    Vector2 GetShownPosition()
    {
        Rect targetScreenRect = GetTargetScreenRect();
        float x = (targetScreenRect.xMax - Screen.width) + ToastPx(anchoredOffsetAtDesign.x);
        float y = (targetScreenRect.yMax - Screen.height) + ToastPx(anchoredOffsetAtDesign.y);
        return new Vector2(x, y);
    }

    Vector2 GetHiddenPosition()
    {
        Vector2 shown = GetShownPosition();
        float extra = toastRoot != null ? toastRoot.sizeDelta.y + ToastPx(10f) : ToastPx(baseToastHeightAtDesign);
        return new Vector2(shown.x, shown.y + extra);
    }

    public static void ShowNightmareUnlocked()
    {
        EnsureInScene();

        if (instanceInScene == null)
        {
            SLog("ShowNightmareUnlocked aborted | instance null");
            return;
        }

        var info = UnlockToastCatalog.GetNightmare();
        Sprite icon = UnlockToastCatalog.LoadNightmareIcon();

        SLog($"ShowNightmareUnlocked | title={info.Title} | subtitle={info.Subtitle} | iconLoaded={(icon != null)}");

        instanceInScene.Enqueue(info.Title, info.Subtitle, icon);
    }

    static void SLog(string message)
    {
        if (!EnableSurgicalLogs)
            return;

        Debug.Log($"[UnlockToastPresenter] {message}");
    }
}
