Shader "Hidden/2D/VisionConeScreenMask"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        Pass
        {
            Name "VisionConeScreenMask"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_ShapeLightTexture1);
            SAMPLER(sampler_ShapeLightTexture1);
            float4 _GlobalShadowColor;

            half4 frag(Varyings input) : SV_Target
            {
                half4 sceneColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                half visionCone = SAMPLE_TEXTURE2D(_ShapeLightTexture1, sampler_ShapeLightTexture1, input.texcoord).r;

                // Replaces unseen/occluded vision-cone areas with solid _GlobalShadowColor
                half3 finalRGB = lerp(_GlobalShadowColor.rgb, sceneColor.rgb, visionCone);
                return half4(finalRGB, sceneColor.a);
            }
            ENDHLSL
        }
    }
}