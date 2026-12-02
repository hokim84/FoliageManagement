// Hand-written URP port of the BotD Shader Graphs (BotD_Graph_Lit, BotD_Graph_Lit_Tessellation,
// BotD_Graph_Lit_TranslucentAlphaCutoff). One shader covers all three:
//   - opaque materials:      Alpha Clip off
//   - foliage cards/leaves:  Alpha Clip on, Alpha To Mask on, Cull Off, Transmission on
// Property and keyword names match the graphs, so swapping the shader keeps every material value.
// The foliage section restores what HDRP did for these assets and the graphs lost in URP:
// double-sided leaves with HDRP's back-face normal modes, and light transmitted through the leaf.
// Surface logic: BotD_LitInput.hlsl. Passes: BotD_LitPasses.hlsl.
Shader "BotD/Lit"
{
    Properties
    {
        [Header(Surface)]
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clip", Float) = 0
        _AlphaCutoff("Alpha Cutoff", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        [ToggleUI] _AlphaToMask("Alpha To Mask", Float) = 0

        [Header(Foliage)]
        [Enum(Flip, 0, Mirror, 1, None, 2)] _DoubleSidedNormalMode("Back Face Normal Mode", Float) = 1
        [Toggle(_MATERIAL_FEATURE_TRANSMISSION)] _Transmission("Transmission", Float) = 0
        _TransmissionColor("Transmission Color", Color) = (1, 1, 1, 1)
        _TransmissionStrength("Transmission Strength", Range(0, 2)) = 0.75

        [Header(Base)]
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _BaseColorMap("Base Color Map", 2D) = "white" {}
        _BaseColorMap_ST("Tiling Offset", Vector) = (1, 1, 0, 0)
        _SmoothnessViewAngleOffset("Smoothness View Angle Offset", Range(0, 1)) = 0
        _NormalScale("Normal Scale", Float) = 1
        [KeywordEnum(Tangent Space, Object Space)] _NORMALMAPSPACE("Normal Map Space", Float) = 0
        [Normal][NoScaleOffset] _NormalMap("Normal Map", 2D) = "bump" {}
        [NoScaleOffset] _NormalMapOS("Normal Map OS", 2D) = "white" {}
        [NoScaleOffset] _BentNormalMap("Bent Normal Map (unused)", 2D) = "white" {}

        [Header(Mask Map)]
        [Toggle(_MASKMAP)] _MASKMAP("Use Mask Map", Float) = 0
        [NoScaleOffset] _MaskMap("Mask Map", 2D) = "white" {}
        _MetallicRemapMin("Metallic Remap Min", Range(0, 1)) = 0
        _MetallicRemapMax("Metallic Remap Max", Range(0, 1)) = 1
        _SmoothnessRemapMin("Smoothness Remap Min", Range(0, 1)) = 0
        _SmoothnessRemapMax("Smoothness Remap Max", Range(0, 1)) = 1
        _AORemapMin("AO Remap Min", Range(0, 1)) = 0
        _AORemapMax("AO Remap Max", Range(0, 1)) = 1
        _Metallic("Metallic", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0

        [Header(Detail)]
        [KeywordEnum(OFF, DetailMap ANySNx _Builtin_, Peeled DetailMap _Forest4_)] _DETAILMODE("Detail Mode", Float) = 0
        _DetailSmoothnessScale("Detail Smoothness Scale", Range(0, 2)) = 1
        _DetailNormalScale("Detail Normal Scale", Range(0, 2)) = 1
        _DetailAlbedoScale("Detail Albedo Scale", Range(0, 2)) = 1
        [ToggleUI] _LinkDetailsWithBase("Lock Tiling", Float) = 1
        [NoScaleOffset] _DetailMap("Detail Map", 2D) = "grey" {}
        _DetailMap_ST("Detail Tiling Offset", Vector) = (1, 1, 0, 0)
        [NoScaleOffset] _DetailMask("Detail Mask", 2D) = "white" {}
        _DetailMask_ST("Detail Mask ST", Vector) = (0, 0, 0, 0)
        _PeeledBarkColor("Peeled Bark Color", Color) = (1, 1, 1, 1)
        _PeeledBarkColorAlt("Peeled Bark Color Alt", Color) = (0.9, 0.9, 1, 1)
        _PeeledBarkUVRangeScale("Peeled Bark UV Range Scale", Vector) = (0, 1, 2, 0)

        [Header(Tree Occlusion (not applied yet))]
        [ToggleUI] _USETREEOCCLUSION("UseTreeOcclusion", Float) = 0
        _TreeAO("TreeAO", Float) = 1
        _TreeAOBias("TreeAOBias", Float) = 0.1
        _TreeAO2("TreeAO2", Float) = 2.4
        _TreeAOBias2("TreeAOBias2", Float) = 0.35
        _TreeDO("TreeDO", Float) = 7.5
        _TreeDOBias("TreeDOBias", Float) = 0
        _TreeDO2("TreeDO2", Float) = 5
        _TreeDOBias2("TreeDOBias2", Float) = 0
        _Tree12Width("Tree12Width", Float) = 10

        [Header(Wind)]
        [KeywordEnum(OFF, SINGLE_PIVOT_COLOR, HIERARCHY_PIVOT, PROCEDURAL_BRANCH)] _ANIM("Wind Mode", Float) = 0
        _WindElasticityLvlB("Wind Elasticity Lvl B", Range(0, 1)) = 0.2
        _WindRangeLvlB("Wind Range Lvl B", Range(0.1, 100)) = 0.4
        _WindElasticityLvl0("Wind Elasticity Lvl 0", Range(0, 5)) = 0.096
        _WindRangeLvl0("Wind Range Lvl 0", Range(0.1, 20)) = 1.5
        _WindElasticityLvl1("Wind Elasticity Lvl 1", Range(0, 5)) = 0.06
        _WindRangeLvl1("Wind Range Lvl 1", Range(0.1, 5)) = 0.6
        _WindFlutterElasticity("Wind Flutter Elasticity", Range(0, 1)) = 0.5
        _WindFlutterPhase("Wind Flutter Phase", Range(1, 150)) = 21.2
        _WindFlutterScale("Wind Flutter Scale", Range(0, 0.5)) = 0.026
        _WindFlutterPeriodScale("Wind Flutter Period Scale", Range(0, 3)) = 0.823
        [ToggleUI] _WindFakeSingleObjectPivot("Wind Fake Single Object Pivot", Float) = 0

        [Header(Shock wave response)]
        // How this plant reacts to FoliageShockwave. Trees are heavy and slow, grass is light and quick.
        _ShockResponse("Shock Amplitude", Range(0, 4)) = 1
        _ShockDamping("Shock Damping (higher settles faster)", Range(0.2, 6)) = 1
        _ShockFrequencyScale("Shock Frequency Scale", Range(0.3, 4)) = 1

        [Header(Character interaction)]
        // How strongly FoliageInteractor objects (characters, vehicles) push this plant aside. 0 = never.
        _InteractionResponse("Character Push", Range(0, 3)) = 0

        [Header(Unused HDRP inputs kept for the materials)]
        [NoScaleOffset] _ThicknessMap("Thickness Map", 2D) = "white" {}
        [NoScaleOffset] _HeightMap("Height Map", 2D) = "white" {}
        _HeightAmplitude("Height Amplitude", Float) = 0
        _HeightCenter("Height Center", Float) = 0.5

        [HideInInspector] _QueueOffset("_QueueOffset", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "UniversalMaterialType" = "Lit"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #pragma target 2.0
        #pragma shader_feature_local _ALPHATEST_ON
        #pragma shader_feature_local_vertex _ANIM_OFF _ANIM_SINGLE_PIVOT_COLOR _ANIM_HIERARCHY_PIVOT _ANIM_PROCEDURAL_BRANCH
        #pragma multi_compile_instancing
        #pragma instancing_options renderinglayer
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On
            Blend One Zero
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma vertex BotDLitVertex
            #pragma fragment BotDLitFragment

            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _NORMALMAPSPACE_TANGENT_SPACE _NORMALMAPSPACE_OBJECT_SPACE
            #pragma shader_feature_local_fragment _DETAILMODE_OFF _DETAILMODE_DETAILMAP_ANYSNX__BUILTIN_ _DETAILMODE_PEELED_DETAILMAP__FOREST4_
            #pragma shader_feature_local_fragment _MATERIAL_FEATURE_TRANSMISSION

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            #define BOTD_PASS_FORWARD
            #include "Assets/Shaders/BotD/BotD_LitPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex BotDLitVertex
            #pragma fragment BotDDepthFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define BOTD_PASS_SHADOWCASTER
            #include "Assets/Shaders/BotD/BotD_LitPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex BotDLitVertex
            #pragma fragment BotDDepthFragment
            #define BOTD_PASS_DEPTHONLY
            #include "Assets/Shaders/BotD/BotD_LitPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma vertex BotDLitVertex
            #pragma fragment BotDDepthNormalsFragment
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _NORMALMAPSPACE_TANGENT_SPACE _NORMALMAPSPACE_OBJECT_SPACE
            #pragma shader_feature_local_fragment _DETAILMODE_OFF _DETAILMODE_DETAILMAP_ANYSNX__BUILTIN_ _DETAILMODE_PEELED_DETAILMAP__FOREST4_
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #define BOTD_PASS_DEPTHNORMALS
            #include "Assets/Shaders/BotD/BotD_LitPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex BotDLitVertex
            #pragma fragment BotDMetaFragment
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _NORMALMAPSPACE_TANGENT_SPACE _NORMALMAPSPACE_OBJECT_SPACE
            #pragma shader_feature_local_fragment _DETAILMODE_OFF _DETAILMODE_DETAILMAP_ANYSNX__BUILTIN_ _DETAILMODE_PEELED_DETAILMAP__FOREST4_
            #pragma shader_feature EDITOR_VISUALIZATION
            #define BOTD_PASS_META
            #include "Assets/Shaders/BotD/BotD_LitPasses.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
