#ifndef BOTD_LIT_PASSES_INCLUDED
#define BOTD_LIT_PASSES_INCLUDED

// Passes for BotD/Lit. Define one of BOTD_PASS_FORWARD, BOTD_PASS_SHADOWCASTER, BOTD_PASS_DEPTHONLY,
// BOTD_PASS_DEPTHNORMALS or BOTD_PASS_META before including this file.
// Every pass runs the wind so shadows and depth match the animated mesh.

#include "Assets/Shaders/BotD/BotD_LitInput.hlsl"

#if defined(BOTD_PASS_FORWARD) || defined(BOTD_PASS_DEPTHNORMALS) || defined(BOTD_PASS_META)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#endif
#if defined(BOTD_PASS_FORWARD)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#endif
#if defined(BOTD_PASS_SHADOWCASTER)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
    float3 _LightDirection;
    float3 _LightPosition;
#endif
#if defined(BOTD_PASS_META)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"
#endif

#if defined(BOTD_PASS_FORWARD) || defined(BOTD_PASS_DEPTHNORMALS) || defined(BOTD_PASS_META) || defined(_ALPHATEST_ON)
    #define BOTD_NEEDS_SURFACE
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    float4 color      : COLOR;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    float4 uv3        : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
#if defined(BOTD_NEEDS_SURFACE)
    float4 uv         : TEXCOORD0;   // xy: base UV, zw: detail UV
    float2 uv0        : TEXCOORD1;   // raw UV for the bark peel mask
    float4 color      : COLOR;
#endif
#if defined(BOTD_PASS_FORWARD) || defined(BOTD_PASS_DEPTHNORMALS)
    float3 positionWS : TEXCOORD2;
    float3 normalWS   : TEXCOORD3;
    float4 tangentWS  : TEXCOORD4;
#endif
#if defined(BOTD_PASS_FORWARD)
    half4 fogFactorAndVertexLight : TEXCOORD5;
    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
    float4 shadowCoord : TEXCOORD6;
    #endif
    DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 7);
    #ifdef DYNAMICLIGHTMAP_ON
    float2 dynamicLightmapUV : TEXCOORD8;
    #endif
    #ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion : TEXCOORD9;
    #endif
#endif
#if defined(BOTD_PASS_META) && defined(EDITOR_VISUALIZATION)
    float2 VizUV      : TEXCOORD5;
    float4 LightCoord : TEXCOORD6;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings BotDLitVertex(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionOS = input.positionOS.xyz;
    float3 normalOS = input.normalOS;
    BotDApplyWind(positionOS, normalOS, input.color, input.uv3);

    float3 positionWS = TransformObjectToWorld(positionOS);
    float3 normalWS = TransformObjectToWorldNormal(normalOS);

#if defined(BOTD_NEEDS_SURFACE)
    output.uv = float4(BotDBaseUV(input.uv0), BotDDetailUV(input.uv0));
    output.uv0 = input.uv0;
    output.color = input.color;
#endif

#if defined(BOTD_PASS_FORWARD) || defined(BOTD_PASS_DEPTHNORMALS)
    output.positionWS = positionWS;
    output.normalWS = normalWS;
    output.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w);
#endif

#if defined(BOTD_PASS_SHADOWCASTER)
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
        float3 lightDirectionWS = normalize(_LightPosition - positionWS);
    #else
        float3 lightDirectionWS = _LightDirection;
    #endif
    output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
#elif defined(BOTD_PASS_META)
    output.positionCS = UnityMetaVertexPosition(positionOS, input.uv1, input.uv2, unity_LightmapST, unity_DynamicLightmapST);
    #ifdef EDITOR_VISUALIZATION
        UnityEditorVizData(positionOS, input.uv0, input.uv1, input.uv2, output.VizUV, output.LightCoord);
    #endif
#else
    output.positionCS = TransformWorldToHClip(positionWS);
#endif

#if defined(BOTD_PASS_FORWARD)
    half fogFactor = 0;
    #if !defined(_FOG_FRAGMENT)
        fogFactor = ComputeFogFactor(output.positionCS.z);
    #endif
    output.fogFactorAndVertexLight = half4(fogFactor, VertexLighting(positionWS, normalWS));
    OUTPUT_LIGHTMAP_UV(input.uv1, unity_LightmapST, output.staticLightmapUV);
    #ifdef DYNAMICLIGHTMAP_ON
        output.dynamicLightmapUV = input.uv2 * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
    #endif
    OUTPUT_SH4(positionWS, normalWS, GetWorldSpaceNormalizeViewDir(positionWS), output.vertexSH, output.probeOcclusion);
    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        VertexPositionInputs vertexInput = (VertexPositionInputs)0;
        vertexInput.positionWS = positionWS;
        vertexInput.positionCS = output.positionCS;
        output.shadowCoord = GetShadowCoord(vertexInput);
    #endif
