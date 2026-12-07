// Procedural 3D grass for Terrain details (Paint Details → Add Detail Mesh, Use GPU Instancing). Solid blades, no alpha
// clip: the silhouette is the geometry. Wind sways it all the time; a shock wave (PWTA.MapTool.GrassShockwave) lays it
// down in a ring travelling out from an impact. Every pass bends the blades with the same GrassDeform.
Shader "Planting Day/Procedural Grass"
{
    Properties
    {
        [Header(Colour)]
        _RootColor("Root Colour", Color) = (0.16, 0.21, 0.09, 1)
        _TipColor("Tip Colour", Color) = (0.42, 0.50, 0.22, 1)
        _DryTipColor("Dry Patch Tip Colour", Color) = (0.55, 0.53, 0.28, 1)
        _GradientPower("Root to Tip Gradient", Range(0.3, 3)) = 1.2
        _RootDarkening("Root Darkening", Range(0, 1)) = 0.35
        _BladeValueJitter("Per-blade Value Jitter", Range(0, 0.2)) = 0.04
        _PatchTint("Dry Patch Amount", Range(0, 1)) = 0.25
        _PatchScale("Dry Patch Size (m)", Float) = 7
        _Smoothness("Smoothness", Range(0, 1)) = 0.28
        _Translucency("Back-light Translucency", Range(0, 2)) = 0.45
        _NormalUpBlend("Normal Towards Sky", Range(0, 1)) = 0.55

        [Header(Wind)]
        _WindDirection("Wind Direction (world XZ)", Vector) = (0.8, 0.6, 0, 0)
        _WindStrength("Wind Lean (rad)", Range(0, 1)) = 0.18
        _WindGustScale("Gust Size (m)", Float) = 6
        _WindGustSpeed("Gust Travel Speed (m/s)", Float) = 2.5
        _WindSway("Sway (rad)", Range(0, 0.5)) = 0.07
        _WindSwayFrequency("Sway Frequency (Hz)", Range(0.05, 3)) = 0.9
        _MaxBend("Max Bend (rad)", Range(0.2, 1.5)) = 1.3

        [Header(Seen From Above)]
        _TopViewLean("Lean Seen From Above (rad)", Range(0, 1.2)) = 0.9
        _TopViewFrom("Leans From Camera Pitch (deg)", Range(0, 90)) = 35
        _TopViewFull("Full Lean At Camera Pitch (deg)", Range(0, 90)) = 75

        [Header(Shock Wave Response)]
        _ShockBend("Lean at Strength 1 (rad)", Range(0, 1.5)) = 1.1
        _ShockRebound("Rebound (fraction of lean)", Range(0, 0.6)) = 0.2
        _ShockRecoveryHz("Recovery Frequency (Hz)", Range(0.2, 4)) = 1.4
        _ShockFadeStart("Fade From (fraction of max radius)", Range(0, 1)) = 0.6

        [Header(Characters)]
        _PushBend("Character Push Lean (rad)", Range(0, 1.5)) = 0.9
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassForwardVertex
            #pragma fragment GrassForwardFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #define GRASS_FORWARD_PASS 1
            #include "ProceduralGrassPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassShadowVertex
            #pragma fragment GrassShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #define GRASS_SHADOW_PASS 1
            #include "ProceduralGrassPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassDepthVertex
            #pragma fragment GrassDepthFragment
            #pragma multi_compile_instancing
            #define GRASS_DEPTH_PASS 1
            #include "ProceduralGrassPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassDepthNormalsVertex
            #pragma fragment GrassDepthNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #define GRASS_DEPTH_NORMALS_PASS 1
            #include "ProceduralGrassPasses.hlsl"
            ENDHLSL
        }
    }

    Fallback Off
}
