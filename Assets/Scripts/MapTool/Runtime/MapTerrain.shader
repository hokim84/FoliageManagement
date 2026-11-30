Shader "Planting Day/Map Terrain"
{
    Properties
    {
        [HideInInspector] [ToggleUI] _EnableHeightBlend("Enable Height Blend", Float) = 1
        _HeightTransition("Height Transition", Range(0, 1)) = 0.18
        [HideInInspector] [PerRendererData] _NumLayersCount("Layer Count", Float) = 1
        [HideInInspector] _Control("Control", 2D) = "red" {}
        [HideInInspector] _Splat0("Layer 0", 2D) = "grey" {}
        [HideInInspector] _Splat1("Layer 1", 2D) = "grey" {}
        [HideInInspector] _Splat2("Layer 2", 2D) = "grey" {}
        [HideInInspector] _Splat3("Layer 3", 2D) = "grey" {}
        [HideInInspector] _Normal0("Normal 0", 2D) = "bump" {}
        [HideInInspector] _Normal1("Normal 1", 2D) = "bump" {}
        [HideInInspector] _Normal2("Normal 2", 2D) = "bump" {}
        [HideInInspector] _Normal3("Normal 3", 2D) = "bump" {}
        [HideInInspector] _Mask0("Mask 0", 2D) = "grey" {}
        [HideInInspector] _Mask1("Mask 1", 2D) = "grey" {}
        [HideInInspector] _Mask2("Mask 2", 2D) = "grey" {}
        [HideInInspector] _Mask3("Mask 3", 2D) = "grey" {}
        [HideInInspector] _Metallic0("Metallic 0", Float) = 0
        [HideInInspector] _Metallic1("Metallic 1", Float) = 0
        [HideInInspector] _Metallic2("Metallic 2", Float) = 0
        [HideInInspector] _Metallic3("Metallic 3", Float) = 0
        [HideInInspector] _Smoothness0("Smoothness 0", Float) = 0.2
        [HideInInspector] _Smoothness1("Smoothness 1", Float) = 0.2
        [HideInInspector] _Smoothness2("Smoothness 2", Float) = 0.2
        [HideInInspector] _Smoothness3("Smoothness 3", Float) = 0.2
        [HideInInspector] _MainTex("Base Map", 2D) = "grey" {}
        [HideInInspector] _BaseColor("Base Color", Color) = (1,1,1,1)
        [HideInInspector] _TerrainHolesTexture("Holes", 2D) = "white" {}
        [ToggleUI] _EnableInstancedPerPixelNormal("Instanced Per-Pixel Normal", Float) = 1
        [HideInInspector] _MapTrackMask("Track Mask", 2D) = "black" {}
        [HideInInspector] _MapTrackArea("Track Area", Vector) = (0,0,0,0)
        [HideInInspector] _MapMudChannel("Mud Layer Channel", Vector) = (0,0,0,0)
        [HideInInspector] _MapMudSurface("Wetness, Depth, Texel Size, Other Wetness", Vector) = (0,0,1,0)
        [HideInInspector] _MapGroundA("Puddle Level, Softness, Darkening, Specular Boost", Vector) = (0,0.05,0.25,1)
        [HideInInspector] _MapGroundB("Parallax Depth, Fade, Cavity, Ripple", Vector) = (0,15,0,0)
        [HideInInspector] _MapGroundTint("Mud Tint, Wet Film", Vector) = (1,1,1,0)
        [HideInInspector] _MapTiling("Anti-tiling Strength, Contrast, Cells per Tile, Boundary Breakup", Vector) = (0,0.5,0.7,0)
        [HideInInspector] _MapTilingRotation("Per-layer Rotation Range", Vector) = (0.35,0.35,0.35,0.35)
        [HideInInspector] _MapTilingCells("Per-layer Hex Cells per Tile", Vector) = (0.7,0.7,0.7,0.7)
        [HideInInspector] _MapMacro("Macro Strength, Scale, Wetness, Puddles", Vector) = (0,28,0,0)
    }

    SubShader
    {
        Tags { "Queue" = "Geometry-100" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "TerrainCompatible" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SplatmapVert
            #pragma fragment MapSplatmapFragment
            #pragma multi_compile_fragment _ _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            #pragma shader_feature_local_fragment _TERRAIN_BLEND_HEIGHT
            #pragma shader_feature_local _MASKMAP
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _TERRAIN_INSTANCED_PERPIXEL_NORMAL

            // Wet films and standing water use URP's clear coat layer.
            #define _CLEARCOAT 1
            #define _METALLICSPECGLOSSMAP 1
            #define _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A 1
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "MapTerrainPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SplatmapVert
            #pragma fragment MapDepthNormalsFragment
            #pragma multi_compile_fragment _ _ALPHATEST_ON
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            #pragma shader_feature_local_fragment _TERRAIN_BLEND_HEIGHT
            #pragma shader_feature_local _MASKMAP
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _TERRAIN_INSTANCED_PERPIXEL_NORMAL

            #define _METALLICSPECGLOSSMAP 1
            #define _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A 1
            #define MAP_DEPTH_NORMALS_PASS 1
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "MapTerrainPasses.hlsl"
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Terrain/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Terrain/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Terrain/Lit/SceneSelectionPass"
        UsePass "Universal Render Pipeline/Terrain/Lit/Meta"
        UsePass "Hidden/Nature/Terrain/Utilities/PICKING"
    }

    Dependency "AddPassShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Add Pass)"
    Dependency "BaseMapShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Base Pass)"
    Dependency "BaseMapGenShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Basemap Gen)"
    CustomEditor "UnityEditor.Rendering.Universal.TerrainLitShaderGUI"
    Fallback "Hidden/Universal Render Pipeline/FallbackError"
}
