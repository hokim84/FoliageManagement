#ifndef PLANTING_DAY_TERRAIN_TILING_INCLUDED
#define PLANTING_DAY_TERRAIN_TILING_INCLUDED

// Hex-tiling (Mikkelsen 2022, "Practical Real-Time Hex-Tiling"). The layer texcoord plane is split into a triangle
// grid; each grid vertex owns a hex cell whose copy of the texture is randomly shifted and rotated about the cell
// centre. Three cells overlap every point and are blended with sharpened, height-weighted barycentrics, so the
// texture no longer repeats on a regular lattice.
float4 _MapTiling;          // x: anti-tiling strength (0 = off, scales the random rotation), y: blend contrast (0-1), z: hex cells per texture tile, w: layer boundary breakup
float4 _MapTilingRotation;  // per layer: rotation range as a fraction of +-180 degrees (low for directional textures such as ruts)
float4 _MapTilingCells;     // per layer: hex cells per texture tile (fewer, larger cells keep directional features long)

struct MapHexTap
{
    float2x2 rotation;
    float2 pivot;
    float2 shift;
};

struct MapHexFrame
{
    MapHexTap tap[3];
    MapHexTap main;    // the tap with the largest barycentric weight; parallax marches this one only
    float3 weight;     // barycentric weights of the three taps (sum 1)
};

float2 MapHexHash(float2 p)
{
    float2 r = mul(float2x2(127.1, 311.7, 269.5, 183.3), p);
    return frac(sin(r) * 43758.5453);
}

MapHexTap MapHexIdentity()
{
    MapHexTap t;
    t.rotation = float2x2(1, 0, 0, 1);
    t.pivot = 0;
    t.shift = 0;
    return t;
}

MapHexTap MapHexMakeTap(float2 vertex, float cells, float rotationRange)
{
    MapHexTap t;
    float angle = (MapHexHash(vertex + 41.7).x * 2 - 1) * PI * rotationRange;
    float s, c;
    sincos(angle, s, c);
    t.rotation = float2x2(c, -s, s, c);
    // Skewed-grid vertex back to texcoords: the centre of its hex cell.
    t.pivot = mul(float2x2(1.0, 0.5, 0.0, 1.0 / 1.15470054), vertex) / (2 * sqrt(3.0) * cells);
    t.shift = MapHexHash(vertex);
    return t;
}

bool MapHexEnabled()
{
    return _MapTiling.x > 0.0;
}

// The frame for one layer at texcoord st (in that layer's tiling).
MapHexFrame MapHexFrameAt(float2 st, float rotationRange, float cellsPerTile)
{
    MapHexFrame f;
    f.weight = float3(1, 0, 0);
    f.tap[0] = MapHexIdentity();
    f.tap[1] = f.tap[0];
    f.tap[2] = f.tap[0];
    f.main = f.tap[0];
    UNITY_BRANCH if (!MapHexEnabled())
        return f;

    float cells = max(cellsPerTile, 0.05);
    float2 skewed = mul(float2x2(1.0, -0.57735027, 0.0, 1.15470054), st * (2 * sqrt(3.0) * cells));
    float2 baseId = floor(skewed);
    float3 temp = float3(frac(skewed), 0);
    temp.z = 1.0 - temp.x - temp.y;
    float s = step(0.0, -temp.z);
    float s2 = 2 * s - 1;
    f.weight = float3(-temp.z * s2, s - temp.y * s2, s - temp.x * s2);

    float range = saturate(rotationRange * _MapTiling.x);
    f.tap[0] = MapHexMakeTap(baseId + float2(s, s), cells, range);
    f.tap[1] = MapHexMakeTap(baseId + float2(s, 1 - s), cells, range);
    f.tap[2] = MapHexMakeTap(baseId + float2(1 - s, s), cells, range);
    if (f.weight.x >= f.weight.y && f.weight.x >= f.weight.z)
        f.main = f.tap[0];
    else if (f.weight.y >= f.weight.z)
        f.main = f.tap[1];
    else
        f.main = f.tap[2];
    return f;
}

float2 MapHexUV(MapHexTap t, float2 st)
{
    return mul(st - t.pivot, t.rotation) + t.pivot + t.shift;
}

float2 MapHexGrad(MapHexTap t, float2 derivative)
{
    return mul(derivative, t.rotation);
}

// Tangent-space normal sampled in a rotated cell, turned back into the layer's texcoord frame.
half3 MapHexUnrotateNormal(MapHexTap t, half3 normalTS)
{
    normalTS.xy = (half2)mul(t.rotation, (float2)normalTS.xy);
    return normalTS;
}

float MapHexExponent()
{
    return lerp(2.0, 12.0, saturate(_MapTiling.y));
}

// Weights before the textures are read; taps below the threshold are skipped.
float3 MapHexPreWeights(float3 weight)
{
    float3 w = pow(max(weight, 1e-5), MapHexExponent());
    return w / max(dot(w, 1), 1e-6);
}

// Final blend weights: sharpened barycentrics times a contrast term from each tap's height (or luminance),
// so the higher detail wins in the overlap instead of averaging the three copies into a grey smear.
float3 MapHexBlendWeights(float3 preWeights, float3 detail)
{
    float3 w = lerp(1.0, saturate(detail), 0.6) * preWeights;
    return w / max(dot(w, 1), 1e-6);
}

#endif
