Shader "DYNO/GameplayDim"
{
    Properties { _Opacity ("Opacity", Range(0, 1)) = 0 _Color ("Color", Color) = (0, 0, 0, 1) }
    SubShader {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" }
        Pass {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes input) {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }
            float _Opacity; float4 _Color;
            half4 frag(Varyings input) : SV_Target { return half4(_Color.rgb, _Opacity); }
            ENDHLSL
        }
    }
}
