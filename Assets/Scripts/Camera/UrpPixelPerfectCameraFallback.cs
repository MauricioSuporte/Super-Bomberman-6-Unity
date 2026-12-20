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
            RenderPipelineManager.endContextRendering += DrawMarkersAfterRendering;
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
        RenderPipelineManager.endContextRendering -= DrawMarkersAfterRendering;
        RenderPipelineManager.beginCameraRendering -= AlignViewToOutputPixels;
        RenderPipelineManager.endCameraRendering -= RestoreView;
        RestoreView(default, targetCamera);
        RenderPipelineManager.beginCameraRendering -= ClearBlackBars;
    }

    void LateUpdate()
    {
        // Any active OnGUI costs a full IMGUI repaint pass every frame, about 1.7 ms of main
        // thread on the RK3326 with four players in a scrolling stage. IMGUI only prepares
        // the marker atlas; once it exists the markers are drawn after rendering instead.
        if (markers != null)
        {
            bool wanted = targetCamera != null && targetCamera.enabled && MarkersWanted();
            if (markers.enabled != wanted)
                markers.enabled = wanted;
        }
        if (StageAssets.World3RoomProgressionController.HasActiveRooms && targetCamera != null && !targetCamera.enabled)
            return;
        ApplyViewport();
    }

    // True while IMGUI has something to prepare, or, without an atlas, while a player is
    // near or past the screen edge. The margin turns the overlay on before a marker is due.
    bool MarkersWanted()
    {
        if (warmMarkerFrames > 0) return true;
        if (NeedsMarkerPreparation(out _)) return true;
        if (markerAtlas != null && markerAtlasMaterial != null) return false;
        // A marker draws once a player's centre leaves the viewport. The margin only
        // covers the camera moving after this LateUpdate (a few pixels a frame); a wider
        // one kept IMGUI on whenever someone walked along a wall of the screen.
        const float Margin = 0.02f;
        foreach (var player in PlayerIdentity.ActivePlayers)
        {
            if (player == null) continue;
            Vector2 viewport = targetCamera.WorldToViewportPoint(player.transform.position);
            if (viewport.x < Margin || viewport.x > 1 - Margin || viewport.y < Margin || viewport.y > 1 - Margin)
                return true;
        }
        return false;
    }

    private readonly Rect[] markerRects = new Rect[6];
    private readonly Vector2[] markerDirections = new Vector2[6];
    private readonly int[] markerIds = new int[6];
    private static Texture2D markerArrow;
    private Texture2D markerAtlas;
    private Material markerAtlasMaterial;
    private int atlasCell;
    private static readonly Color MarkerBadge = new(0.04f, 0.03f, 0.12f, 0.94f);
    private static readonly Color MarkerArrowColor = new(1f, 215f / 255f, 64f / 255f, 1f);
    private GUIStyle markerLabel;
    private int preparedLabelSize;
    private int warmMarkerFrames;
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

    // The label size the current screen needs, and whether the atlas still lacks it. Prepared
    // during the stage intro: building it mid-game was a 200 ms stall on the RK3326 the
    // first time a player left the screen.
    bool NeedsMarkerPreparation(out float scale)
    {
        Rect screen = PixelPerfectViewport.ResolveFinalPixelRect(targetCamera);
        scale = Mathf.Max(1, Mathf.Floor(Mathf.Min(screen.width / 256f, screen.height / 224f)));
        return screen.width >= 1 && screen.height >= 1 && preparedLabelSize != Mathf.RoundToInt(8 * scale);
    }

    void DrawMarkersAfterRendering(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
    {
        if (markerAtlas == null || markerAtlasMaterial == null)
            return;
        // The back buffer is bound only on frames that draw a marker: switching the render
        // target every frame cost ~0.25 ms on RK3326 with no player near an edge.
        DrawMarkers(imgui: false);
    }

    internal void DrawMarkers()
    {
        if (Event.current.type == EventType.Repaint)
            DrawMarkers(imgui: true);
    }

    void DrawMarkers(bool imgui)
    {
        if (targetCamera == null || !targetCamera.isActiveAndEnabled ||
            targetCamera.targetTexture != null || !gameObject.scene.name.StartsWith("Stage_", System.StringComparison.Ordinal) ||
            GamePauseController.IsPaused) return;

        Rect screen = PixelPerfectViewport.ResolveFinalPixelRect(targetCamera);
        if (screen.width < 1 || screen.height < 1) return;
        float scale = Mathf.Max(1, Mathf.Floor(Mathf.Min(screen.width / 256f, screen.height / 224f)));
        // Prepare the exact IMGUI glyphs before a player first needs an edge indicator.
        if (imgui && preparedLabelSize != Mathf.RoundToInt(8 * scale))
        {
            PrepareMarkerStyle(scale);
            preparedLabelSize = markerLabel.fontSize;
            Font font = markerLabel.font ? markerLabel.font : GUI.skin.font;
            if (font && font.dynamic)
                font.RequestCharactersInTexture("P123456", preparedLabelSize, markerLabel.fontStyle);
            for (int id = 1; id < PlayerLabels.Length; id++)
                markerLabel.CalcSize(new GUIContent(PlayerLabels[id]));
            BuildMarkerAtlas(scale);
            warmMarkerFrames = 2;
        }
        if (StageIntroTransition.Instance is { IntroRunning: true } or { EndingRunning: true }) return;
        Rect area = new(screen.x + 12 * scale, Screen.height - screen.yMax + 24 * scale,
            screen.width - 24 * scale, screen.height - 36 * scale);
        if (area.width <= 0 || area.height <= 0) return;
        if (imgui && warmMarkerFrames > 0)
        {
            // GLES compiles the IMGUI texture, clip and text shaders on their first draw, a
            // 60-80 ms stall when the camera first scrolls a player off screen. Draw one
            // complete marker at 1/255 opacity while the room is still calm.
            warmMarkerFrames--;
            markerRects[0] = new Rect(area.center.x - 7 * scale, area.center.y - 5 * scale, 14 * scale, 10 * scale);
            markerDirections[0] = Vector2.right;
            markerIds[0] = 1;
            DrawPlayerMarkers(1, scale, 1f / 255f);
        }
#if SB6_PORTMASTER_FPS
        if (PortMasterSceneFps.HideEdgeMarkers) return;
#endif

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
            markerRects[count] = badge;
            markerDirections[count] = direction;
            markerIds[count++] = player.playerId;
            if (count == markerRects.Length) break;
        }
        if (count == 0) return;
        bool atlas = markerAtlas != null && markerAtlasMaterial != null;
        // With an atlas the markers are drawn after rendering; IMGUI is the fallback only.
        if (imgui && !atlas) DrawPlayerMarkers(count, scale, 1f);
        else if (!imgui && atlas)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = null;
            GL.Viewport(new Rect(0, 0, Screen.width, Screen.height));
            DrawAtlasMarkers(count, scale, 1f);
            RenderTexture.active = previous;
        }
    }

    void PrepareMarkerStyle(float scale)
    {
        markerLabel ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold,
            padding = new RectOffset(), normal = { textColor = Color.white } };
        markerLabel.fontSize = Mathf.RoundToInt(8 * scale);
    }

    // The arrow's four stepped columns (7, 5, 3 and 1 pixels tall) as one point-filtered texture.
    static Texture2D MarkerArrow()
    {
        if (markerArrow != null) return markerArrow;
        markerArrow = new Texture2D(4, 7, TextureFormat.RGBA32, false)
        {
            name = "StageEdgeMarkerArrow", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        var pixels = new Color32[4 * 7];
        for (int row = 0; row < 7; row++)
            for (int column = 0; column < 4; column++)
                pixels[row * 4 + column] = row >= column && row <= 6 - column
                    ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
        markerArrow.SetPixels32(pixels);
        markerArrow.Apply(false, true);
        return markerArrow;
    }

    // PortMaster: every IMGUI draw binds its own pass on the RK3326 GL driver, about six pass
    // changes per frame for the markers. Render each badge and its label once with IMGUI,
    // keep those pixels in one point-filtered atlas with the arrow, and draw every marker
    // in a single GL batch.
    void BuildMarkerAtlas(float scale)
    {
        if (markerAtlas != null) Destroy(markerAtlas);
        markerAtlas = null;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null || SystemInfo.graphicsUVStartsAtTop) return;
        int pixels = Mathf.RoundToInt(scale);
        int badgeWidth = 14 * pixels, badgeHeight = 10 * pixels;
        atlasCell = 16 * pixels;
        int stripWidth = atlasCell * (PlayerLabels.Length - 1);
        var target = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
        RenderTexture previousTarget = RenderTexture.active;
        Color previousColor = GUI.color;
        var strip = new Texture2D(stripWidth, badgeHeight, TextureFormat.RGBA32, false);
        try
        {
            RenderTexture.active = target;
            GL.Clear(true, true, Color.clear);
            for (int id = 1; id < PlayerLabels.Length; id++)
            {
                // An opaque badge lets the label's coverage be recovered from its color.
                Rect cell = new(atlasCell * (id - 1), 0, badgeWidth, badgeHeight);
                GUI.color = new Color(MarkerBadge.r, MarkerBadge.g, MarkerBadge.b, 1f);
                GUI.DrawTexture(cell, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(cell, PlayerLabels[id], markerLabel);
            }
            strip.ReadPixels(new Rect(0, target.height - badgeHeight, stripWidth, badgeHeight), 0, 0, false);
        }
        finally
        {
            GUI.color = previousColor;
            RenderTexture.active = previousTarget;
            RenderTexture.ReleaseTemporary(target);
        }

        Color[] rendered = strip.GetPixels();
        Destroy(strip);
        int width = stripWidth + 8, height = Mathf.Max(badgeHeight, 9);
        var atlas = new Color32[width * height];
        float badgeAlpha = MarkerBadge.a;
        for (int y = 0; y < badgeHeight; y++)
            for (int x = 0; x < stripWidth; x++)
            {
                if (x % atlasCell >= badgeWidth) continue;
                // IMGUI renders into a texture target upside down here: the first row read
                // holds the top of the label, which the atlas stores at the top.
                Color c = rendered[(badgeHeight - 1 - y) * stripWidth + x];
                if (c.a < 0.99f) return; // Not the expected badge: keep drawing with IMGUI.
                float coverage = Mathf.Clamp01(((c.r - MarkerBadge.r) / (1f - MarkerBadge.r) +
                    (c.g - MarkerBadge.g) / (1f - MarkerBadge.g) + (c.b - MarkerBadge.b) / (1f - MarkerBadge.b)) / 3f);
                // Same result as the badge at 94% followed by the white label on top of it.
                float alpha = 1f - (1f - badgeAlpha) * (1f - coverage);
                Color badge = MarkerBadge * (badgeAlpha * (1f - coverage));
                atlas[y * width + x] = new Color((badge.r + coverage) / alpha, (badge.g + coverage) / alpha,
                    (badge.b + coverage) / alpha, alpha);
            }
        for (int row = 0; row < 7; row++)
            for (int column = 0; column < 4; column++)
                if (row >= column && row <= 6 - column)
                    atlas[(row + 1) * width + stripWidth + 2 + column] = new Color32(255, 255, 255, 255);

        markerAtlas = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "StageEdgeMarkerAtlas", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        markerAtlas.SetPixels32(atlas);
        markerAtlas.Apply(false, true);
        if (markerAtlasMaterial == null)
            markerAtlasMaterial = new Material(shader) { name = "StageEdgeMarkerAtlas", hideFlags = HideFlags.HideAndDontSave };
        markerAtlasMaterial.mainTexture = markerAtlas;
    }

    void DrawAtlasMarkers(int count, float scale, float opacity)
    {
        float width = markerAtlas.width, height = markerAtlas.height, screenHeight = Screen.height;
        int pixels = Mathf.RoundToInt(scale);
        float badgeWidth = 14 * pixels, badgeHeight = 10 * pixels;
        float stripWidth = atlasCell * (PlayerLabels.Length - 1);
        markerAtlasMaterial.SetPass(0);
        GL.PushMatrix();
        GL.LoadPixelMatrix(0, Screen.width, 0, Screen.height);
        GL.Begin(GL.QUADS);
        GL.Color(new Color(1f, 1f, 1f, opacity));
        for (int i = 0; i < count; i++)
        {
            // Whole pixels keep the atlas texels one to one with the screen.
            float x = Mathf.Round(markerRects[i].x), top = screenHeight - Mathf.Round(markerRects[i].y);
            float u0 = atlasCell * (markerIds[i] - 1) / width, u1 = u0 + badgeWidth / width;
            float v1 = badgeHeight / height;
            // The atlas rows come from IMGUI's flipped render target; IMGUI's own GL state
            // flipped them back, drawing after rendering does not.
            GL.TexCoord2(u0, v1); GL.Vertex3(x, top - badgeHeight, 0);
            GL.TexCoord2(u0, 0); GL.Vertex3(x, top, 0);
            GL.TexCoord2(u1, 0); GL.Vertex3(x + badgeWidth, top, 0);
            GL.TexCoord2(u1, v1); GL.Vertex3(x + badgeWidth, top - badgeHeight, 0);
        }
        Color arrow = MarkerArrowColor;
        arrow.a = opacity;
        GL.Color(arrow);
        float a0 = (stripWidth + 2) / width, a1 = (stripWidth + 6) / width, b0 = 1 / height, b1 = 8 / height;
        for (int i = 0; i < count; i++)
        {
            // Same placement as GUIUtility.RotateAroundPivot in IMGUI's y-down space.
            Vector2 center = markerRects[i].center;
            float angle = Mathf.Atan2(markerDirections[i].y, markerDirections[i].x);
            float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
            float left = 8 * scale, right = 12 * scale, up = -3.5f * scale, down = 3.5f * scale;
            ArrowVertex(a0, b1, left, up);
            ArrowVertex(a0, b0, left, down);
            ArrowVertex(a1, b0, right, down);
            ArrowVertex(a1, b1, right, up);

            void ArrowVertex(float u, float v, float dx, float dy)
            {
                GL.TexCoord2(u, v);
                GL.Vertex3(center.x + dx * cos - dy * sin, screenHeight - (center.y + dx * sin + dy * cos), 0);
            }
        }
        GL.End();
        GL.PopMatrix();
    }

    // Textured quads first and labels last; badges never overlap one another and arrows sit
    // outside their badge.
    void DrawPlayerMarkers(int count, float scale, float opacity)
    {
        if (markerAtlas != null && markerAtlasMaterial != null)
        {
            DrawAtlasMarkers(count, scale, opacity);
            return;
        }
        PrepareMarkerStyle(scale);
        Color previous = GUI.color;
        Matrix4x4 matrix = GUI.matrix;
        GUI.color = new Color(0.04f, 0.03f, 0.12f, 0.94f * opacity);
        for (int i = 0; i < count; i++)
            GUI.DrawTexture(markerRects[i], Texture2D.whiteTexture);
        GUI.color = new Color(1f, 215f / 255f, 64f / 255f, opacity);
        Texture2D arrow = MarkerArrow();
        for (int i = 0; i < count; i++)
        {
            Rect badge = markerRects[i];
            Vector2 direction = markerDirections[i];
            GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, badge.center);
            GUI.DrawTexture(new Rect(badge.center.x + 8 * scale, badge.center.y - 3.5f * scale, 4 * scale, 7 * scale),
                arrow, ScaleMode.StretchToFill);
            GUI.matrix = matrix;
        }
        GUI.color = new Color(1f, 1f, 1f, opacity);
        for (int i = 0; i < count; i++)
            GUI.Label(markerRects[i], PlayerLabels[markerIds[i]], markerLabel);
        GUI.color = previous;
    }

    void OnDestroy()
    {
        if (markers != null) Destroy(markers);
        if (markerAtlas != null) Destroy(markerAtlas);
        if (markerAtlasMaterial != null) Destroy(markerAtlasMaterial);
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
