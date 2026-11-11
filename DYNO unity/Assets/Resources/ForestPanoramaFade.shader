Shader "DYNO/ForestPanoramaFade"
{
    Properties
    {
        _MainTex("Panorama", 2D) = "black" {}
        _SkyTex("Ascent sky panorama", 2D) = "black" {}
        _HasSkyPanorama("Use ascent panorama", Float) = 0
        _SkyRotationDegrees("Ascent sky rotation", Float) = 0
        _SkyTint("Ascent sky tint", Color) = (0.5, 0.5, 0.5, 1)
        _SkyExposure("Ascent sky exposure", Float) = 1
        _SkyHorizonDegrees("Sky lower edge above horizon", Range(0, 80)) = 10
        _SkyFeatherDegrees("Sky edge feather", Range(1, 30)) = 10
        _Reveal("Reveal", Range(0, 1)) = 0
        _SkyAscent("Sky ascent",Range(0,1))=0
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
            TEXTURE2D(_SkyTex); SAMPLER(sampler_SkyTex);
            CBUFFER_START(UnityPerMaterial)
                float _Reveal;
                float _RotationDegrees, _SkyAscent;
                float4 _Tint;
                float _Exposure;
                float _HasSkyPanorama, _SkyRotationDegrees, _SkyExposure;
                float4 _SkyTint;
                float _SkyHorizonDegrees, _SkyFeatherDegrees;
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
                // Let the Repeat sampler wrap U. frac() here creates a derivative jump
                // and can select a coarse mip along a visible vertical seam.
                uv.x += _RotationDegrees / 360.0;
                if (_SkyAscent > 0)
                {
                    float bank=sin(uv.x*37.7)*.014+sin(uv.x*69.1)*.007;
                    half3 cloud=half3(.77,.84,.84);
                    half3 sky=lerp(half3(.93,.95,.96),half3(.24,.58,.88),smoothstep(-.12,.38,uv.y-.5+bank));
                    half3 atmosphere=lerp(cloud,sky,smoothstep(.42,1,_SkyAscent));
                    if (_HasSkyPanorama > 0.5)
                    {
                        // Replace the procedural cloud/sky colour only above the horizon.
                        float2 skyUV = input.uv;
                        skyUV.x += _SkyRotationDegrees / 360.0;
                        atmosphere = SAMPLE_TEXTURE2D(_SkyTex, sampler_SkyTex, skyUV).rgb * _SkyTint.rgb * _SkyExposure;
                    }
                    // Equirectangular V=.5 is the horizon, V=1 is the zenith.
                    // Restrict the overlay to the upper sky even at full ascent;
                    // the lower forest panorama must never be replaced by the EXR.
                    float elevationDegrees=(input.uv.y-.5)*180.0;
                    float skyMask=smoothstep(_SkyHorizonDegrees,
                        _SkyHorizonDegrees+max(1.0,_SkyFeatherDegrees),elevationDegrees);
                    float coverage=smoothstep(0,.5,_SkyAscent)*skyMask;
                    return half4(atmosphere,coverage*_Reveal);
                }
                // The non-device entry preview still uses the original forest dissolve.
                half3 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                return half4(color*_Tint.rgb*_Exposure, _Reveal);
            }
            ENDHLSL
        }
    }
}
