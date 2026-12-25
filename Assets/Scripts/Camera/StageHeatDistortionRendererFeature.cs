using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using LegacyPixelPerfectCamera = UnityEngine.U2D.PixelPerfectCamera;

/// <summary>
/// Applies the heat-refraction pass, with per-scene material settings, to the
/// World 3, Volcano arena and reef arena gameplay cameras.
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
        pass.Setup(distortionMaterial, distortionMaterial == stage33DistortionMaterial);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        pass?.Release();
    }

    internal Material GetSceneDistortionMaterial(string sceneName)
    {
        return sceneName switch
        {
            "Stage_3-2" or "BattleMode_19" => heatDistortionMaterial,
            Stage33SceneName or "BattleMode_20" => stage33DistortionMaterial,
            _ when CustomArena.Shows(sceneName, CustomStage.Effect.Underwater) => stage33DistortionMaterial,
            _ when CustomArena.Shows(sceneName, CustomStage.Effect.Heat) => heatDistortionMaterial,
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
            float originY = StageHeatDistortionRendererFeature.ResolveLogicalPixelOriginY(cameraData.camera);
            material.SetFloat(LogicalPixelOriginYId, originY);
            TextureDesc sourceDesc = renderGraph.GetTextureDesc(source);
            int effectPass = FillTables(sourceDesc.width, sourceDesc.height, scale, originY) ? 1 : 0;
            if (renderPassEvent == RenderPassEvent.AfterRenderingPostProcessing &&
                MobileControlsAutoBootstrap.IsPortMaster && resourceData.backBufferColor.IsValid())
            {
                using (var builder = renderGraph.AddRasterRenderPass<FinalPass>(PassName, out var data))
                {
                    data.source = source;
                    data.target = resourceData.backBufferColor;
                    data.effect = material;
                    data.pass = effectPass;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(data.target, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (FinalPass p, RasterGraphContext context) =>
                    {
                        bool flip = context.GetTextureUVOrigin(p.source) != context.GetTextureUVOrigin(p.target);
                        var scaleBias = flip ? new Vector4(1, -1, 0, 1) : new Vector4(1, 1, 0, 0);
#if SB6_PORTMASTER_FPS
                        if (PortMasterSceneFps.RefractionCopy) { Blitter.BlitTexture(context.cmd, p.source, scaleBias, 0, false); return; }
#endif
                        Blitter.BlitTexture(context.cmd, p.source, scaleBias, p.effect, p.pass);
                    });
                }
                resourceData.SwitchActiveTexturesToBackbuffer();
                return;
            }

            TextureDesc destinationDescriptor = renderGraph.GetTextureDesc(source);
            destinationDescriptor.name = "_StageSceneDistortion";
            destinationDescriptor.clearBuffer = false;
            TextureHandle destination = renderGraph.CreateTexture(destinationDescriptor);
            RenderGraphUtils.BlitMaterialParameters parameters = new(source, destination, material, effectPass);
            renderGraph.AddBlitPass(parameters, PassName);

            // Subsequent renderer passes use the refracted image without an extra copy.
            resourceData.cameraColor = destination;
        }

        private sealed class FinalPass
        {
            internal TextureHandle source;
            internal TextureHandle target;
            internal Material effect;
            internal int pass;
        }

        // Pass 1 reads the waves from small per-row and per-column tables instead of
        // computing them per pixel. Three rotating textures keep the CPU from
        // rewriting one the GPU may still be reading.
        private static readonly int HeatRowsId = Shader.PropertyToID("_HeatRows");
        private static readonly int HeatColumnsId = Shader.PropertyToID("_HeatColumns");
        private static readonly int RippleRowsId = Shader.PropertyToID("_RippleRows");
        private static readonly int SpeedId = Shader.PropertyToID("_Speed");
        private static readonly int WaveScaleId = Shader.PropertyToID("_WaveScale");
        private static readonly int DistortionPixelsId = Shader.PropertyToID("_DistortionPixels");
        private static readonly int BandScrollSpeedId = Shader.PropertyToID("_BandScrollSpeed");
        private static readonly int BandHeightPixelsId = Shader.PropertyToID("_BandHeightPixels");
        private static readonly int BandsPerDirectionId = Shader.PropertyToID("_BandsPerDirection");
        private readonly Texture2D[] rowTables = new Texture2D[3];
        private readonly Texture2D[] columnTables = new Texture2D[3];
        private float[] rowValues = System.Array.Empty<float>();
        private float[] columnValues = System.Array.Empty<float>();
        private int tableSlot;
        private int tableFrame = -1;
        private bool? tablesSupported;

        public void Release()
        {
            for (int i = 0; i < rowTables.Length; i++)
            {
                if (rowTables[i]) CoreUtils.Destroy(rowTables[i]);
                if (columnTables[i]) CoreUtils.Destroy(columnTables[i]);
                rowTables[i] = columnTables[i] = null;
            }
        }

        private bool FillTables(int width, int height, int scale, float originY)
        {
            tablesSupported ??= material.passCount > 1 &&
                SystemInfo.SupportsTextureFormat(TextureFormat.RFloat) &&
                SystemInfo.SupportsTextureFormat(TextureFormat.RGFloat);
            bool use = tablesSupported.Value && width > 0 && height > 0;
#if SB6_PORTMASTER_FPS
            if (PortMasterSceneFps.LegacyDistortion) use = false;
#endif
            if (!use) return false;
            // A second camera in the same frame reuses this frame's tables.
            if (tableFrame == Time.frameCount && rowTables[tableSlot] && rowTables[tableSlot].height == height)
                return true;
            tableFrame = Time.frameCount;
            tableSlot = (tableSlot + 1) % rowTables.Length;
            if (isStage33Ripple) FillRippleTable(width, height, scale, originY);
            else FillHeatTables(width, height);
            return true;
        }

        private static Texture2D Table(Texture2D[] tables, int slot, int width, int height, TextureFormat format)
        {
            Texture2D table = tables[slot];
            if (table && table.width == width && table.height == height && table.format == format)
                return table;
            if (table) CoreUtils.Destroy(table);
            table = new Texture2D(width, height, format, false, true)
            {
                name = "Stage distortion table",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            tables[slot] = table;
            return table;
        }

        // Pass 0's offsets, in UV: rows hold the vertical wave, columns the
        // horizontal wave and the column-only vertical shift.
        private void FillHeatTables(int width, int height)
        {
            if (rowValues.Length != height) rowValues = new float[height];
            if (columnValues.Length != width * 2) columnValues = new float[width * 2];
            ComputeHeatTables(effectClock * material.GetFloat(SpeedId), material.GetFloat(WaveScaleId),
                material.GetFloat(DistortionPixelsId), material.GetVector(HeatUvId), rowValues, columnValues);
            Texture2D rows = Table(rowTables, tableSlot, 1, height, TextureFormat.RFloat);
            rows.SetPixelData(rowValues, 0);
            rows.Apply(false, false);
            Texture2D columns = Table(columnTables, tableSlot, width, 1, TextureFormat.RGFloat);
            columns.SetPixelData(columnValues, 0);
            columns.Apply(false, false);
            material.SetTexture(HeatRowsId, rows);
            material.SetTexture(HeatColumnsId, columns);
        }

        // Pass 0's row math: the accumulated shift in pixels and the source V of
        // each screen row.
        private void FillRippleTable(int width, int height, int scale, float originY)
        {
            if (rowValues.Length != height * 2) rowValues = new float[height * 2];
            ComputeRippleTable(effectClock * material.GetFloat(BandScrollSpeedId), material.GetFloat(BandHeightPixelsId),
                material.GetFloat(BandsPerDirectionId), scale, originY, rowValues);
            Texture2D rows = Table(rowTables, tableSlot, 1, height, TextureFormat.RGFloat);
            rows.SetPixelData(rowValues, 0);
            rows.Apply(false, false);
            material.SetTexture(RippleRowsId, rows);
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

    // Heat pass 0's offsets in UV, per row (vertical wave) and per column
    // (horizontal wave, then the column-only vertical shift): pass 1's tables.
    public static void ComputeHeatTables(float time, float waveScale, float distortion, Vector2 uvPerPixel,
        float[] rows, float[] columns)
    {
        int height = rows.Length, width = columns.Length / 2;
        float rowScale = .75f * distortion * uvPerPixel.x;
        for (int y = 0; y < height; y++)
            rows[y] = Mathf.Sin((y + .5f) / height * waveScale * 6.2831853f + time * 1.7f) * rowScale;
        float columnScale = .25f * distortion * uvPerPixel.x;
        float verticalScale = .18f * distortion * uvPerPixel.y;
        for (int x = 0; x < width; x++)
        {
            float u = (x + .5f) / width;
            columns[x * 2] = Mathf.Sin(u * (waveScale * .65f) - time * 1.15f) * columnScale;
            columns[x * 2 + 1] = verticalScale == 0f ? 0f : Mathf.Sin(u * waveScale * .45f + time * .8f) * verticalScale;
        }
    }

    // Ripple pass 0's row math per screen row: shift in pixels, then source V.
    public static void ComputeRippleTable(float scrolledPixels, float bandHeightPixels, float bandsPerDirection,
        int scale, float originY, float[] rows)
    {
        int height = rows.Length / 2;
        float s = Mathf.Max(1, scale);
        float travelled = Mathf.Floor(scrolledPixels);
        float spacing = Mathf.Max(Mathf.Round(bandHeightPixels), 1f);
        float bands = Mathf.Max(Mathf.Round(bandsPerDirection), 1f);
        float cycleLength = bands * 2f;
        for (int y = 0; y < height; y++)
        {
            float logicalY = Mathf.Floor((y - originY) / s);
            float passed = Mathf.Floor((travelled - logicalY) / spacing);
            float cycle = passed - Mathf.Floor(passed / cycleLength) * cycleLength;
            float offset = cycle <= bands ? cycle : cycleLength - cycle;
            float sourceY = originY + logicalY * s + Mathf.Floor((s - 1f) * .5f);
            rows[y * 2] = offset * s;
            rows[y * 2 + 1] = (sourceY + .5f) / height;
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
