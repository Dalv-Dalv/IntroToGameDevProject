// Outline strip of a cave rock (mesh built by CaveDressing). It breaks up the collider's straight edges: the rock texture
// spills a little past the outline, with a thin lit rim, a dark band behind it and moss on the faces that look up.
// Sides the crew can't see past (the vision mask hides everything beyond them) are chipped inward instead.
// Lit like SpriteVisionMaskedLit, so it joins the rock face without a seam. Premultiplied: inside the outline it only
// darkens what is already there.
Shader "Custom/2D/CaveEdge"
{
    Properties
    {
        [MainTexture] _MainTex ("Rock Texture (same as CaveRock.mat)", 2D) = "white" {}
        [MainColor] _Color ("Rock Tint (same as CaveRock.mat)", Color) = (1.5, 1.5, 1.6, 1)
        _Tiling ("Texture repeats per unit (CaveRock uvScale)", Float) = 0.035
        _Outline ("Break-out past the collider (units)", Range(0, 1.2)) = 0.85
        _Dark ("Dark band strength", Range(0, 1)) = 0.6
        _DarkDepth ("Dark band depth (units)", Range(0.3, 2.2)) = 2
        [HDR] _RimColor ("Rim", Color) = (0.55, 1, 1.05, 1)
        _MossColor ("Moss", Color) = (0.2, 0.62, 0.42, 1)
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
                float4 edge : TEXCOORD0; // signed distance to the outline (+ = outside), exposed 0-1, outward normal
                float up : TEXCOORD1;    // how much this stretch of the outline looks up, smoothed over the corners
                float4 before : TEXCOORD2; // points just outside the outline, a little (xy) and further (zw) along it
                float4 after : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 world : TEXCOORD0;
                float2 lightingUV : TEXCOORD1;
                float3 edge : TEXCOORD2; // distance, exposed, up
                float2 beyondUV : TEXCOORD3; // a point just past the outline
                float2 taper : TEXCOORD4;    // 0 at a corner where a shadow starts: x = break-out, y = chipping
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_ShapeLightTexture0);
            SAMPLER(sampler_ShapeLightTexture0);
            TEXTURE2D(_ShapeLightTexture1);
            SAMPLER(sampler_ShapeLightTexture1);
            float4 _GlobalShadowColor;
            float _VisionMaskOn; // set by VisionConeMaskFeature

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _RimColor;
                float4 _MossColor;
                float _Tiling;
                float _Outline;
                float _Dark;
                float _DarkDepth;
            CBUFFER_END

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half Hidden(half vision) { return _VisionMaskOn * smoothstep(0.2, 0.02, vision); }

            half HiddenAt(float2 positionOS)
            {
                float2 uv = ComputeNormalizedDeviceCoordinates(TransformObjectToWorld(float3(positionOS, 0.0)), UNITY_MATRIX_VP);
                return Hidden(SAMPLE_TEXTURE2D_LOD(_ShapeLightTexture1, sampler_ShapeLightTexture1, uv, 0).r);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(world);
                output.world = world.xy;
                output.edge = float3(input.edge.xy, input.up);
                // The spill is lit like the rock it grows from: right outside it would sit in the rock's own shadow
                float2 n = input.edge.zw;
                float3 lit = float3(world.xy - n * max(0.0, input.edge.x + 0.15), world.z);
                output.lightingUV = ComputeNormalizedDeviceCoordinates(lit, UNITY_MATRIX_VP);
                float3 beyond = float3(world.xy + n * (0.3 - input.edge.x), world.z);
                output.beyondUV = ComputeNormalizedDeviceCoordinates(beyond, UNITY_MATRIX_VP);
                half2 near = half2(HiddenAt(input.before.xy), HiddenAt(input.after.xy)), far = half2(HiddenAt(input.before.zw), HiddenAt(input.after.zw));
                output.taper.x = 1.0 - max(max(near.x, near.y), 0.5 * max(far.x, far.y));
                output.taper.y = min(min(near.x, near.y), 0.5 + 0.5 * min(far.x, far.y));
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float d = input.edge.x, exposed = input.edge.y, up = input.edge.z;
                float2 w = input.world;
                float big = Noise(w * 0.6), mid = Noise(w * 1.9 + 11.3), fine = Noise(w * 5.5 + 4.7);

                // The broken outline: lumps of a few units, chips and grit. It sinks back to the collider near joints
                float lumps = saturate((big * 0.55 + mid * 0.33 + fine * 0.12 - 0.2) * 1.6);
                float reach = _Outline * lumps;
                half vision = SAMPLE_TEXTURE2D(_ShapeLightTexture1, sampler_ShapeLightTexture1, input.beyondUV).r;
                half hidden = Hidden(vision);
                // Chipping ignores `exposed`: where a rock shades the wall it grows from, its outline shows even inside that wall
                float surface = lerp(reach * exposed * input.taper.x, -reach * 1.25 * input.taper.y, hidden);
                float depth = surface - d; // how far below the visible surface
                float aa = max(fwidth(d), 0.01);
                float inside = smoothstep(-aa, aa, depth);

                half3 light = SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, input.lightingUV).rgb;
                half lightAmount = saturate(max(light.r, max(light.g, light.b)));

                // Outside the collider this is the rock itself, inside the rock mesh is already there
                half spill = step(-0.08, d) * step(0.01, exposed); // a little overlap, or MSAA leaves gaps along the outline
                half3 rock = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, w * _Tiling).rgb * _Color.rgb;
                half3 rgb = lerp(_GlobalShadowColor.rgb, rock * light, lightAmount) * spill;
                half alpha = spill;

                half dark = _Dark * exposed * smoothstep(_DarkDepth, 0.25, depth) * (0.75 + 0.25 * mid);
                rgb = lerp(rgb, _GlobalShadowColor.rgb * 0.6, dark);
                alpha = 1.0 - (1.0 - alpha) * (1.0 - dark);

                // Moss: ragged clumps that hang over the top edge
                float clump = Noise(w * 0.42 + 31.7), drip = Noise(float2(w.x * 2.6, w.y * 0.8) + 7.1);
                float thickness = saturate((up - 0.25) * 1.8) * (1.7 * saturate(clump * 1.6 - 0.5) + 0.8 * drip * clump + 0.2 * fine);
                half moss = exposed * smoothstep(thickness, thickness - 0.18, depth) * step(0.02, thickness) * (0.75 + 0.25 * mid);
                half3 mossLit = _MossColor.rgb * light * lightAmount * (0.5 + 0.45 * mid + 0.3 * fine) * (1.25 - 0.5 * saturate(depth / max(thickness, 0.1)));
                rgb = lerp(rgb, mossLit, moss);
                alpha = 1.0 - (1.0 - alpha) * (1.0 - moss);

                // Thin broken rim where the light catches the edge
                half rim = exposed * (1.0 - hidden) * smoothstep(0.3, 0.02, depth) * saturate(0.25 + 1.1 * mid);
                rgb += _RimColor.rgb * light * lightAmount * rim;

                // Starts darker than the unseen colour, because the ship's fog draws on top and lifts it back
                half4 chipped = half4(_GlobalShadowColor.rgb * 0.4, 1.0) * saturate(hidden * 2.0) * step(d, 0.06);
                return lerp(chipped, half4(rgb, alpha), inside);
            }
            ENDHLSL
        }
    }
}
