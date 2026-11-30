#ifndef PLANTING_DAY_TERRAIN_SURFACE_INCLUDED
#define PLANTING_DAY_TERRAIN_SURFACE_INCLUDED

#include "MapTerrainTiling.hlsl"

// Ground parameters, set per terrain by MapGroundSurface through the splat MaterialPropertyBlock.
TEXTURE2D(_MapTrackMask);
SAMPLER(sampler_MapTrackMask);
float4 _MapTrackArea;     // xy: terrain origin XZ, zw: 1 / terrain size XZ
float4 _MapMudChannel;    // one-hot: which control channel is the wet mud layer
float4 _MapMudSurface;    // x: mud wetness, y: rut depth (m), z: track texel size, w: wetness of every other layer
float4 _MapGroundA;       // x: puddle level (0-1 of layer height), y: puddle edge softness, z: wet darkening, w: specular boost
float4 _MapGroundB;       // x: parallax depth (m), y: parallax fade distance (m), z: cavity darkening, w: ripple strength
float4 _MapGroundTint;    // rgb: mud tint, a: wet film (clear coat) strength
float4 _MapMacro;         // x: large-scale variation strength, y: scale (m), z: wetness influence, w: puddle level influence

float MapHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float MapValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3 - 2 * f);
    return lerp(lerp(MapHash(i), MapHash(i + float2(1, 0)), u.x),
                lerp(MapHash(i + float2(0, 1)), MapHash(i + 1), u.x), u.y);
}

// Value noise with quintic interpolation: no visible grid creases at large scales.
float MapSmoothNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * f * (f * (f * 6 - 15) + 10);
    return lerp(lerp(MapHash(i), MapHash(i + float2(1, 0)), u.x),
                lerp(MapHash(i + float2(0, 1)), MapHash(i + 1), u.x), u.y);
}

float TrackDepth(float2 uv)
{
    return SAMPLE_TEXTURE2D(_MapTrackMask, sampler_MapTrackMask, uv).r;
}

// Hex frames of the four layers plus the screen derivatives of their texcoords (taken once, outside any branch).
struct MapLayerFrames
{
    MapHexFrame layer[4];
    float4 dx01, dy01, dx23, dy23;
};

MapLayerFrames MapMakeLayerFrames(float4 uv01, float4 uv23, half4 weights)
{
    MapLayerFrames frames;
    frames.dx01 = ddx(uv01);
    frames.dy01 = ddy(uv01);
    frames.dx23 = ddx(uv23);
    frames.dy23 = ddy(uv23);
    frames.layer[0] = MapHexFrameAt(uv01.xy, _MapTilingRotation.x, _MapTilingCells.x);
    frames.layer[1] = MapHexFrameAt(uv01.zw, _MapTilingRotation.y, _MapTilingCells.y);
    frames.layer[2] = MapHexFrameAt(uv23.xy, _MapTilingRotation.z, _MapTilingCells.z);
    frames.layer[3] = MapHexFrameAt(uv23.zw, _MapTilingRotation.w, _MapTilingCells.w);
    return frames;
}

#define MAP_MAIN_TAP_HEIGHT(i, uv, dx, dy)     (SAMPLE_TEXTURE2D_GRAD(_Mask##i, sampler_Mask0, MapHexUV(frames.layer[i].main, uv + offset * _Splat##i##_ST.xy),         MapHexGrad(frames.layer[i].main, dx), MapHexGrad(frames.layer[i].main, dy)).b * _MaskMapRemapScale##i.b + _MaskMapRemapOffset##i.b)

// Combined layer height (mask blue channel) at the parallax-offset coordinate, read from each layer's dominant hex tap.
half MapLayerHeight(float2 offset, float4 uv01, float4 uv23, MapLayerFrames frames, half4 weights, half4 hasMask)
{
    half height = 0;
#ifdef _MASKMAP
    UNITY_BRANCH if (weights.x > 0.004h)
        height += weights.x * lerp(0.5h, MAP_MAIN_TAP_HEIGHT(0, uv01.xy, frames.dx01.xy, frames.dy01.xy), hasMask.x);
    UNITY_BRANCH if (weights.y > 0.004h)
        height += weights.y * lerp(0.5h, MAP_MAIN_TAP_HEIGHT(1, uv01.zw, frames.dx01.zw, frames.dy01.zw), hasMask.y);
    UNITY_BRANCH if (weights.z > 0.004h)
        height += weights.z * lerp(0.5h, MAP_MAIN_TAP_HEIGHT(2, uv23.xy, frames.dx23.xy, frames.dy23.xy), hasMask.z);
    UNITY_BRANCH if (weights.w > 0.004h)
        height += weights.w * lerp(0.5h, MAP_MAIN_TAP_HEIGHT(3, uv23.zw, frames.dx23.zw, frames.dy23.zw), hasMask.w);
#else
    height = 0.5h;
#endif
    return height;
}

