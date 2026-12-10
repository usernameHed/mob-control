// Bursts (soldiers cancelling, tower hits, confetti), animated on the graphics chip. The mesh holds 64 bursts of 7
// camera-facing quads (a centre and six petals), built once; the CPU writes one float4 per burst when it starts
// (_Puffs: x, z, start time, kind) and the time every frame. Each quad grows, flies out and fades by itself.
Shader "MobControl/Puff"
{
    Properties
    {
        _Now ("Time", Float) = 0
        _Life ("Life (s)", Float) = 0.5
        _MainTex ("Smoke sheet (4 x 2 clouds)", 2D) = "white" {}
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
            sampler2D _MainTex;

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
                // a cloud from the smoke sheet: its cell (x 0-3, y 0-1), and 1 when this quad is a cloud
                float3 cloud : TEXCOORD3;
                // 0 a soft disc (or the star above), 1 a little cube (a hit's debris), 2 a thin ring (a hit's flash)
                half form : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                float4 puff = _Puffs[(int)input.which.x];
                float age = _Now - puff.z;
                // a muzzle flash lives a fifth as long as the others
                float splash = (puff.w == 0.0 || puff.w == 6.0) ? 1.0 : 0.0;
                float smoke = puff.w == 7.0 ? 1.0 : 0.0;
                float charge = puff.w == 8.0 ? 1.0 : 0.0;
                float launch = puff.w == 9.0 ? 1.0 : 0.0;
                float gulp = puff.w == 10.0 ? 1.0 : 0.0;
                float life = gulp > 0.5 ? _Life * 0.7 : charge > 0.5 ? _Life * 1.2 : launch > 0.5 ? _Life * 1.1 : smoke > 0.5 ? _Life * 2.4 : splash > 0.5 ? _Life * 0.6 : puff.w == 4.0 ? _Life * 0.8 : puff.w == 3.0 ? _Life * 0.6 : puff.w == 5.0 ? _Life * 0.7 : _Life;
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
                // the muzzle: a white glow swells at the mouth, then a yellow star rises out of it
                float glowPhase = saturate(t / 0.3);
                float starPhase = saturate((t - 0.25) / 0.75);
                size = kind == 4.0 ? (isPetal > 0.5 ? (petal < 1.5 ? 0.75 * sin(starPhase * 3.1416) : 0.0) : 0.7 * sin(glowPhase * 3.1416)) : size;
                // a shot or a champion's streak: small and white, gone fast
                size = kind == 3.0 ? size * 0.38 : size;
                // a soldier popping: a small splash of its colour, droplets flying out and falling
                size = splash > 0.5 ? lerp(0.75 * sin(min(t * 6.0, 3.1416)), 0.13 * (1.0 - t * 0.7), isPetal) : size;
                fly = splash > 0.5 ? isPetal * (0.15 + 0.75 * eased) : fly;
                // wheel smoke: three soft clouds from the sheet, growing and drifting up and back, fading
                float cloudSlot = petal < 3.5 ? 1.0 : 0.0;
                size = smoke > 0.5 ? cloudSlot * (0.55 + 0.6 * eased) : size;
                fly = smoke > 0.5 ? (0.25 + 0.45 * eased) * isPetal : fly;
                // the pad's sparkle: one star that pops big then shrinks, a few tiny ones around
                size = kind == 5.0 ? lerp(1.0 * sin(min(t * 4.0, 3.1416)) * (1.0 - t * 0.4), 0.14 * (1.0 - t), isPetal) : size;
                fly = kind == 5.0 ? isPetal * (0.3 + 0.7 * eased) : fly;
                fly = kind == 4.0 ? 0.0 : fly;
                float rise = 0.3 + eased * (kind == 2.0 ? 2.5 : 0.6) - (kind == 2.0 ? t * t * 2.0 : 0.0);
                rise = kind == 4.0 ? 1.05 + isPetal * starPhase * 1.2 : rise;
                rise = kind == 5.0 ? 1.5 + 0.3 * eased : rise;
                rise = splash > 0.5 ? 0.55 + 0.5 * eased - 0.9 * t * t : rise;
                rise = smoke > 0.5 ? 0.25 + 0.5 * eased : rise;
                // a blow on the tower, as the game's: a white ring flashes on its face (centre), blue cubes burst out and
                // fall (petals 1-4), a red burst marks the hit (petal 5)
                float tower = kind == 1.0 ? 1.0 : 0.0;
                float cube = tower * (petal > 0.5 && petal < 4.5 ? 1.0 : 0.0);
                float mark = tower * (petal > 4.5 && petal < 5.5 ? 1.0 : 0.0);
                size = tower > 0.5 ? (isPetal < 0.5 ? 0.45 + 1.1 * eased : cube > 0.5 ? 0.2 * (1.0 - t * 0.5) : mark > 0.5 ? 0.65 * sin(min(t * 5.0, 3.1416)) : 0.0) : size;
                fly = tower > 0.5 ? cube * (0.3 + 1.5 * eased) : fly;
                rise = tower > 0.5 ? (cube > 0.5 ? 1.2 + 1.5 * eased - 2.6 * t * t : 1.7) : rise;

                // a wave coming: sparks drawn in from a ring into the tower's door, a red glow swelling there
                size = charge > 0.5 ? (isPetal > 0.5 ? 0.32 * sin(min(t * 4.0, 3.1416) * 0.5 + 0.2) : 0.25 + 0.9 * t * t) : size;
                fly = charge > 0.5 ? isPetal * 2.4 * (1.0 - eased) : fly;
                rise = charge > 0.5 ? 1.1 + isPetal * 0.5 * (1.0 - t) : rise;
                // the throw: a fire ball bursting at the door, flames flying out and up, fading to smoke red
                size = launch > 0.5 ? (isPetal > 0.5 ? 0.55 * (1.0 - t) + 0.08 : 1.7 * sin(min(t * 5.0, 3.1416)) * (1.0 - t * 0.3)) : size;
                fly = launch > 0.5 ? isPetal * (0.3 + 2.2 * eased) : fly;
                rise = launch > 0.5 ? 0.9 + isPetal * (1.4 * eased - 1.0 * t * t) : rise;
                // into the pipe: a little blue ball shrinking into the mouth, blue beads drawn in after it
                size = gulp > 0.5 ? (isPetal > 0.5 ? 0.11 * (1.0 - t * 0.6) : 0.3 * (1.0 - eased)) : size;
                fly = gulp > 0.5 ? isPetal * 0.75 * (1.0 - eased) : fly;
                rise = gulp > 0.5 ? 0.72 : rise;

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
                // the game's flash is a flame: a pale yellow heart turning orange as it swells, an orange-yellow star
                half3 yellow = half3(1.0, 0.8, 0.18);
                half3 flame = lerp(half3(1.0, 0.95, 0.6), half3(1.0, 0.58, 0.12), glowPhase);
                colour = kind == 4.0 ? (isPetal > 0.5 ? yellow : flame) : colour;
                colour = kind == 5.0 ? white : colour;
                half3 team = kind == 6.0 ? half3(1.0, 0.36, 0.42) : half3(0.42, 0.78, 1.0);
                // a fight's pop, as the game's: a white star at the heart, droplets of both colours flying out
                half3 other = kind == 6.0 ? half3(0.42, 0.78, 1.0) : half3(1.0, 0.36, 0.42);
                half3 droplet = fmod(petal, 2.0) < 0.5 ? team : other;
                colour = splash > 0.5 ? (isPetal > 0.5 ? droplet : white) : colour;
                half3 cubeBlue = lerp(half3(0.12, 0.45, 1.0), half3(0.45, 0.8, 1.0), frac(petal * 0.37 + input.which.x * 0.21));
                colour = tower > 0.5 ? (isPetal < 0.5 ? white : cube > 0.5 ? cubeBlue : half3(1.0, 0.22, 0.25)) : colour;
                half3 fireCore = lerp(half3(1.0, 0.97, 0.7), half3(1.0, 0.45, 0.12), t);
                half3 fireLick = lerp(half3(1.0, 0.75, 0.2), half3(0.95, 0.22, 0.12), t);
                colour = launch > 0.5 ? (isPetal > 0.5 ? fireLick : fireCore) : colour;
                colour = charge > 0.5 ? (isPetal > 0.5 ? half3(1.0, 0.85, 0.35) : lerp(half3(1.0, 0.4, 0.25), half3(1.0, 0.8, 0.5), t)) : colour;
                colour = gulp > 0.5 ? (isPetal > 0.5 ? half3(0.55, 0.85, 1.0) : half3(0.25, 0.6, 1.0)) : colour;
                half alpha = (1.0 - t * t) * (kind == 2.0 ? 1.0 : 0.95);
                alpha = charge > 0.5 ? (isPetal > 0.5 ? 1.0 : 0.6 + 0.4 * t) : alpha;

                Varyings output;
                output.position = TransformWorldToHClip(world);
                output.corner = input.corner;
                output.colour = half4(colour, alpha);
                // the sparkle's centre and a splash's centre are stars (the splash a fat one)
                float cellIndex = fmod(input.which.x * 3.0 + petal, 8.0);
                output.cloud = float3(fmod(cellIndex, 4.0), floor(cellIndex / 4.0), smoke);
                // the game leaves grey-beige dust behind its wheels, not white clouds
                output.colour = smoke > 0.5 ? half4(0.8, 0.76, 0.72, (1.0 - t * t) * 0.9) : output.colour;
                output.star = (charge > 0.5 && isPetal > 0.5) ? 1.0 : (kind == 5.0 && isPetal < 0.5) ? 1.0 : (splash > 0.5 && isPetal < 0.5) ? 1.0 : (kind == 4.0 && isPetal > 0.5) ? 1.0 : mark > 0.5 ? 1.0 : 0.0;
                output.form = cube > 0.5 ? 1.0 : (tower > 0.5 && isPetal < 0.5) ? 2.0 : 0.0;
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
                // a cube seen from above: a rounded square, lit on its top half
                half square = saturate((0.8 - max(a.x, a.y)) * 8.0);
                half ring = saturate((0.16 - abs(d - 0.75)) * 12.0);
                shape = input.form > 1.5 ? ring : input.form > 0.5 ? square : shape;
                half3 tint = input.form > 0.5 && input.form < 1.5 ? lerp(0.75, 1.15, saturate(input.corner.y * 0.5 + 0.5)) : 1.0;
                if (input.cloud.z > 0.5)
                {
                    // the cloud's cell of the sheet: 4 across, 2 down (row 0 is the sheet's top)
                    float2 uv = (input.cloud.xy + float2(input.corner.x * 0.5 + 0.5, 0.5 - input.corner.y * 0.5)) / float2(4.0, 2.0);
                    uv.y = 1.0 - uv.y;
                    half4 tex = tex2D(_MainTex, uv);
                    return half4(input.colour.rgb * tex.rgb, input.colour.a * tex.a);
                }
                return half4(input.colour.rgb * tint, input.colour.a * shape);
            }
            ENDHLSL
        }
    }
}
