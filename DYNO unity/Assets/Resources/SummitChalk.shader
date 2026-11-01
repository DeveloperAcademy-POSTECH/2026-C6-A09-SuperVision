Shader "DYNO/SummitChalk" {
 Properties { _Reveal("Reveal",Range(0,1))=1 }
 SubShader { Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" } Pass {
 Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct A {float4 positionOS:POSITION;float4 color:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V {float4 positionCS:SV_POSITION;float4 color:COLOR;UNITY_VERTEX_OUTPUT_STEREO};
 CBUFFER_START(UnityPerMaterial)
 float _Reveal;
 CBUFFER_END
 V vert(A i){V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.color=i.color;return o;}
 half4 frag(V i):SV_Target{return half4(i.color.rgb*_Reveal,i.color.a*_Reveal);}
 ENDHLSL
 } }
}