// Parallax occlusion mapping in terrain texcoord space. viewTS: view direction with x along +X (u), y along +Z (v).
// Returns the texcoord offset to add to every layer (scaled per layer by its tiling).
float2 MapParallaxOffset(float3 viewTS, float viewDistance, float4 uv01, float4 uv23, MapLayerFrames frames, half4 weights, half4 hasMask)
{
    float depth = _MapGroundB.x;
    float fade = max(_MapGroundB.y, 0.01);
#if !defined(_MASKMAP)
    return 0;
#else
    if (depth <= 0 || _MapTrackArea.z <= 0 || viewDistance > fade)
        return 0;
    float strength = 1 - smoothstep(fade * 0.6, fade, viewDistance);
    int steps = (int)lerp(24, 8, saturate(viewDistance / fade));
    float stepSize = 1.0 / steps;
    // Meters the ray travels sideways per meter of depth, converted to terrain texcoords.
    float2 sweep = -viewTS.xy / max(viewTS.z, 0.2) * depth * strength * _MapTrackArea.zw;
    float2 delta = sweep * stepSize;

    float2 offset = 0, previousOffset = 0;
    float rayDepth = 0, previousRay = 0;
    float surfaceDepth = 1 - MapLayerHeight(offset, uv01, uv23, frames, weights, hasMask);
    float previousSurface = surfaceDepth;
    UNITY_LOOP for (int i = 0; i < steps && rayDepth < surfaceDepth; i++)
    {
        previousOffset = offset;
        previousRay = rayDepth;
        previousSurface = surfaceDepth;
        offset += delta;
        rayDepth += stepSize;
        surfaceDepth = 1 - MapLayerHeight(offset, uv01, uv23, frames, weights, hasMask);
    }
    // Interpolate the crossing between the last two samples.
    float before = previousSurface - previousRay;
    float after = surfaceDepth - rayDepth;
    float t = saturate(before / max(before - after, 1e-4));
    return lerp(previousOffset, offset, t);
#endif
}

struct MapGroundResult
{
    half3 albedo;
    half3 normalTS;
    half metallic;
    half smoothness;
    half occlusion;
    half alpha;
    half clearCoat;
    half clearCoatSmoothness;
    half height;
    half wet;
    half water;
};

