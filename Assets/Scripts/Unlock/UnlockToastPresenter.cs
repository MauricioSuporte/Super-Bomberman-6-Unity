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

    // Everything is measured in pixels of the game (256 x 224) and then scaled like the picture itself:
    // sharp pixels, proportional or stretched, whatever the video settings ask for.
    const float Width = 160f, Height = 48f, Margin = 6f;
    const float IconLeft = 8f, IconSize = 32f, TextLeft = 46f, TextRight = 9f;
    const float TitleTop = 9f, TitleHeight = 10f, SubtitleTop = 20f, SubtitleHeight = 20f;
    const float TitleSize = 8f, SubtitleSize = 7f, SmallestText = 4.5f;

    [Header("Colors")]
    [SerializeField] Color backgroundColor = new(1f, 1f, 1f, 1f);
    [SerializeField] Color iconColor = Color.white;
    [SerializeField] Color titleColor = new(0.98f, 0.90f, 0.36f, 1f);
    [SerializeField] Color subtitleColor = new(0.45f, 0.87f, 1f, 1f);
    [SerializeField] Color outlineColor = new(0.11f, 0.11f, 0.11f, 1f);
    [SerializeField, Range(0f, 1f)] float outlineWidth = 0f; // The panel is dark. An outline swallows the thin strokes of the Japanese letters.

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

    Rect viewport;
    Vector3 scale = Vector3.one;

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
            instanceInScene.EnsureBuilt();
            SLog($"EnsureInScene | reused cached instance | activeInHierarchy={instanceInScene.gameObject.activeInHierarchy}");
            return;
        }

        UnlockToastPresenter existing = FindAnyPresenter();
        if (existing != null)
        {
            instanceInScene = existing;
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

    public static void ShowHardBossesUnlocked()
    {
        if (!Application.isPlaying) return;
        EnsureInScene();
        if (instanceInScene == null) return;
        var info = UnlockToastCatalog.GetHardBosses();
        instanceInScene.Enqueue(info.Title, info.Subtitle, UnlockToastCatalog.LoadHardBossesIcon());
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
        Fit();
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (this == null)
            return;

        EnsureBuilt();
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

        Fit();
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

        Arrange();
        Fit();
        HideImmediatelyIfIdle();

        SLog($"EnsureBuilt | fontLoaded={(fontAsset != null)} | bgLoaded={(bgSprite != null)}");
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
        text.alignment = isTitle ? TextAlignmentOptions.Left : TextAlignmentOptions.TopLeft;
        text.textWrappingMode = isTitle ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        text.enableAutoSizing = true;
        text.fontSizeMax = isTitle ? TitleSize : SubtitleSize;
        text.fontSizeMin = SmallestText;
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

    void Fit()
    {
        if (toastRoot == null)
            return;

        Rect next = PixelPerfectViewport.ResolveFinalPixelRect(Camera.main);
        if (next.width < 1f || next.height < 1f)
            next = new Rect(0f, 0f, Screen.width, Screen.height);

        Vector3 nextScale = PixelPerfectViewport.ResolveUiScale(next.size, SaveSystem.GetVideoSettings().displayMode);
        if (next == viewport && nextScale == scale)
            return;

        viewport = next;
        scale = nextScale;
        toastRoot.localScale = scale;
        toastRoot.anchoredPosition = canvasGroup != null && canvasGroup.alpha > 0.001f ? GetShownPosition() : GetHiddenPosition();
    }

    void Arrange()
    {
        toastRoot.anchorMin = toastRoot.anchorMax = Vector2.zero;
        toastRoot.pivot = Vector2.one;
        toastRoot.sizeDelta = new Vector2(Width, Height);
        Place(backgroundImage.rectTransform, 0f, 0f, Width, Height);
        Place(iconImage.rectTransform, IconLeft, (Height - IconSize) * 0.5f, IconSize, IconSize);
        Place(titleText.rectTransform, TextLeft, TitleTop, Width - TextLeft - TextRight, TitleHeight);
        Place(subtitleText.rectTransform, TextLeft, SubtitleTop, Width - TextLeft - TextRight, SubtitleHeight);
    }

    static void Place(RectTransform rect, float left, float top, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(left, -top);
        rect.sizeDelta = new Vector2(width, height);
    }

    Vector2 GetShownPosition() => viewport.max - new Vector2(Margin * scale.x, Margin * scale.y);

    // Above the screen.
    Vector2 GetHiddenPosition() => new(GetShownPosition().x, Screen.height + (Height + Margin) * scale.y);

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
