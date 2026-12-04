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
            };

            Varyings Vert(Attributes input)
            {
                float4 puff = _Puffs[(int)input.which.x];
                float age = _Now - puff.z;
                float t = saturate(age / _Life);
                // not started, over, or an empty slot: no quad at all
                float alive = (age >= 0.0 && age <= _Life && puff.w >= 0.0) ? 1.0 : 0.0;
                float eased = 1.0 - (1.0 - t) * (1.0 - t);

                float petal = input.which.y;
                float isPetal = petal > 0.5 ? 1.0 : 0.0;
                float angle = (petal - 1.0) * 1.0471976 + puff.x * 7.0; // 60 degrees apart, turned per burst
                float kind = puff.w;
                // the centre swells then fades, the petals fly out and shrink
                float centreSize = (0.22 + 0.5 * eased) * (1.0 - t * 0.6);
                float petalSize = 0.16 * (1.0 - t) + 0.03;
                float size = lerp(centreSize, petalSize, isPetal) * (kind == 2.0 ? 0.55 : 1.0) * (kind == 1.0 ? 1.6 : 1.0);
                float fly = isPetal * (0.35 + 1.0 * eased) * (kind == 2.0 ? 2.2 : 1.0);
                float rise = 0.3 + eased * (kind == 2.0 ? 2.5 : 0.6) - (kind == 2.0 ? t * t * 2.0 : 0.0);

                // camera-facing: the view matrix rows are the camera's right and up in world space
                float3 right = float3(UNITY_MATRIX_V[0].x, UNITY_MATRIX_V[0].y, UNITY_MATRIX_V[0].z);
                float3 up = float3(UNITY_MATRIX_V[1].x, UNITY_MATRIX_V[1].y, UNITY_MATRIX_V[1].z);
                float3 centre = float3(puff.x, rise, puff.y) + (right * cos(angle) + up * sin(angle)) * fly;
                float3 world = centre + (right * input.corner.x + up * input.corner.y) * size * alive;

                // colours: 0 a cancel (white to pink), 1 a tower hit (orange), 2 confetti (a hue per burst), 3 a shot (light blue)
                half3 white = half3(1.0, 1.0, 1.0);
                half3 pink = half3(1.0, 0.45, 0.65);
                half3 orange = half3(1.0, 0.62, 0.2);
                half3 blue = half3(0.55, 0.85, 1.0);
                float hue = frac(input.which.x * 0.618034);
                half3 rainbow = saturate(half3(abs(hue * 6.0 - 3.0) - 1.0, 2.0 - abs(hue * 6.0 - 2.0), 2.0 - abs(hue * 6.0 - 4.0)));
                half3 colour = lerp(white, pink, t * isPetal);
                colour = kind == 1.0 ? lerp(white, orange, 0.4 + 0.6 * t) : colour;
                colour = kind == 2.0 ? rainbow : colour;
                colour = kind == 3.0 ? blue : colour;
                half alpha = (1.0 - t * t) * (kind == 2.0 ? 1.0 : 0.95);

                Varyings output;
                output.position = TransformWorldToHClip(world);
                output.corner = input.corner;
                output.colour = half4(colour, alpha);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // a soft disc from the quad's corner coordinates: no texture needed
                half d = length(input.corner);
                half disc = saturate((0.95 - d) * 6.0);
                return half4(input.colour.rgb, input.colour.a * disc);
            }
            ENDHLSL
        }
    }
}
