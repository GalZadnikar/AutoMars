// CRYSTAL - glowing low-poly crystals: dark at the foot, bright at the tip, every facet its own brightness, a light
// edge, and every few seconds a glint runs over them ("take me!"). One pass and no textures, so it is cheap on phones.
// Vertex colour (CrystalMesh makes it): r = how far up the crystal (0 foot, 1 tip), g = brightness of the facet.
Shader "AutoMars/Crystal"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour", Color) = (0.10, 0.85, 0.80, 1)
        _FootColor ("Colour at the foot", Color) = (0.02, 0.30, 0.45, 1)
        _TipColor ("Colour at the tip", Color) = (0.80, 1.00, 0.95, 1)
        _Glow ("Glows by itself", Range(0, 2)) = 0.42
        _Rim ("Light edge", Range(0, 2)) = 0.6
        _Glint ("Glint", Range(0, 3)) = 1.1
        _GlintEvery ("Seconds between glints", Range(1, 12)) = 3.6
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _FootColor, _TipColor;
            half _Glow, _Rim, _Glint, _GlintEvery;
        CBUFFER_END
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            half4  color      : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4  data       : TEXCOORD2;   // x fog, y glint band, z height, w facet
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                // the glint runs from the lower left to the upper right; every rock has its own moment
                float3 at = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                float t = frac(_Time.y / _GlintEvery + frac(dot(at.xz, float2(0.371, 0.719)))) * _GlintEvery;
                float along = dot(p.positionWS - at, normalize(float3(0.8, 0.7, 0.25)));
                o.data = half4(ComputeFogFactor(p.positionCS.z), along - (t * 5.0 - 1.6), v.color.r, v.color.g);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half h = i.data.z;
                half3 paint = lerp(_FootColor.rgb, _BaseColor.rgb, smoothstep(0.0h, 0.5h, h));
                paint = lerp(paint, _TipColor.rgb, smoothstep(0.55h, 1.05h, h) * 0.7h);
                paint *= 0.5h + 0.8h * i.data.w;

                float3 n = normalize(i.normalWS);
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half lit = (dot(n, l.direction) * 0.5h + 0.5h) * lerp(0.65h, 1.0h, l.shadowAttenuation);
                half3 col = paint * (lerp(0.38h, 0.85h, lit) * lerp(half3(1, 1, 1), l.color, 0.4h) + _Glow);

                half rim = pow(1.0h - saturate(dot(n, v)), 2.5h);
                col += _TipColor.rgb * rim * _Rim * (0.35h + 0.65h * h);
                half spec = pow(saturate(dot(n, normalize(l.direction + v))), 48.0h) * l.shadowAttenuation;
                col += spec * 0.7h;
                half band = 1.0h - saturate(abs(i.data.y) * 4.5h);
                col += _TipColor.rgb * band * band * _Glint;

                col = MixFog(col, i.data.x);
                return half4(col, 1);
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
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = positionCS;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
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
            #pragma multi_compile_instancing
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half frag(Varyings i) : SV_Target { return i.positionCS.z; }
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
            #pragma multi_compile_instancing
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
