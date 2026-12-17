using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;

/// <summary>
/// Applies the legacy Pixel Perfect Camera viewport rules when the project is
/// rendered by URP. The installed PixelPerfectCamera package only implements
/// its render-texture path for the Built-in Render Pipeline, so under URP its
/// Canvas can be fitted while SpriteRenderer content still fills the display.
/// </summary>
[DefaultExecutionOrder(-1000)]
[RequireComponent(typeof(Camera))]
public sealed class UrpPixelPerfectCameraFallback : MonoBehaviour
{
    Camera targetCamera;
    PixelPerfectCamera legacyPixelPerfectCamera;
    CommandBuffer blackBars;
    bool alignedView;
    bool overrideAspect;
    bool aspectInitialized;
    StageEdgeMarkerOverlay markers;

    void Awake()
    {
        targetCamera = GetComponent<Camera>();
        legacyPixelPerfectCamera = GetComponent<PixelPerfectCamera>();

        // Its OnPreCull/OnPostRender implementation is intended for Built-in
        // rendering and fights the URP viewport applied below.
        if (legacyPixelPerfectCamera != null && legacyPixelPerfectCamera.enabled)
            legacyPixelPerfectCamera.enabled = false;

        if (GetComponent<VideoBackgroundPresenter>() == null)
            gameObject.AddComponent<VideoBackgroundPresenter>();
        if (GetComponent<VideoFilterPresenter>() == null)
            gameObject.AddComponent<VideoFilterPresenter>();
        ApplyViewport();
    }

    void OnEnable()
    {
        aspectInitialized = false;
        if (gameObject.scene.name.StartsWith("Stage_", System.StringComparison.Ordinal))
        {
            if (markers == null)
                markers = gameObject.AddComponent<StageEdgeMarkerOverlay>();
            markers.Owner = this;
            markers.enabled = true;
        }
        RenderPipelineManager.beginCameraRendering += AlignViewToOutputPixels;
        RenderPipelineManager.endCameraRendering += RestoreView;
        RenderPipelineManager.beginCameraRendering += ClearBlackBars;
        ApplyViewport();
    }

    void OnDisable()
    {
        if (markers != null)
            markers.enabled = false;
        RenderPipelineManager.beginCameraRendering -= AlignViewToOutputPixels;
        RenderPipelineManager.endCameraRendering -= RestoreView;
        RestoreView(default, targetCamera);
        RenderPipelineManager.beginCameraRendering -= ClearBlackBars;
    }

    void LateUpdate()
    {
        if (StageAssets.World3RoomProgressionController.HasActiveRooms && targetCamera != null)
        {
            if (markers != null && markers.enabled != targetCamera.enabled)
                markers.enabled = targetCamera.enabled;
            if (!targetCamera.enabled) return;
        }
        ApplyViewport();
    }

    private readonly Rect[] markerRects = new Rect[6];
    private GUIStyle markerLabel;
    private int preparedLabelSize;
    private static readonly string[] PlayerLabels = { "", "P1", "P2", "P3", "P4", "P5", "P6" };

    public static bool TryGetEdgeMarker(Vector2 viewport, Rect area, out Vector2 edge)
    {
        edge = default;
        if (viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1) return false;
        Vector2 delta = viewport - Vector2.one * 0.5f;
        delta.y = -delta.y;
        delta /= 2f * Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
        edge = area.center + Vector2.Scale(delta, area.size);
        return true;
    }

