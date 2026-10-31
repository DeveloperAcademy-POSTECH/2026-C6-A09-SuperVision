Shader "DYNO/CliffSurface"
{
 Properties { _BaseColor("Color",Color)=(.4,.45,.38,1) _Opacity("Opacity",Range(0,1))=1 _Reveal("Reveal",Range(0,1))=1 _Unlit("Unlit",Float)=0 _ZWrite("Depth write",Float)=1 _Cull("Cull mode",Float)=0 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite [_ZWrite]
   Cull [_Cull]
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Varyings { float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   CBUFFER_START(UnityPerMaterial)
   float4 _BaseColor; float _Opacity, _Reveal, _Unlit, _ZWrite;
   CBUFFER_END
   Varyings vert(Attributes input) {
    Varyings o; UNITY_SETUP_INSTANCE_ID(input); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS=TransformObjectToHClip(input.positionOS.xyz);o.normalWS=TransformObjectToWorldNormal(input.normalOS);return o;
   }
   half4 frag(Varyings i):SV_Target {
    float shade=lerp(.55+.45*saturate(dot((i.normalWS/max(length(i.normalWS),.0001)),normalize(float3(-.3,.8,-.6)))),1,_Unlit);
    return half4(_BaseColor.rgb*shade*_Reveal,_Opacity);
   }
   ENDHLSL
  }
 }
}
