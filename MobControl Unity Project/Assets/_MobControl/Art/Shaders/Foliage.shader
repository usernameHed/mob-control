// Palm leaves and other plants: the colour times the vertex colour (darker toward the trunk, a lighter rib), lit
// softly from both sides (a leaf is thin: its back glows too), the sun's shadow received. Plain URP HLSL for WebGL2.
Shader "MobControl/Foliage"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.6, 0.85, 0.35, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off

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

            half4 _BaseColor;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
                half4 colour : TEXCOORD1;
                float3 world : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.colour = input.colour;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.world));
                half3 n = normalize(input.normal);
                // both faces: a leaf seen from below is lit through
                // a soft wrap: the game's fronds read smooth, not as lit and dark facets
                // cartoon: two flat tones with a soft step, as the game's foliage
                half light = lerp(0.8, 1.0, smoothstep(0.25, 0.45, abs(dot(n, sun.direction))));
                half shadow = lerp(0.62, 1.0, sun.shadowAttenuation);
                half3 colour = _BaseColor.rgb * input.colour.rgb * light * shadow;
                return half4(colour, 1.0);
            }
            ENDHLSL
        }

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
