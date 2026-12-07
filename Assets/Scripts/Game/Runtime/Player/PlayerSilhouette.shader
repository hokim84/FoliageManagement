// The player seen through what hides it: drawn by two Render Objects features of the renderer (PC_Renderer,
// Mobile_Renderer) over the objects on the "Player" layer, after the opaques, with this material as their override.
//   Pass 0 "Mask": marks the pixels where the player shows (stencil bit 4), so its own arm or gun in front of its body
//                  never turns the body behind into a silhouette.
//   Pass 1 "Silhouette": where something stands more than _MinGap in front of the player (so grass at its feet does not
//                  count) and the player is not showing, paints a tinted, rim-lit silhouette once.
Shader "Planting Day/Player Silhouette"
{
    Properties
    {
        _Color ("Color (alpha: strength)", Color) = (0.45, 0.8, 1, 0.85)
        _Fill ("Fill (inside the outline)", Range(0, 1)) = 0.3
        _RimPower ("Rim Sharpness", Range(0.5, 8)) = 2
        _MinGap ("Min Gap (m): nearer things do not hide the player", Range(0, 2)) = 0.4
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Fill;
            half _RimPower;
            float _MinGap;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Mask"
            ZWrite Off
            ZTest LEqual
            ColorMask 0
            Cull Back
            Stencil { Ref 4 ReadMask 4 WriteMask 4 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes { float4 positionOS : POSITION; };

            float4 Vert(Attributes input) : SV_POSITION { return TransformObjectToHClip(input.positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "Silhouette"
            ZWrite Off
            ZTest Greater
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            // Not where the player shows; and once per pixel (two hidden parts overlapping do not darken).
            Stencil { Ref 4 ReadMask 4 WriteMask 4 Comp NotEqual Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalVS : TEXCOORD0;
                float3 positionVS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionVS = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz));
                // Slide the point towards the camera along its own view ray by the gap: it covers the same pixels, and the
                // "behind something" test (ZTest Greater) now only passes where that something is more than the gap nearer.
                float depth = max(-positionVS.z, 1e-4);
                float pulled = max(depth - _MinGap, _ProjectionParams.y * 1.01);
                positionVS *= pulled / depth;
                output.positionCS = TransformWViewToHClip(positionVS);
                output.positionVS = positionVS;
                output.normalVS = TransformWorldToViewDir(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 toCamera = normalize(-input.positionVS);
                half facing = saturate(abs(dot(normalize(input.normalVS), toCamera)));
                half rim = pow(1 - facing, _RimPower);
                return half4(_Color.rgb, _Color.a * lerp(_Fill, 1, rim));
            }
            ENDHLSL
        }
    }
}
