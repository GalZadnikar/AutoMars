// GRASS - blades of a GrassPatch: they sway in the wind and bend away from the player.
// Vertex colour: rgb = the blade's colour, a = how much it moves (0 at the ground, 1 at the tip).
Shader "AutoMars/Grass"
{
    Properties
    {
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shade", Color) = (0.5, 0.55, 0.72, 1)
        _Wind ("Wind (m)", Range(0, 0.5)) = 0.1
        _WindSpeed ("Wind Speed", Range(0, 6)) = 1.7
        _Bend ("Bend Away (m)", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _ShadeColor;
            half _Wind, _WindSpeed, _Bend;
        CBUFFER_END
        float4 _GrassFeet;   // xyz = the player's feet, w = radius (0 = nobody)

        struct Attributes
        {
            float4 positionOS : POSITION;
            half4  color      : COLOR;
        };

        float3 Sway(float3 p, half k)
        {
            float t = _Time.y * _WindSpeed;
            float gust = sin(t * 0.6 + p.x * 0.16 + p.z * 0.11) * 0.5 + 0.7;
            float2 w = float2(sin(t + p.x * 0.55 + p.z * 0.3), cos(t * 0.83 + p.z * 0.6 + p.x * 0.2));
            p.xz += w * (_Wind * gust * k);
            if (_GrassFeet.w > 0.01)
            {
                float2 d = p.xz - _GrassFeet.xz;
                float m = length(d) + 0.001;
                float push = saturate(1.0 - m / _GrassFeet.w);
                p.xz += d / m * (push * _Bend * k);
                p.y -= push * _Bend * 0.55 * k;
            }
            return p;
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
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half   fogFactor  : TEXCOORD1;
                half4  color      : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = Sway(TransformObjectToWorld(v.positionOS.xyz), v.color.a);
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half lit = lerp(0.35h, 1.0h, l.shadowAttenuation) * lerp(0.72h, 1.0h, i.color.a);
                half3 col = i.color.rgb * _BaseColor.rgb * lerp(_ShadeColor.rgb, lerp(half3(1, 1, 1), l.color, 0.4h), lit);
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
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
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformWorldToHClip(Sway(TransformObjectToWorld(v.positionOS.xyz), v.color.a)); return o; }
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
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformWorldToHClip(Sway(TransformObjectToWorld(v.positionOS.xyz), v.color.a)); return o; }
            half4 frag(Varyings i) : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