    internal void DrawMarkers()
    {
        if (Event.current.type != EventType.Repaint || targetCamera == null || !targetCamera.isActiveAndEnabled ||
            targetCamera.targetTexture != null || !gameObject.scene.name.StartsWith("Stage_", System.StringComparison.Ordinal) ||
            GamePauseController.IsPaused) return;

        Rect screen = PixelPerfectViewport.ResolveFinalPixelRect(targetCamera);
        if (screen.width < 1 || screen.height < 1) return;
        float scale = Mathf.Max(1, Mathf.Floor(Mathf.Min(screen.width / 256f, screen.height / 224f)));
        // Prepare the exact IMGUI glyphs before a scrolling room first needs an edge indicator.
        if (MobileControlsAutoBootstrap.IsPortMaster && StageAssets.World3RoomProgressionController.HasActiveRooms &&
            preparedLabelSize != Mathf.RoundToInt(8 * scale))
        {
            PrepareMarkerStyle(scale);
            preparedLabelSize = markerLabel.fontSize;
            Font font = markerLabel.font ? markerLabel.font : GUI.skin.font;
            if (font && font.dynamic)
                font.RequestCharactersInTexture("P123456", preparedLabelSize, markerLabel.fontStyle);
            for (int id = 1; id < PlayerLabels.Length; id++)
                markerLabel.CalcSize(new GUIContent(PlayerLabels[id]));
        }
        if (StageIntroTransition.Instance is { IntroRunning: true } or { EndingRunning: true }) return;
        Rect area = new(screen.x + 12 * scale, Screen.height - screen.yMax + 24 * scale,
            screen.width - 24 * scale, screen.height - 36 * scale);
        if (area.width <= 0 || area.height <= 0) return;

        int count = 0;
        foreach (var player in PlayerIdentity.ActivePlayers)
        {
            if (player == null || !player.CompareTag("Player") || player.playerId is < 1 or > 6 ||
                !CameraFollowClamp2D.IsCameraTarget(player.GetComponent<MovementController>())) continue;
            Vector2 viewport = targetCamera.WorldToViewportPoint(player.transform.position);
            if (!TryGetEdgeMarker(viewport, area, out Vector2 edge)) continue;
            Vector2 direction = (edge - area.center).normalized;
            bool horizontalEdge = Mathf.Abs(edge.y - area.yMin) < 0.1f || Mathf.Abs(edge.y - area.yMax) < 0.1f;
            Vector2 shift = horizontalEdge ? Vector2.right * (edge.x > area.center.x ? -19 : 19)
                : Vector2.up * (edge.y > area.center.y ? -14 : 14);
            Rect badge = new(edge.x - 7 * scale, edge.y - 5 * scale, 14 * scale, 10 * scale);
            for (int i = 0; i < count; i++)
                if (badge.Overlaps(markerRects[i])) { badge.position += shift * scale; i = -1; }
            markerRects[count++] = badge;
            DrawPlayerMarker(badge, direction, scale, player.playerId);
            if (count == markerRects.Length) break;
        }
    }

