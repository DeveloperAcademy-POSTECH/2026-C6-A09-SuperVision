Shader "DYNO/JumpCharge" {
 Properties { _Charge("Hold seconds",Float)=0 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass {
   Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct A {float4 pos:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO};
   float _Charge;
   V vert(A i){ V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.pos=TransformObjectToHClip(i.pos.xyz);o.uv=i.uv;return o; }
   half4 frag(V i):SV_Target {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float2 p=i.uv-.5; float r=length(p);
    float angle=frac(atan2(p.x,p.y)/6.2831853+1.0/6.0)*3;
    float segment=floor(angle), sweep=frac(angle);
    float aa=max(.002,fwidth(r));
    float ring=smoothstep(.17-aa,.17+aa,r)*(1-smoothstep(.32-aa,.32+aa,r));
    ring*=smoothstep(.012,.025,sweep)*(1-smoothstep(.975,.988,sweep));
    float progress=saturate((_Charge-segment*.5)/.4);
    float lit=1-smoothstep(progress-.008,progress+.008,sweep);
    float3 col=_Charge>=1.4?float3(.16,1,.36):_Charge>=.9?float3(1,.8,.05):float3(1,.12,.08);
    float pulse=0;
    if(_Charge>=1.4 && r>.324){
      float t=frac((_Charge-1.4)*.9-(r-.33)/.18);
      pulse=(1-smoothstep(.01,.12,min(t,1-t)))*saturate((.49-r)/.15);
    }
    return half4(lerp(float3(.26,.28,.29),col,max(lit,step(.324,r))),max(ring*lerp(.65,1,lit),pulse));
   }
   ENDHLSL
  }
 }
}
