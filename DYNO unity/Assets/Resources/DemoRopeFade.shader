Shader "DYNO/DemoRopeFade"
{
    Properties {
        _MainTex ("Rope texture", 2D) = "white" {}
        _Color ("Rope color", Color) = (1,1,1,1)
        _Opacity ("Reveal", Range(0,1)) = 0
        _ZWrite ("Depth write", Float) = 0
        _RopeContact ("Local rope shading",Vector) = (0,0,0,0)
        _LeftTouch ("Left contact and time", Vector) = (0,0,0,-100)
        _RightTouch ("Right contact and time", Vector) = (0,0,0,-100)
    }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float4 position:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 position:SV_POSITION; float2 uv:TEXCOORD0; float shade:TEXCOORD1; float3 relativeWS:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _Color, _MainTex_ST, _LeftTouch, _RightTouch, _RopeContact;
            float _Opacity, _ZWrite;
            CBUFFER_END
            Output vert(Input i) {
                Output o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position=TransformObjectToHClip(i.position.xyz);
                o.relativeWS=mul((float3x3)unity_ObjectToWorld,i.position.xyz);
                o.uv=TRANSFORM_TEX(i.uv,_MainTex);
                o.shade=.55+.45*saturate(dot(TransformObjectToWorldNormal(i.normal),normalize(float3(-.3,.8,-.6))));
                return o;
            }
            float touchLight(float3 position,float4 contact) {
                float age=saturate((_Time.y-contact.w)/.26);
                float radius=lerp(.018,.050,age);
                return (1-age)*(1-smoothstep(.0,radius,distance(position,contact.xyz)));
            }
            half4 frag(Output i):SV_Target {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                float pulse=max(touchLight(i.relativeWS,_LeftTouch),touchLight(i.relativeWS,_RightTouch));
                // Only brown rope fibres receive the soft local shadow, never the green steps.
                float fibre=(1-smoothstep(.02,.12,tex.g*_Color.g-tex.r*_Color.r));
                float shade=1-.22*fibre*_RopeContact.w*(1-smoothstep(.012,.055,distance(i.relativeWS,_RopeContact.xyz)));
                return half4(lerp(tex.rgb*_Color.rgb*i.shade*shade,float3(.96,.94,.87),pulse*.88),tex.a*_Opacity);
            }
            ENDHLSL
        }
    }
}
