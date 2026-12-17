// Plants and polyps on cave rocks (one mesh per rock, built by CaveDressing). Sways in the current, bends away from the
// ship (_ShipWake, set by ShipJuice) and is thrown back by explosions (_FloraBlasts, set by CaveDressing.Blast). Lit like the rocks, plus an unlit glow for polyps and buds. Premultiplied, so glow adds.
Shader "Custom/2D/CaveFlora"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Glow ("Glow strength", Range(0, 4)) = 1
        _Sway ("Sway (units at the tip of a 4 unit plant)", Range(0, 1.5)) = 0.5
        _Bend ("Bend away from the ship (units)", Range(0, 4)) = 1.8
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float4 shape : TEXCOORD0; // xy = across/along (ribbon) or quad corner (orb), z = flexibility, w = phase
                float2 kind : TEXCOORD1;  // x = 0 ribbon / 1 orb, y = glow
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 lightingUV : TEXCOORD1;
                float3 kind : TEXCOORD2; // z = phase
            };

            TEXTURE2D(_ShapeLightTexture0);
            SAMPLER(sampler_ShapeLightTexture0);
            float4 _GlobalShadowColor;
            float4 _ShipWake; // xy = ship, z = hull radius (0 = no ship), w = speed 0-1
            float4 _FloraBlasts[4]; // xy = center, z = start time, w = strength (0 = none)

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Glow;
                float _Sway;
                float _Bend;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float flex = input.shape.z, phase = input.shape.w, t = _Time.y;

                world.x += flex * _Sway * (sin(t * 0.9 + phase + world.y * 0.35) + 0.4 * sin(t * 1.7 + phase * 2.3));
                world.y += flex * _Sway * 0.25 * sin(t * 1.2 + phase * 1.7);

                // The hull pushes the water ahead of it
                float2 away = world.xy - _ShipWake.xy;
                float dist = max(length(away), 0.01);
                float push = _ShipWake.z > 0.0 ? saturate(1.0 - (dist - _ShipWake.z) / 7.0) : 0.0;
                world.xy += away / dist * push * push * min(flex, 1.2) * _Bend * (0.6 + 0.8 * _ShipWake.w);

                // Pressure waves: spread out at 30 units/s, then the plant swings back
                for (int i = 0; i < 4; i++)
                {
                    float2 d = world.xy - _FloraBlasts[i].xy;
                    float len = max(length(d), 0.01);
                    float age = t - _FloraBlasts[i].z - len / 30.0;
                    float swing = age > 0.0 && age < 3.0 ? exp(-2.2 * age) * sin(age * 8.0) : 0.0;
                    world.xy += d / len * swing * _FloraBlasts[i].w * saturate(1.0 - len / 20.0) * min(flex, 1.2) * 2.2;
                }

                output.positionCS = TransformWorldToHClip(world);
                output.color = input.color * _Color;
                output.uv = input.shape.xy;
                output.lightingUV = ComputeNormalizedDeviceCoordinates(world, UNITY_MATRIX_VP);
                output.kind = float3(input.kind, phase);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 light = SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, input.lightingUV).rgb;
                half lightAmount = saturate(max(light.r, max(light.g, light.b)));
                half3 lit = lerp(_GlobalShadowColor.rgb, input.color.rgb * light, lightAmount);
                half pulse = 0.8 + 0.2 * sin(_Time.y * 1.1 + input.kind.z);

                // Ribbon: rounded shading across, soft edges
                float across = abs(input.uv.x);
                float aa = max(fwidth(input.uv.x), 0.02);
                half ribbon = smoothstep(1.0, 1.0 - 1.5 * aa, across) * input.color.a;
                half3 ribbonRGB = lit * (1.15 - 0.6 * across * across) + input.color.rgb * input.kind.y * _Glow * pulse;

                // Orb: solid bulb in the middle 40 %, glow around it
                float r = length(input.uv);
                half bulb = smoothstep(0.42, 0.34, r);
                half halo = exp(-r * r * 6.0) * saturate((1.0 - r) * 4.0);
                // Darker toward the rim and a small bright heart, so it reads as a bulb instead of a white dot
                half heart = exp(-dot(input.uv - float2(-0.06, 0.08), input.uv - float2(-0.06, 0.08)) * 40.0);
                half3 glow = input.color.rgb * (bulb * (0.35 + 0.55 * smoothstep(0.4, 0.1, r)) + halo * 0.35) + lerp(input.color.rgb, 1.0, 0.5) * heart * 0.55;
                half3 orbRGB = lit * bulb * 0.35 + glow * input.kind.y * _Glow * pulse;

                half isOrb = step(0.5, input.kind.x);
                half alpha = lerp(ribbon, bulb * 0.85, isOrb);
                half3 rgb = lerp(ribbonRGB * ribbon, orbRGB, isOrb);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
