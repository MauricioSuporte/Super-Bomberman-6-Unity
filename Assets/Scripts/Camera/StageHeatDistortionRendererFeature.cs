using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using LegacyPixelPerfectCamera = UnityEngine.U2D.PixelPerfectCamera;

/// <summary>
/// Applies the Stage 3-2 heat-refraction pass, with per-scene material settings,
/// to the World 3 gameplay camera.
/// </summary>
public sealed class StageHeatDistortionRendererFeature : ScriptableRendererFeature
{
    private const string Stage33SceneName = "Stage_3-3";
    private static readonly int HeatUvId = Shader.PropertyToID("_HeatUvPerPixel");
    private static readonly int LogicalPixelScaleId = Shader.PropertyToID("_LogicalPixelScale");
    private static readonly int LogicalPixelOriginYId = Shader.PropertyToID("_LogicalPixelOriginY");

    [SerializeField] private Material heatDistortionMaterial;
    [SerializeField] private Material stage33DistortionMaterial;
    [SerializeField] private RenderPassEvent injectionPoint = RenderPassEvent.AfterRenderingTransparents;

    private StageHeatDistortionPass pass;

    public override void Create()
    {
        pass = new StageHeatDistortionPass
        {
            renderPassEvent = injectionPoint
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (pass == null)
            return;

        string sceneName = SceneManager.GetActiveScene().name;
        Material distortionMaterial = GetSceneDistortionMaterial(sceneName);
        if (distortionMaterial == null || !renderingData.cameraData.camera.CompareTag("MainCamera"))
            return;
#if SB6_PORTMASTER_FPS
        if (PortMasterSceneFps.MeasureWithoutRefraction) return;
#endif

        // Only the final, full-screen PortMaster camera can combine the two blits.
        var data = renderingData.cameraData;
        bool direct = MobileControlsAutoBootstrap.IsPortMaster &&
            data.resolveFinalTarget && !data.postProcessEnabled && data.camera.targetTexture == null &&
            data.camera.rect == new Rect(0, 0, 1, 1) && QualitySettings.activeColorSpace == ColorSpace.Gamma;
#if SB6_PORTMASTER_FPS
        if (PortMasterSceneFps.IntermediateDistortion) direct = false;
#endif
        pass.renderPassEvent = direct ? RenderPassEvent.AfterRenderingPostProcessing : injectionPoint;
        // Renderer2D checks pass.input when deciding whether to create cameraColor.
        // requiresIntermediateTexture alone leaves a fullscreen camera on the backbuffer.
        pass.ConfigureInput(ScriptableRenderPassInput.Color);
        pass.Setup(distortionMaterial, sceneName == Stage33SceneName);
        renderer.EnqueuePass(pass);
    }

    private Material GetSceneDistortionMaterial(string sceneName)
    {
        return sceneName switch
        {
            "Stage_3-2" => heatDistortionMaterial,
            Stage33SceneName => stage33DistortionMaterial,
            _ => null
        };
    }

    private sealed class StageHeatDistortionPass : ScriptableRenderPass
    {
        private const string PassName = "Stage Scene Distortion";
        private static readonly int UnscaledTimeId = Shader.PropertyToID("_UnscaledTime");

        private Material material;
        private bool isStage33Ripple;
        private int lastLoggedCameraId;
        private int lastLoggedMaterialId;
        private float effectClock;
        private int effectClockFrame = -1;

        public void Setup(Material distortionMaterial, bool stage33Ripple)
        {
            material = distortionMaterial;
            isStage33Ripple = stage33Ripple;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!ShouldRunFor(cameraData.camera) || material == null)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer)
                return;

            TextureHandle source = resourceData.activeColorTexture;
            LogStage33LeftEdgeCorrection(cameraData.camera);
#if SB6_PORTMASTER_FPS
            PortMasterSceneFps.ObservedEffects |= isStage33Ripple ? PortMasterSceneFps.Effect.Ripple : PortMasterSceneFps.Effect.Heat;
#endif

            // Unscaled on purpose, like the World 3 rain, sand and snow: the heat and
            // the water stay alive during the stage intro and the pause menu, which
            // both set Time.timeScale to 0. Clamped so a hitch or a focus loss does
            // not jump the waves.
            if (effectClockFrame != Time.frameCount)
            {
                effectClockFrame = Time.frameCount;
                effectClock += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            }
            material.SetFloat(UnscaledTimeId, effectClock);
            int scale = ResolveLogicalPixelScale(cameraData.camera);
            material.SetFloat(LogicalPixelScaleId, scale);
            if (!isStage33Ripple)
            {
                var target = cameraData.cameraTargetDescriptor;
                float pixels = MobileControlsAutoBootstrap.IsPortMaster ? Mathf.Max(scale, target.height / 224f) : 1f;
                bool sameRows = renderPassEvent == RenderPassEvent.AfterRenderingPostProcessing &&
                    MobileControlsAutoBootstrap.IsPortMaster && target.height == Screen.height &&
                    resourceData.backBufferColor.IsValid() &&
                    Mathf.Abs(material.GetFloat("_DistortionPixels")) * .18f * pixels < .499f;
                material.SetVector(HeatUvId, new Vector4(pixels / target.width, sameRows ? 0 : pixels / target.height, 0, 0));
            }
            material.SetFloat(LogicalPixelOriginYId, StageHeatDistortionRendererFeature.ResolveLogicalPixelOriginY(cameraData.camera));
            if (renderPassEvent == RenderPassEvent.AfterRenderingPostProcessing &&
                MobileControlsAutoBootstrap.IsPortMaster && resourceData.backBufferColor.IsValid())
            {
                using (var builder = renderGraph.AddRasterRenderPass<FinalPass>(PassName, out var data))
                {
                    data.source = source;
                    data.target = resourceData.backBufferColor;
                    data.effect = material;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(data.target, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (FinalPass p, RasterGraphContext context) =>
                    {
                        bool flip = context.GetTextureUVOrigin(p.source) != context.GetTextureUVOrigin(p.target);
                        var scaleBias = flip ? new Vector4(1, -1, 0, 1) : new Vector4(1, 1, 0, 0);
                        Blitter.BlitTexture(context.cmd, p.source, scaleBias, p.effect, 0);
                    });
                }
                resourceData.SwitchActiveTexturesToBackbuffer();
                return;
            }

            TextureDesc destinationDescriptor = renderGraph.GetTextureDesc(source);
            destinationDescriptor.name = "_StageSceneDistortion";
            destinationDescriptor.clearBuffer = false;
            TextureHandle destination = renderGraph.CreateTexture(destinationDescriptor);
            RenderGraphUtils.BlitMaterialParameters parameters = new(source, destination, material, 0);
            renderGraph.AddBlitPass(parameters, PassName);

            // Subsequent renderer passes use the refracted image without an extra copy.
            resourceData.cameraColor = destination;
        }

