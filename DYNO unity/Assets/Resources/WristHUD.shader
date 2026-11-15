Shader "DYNO/WristHUD" {
 Properties { [PerRendererData] _MainTex("UI Texture", 2D) = "white" {} _Progress("Remaining", Range(0,1)) = 1 _Size("Size", Vector) = (137,50,0,0) _Layout("Icon and divider centers", Vector) = (-42.5,-24,0,0) _InkBrightness("White ink brightness", Float) = 4 _Proximity("Opposite fingertip proximity", Range(0,1)) = 0 }
 SubShader {
  Tags { "Queue"="Overlay" "RenderType"="Transparent" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   ZTest Always
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct V { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.positionCS=TransformObjectToHClip(i.positionOS.xyz); o.uv=i.uv; return o; }
   float _Progress; float4 _Size; float4 _Layout; float _InkBrightness; float _Proximity;
   half4 frag(V i):SV_Target {
    float2 p=(i.uv-.5)*_Size.xy;
    float radius=_Size.y*.5;
    float d=length(float2(max(abs(p.x)-(_Size.x-_Size.y)*.5,0),p.y))-radius;
    float aa=max(fwidth(d),.5);
    float edge=1-smoothstep(-aa,0,d);
    float border=smoothstep(-2,-.6,d);
    float progress=saturate(_Progress);
    // A broad soft transition, tapering at the endpoints so 0% is clear and 100% full.
    float feather=max(.0001,min(.065,min(progress,1-progress)));
    float fill=1-smoothstep(progress-feather,progress+feather,i.uv.x);
    if(progress<=0) fill=0;
    if(progress>=1) fill=1;
    float3 tint=lerp(float3(1,.22,.16),float3(.7215686,1,0),_Progress);
    // Stable contrast across the whole capsule, independent of remaining time.
    // Neutral backing opacity .82, with a separate 30% brand tint. Not system glass.
    float alpha=.82+.3*fill*(1-.82);
    float3 base=float3(.12,.14,.16)+.025*i.uv.y;
    float3 col=(base*.82*(1-.3*fill)+tint*.3*fill)/alpha;
    col=lerp(col,lerp(float3(.8,.85,.9),tint,fill),border*(.25+.15*i.uv.y));
    // Lift the surface gently and emphasize the rim as an opposite fingertip
    // approaches. Keep progress geometry and foreground ink unchanged.
    float proximity=saturate(_Proximity);
    col=lerp(col,float3(1,1,1),proximity*(.10+.45*border));
    alpha=lerp(alpha,.95,proximity*.5);
    float pause=(1-smoothstep(8-aa,8+aa,abs(p.y)))*max(1-smoothstep(2-aa,2+aa,abs(p.x-(_Layout.x-4))),1-smoothstep(2-aa,2+aa,abs(p.x-(_Layout.x+4))));
    float divider=(1-smoothstep(.5,.5+aa,abs(p.x-_Layout.y)))*step(abs(p.y),12)*.2;
    col=lerp(col,1,divider);
    return half4(lerp(col,_InkBrightness.xxx,pause),edge*lerp(lerp(alpha,1,divider),1,pause));
   }
   ENDHLSL
  }
 }
}
