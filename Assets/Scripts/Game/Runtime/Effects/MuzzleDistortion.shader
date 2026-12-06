// A muzzle blast: a ragged shell of bent air on a camera-facing quad. It redraws the opaque picture (URP's Opaque
// Texture) shoved outwards, so the air seems to burst from the muzzle. The shell is never round: its radius, thickness
// and strength wobble around it (a different pattern every shot, from _Seed), turbulence churns it, broken lobes leave
// gaps, a hazy body fills it, and it reaches further forward along the shot (_Direction) than back.
// MuzzleDistortion.cs drives it per shot through a MaterialPropertyBlock: _Ring (shell radius, share of the quad's half
// size), _Fade (strength envelope), _Strength (meters the picture is pushed), _Width (shell thickness, share of the
// quad), _Ragged (0 round … 1 torn), _Seed (per-shot phases) and _Direction (the shot, world space).
// The quad's object scale is its half size in meters; the vertex stage turns it to face the camera, so it never lags a
// camera that moves after the effect ticks. Things in front of it hide it (depth test) and are never bent into it (the
// depth texture is checked where it samples), and it draws early among transparent things, so bullet trails and sparks
// stay on top.
Shader "Planting Day/Muzzle Distortion"
{
    Properties
    {
        _Ring ("Shell radius (share of the quad)", Range(0, 1)) = 0.4
        _Fade ("Fade", Range(0, 1)) = 1
        _Strength ("Strength (meters)", Float) = 0.1
        _Width ("Shell width (share of the quad)", Range(0.02, 1)) = 0.16
        _Ragged ("Ragged (0 round, 1 torn)", Range(0, 1)) = 0.7
        _Stretch ("Forward reach (share)", Range(0, 0.8)) = 0.35
        _Body ("Haze inside the shell", Range(0, 1)) = 0.35
        _Seed ("Seed (phases)", Vector) = (0.3, 1.7, 4.1, 2.9)
        _Direction ("Shot direction (world)", Vector) = (0, 0, 1, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Distortion"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Ring;
                float _Fade;
                float _Strength;
                float _Width;
                float _Ragged;
                float _Stretch;
                float _Body;
                float4 _Seed;
                float4 _Direction;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 quad : TEXCOORD0;       // -1..1 across the quad (view-aligned: x right, y up)
                float3 positionVS : TEXCOORD1; // the point on the quad in view space
                float2 shotVS : TEXCOORD2;     // the shot direction on screen; its length is how much it crosses the view
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 centerWS = TransformObjectToWorld(float3(0, 0, 0));
                float halfSize = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float3 centerVS = TransformWorldToView(centerWS);
                float3 positionVS = centerVS + float3(input.positionOS.xy * halfSize, 0);
                output.positionCS = TransformWViewToHClip(positionVS);
                output.quad = input.positionOS.xy;
                output.positionVS = positionVS;
                output.shotVS = TransformWorldToViewDir(_Direction.xyz, false).xy;
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // Smooth value noise, 0..1.
            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), u.x), u.y);
            }

            // A wobble around the circle, -1..1, periodic in the angle, different for every seed.
            float Wobble(float angle, float4 phase)
            {
                return sin(3 * angle + phase.x) * 0.45 + sin(5 * angle + phase.y) * 0.3 + sin(9 * angle + phase.z) * 0.25;
            }

            // A view-space point as a 0..1 screen position (the same convention for both points, so only the difference counts).
            float2 ScreenOf(float3 positionVS)
            {
                float4 clip = TransformWViewToHClip(positionVS);
                return ComputeScreenPos(clip).xy / clip.w;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 q = input.quad;
                float d0 = length(q);

                // The blast's own frame: it reaches further along the shot than back (less where the shot points at the camera).
                float crossing = length(input.shotVS);
                float2 forward = crossing > 1e-3 ? input.shotVS / crossing : float2(1, 0);
                float along = dot(q, forward);
                float side = dot(q, float2(-forward.y, forward.x));
                float stretch = _Stretch * saturate(crossing * 1.5);
                along *= along > 0 ? 1 - stretch : 1 + stretch;
                float d = length(float2(along, side));
                float angle = atan2(side, along);

                // A torn shell: wobbling radius and thickness, churning turbulence, lobes with gaps between them.
                float2 drift = _Seed.xy * 7.13 + _Ring * 3.0;
                float churn = Noise(q * 3.2 + drift) * 2 - 1;
                float wobble = Wobble(angle, _Seed);
                float radius = _Ring * (1 + _Ragged * (0.32 * wobble + 0.18 * churn));
                float width = _Width * (1 + _Ragged * 0.6 * Wobble(angle * 1.3 + 1.7, _Seed.yzwx));
                float x = (d - radius) / max(width, 1e-3);
                float shell = exp(-x * x);
                float lobes = saturate(0.5 + 0.9 * Wobble(angle + 0.8, _Seed.wzyx));
                shell *= lerp(1, lobes, _Ragged);
                // The hot body inside the shell shimmers, weaker than the front.
                float body = _Body * saturate(1 - d / max(radius, 1e-3)) * Noise(q * 6.0 + drift.yx);

                // Nothing at the quad's border; nothing at the very centre (no direction to push).
                float edge = saturate((1 - d0) * 5) * saturate(d0 * 8);
                float amount = (shell + body) * edge * _Fade;

                // Pushed outwards, thrown off course by the turbulence.
                float2 outward = d0 > 1e-4 ? q / d0 : float2(0, 0);
                float2 jitter = float2(Noise(q * 5.0 + drift + 11.0), Noise(q * 5.0 + drift + 29.0)) * 2 - 1;
                float2 push = normalize(outward + _Ragged * 0.7 * jitter + 1e-5);

                float3 pushedVS = input.positionVS + float3(push * _Strength * amount, 0);
                float2 shift = ScreenOf(pushedVS) - ScreenOf(input.positionVS);
                float2 here = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 uv = here - shift;
                // Never pull in what stands in front of the blast (a roof edge, the shooter's arm): there, no bending.
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                if (sceneDepth < -input.positionVS.z - 0.05)
                    uv = here;
                half3 color = SampleSceneColor(uv);
                // Where the blast is not, the quad is not either: what was drawn there stays.
                return half4(color, saturate(amount * 3));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
