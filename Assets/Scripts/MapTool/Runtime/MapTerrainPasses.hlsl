#ifndef PLANTING_DAY_TERRAIN_PASSES_INCLUDED
#define PLANTING_DAY_TERRAIN_PASSES_INCLUDED

// Terrain Lit's vertex shader, splat mixing and lighting setup are reused; the fragment is ours so that
// parallax can move the layer UVs before they are sampled and the DepthNormals pass sees the same surface.
#include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitPasses.hlsl"
#include "MapTerrainSurface.hlsl"

half3 MapGeometricNormal(Varyings IN)
{
#if defined(_NORMALMAP) && !defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
    return normalize(IN.normal.xyz);
#elif defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
    float2 sampleCoords = (IN.uvMainAndLM.xy / _TerrainHeightmapRecipSize.zw + 0.5f) * _TerrainHeightmapRecipSize.xy;
    return TransformObjectToWorldNormal(normalize(SAMPLE_TEXTURE2D(_TerrainNormalmapTexture, sampler_TerrainNormalmapTexture, sampleCoords).rgb * 2 - 1));
#else
    return normalize(IN.normal);
#endif
}

// One terrain layer read through its hex frame: up to three rotated, shifted taps per texture.
// The tap weights come from the mask heights (or diffuse luminance), so diffuse, normal and mask blend identically.
void MapSampleLayer(TEXTURE2D_PARAM(diffuseMap, diffuseSampler), TEXTURE2D_PARAM(normalMap, normalSampler),
    TEXTURE2D_PARAM(maskMap, maskSampler), float2 st, float2 dx, float2 dy, MapHexFrame f, half hasMask,
    half normalScale, half4 maskScale, half4 maskOffset, out half4 diffuse, out half4 mask, out half3 normalTS)
{
    float3 pre = MapHexPreWeights(f.weight);
    half4 d[3] = { half4(0, 0, 0, 1), half4(0, 0, 0, 1), half4(0, 0, 0, 1) };
    half4 m[3] = { half4(0.5h, 0.5h, 0.5h, 0.5h), half4(0.5h, 0.5h, 0.5h, 0.5h), half4(0.5h, 0.5h, 0.5h, 0.5h) };
    half3 n[3] = { half3(0, 0, 1), half3(0, 0, 1), half3(0, 0, 1) };
#if defined(MAP_DEPTH_NORMALS_PASS)
    // Only smoothness and normals are written here; diffuse alpha matters only for layers without a mask.
    bool needDiffuse = hasMask < 0.5h;
#else
    bool needDiffuse = true;
#endif
    float3 detail = 0.5;
    float3 used = 0;
    UNITY_UNROLL for (int i = 0; i < 3; i++)
    {
        UNITY_BRANCH if (pre[i] > 0.002)
        {
            used[i] = 1;
            float2 uv = MapHexUV(f.tap[i], st);
            float2 gx = MapHexGrad(f.tap[i], dx), gy = MapHexGrad(f.tap[i], dy);
#ifdef _MASKMAP
            m[i] = lerp(m[i], SAMPLE_TEXTURE2D_GRAD(maskMap, maskSampler, uv, gx, gy), hasMask);
#endif
            if (needDiffuse)
                d[i] = SAMPLE_TEXTURE2D_GRAD(diffuseMap, diffuseSampler, uv, gx, gy);
#ifdef _NORMALMAP
            n[i] = MapHexUnrotateNormal(f.tap[i], UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(normalMap, normalSampler, uv, gx, gy), normalScale));
#endif
            detail[i] = hasMask > 0.5h ? m[i].b : dot(d[i].rgb, half3(0.299h, 0.587h, 0.114h));
        }
    }
    float3 w = MapHexBlendWeights(pre * used, detail);
    diffuse = d[0] * w.x + d[1] * w.y + d[2] * w.z;
    mask = (m[0] * w.x + m[1] * w.y + m[2] * w.z) * maskScale + maskOffset;
    normalTS = n[0] * w.x + n[1] * w.y + n[2] * w.z;
}

