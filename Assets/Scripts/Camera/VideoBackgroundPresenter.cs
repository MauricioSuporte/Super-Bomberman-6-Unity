using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Paints only the unused output area; the game and its safe-frame UI stay untouched.</summary>
[RequireComponent(typeof(Camera))]
public sealed class VideoBackgroundPresenter : MonoBehaviour
{
    const int BackgroundSortingOrder = -1100;

    Camera targetCamera;
    Canvas backgroundCanvas;
    readonly RawImage[] baseBars = new RawImage[4];
    readonly RawImage[] foregroundBars = new RawImage[4];
    Texture2D image;
    Texture2D patternBase;
    int loadedBackground = -1;
    RenderTexture capture;
    RenderTexture cropped;
    RenderTexture blurred;
    Material blurMaterial;
    Coroutine captureRoutine;
    readonly WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();

    void Awake()
    {
        targetCamera = GetComponent<Camera>();
    }

    void OnDisable()
    {
        if (captureRoutine != null)
            StopCoroutine(captureRoutine);
        captureRoutine = null;
        HideBackground();
        ReleaseBuffers();
        if (blurMaterial != null)
            Destroy(blurMaterial);
        blurMaterial = null;
        if (image != null)
            Resources.UnloadAsset(image);
        image = null;
        if (patternBase != null)
            Resources.UnloadAsset(patternBase);
        patternBase = null;
        loadedBackground = -1;
    }

    void OnDestroy()
    {
        if (backgroundCanvas != null)
            Destroy(backgroundCanvas.gameObject);
    }

    void HideBackground()
    {
        if (backgroundCanvas != null)
            backgroundCanvas.enabled = false;
    }

    bool OwnsOutput => targetCamera != null && targetCamera == Camera.main && targetCamera.targetTexture == null;

    bool HasBars(Rect viewport) => viewport.width < Screen.width || viewport.height < Screen.height;

