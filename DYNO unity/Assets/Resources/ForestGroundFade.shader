Shader "DYNO/ForestGroundFade"
{
    Properties
    {
        _BaseMap("Ground texture", 2D) = "white" {}
        _Tint("Tint", Color) = (0.78, 0.88, 0.70, 1)
        _Opacity("Opacity", Range(0, 1)) = 0
        _Reveal("Foot-outward reveal", Range(0, 1)) = 0
        _RevealCenter("Reveal center", Vector) = (0.5, 0.5, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-40" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Opacity;
                float _Reveal;
                float4 _RevealCenter;
            CBUFFER_END
            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                half3 colour = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _Tint.rgb;
                // The plane is 120 m square, so this maps to the real user's foot
                // position and expands outward rather than fading in all at once.
                float2 offset = (input.uv - _RevealCenter.xy) * float2(1, 1);
                float radius = lerp(.015, 1.25, _Reveal);
                float mask = 1 - smoothstep(radius - .07, radius + .07, length(offset));
                return half4(colour, _Opacity * mask);
            }
            ENDHLSL
        }
    }
}
