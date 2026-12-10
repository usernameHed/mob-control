// The crowd, drawn and animated on the graphics chip. The mesh holds up to 128 soldiers in their rest pose, uploaded
// once; each frame the CPU only sends one float4 per soldier (_Units: x, z, run phase in radians, size). Arms and legs
// swing around their joint (stored per vertex), the body bobs. The disc under each soldier (tag 2) is its shadow: an
// opaque dark patch of sand, so no blending and no shadow pass. A size of 0 hides a soldier.
// Plain URP HLSL for WebGL2 (Luna): no instancing, no constant buffers of our own, no textures.
Shader "MobControl/Crowd"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.2, 0.55, 1, 1)
        // the game's toy ramp: a deep saturated shade, the team colour, a bright cool highlight (CrowdGpuRenderer.SetColor)
        _ShadeColor ("Shaded side", Color) = (0.05, 0.22, 0.62, 1)
        _LightColor ("Lit top", Color) = (0.2, 0.85, 1, 1)
        _AccentColor ("Accent (champion's bands, hair)", Color) = (0.12, 0.42, 1, 1)
        _AccentShade ("Accent shaded side", Color) = (0.04, 0.14, 0.55, 1)
        _HeadColor ("Champion's head", Color) = (1, 0.72, 0.86, 1)
        _GiantColor ("Giant colour", Color) = (1, 0.78, 0.15, 1)
        _GiantShadeColor ("Giant shaded side", Color) = (0.8, 0.45, 0.05, 1)
        _GiantLightColor ("Giant lit top", Color) = (1, 0.98, 0.75, 1)
        _ShadowColor ("Shadow on the sand", Color) = (0.72, 0.58, 0.34, 1)
        _Ambient ("Ambient", Color) = (0.45, 0.5, 0.62, 1)
        _Facing ("Facing (1 up the lane, -1 toward the camera)", Float) = 1
        _Swing ("Swing (radians)", Float) = 0.8
        _Bob ("Bob (metres)", Float) = 0.05
        _ShotLift ("A fresh shot's arc (metres)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // 128 float4 stays well under the 256 vertex uniform vectors every WebGL2 device must offer.
            float4 _Units[128];
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _LightColor;
            half4 _AccentColor;
            half4 _AccentShade;
            half4 _HeadColor;
            half4 _GiantColor;
            half4 _GiantShadeColor;
            half4 _GiantLightColor;
            half4 _ShadowColor;
            half4 _Ambient;
            float _Facing;
            float _Swing;
            float _Bob;
            float _ShotLift;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 swing : TEXCOORD0; // x: -1, 0 or 1 (which way the limb swings), 2 the shadow disc, 3 the head; y: the soldier's index
                float2 joint : TEXCOORD1; // the joint's height and depth in the rest pose
                half4 colour : COLOR;     // r: baked ambient occlusion
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
                // 1 on the shadow disc
                half shade : TEXCOORD1;
                // 1 on a soldier just shot: drawn white, fading to its colour
                half flash : TEXCOORD2;
                // baked occlusion, and the height in the soldier (feet 0, head 1) for a contact shade
                half ao : TEXCOORD3;
                half height : TEXCOORD4;
                // 1 on a giant: the champion's colours instead of the team's
                half giant : TEXCOORD5;
                // 1 on the champion's blue parts, 0.5 on its pink head
                half accent : TEXCOORD6;
            };

            Varyings Vert(Attributes input)
            {
                float4 unit = _Units[(int)input.swing.y];
                // tag 2: the shadow disc; tag 3: the head, built around the camera's view (SoldierBaker.CatHead), so it is
                // never turned round for the team facing the camera, only moved with the body (its centre's depth in
                // joint.y). Plain arithmetic, no step pair (see Frag).
                float head = saturate((input.swing.x - 2.5) * 4.0);
                float shade = saturate((input.swing.x - 1.5) * 4.0) - head;
                float direction = input.swing.x * (1.0 - shade - head);
                float stride = sin(unit.z);

                // Turn the limb around its joint, around the side axis (forward and back).
                float angle = _Swing * direction * stride;
                float c = cos(angle);
                float s = sin(angle);
                float2 yz = input.position.yz - input.joint;
                float3 position = float3(input.position.x, yz.x * c - yz.y * s + input.joint.x, yz.x * s + yz.y * c + input.joint.y);
                float3 normal = float3(input.normal.x, input.normal.y * c - input.normal.z * s, input.normal.y * s + input.normal.z * c);

                // Up twice per stride, once per foot; the shadow stays on the ground.
                position.y += abs(stride) * _Bob * (1.0 - shade);
                position.x = lerp(position.x * _Facing, position.x, head);
                normal.x = lerp(normal.x * _Facing, normal.x, head);
                position.z = lerp(position.z * _Facing, position.z + (_Facing - 1.0) * input.joint.y, head);
                normal.z = lerp(normal.z * _Facing, normal.z, head);
                position = position * unit.w + float3(unit.x, 0.0, unit.y);
                // fresh out of the cannon it is thrown in a small arc and lands (the flash counts its first 0.4 s down)
                // levels 32-63: a gate's clone (CrowdGpuRenderer), same arc, coloured apart
                float level = floor(unit.z / 6.2831853);
                float clone = level > 31.5 ? 1.0 : 0.0;
                level -= clone * 32.0;
                float fresh = saturate(level / 31.0);
                position.y += sin(fresh * 3.1416) * _ShotLift * (1.0 - shade);

                Varyings output;
                output.position = TransformWorldToHClip(position);
                output.normal = normal;
                output.shade = shade;
                output.ao = input.colour.r;
                output.accent = input.colour.b;
                output.height = saturate(input.position.y / 1.15);
                // negative for a clone
                output.flash = (level / 31.0) * (1.0 - 2.0 * clone);
                // a giant is drawn at least twice a soldier's size (Game: size 3): the champion's own colours
                output.giant = step(1.8, unit.w);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Light sun = GetMainLight();
                half3 n = normalize(input.normal);
                // the game's glossy toy: a three-colour ramp (deep shade, team colour, bright cool top) over the
                // light, so the hue turns as it brightens instead of washing to white
                // the view matrix's third row is the camera's backward axis in world space: toward the camera. (It was
                // negated, which put every visible surface on the "outline" and blended 60% of it into the shade.)
                half3 toCamera = UNITY_MATRIX_V[2].xyz;
                // the game's: most of the body in the deep shade, the team colour on the lit side, the bright top only
                // where the surface faces the sky
                half light = saturate(dot(n, sun.direction));
                half up = saturate(n.y);
                half3 baseColour = lerp(_BaseColor.rgb, _GiantColor.rgb, input.giant);
                half3 shadeColour = lerp(_ShadeColor.rgb, _GiantShadeColor.rgb, input.giant);
                half3 lightColour = lerp(_LightColor.rgb, _GiantLightColor.rgb, input.giant);
                // the champion (giants): its own ramp, sheen and gloss, as tuned on the game's brute
                half3 champ = lerp(shadeColour, baseColour, smoothstep(-0.1, 0.45, light + up * 0.45));
                champ = lerp(champ, lightColour, smoothstep(0.5, 0.95, max(up, light * 0.8)));
                half ao = lerp(0.72, 1.0, saturate(input.ao * 1.3)) * lerp(0.88, 1.0, saturate(input.height * 1.8));
                champ = lerp(shadeColour * 0.8, champ, ao);
                half3 halfway = normalize(sun.direction + toCamera);
                half spot = pow(saturate(dot(n, halfway)), 64.0) * 0.35;
                half rim = pow(1.0 - saturate(dot(n, toCamera)), 3.0) * saturate(n.y + 0.3) * 0.5;
                champ += spot * 3.5 + rim * lightColour * 2.0;
                half edge = 1.0 - saturate(dot(n, toCamera));
                edge = edge * edge * edge * edge * edge * edge;
                champ = lerp(champ, shadeColour * 0.7, edge * 0.6);

                // the soldier, as the game's (measured on its packed crowd: 5% #0e489e, 25% #0063ec, median #048fff,
                // 75% #05aeff, 95% #03edfa): saturated all over, lit from the screen's top left whatever the sun does
                // (the game's heads are cyan on their upper left edge, deep blue at the bottom right), so the cat
                // head's crown and ears catch the bright cyan and its lower half sinks into deep blue
                half3 screenLight = normalize(UNITY_MATRIX_V[1].xyz * 0.85 - UNITY_MATRIX_V[0].xyz * 0.45 + toCamera * 0.3);
                half key = dot(n, screenLight);
                half3 deep = lerp(shadeColour, baseColour, 0.65);
                half3 soldier = lerp(shadeColour, deep, smoothstep(-0.45, 0.0, key));
                soldier = lerp(soldier, baseColour, smoothstep(0.1, 0.4, key));
                soldier = lerp(soldier, lerp(baseColour, lightColour, 0.25), smoothstep(0.5, 0.75, key));
                soldier = lerp(soldier, lightColour, smoothstep(0.82, 0.97, key));
                soldier = lerp(shadeColour, soldier, lerp(0.5, 1.0, saturate(input.ao * 1.3)));
                half3 lit = lerp(soldier, champ, input.giant);
                // just shot, as the game's: it leaves the barrel glowing yellow, turns orange, then back to its own colour
                // (#ffd728 then #fa9628, linear); no white phase, the halo round it is the Puff muzzle's
                half3 hot = lerp(half3(0.95, 0.3, 0.02), half3(1.0, 0.68, 0.02), saturate((saturate(input.flash) - 0.45) * 4.0));
                hot = hot * (0.8 + 0.4 * light) + spot;
                // a gate's clone keeps the old pop: gold for an instant, then white, then its own colour
                half cloneFlash = saturate(-input.flash);
                half3 gold = half3(1.0, 0.8, 0.25) * (0.75 + 0.35 * light);
                half early = saturate((cloneFlash - 0.6) * 4.0);
                half shotFlash = saturate(input.flash);
                // the champion's wristbands and hair: their own glossy blue, over the yellow's rim and shine
                half ramp = smoothstep(0.05, 0.7, light + up * 0.4);
                half3 accent = lerp(_AccentShade.rgb, _AccentColor.rgb, ramp) + spot * 0.6;
                half3 head = lerp(_HeadColor.rgb * half3(0.7, 0.6, 0.85), _HeadColor.rgb, ramp) + spot;
                // plain arithmetic, no step pair: two steps multiplied made a shader Luna's WebGL export dropped
                lit = lerp(lit, accent, saturate(input.accent * 4.0 - 3.0));
                lit = lerp(lit, head, saturate(1.0 - abs(input.accent - 0.5) * 4.0));
                lit = lerp(lit, hot, saturate(shotFlash * 3.0));
                lit = lerp(lit, half3(1.0, 1.0, 1.0), saturate(cloneFlash / 0.6) * 0.85);
                lit = lerp(lit, gold, early);
                half3 colour = lerp(lit, _ShadowColor.rgb, input.shade);
                return half4(colour, 1.0);
            }
            ENDHLSL
        }
    }
}