#define MAP_SAMPLE_LAYER(i, st, dx, dy, hasMaskValue) \
    MapSampleLayer(TEXTURE2D_ARGS(_Splat##i, sampler_Splat0), TEXTURE2D_ARGS(_Normal##i, sampler_Normal0), \
        TEXTURE2D_ARGS(_Mask##i, sampler_Mask0), st, dx, dy, frames.layer[i], hasMaskValue, _NormalScale##i, \
        _MaskMapRemapScale##i, _MaskMapRemapOffset##i, diffAlbedo[i], masks[i], normals[i])

MapGroundResult MapEvaluateGround(Varyings IN)
{
    MapGroundResult g = (MapGroundResult)0;
    half4 hasMask = half4(_LayerHasMask0, _LayerHasMask1, _LayerHasMask2, _LayerHasMask3);
    float2 splatUV = (IN.uvMainAndLM.xy * (_Control_TexelSize.zw - 1.0f) + 0.5f) * _Control_TexelSize.xy;
    half4 splatControl = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV);
    g.alpha = dot(splatControl, 1.0h);
    half4 layerWeights = splatControl / max(g.alpha, 1e-4h);

    // Hex frames and texcoord derivatives come from the unshifted texcoords, so parallax only slides the texture.
    float4 uv01 = IN.uvSplat01;
    float4 uv23 = IN.uvSplat23;
    MapLayerFrames frames = MapMakeLayerFrames(uv01, uv23, layerWeights);

    // Parallax: the terrain tangent frame follows world X (u) and Z (v) projected onto the surface.
    float3 toCamera = GetCameraPositionWS() - IN.positionWS;
    float cameraDistance = length(toCamera);
    half3 n = MapGeometricNormal(IN);
    half3 t = normalize(half3(1, 0, 0) - n * n.x);
    half3 b = normalize(cross(t, n));
    float3 v = toCamera / max(cameraDistance, 1e-4);
    float3 viewTS = float3(dot(v, t), dot(v, b), dot(v, n));
    float2 offset = MapParallaxOffset(viewTS, cameraDistance, uv01, uv23, frames, layerWeights, hasMask);
    uv01 += offset.xyxy * float4(_Splat0_ST.xy, _Splat1_ST.xy);
    uv23 += offset.xyxy * float4(_Splat2_ST.xy, _Splat3_ST.xy);

    // Layer textures: replaces Terrain Lit's ComputeMasks and the sampling half of SplatmapMix.
    half4 diffAlbedo[4] = { half4(0, 0, 0, 1), half4(0, 0, 0, 1), half4(0, 0, 0, 1), half4(0, 0, 0, 1) };
    half4 masks[4];
    half3 normals[4] = { half3(0, 0, 1), half3(0, 0, 1), half3(0, 0, 1), half3(0, 0, 1) };
    masks[0] = 0.5h * _MaskMapRemapScale0 + _MaskMapRemapOffset0;
    masks[1] = 0.5h * _MaskMapRemapScale1 + _MaskMapRemapOffset1;
    masks[2] = 0.5h * _MaskMapRemapScale2 + _MaskMapRemapOffset2;
    masks[3] = 0.5h * _MaskMapRemapScale3 + _MaskMapRemapOffset3;
    UNITY_BRANCH if (layerWeights.x > 0.004h)
        MAP_SAMPLE_LAYER(0, uv01.xy, frames.dx01.xy, frames.dy01.xy, hasMask.x);
    UNITY_BRANCH if (layerWeights.y > 0.004h)
        MAP_SAMPLE_LAYER(1, uv01.zw, frames.dx01.zw, frames.dy01.zw, hasMask.y);
    UNITY_BRANCH if (layerWeights.z > 0.004h)
        MAP_SAMPLE_LAYER(2, uv23.xy, frames.dx23.xy, frames.dy23.xy, hasMask.z);
    UNITY_BRANCH if (layerWeights.w > 0.004h)
        MAP_SAMPLE_LAYER(3, uv23.zw, frames.dx23.zw, frames.dy23.zw, hasMask.w);

#ifdef _TERRAIN_BLEND_HEIGHT
    if (_NumLayersCount <= 4)
    {
        // Boundary breakup: where layers mix, per-layer world-space noise is added to the blend heights so the
        // transition breaks into irregular patches instead of following the splat map's smooth, texel-aligned ramp.
        half4 blendMasks[4] = { masks[0], masks[1], masks[2], masks[3] };
        half mixed = 1 - max(max(layerWeights.x, layerWeights.y), max(layerWeights.z, layerWeights.w));
        UNITY_BRANCH if (_MapTiling.w > 0 && mixed > 0.005h)
        {
            float2 xz = GetAbsolutePositionWS(IN.positionWS).xz;
            float2 coarse = xz * 0.45, fine = xz * 1.7;
            half4 noise = (half4)(float4(
                MapSmoothNoise(coarse), MapSmoothNoise(coarse + 17.3), MapSmoothNoise(coarse + 41.9), MapSmoothNoise(coarse + 73.1)) * 0.7 + float4(
                MapSmoothNoise(fine), MapSmoothNoise(fine + 23.7), MapSmoothNoise(fine + 57.1), MapSmoothNoise(fine + 91.3)) * 0.3);
            half amount = _MapTiling.w * 0.9h;
            blendMasks[0].b += (noise.x - 0.5h) * amount;
            blendMasks[1].b += (noise.y - 0.5h) * amount;
            blendMasks[2].b += (noise.z - 0.5h) * amount;
            blendMasks[3].b += (noise.w - 0.5h) * amount;
        }
        HeightBasedSplatModify(splatControl, blendMasks);
    }
#endif

    // The mixing half of Terrain Lit's SplatmapMix, unchanged.
    half4 diffuseAlpha = half4(diffAlbedo[0].a, diffAlbedo[1].a, diffAlbedo[2].a, diffAlbedo[3].a);
    half4 smoothnessConstants = half4(_Smoothness0, _Smoothness1, _Smoothness2, _Smoothness3);
    half4 smoothnessSources = half4(_SmoothnessSource0, _SmoothnessSource1, _SmoothnessSource2, _SmoothnessSource3);
    half4 defaultSmoothness = smoothnessSources < 0.5h ? diffuseAlpha * smoothnessConstants :
                              (smoothnessSources < 1.5h ? diffuseAlpha : smoothnessConstants);
#ifndef _TERRAIN_BLEND_HEIGHT
    if (_NumLayersCount <= 4)
    {
        half4 opacityAsDensity = saturate((diffuseAlpha - (1 - splatControl)) * 20.0);
        opacityAsDensity += 0.001h * splatControl;
        half4 useOpacityAsDensityParam = half4(_DiffuseRemapScale0.w, _DiffuseRemapScale1.w, _DiffuseRemapScale2.w, _DiffuseRemapScale3.w);
        splatControl = lerp(opacityAsDensity, splatControl, useOpacityAsDensityParam);
    }
#endif
    half weight = dot(splatControl, 1.0h);
    splatControl /= (weight + HALF_MIN);

    half3 mixedDiffuse = 0;
    mixedDiffuse += diffAlbedo[0].rgb * _DiffuseRemapScale0.rgb * splatControl.r;
    mixedDiffuse += diffAlbedo[1].rgb * _DiffuseRemapScale1.rgb * splatControl.g;
    mixedDiffuse += diffAlbedo[2].rgb * _DiffuseRemapScale2.rgb * splatControl.b;
    mixedDiffuse += diffAlbedo[3].rgb * _DiffuseRemapScale3.rgb * splatControl.a;
    g.albedo = mixedDiffuse;

    g.normalTS = half3(0, 0, 1);
#if defined(_NORMALMAP)
    half3 nrm = splatControl.r * normals[0] + splatControl.g * normals[1] + splatControl.b * normals[2] + splatControl.a * normals[3];
    #if !HALF_IS_FLOAT
        nrm.z += half(0.01);
    #else
        nrm.z += 1e-5f;
    #endif
    g.normalTS = normalize(nrm);
#endif

    half4 defaultMetallic = half4(_Metallic0, _Metallic1, _Metallic2, _Metallic3);
    half4 defaultOcclusion = half4(_MaskMapRemapScale0.g, _MaskMapRemapScale1.g, _MaskMapRemapScale2.g, _MaskMapRemapScale3.g) +
                             half4(_MaskMapRemapOffset0.g, _MaskMapRemapOffset1.g, _MaskMapRemapOffset2.g, _MaskMapRemapOffset3.g);
    defaultSmoothness = lerp(defaultSmoothness, half4(masks[0].a, masks[1].a, masks[2].a, masks[3].a), hasMask);
    defaultMetallic = lerp(defaultMetallic, half4(masks[0].r, masks[1].r, masks[2].r, masks[3].r), hasMask);
    defaultOcclusion = lerp(defaultOcclusion, half4(masks[0].g, masks[1].g, masks[2].g, masks[3].g), hasMask);
    g.smoothness = dot(splatControl, defaultSmoothness);
    g.metallic = dot(splatControl, defaultMetallic);
    g.occlusion = dot(splatControl, defaultOcclusion);
    g.height = dot(splatControl, half4(
        lerp(0.5h, masks[0].b, hasMask.x), lerp(0.5h, masks[1].b, hasMask.y),
        lerp(0.5h, masks[2].b, hasMask.z), lerp(0.5h, masks[3].b, hasMask.w)));

    MapApplyWetGround(IN.positionWS, splatControl, cameraDistance, g);
    return g;
}

void MapSplatmapFragment(
    Varyings IN
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    )
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
#ifdef _ALPHATEST_ON
    ClipHoles(IN.uvMainAndLM.xy);
#endif
    MapGroundResult g = MapEvaluateGround(IN);

    InputData inputData;
    InitializeInputData(IN, g.normalTS, inputData);
    SetupTerrainDebugTextureData(inputData, IN.uvMainAndLM.xy);

    half3 albedo = g.albedo;
    half metallic = g.metallic;
    half smoothness = g.smoothness;
    half occlusion = g.occlusion;
#if defined(_DBUFFER)
    half3 specular = half3(0.0h, 0.0h, 0.0h);
    ApplyDecal(IN.clipPos, albedo, specular, inputData.normalWS, metallic, occlusion, smoothness);
#endif
    InitializeBakedGIData(IN, inputData);

    SurfaceData surface = (SurfaceData)0;
    surface.albedo = albedo;
    surface.metallic = metallic;
    surface.specular = half3(0, 0, 0);
    surface.smoothness = smoothness;
    surface.occlusion = occlusion;
    surface.alpha = g.alpha;
    surface.normalTS = g.normalTS;
    surface.clearCoatMask = g.clearCoat;
    surface.clearCoatSmoothness = g.clearCoatSmoothness;
    surface.emission = MapGroundGlint(inputData, g);

    half4 color = UniversalFragmentPBR(inputData, surface);
    SplatmapFinalColor(color, inputData.fogCoord);
    outColor = half4(color.rgb, 1.0h);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

// Normals and smoothness for SSAO and screen-space reflections, matching the lit surface.
void MapDepthNormalsFragment(
    Varyings IN
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    )
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
#ifdef _ALPHATEST_ON
    ClipHoles(IN.uvMainAndLM.xy);
#endif
    MapGroundResult g = MapEvaluateGround(IN);
    InputData inputData;
    InitializeInputData(IN, g.normalTS, inputData);
    half3 normalWS = NormalizeNormalPerPixel(inputData.normalWS);
#if defined(_GBUFFER_NORMALS_OCT)
    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
    outNormalWS = half4(PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5)), 0.0);
#else
    outNormalWS = half4(normalWS, 0.0);
#endif
#if defined(_WRITE_SMOOTHNESS)
    outNormalWS.a = max(g.smoothness, g.clearCoat * g.clearCoatSmoothness);
#endif
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
