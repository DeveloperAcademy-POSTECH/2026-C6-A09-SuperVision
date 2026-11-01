Shader "DYNO/MountainBackdrop"
{
 Properties { _Reveal("Reveal",Range(0,1))=1 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Background" }
  Pass {
   Cull Off
   ZWrite On
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Attributes { float4 positionOS:POSITION; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Varyings { float4 positionCS:SV_POSITION; float4 color:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
   CBUFFER_START(UnityPerMaterial)
   float _Reveal;
   CBUFFER_END
   Varyings vert(Attributes input) {
    Varyings o; UNITY_SETUP_INSTANCE_ID(input); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS=TransformObjectToHClip(input.positionOS.xyz);o.color=input.color;return o;
   }
   half4 frag(Varyings i):SV_Target { return half4(i.color.rgb*_Reveal,1); }
   ENDHLSL
  }
 }
}