        private sealed class FinalPass
        {
            internal TextureHandle source;
            internal TextureHandle target;
            internal Material effect;
        }

        private void LogStage33LeftEdgeCorrection(Camera camera)
        {
            if (!isStage33Ripple || camera == null)
                return;

            int cameraId = camera.GetEntityId().GetHashCode();
            int materialId = material.GetEntityId().GetHashCode();
            if (cameraId == lastLoggedCameraId && materialId == lastLoggedMaterialId)
                return;

            lastLoggedCameraId = cameraId;
            lastLoggedMaterialId = materialId;
        }

        private static bool ShouldRunFor(Camera camera)
        {
            return camera != null && camera.CompareTag("MainCamera");
        }

    }

    private static int ResolveLogicalPixelScale(Camera camera)
    {
        if (camera == null || !camera.TryGetComponent(out LegacyPixelPerfectCamera pixelPerfectCamera))
            return 1;

        int referenceHeight = Mathf.Max(1, pixelPerfectCamera.refResolutionY);
        Rect finalOutputRect = PixelPerfectViewport.ResolveFinalPixelRect(camera);
        return Mathf.Max(1, Mathf.RoundToInt(finalOutputRect.height / referenceHeight));
    }

    private static float ResolveLogicalPixelOriginY(Camera camera)
    {
        return camera == null ? 0f : PixelPerfectViewport.ResolveFinalPixelRect(camera).yMin;
    }
}
