Shader "SuperVision/Climbing/Hold Chalk Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0,2)) = 1
        [NoScaleOffset] _ParallaxMap("Bump Height", 2D) = "gray" {}
        _Parallax("Bump Height Scale", Range(0,0.02)) = 0.006
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.35
        [NoScaleOffset] _ChalkMask("Chalk Contact Mask", 2D) = "black" {}
        _ChalkColor("Chalk Color", Color) = (0.96,0.94,0.88,1)
        _ChalkStrength("Chalk Strength", Range(0,1)) = 0
        _ChalkCenterWS("Chalk Center (World)", Vector) = (0,0,0,0)
        _ChalkTangentWS("Chalk Tangent (World)", Vector) = (1,0,0,0)
        _ChalkBitangentWS("Chalk Bitangent (World)", Vector) = (0,1,0,0)
        _ChalkNormalWS("Chalk Normal (World)", Vector) = (0,0,1,0)
        _ChalkSize("Chalk Size", Vector) = (0.06,0.06,0,0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma multi_compile_instancing
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                half _Parallax;
                half _Metallic;
                half _Smoothness;
                half4 _ChalkColor;
                half _ChalkStrength;
                float4 _ChalkCenterWS;
                float4 _ChalkTangentWS;
                float4 _ChalkBitangentWS;
                float4 _ChalkNormalWS;
                float4 _ChalkSize;
            CBUFFER_END

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);
            TEXTURE2D(_ParallaxMap);
            SAMPLER(sampler_ParallaxMap);
            TEXTURE2D(_ChalkMask);
            SAMPLER(sampler_ChalkMask);

            struct Attributes
            {
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                UNITY_VERTEX_OUTPUT_STEREO
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 tangentWS : TEXCOORD2;
                half3 bitangentWS : TEXCOORD3;
                float2 uv : TEXCOORD4;
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.normalWS = normalInputs.normalWS;
                output.tangentWS = normalInputs.tangentWS;
                output.bitangentWS = normalInputs.bitangentWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 viewWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                half3 viewTS = half3(dot(viewWS, input.tangentWS), dot(viewWS, input.bitangentWS), dot(viewWS, input.normalWS));
                half height = SAMPLE_TEXTURE2D(_ParallaxMap, sampler_ParallaxMap, input.uv).r;
                float2 surfaceUv = input.uv + (height - 0.5h) * _Parallax * viewTS.xy / max(abs(viewTS.z), 0.2h);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, surfaceUv), _BumpScale);
                half3 surfaceNormal = normalize(
                    input.tangentWS * normalTS.x +
                    input.bitangentWS * normalTS.y +
                    input.normalWS * normalTS.z);
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, surfaceUv) * _BaseColor;

                // Project the powder only onto nearby surface pixels. Unlike an
                // overlay mesh, this can never render beyond the hold silhouette.
                float3 relative = input.positionWS - _ChalkCenterWS.xyz;
                float2 chalkUv = float2(
                    dot(relative, normalize(_ChalkTangentWS.xyz)) / max(_ChalkSize.x, 0.0001) + 0.5,
                    dot(relative, normalize(_ChalkBitangentWS.xyz)) / max(_ChalkSize.y, 0.0001) + 0.5);
                float inside = step(0.0, chalkUv.x) * step(chalkUv.x, 1.0) *
                               step(0.0, chalkUv.y) * step(chalkUv.y, 1.0);
                half chalkMask = SAMPLE_TEXTURE2D(_ChalkMask, sampler_ChalkMask, chalkUv).a * inside;
                half surfaceFacing = saturate(dot(surfaceNormal, normalize(_ChalkNormalWS.xyz)) * 3.0h - 2.0h);
                chalkMask *= surfaceFacing * _ChalkStrength;

                half3 albedo = lerp(baseSample.rgb, _ChalkColor.rgb, chalkMask);
                Light mainLight = GetMainLight();
                half diffuse = saturate(dot(surfaceNormal, mainLight.direction));
                half3 ambient = SampleSH(surfaceNormal);
                half3 lighting = ambient + mainLight.color * (diffuse * mainLight.shadowAttenuation);
                return half4(albedo * lighting, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
