Shader "SuperBomberman/World Blackout"
{
    Properties
    {
        [HideInInspector] _RoomCoverage ("Room coverage", 2D) = "black" {}
        _Color ("Darkness", Color) = (0, 0, 0, 0.92)
        [HideInInspector] _CoverageRect ("Coverage rect", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SpotlightCount ("Spotlight count", Integer) = 0
        [HideInInspector] _PlayerCount ("Player count", Integer) = 0
        [HideInInspector] _PixelsPerUnit ("Pixels per unit", Float) = 0
        [HideInInspector] _RoomLightCount ("Room light count", Integer) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_local_fragment _ ROOM_COVERAGE_ONLY ROOM_SHADOW_SPANS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_RoomCoverage);
            SAMPLER(sampler_RoomCoverage);
            CBUFFER_START(UnityPerMaterial)
                float4 _CoverageRect;
                half4 _Color;
                int _SpotlightCount;
                float4 _SpotlightCenters[36];
                float4 _SpotlightHalfSize[36];
                float _SpotlightIntensity[36];
                int _PlayerCount;
                float4 _PlayerCircles[6];
                float _PixelsPerUnit;
                int _RoomLightCount;
                float4 _RoomLightCircles[16];
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 worldPosition : TEXCOORD0; half opacity : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.worldPosition = world.xy;
                output.opacity = input.color.a;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                #if defined(ROOM_SHADOW_SPANS)
                return half4(_Color.rgb, _Color.a * input.opacity);
                #elif defined(ROOM_COVERAGE_ONLY)
                // Point sampling selects the same cell as floor(world * PPU).
                float2 coverageUV = (input.worldPosition * _PixelsPerUnit - _CoverageRect.xy) * _CoverageRect.zw;
                half coverage = SAMPLE_TEXTURE2D_LOD(_RoomCoverage, sampler_RoomCoverage, coverageUV, 0).r;
                return half4(_Color.rgb, _Color.a * (1 - coverage));
                #else
                // Sample at the center of each source-pixel cell so round holes keep a
                // stable, deliberately stepped SNES-style silhouette.
                float pixelsPerUnit = max(_PixelsPerUnit, 1.0);
                float2 pixelWorldPosition = (floor(input.worldPosition * pixelsPerUnit) + 0.5) / pixelsPerUnit;
                float light = 0;
                UNITY_BRANCH
                if (_CoverageRect.z > 0)
                {
                    float2 uv = (pixelWorldPosition * pixelsPerUnit - _CoverageRect.xy) * _CoverageRect.zw;
                    light = SAMPLE_TEXTURE2D_LOD(_RoomCoverage, sampler_RoomCoverage, uv, 0).r;
                }
                else
                {
                    for (int p = 0; p < _PlayerCount; p++)
                    {
                        float distanceToPlayer = distance(pixelWorldPosition, _PlayerCircles[p].xy);
                        float radius = _PlayerCircles[p].z;
                        light = max(light, step(distanceToPlayer, radius));
                    }
                    for (int r = 0; r < _RoomLightCount; r++)
                    {
                        float distanceToLight = distance(pixelWorldPosition, _RoomLightCircles[r].xy);
                        float radius = _RoomLightCircles[r].z;
                        light = max(light, step(distanceToLight, radius));
                    }
                }
                for (int i = 0; i < _SpotlightCount; i++)
                {
                    float2 delta = abs(pixelWorldPosition - _SpotlightCenters[i].xy) - _SpotlightHalfSize[i].xy;
                    float outsideDistance = length(max(delta, 0));
                    float hole = step(outsideDistance, 0);
                    light = max(light, hole * _SpotlightIntensity[i]);
                }
                return half4(_Color.rgb, _Color.a * (1 - saturate(light)));
                #endif
            }
            ENDHLSL
        }
    }
}
