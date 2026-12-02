#ifndef BOTD_LIT_INPUT_INCLUDED
#define BOTD_LIT_INPUT_INCLUDED

// Material inputs and surface evaluation for BotD/Lit.
// Hand-written port of the Shader Graphs BotD_Graph_Lit, BotD_Graph_Lit_Tessellation and
// BotD_Graph_Lit_TranslucentAlphaCutoff (identical logic; the last one adds alpha clipping).
// Property names match the graphs so materials keep their values when the shader is swapped.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _BaseColor;
    float4 _BaseColorMap_ST;
    float4 _DetailMap_ST;
    float4 _DetailMask_ST;
    float4 _PeeledBarkColor;
    float4 _PeeledBarkColorAlt;
    float4 _PeeledBarkUVRangeScale;
    float _AlphaCutoff;
    float _Metallic;
    float _MetallicRemapMin;
    float _MetallicRemapMax;
    float _Smoothness;
    float _SmoothnessRemapMin;
    float _SmoothnessRemapMax;
    float _SmoothnessViewAngleOffset;
    float _AORemapMin;
    float _AORemapMax;
    float _NormalScale;
    float _LinkDetailsWithBase;
    float _DetailAlbedoScale;
    float _DetailNormalScale;
    float _DetailSmoothnessScale;
    // Tree occlusion parameters are kept for the materials; the graphs never used them in URP.
    float _TreeAO;
    float _TreeAOBias;
    float _TreeAO2;
    float _TreeAOBias2;
    float _TreeDO;
    float _TreeDOBias;
    float _TreeDO2;
    float _TreeDOBias2;
    float _Tree12Width;
    // Wind parameters, read by BotD_Wind_ShaderGraph.cginc.
    float _WindElasticityLvlB;
    float _WindRangeLvlB;
    float _WindElasticityLvl0;
    float _WindRangeLvl0;
    float _WindElasticityLvl1;
    float _WindRangeLvl1;
    float _WindFlutterElasticity;
    float _WindFlutterPhase;
    float _WindFlutterScale;
    float _WindFlutterPeriodScale;
    float _WindFakeSingleObjectPivot;
    // Per-plant response to shock waves: amplitude, damping and frequency multipliers.
    float _ShockResponse;
    float _ShockDamping;
    float _ShockFrequencyScale;
    // How strongly characters and vehicles push the plant aside (FoliageInteraction). 0 = never.
    float _InteractionResponse;
    // Double-sided foliage and transmission, replacing what HDRP did for these materials.
    float4 _TransmissionColor;
    float _TransmissionStrength;
    float _DoubleSidedNormalMode;
CBUFFER_END

TEXTURE2D(_BaseColorMap);   SAMPLER(sampler_BaseColorMap);
TEXTURE2D(_MaskMap);        SAMPLER(sampler_MaskMap);
TEXTURE2D(_NormalMap);      SAMPLER(sampler_NormalMap);
TEXTURE2D(_NormalMapOS);    SAMPLER(sampler_NormalMapOS);
TEXTURE2D(_DetailMap);      SAMPLER(sampler_DetailMap);
TEXTURE2D(_DetailMask);     SAMPLER(sampler_DetailMask);

#define BOTD_SHOCK_RESPONSE float3(_ShockResponse, _ShockDamping, _ShockFrequencyScale)
#define BOTD_INTERACTION_RESPONSE _InteractionResponse
#include "Assets/Shaders/BotD/BotD_Wind_ShaderGraph.cginc"

#define BOTD_OBJECT_POSITION_WS GetAbsolutePositionWS(UNITY_MATRIX_M._m03_m13_m23)

// ---------------------------------------------------------------------------
// Vertex: wind and texture coordinates
// ---------------------------------------------------------------------------

