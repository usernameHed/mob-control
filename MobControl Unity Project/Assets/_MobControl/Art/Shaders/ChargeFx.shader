// The sparks round the charged cannon: thin gold streaks that shoot outward along the sand and vanish, as the game's,
// and the glow at the barrel's mouth. The mesh holds a fixed set of flat tapered quads and one camera-facing quad
// (ChargeSparks builds it once); every quad animates itself from the time and its own seed in the vertex shader, so
// the CPU only sets the time and a strength. Plain URP HLSL for WebGL2.
Shader "MobControl/ChargeFx"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (1, 0.84, 0.12, 1)
        _Now ("Time", Float) = 0
        _Strength ("Strength", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-5" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            Name "ChargeFx"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            half4 _BaseColor;
            float _Now;
            float _Strength;

            struct Attributes
            {
                float3 position : POSITION;   // the mouth for the glow; unused by a streak, placed from its seed
                float2 along : TEXCOORD0;     // streak: x 0 at the tail, 1 at the tip, y -1..1 across; glow: the corner
                float2 seed : TEXCOORD1;      // x: this streak's random number 0..1; y: 1 for the mouth's glow
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 colour : TEXCOORD0;
                float2 across : TEXCOORD1;
                half glow : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                if (input.seed.y > 0.5)
                {
                    // the mouth's glow: a camera-facing quad pulled toward the camera so the barrel does not hide it,
                    // swelling in a slow throb
                    float3 mouth = TransformObjectToWorld(input.position);
                    float3 toCamera = normalize(_WorldSpaceCameraPos - mouth);
                    mouth += toCamera * 1.0;
                    float size = 0.72 + 0.14 * sin(_Now * 6.0);
                    float3 right = UNITY_MATRIX_V[0].xyz;
                    float3 up = UNITY_MATRIX_V[1].xyz;
                    mouth += (right * input.along.x + up * input.along.y) * size;
                    output.position = TransformWorldToHClip(mouth);
                    output.colour = half4(_BaseColor.rgb, _Strength);
                    output.across = input.along;
                    output.glow = 1.0;
                    return output;
                }
                output.glow = 0.0;
                float seed = input.seed.x;
                float seed2 = frac(seed * 7.31 + 0.17);
                float seed3 = frac(seed * 3.91 + 0.61);
                // each streak lives its own short loop: born near the cannon, flying out, gone
                float rate = 1.0 + 0.8 * seed2;
                float cycle = frac(_Now * rate + seed * 3.7);
                // its brightness and length rise fast and die slowly
                float env = sin(cycle * 3.14159);
                env = env * env * (3.0 - 2.0 * env);
                // the angle drifts a little so the picture never repeats exactly
                float angle = seed * 6.2832 + 0.35 * sin(_Now * 0.9 + seed * 9.0);
                float2 dir = float2(cos(angle), sin(angle));
                float2 side = float2(-dir.y, dir.x);
                float start = 0.5 + 0.5 * seed3;
                float length = (0.5 + 0.8 * seed2) * env;
                float along = start + cycle * 0.9 + input.along.x * length;
                // tapered at both ends, thinner as it dies
                float width = 0.07 * sin(input.along.x * 3.14159) * (0.5 + 0.5 * env);
                float2 p = dir * along + side * width * input.along.y;
                output.position = TransformObjectToHClip(float3(p.x, 0.0, p.y));
                output.colour = _BaseColor;
                output.colour.a *= saturate(env * 1.6) * _Strength;
                output.across = input.along;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 colour = input.colour;
                if (input.glow > 0.5)
                {
                    // a four-point star with a white heart inside a soft round glow
                    half2 c = abs(input.across);
                    half star = saturate(1.0 - (c.x + c.y) * 1.1 - c.x * c.y * 6.0);
                    half halo = saturate(1.0 - dot(c, c) * 1.3);
                    halo *= halo;
                    half heart = star * star;
                    colour.rgb = lerp(colour.rgb, half3(1.0, 1.0, 0.95), heart);
                    colour.a *= saturate(star * 1.3 + halo * 0.55);
                    return colour;
                }
                // a soft edge across the streak
                half edge = 1.0 - abs(input.across.y);
                colour.a *= saturate(edge * 3.0);
                return colour;
            }
            ENDHLSL
        }
    }
}
