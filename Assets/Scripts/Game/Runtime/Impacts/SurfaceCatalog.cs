using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Which surface the ground and props are: by terrain layer (terrain, roads), by physics material (colliders of art
    /// prefabs), for terrain trees, and the one when nothing tells. <see cref="EffectSettings.Surfaces"/> names it;
    /// <see cref="WorldSurfaces"/> reads it.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Surface Catalog", fileName = "Surface Catalog")]
    public sealed class SurfaceCatalog : ScriptableObject
    {
        [Serializable]
        private struct Mapping<T> where T : UnityEngine.Object
        {
            [SerializeField] private T key;
            [SerializeField] private SurfaceDefinition surface;

            public Mapping(T key, SurfaceDefinition surface)
            {
                this.key = key;
                this.surface = surface;
            }

            public T Key => key;
            public SurfaceDefinition Surface => surface;
        }

        [SerializeField, Tooltip("Terrain layers (the terrain's strongest layer at the hit, a road's surface).")]
        private Mapping<TerrainLayer>[] layers = new Mapping<TerrainLayer>[0];
        [SerializeField, Tooltip("Physics materials on colliders.")]
        private Mapping<PhysicsMaterial>[] physicsMaterials = new Mapping<PhysicsMaterial>[0];
        [SerializeField, Tooltip("A terrain's trees (a hit on its collider above the ground).")]
        private SurfaceDefinition terrainTrees;
        [SerializeField, Tooltip("Anything else.")]
        private SurfaceDefinition fallback;

        public SurfaceDefinition TerrainTrees { get => terrainTrees; internal set => terrainTrees = value; }
        public SurfaceDefinition Fallback { get => fallback; internal set => fallback = value; }

        /// <summary>The surface of <paramref name="layer"/>, or null.</summary>
        public SurfaceDefinition Of(TerrainLayer layer) => Find(layers, layer);

        /// <summary>The surface of <paramref name="material"/>, or null.</summary>
        public SurfaceDefinition Of(PhysicsMaterial material) => Find(physicsMaterials, material);

        internal void Set(TerrainLayer layer, SurfaceDefinition surface) => Put(ref layers, layer, surface);
        internal void Set(PhysicsMaterial material, SurfaceDefinition surface) => Put(ref physicsMaterials, material, surface);

        private static SurfaceDefinition Find<T>(Mapping<T>[] mappings, T key) where T : UnityEngine.Object
        {
            if (key == null)
                return null;
            foreach (var mapping in mappings)
                if (mapping.Key == key)
                    return mapping.Surface;
            return null;
        }

        private static void Put<T>(ref Mapping<T>[] mappings, T key, SurfaceDefinition surface) where T : UnityEngine.Object
        {
            for (int i = 0; i < mappings.Length; i++)
                if (mappings[i].Key == key)
                {
                    mappings[i] = new Mapping<T>(key, surface);
                    return;
                }
            Array.Resize(ref mappings, mappings.Length + 1);
            mappings[mappings.Length - 1] = new Mapping<T>(key, surface);
        }

        /// <summary>A runtime catalog (not saved), for tests and setup code.</summary>
        public static SurfaceCatalog Create(SurfaceDefinition fallback = null)
        {
            var catalog = CreateInstance<SurfaceCatalog>();
            catalog.name = "Surface Catalog";
            catalog.hideFlags = HideFlags.DontSave;
            catalog.fallback = fallback;
            return catalog;
        }
    }
}
