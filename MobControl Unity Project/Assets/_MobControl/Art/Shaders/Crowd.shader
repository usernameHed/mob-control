// The crowd, drawn and animated on the graphics chip. The mesh holds up to 128 soldiers in their rest pose, uploaded
// once; each frame the CPU only sends one float4 per soldier (_Units: x, z, run phase in radians, size). Arms and legs
// swing around their joint (stored per vertex), the body bobs. A size of 0 hides a soldier.
// Plain URP HLSL for WebGL2 (Luna): no instancing, no constant buffers of our own, no textures.
Shader "MobControl/Crowd"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.15, 0.42, 1, 1)
        _Ambient ("Ambient", Color) = (0.32, 0.36, 0.45, 1)
        _Facing ("Facing (1 up the lane, -1 toward the camera)", Float) = 1
        _Swing ("Swing (radians)", Float) = 0.7
        _Bob ("Bob (metres)", Float) = 0.06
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
            half4 _Ambient;
            float _Facing;
            float _Swing;
            float _Bob;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 swing : TEXCOORD0; // x: -1, 0 or 1 (which way the limb swings), y: the soldier's index
                float2 joint : TEXCOORD1; // the joint's height and depth in the rest pose
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                float4 unit = _Units[(int)input.swing.y];
                float stride = sin(unit.z);

                // Turn the limb around its joint, around the side axis (forward and back).
                float angle = _Swing * input.swing.x * stride;
                float c = cos(angle);
                float s = sin(angle);
                float2 yz = input.position.yz - input.joint;
                float3 position = float3(input.position.x, yz.x * c - yz.y * s + input.joint.x, yz.x * s + yz.y * c + input.joint.y);
                float3 normal = float3(input.normal.x, input.normal.y * c - input.normal.z * s, input.normal.y * s + input.normal.z * c);

                // Up twice per stride, once per foot.
                position.y += abs(stride) * _Bob;
                position.xz *= _Facing;
                normal.xz *= _Facing;
                position = position * unit.w + float3(unit.x, 0.0, unit.y);

                Varyings output;
                output.position = TransformWorldToHClip(position);
                output.normal = normal;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Light sun = GetMainLight();
                half light = saturate(dot(normalize(input.normal), sun.direction));
                return half4(_BaseColor.rgb * (sun.color * light + _Ambient.rgb), 1.0);
            }
            ENDHLSL
        }
    }
}
