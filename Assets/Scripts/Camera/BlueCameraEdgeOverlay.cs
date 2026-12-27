using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Puts the stage under water: the light of the surface moves over everything and the picture grows
/// darker and teal toward the top and bottom. It multiplies the picture instead of covering it, so
/// outlines stay dark and the middle stays clear. One tiled picture, one draw, and the stage itself
/// never moves, so no art is cut at the borders and weak devices keep their frame rate.
/// The overlay is fitted to the same final pixel-perfect viewport as the
/// gameplay camera, leaving letterbox bars and HUD elements untouched.
/// </summary>
public sealed class BlueCameraEdgeOverlay : MonoBehaviour
{
    const string OverlayName = "BlueCameraEdgeOverlay";
    const string UnderwaterStageSceneName = "Stage_3-3";
    const string UnderwaterArenaSceneName = "BattleMode_20";
    const float PulseWeakest = 0.8f;
    const float PulseHalfCycleSeconds = 3f;
    const float ReferenceScreenHeight = 224f;
    const float NormalGameHudHeight = 23f;
    const float BattleModeHudHeight = 27f;
    const float PixelsPerUnit = 16f;
    const float LightFramesPerSecond = 6f;
    const string LightResources = "StageAssets/Underwater";
    const string TintShader = "StageAssets/UnderwaterTint";
    static readonly Color EdgeTint = new Color(0.52f, 0.71f, 0.77f, 1f);

    static BlueCameraEdgeOverlay instance;

