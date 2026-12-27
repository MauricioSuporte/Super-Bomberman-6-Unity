using UnityEngine;

public class MobileControlsRoot : MonoBehaviour
{
    public static MobileControlsRoot Instance { get; private set; }

    [SerializeField] private bool showOnlyOnMobile = true;

    private MobileButton actionAButton;
    private MobileButton actionBButton;
    private MobileButton actionCButton;
    private MobileButton selectButton;
    private MobileButton actionRButton;
    private Sprite placeBombSprite;
    private Sprite powerGloveSprite;
    private Sprite lineBombSprite;
    private Sprite punchBombSprite;
    private Sprite louieAbilitySprite;
    private Sprite detonateControlBombSprite;
    private Sprite dismountSprite;

    public static bool Editing { get; private set; }
    public int SelectedControl { get; set; }
    private CanvasGroup visibility;
    private Canvas touchCanvas;
    private UnityEngine.UI.GraphicRaycaster touchRaycaster;
    private RectTransform chatButton;
    private TMPro.TextMeshProUGUI chatLabel;
    private MobileDynamicJoystick joystick;
    private readonly RectTransform[] targets = new RectTransform[8];
    private readonly Vector3[] chatCorners = new Vector3[4];
    private readonly Rect[] chatObstacles = new Rect[8];
    private readonly Vector2[] originalSizes = new Vector2[8];
    private readonly Vector2[] originalAnchors = new Vector2[8];
    private readonly Vector2[] originalPositions = new Vector2[8];
    private int screenWidth;
    private int screenHeight;
    private float lastTouch;
    private bool settingsOpen;
    public bool Portrait => Screen.height > Screen.width;

    public void NotifyTouch() => lastTouch = Time.unscaledTime;

    public void SetSettingsOpen(bool value)
    {
        settingsOpen = value;
        if (!value) SetEditing(false);
        ApplyPlatformVisibility();
    }

    public void SetEditing(bool value)
    {
        Editing = value;
        joystick?.Release();
        foreach (var b in GetComponentsInChildren<MobileButton>(true)) b.Release();
        ApplyPlatformVisibility();
        ApplyLayout();
    }

