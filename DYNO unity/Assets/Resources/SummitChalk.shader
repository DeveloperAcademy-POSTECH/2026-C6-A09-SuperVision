Shader "DYNO/SummitChalk" {
 Properties { _Reveal("Reveal",Range(0,1))=1 }
 SubShader { Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" } Pass {
 Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct A {float4 positionOS:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
 CBUFFER_START(UnityPerMaterial)
 float _Reveal;
 CBUFFER_END
 float Hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
 float Noise(float2 p) {
     float2 cell=floor(p),t=frac(p); t=t*t*(3-2*t);
     return lerp(lerp(Hash(cell),Hash(cell+float2(1,0)),t.x),
                 lerp(Hash(cell+float2(0,1)),Hash(cell+float2(1,1)),t.x),t.y);
 }
 V vert(A i){V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=i.uv;return o;}
 half4 frag(V i):SV_Target {
     float grain=Noise(i.uv*float2(470,28));
     float patches=Noise(i.uv*float2(43,4));
     float edge=1-smoothstep(.12,1,i.uv.y);
     float ends=smoothstep(0,.02,i.uv.x)*(1-smoothstep(.98,1,i.uv.x));
     float alpha=edge*ends*lerp(.4,.95,grain)*lerp(.35,1,patches)*_Reveal;
     return half4(.97*_Reveal,.97*_Reveal,.93*_Reveal,alpha);
 }
 ENDHLSL
 } }
}
