Shader "Ghost Hunting/Spectral Form"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (0.25, 0.9, 1, 1)
        _AccentColor("Accent Color", Color) = (0.8, 0.85, 1, 1)
        _Style("Style", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        _Strength("Strength", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma target 3.5
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl"
            float _GhostHuntMrFade;

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _AccentColor;
                float _Style;
                float _Strength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                if (_Style < 0.5 || (_Style > 1.5 && _Style < 2.5))
                {
                    float tick = floor(_Time.y * 11.0);
                    float band = floor(world.y * 13.0);
                    float signal = sin(band * 34.71 + tick * 79.16);
                    world.x += step(0.82, abs(signal)) * signal * 0.038 * (1.0 - _Strength);
                }
                output.positionWS = world;
                output.positionCS = TransformWorldToHClip(world);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half rim = pow(1.0h - saturate(dot(normalize(input.normalWS), view)), 2.2h);
                float3 p = input.positionWS;
                half wave = 0.5h + 0.5h * sin(p.y * 47.0 + p.x * 17.0 - _Time.y * 13.0);
                half visibility = META_DEPTH_GET_OCCLUSION_VALUE_WORLDPOS(p, 0.015);
                if (_Style < 0.5)
                {
                    float2 cell = abs(frac(input.uv * float2(12.0, 9.0) + 0.5) - 0.5);
                    half gridLine = 1.0h - smoothstep(0.035h, 0.11h, min(cell.x, cell.y));
                    half smear = step(0.95h, wave) * 0.27h;
                    half alpha = lerp(0.08h + gridLine * 0.59h + rim * 0.17h + smear, 0.96h, _Strength);
                    half3 color = lerp(_BaseColor.rgb * (0.37h + gridLine * 0.85h + rim * 0.3h),
                        _AccentColor.rgb * (0.82h + rim * 0.9h), _Strength);
                    return half4(color, saturate(alpha) * visibility * lerp(1.0h, 0.76h, _GhostHuntMrFade));
                }
                if (_Style < 1.5)
                {
                    half boil = saturate(sin(p.y * 37.0 + p.z * 28.0 + sin(p.x * 31.0 - _Time.y * 10.0)));
                    half hot = 4.0h * _Strength * (1.0h - _Strength);
                    return half4(_BaseColor.rgb + _AccentColor.rgb * hot * boil * 0.48h,
                        lerp(0.98h - rim * 0.31h, 0.90h, _Strength) * visibility);
                }
                if (_Style < 2.5)
                {
                    half scan = step(0.72h, wave);
                    half arc = pow(saturate(0.5h + 0.5h * sin(p.x * 36.0 + p.z * 41.0 + wave * 2.0)), 12.0h);
                    half3 color = _BaseColor.rgb * (0.5h + rim * 1.4h + arc * 1.45h + _Strength);
                    return half4(color, saturate(0.20h + scan * 0.30h + rim * 0.39h + arc * 0.30h) * visibility);
                }
                if (_Style > 3.5)
                {
                    half formLight = saturate(dot(normalize(input.normalWS), normalize(half3(0.44h, 0.84h, 0.32h))));
                    half3 baseTone = _BaseColor.rgb * (0.45h + 0.60h * formLight);
                    return half4(baseTone, _BaseColor.a * visibility);
                }
                return half4(_BaseColor.rgb * (0.9h + rim * 0.18h), _BaseColor.a * visibility);
            }
            ENDHLSL
        }
    }
}