    void Start()
    {
        joystick = GetComponentInChildren<MobileDynamicJoystick>(true);
        targets[0] = joystick.Visual;
        foreach (var b in GetComponentsInChildren<MobileButton>(true))
        {
            int index = b.Action switch
            {
                PlayerAction.ActionA => 1, PlayerAction.ActionB => 2, PlayerAction.ActionC => 3,
                PlayerAction.Start => 4, PlayerAction.Select => 5, PlayerAction.ActionL => 6,
                PlayerAction.ActionR => 7, _ => -1
            };
            if (index >= 0) targets[index] = (RectTransform)b.transform;
        }
        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i] == null) continue;
            originalSizes[i] = targets[i].sizeDelta;
            originalAnchors[i] = targets[i].anchorMin;
            originalPositions[i] = targets[i].anchoredPosition;
            var handle = targets[i].gameObject.AddComponent<MobileControlLayoutHandle>();
            handle.Index = i;
            handle.Target = targets[i];
        }
        // The directional hit area follows the visual; dynamic mode expands it below.
        ApplyLayout();
        CreateChatButton();
    }

    public void StorePosition(int index)
    {
        var target = targets[index];
        var parent = (RectTransform)target.parent;
        Vector2 point = parent.InverseTransformPoint(target.position);
        var entry = SaveSystem.GetTouchControls().Layout(Portrait)[index];
        entry.positioned = true;
        entry.x = Mathf.InverseLerp(parent.rect.xMin, parent.rect.xMax, point.x);
        entry.y = Mathf.InverseLerp(parent.rect.yMin, parent.rect.yMax, point.y);
        ApplyLayout();
    }

    public void ApplyLayout()
    {
        if (joystick == null) return;
        joystick.Release();
        var area = (RectTransform)joystick.transform;
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = area.offsetMax = Vector2.zero;
        var settings = SaveSystem.GetTouchControls();
        settings.Normalize();
        var layout = settings.Layout(Portrait);
        for (int i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            if (target == null) continue;
            var parent = (RectTransform)target.parent;
            target.anchorMin = target.anchorMax = originalAnchors[i];
            target.sizeDelta = originalSizes[i] * layout[i].scale;
            target.anchoredPosition = originalPositions[i];
            if (layout[i].positioned)
                target.position = parent.TransformPoint(new Vector2(
                    Mathf.Lerp(parent.rect.xMin, parent.rect.xMax, layout[i].x),
                    Mathf.Lerp(parent.rect.yMin, parent.rect.yMax, layout[i].y)));
            if (InStageEditor && Roomy && !Portrait) MoveOffPicture(target);
            ClampToSafeArea(target);
        }
        joystick.RefreshVisual();
        // A full-screen transparent hit area supports the dynamic stick. It is first
        // in sibling order so all action buttons retain priority.
        var image = area.GetComponent<UnityEngine.UI.Image>();
        // The stage creator needs the rest of the glass for drawing.
        image.raycastTarget = !Editing && !InStageEditor && settings.analog && settings.dynamicAnalog;
        joystick.Visual.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
    }

    // In the stage creator every part of the picture can be touched.
    static void MoveOffPicture(RectTransform target)
    {
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        float middle = Screen.width * 0.5f, half = Screen.height * 256f / 224f * 0.5f;
        float dx = target.position.x < middle ? Mathf.Min(0f, middle - half - corners[2].x) : Mathf.Max(0f, middle + half - corners[0].x);
        target.position += new Vector3(dx, 0f, 0f);
    }

    static void ClampToSafeArea(RectTransform target)
    {
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        Rect safe = Screen.safeArea;
        float dx = Mathf.Max(0, safe.xMin - corners[0].x) - Mathf.Max(0, corners[2].x - safe.xMax);
        float dy = Mathf.Max(0, safe.yMin - corners[0].y) - Mathf.Max(0, corners[2].y - safe.yMax);
        target.position += new Vector3(dx, dy, 0);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
        DontDestroyOnLoad(gameObject);

        touchCanvas = GetComponentInChildren<Canvas>(true);
        touchRaycaster = touchCanvas.GetComponent<UnityEngine.UI.GraphicRaycaster>();
        visibility = touchCanvas.gameObject.AddComponent<CanvasGroup>();
        NotifyTouch();
        CacheContextButtonsAndSprites();
        ApplyPlatformVisibility();
    }

    public void RefreshVisibilityFromSavedPreference()
    {
        ApplyPlatformVisibility();
        ApplyLayout();
    }

    public void SetTouchButtonsVisible(bool visible)
    {
        SaveSystem.SetMobileTouchButtonsVisible(visible);
        ApplyPlatformVisibility();
    }

    // The touch buttons hear the fingers through an event system. A scene without its own calls this,
    // or its menus do not answer to the buttons on a phone.
    public static void EnsureEvents()
    {
        if (Instance && !UnityEngine.EventSystems.EventSystem.current && !FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>())
            new GameObject("Touch events", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
    }

    static bool InStageEditor => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == StageTestPlay.EditorScene;

    // Below this shape (tablets) the buttons lie on top of the picture.
    static bool Roomy => Mathf.Max(Screen.width, Screen.height) >= Mathf.Min(Screen.width, Screen.height) * 1.7f;
    public static bool ShownInStageEditor => SaveSystem.StageEditorTouchButtons switch { 1 => true, 2 => false, _ => Roomy };

    // Buttons this device can show at all, before the choice made inside the stage creator.
    public bool Available => (!showOnlyOnMobile || Application.isMobilePlatform) && SaveSystem.GetMobileTouchButtonsVisible();

    // The stage creator reads the glass by itself and leaves these fingers to the buttons.
    public bool Covers(Vector2 point)
    {
        if (visibility == null || !visibility.blocksRaycasts) return false;
        foreach (var target in targets)
            if (target != null && target.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(target, point, null)) return true;
        return false;
    }

    void ApplyPlatformVisibility()
    {
        if (visibility == null) return;
        bool show = Editing || (Available && !settingsOpen &&
            (!InStageEditor || ShownInStageEditor));
        // Auto-hide still needs hit testing so the first touch can wake the controls.
        if (touchCanvas.enabled != show) touchCanvas.enabled = show;
        if (touchRaycaster != null && touchRaycaster.enabled != show) touchRaycaster.enabled = show;
        if (visibility.blocksRaycasts != show)
        {
            visibility.blocksRaycasts = show;
            if (!show)
            {
                joystick?.Release();
                if (joystick != null)
                    foreach (var button in GetComponentsInChildren<MobileButton>(true)) button.Release();
                MobileInputBridge.Instance?.ClearAll();
            }
        }
        if (!show) return;
        var settings = SaveSystem.GetTouchControls();
        bool idle = settings.autoHide && Time.unscaledTime - lastTouch > settings.hideDelay;
        float alpha = idle && !Editing ? 0f : settings.opacity;
        if (visibility.alpha != alpha) visibility.alpha = alpha;
    }

    void OnSceneChanged(UnityEngine.SceneManagement.Scene oldScene, UnityEngine.SceneManagement.Scene newScene)
    {
        joystick?.Release();
        foreach (var button in GetComponentsInChildren<MobileButton>(true)) button.Release();
        MobileInputBridge.Instance?.ClearAll();
        NotifyTouch();
        ApplyLayout();
    }

    void OnDestroy()
    {
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;
        if (Instance == this)
            Instance = null;
    }

    void Update()
    {
        if (screenWidth != Screen.width || screenHeight != Screen.height)
        {
            screenWidth = Screen.width;
            screenHeight = Screen.height;
            ApplyLayout();
        }
        var touch = UnityEngine.InputSystem.Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.isPressed) NotifyTouch();
        ApplyPlatformVisibility();
        if (!visibility.blocksRaycasts) return;
        RefreshContextIcons();
        RefreshChatButton();
    }

    void CreateChatButton()
    {
        var go = new GameObject("OnlineChat", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        go.transform.SetParent(visibility.transform, false);
        chatButton = go.GetComponent<RectTransform>();
        go.GetComponent<UnityEngine.UI.Image>().color = new Color32(98, 55, 150, 230);
        go.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(Assets.Scripts.Netcode.OnlineChatOverlay.OpenTouchChat);
        var label = new GameObject("Label", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
        label.transform.SetParent(go.transform, false);
        var rect = label.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var text = label.GetComponent<TMPro.TextMeshProUGUI>();
        text.font = Resources.Load<TMPro.TMP_FontAsset>("Fonts/PressStart2P-Regular SDF");
        chatLabel = text;
        text.text = GameTextDatabase.Online.ChatButton; text.fontSize = 26; text.alignment = TMPro.TextAlignmentOptions.Center;
        text.enableAutoSizing = true; text.fontSizeMin = 16; text.fontSizeMax = 26;
        text.color = new Color32(255, 216, 106, 255); text.raycastTarget = false;
        RefreshChatButton();
    }

    void RefreshChatButton()
    {
        if (chatButton == null) return;
        if (Editing || !Assets.Scripts.Netcode.OnlineChatOverlay.CanOpenTouch)
        {
            chatButton.gameObject.SetActive(false);
            return;
        }

        chatButton.sizeDelta = new Vector2(196, 80);
        var size = ReadScreenRect(chatButton).size;
        float gap = Mathf.Max(2, size.y / 10f);
        Rect viewport = PixelPerfectViewport.ResolveFinalPixelRect(Camera.main);
        Rect safe = Screen.safeArea;
        bool portrait = Portrait;
        float gutter = portrait ? viewport.yMin - safe.yMin : safe.xMax - viewport.xMax;
        float scale = (gutter - 2 * gap) / (portrait ? size.y : size.x);
        if (scale >= .65f && scale < 1f)
        {
            chatButton.sizeDelta *= scale;
            size *= scale;
        }
        for (int i = 0; i < targets.Length; i++)
            chatObstacles[i] = targets[i] == null ? Rect.zero : ReadScreenRect(targets[i]);

        bool fits = TryPlaceChatButton(safe, viewport, portrait, size, gap, chatObstacles, out var center);
        chatButton.gameObject.SetActive(fits);
        if (!fits) return;
        chatButton.position = center;
        chatLabel.text = GameTextDatabase.Online.ChatButton;
        LocalizedTmpFontFallback.Apply(chatLabel);
    }

    Rect ReadScreenRect(RectTransform target)
    {
        target.GetWorldCorners(chatCorners);
        return Rect.MinMaxRect(chatCorners[0].x, chatCorners[0].y, chatCorners[2].x, chatCorners[2].y);
    }

    public static bool TryPlaceChatButton(Rect safe, Rect viewport, bool portrait, Vector2 size, float gap,
        Rect[] controls, out Vector2 center)
    {
        center = default;
        if (size.x + 2 * gap > safe.width || size.y + 2 * gap > safe.height)
            return false;

        Vector2 preferred = portrait
            ? new Vector2(safe.center.x, safe.yMin + gap + size.y * .5f)
            : new Vector2(safe.xMax - gap - size.x * .5f, safe.center.y);
        float halfLength = (portrait ? size.x : size.y) * .5f;
        float minimum = (portrait ? safe.xMin : safe.yMin) + gap + halfLength;
        float maximum = (portrait ? safe.xMax : safe.yMax) - gap - halfLength;
        float middle = portrait ? preferred.x : preferred.y;
        float closest = float.PositiveInfinity;
        bool hasGutter = portrait
            ? preferred.y + size.y * .5f + gap <= viewport.yMin
            : preferred.x - size.x * .5f - gap >= viewport.xMax;

        // The outer edge is also the fallback for display modes that fill the screen.
        // Only the axis parallel to that edge moves to avoid the touch controls.
        for (int i = -1; i < controls.Length; i++)
        {
            Rect obstacle = i < 0 ? Rect.zero : controls[i];
            for (int side = 0; side < (i < 0 ? 1 : 2); side++)
            {
                float edge = side == 0
                    ? (portrait ? obstacle.xMin : obstacle.yMin) - gap - halfLength
                    : (portrait ? obstacle.xMax : obstacle.yMax) + gap + halfLength;
                float coordinate = Mathf.Clamp(i < 0 ? middle : edge, minimum, maximum);
                float distance = Mathf.Abs(coordinate - middle);
                if (distance >= closest) continue;

                Vector2 candidate = portrait ? new Vector2(coordinate, preferred.y) : new Vector2(preferred.x, coordinate);
                Rect bounds = new Rect(candidate - size * .5f, size);
                if (hasGutter && bounds.Overlaps(viewport)) continue;
                bool blocked = false;
                foreach (Rect control in controls)
                {
                    if (control.width <= 0 || control.height <= 0) continue;
                    var padded = Rect.MinMaxRect(control.xMin - gap, control.yMin - gap,
                        control.xMax + gap, control.yMax + gap);
                    if (!bounds.Overlaps(padded)) continue;
                    blocked = true;
                    break;
                }

                if (blocked) continue;
                closest = distance;
                center = candidate;
            }
        }
        return !float.IsPositiveInfinity(closest);
    }

    void CacheContextButtonsAndSprites()
    {
        foreach (var button in GetComponentsInChildren<MobileButton>(true))
        {
            switch (button.Action)
            {
                case PlayerAction.ActionA: actionAButton = button; break;
                case PlayerAction.ActionB: actionBButton = button; break;
                case PlayerAction.ActionC: actionCButton = button; break;
                case PlayerAction.Select: selectButton = button; break;
                case PlayerAction.ActionR: actionRButton = button; break;
            }
        }

        placeBombSprite = Resources.Load<Sprite>("UI/Place_Bomb");
        powerGloveSprite = Resources.Load<Sprite>("UI/Use_Power_Glove");
        lineBombSprite = Resources.Load<Sprite>("UI/LineBomb");
        punchBombSprite = Resources.Load<Sprite>("UI/Use_Box_Glove");
        louieAbilitySprite = Resources.Load<Sprite>("UI/Louie_hability");
        detonateControlBombSprite = Resources.Load<Sprite>("UI/Acionate_Bomb");
        dismountSprite = Resources.Load<Sprite>("UI/Dismount");
    }

    void RefreshContextIcons()
    {
        if (Editing || !IsGameplayStage() || GamePauseController.IsPaused || Time.timeScale == 0f)
        {
            actionRButton?.gameObject.SetActive(true);
            SetContextIcons(null, null, null);
            selectButton?.gameObject.SetActive(true);
            selectButton?.SetContextVisual(null);
            return;
        }

        GameObject player = FindPlayerOne();
        if (player == null)
        {
            actionRButton?.gameObject.SetActive(true);
            SetContextIcons(null, null, null);
            selectButton?.gameObject.SetActive(true);
            selectButton?.SetContextVisual(null);
            return;
        }

        var movement = player.GetComponent<MovementController>();
        var abilities = player.GetComponent<AbilitySystem>();
        var bombs = player.GetComponent<BombController>();
        var powerGlove = player.GetComponent<PowerGloveAbility>();
        var lineBomb = player.GetComponent<LineBombAbility>();
        var companion = player.GetComponent<PlayerMountCompanion>();

        bool canStopKick = abilities != null && (abilities.IsEnabled(BombKickAbility.AbilityId) ||
            abilities.IsEnabled(YellowLouieKickAbility.AbilityId));
        actionRButton?.gameObject.SetActive(!SaveSystem.GetTouchControls().hideUnused || canStopKick);
        bool canUsePowerGlove = powerGlove != null && powerGlove.CanPickupBombAtCurrentPosition();
        bool canUseLineBomb = lineBomb != null && lineBomb.CanUseOnExistingBomb();
        bool canUsePunch = abilities != null && abilities.IsEnabled(BombPunchAbility.AbilityId);
        bool canDetonateControlBomb = abilities != null &&
                                      abilities.IsEnabled(ControlBombAbility.AbilityId) &&
                                      bombs != null &&
                                      bombs.PeekOldestControlledBomb() != null;
        bool isMounted = movement != null && movement.IsMounted;
        bool canDismount = isMounted && companion != null && companion.HasMountedLouie();

        SetContextIcons(
            canUsePowerGlove ? powerGloveSprite : canUseLineBomb ? lineBombSprite : placeBombSprite,
            canDetonateControlBomb ? detonateControlBombSprite : null,
            isMounted ? louieAbilitySprite : canUsePunch ? punchBombSprite : null);
        selectButton?.gameObject.SetActive(!SaveSystem.GetTouchControls().hideUnused || canDismount);
        selectButton?.SetContextVisual(SaveSystem.GetTouchControls().actionIcons && canDismount ? dismountSprite : null);
    }

    void SetContextIcons(Sprite actionA, Sprite actionB, Sprite actionC)
    {
        var settings = SaveSystem.GetTouchControls();
        bool hide = settings.hideUnused && IsGameplayStage() && !Editing && Time.timeScale > 0f;
        actionAButton?.gameObject.SetActive(!hide || actionA != null);
        actionBButton?.gameObject.SetActive(!hide || actionB != null);
        actionCButton?.gameObject.SetActive(!hide || actionC != null);
        actionAButton?.SetContextIcon(settings.actionIcons ? actionA : null);
        actionBButton?.SetContextIcon(settings.actionIcons ? actionB : null);
        actionCButton?.SetContextIcon(settings.actionIcons ? actionC : null);
    }

    static bool IsGameplayStage()
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        return sceneName.StartsWith("Stage_", System.StringComparison.OrdinalIgnoreCase) ||
               sceneName.StartsWith("BattleMode_", System.StringComparison.OrdinalIgnoreCase);
    }

    static GameObject FindPlayerOne()
    {
        foreach (var identity in PlayerIdentity.ActivePlayers)
        {
            if (identity != null && identity.playerId == GameSession.MinPlayerId)
                return identity.gameObject;
        }

        return null;
    }
}
