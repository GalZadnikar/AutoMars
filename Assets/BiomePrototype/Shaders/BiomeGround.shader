// BIOME PROTOTYPE - ground / rock / cliff shader for LowPolyGround.
// Two small mask textures over the map (baked by BiomeMap from BiomeZones) hold the weights of up to 8 biomes:
//   biome 0 = everything not covered, biomes 1..3 = mask RGB, biomes 4..7 = mask 2 RGBA. Mask A = painted paths.
// Borders are sharpened per pixel (smooth, curvy edges at any mesh resolution).
// Inside a biome every triangle gets its own tone between Colour A and Colour B (hash of the normal),
// which keeps the low-poly patchwork look. Lighting = URP's standard PBR (same as the Lit material it replaces).
// Rock Mode: 0 = ground, 1 = loose rocks, 2 = cliff blocks (flat tops light, sides dark).
Shader "BiomePrototype/BiomeGround"
{
    Properties
    {
        _RockMode ("Mode: 0 ground, 1 rocks, 2 cliff blocks", Float) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.05
        _EdgeSoftness ("Edge Softness", Range(0.01, 0.5)) = 0.12
        [NoScaleOffset] _BiomeMask ("Biome Mask (set by BiomeMap)", 2D) = "black" {}
        [NoScaleOffset] _BiomeMask2 ("Biome Mask 2 (set by BiomeMap)", 2D) = "black" {}
        _PathTint ("Path Tint (rgb) and amount (a)", Color) = (1, 0.95, 0.85, 0.45)
        _PathEdge ("Path Edge Line", Range(0, 0.5)) = 0.12
        _BiomeArea ("Biome Area (origin xz, 1/size xz)", Vector) = (-40, -40, 0.0125, 0.0125)

        _B0A ("Biome 0 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B0B ("Biome 0 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B0R ("Biome 0 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B0C ("Biome 0 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B0T ("Biome 0 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
        _B1A ("Biome 1 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B1B ("Biome 1 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B1R ("Biome 1 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B1C ("Biome 1 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B1T ("Biome 1 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
        _B2A ("Biome 2 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B2B ("Biome 2 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B2R ("Biome 2 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B2C ("Biome 2 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B2T ("Biome 2 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
        _B3A ("Biome 3 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B3B ("Biome 3 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B3R ("Biome 3 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B3C ("Biome 3 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B3T ("Biome 3 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
        _B4A ("Biome 4 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B4B ("Biome 4 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B4R ("Biome 4 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B4C ("Biome 4 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B4T ("Biome 4 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
        _B5A ("Biome 5 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B5B ("Biome 5 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B5R ("Biome 5 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B5C ("Biome 5 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B5T ("Biome 5 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
        _B6A ("Biome 6 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B6B ("Biome 6 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B6R ("Biome 6 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B6C ("Biome 6 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B6T ("Biome 6 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
        _B7A ("Biome 7 Colour A", Color) = (0.8, 0.52, 0.33, 1)
        _B7B ("Biome 7 Colour B", Color) = (0.76, 0.48, 0.3, 1)
        _B7R ("Biome 7 Rock", Color) = (0.55, 0.34, 0.21, 1)
        _B7C ("Biome 7 Cliff Side", Color) = (0.66, 0.40, 0.33, 1)
        _B7T ("Biome 7 Cliff Top", Color) = (0.97, 0.86, 0.74, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BiomeMask); SAMPLER(sampler_BiomeMask);
        TEXTURE2D(_BiomeMask2); SAMPLER(sampler_BiomeMask2);

        CBUFFER_START(UnityPerMaterial)
            float4 _BiomeArea;
            half4 _PathTint;
            half4 _B0A, _B0B, _B0R, _B0C, _B0T, _B1A, _B1B, _B1R, _B1C, _B1T, _B2A, _B2B, _B2R, _B2C, _B2T, _B3A, _B3B, _B3R, _B3C, _B3T, _B4A, _B4B, _B4R, _B4C, _B4T, _B5A, _B5B, _B5R, _B5C, _B5T, _B6A, _B6B, _B6R, _B6C, _B6T, _B7A, _B7B, _B7R, _B7C, _B7T;
            half _RockMode, _Smoothness, _EdgeSoftness, _PathEdge;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
        };

        // stable random 0..1 per flat-shaded triangle (all 3 vertices share the same normal)
        half TriangleHash(float3 n)
        {
            float3 q = round(n * 512.0);
            return (half)frac(sin(dot(q, float3(12.9898, 78.233, 37.719))) * 43758.5453);
        }

        half3 BiomeColour(float3 positionWS, float3 normalWS)
        {
            float2 uv = (positionWS.xz - _BiomeArea.xy) * _BiomeArea.zw;
            half4 m1 = SAMPLE_TEXTURE2D(_BiomeMask, sampler_BiomeMask, uv);
            half4 m2 = SAMPLE_TEXTURE2D(_BiomeMask2, sampler_BiomeMask2, uv);
            half4 wa = half4(saturate(1.0h - m1.r - m1.g - m1.b - m2.r - m2.g - m2.b - m2.a), m1.rgb);
            half4 wb = m2;
            // sharpen the borders: the strongest biome wins, the others only show within a thin band of it
            half top = max(max(max(wa.x, wa.y), max(wa.z, wa.w)), max(max(wb.x, wb.y), max(wb.z, wb.w)));
            half band = max(2.0h * _EdgeSoftness, 0.004h);
            wa = saturate((wa - (top - band)) / band);
            wb = saturate((wb - (top - band)) / band);
            wa = wa * wa * (3.0h - 2.0h * wa);
            wb = wb * wb * (3.0h - 2.0h * wb);
            half sum = wa.x + wa.y + wa.z + wa.w + wb.x + wb.y + wb.z + wb.w;
            wa /= sum; wb /= sum;

            half h = TriangleHash(normalWS);
            if (_RockMode > 1.5h)
            {
                // cliff blocks: flat tops light, sides dark with a tone per face
                half3 side = _B0C.rgb * wa.x + _B1C.rgb * wa.y + _B2C.rgb * wa.z + _B3C.rgb * wa.w + _B4C.rgb * wb.x + _B5C.rgb * wb.y + _B6C.rgb * wb.z + _B7C.rgb * wb.w;
                half3 cap = _B0T.rgb * wa.x + _B1T.rgb * wa.y + _B2T.rgb * wa.z + _B3T.rgb * wa.w + _B4T.rgb * wb.x + _B5T.rgb * wb.y + _B6T.rgb * wb.z + _B7T.rgb * wb.w;
                half isTop = smoothstep(0.35h, 0.85h, normalWS.y);   // the bevel around the top lands in between
                return lerp(side * lerp(0.84h, 1.06h, h), cap * lerp(0.97h, 1.03h, h), isTop);
            }
            if (_RockMode > 0.5h)
            {
                half3 rock = _B0R.rgb * wa.x + _B1R.rgb * wa.y + _B2R.rgb * wa.z + _B3R.rgb * wa.w + _B4R.rgb * wb.x + _B5R.rgb * wb.y + _B6R.rgb * wb.z + _B7R.rgb * wb.w;
                return rock * lerp(0.88h, 1.08h, h);
            }

            // painted paths: lighter, one calm tone, a thin darker line along the edge
            half path = smoothstep(0.5h - _EdgeSoftness, 0.5h + _EdgeSoftness, m1.a);
            h = lerp(h, 0.5h, path);
            half3 c = lerp(_B0A.rgb, _B0B.rgb, h) * wa.x + lerp(_B1A.rgb, _B1B.rgb, h) * wa.y + lerp(_B2A.rgb, _B2B.rgb, h) * wa.z + lerp(_B3A.rgb, _B3B.rgb, h) * wa.w + lerp(_B4A.rgb, _B4B.rgb, h) * wb.x + lerp(_B5A.rgb, _B5B.rgb, h) * wb.y + lerp(_B6A.rgb, _B6B.rgb, h) * wb.z + lerp(_B7A.rgb, _B7B.rgb, h) * wb.w;
            c = lerp(c, lerp(c, _PathTint.rgb, _PathTint.a), path);
            c *= 1.0h - _PathEdge * 4.0h * path * (1.0h - path);
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   fogFactor  : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fogFactor;
                inputData.bakedGI = SampleSH(n);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = BiomeColour(i.positionWS, i.normalWS);
                s.metallic = 0;
                s.smoothness = _Smoothness;
                s.occlusion = 1;
                s.alpha = 1;
                s.normalTS = half3(0, 0, 1);

                half4 c = UniversalFragmentPBR(inputData, s);
                c.rgb = MixFog(c.rgb, inputData.fogCoord);
                c.a = 1;
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;

            float4 vert(Attributes v) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
