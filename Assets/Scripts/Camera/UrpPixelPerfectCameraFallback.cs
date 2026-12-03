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
        RenderPipelineManager.beginCameraRendering += AlignViewToOutputPixels;
        RenderPipelineManager.endCameraRendering += RestoreView;
        RenderPipelineManager.beginCameraRendering += ClearBlackBars;
        ApplyViewport();
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= AlignViewToOutputPixels;
        RenderPipelineManager.endCameraRendering -= RestoreView;
        RestoreView(default, targetCamera);
        RenderPipelineManager.beginCameraRendering -= ClearBlackBars;
    }

    void LateUpdate()
    {
        ApplyViewport();
    }

    void OnDestroy()
    {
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

        targetCamera.forceIntoRenderTexture = false;
        targetCamera.rect = new Rect(
            outputRect.xMin / screenWidth,
            outputRect.yMin / screenHeight,
            outputRect.width / screenWidth,
            outputRect.height / screenHeight);
        targetCamera.ResetAspect();
        if (SaveSystem.GetVideoSettings().displayMode == 2)
            targetCamera.aspect = (float)Mathf.Max(1, legacyPixelPerfectCamera.refResolutionX) /
                Mathf.Max(1, legacyPixelPerfectCamera.refResolutionY);
        targetCamera.orthographicSize = ResolveOrthographicSize(outputRect);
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
