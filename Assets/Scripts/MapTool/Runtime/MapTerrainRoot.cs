using System;
using UnityEngine;

namespace PWTA.MapTool
{
    [Serializable]
    public struct TerrainHeightRegion
    {
        public Rect normalizedBounds;
        public float heightMeters;
        public float falloff;
    }

    [Serializable]
    public struct TerrainHeightRecipe
    {
        public int seed;
        public float baseHeight;
        public float amplitude;
        public float frequency;
        public bool useFlatRegion;
        public TerrainHeightRegion flatRegion;

        public static TerrainHeightRecipe Default => new TerrainHeightRecipe
        {
            seed = 397,
            baseHeight = 8,
            amplitude = 4,
            frequency = 4,
            flatRegion = new TerrainHeightRegion
            {
                normalizedBounds = new Rect(0.3f, 0.3f, 0.4f, 0.4f),
                heightMeters = 8,
                falloff = 0.1f
            }
        };
    }

    [DisallowMultipleComponent]
    public sealed class MapTerrainRoot : MonoBehaviour
    {
        [SerializeField] private string mapId;
        [SerializeField] private Terrain terrain;
        [SerializeField] private TerrainHeightRecipe recipe;
        [SerializeField] private MapPrefabPalette prefabPalette;

        public string MapId => mapId;
        public Terrain Terrain => terrain;
        public TerrainHeightRecipe Recipe => recipe;
        public MapPrefabPalette PrefabPalette => prefabPalette;

        public void Initialize(string id, Terrain ground, TerrainHeightRecipe heightRecipe)
        {
            mapId = id;
            terrain = ground;
            recipe = heightRecipe;
        }

        public void SetRecipe(TerrainHeightRecipe value) => recipe = value;
        public void SetPrefabPalette(MapPrefabPalette value) => prefabPalette = value;
    }
}
