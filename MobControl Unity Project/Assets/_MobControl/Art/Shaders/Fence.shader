// The gates' glowing panel: the game's "x2" barrier is a sheet of blue light held by a navy frame. A vertical gradient
// (deep blue at the foot, bright cyan in the middle, paler at the top), a pale rim all round, two diagonal light
// streaks sliding across, small arcs flickering at the top corners. Unlit, transparent, uv 0..1 across the panel.
// Plain URP HLSL for WebGL2 (Luna); _BaseColor above white is the gate's flash (Gate.Passed).
Shader "MobControl/Fence"
{
    Properties
    {
        _MainTex ("The gate's picture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _FootColor ("Foot", Color) = (0.08, 0.50, 1.0, 1)
        _MidColor ("Middle", Color) = (0.12, 0.70, 1, 1)
        _TopColor ("Top", Color) = (0.22, 0.86, 1, 1)
        _RimColor ("Rim", Color) = (0.85, 0.97, 1, 1)
        _Alpha ("Opacity", Range(0, 1)) = 1
        _Speed ("Streak speed", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Fence"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            sampler2D _MainTex;
            half4 _BaseColor;
            half4 _FootColor;
            half4 _MidColor;
            half4 _TopColor;
            half4 _RimColor;
            half _Alpha;
            float _Speed;

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                // the picture is the game's own gate, cut from its footage (GateBarrier.png): frame, panel, lights
                half4 picture = tex2D(_MainTex, uv);
                half3 colour = picture.rgb;
                // the blue panel only (not the navy frame, not the pale rim): two soft diagonal streaks sliding across
                half panel = saturate((picture.b - 0.6) * 4.0) * saturate((0.75 - picture.r) * 4.0);
                float t = _Time.y * _Speed;
                float d1 = frac(uv.x * 0.9 - uv.y * 0.35 - t);
                float d2 = frac(uv.x * 0.9 - uv.y * 0.35 - t * 0.7 + 0.5);
                half streak = smoothstep(0.44, 0.5, d1) * smoothstep(0.56, 0.5, d1) * 0.2
                            + smoothstep(0.46, 0.5, d2) * smoothstep(0.54, 0.5, d2) * 0.1;
                colour += streak * panel * half3(0.6, 0.9, 1.0);
                return half4(colour * _BaseColor.rgb, picture.a * _Alpha);
            }
            ENDHLSL
        }

        // the gate's shadow on the sand: the game's sheet casts one; cut to the picture's shape so the sand around the
        // frame stays lit
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            sampler2D _MainTex;
            float3 _LightDirection;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position);
                float3 normal = TransformObjectToWorldNormal(input.normal);
                float4 clip = TransformWorldToHClip(ApplyShadowBias(world, normal, _LightDirection));
                #if UNITY_REVERSED_Z
                    clip.z = min(clip.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    clip.z = max(clip.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.position = clip;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(tex2D(_MainTex, input.uv).a - 0.5);
                return 0;
            }
            ENDHLSL
        }
    }
}