    Canvas canvas;
    Material tint;
    CanvasGroup canvasGroup;
    RectTransform safeFrame;
    RectTransform topGradient;
    RawImage light;
    Texture2D[] lightFrames;
    int lightFrame = -1;
    float hudHeight;
    Camera view;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null)
            return;

        GameObject overlay = new GameObject(OverlayName, typeof(RectTransform), typeof(BlueCameraEdgeOverlay));
        instance = overlay.GetComponent<BlueCameraEdgeOverlay>();
        DontDestroyOnLoad(overlay);
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        CreateOverlay();
        RefreshVisibility(SceneManager.GetActiveScene());
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (tint != null) Destroy(tint);
        if (instance == this)
            instance = null;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode _)
    {
        RefreshVisibility(scene);
    }

    void CreateOverlay()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = -1000;
        Shader shader = Resources.Load<Shader>(TintShader);
        if (shader != null) tint = new Material(shader) { name = "UnderwaterTint" };
        GameObject frame = new GameObject("PixelPerfectViewport", typeof(RectTransform), typeof(UICameraViewportFitter));
        safeFrame = frame.GetComponent<RectTransform>();
        safeFrame.SetParent(transform, false);

        light = new GameObject("Light", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
        light.rectTransform.SetParent(safeFrame, false);
        light.raycastTarget = false;
        light.material = tint;
        light.enabled = false;

        // Only the fades pulse.
        RectTransform fades = new GameObject("Fades", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
        fades.SetParent(safeFrame, false);
        fades.anchorMin = Vector2.zero;
        fades.anchorMax = Vector2.one;
        fades.offsetMin = fades.offsetMax = Vector2.zero;
        canvasGroup = fades.GetComponent<CanvasGroup>();
        topGradient = CreateGradient("Top", true, fades);
        CreateGradient("Bottom", false, fades);
    }

    void Update()
    {
        if (canvasGroup == null || canvas == null || !canvas.enabled)
            return;

        // Begin at full strength, then breathe a little weaker and back over six seconds.
        float pulse = Mathf.PingPong(Time.unscaledTime / PulseHalfCycleSeconds + 1f, 1f);
        canvasGroup.alpha = Mathf.SmoothStep(PulseWeakest, 1f, pulse);
    }

    // After the camera moved.
    void LateUpdate()
    {
        if (!light.enabled || !canvas.enabled) return;
        int frame = (int)(Time.unscaledTime * LightFramesPerSecond) % lightFrames.Length;
        if (frame != lightFrame) light.texture = lightFrames[lightFrame = frame];
        if (!view) view = Camera.main;
        if (!view) return;
        Rect area = LightArea(view.transform.position, view.orthographicSize, view.aspect, hudHeight, lightFrames[0].width);
        if (light.uvRect != area) light.uvRect = area;
    }

    // The light lies on the stage, not on the screen, in whole pixels of the original resolution.
    public static Rect LightArea(Vector2 camera, float halfHeight, float aspect, float hud, int size)
    {
        float height = Mathf.Round(halfHeight * 2f * PixelsPerUnit), width = Mathf.Round(height * aspect);
        float x = Mathf.Floor(camera.x * PixelsPerUnit - width * 0.5f + 0.01f), y = Mathf.Floor(camera.y * PixelsPerUnit - height * 0.5f + 0.01f);
        return new Rect(Mathf.Repeat(x, size) / size, Mathf.Repeat(y, size) / size, width / size, height * (1f - hud / ReferenceScreenHeight) / size);
    }

    void ShowLight(bool on)
    {
        on &= !Application.isBatchMode;
        if (on && lightFrames == null)
        {
            lightFrames = Resources.LoadAll<Texture2D>(LightResources);
            foreach (Texture2D picture in lightFrames) picture.wrapMode = TextureWrapMode.Repeat;
            System.Array.Sort(lightFrames, (a, b) => string.CompareOrdinal(a.name, b.name));
        }
        else if (!on)
        {
            light.texture = null;
            lightFrames = null; // The scene change that follows gives the memory back.
        }
        lightFrame = -1;
        view = null;
        light.enabled = on && tint != null && lightFrames.Length > 0;
        light.rectTransform.anchorMin = Vector2.zero;
        light.rectTransform.anchorMax = new Vector2(1f, 1f - hudHeight / ReferenceScreenHeight);
        light.rectTransform.offsetMin = light.rectTransform.offsetMax = Vector2.zero;
    }

    RectTransform CreateGradient(string name, bool top, Transform parent)
    {
        GameObject gradientObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(BlueEdgeGradientGraphic));
        RectTransform rectTransform = gradientObject.GetComponent<RectTransform>();
        rectTransform.SetParent(parent, false);
        rectTransform.anchorMin = new Vector2(0f, top ? 0.5f : 0f);
        rectTransform.anchorMax = new Vector2(1f, top ? 1f : 0.5f);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;

        BlueEdgeGradientGraphic graphic = gradientObject.GetComponent<BlueEdgeGradientGraphic>();
        graphic.Configure(top, EdgeTint);
        graphic.raycastTarget = false;
        graphic.material = tint;
        return rectTransform;
    }

    void RefreshVisibility(Scene scene)
    {
        bool arena = string.Equals(scene.name, UnderwaterArenaSceneName, System.StringComparison.OrdinalIgnoreCase) ||
            CustomArena.Shows(scene.name, CustomStage.Effect.Underwater);
        if (canvas != null)
            canvas.enabled = tint != null && (arena || string.Equals(
                scene.name,
                UnderwaterStageSceneName,
                System.StringComparison.OrdinalIgnoreCase));

        ApplyTopGradientLayout(arena);
        ShowLight(canvas != null && canvas.enabled);
    }

    void ApplyTopGradientLayout(bool isBattleModeScene)
    {
        if (topGradient == null)
            return;

        hudHeight = isBattleModeScene ? BattleModeHudHeight : NormalGameHudHeight;
        topGradient.anchorMin = new Vector2(0f, 0.5f);
        topGradient.anchorMax = new Vector2(1f, 1f - hudHeight / ReferenceScreenHeight);
        topGradient.offsetMin = Vector2.zero;
        topGradient.offsetMax = Vector2.zero;
    }
}

/// <summary>UI mesh with opacity at one edge and transparency toward the screen centre.</summary>
public sealed class BlueEdgeGradientGraphic : Graphic
{
    bool fadeFromTop;
    Color edgeColor = Color.blue;

    public void Configure(bool top, Color color)
    {
        fadeFromTop = top;
        edgeColor = color;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();

        Rect rect = GetPixelAdjustedRect();
        Color transparent = edgeColor;
        transparent.a = 0f;

        Color lowerColor = fadeFromTop ? transparent : edgeColor;
        Color upperColor = fadeFromTop ? edgeColor : transparent;

        UIVertex lowerLeft = UIVertex.simpleVert;
        lowerLeft.position = new Vector3(rect.xMin, rect.yMin);
        lowerLeft.color = lowerColor;

        UIVertex upperLeft = UIVertex.simpleVert;
        upperLeft.position = new Vector3(rect.xMin, rect.yMax);
        upperLeft.color = upperColor;

        UIVertex upperRight = UIVertex.simpleVert;
        upperRight.position = new Vector3(rect.xMax, rect.yMax);
        upperRight.color = upperColor;

        UIVertex lowerRight = UIVertex.simpleVert;
        lowerRight.position = new Vector3(rect.xMax, rect.yMin);
        lowerRight.color = lowerColor;

        vertexHelper.AddUIVertexQuad(new[] { lowerLeft, upperLeft, upperRight, lowerRight });
    }
}
