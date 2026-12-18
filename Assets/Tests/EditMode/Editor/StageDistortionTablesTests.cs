using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The 3-2 heat and 3-3 water draw from per-row/per-column tables (pass 1) instead
/// of computing their waves per pixel (pass 0). Both passes must give the same image.
/// Needs a GPU: skipped under -nographics.
/// </summary>
public sealed class StageDistortionTablesTests
{
    const int Width = 512, Height = 448, Scale = 2;

    [TestCase(3.7f, false)]
    [TestCase(41.25f, false)]
    [TestCase(41.25f, true)]
    public void HeatTablesMatchPerPixelPass(float clock, bool verticalShift)
    {
        RequireGpu();
        var material = new Material(Shader.Find("Hidden/Stage Heat Distortion"));
        try
        {
            material.SetFloat("_DistortionPixels", 0.75f);
            material.SetFloat("_Speed", 1.8f);
            material.SetFloat("_WaveScale", 11f);
            material.SetFloat("_UnscaledTime", clock);
            var uvPerPixel = new Vector2(Scale / (float)Width, verticalShift ? Scale / (float)Height : 0f);
            material.SetVector("_HeatUvPerPixel", uvPerPixel);
            var rows = new float[Height];
            var columns = new float[Width * 2];
            StageHeatDistortionRendererFeature.ComputeHeatTables(clock * 1.8f, 11f, 0.75f, uvPerPixel, rows, columns);
            var rowTable = Table(1, Height, TextureFormat.RFloat, rows);
            var columnTable = Table(Width, 1, TextureFormat.RGFloat, columns);
            material.SetTexture("_HeatRows", rowTable);
            material.SetTexture("_HeatColumns", columnTable);
            Compare(material);
            Object.DestroyImmediate(rowTable);
            Object.DestroyImmediate(columnTable);
        }
        finally
        {
            Object.DestroyImmediate(material);
        }
    }

    [TestCase(0.4f, 0f)]
    [TestCase(17.9f, 0f)]
    [TestCase(17.9f, 1f)]
    public void RippleTableMatchesPerPixelPass(float clock, float originY)
    {
        RequireGpu();
        var material = new Material(Shader.Find("Hidden/Stage Water Band Ripple"));
        try
        {
            material.SetFloat("_BandHeightPixels", 16f);
            material.SetFloat("_BandScrollSpeed", 24f);
            material.SetFloat("_BandsPerDirection", 4f);
            material.SetFloat("_LogicalPixelScale", Scale);
            material.SetFloat("_LogicalPixelOriginY", originY);
            material.SetFloat("_UnscaledTime", clock);
            var rows = new float[Height * 2];
            StageHeatDistortionRendererFeature.ComputeRippleTable(clock * 24f, 16f, 4f, Scale, originY, rows);
            var rowTable = Table(1, Height, TextureFormat.RGFloat, rows);
            material.SetTexture("_RippleRows", rowTable);
            Compare(material);
            Object.DestroyImmediate(rowTable);
        }
        finally
        {
            Object.DestroyImmediate(material);
        }
    }

    static void RequireGpu()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            Assert.Ignore("No GPU (-nographics).");
        if (!SystemInfo.SupportsTextureFormat(TextureFormat.RFloat) || !SystemInfo.SupportsTextureFormat(TextureFormat.RGFloat))
            Assert.Ignore("Float tables unsupported: the game keeps pass 0.");
    }

    static Texture2D Table(int width, int height, TextureFormat format, float[] values)
    {
        var table = new Texture2D(width, height, format, false, true)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        table.SetPixelData(values, 0);
        table.Apply(false, false);
        return table;
    }

    static void Compare(Material material)
    {
        var random = new System.Random(1234);
        var source = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point };
        var pixels = new Color32[Width * Height];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
        source.SetPixels32(pixels);
        source.Apply(false, false);
        try
        {
            Color32[] perPixel = Render(material, 0, source);
            Color32[] tables = Render(material, 1, source);
            int different = 0, moved = 0;
            for (int i = 0; i < perPixel.Length; i++)
            {
                if (!perPixel[i].Equals(tables[i])) different++;
                if (!perPixel[i].Equals(pixels[i])) moved++;
            }
            Assert.Greater(moved, perPixel.Length / 10, "The effect should displace the image.");
            // CPU and GPU sines may round apart on a pixel that sits exactly on a step.
            Assert.LessOrEqual(different, perPixel.Length / 2000, $"{different} pixels differ between pass 0 and pass 1.");
        }
        finally
        {
            Object.DestroyImmediate(source);
        }
    }

    static Color32[] Render(Material material, int pass, Texture source)
    {
        var target = RenderTexture.GetTemporary(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var cmd = new CommandBuffer { name = "Stage distortion test" };
        cmd.SetRenderTarget(target);
        cmd.ClearRenderTarget(false, true, Color.clear);
        cmd.SetGlobalTexture("_BlitTexture", source);
        cmd.SetGlobalVector("_BlitTexture_TexelSize", new Vector4(1f / Width, 1f / Height, Width, Height));
        cmd.SetGlobalVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
        cmd.SetGlobalFloat("_BlitMipLevel", 0);
        cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        var read = new Texture2D(Width, Height, TextureFormat.RGBA32, false, true);
        read.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        read.Apply(false, false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        Color32[] result = read.GetPixels32();
        Object.DestroyImmediate(read);
        return result;
    }
}