#endif
    return output;
}

#if defined(BOTD_NEEDS_SURFACE)
BotDSurface BotDSurfaceFromVaryings(Varyings input, out float3x3 tangentToWorld)
{
    #if defined(BOTD_PASS_FORWARD) || defined(BOTD_PASS_DEPTHNORMALS)
        tangentToWorld = BotDTangentToWorld(input.normalWS, input.tangentWS);
    #else
        tangentToWorld = float3x3(1, 0, 0, 0, 1, 0, 0, 0, 1);
    #endif
    return BotDEvaluateSurface(input.uv.xy, input.uv.zw, input.uv0, input.color, tangentToWorld);
}
#endif

// ---------------------------------------------------------------------------
#if defined(BOTD_PASS_FORWARD)

void BotDInitializeInputData(Varyings input, float3 normalTS, float3x3 tangentToWorld, out InputData inputData)
{
    inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    float crossSign = (input.tangentWS.w > 0.0 ? 1.0 : -1.0) * GetOddNegativeScale();
    float3 bitangent = crossSign * cross(input.normalWS, input.tangentWS.xyz);
    inputData.tangentToWorld = half3x3(input.tangentWS.xyz, bitangent, input.normalWS);
    inputData.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, inputData.tangentToWorld));
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        inputData.shadowCoord = input.shadowCoord;
    #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
        inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
    #else
        inputData.shadowCoord = float4(0, 0, 0, 0);
    #endif
    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactorAndVertexLight.x);
    inputData.vertexLighting = input.fogFactorAndVertexLight.yzw;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
    #if defined(DEBUG_DISPLAY)
        #if defined(DYNAMICLIGHTMAP_ON)
            inputData.dynamicLightmapUV = input.dynamicLightmapUV;
        #endif
        #if defined(LIGHTMAP_ON)
            inputData.staticLightmapUV = input.staticLightmapUV;
        #else
            inputData.vertexSH = input.vertexSH;
        #endif
        #if defined(USE_APV_PROBE_OCCLUSION)
            inputData.probeOcclusion = input.probeOcclusion;
        #endif
        inputData.positionCS = input.positionCS;
    #endif

    #if defined(_SCREEN_SPACE_IRRADIANCE)
        inputData.bakedGI = SAMPLE_GI(_ScreenSpaceIrradiance, input.positionCS.xy, inputData.normalWS);
    #elif defined(DYNAMICLIGHTMAP_ON)
        inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.dynamicLightmapUV, input.vertexSH, inputData.normalWS);
        inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
    #elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
        inputData.bakedGI = SAMPLE_GI(input.vertexSH, GetAbsolutePositionWS(inputData.positionWS), inputData.normalWS,
            inputData.viewDirectionWS, input.positionCS.xy, input.probeOcclusion, inputData.shadowMask);
    #else
        inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, inputData.normalWS);
        inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
    #endif
}

#if defined(_MATERIAL_FEATURE_TRANSMISSION)

// Light passing through a thin leaf from behind. HDRP's wrapped Lambert on the reversed normal.
half3 BotDTransmitLight(Light light, half3 normalWS)
{
    const half wrap = 0.5;
    half backNdotL = -dot(normalWS, light.direction);
    half wrapped = saturate((backNdotL + wrap) / ((1.0 + wrap) * (1.0 + wrap)));
    return light.color * (light.distanceAttenuation * light.shadowAttenuation * wrapped);
}

// Transmission for every light, plus the sky seen through the back of the leaf.
half3 BotDTransmission(InputData inputData, half3 albedo, half occlusion)
{
    half3 transmittance = _TransmissionColor.rgb * _TransmissionStrength;
    half4 shadowMask = CalculateShadowMask(inputData);
    uint meshRenderingLayers = GetMeshRenderingLayer();
    half3 light = 0;

    Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, shadowMask);
    #ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
    #endif
        light += BotDTransmitLight(mainLight, inputData.normalWS);

    #if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light additional = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(additional.layerMask, meshRenderingLayers))
        #endif
            light += BotDTransmitLight(additional, inputData.normalWS);
    }
    #endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light additional = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(additional.layerMask, meshRenderingLayers))
        #endif
            light += BotDTransmitLight(additional, inputData.normalWS);
    LIGHT_LOOP_END
    #endif

    #if !defined(LIGHTMAP_ON)
    light += SampleSH(-inputData.normalWS) * occlusion;
    #endif
    return albedo * transmittance * light;
}

#endif

