Shader "Ghost Hunting/Capture Field"
{
    Properties
    {
        _FieldColor("Field Color", Color) = (0.12, 0.8, 1, 0.6)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Blend SrcAlpha One, One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma target 3.5
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FieldColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(input.positionOS.y);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half rim = pow(1.0h - saturate(dot(normalize(input.normalWS), view)), 3.0h);
                half wave = pow(saturate(sin(input.positionOS.y * 85.0 - _Time.y * 5.0)), 9.0h);
                float3 cell = floor(input.positionOS * 78.0);
                half spark = step(0.985, frac(sin(dot(cell, float3(12.9898, 78.233, 34.51))) * 43758.5453));
                half flicker = 0.5h + 0.5h * sin(_Time.y * 12.0 + cell.y);
                half alpha = saturate(0.13h + rim * 0.65h + wave * 0.3h + spark * flicker);
                half visibility = META_DEPTH_GET_OCCLUSION_VALUE_WORLDPOS(input.positionWS, 0.015);
                return half4(_FieldColor.rgb, _FieldColor.a * alpha * visibility);
            }
            ENDHLSL
        }
    }
}
