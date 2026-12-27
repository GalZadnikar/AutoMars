// GROUND GLOW - a soft pool of light on the ground (under crystals). The mesh follows the ground and carries the light in
// its vertex colours (alpha 1 in the middle, 0 at the edge); it breathes slowly. No texture, one cheap pass.
Shader "AutoMars/Ground Glow"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour", Color) = (0.1, 0.9, 0.85, 1)
        _Strength ("Strength", Range(0, 2)) = 0.55
        _Breathe ("Breathing", Range(0, 0.6)) = 0.18
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Strength, _Breathe;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half3 light : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 w = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(w);
                float3 at = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                half breathe = 1.0 + _Breathe * sin(_Time.y * 1.9 + dot(at.xz, float2(1.7, 2.3)));
                o.light = _BaseColor.rgb * (v.color.a * v.color.a * _Strength * breathe);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(i.light, 0); }
            ENDHLSL
        }
    }
}
