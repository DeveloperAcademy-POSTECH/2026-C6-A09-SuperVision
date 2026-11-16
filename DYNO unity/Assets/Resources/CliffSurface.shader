Shader "DYNO/CliffSurface"
{
 Properties {
  _BaseColor("Color",Color)=(.94,.96,.94,1)
  _BaseMap("Rock albedo",2D)="white" {}
  _NormalMap("Rock normal (OpenGL)",2D)="bump" {}
  _TextureTiling("Texture tiling (metres)",Range(.05,8))=.75
  _TextureBlendSharpness("Projection blend sharpness",Range(1,16))=6
  _NormalStrength("Normal strength",Range(0,1))=.32
  _IntroGroundY("Intro ground clipping height",Float)=-10000
  _RockUVTiling("Authored UV repeat",Float)=1
  _UseRockUV("Use authored rock UVs",Float)=0
  _TerrainColors("Terrain colors",Range(0,1))=0
  _Opacity("Opacity",Range(0,1))=1 _Reveal("Reveal",Range(0,1))=1
  _RevealBottomY("Reveal bottom",Float)=0 _RevealTopY("Reveal top",Float)=1 _RevealFeather("Reveal feather",Range(.001,.3))=.08
  _Unlit("Unlit",Float)=0 _ZWrite("Depth write",Float)=1 _Cull("Cull mode",Float)=0
 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "DisableBatching"="True" }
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
   struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; half4 tint:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Varyings { float4 positionCS:SV_POSITION; float3 normalOS:TEXCOORD0; float3 positionOS:TEXCOORD1; half3 tint:TEXCOORD2; float2 uv:TEXCOORD3; float worldY:TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
   CBUFFER_START(UnityPerMaterial)
   float4 _BaseColor; float _Opacity, _Reveal, _RevealBottomY, _RevealTopY, _RevealFeather, _Unlit, _ZWrite;
   float _RockUVTiling, _IntroGroundY;
   float _TextureTiling, _TextureBlendSharpness, _NormalStrength, _TerrainColors, _UseRockUV;
   CBUFFER_END
   Varyings vert(Attributes input) {
    Varyings o; UNITY_SETUP_INSTANCE_ID(input); UNITY_TRANSFER_INSTANCE_ID(input,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    VertexPositionInputs positionInputs=GetVertexPositionInputs(input.positionOS.xyz);
    o.uv=input.uv; o.worldY=positionInputs.positionWS.y;
    o.tint=lerp(half3(1,1,1),input.tint.rgb,_TerrainColors);
    o.positionCS=positionInputs.positionCS;o.positionOS=input.positionOS.xyz;o.normalOS=input.normalOS;return o;
   }
   float3 TriplanarWeights(float3 normalOS) {
    float3 weights=pow(abs(normalOS),_TextureBlendSharpness);
    return weights/max(dot(weights,1.0),.0001);
   }
   float4 SampleTriplanar(TEXTURE2D_PARAM(textureName,samplerName),float3 positionOS,float3 weights) {
    float2 uvX=positionOS.zy*_TextureTiling;
    float2 uvY=positionOS.xz*_TextureTiling;
    float2 uvZ=positionOS.xy*_TextureTiling;
    return SAMPLE_TEXTURE2D(textureName,samplerName,uvX)*weights.x+
           SAMPLE_TEXTURE2D(textureName,samplerName,uvY)*weights.y+
           SAMPLE_TEXTURE2D(textureName,samplerName,uvZ)*weights.z;
   }
   // Preserve authored UVs and their large cracks. Repair only the two narrow
   // stretched padding bands in TutorialStone; all other texels are unchanged.
   float3 SampleTutorialUV(float2 uv) {
    float2 repeated=uv*_RockUVTiling;
    float2 dx=ddx(repeated),dy=ddy(repeated),p=frac(repeated);
    float3 original=SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,repeated,dx,dy).rgb;
    float band=smoothstep(.692,.699,p.y)*(1-smoothstep(.721,.728,p.y));
    float seam=p.y>.5 ? p.y-1 : p.y;
    float bottom=1-smoothstep(.035,.045,abs(seam));
    float upperSide=smoothstep(.699,.721,p.y);
    float3 bandBelow=SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,float2(p.x,p.y-.04),dx,dy).rgb;
    float3 bandAbove=SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,float2(p.x,p.y+.04),dx,dy).rgb;
    float3 nearby=lerp(bandBelow,bandAbove,upperSide);
    float3 lower=SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,float2(p.x,.94+seam),dx,dy).rgb;
    float3 upper=SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,float2(p.x,.065+seam),dx,dy).rgb;
    float3 edge=lerp(lower,upper,smoothstep(-.035,.035,seam));
    return lerp(lerp(original,nearby,band),edge,bottom);
   }
   float3 SampleTriplanarNormal(float3 positionOS,float3 geometricNormal,float3 weights) {
    float2 uvX=positionOS.zy*_TextureTiling;
    float2 uvY=positionOS.xz*_TextureTiling;
    float2 uvZ=positionOS.xy*_TextureTiling;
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
    // Project in the rock's own coordinates so colour and relief follow every pull.
    UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    clip(i.worldY-_IntroGroundY);
    float3 geometricNormal=normalize(i.normalOS);
    float3 normalOS=geometricNormal;
    float3 albedo;
    if (_UseRockUV > 1.5) {
     albedo=SampleTutorialUV(i.uv);
    } else if (_UseRockUV > .5) {
     albedo=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv*_RockUVTiling).rgb;
    } else {
     float3 weights=TriplanarWeights(geometricNormal);
     normalOS=normalize(lerp(geometricNormal,SampleTriplanarNormal(i.positionOS,geometricNormal,weights),_NormalStrength));
     albedo=SampleTriplanar(TEXTURE2D_ARGS(_BaseMap,sampler_BaseMap),i.positionOS,weights).rgb;
    }
    float3 normalWS=TransformObjectToWorldNormal(normalOS);
    albedo*=_BaseColor.rgb;
    float3 lightDirection=normalize(float3(-.3,.8,-.6));
    // A high ambient floor preserves readable plaster detail in inward-facing cliff facets.
    float diffuse=.70+.30*saturate(dot(normalWS,lightDirection));
    float shade=lerp(diffuse,1,_Unlit);
    // Sweep a soft band from the cliff base to its summit rather than fading the
    // entire wall simultaneously.  This makes the rock feel like it grows out
    // of the newly established ground plane.
    float height = saturate((i.positionOS.y - _RevealBottomY) / max(.001, _RevealTopY - _RevealBottomY));
    float sweep = 1 - smoothstep(_Reveal - _RevealFeather, _Reveal + _RevealFeather, height);
    sweep *= smoothstep(0, .025, _Reveal);
    return half4(albedo*shade*i.tint,_Opacity*sweep);
   }
   ENDHLSL
  }
 }
}
