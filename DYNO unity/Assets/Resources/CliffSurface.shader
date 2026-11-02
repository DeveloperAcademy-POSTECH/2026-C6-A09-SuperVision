Shader "DYNO/CliffSurface"
{
 Properties {
  _BaseColor("Color",Color)=(.94,.96,.94,1)
  _BaseMap("Rock albedo",2D)="white" {}
  _NormalMap("Rock normal (OpenGL)",2D)="bump" {}
  _TextureTiling("Texture tiling (metres)",Range(.05,8))=.75
  _TextureBlendSharpness("Projection blend sharpness",Range(1,16))=6
  _NormalStrength("Normal strength",Range(0,1))=.32
  _Opacity("Opacity",Range(0,1))=1 _Reveal("Reveal",Range(0,1))=1 _Unlit("Unlit",Float)=0 _ZWrite("Depth write",Float)=1 _Cull("Cull mode",Float)=0
 }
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
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
   struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Varyings { float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; float3 positionWS:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
   CBUFFER_START(UnityPerMaterial)
   float4 _BaseColor; float _Opacity, _Reveal, _Unlit, _ZWrite;
   float _TextureTiling, _TextureBlendSharpness, _NormalStrength;
   CBUFFER_END
   Varyings vert(Attributes input) {
    Varyings o; UNITY_SETUP_INSTANCE_ID(input); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    VertexPositionInputs positionInputs=GetVertexPositionInputs(input.positionOS.xyz);
    o.positionCS=positionInputs.positionCS;o.positionWS=positionInputs.positionWS;o.normalWS=TransformObjectToWorldNormal(input.normalOS);return o;
   }
   float3 TriplanarWeights(float3 normalWS) {
    float3 weights=pow(abs(normalWS),_TextureBlendSharpness);
    return weights/max(dot(weights,1.0),.0001);
   }
   float4 SampleTriplanar(TEXTURE2D_PARAM(textureName,samplerName),float3 positionWS,float3 weights) {
    float2 uvX=positionWS.zy*_TextureTiling;
    float2 uvY=positionWS.xz*_TextureTiling;
    float2 uvZ=positionWS.xy*_TextureTiling;
    return SAMPLE_TEXTURE2D(textureName,samplerName,uvX)*weights.x+
           SAMPLE_TEXTURE2D(textureName,samplerName,uvY)*weights.y+
           SAMPLE_TEXTURE2D(textureName,samplerName,uvZ)*weights.z;
   }
   float3 SampleTriplanarNormal(float3 positionWS,float3 geometricNormal,float3 weights) {
    float2 uvX=positionWS.zy*_TextureTiling;
    float2 uvY=positionWS.xz*_TextureTiling;
    float2 uvZ=positionWS.xy*_TextureTiling;
    float3 tangentX=UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uvX));
    float3 tangentY=UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uvY));
    float3 tangentZ=UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uvZ));
    float signX=geometricNormal.x<0?-1:1,signY=geometricNormal.y<0?-1:1,signZ=geometricNormal.z<0?-1:1;
    float3 normalX=float3(signX*tangentX.z,tangentX.x,signX*tangentX.y);
    float3 normalY=float3(tangentY.x,signY*tangentY.z,-signY*tangentY.y);
    float3 normalZ=float3(tangentZ.x,signZ*tangentZ.y,signZ*tangentZ.z);
    return normalize(normalX*weights.x+normalY*weights.y+normalZ*weights.z);
   }
   half4 frag(Varyings i):SV_Target {
    float3 geometricNormal=normalize(i.normalWS);
    float3 weights=TriplanarWeights(geometricNormal);
    float3 normalWS=normalize(lerp(geometricNormal,SampleTriplanarNormal(i.positionWS,geometricNormal,weights),_NormalStrength));
    float3 albedo=SampleTriplanar(TEXTURE2D_ARGS(_BaseMap,sampler_BaseMap),i.positionWS,weights).rgb*_BaseColor.rgb;
    float3 lightDirection=normalize(float3(-.3,.8,-.6));
    // A high ambient floor preserves readable plaster detail in inward-facing cliff facets.
    float diffuse=.70+.30*saturate(dot(normalWS,lightDirection));
    float shade=lerp(diffuse,1,_Unlit);
    return half4(albedo*shade*_Reveal,_Opacity);
   }
   ENDHLSL
  }
 }
}