// Applies the baked wind animation. positionOS/normalOS are replaced in place.
// uv3 holds the pivot data and the vertex color the pivot color, as baked by the BotD tools.
void BotDApplyWind(inout float3 positionOS, inout float3 normalOS, float4 vertexColor, float4 uv3)
{
    float3 positionWS = GetAbsolutePositionWS(TransformObjectToWorld(positionOS));
    float3 normalWS = TransformObjectToWorldNormal(normalOS);
    float3 animatedPositionWS;
    float3 animatedNormalWS;
    APPLY_VEGETATION_ANIM_TIMENUDGE_float(positionWS, normalWS, uv3.xyz, vertexColor.xyz, BOTD_OBJECT_POSITION_WS,
        _TimeParameters.x, unity_DeltaTime.x, animatedPositionWS, animatedNormalWS);
    positionOS = TransformWorldToObject(GetCameraRelativePositionWS(animatedPositionWS));
    normalOS = TransformWorldToObjectDir(animatedNormalWS, true);
}

float2 BotDBaseUV(float2 uv0)
{
    return uv0 * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
}

// With "Lock Tiling" the detail tiling is multiplied by, and its offset added to, the base tiling.
float2 BotDDetailUV(float2 uv0)
{
    float4 st = _LinkDetailsWithBase != 0
        ? float4(_BaseColorMap_ST.xy * _DetailMap_ST.xy, _BaseColorMap_ST.zw + _DetailMap_ST.zw)
        : _DetailMap_ST;
    return uv0 * st.xy + st.zw;
}

// ---------------------------------------------------------------------------
// Fragment: surface
// ---------------------------------------------------------------------------

struct BotDSurface
{
    float3 albedo;
    float alpha;
    float3 normalTS;
    float metallic;
    float smoothness;   // before the view angle offset
    float occlusion;
};

// Shader Graph's Normal Strength node.
float3 BotDNormalStrength(float3 n, float strength)
{
    return float3(n.xy * strength, lerp(1.0, n.z, saturate(strength)));
}

// Shader Graph's reoriented normal blend.
float3 BotDNormalBlendReoriented(float3 a, float3 b)
{
    float3 t = a + float3(0.0, 0.0, 1.0);
    float3 u = b * float3(-1.0, -1.0, 1.0);
    return (t / t.z) * dot(t, u) - u;
}

// BotD_DetailAlbedoBlend: pushes the albedo towards black or white in sqrt space.
float3 BotDDetailAlbedoBlend(float3 baseColor, float detail, float scale, float mask)
{
    float3 target = detail < 0.0 ? 0.0 : 1.0;
    float weight = saturate(abs(detail) * scale);
    float3 c = lerp(sqrt(baseColor), target, weight * weight);
    return lerp(baseColor, saturate(c * c), mask);
}

// BotD_DetailSmoothnessBlend.
float BotDDetailSmoothnessBlend(float smoothness, float detail, float scale, float mask)
{
    float target = detail < 0.0 ? 0.0 : 1.0;
    float s = saturate(lerp(smoothness, target, saturate(abs(detail) * scale)));
    return lerp(smoothness, s, mask);
}

// BotD_ProceduralBarkPeel: peels the bark where the vertex color and the detail mask allow it.
void BotDBarkPeel(float2 uv0, float4 vertexColor, float4 detail,
    inout float3 albedo, inout float3 normalTS, float3 detailNormalTS, inout float occlusion, inout float smoothness)
{
    float2 maskUV = uv0 * _DetailMask_ST.xy + _DetailMask_ST.zw;
    float4 mask = SAMPLE_TEXTURE2D(_DetailMask, sampler_DetailMask, maskUV);
    float4 range = _PeeledBarkUVRangeScale;
    float height = saturate((range.x + maskUV.y) / (dot(frac(BOTD_OBJECT_POSITION_WS), range.zwz) + range.y));
    float peel = vertexColor.r * mask.g < height ? 1.0 : 0.0;
    float alt = mask.r > 0.5 ? 1.0 : 0.0;

    float4 peelColor = lerp(_PeeledBarkColor, _PeeledBarkColorAlt, alt);
    float brightness = lerp(1.0, 2.0 * saturate(detail.r * _DetailAlbedoScale), peel);
    albedo = lerp(albedo, peelColor.rgb, peel) * brightness;
    normalTS = lerp(normalTS, detailNormalTS, peel);
    occlusion = lerp(occlusion, 1.0, peel);
    smoothness = lerp(lerp(smoothness, 1.0, peel), saturate(detail.g * _DetailSmoothnessScale), peel);
}

