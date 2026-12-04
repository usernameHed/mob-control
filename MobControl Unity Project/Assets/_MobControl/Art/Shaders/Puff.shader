// Bursts (soldiers cancelling, tower hits, confetti), animated on the graphics chip. The mesh holds 64 bursts of 7
// camera-facing quads (a centre and six petals), built once; the CPU writes one float4 per burst when it starts
// (_Puffs: x, z, start time, kind) and the time every frame. Each quad grows, flies out and fades by itself.
Shader "MobControl/Puff"
{
    Properties
    {
        _Now ("Time", Float) = 0
        _Life ("Life (s)", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Puff"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Puffs[64];
            float _Now;
            float _Life;

            struct Attributes
            {
                float3 position : POSITION;   // unused: everything comes from the uniforms
                float2 corner : TEXCOORD0;    // -1..1 on the quad
                float2 which : TEXCOORD1;     // x: the burst's index, y: 0 the centre, 1-6 the petals
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 corner : TEXCOORD0;
                half4 colour : TEXCOORD1;
                // 1: drawn as a four-point star (the pads' sparkle), 0: a soft disc
                half star : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                float4 puff = _Puffs[(int)input.which.x];
                float age = _Now - puff.z;
                // a muzzle flash lives a fifth as long as the others
                float splash = (puff.w == 0.0 || puff.w == 6.0) ? 1.0 : 0.0;
                float life = splash > 0.5 ? _Life * 0.6 : puff.w == 4.0 ? _Life * 0.22 : puff.w == 3.0 ? _Life * 0.6 : puff.w == 5.0 ? _Life * 0.7 : _Life;
                float t = saturate(age / life);
                // not started, over, or an empty slot: no quad at all
                float alive = (age >= 0.0 && age <= life && puff.w >= 0.0) ? 1.0 : 0.0;
                float eased = 1.0 - (1.0 - t) * (1.0 - t);

                float petal = input.which.y;
                float isPetal = petal > 0.5 ? 1.0 : 0.0;
                float angle = (petal - 1.0) * 1.0471976 + puff.x * 7.0; // 60 degrees apart, turned per burst
                float kind = puff.w;
                // the centre swells then fades, the petals fly out and shrink
                float centreSize = (0.22 + 0.5 * eased) * (1.0 - t * 0.6);
                float petalSize = 0.16 * (1.0 - t) + 0.03;
                float size = lerp(centreSize, petalSize, isPetal) * (kind == 2.0 ? 0.55 : 1.0) * (kind == 1.0 ? 0.75 : 1.0);
                float fly = isPetal * (0.35 + 1.0 * eased) * (kind == 2.0 ? 2.2 : 1.0);
                // the muzzle flash: a big bright core, short petals, forward
                size = kind == 4.0 ? lerp(0.32 * (1.0 - t * 0.6), 0.17 * (1.0 - t), isPetal) : size;
                // a shot or a champion's streak: small and white, gone fast
                size = kind == 3.0 ? size * 0.38 : size;
                // a soldier popping: a small splash of its colour, droplets flying out and falling
                size = splash > 0.5 ? lerp(0.55 * (1.0 - t), 0.13 * (1.0 - t * 0.7), isPetal) : size;
                fly = splash > 0.5 ? isPetal * (0.15 + 0.75 * eased) : fly;
                // the pad's sparkle: one star that pops big then shrinks, a few tiny ones around
                size = kind == 5.0 ? lerp(1.0 * sin(min(t * 4.0, 3.1416)) * (1.0 - t * 0.4), 0.14 * (1.0 - t), isPetal) : size;
                fly = kind == 5.0 ? isPetal * (0.3 + 0.7 * eased) : fly;
                fly = kind == 4.0 ? isPetal * (0.25 + 0.35 * eased) : fly;
                float rise = 0.3 + eased * (kind == 2.0 ? 2.5 : 0.6) - (kind == 2.0 ? t * t * 2.0 : 0.0);
                rise = kind == 4.0 ? 0.9 : rise;
                rise = kind == 5.0 ? 1.5 + 0.3 * eased : rise;
                rise = splash > 0.5 ? 0.55 + 0.5 * eased - 0.9 * t * t : rise;

                // camera-facing: the view matrix rows are the camera's right and up in world space
                float3 right = float3(UNITY_MATRIX_V[0].x, UNITY_MATRIX_V[0].y, UNITY_MATRIX_V[0].z);
                float3 up = float3(UNITY_MATRIX_V[1].x, UNITY_MATRIX_V[1].y, UNITY_MATRIX_V[1].z);
                float3 centre = float3(puff.x, rise, puff.y) + (right * cos(angle) + up * sin(angle)) * fly;
                float3 world = centre + (right * input.corner.x + up * input.corner.y) * size * alive;

                // colours: 0 a cancel (white to pink), 1 a tower hit (orange), 2 confetti (a hue per burst), 3 a shot (light blue)
                half3 white = half3(1.0, 1.0, 1.0);
                half3 pink = half3(1.0, 0.45, 0.65);
                half3 orange = half3(1.0, 0.62, 0.2);
                half3 blue = half3(0.92, 0.97, 1.0);
                float hue = frac(input.which.x * 0.618034);
                half3 rainbow = saturate(half3(abs(hue * 6.0 - 3.0) - 1.0, 2.0 - abs(hue * 6.0 - 2.0), 2.0 - abs(hue * 6.0 - 4.0)));
                half3 colour = lerp(white, pink, t * isPetal);
                colour = kind == 1.0 ? lerp(white, orange, 0.4 + 0.6 * t) : colour;
                colour = kind == 2.0 ? rainbow : colour;
                colour = kind == 3.0 ? blue : colour;
                half3 yellow = half3(1.0, 0.86, 0.25);
                colour = kind == 4.0 ? lerp(half3(1.0, 0.97, 0.7), yellow, saturate(isPetal + t * 0.6)) : colour;
                colour = kind == 5.0 ? white : colour;
                half3 team = kind == 6.0 ? half3(1.0, 0.36, 0.42) : half3(0.42, 0.78, 1.0);
                colour = splash > 0.5 ? lerp(lerp(white, team, 0.55), team, saturate(isPetal + t * 1.5)) : colour;
                half alpha = (1.0 - t * t) * (kind == 2.0 ? 1.0 : 0.95);

                Varyings output;
                output.position = TransformWorldToHClip(world);
                output.corner = input.corner;
                output.colour = half4(colour, alpha);
                // the sparkle's centre and a splash's centre are stars (the splash a fat one)
                output.star = (kind == 5.0 && isPetal < 0.5) ? 1.0 : (splash > 0.5 && isPetal < 0.5) ? 0.5 : 0.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // a soft disc from the quad's corner coordinates: no texture needed
                half d = length(input.corner);
                half disc = saturate((0.95 - d) * 6.0);
                // a four-point star: thin along both axes, fat at the centre
                half2 a = abs(input.corner);
                half star = saturate((0.09 - a.x * a.y * 4.0 - d * 0.06) * 30.0) * saturate((1.0 - d) * 4.0);
                half shape = lerp(disc, star, input.star);
                return half4(input.colour.rgb, input.colour.a * shape);
            }
            ENDHLSL
        }
    }
}
