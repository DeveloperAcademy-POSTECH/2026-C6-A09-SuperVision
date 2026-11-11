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
        [Toggle] _UseProceduralSky("Draw ascent sky with code", Float) = 1
        _ProceduralHorizon("Procedural horizon", Color) = (0.72, 0.83, 0.92, 1)
        _ProceduralZenith("Procedural upper sky", Color) = (0.12, 0.34, 0.64, 1)
        _ProceduralCloudColor("Procedural clouds", Color) = (0.93, 0.95, 0.98, 1)
        _ProceduralCloudThreshold("Cloud sparsity", Range(0.3, 0.75)) = 0.58
        _LowerSkyFogColor("Lower sky mist", Color) = (0.77, 0.84, 0.84, 1)
        _LowerSkyFogTopDegrees("Mist upper edge relative to horizon", Range(-60, 10)) = 5
        _LowerSkyFogFeatherDegrees("Mist vertical feather", Range(1, 45)) = 20
        _LowerSkyFogOpacity("Lower sky mist opacity", Range(0, 1)) = 0.4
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
                float4 _LowerSkyFogColor;
                float _LowerSkyFogTopDegrees, _LowerSkyCloudSoftness, _LowerSkyFogDensity;
                float _LowerSkyImageColorBlend;
                float _LowerSkyFogFeatherDegrees, _LowerSkyFogOpacity;
                float _UseProceduralSky, _ProceduralCloudThreshold;
                float4 _ProceduralHorizon, _ProceduralZenith, _ProceduralCloudColor;
            CBUFFER_END

            float CloudHash(float3 p)
            {
                p = frac(p * .1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float CloudNoise(float3 p)
            {
                float3 cell = floor(p);
                float3 f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(
                    lerp(lerp(CloudHash(cell), CloudHash(cell+float3(1,0,0)), f.x),
                         lerp(CloudHash(cell+float3(0,1,0)), CloudHash(cell+float3(1,1,0)), f.x), f.y),
                    lerp(lerp(CloudHash(cell+float3(0,0,1)), CloudHash(cell+float3(1,0,1)), f.x),
                         lerp(CloudHash(cell+float3(0,1,1)), CloudHash(cell+float3(1,1,1)), f.x), f.y), f.z);
            }

            half3 ProceduralSky(float3 direction)
            {
                float height = saturate(direction.y);
                half3 color = lerp(_ProceduralHorizon.rgb, _ProceduralZenith.rgb,
                    pow(smoothstep(0,1,height),.55));
                // Sample a direction, not stretched panorama UVs. The fixed field has
                // no seam at the longitude boundary and does not swim with head motion.
                float3 p = direction * float3(8,5,8) + float3(17,31,9);
                float broad = CloudNoise(p);
                float detail = CloudNoise(p*2.03+11);
                float wisps = CloudNoise(p*4.11+23);
                float field = broad*.57 + detail*.29 + wisps*.14;
                float clouds = smoothstep(_ProceduralCloudThreshold,
                    _ProceduralCloudThreshold+.13,field) * smoothstep(.02,.2,height);
                half3 cloudColor = _ProceduralCloudColor.rgb * lerp(.89,1,detail);
                return lerp(color, cloudColor, clouds*.65) * _SkyExposure;
            }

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
                    // Share the ascent's soft cloud colour with the persistent mist.
                    half3 cloud=_LowerSkyFogColor.rgb;
                    half3 sky=lerp(half3(.93,.95,.96),half3(.24,.58,.88),smoothstep(-.12,.38,uv.y-.5+bank));
                    if (_UseProceduralSky > 0.5 || _HasSkyPanorama > 0.5)
                    {
                        // Use the same latitude/longitude convention as the forest,
                        // with an independently adjustable sky rotation and exposure.
                        float2 skyUV = input.uv;
                        skyUV.x += _SkyRotationDegrees / 360.0;
                        // Keep the lower mist for either sky source. The photograph's
                        // distorted lower hemisphere is never used by the procedural sky.
                        // Direction-based variation is periodic at U=0/1 and constant
                        // at the poles, so it introduces no new panorama seam.
                        float longitude = skyUV.x * TWO_PI;
                        float latitude = (skyUV.y - .5) * PI;
                        float3 direction = float3(cos(latitude)*cos(longitude),
                            sin(latitude), cos(latitude)*sin(longitude));
                        half3 horizonColor;
                        if (_UseProceduralSky > 0.5)
                        {
                            sky = ProceduralSky(direction);
                            horizonColor = _ProceduralHorizon.rgb * _SkyExposure;
                        }
                        else
                        {
                            sky = SAMPLE_TEXTURE2D(_SkyTex,sampler_SkyTex,skyUV).rgb * _SkyTint.rgb * _SkyExposure;
                            horizonColor = .5 * (
                                SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,float2(.25,.56),4).rgb +
                                SAMPLE_TEXTURE2D_LOD(_SkyTex,sampler_SkyTex,float2(.75,.56),4).rgb)
                                * _SkyTint.rgb * _SkyExposure;
                        }
                        float softCloud = .5 + .25 * sin(dot(direction,float3(5,3,7)))
                            + .25 * sin(dot(direction,float3(-9,5,4)));
                        // Cloud variation may lower the edge, never exceed the configured +5 degrees.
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
                        cloud = lerp(cloud,mistBase,smoothstep(0,.5,_SkyAscent));
                        sky = lerp(sky, mistColor, mist);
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
