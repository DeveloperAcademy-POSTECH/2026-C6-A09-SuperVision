Shader "DYNO/DemoPalmPanel" {
 Properties { _Color("Panel tint",Color)=(1,1,1,.32) _Contact("Contact dissolve",Range(0,1))=0 }
 SubShader {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   CBUFFER_START(UnityPerMaterial)
   float4 _Color; float _Contact;
   CBUFFER_END
   Varyings vert(Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS=TransformObjectToHClip(v.positionOS.xyz);o.uv=v.uv;return o; }
   float capsule(float2 p,float2 a,float2 b,float r) { float2 q=p-a,d=b-a;return length(q-d*saturate(dot(q,d)/dot(d,d)))-r; }
   float roundedBox(float2 p,float2 b,float r) { float2 q=abs(p)-b+r;return length(max(q,0))+min(max(q.x,q.y),0)-r; }
   half4 frag(Varyings i):SV_Target {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float2 p=i.uv;
    float panel=roundedBox(p-.5,float2(.475,.475),.07);
    // Outline and filled state share this exact silhouette, including each fingertip.
    float hand=roundedBox(p-float2(.49,.36),float2(.135,.18),.065);
    hand=min(hand,capsule(p,float2(.38,.43),float2(.27,.68),.041));
    hand=min(hand,capsule(p,float2(.43,.50),float2(.39,.80),.043));
    hand=min(hand,capsule(p,float2(.51,.50),float2(.51,.85),.044));
    hand=min(hand,capsule(p,float2(.59,.46),float2(.64,.77),.041));
    hand=min(hand,capsule(p,float2(.59,.32),float2(.75,.48),.048));
    float aa=max(fwidth(hand),.001);
    float outline=1-smoothstep(.009-aa,.009+aa,abs(hand));
    float interior=1-smoothstep(-aa,aa,hand);
    // A continuous cross-dissolve reverses from its present value on release.
    float icon=max(outline,interior*_Contact);
    float frame=1-smoothstep(.008-aa,.008+aa,abs(panel));
    float background=(1-smoothstep(-aa,aa,panel))*.13;
    float alpha=max(background,max(frame,icon));
    return half4(_Color.rgb,alpha*_Color.a);
   }
   ENDHLSL
  }
 }
}
