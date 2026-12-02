using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The scene side of a map's <see cref="MapObjectIndex"/>: links each baked object to what it is in the scene (an asset
    /// cannot point at scene objects) and starts every Play session with a clean index (no objects removed, no actors).
    /// Set up by the navigation bake.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(MapTerrainRoot))]
    public sealed class MapObjectRoot : MonoBehaviour
    {
        [SerializeField] private MapObjectIndex index;
        [SerializeField, HideInInspector] private List<UnityEngine.Object> sceneObjects = new List<UnityEngine.Object>();

        public MapObjectIndex Index => index;

        /// <summary>Called by the bake: the index and, per object id, its scene object (null when it has none).</summary>
        public void SetBakedData(MapObjectIndex value, IEnumerable<UnityEngine.Object> objects)
        {
            index = value;
            sceneObjects = new List<UnityEngine.Object>(objects);
        }

        /// <summary>
        /// What an object is in the scene:
        /// <list type="bullet">
        /// <item>a placement or tree object: its GameObject;</item>
        /// <item>a terrain tree: the Terrain, with <paramref name="sourceIndex"/> its index in the terrain's tree instances;</item>
        /// <item>a layer instance: the <see cref="MapFoliageLayer"/>, with <paramref name="sourceIndex"/> its instance index;</item>
        /// <item>a moving actor: the actor if it is a Unity object;</item>
        /// <item>a manual block, or an unknown id: null.</item>
        /// </list>
        /// </summary>
        public UnityEngine.Object Resolve(int id, out int sourceIndex)
        {
            sourceIndex = -1;
            if (index == null || !index.IsValid(id))
                return null;
            if (index.IsActor(id))
                return index.GetActor(id) as UnityEngine.Object;
            var record = index.Get(id);
            switch (record.source)
            {
                case MapNavSource.TerrainTree:
                    sourceIndex = KeyIndex(record.sourceKey, "tree:");
                    var root = GetComponent<MapTerrainRoot>();
                    return root != null ? root.Terrain : null;
                case MapNavSource.LayerInstance:
                    sourceIndex = KeyIndex(record.sourceKey, "layer:");
                    return GetComponent<MapFoliageLayer>();
                default:
                    return id < sceneObjects.Count ? sceneObjects[id] : null;
            }
        }

        private static int KeyIndex(string key, string prefix) =>
            key != null && key.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(key.Substring(prefix.Length), out int value) ? value : -1;

        private void OnEnable()
        {
            if (index != null)
                index.ResetRuntimeState();
        }

        private void OnDisable()
        {
            if (index != null)
                index.ResetRuntimeState();
        }
    }
}
