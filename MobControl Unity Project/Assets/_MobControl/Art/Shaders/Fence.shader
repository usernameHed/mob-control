// The gates' glowing panel: the game's "x2" barrier is a sheet of blue light held by a navy frame. A vertical gradient
// (deep blue at the foot, bright cyan in the middle, paler at the top), a pale rim all round, two diagonal light
// streaks sliding across, small arcs flickering at the top corners. Unlit, transparent, uv 0..1 across the panel.
// Plain URP HLSL for WebGL2 (Luna); _BaseColor above white is the gate's flash (Gate.Passed).
Shader "MobControl/Fence"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _FootColor ("Foot", Color) = (0.08, 0.50, 1.0, 1)
        _MidColor ("Middle", Color) = (0.12, 0.70, 1, 1)
        _TopColor ("Top", Color) = (0.22, 0.86, 1, 1)
        _RimColor ("Rim", Color) = (0.85, 0.97, 1, 1)
        _Alpha ("Opacity", Range(0, 1)) = 0.97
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
                // the gradient up the panel
                half3 colour = lerp(_FootColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.45, uv.y));
                colour = lerp(colour, _TopColor.rgb, smoothstep(0.5, 1.0, uv.y));
                // two soft diagonal streaks sliding to the right, the game's moving sheen
                float t = _Time.y * _Speed;
                float d1 = frac(uv.x * 0.9 - uv.y * 0.35 - t);
                float d2 = frac(uv.x * 0.9 - uv.y * 0.35 - t * 0.7 + 0.5);
                half streak = smoothstep(0.44, 0.5, d1) * smoothstep(0.56, 0.5, d1) * 0.22
                            + smoothstep(0.46, 0.5, d2) * smoothstep(0.54, 0.5, d2) * 0.12;
                colour += streak * half3(0.6, 0.9, 1.0);
                // a pale rim: thick at the foot (the lip catches the light), thin on the sides and top
                float2 edge = min(uv, 1.0 - uv);
                half rim = 1.0 - smoothstep(0.0, 0.025, edge.x);
                rim = max(rim, (1.0 - smoothstep(0.08, 0.16, uv.y)) * step(0.06, uv.y));
                rim = max(rim, 1.0 - smoothstep(0.0, 0.02, 1.0 - uv.y));
                colour = lerp(colour, _RimColor.rgb, rim * 0.85);
                // little arcs flickering near the top corners
                float2 corner = float2(min(uv.x, 1.0 - uv.x), 1.0 - uv.y);
                float r = length(corner * float2(1.0, 1.6));
                half flicker = step(0.5, frac(_Time.y * 1.7 + uv.x * 3.0));
                half arc = (1.0 - smoothstep(0.0, 0.015, abs(r - 0.12))) * flicker * step(r, 0.2);
                colour += arc * half3(0.8, 0.95, 1.0);
                // the game's light fades into the sand at its foot: no hard line where the sheet meets the ground
                half alpha = _Alpha * (0.94 + 0.06 * uv.y) * smoothstep(0.0, 0.12, uv.y);
                return half4(colour * _BaseColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
