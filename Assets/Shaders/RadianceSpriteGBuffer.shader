Shader "Custom/2D/RadianceSpriteGBuffer"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        [Header(Radiance Emission)]
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _EmissionIntensity ("Emission Intensity", Float) = 0.0

        [Header(Radiance Blocking and Colored Shadows)]
        _TransmittanceColor ("Transmittance (Shadow Tint)", Color) = (0,0,0,0)
        [Range(0, 1)] _BlockOpacity ("Block Opacity", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        ZWrite Off

        // Pass 1: Lit sprite rendering sampling _RC_LightMap
        Pass
        {
            Name "Universal2D"
            Tags { "LightMode" = "Universal2D" }
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_RC_LightMap);

            float4 _Color;
            float4 _EmissionColor;
            float _EmissionIntensity;
            float _RC_LightMapStep;
            float3 _RC_AmbientColor;

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color * _Color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;

                // Bilinear lookup into _RC_LightMap using exact pixel coordinates
                float stepScale = (_RC_LightMapStep > 0.001) ? _RC_LightMapStep : 1.0;
                float2 lmCoord = input.positionHCS.xy * stepScale - 0.5;
                int2 baseCoord = (int2)floor(lmCoord);
                float2 f = frac(lmCoord);

                float3 c00 = _RC_LightMap.Load(int3(max(int2(0, 0), baseCoord + int2(0, 0)), 0)).rgb;
                float3 c10 = _RC_LightMap.Load(int3(max(int2(0, 0), baseCoord + int2(1, 0)), 0)).rgb;
                float3 c01 = _RC_LightMap.Load(int3(max(int2(0, 0), baseCoord + int2(0, 1)), 0)).rgb;
                float3 c11 = _RC_LightMap.Load(int3(max(int2(0, 0), baseCoord + int2(1, 1)), 0)).rgb;

                float3 incomingLight = lerp(lerp(c00, c10, f.x), lerp(c01, c11, f.x), f.y);
                half3 selfEmission = _EmissionColor.rgb * albedo.rgb * _EmissionIntensity;

                half3 finalRGB = albedo.rgb * (incomingLight + _RC_AmbientColor) + selfEmission;
                return half4(finalRGB, albedo.a);
            }
            ENDHLSL
        }

        // Pass 2: MRT output for Emission (RT0) and RGB Transmittance (RT1)
        Pass
        {
            Name "RadianceGBuffer"
            Tags { "LightMode" = "RadianceGBuffer" }

            Blend 0 One One
            Blend 1 DstColor Zero

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct GBufferOut
            {
                half4 emission : SV_Target0;
                half4 transmittance : SV_Target1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            float4 _Color;
            float4 _EmissionColor;
            float _EmissionIntensity;
            float4 _TransmittanceColor;
            float _BlockOpacity;

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color * _Color;
                return output;
            }

            GBufferOut frag(Varyings input)
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                half mask = tex.a;

                GBufferOut output;
                output.emission = half4(_EmissionColor.rgb * tex.rgb * _EmissionIntensity * mask, mask);
                output.transmittance = lerp(half4(1.0, 1.0, 1.0, 1.0), half4(_TransmittanceColor), mask * _BlockOpacity);
                return output;
            }
            ENDHLSL
        }
    }
}