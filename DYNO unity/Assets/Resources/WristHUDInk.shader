Shader "DYNO/WristHUDInk" {
 Properties {
  [PerRendererData] _MainTex("Glyph alpha", 2D) = "white" {}
  _InkBrightness("White ink brightness", Float) = 4
 }
 SubShader {
  Tags { "Queue"="Overlay+1" "RenderType"="Transparent" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   ZTest Always
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct V { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half alpha:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   float _InkBrightness;
   V vert(A i) {
    V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS=TransformObjectToHClip(i.positionOS.xyz); o.uv=i.uv; o.alpha=i.color.a; return o;
   }
   half4 frag(V i):SV_Target {
    return half4(_InkBrightness.xxx, SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).a*i.alpha);
   }
   ENDHLSL
  }
 }
}