// tangentToWorld rows are the world tangent, bitangent and normal, as Shader Graph builds them.
BotDSurface BotDEvaluateSurface(float2 uv, float2 detailUV, float2 uv0, float4 vertexColor, float3x3 tangentToWorld)
{
    BotDSurface s;

    float4 baseColor = _BaseColor * SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, uv);
    float4 detail = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, detailUV);
    float4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);

#if defined(_MASKMAP)
    float detailMask = mask.b;
    float metallic = lerp(_MetallicRemapMin, _MetallicRemapMax, mask.r);
    float occlusion = lerp(_AORemapMin, _AORemapMax, mask.g);
    float smoothness = lerp(_SmoothnessRemapMin, _SmoothnessRemapMax, mask.a);
#else
    float detailMask = 1.0;
    float metallic = _Metallic;
    float occlusion = 1.0;
    float smoothness = _Smoothness;
#endif

#if defined(_NORMALMAPSPACE_OBJECT_SPACE)
    float3 normalOS = UnpackNormalRGB(SAMPLE_TEXTURE2D(_NormalMapOS, sampler_NormalMapOS, uv));
    float3 normalWS = normalize(mul(normalOS, (float3x3)UNITY_MATRIX_I_M));
    float3 normalTS = TransformWorldToTangent(normalWS, tangentToWorld, true);
#else
    float3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));
#endif
    normalTS = BotDNormalStrength(normalTS, _NormalScale);

    s.alpha = baseColor.a;
    s.metallic = metallic;

#if defined(_DETAILMODE_OFF)
    s.albedo = baseColor.rgb;
    s.normalTS = normalTS;
    s.smoothness = smoothness;
    s.occlusion = occlusion;
#else
    // Detail normal: AG holds XY, Z is reconstructed.
    float2 detailXY = float2(detail.a, detail.g) * 2.0 - 1.0;
    float3 detailNormalTS = normalize(float3(detailXY, sqrt(1.0 - saturate(dot(detailXY, detailXY)))));
    detailNormalTS = BotDNormalStrength(detailNormalTS, _DetailNormalScale * detailMask);

    s.albedo = BotDDetailAlbedoBlend(baseColor.rgb, detail.r * 2.0 - 1.0, _DetailAlbedoScale, detailMask);
    s.normalTS = BotDNormalBlendReoriented(normalTS, detailNormalTS);
    s.smoothness = BotDDetailSmoothnessBlend(smoothness, detail.b * 2.0 - 1.0, _DetailSmoothnessScale, detailMask);
    s.occlusion = occlusion;
    #if defined(_DETAILMODE_PEELED_DETAILMAP__FOREST4_)
        BotDBarkPeel(uv0, vertexColor, detail, s.albedo, s.normalTS, detailNormalTS, s.occlusion, s.smoothness);
    #endif
#endif
    return s;
}

// Smoothness rises towards grazing view angles.
float BotDViewAngleSmoothness(float smoothness, float3 normalWS, float3 viewDirWS)
{
    return min(smoothness + _SmoothnessViewAngleOffset * (1.0 - dot(normalWS, viewDirWS)), 1.0);
}

// How a back face bends its normal, with HDRP's values for _DoubleSidedNormalMode:
// 0 Flip (whole normal negated), 1 Mirror (mirrored through the surface), 2 None (normal kept).
// x, y scale the tangent-space normal; z scales the geometric normal.
float3 BotDDoubleSidedConstants()
{
    if (_DoubleSidedNormalMode < 0.5) return float3(-1, -1, -1);
    if (_DoubleSidedNormalMode < 1.5) return float3(1, 1, -1);
    return float3(1, 1, 1);
}

// Builds the tangent frame the way Shader Graph does for its fragment inputs.
float3x3 BotDTangentToWorld(float3 normalWS, float4 tangentWS)
{
    float renorm = 1.0 / length(normalWS);
    float crossSign = (tangentWS.w > 0.0 ? 1.0 : -1.0) * GetOddNegativeScale();
    float3 bitangent = crossSign * cross(normalWS, tangentWS.xyz);
    return float3x3(renorm * tangentWS.xyz, renorm * bitangent, renorm * normalWS);
}

#endif
