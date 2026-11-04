Shader "DYNO/GroundSurface"
{
 Properties {
  _BaseColor("Earth color",Color)=(.48,.43,.34,1)
  _BaseMap("Ground grain",2D)="white" {}
  _TextureTiling("Grain tiling",Float)=2.4
  _TextureContrast("Grain contrast",Range(0,1))=.28
  _Opacity("Opacity",Range(0,1))=1
  _Reveal("Reveal",Range(0,1))=1
  _ZWrite("Depth write",Float)=1
 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "DisableBatching"="True" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite [_ZWrite]
   Cull Back
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;float4 color:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct Varyings {float4 positionCS:SV_POSITION;float3 normalWS:TEXCOORD0;float2 groundXZ:TEXCOORD1;float4 color:COLOR;UNITY_VERTEX_OUTPUT_STEREO};
   TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
   CBUFFER_START(UnityPerMaterial)
   float4 _BaseColor;float _TextureTiling,_TextureContrast,_Opacity,_Reveal,_ZWrite;
   CBUFFER_END
   Varyings vert(Attributes input) {
    Varyings o;UNITY_SETUP_INSTANCE_ID(input);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS=TransformObjectToHClip(input.positionOS.xyz);
    o.normalWS=TransformObjectToWorldNormal(input.normalOS);
    o.groundXZ=input.positionOS.xz;o.color=input.color;return o;
   }
   half4 frag(Varyings i):SV_Target {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float2 uv=i.groundXZ*_TextureTiling;
    float3 fine=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
    float3 broad=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,float2(-uv.y,uv.x)*.173+float2(.31,.67)).rgb;
    float grain=dot(lerp(fine,broad,.25),float3(.2126,.7152,.0722));
    float shade=.78+.22*saturate(dot(normalize(i.normalWS),normalize(float3(-.3,.8,-.6))));
    return half4(_BaseColor.rgb*lerp(1,grain*2,_TextureContrast)*i.color.rgb*shade*_Reveal,_Opacity);
   }
   ENDHLSL
  }
 }
}
