#ifndef PROCEDURAL_GRASS_PASSES_INCLUDED
#define PROCEDURAL_GRASS_PASSES_INCLUDED

// Vertex and fragment programs of "Planting Day/Procedural Grass". Every pass moves the blade with GrassDeform
// (ProceduralGrassDeform.hlsl); only what each pass writes differs.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    half4 _RootColor;
    half4 _TipColor;
    half4 _DryTipColor;
    half _GradientPower;
    half _RootDarkening;
    half _BladeValueJitter;
    half _PatchTint;
    float _PatchScale;
    half _Smoothness;
    half _Translucency;
    half _NormalUpBlend;
    float4 _WindDirection;
    float _WindStrength;
    float _WindGustScale;
    float _WindGustSpeed;
    float _WindSway;
    float _WindSwayFrequency;
    float _MaxBend;
    float _ShockBend;
    float _ShockRebound;
    float _ShockRecoveryHz;
    float _ShockFadeStart;
    float _PushBend;
    float _TopViewLean;
    float _TopViewFrom;
    float _TopViewFull;
CBUFFER_END

#include "ProceduralGrassDeform.hlsl"

struct GrassAttributes
{
    float4 positionOS    : POSITION;
    float3 normalOS      : NORMAL;
    float4 rootAndHeight : TEXCOORD2;
    float4 bladeData     : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

// ---------------------------------------------------------------------------------------------------------------------
// Forward
// ---------------------------------------------------------------------------------------------------------------------
#if defined(GRASS_FORWARD_PASS)

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct GrassVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    float2 blade      : TEXCOORD2; // height 0..1, random 0..1
    half   fogFactor  : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

GrassVaryings GrassForwardVertex(GrassAttributes input)
{
    GrassVaryings output = (GrassVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    GrassBlade blade = GrassDeform(input.positionOS.xyz, input.normalOS, input.rootAndHeight, input.bladeData);
    output.positionWS = blade.positionWS;
    output.normalWS = GrassShadingNormal(blade.normalWS);
    output.positionCS = TransformWorldToHClip(blade.positionWS);
    output.blade = float2(blade.height01, blade.random01);
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
    return output;
}

half3 GrassAlbedo(float3 positionWS, float height01, float random01)
{
    // Root to tip: a quiet value step, not a colour change per blade.
    half3 tip = _TipColor.rgb;
    // Broad patches (metres across) lean a little towards the dry tip colour.
    half patch = GrassNoise(positionWS.xz / max(_PatchScale, 0.1));
    tip = lerp(tip, _DryTipColor.rgb, smoothstep(0.45, 0.9, patch) * _PatchTint);
    half3 albedo = lerp(_RootColor.rgb, tip, pow(saturate(height01), _GradientPower));
    // Deep in the clump the blades shade each other.
    albedo *= lerp(1.0 - _RootDarkening, 1.0, smoothstep(0.0, 0.45, height01));
    albedo *= 1.0 + (random01 - 0.5) * 2.0 * _BladeValueJitter;
    return albedo;
}

half4 GrassForwardFragment(GrassVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    InputData inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    inputData.positionCS = input.positionCS;
    inputData.normalWS = NormalizeNormalPerPixel(input.normalWS);
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
    inputData.bakedGI = SampleSH(inputData.normalWS);
    inputData.shadowMask = half4(1, 1, 1, 1);

    SurfaceData surface = (SurfaceData)0;
    surface.albedo = GrassAlbedo(input.positionWS, input.blade.x, input.blade.y);
    surface.metallic = 0;
    surface.specular = half3(0, 0, 0);
    surface.smoothness = _Smoothness;
    surface.normalTS = half3(0, 0, 1);
    surface.occlusion = 1;
    surface.alpha = 1;

    half4 color = UniversalFragmentPBR(inputData, surface);

    // Sun through the blades: towards the light the upper blade glows a little.
    Light sun = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
    half back = pow(saturate(dot(inputData.viewDirectionWS, -sun.direction)), 4.0);
    color.rgb += surface.albedo * sun.color * (sun.shadowAttenuation * sun.distanceAttenuation) * back * _Translucency * input.blade.x;

    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    color.a = 1;
    return color;
}

#endif

// ---------------------------------------------------------------------------------------------------------------------
// ShadowCaster
// ---------------------------------------------------------------------------------------------------------------------
#if defined(GRASS_SHADOW_PASS)

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float3 _LightDirection;
float3 _LightPosition;

struct GrassShadowVaryings
{
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

GrassShadowVaryings GrassShadowVertex(GrassAttributes input)
{
    GrassShadowVaryings output = (GrassShadowVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);

    GrassBlade blade = GrassDeform(input.positionOS.xyz, input.normalOS, input.rootAndHeight, input.bladeData);
    float3 normalWS = normalize(blade.normalWS);
#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 lightDirectionWS = normalize(_LightPosition - blade.positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif
    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(blade.positionWS, normalWS, lightDirectionWS));
    output.positionCS = ApplyShadowClamping(positionCS);
    return output;
}

half4 GrassShadowFragment(GrassShadowVaryings input) : SV_Target
{
    return 0;
}

#endif

// ---------------------------------------------------------------------------------------------------------------------
// DepthOnly
// ---------------------------------------------------------------------------------------------------------------------
#if defined(GRASS_DEPTH_PASS)

struct GrassDepthVaryings
{
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

GrassDepthVaryings GrassDepthVertex(GrassAttributes input)
{
    GrassDepthVaryings output = (GrassDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    GrassBlade blade = GrassDeform(input.positionOS.xyz, input.normalOS, input.rootAndHeight, input.bladeData);
    output.positionCS = TransformWorldToHClip(blade.positionWS);
    return output;
}

half GrassDepthFragment(GrassDepthVaryings input) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    return input.positionCS.z;
}

#endif

// ---------------------------------------------------------------------------------------------------------------------
// DepthNormals (SSAO and other screen-space effects)
// ---------------------------------------------------------------------------------------------------------------------
#if defined(GRASS_DEPTH_NORMALS_PASS)

struct GrassDepthNormalsVaryings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS   : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

GrassDepthNormalsVaryings GrassDepthNormalsVertex(GrassAttributes input)
{
    GrassDepthNormalsVaryings output = (GrassDepthNormalsVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    GrassBlade blade = GrassDeform(input.positionOS.xyz, input.normalOS, input.rootAndHeight, input.bladeData);
    output.positionCS = TransformWorldToHClip(blade.positionWS);
    output.normalWS = GrassShadingNormal(blade.normalWS);
    return output;
}

void GrassDepthNormalsFragment(GrassDepthNormalsVaryings input
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

#if defined(_GBUFFER_NORMALS_OCT)
    float3 normalWS = normalize(input.normalWS);
    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
    outNormalWS = half4(PackFloat2To888(remappedOctNormalWS), 0.0);
#else
    outNormalWS = half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
#endif

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif

#endif
