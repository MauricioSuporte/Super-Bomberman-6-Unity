Shader "Hidden/Stage Heat Distortion"
{
    Properties
    {
        _DistortionPixels ("Distortion (Pixels)", Range(0, 3)) = 0.75
        _Speed ("Speed", Range(0, 5)) = 1.8
        _WaveScale ("Wave Scale", Range(1, 32)) = 11
        [HideInInspector] _UnscaledTime ("Unscaled Time", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "HeatDistortion"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _DistortionPixels;
                float2 _HeatUvPerPixel;
                float _Speed;
                float _WaveScale;
                float _UnscaledTime;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float time = _UnscaledTime * _Speed;
                float2 uv = input.texcoord;
                float verticalWave = sin(uv.y * _WaveScale * 6.2831853 + time * 1.7);
                float horizontalWave = sin(uv.x * (_WaveScale * 0.65) - time * 1.15);

                // A point sample cannot change rows below half a source texel.
                // Use the fast path only for a one-to-one fullscreen blit.
                UNITY_BRANCH
                if (_HeatUvPerPixel.y == 0)
                {
                    float dx = (verticalWave * .75 + horizontalWave * .25) * _DistortionPixels;
                    return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv + float2(dx * _HeatUvPerPixel.x, 0), 0);
                }
                float2 offsetPixels = float2(
                    verticalWave * 0.75 + horizontalWave * 0.25,
                    sin(uv.x * _WaveScale * 0.45 + time * 0.8) * 0.18);
                float2 distortedUv = uv + offsetPixels * _DistortionPixels * _HeatUvPerPixel;

                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, distortedUv);
            }
            ENDHLSL
        }

        // Same image from per-row and per-column tables (filled by the renderer
        // feature with pass 0's sines). On the RK3326 (Mali-G31) two sines a pixel
        // cost more GPU time than drawing the whole stage.
        Pass
        {
            Name "HeatDistortionTables"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_HeatRows);    // 1 x height: r = vertical wave's U shift per row
            TEXTURE2D(_HeatColumns); // width x 1: r = horizontal wave's U shift, g = V shift

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float row = SAMPLE_TEXTURE2D_LOD(_HeatRows, sampler_PointClamp, float2(0.5, uv.y), 0).r;
                float2 column = SAMPLE_TEXTURE2D_LOD(_HeatColumns, sampler_PointClamp, float2(uv.x, 0.5), 0).rg;
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv + float2(row + column.x, column.y), 0);
            }
            ENDHLSL
        }
    }
}
