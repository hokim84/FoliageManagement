using System;
using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>What the ground is like at one point: its slope, the terrain layer that covers it most, and the road on it.</summary>
    public readonly struct GroundSample
    {
        public GroundSample(float slope, string surface, float surfaceWeight, string road)
        {
            Slope = slope;
            Surface = surface;
            SurfaceWeight = surfaceWeight;
            Road = road;
        }

        /// <summary>Degrees.</summary>
        public float Slope { get; }
        /// <summary>Name of the strongest terrain layer, or null when the terrain has none.</summary>
        public string Surface { get; }
        /// <summary>That layer's share of the blend, 0..1.</summary>
        public float SurfaceWeight { get; }
        /// <summary>Name of the road the point is on, or null.</summary>
        public string Road { get; }

        public override string ToString()
        {
            string surface = Surface != null ? $", {Surface} {SurfaceWeight * 100:0}%" : "";
            string road = Road != null ? $", on road '{Road}'" : "";
            return $"Ground slope {Slope:0.0}°{surface}{road}";
        }
    }

    /// <summary>
    /// Reads a terrain and its roads under a point (<see cref="Sample"/>). The HUD shows it; it needs no Play mode, so tests
    /// make one from any terrain.
    /// </summary>
    public sealed class GroundProbe
    {
        private readonly Terrain terrain;
        private readonly IReadOnlyList<MapRoad> roads;

        public GroundProbe(Terrain terrain, IReadOnlyList<MapRoad> roads = null)
        {
            this.terrain = terrain != null ? terrain : throw new ArgumentNullException(nameof(terrain));
            this.roads = roads ?? Array.Empty<MapRoad>();
        }

        /// <summary>A probe of <paramref name="map"/>'s terrain and roads, or null when the map has no terrain.</summary>
        public static GroundProbe ForMap(MapTerrainRoot map) =>
            map != null && map.Terrain != null ? new GroundProbe(map.Terrain, map.GetComponentsInChildren<MapRoad>()) : null;

        /// <summary>The ground at <paramref name="point"/> (clamped to the terrain's edge).</summary>
        public GroundSample Sample(Vector3 point)
        {
            TerrainData data = terrain.terrainData;
            Vector3 local = point - terrain.GetPosition();
            float u = Mathf.Clamp01(local.x / data.size.x), v = Mathf.Clamp01(local.z / data.size.z);
            string surface = null;
            float weight = 0;
            if (data.alphamapLayers > 0)
            {
                int ax = Mathf.Min((int)(u * data.alphamapWidth), data.alphamapWidth - 1);
                int az = Mathf.Min((int)(v * data.alphamapHeight), data.alphamapHeight - 1);
                float[,,] weights = data.GetAlphamaps(ax, az, 1, 1);
                int best = 0;
                for (int i = 1; i < data.alphamapLayers; i++)
                    if (weights[0, 0, i] > weights[0, 0, best])
                        best = i;
                TerrainLayer layer = data.terrainLayers.Length > best ? data.terrainLayers[best] : null;
                surface = layer != null ? layer.name : $"layer {best}";
                weight = weights[0, 0, best];
            }
            return new GroundSample(data.GetSteepness(u, v), surface, weight, RoadAt(new Vector2(point.x, point.z)));
        }

        private string RoadAt(Vector2 xz)
        {
            foreach (MapRoad road in roads)
                if (road != null && road.Covers(xz))
                    return road.name;
            return null;
        }
    }
}