// Wet mud, standing water in low spots, tint, cavity darkening, ripples and tyre ruts.
void MapApplyWetGround(float3 positionWS, half4 splatControl, float viewDistance, inout MapGroundResult g)
{
    float2 xz = GetAbsolutePositionWS(positionWS).xz;
    half mud = saturate(dot(splatControl, _MapMudChannel));
    half noise = (half)(MapValueNoise(xz / 7.0) * 0.65 + MapValueNoise(xz / 2.3) * 0.35);

    // Exaggerated depth: darken and occlude the low parts of the height map.
    half cavity = _MapGroundB.z;
    g.occlusion *= lerp(1.0h, saturate(0.3h + g.height * 0.9h), cavity);
    g.albedo *= lerp(1.0h, 0.55h + 0.45h * g.height, cavity * 0.6h);

    // Large-scale variation, tens of meters across: brightness, saturation, wetness and water level drift
    // so that wide views do not read as one uniform repeated material.
    half macro = 0;
    UNITY_BRANCH if (_MapMacro.x > 0)
    {
        float scale = max(_MapMacro.y, 1.0);
        macro = (half)(MapSmoothNoise(xz / scale) * 0.62 + MapSmoothNoise(xz / (scale * 2.7) + 31.7) * 0.38) * 2 - 1;
        half tone = (half)(MapSmoothNoise(xz / (scale * 0.6) + 71.3) * 2 - 1);
        half strength = _MapMacro.x;
        g.albedo *= 1 + strength * 0.35h * macro;
        half luminance = dot(g.albedo, half3(0.2126h, 0.7152h, 0.0722h));
        g.albedo = max(0, lerp(luminance.xxx, g.albedo, 1 + strength * 0.2h * tone));
        g.smoothness *= 1 - strength * 0.12h * macro;
    }

    half wetBase = max(mud * _MapMudSurface.x, (1 - mud) * _MapMudSurface.w);
    half wet = saturate(wetBase * (0.7h + 0.6h * noise) * (1 - 0.25h * _MapMacro.z * macro));
    g.albedo = lerp(g.albedo, g.albedo * _MapGroundTint.rgb, mud);
    g.albedo *= 1 - wet * _MapGroundA.z;
    g.smoothness = lerp(g.smoothness, 0.55h + 0.35h * wet, wet);

    // Water collects below the puddle level in the mud's own height map.
    // Darker (low macro) areas hold more water.
    half level = _MapGroundA.x > 0.001h ? _MapGroundA.x - 0.08h * _MapMacro.w * macro : 0;
    half softness = max(_MapGroundA.y, 0.01h);
    half puddleHeight = g.height + (noise - 0.5h) * 0.35h;
    half water = level > 0.001h ? smoothstep(0.0h, 1.0h, (level - puddleHeight) / softness) * saturate(mud * 2) : 0;
    g.albedo = lerp(g.albedo, g.albedo * 0.22h, water);
    g.smoothness = lerp(g.smoothness, 0.97h, water);
    g.occlusion = lerp(g.occlusion, 1.0h, water * 0.5h);
    g.normalTS = normalize(lerp(g.normalTS, half3(0, 0, 1), saturate(water + wet * 0.2h)));

    // Rain ripples on standing water.
    half ripple = _MapGroundB.w * water;
    UNITY_BRANCH if (ripple > 0.001h)
    {
        float t = _Time.y;
        float a = xz.x * 7.0 + t * 1.7, b = xz.y * 6.3 - t * 1.3, c = (xz.x + xz.y) * 5.1 + t * 2.1;
        float2 slope = float2(7.0 * cos(a) + 5.1 * cos(c), 6.3 * cos(b) + 5.1 * cos(c));
        g.normalTS.xy += (half2)(slope * 0.012) * ripple;
        g.normalTS = normalize(g.normalTS);
    }

    // Tyre ruts: a shallow negative height field, applied in tangent space so it also works on slopes.
    float2 uv = (xz - _MapTrackArea.xy) * _MapTrackArea.zw;
    half track = TrackDepth(uv) * mud;
    UNITY_BRANCH if (_MapMudSurface.y > 0 && _MapTrackArea.z > 0)
    {
        float texel = _MapMudSurface.z;
        float2 dx = float2(texel, 0);
        float2 dz = float2(0, texel);
        float2 gradient = float2(TrackDepth(uv + dx) - TrackDepth(uv - dx), TrackDepth(uv + dz) - TrackDepth(uv - dz));
        gradient *= _MapTrackArea.zw * (_MapMudSurface.y * mud / max(2 * texel, 0.0001));
        g.normalTS = normalize(g.normalTS + half3((half2)gradient, 0));
    }
    g.albedo *= 1 - track * 0.38h;
    g.smoothness = lerp(g.smoothness, 0.85h, track * 0.75h);
    g.occlusion *= 1 - track * 0.26h;

    g.wet = wet;
    g.water = water;
    g.clearCoat = saturate(max(wet * _MapGroundTint.a, water));
    g.clearCoatSmoothness = lerp(0.88h, 0.98h, water);

    // Specular anti-aliasing: far away the sub-pixel relief averages out, so a perfectly glossy
    // film would turn into a white mirror of the sky at grazing angles.
    half far = (half)saturate((viewDistance - 12.0) / 45.0);
    g.smoothness *= lerp(1.0h, lerp(0.7h, 0.92h, water), far);
    g.clearCoat *= lerp(1.0h, lerp(0.45h, 0.8h, water), far);
    g.clearCoatSmoothness *= lerp(1.0h, 0.85h, far);
}

// Extra, deliberately exaggerated reflection and sun glint on the wet film (specular boost above 1).
half3 MapGroundGlint(InputData inputData, MapGroundResult g)
{
    half boost = max(_MapGroundA.w - 1.0h, 0.0h) * g.clearCoat;
    // Strongest on standing water, a lighter sheen on the wet film.
    half environmentWeight = saturate(g.water + 0.3h * g.wet);
    UNITY_BRANCH if (boost <= 0.001h)
        return 0;
    half3 n = inputData.normalWS;
    half3 v = inputData.viewDirectionWS;
    half fresnel = 0.04h + 0.96h * pow(1 - saturate(dot(n, v)), 5);
    half3 reflected = reflect(-v, n);
    half3 environment = GlossyEnvironmentReflection(reflected, inputData.positionWS, 0.03h, 1.0h, inputData.normalizedScreenSpaceUV);
    Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
    half3 halfVector = SafeNormalize(mainLight.direction + v);
    half glint = pow(saturate(dot(n, halfVector)), 600.0h) * 30.0h;
    return boost * (environment * fresnel * environmentWeight * 0.6h + mainLight.color * mainLight.shadowAttenuation * glint * (0.2h + fresnel));
}

#endif
