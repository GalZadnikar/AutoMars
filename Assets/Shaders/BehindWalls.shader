// BEHIND WALLS - the part of a figure that a cliff, a tree or a roof hides is drawn as a soft flat shape, so the player
// is never lost behind the scenery. Only things that stand clearly in front of him count (Ahead, in metres), not his own
// arm or the grass at his feet.
Shader "AutoMars/Behind Walls"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour", Color) = (0.55, 0.9, 1, 0.5)
        _Ahead ("What hides him must be this far in front (m)", Range(0, 4)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest+48" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZTest Greater
            ZWrite Off
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil { Ref 64 ReadMask 64 WriteMask 64 Comp NotEqual Pass Replace }   // every pixel only once
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Ahead;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 w = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(w);
                // same place on the screen, but tested as if it stood a little nearer to the camera
                float4 near = TransformWorldToHClip(w + normalize(GetCameraPositionWS() - w) * _Ahead);
                o.positionCS.z = near.z / near.w * o.positionCS.w;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return _BaseColor; }
            ENDHLSL
        }
    }
}