void BotDLitFragment(Varyings input, FRONT_FACE_TYPE cullFace : FRONT_FACE_SEMANTIC, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    // Back faces of double-sided foliage bend their normal as HDRP did (Flip, Mirror or None).
    float3 doubleSided = IS_FRONT_VFACE(cullFace, true, false) ? float3(1, 1, 1) : BotDDoubleSidedConstants();
    input.normalWS *= doubleSided.z;

    float3x3 tangentToWorld;
    BotDSurface s = BotDSurfaceFromVaryings(input, tangentToWorld);
    s.normalTS.xy *= doubleSided.xy;

#if defined(_ALPHATEST_ON)
    half alpha = AlphaDiscard(s.alpha, _AlphaCutoff);
#else
    half alpha = 1.0;
#endif

    InputData inputData;
    BotDInitializeInputData(input, s.normalTS, tangentToWorld, inputData);
    SETUP_DEBUG_TEXTURE_DATA(inputData, input.uv.xy);

    float3 viewNormalWS = TransformTangentToWorld(s.normalTS, tangentToWorld, true);
    float smoothness = BotDViewAngleSmoothness(s.smoothness, viewNormalWS, inputData.viewDirectionWS);

    SurfaceData surface = (SurfaceData)0;
    surface.albedo = s.albedo;
    surface.metallic = saturate(s.metallic);
    surface.specular = 0;
    surface.smoothness = saturate(smoothness);
    surface.occlusion = s.occlusion;
    surface.emission = 0;
    surface.alpha = saturate(alpha);
    surface.normalTS = s.normalTS;
    surface.clearCoatMask = 0;
    surface.clearCoatSmoothness = 1;

#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surface, inputData);
#endif

    half4 color = UniversalFragmentPBR(inputData, surface);
#if defined(_MATERIAL_FEATURE_TRANSMISSION)
    color.rgb += BotDTransmission(inputData, surface.albedo, surface.occlusion);
#endif
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    color.a = OutputAlpha(color.a, false);
    outColor = color;
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif

// ---------------------------------------------------------------------------
#if defined(BOTD_PASS_SHADOWCASTER) || defined(BOTD_PASS_DEPTHONLY)

half4 BotDDepthFragment(Varyings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if defined(_ALPHATEST_ON)
    float3x3 tangentToWorld;
    BotDSurface s = BotDSurfaceFromVaryings(input, tangentToWorld);
    AlphaDiscard(s.alpha, _AlphaCutoff);
#endif
#if defined(BOTD_PASS_DEPTHONLY)
    return input.positionCS.z;
#else
    return 0;
#endif
}

#endif

// ---------------------------------------------------------------------------
#if defined(BOTD_PASS_DEPTHNORMALS)

void BotDDepthNormalsFragment(Varyings input, FRONT_FACE_TYPE cullFace : FRONT_FACE_SEMANTIC, out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float3 doubleSided = IS_FRONT_VFACE(cullFace, true, false) ? float3(1, 1, 1) : BotDDoubleSidedConstants();
    input.normalWS *= doubleSided.z;

    float3x3 tangentToWorld;
    BotDSurface s = BotDSurfaceFromVaryings(input, tangentToWorld);
    s.normalTS.xy *= doubleSided.xy;
#if defined(_ALPHATEST_ON)
    AlphaDiscard(s.alpha, _AlphaCutoff);
#endif

    float crossSign = (input.tangentWS.w > 0.0 ? 1.0 : -1.0) * GetOddNegativeScale();
    float3 bitangent = crossSign * cross(input.normalWS, input.tangentWS.xyz);
    float3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(s.normalTS, half3x3(input.tangentWS.xyz, bitangent, input.normalWS)));

#if defined(_GBUFFER_NORMALS_OCT)
    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
    outNormalWS = half4(PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5)), 0.0);
#else
    outNormalWS = half4(normalWS, 0.0);
#endif
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif

// ---------------------------------------------------------------------------
#if defined(BOTD_PASS_META)

half4 BotDMetaFragment(Varyings input) : SV_Target
{
    float3x3 tangentToWorld;
    BotDSurface s = BotDSurfaceFromVaryings(input, tangentToWorld);
#if defined(_ALPHATEST_ON)
    AlphaDiscard(s.alpha, _AlphaCutoff);
#endif
    BRDFData brdfData;
    half alpha = 1.0;
    InitializeBRDFData(s.albedo, saturate(s.metallic), half3(0, 0, 0), saturate(s.smoothness), alpha, brdfData);
    MetaInput metaInput = (MetaInput)0;
    metaInput.Albedo = brdfData.diffuse + brdfData.specular * brdfData.roughness * 0.5;
    metaInput.Emission = 0;
#ifdef EDITOR_VISUALIZATION
    metaInput.VizUV = input.VizUV;
    metaInput.LightCoord = input.LightCoord;
#endif
    return UnityMetaFragment(metaInput);
}

#endif

#endif
