Shader "DYNO/ForestPanoramaFade"
{
    Properties
    {
        _MainTex("Panorama", 2D) = "black" {}
        _Reveal("Reveal", Range(0, 1)) = 0
        _RotationDegrees("Rotation", Float) = 0
        _Tint("Skybox tint", Color) = (0.5, 0.5, 0.5, 1)
        _Exposure("Skybox exposure", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            // Opaque terrain writes depth first. This guarantees that the panorama's
            // fragment shader does no visible work for the floor-covered portion.
            ZTest LEqual
            ZWrite Off
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Reveal;
                float _RotationDegrees;
                float4 _Tint;
                float _Exposure;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.uv;
                uv.x = frac(uv.x + _RotationDegrees / 360.0);
                // ForestClimbEnvironment passes the authored Skybox/Panoramic tint through
                // unchanged. Keeping this shader to basic Metal-supported operations is
                // important on visionOS.
                half3 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                color *= _Tint.rgb * _Exposure;
                return half4(color, _Reveal);
            }
            ENDHLSL
        }
    }
}