    void PrepareMarkerStyle(float scale)
    {
        markerLabel ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold,
            padding = new RectOffset(), normal = { textColor = Color.white } };
        markerLabel.fontSize = Mathf.RoundToInt(8 * scale);
    }

    void DrawPlayerMarker(Rect badge, Vector2 direction, float scale, int id)
    {
        PrepareMarkerStyle(scale);
        Color previous = GUI.color;
        Matrix4x4 matrix = GUI.matrix;
        GUI.color = new Color(0.04f, 0.03f, 0.12f, 0.94f);
        GUI.DrawTexture(badge, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(badge, PlayerLabels[id], markerLabel);
        GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, badge.center);
        GUI.color = new Color32(255, 215, 64, 255);
        for (int i = 0; i < 4; i++)
            GUI.DrawTexture(new Rect(badge.center.x + (8 + i) * scale, badge.center.y - (3.5f - i) * scale,
                scale, (7 - 2 * i) * scale), Texture2D.whiteTexture);
        GUI.matrix = matrix;
        GUI.color = previous;
    }

    void OnDestroy()
    {
        if (markers != null) Destroy(markers);
        blackBars?.Release();
        blackBars = null;
    }

    void ApplyViewport()
    {
        if (targetCamera == null)
            targetCamera = GetComponent<Camera>();

        if (targetCamera == null || legacyPixelPerfectCamera == null)
            return;

        Rect outputRect = PixelPerfectViewport.ResolveFinalPixelRect(targetCamera);
        float screenWidth = Mathf.Max(1f, Screen.width);
        float screenHeight = Mathf.Max(1f, Screen.height);

        if (targetCamera.forceIntoRenderTexture)
            targetCamera.forceIntoRenderTexture = false;
        Rect viewport = new Rect(
            outputRect.xMin / screenWidth,
            outputRect.yMin / screenHeight,
            outputRect.width / screenWidth,
            outputRect.height / screenHeight);
        if (!targetCamera.rect.Equals(viewport))
            targetCamera.rect = viewport;

        bool stretch = SaveSystem.GetVideoSettings().displayMode == 2;
        if (stretch)
        {
            float aspect = (float)Mathf.Max(1, legacyPixelPerfectCamera.refResolutionX) /
                Mathf.Max(1, legacyPixelPerfectCamera.refResolutionY);
            if (!overrideAspect || !Mathf.Approximately(targetCamera.aspect, aspect))
                targetCamera.aspect = aspect;
        }
        else if (!aspectInitialized || overrideAspect)
            targetCamera.ResetAspect();
        aspectInitialized = true;
        overrideAspect = stretch;
        float size = ResolveOrthographicSize(outputRect);
        if (!Mathf.Approximately(targetCamera.orthographicSize, size))
            targetCamera.orthographicSize = size;
    }

    float ResolveOrthographicSize(Rect outputRect)
    {
        float ppu = Mathf.Max(1, legacyPixelPerfectCamera.assetsPPU);
        float referenceWidth = Mathf.Max(1, legacyPixelPerfectCamera.refResolutionX);
        float referenceHeight = Mathf.Max(1, legacyPixelPerfectCamera.refResolutionY);

        if (SaveSystem.GetVideoSettings().displayMode != 0 || legacyPixelPerfectCamera.cropFrameY)
            return referenceHeight * 0.5f / ppu;

        if (legacyPixelPerfectCamera.cropFrameX)
        {
            float aspect = outputRect.width / Mathf.Max(1f, outputRect.height);
            return referenceWidth * 0.5f / Mathf.Max(0.0001f, aspect) / ppu;
        }

        int zoom = Mathf.Max(1, Mathf.Min(
            Screen.width / Mathf.RoundToInt(referenceWidth),
            Screen.height / Mathf.RoundToInt(referenceHeight)));
        return outputRect.height * 0.5f / (zoom * ppu);
    }

    void AlignViewToOutputPixels(ScriptableRenderContext context, Camera camera)
    {
        if (camera != targetCamera || !camera.orthographic || camera.targetTexture != null ||
            legacyPixelPerfectCamera == null || SaveSystem.GetVideoSettings().displayMode == 0) return;

        // Snap the projected world origin to a physical pixel edge independently on
        // both axes. A stretched viewport can have different horizontal and vertical pitch.
        Vector3 origin = camera.WorldToScreenPoint(Vector3.zero);
        float height = 2f * camera.orthographicSize;
        Vector3 correction = new(
            (Mathf.Round(origin.x) - origin.x) * height * camera.aspect / Mathf.Max(1, camera.pixelWidth),
            (Mathf.Round(origin.y) - origin.y) * height / Mathf.Max(1, camera.pixelHeight), 0f);
        camera.worldToCameraMatrix = Matrix4x4.Translate(correction) * camera.worldToCameraMatrix;
        alignedView = true;
    }

    void RestoreView(ScriptableRenderContext context, Camera camera)
    {
        if (!alignedView || camera != targetCamera) return;
        camera.ResetWorldToCameraMatrix();
        alignedView = false;
    }

    // A second camera only to clear the bars costs a complete URP pass (culling, render
    // graph and submit) on the main thread. The same clear is a single command.
    void ClearBlackBars(ScriptableRenderContext context, Camera renderingCamera)
    {
        if (renderingCamera != targetCamera || targetCamera.targetTexture != null ||
            (targetCamera.pixelWidth >= Screen.width && targetCamera.pixelHeight >= Screen.height))
            return;

        if (blackBars == null)
        {
            blackBars = new CommandBuffer { name = "Pixel Perfect Black Bars" };
            blackBars.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            blackBars.ClearRenderTarget(true, true, Color.black);
        }

        context.ExecuteCommandBuffer(blackBars);
    }
}

/// <summary>Creates the URP-compatible adapter for every scene camera that uses PixelPerfectCamera.</summary>
public static class UrpPixelPerfectCameraFallbackBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize()
    {
        SceneManager.sceneLoaded += (_, _) => InstallForLoadedCameras();
        InstallForLoadedCameras();
    }

    static void InstallForLoadedCameras()
    {
        PixelPerfectCamera[] cameras = Object.FindObjectsByType<PixelPerfectCamera>();
        for (int i = 0; i < cameras.Length; i++)
        {
            PixelPerfectCamera pixelPerfectCamera = cameras[i];
            if (pixelPerfectCamera != null && pixelPerfectCamera.GetComponent<UrpPixelPerfectCameraFallback>() == null)
                pixelPerfectCamera.gameObject.AddComponent<UrpPixelPerfectCameraFallback>();
        }
    }
}

// Menus and battle arenas never draw campaign markers. Keep IMGUI out of those scenes.
internal sealed class StageEdgeMarkerOverlay : MonoBehaviour
{
    internal UrpPixelPerfectCameraFallback Owner { get; set; }

    void Awake() => useGUILayout = false;

    void OnGUI()
    {
        if (Owner != null)
            Owner.DrawMarkers();
    }
}
