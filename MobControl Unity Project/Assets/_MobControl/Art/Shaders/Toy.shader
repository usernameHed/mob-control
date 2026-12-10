// Every solid prop of the level (cannon, tower, beams, pipe, rocks, trunks, banks): the game's toy look. The light is
// mostly baked: the occlusion each vertex sees (AoBaker, in the vertex colour) and a contact darkening near the ground,
// over a soft lit side and a cooler shaded side; the sun's shadow and a broad soft highlight on top.
// Plain URP HLSL for WebGL2 (Luna).
Shader "MobControl/Toy"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        _ShadeColor ("Shaded side tint", Color) = (0.62, 0.62, 0.78, 1)
        _AoStrength ("Baked occlusion", Range(0, 1.5)) = 1
        _Contact ("Contact darkening near the ground", Range(0, 1)) = 0.35
        _ContactHeight ("Contact height (m)", Float) = 0.5
        _Gloss ("Highlight", Range(0, 1)) = 0.25
        _Shine ("Hard white shine (glossy plastic)", Range(0, 1)) = 0
        _Fresnel ("Light rim on the edges", Range(0, 1)) = 0
        _WorldUv ("Sample the texture by world position (beams)", Float) = 0
        _Split ("Hard light/shade split (the game's cannon)", Range(0, 1)) = 0
        _KeyDir ("Key light of the split (world, toward the light)", Vector) = (0.64, 0.7, -0.34, 0)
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            sampler2D _BaseMap;
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadeColor;
            half _AoStrength;
            half _Contact;
            float _ContactHeight;
            half _Gloss;
            half _Shine;
            half _Fresnel;
            float _WorldUv;
            half _Split;
            half4 _KeyDir;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
                half ao : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normal);
                // beams and cliffs: the stone pattern laid over the world, not stretched along each face
                float2 uv = lerp(input.uv, output.world.xz + output.world.y * 0.37, _WorldUv);
                output.uv = uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                output.ao = input.colour.r;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 albedo = tex2D(_BaseMap, input.uv).rgb * _BaseColor.rgb;
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.world));
                half3 n = normalize(input.normal);
                half ndl = saturate(dot(n, sun.direction));
                // the game's cannon: lit from the screen's upper left whatever the sun, and the lit and shaded sides
                // meet in a crisp line, not a long gradient (_Split 0 = off, the sun alone)
                half3 keyDir = normalize(_KeyDir.xyz);
                ndl = lerp(ndl, smoothstep(0.3, 0.6, dot(n, keyDir)), _Split);
                half shadow = lerp(0.45, 1.0, sun.shadowAttenuation);
                // baked occlusion, made a bit stronger so creases read at the playable's distance
                // never below a third: occlusion shades, it does not blacken
                half ao = lerp(0.34, 1.0, pow(saturate(input.ao), _AoStrength));
                // contact: darker toward the sand
                half contact = lerp(1.0 - _Contact, 1.0, saturate(input.world.y / _ContactHeight));
                // a lit side and a cool shaded side, never black
                half direct = ndl * shadow;
                half3 light = lerp(_ShadeColor.rgb * 0.62, half3(1.0, 0.97, 0.92) * (1.12 + 0.22 * _Split), direct);
                light += saturate(n.y) * 0.12;
                half3 colour = albedo * light * ao * contact;
                // a broad soft highlight, the plastic of the game's toys
                half3 toCamera = normalize(GetWorldSpaceViewDir(input.world));
                half3 halfway = normalize(lerp(sun.direction, keyDir, _Split) + toCamera);
                half spec = pow(saturate(dot(n, halfway)), 24.0) * _Gloss * shadow * ao;
                // the glossy plastic of the game's cannon: a small hard shine and a pale rim where the surface turns away
                half shine = pow(saturate(dot(n, halfway)), 110.0) * _Shine * shadow;
                half rim = pow(1.0 - saturate(dot(n, toCamera)), 3.0) * _Fresnel * ao;
                return half4(colour + spec + shine + rim * lerp(albedo, half3(1.0, 1.0, 1.0), 0.6), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(input.position);
                float3 normal = TransformObjectToWorldNormal(input.normal);
                float4 clip = TransformWorldToHClip(ApplyShadowBias(world, normal, _LightDirection));
                #if UNITY_REVERSED_Z
                    clip.z = min(clip.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    clip.z = max(clip.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return clip;
            }

            half4 Frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
