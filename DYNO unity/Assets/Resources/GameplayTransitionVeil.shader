Shader "DYNO/GameplayTransitionVeil"
{
    Properties
    {
        _Opacity("Opacity", Range(0, 1)) = 0
        _Color("Color", Color) = (0.95, 0.96, 0.94, 1)
        _WipeProgress("Centre wipe progress", Range(0, 1)) = 0
        _WipeDirection("Wipe direction", Float) = 1
    }
    SubShader
    {
        // This must remain above the normal gameplay dimmer while it protects the
        // atomic world swap behind it.
        Tags { "Queue"="Overlay+20" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float _Opacity;
            float4 _Color;
            float _WipeProgress;
            float _WipeDirection;

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // The quad is sized to one camera viewport, so these UVs describe the
                // centre of each eye rather than the combined stereo render target.
                float radius = length((input.uv - .5) * 2) * .70710678;
                // Keep the centre visible long enough for the player to register the
                // transition, then let the cover travel to the edge. A one-stage radius
                // reaches most of the display at once near the end of its easing curve.
                float progress = saturate(_WipeProgress);
                float wipeRadius;
                if (progress < .38)
                {
                    float centreProgress = smoothstep(0, 1, progress / .38);
                    wipeRadius = lerp(-.18, .30, centreProgress);
                }
                else
                {
                    float edgeProgress = smoothstep(0, 1, (progress - .38) / .62);
                    wipeRadius = lerp(.30, 1.25, edgeProgress);
                }
                float centreMask = 1 - smoothstep(wipeRadius - .16, wipeRadius + .16, radius);
                float alpha = _WipeDirection >= 0 ? centreMask : 1 - centreMask;
                return half4(_Color.rgb, _Opacity * alpha);
            }
            ENDHLSL
        }
    }
}