    IEnumerator CaptureBackground()
    {
        while (true)
        {
            yield return endOfFrame;
            if (SaveSystem.GetVideoSettings().background != 1 || !OwnsOutput)
            {
                ReleaseBuffers();
                continue;
            }

            Rect viewport = PixelPerfectViewport.ResolveFinalPixelRect(targetCamera);
            if (!HasBars(viewport))
            {
                ReleaseBuffers();
                continue;
            }

            if (blurMaterial == null)
            {
                Shader shader = Resources.Load<Shader>("VideoBackgroundBlur");
                if (shader == null || !shader.isSupported)
                    continue;
                blurMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            EnsureBuffers();
            // Capture after UI. Sampling strictly inside the game rectangle prevents feedback
            // from the background painted during the preceding frame.
            ScreenCapture.CaptureScreenshotIntoRenderTexture(capture);
            Graphics.Blit(capture, cropped,
                new Vector2(viewport.width / Screen.width, viewport.height / Screen.height),
                new Vector2(viewport.x / Screen.width, viewport.y / Screen.height));
            // Separable passes sample adjacent pixels, avoiding the grid produced
            // by widely spaced two-dimensional taps when enlarged to a full screen.
            for (int pass = 0; pass < 3; pass++)
            {
                blurMaterial.SetVector("_BlurDirection", new Vector4(1f, 0f, 0f, 0f));
                Graphics.Blit(cropped, blurred, blurMaterial);
                blurMaterial.SetVector("_BlurDirection", new Vector4(0f, 1f, 0f, 0f));
                Graphics.Blit(blurred, cropped, blurMaterial);
            }
        }
    }

    void EnsureBuffers()
    {
        if (capture != null && capture.width == Screen.width && capture.height == Screen.height)
            return;
        ReleaseBuffers();
        capture = CreateBuffer(Screen.width, Screen.height);
        cropped = CreateBuffer(256, 224);
        blurred = CreateBuffer(256, 224);
    }

    static RenderTexture CreateBuffer(int width, int height)
    {
        var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        texture.Create();
        return texture;
    }

    void ReleaseBuffers()
    {
        Release(ref capture);
        Release(ref cropped);
        Release(ref blurred);
    }

    static void Release(ref RenderTexture texture)
    {
        if (texture == null)
            return;
        texture.Release();
        Destroy(texture);
        texture = null;
    }

    void LateUpdate()
    {
        int background = Mathf.Clamp(SaveSystem.GetVideoSettings().background, 0, 10);
        bool ownsOutput = background != 0 && OwnsOutput;
        if (background == 1 && ownsOutput)
        {
            if (captureRoutine == null)
                captureRoutine = StartCoroutine(CaptureBackground());
        }
        else if (captureRoutine != null)
        {
            StopCoroutine(captureRoutine);
            captureRoutine = null;
            ReleaseBuffers();
        }
        if (!ownsOutput && background != 0)
        {
            HideBackground();
            return;
        }
        if (background == 0 && loadedBackground == 0) return;
        if (loadedBackground != background)
        {
            if (image != null)
                Resources.UnloadAsset(image);
            if (patternBase != null)
                Resources.UnloadAsset(patternBase);
            image = background >= 2 ? Resources.Load<Texture2D>($"VideoBackgrounds/Background{background - 1:00}") : null;
            // Transparent patterns are paired with the supplied yellow/red backgrounds.
            patternBase = background == 2 ? Resources.Load<Texture2D>("VideoBackgrounds/Background04") :
                background == 3 ? Resources.Load<Texture2D>("VideoBackgrounds/Background03") : null;
            loadedBackground = background;
        }

        Texture texture = background == 1 ? cropped : image;
        if (texture == null)
        {
            HideBackground();
            return;
        }

        Rect viewport = PixelPerfectViewport.ResolveFinalPixelRect(targetCamera);
        if (!HasBars(viewport))
        {
            HideBackground();
            return;
        }

        if (backgroundCanvas == null)
            CreateBackgroundCanvas();

        float aspect = background == 1 ? viewport.width / viewport.height : (float)texture.width / texture.height;
        float width = Mathf.Max(Screen.width, Screen.height * aspect);
        float height = width / aspect;
        Rect output = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        DrawBar(0, new Rect(0, 0, Screen.width, viewport.yMin), output, texture);
        DrawBar(1, new Rect(0, viewport.yMax, Screen.width, Screen.height - viewport.yMax), output, texture);
        DrawBar(2, new Rect(0, viewport.yMin, viewport.xMin, viewport.height), output, texture);
        DrawBar(3, new Rect(viewport.xMax, viewport.yMin, Screen.width - viewport.xMax, viewport.height), output, texture);
        backgroundCanvas.enabled = true;
    }

    void CreateBackgroundCanvas()
    {
        var layer = new GameObject("Video Background", typeof(RectTransform), typeof(Canvas));
        backgroundCanvas = layer.GetComponent<Canvas>();
        backgroundCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        backgroundCanvas.targetDisplay = targetCamera.targetDisplay;
        // Use the same rendering system as the mobile controls so sorting works across both layers.
        backgroundCanvas.sortingOrder = BackgroundSortingOrder;
        for (int bar = 0; bar < foregroundBars.Length; bar++)
        {
            baseBars[bar] = CreateBar("Pattern Base");
            foregroundBars[bar] = CreateBar("Background");
        }
    }

    RawImage CreateBar(string name)
    {
        var bar = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        bar.transform.SetParent(backgroundCanvas.transform, false);
        var graphic = bar.GetComponent<RawImage>();
        graphic.raycastTarget = false;
        RectTransform rect = graphic.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        return graphic;
    }

    void DrawBar(int index, Rect bar, Rect output, Texture texture)
    {
        Rect uv = new Rect((bar.x - output.x) / output.width, (bar.y - output.y) / output.height,
            bar.width / output.width, bar.height / output.height);
        SetBar(baseBars[index], bar, uv, patternBase);

        if (texture is RenderTexture && SystemInfo.graphicsUVStartsAtTop)
        {
            uv.y = 1f - uv.y;
            uv.height = -uv.height;
        }
        SetBar(foregroundBars[index], bar, uv, texture);
    }

    static void SetBar(RawImage graphic, Rect bar, Rect uv, Texture texture)
    {
        graphic.enabled = texture != null && bar.width > 0 && bar.height > 0;
        if (!graphic.enabled)
            return;
        graphic.texture = texture;
        graphic.uvRect = uv;
        graphic.rectTransform.anchoredPosition = bar.position;
        graphic.rectTransform.sizeDelta = bar.size;
    }
}
