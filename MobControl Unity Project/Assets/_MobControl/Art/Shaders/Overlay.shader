// Flat transparent decals laid on the ground: the foam along the shore, the soft shadows under the cannon, the tower,
// the rocks and the palms. Texture x colour x vertex colour, no lighting, drawn after the opaque ground with a small
// depth offset so they never z-fight with it. Plain URP HLSL for WebGL2 (Luna).
Shader "MobControl/Overlay"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _BaseColor ("Colour", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            Name "Overlay"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _BaseColor;

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 colour : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                output.colour = input.colour * _BaseColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return tex2D(_MainTex, input.uv) * input.colour;
            }
            ENDHLSL
        }
    }
}
