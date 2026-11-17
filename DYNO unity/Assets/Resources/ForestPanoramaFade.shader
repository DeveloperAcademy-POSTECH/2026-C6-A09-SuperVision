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
        _LowerSkyFogColor("Lower sky mist", Color) = (0.77, 0.84, 0.84, 1)
        _LowerSkyFogTopDegrees("Mist upper edge relative to horizon", Range(-60, 10)) = 10
        _LowerSkyFogFeatherDegrees("Mist vertical feather", Range(1, 45)) = 20
        _LowerSkyFogOpacity("Lower sky mist opacity", Range(0, 1)) = 0.45
        _LowerSkyFogDensity("Lower sky mist density", Range(1, 2)) = 1.15
        _LowerSkyImageColorBlend("Match mist to sky image", Range(0, 1)) = 0.85
        _LowerSkyCloudSoftness("Soft cloud variation", Range(0, 1)) = 0.35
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
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"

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
                float4 _SkyTex_HDR;
                float4 _LowerSkyFogColor;
                float _LowerSkyFogTopDegrees, _LowerSkyCloudSoftness, _LowerSkyFogDensity;
                float _LowerSkyImageColorBlend, _LowerSkyFogFeatherDegrees, _LowerSkyFogOpacity;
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
                    if (_HasSkyPanorama > 0.5)
                    {
                        // Skybox/Panoramic's longitude runs in the opposite direction
                        // to the reveal sphere's authored U coordinates.
                        float2 skyUV = float2(1.0 - input.uv.x, input.uv.y);
                        skyUV.x += _SkyRotationDegrees / 360.0;
                        // Match Skybox/Panoramic's colour-space compensation as
                        // well as its HDR decoding. Plain RGB sampling drops RGBM
                        // alpha and treats the neutral 0.5 tint as a darkening filter.
                        #if defined(UNITY_COLORSPACE_GAMMA)
                            half3 skyTint = _SkyTint.rgb * 2.0;
                        #else
                            half3 skyTint = _SkyTint.rgb * 4.59479380;
                        #endif
                        sky = DecodeHDREnvironment(SAMPLE_TEXTURE2D(_SkyTex, sampler_SkyTex, skyUV), _SkyTex_HDR)
                            * skyTint * _SkyExposure;
                        // This optional lower mist does not replace the source sky.
                        // Zero opacity bypasses it entirely.
                        if (_LowerSkyFogOpacity > 0)
                        {
                            float longitude = skyUV.x * TWO_PI;
                            float latitude = (skyUV.y - .5) * PI;
                            float3 direction = float3(cos(latitude)*cos(longitude),
                                sin(latitude), cos(latitude)*sin(longitude));
                            half3 horizonColor = .5 * (
                                DecodeHDREnvironment(SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,float2(.25,.56),4), _SkyTex_HDR) +
                                DecodeHDREnvironment(SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,float2(.75,.56),4), _SkyTex_HDR))
                                * skyTint * _SkyExposure;
                            float softCloud = .5 + .25 * sin(dot(direction,float3(5,3,7)))
                                + .25 * sin(dot(direction,float3(-9,5,4)));
                            // Cloud variation may lower the edge, never exceed its configured angle.
                            float mistTop = _LowerSkyFogTopDegrees - softCloud * 6 * _LowerSkyCloudSoftness;
                            float elevationDegrees = (skyUV.y - .5) * 180;
                            float mist = 1 - smoothstep(mistTop - max(1,_LowerSkyFogFeatherDegrees),
                                mistTop, elevationDegrees);
                            // Cap the lower layer at the configured mist opacity.
                            // Only the persistent lower layer changes; ascent fog stays intact.
                            mist = saturate(mist * _LowerSkyFogDensity) * _LowerSkyFogOpacity;
                            half luminance = dot(horizonColor,half3(.2126,.7152,.0722));
                            // Borrow the selected sky's hue without making the original ascent
                            // mist as dark as the selected sky's horizon.
                            half fogLuminance = dot(_LowerSkyFogColor.rgb,half3(.2126,.7152,.0722));
                            half3 matchedHorizon = horizonColor * (fogLuminance / max(.001,luminance));
                            matchedHorizon = lerp(fogLuminance.xxx,matchedHorizon,.35);
                            half3 mistBase = lerp(_LowerSkyFogColor.rgb,
                                matchedHorizon,_LowerSkyImageColorBlend);
                            half3 mistColor = mistBase *
                                (1 + (softCloud - .5) * .12 * _LowerSkyCloudSoftness);
                            sky = lerp(sky, mistColor, mist);
                        }
                    }
                    float coverage=smoothstep(0,.5,_SkyAscent);
                    return half4(lerp(cloud,sky,smoothstep(.42,1,_SkyAscent)),coverage*_Reveal);
                }
                // The non-device entry preview still uses the original forest dissolve.
                half3 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                return half4(color*_Tint.rgb*_Exposure, _Reveal);
            }
            ENDHLSL
        }
    }
}
