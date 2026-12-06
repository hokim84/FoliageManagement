using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    /// <summary>Result of clearing vegetation from one or more world-space areas.</summary>
    public readonly struct VegetationClearResult
    {
        public VegetationClearResult(int detailCellsCleared, int treesRemoved)
        {
            DetailCellsCleared = detailCellsCleared;
            TreesRemoved = treesRemoved;
        }

        public int DetailCellsCleared { get; }
        public int TreesRemoved { get; }
        public bool AnyCleared => DetailCellsCleared > 0 || TreesRemoved > 0;
    }

    /// <summary>
    /// Removes terrain vegetation (Detail grass layers and Tree instances) inside world-space X/Z rectangles at runtime,
    /// while snapshotting the original <see cref="TerrainData"/> arrays so <see cref="Restore"/> cleanly puts the shared
    /// asset back when Play mode ends (matching <see cref="GrassQualityControl"/>).
    /// <para>
    /// Trees are tracked with a boolean mask over the original <see cref="TerrainData.treeInstances"/> array, so original
    /// tree indices referenced by <see cref="MapObjectIndex"/> (<c>tree:&lt;index&gt;</c>) remain valid across repeated removals.
    /// </para>
    /// </summary>
    public sealed class TerrainVegetationClearer
    {
        private const float GroundCoverMaxHeight = 2.5f;

        private sealed class TerrainRecord
        {
            public readonly Terrain Terrain;
            public readonly TerrainData Data;
            public readonly Vector3 Position;
            public readonly Vector3 Size;
            public readonly bool[] GroundCoverPrototypes;

            public int[][,] OriginalDetails;
            public TreeInstance[] OriginalTrees;
            public bool[] RemovedTrees;
            public bool DetailsDirty;
            public bool TreesDirty;

            public TerrainRecord(Terrain terrain)
            {
                Terrain = terrain;
                Data = terrain.terrainData;
                Position = terrain.GetPosition();
                Size = Data.size;
                GroundCoverPrototypes = ClassifyGroundCover(Data.treePrototypes);
            }

            public Rect WorldBounds => new Rect(Position.x, Position.z, Size.x, Size.z);

            public void EnsureDetailsSnapshot()
            {
                if (OriginalDetails != null || Data == null)
                    return;
                int layers = Data.detailPrototypes.Length;
                int width = Data.detailWidth;
                int height = Data.detailHeight;
                OriginalDetails = new int[layers][,];
                for (int layer = 0; layer < layers; layer++)
                    OriginalDetails[layer] = Data.GetDetailLayer(0, 0, width, height, layer);
            }

            public void EnsureTreesSnapshot()
            {
                if (OriginalTrees != null || Data == null)
                    return;
                OriginalTrees = Data.treeInstances ?? Array.Empty<TreeInstance>();
                RemovedTrees = new bool[OriginalTrees.Length];
            }

            public Vector3 TreeWorldPosition(in TreeInstance tree) =>
                new Vector3(Position.x + tree.position.x * Size.x, Position.y + tree.position.y * Size.y, Position.z + tree.position.z * Size.z);
        }

        private readonly List<TerrainRecord> terrains = new List<TerrainRecord>();

        public TerrainVegetationClearer(IEnumerable<Terrain> sceneTerrains)
        {
            if (sceneTerrains == null)
                return;
            foreach (Terrain terrain in sceneTerrains)
                if (terrain != null && terrain.terrainData != null)
                    terrains.Add(new TerrainRecord(terrain));
        }

        /// <summary>Creates a clearer for every terrain in <paramref name="scene"/>.</summary>
        public static TerrainVegetationClearer ForScene(Scene scene)
        {
            var found = new List<Terrain>();
            if (scene.IsValid() && scene.isLoaded)
                foreach (GameObject root in scene.GetRootGameObjects())
                    found.AddRange(root.GetComponentsInChildren<Terrain>(true));
            return new TerrainVegetationClearer(found);
        }

        public int TerrainCount => terrains.Count;

        /// <summary>True when any terrain has detail grass or ground-cover trees inside <paramref name="worldBoundsXZ"/>.</summary>
        public bool HasVegetation(Rect worldBoundsXZ)
        {
            foreach (TerrainRecord rec in terrains)
            {
                if (rec.Terrain == null || rec.Data == null || !rec.WorldBounds.Overlaps(worldBoundsXZ))
                    continue;
                if (HasDetailInRect(rec, worldBoundsXZ) || HasGroundCoverTreeInRect(rec, worldBoundsXZ))
                    return true;
            }
            return false;
        }

        /// <summary>Clears detail grass, ground-cover trees, and any <paramref name="explicitTreeIndices"/> inside <paramref name="worldBoundsXZ"/>.</summary>
        public VegetationClearResult ClearArea(Rect worldBoundsXZ, IEnumerable<int> explicitTreeIndices = null, bool clearGroundCoverTrees = true)
        {
            int clearedDetails = 0;
            int removedTrees = 0;
            foreach (TerrainRecord rec in terrains)
            {
                if (rec.Terrain == null || rec.Data == null)
                    continue;
                bool overlaps = rec.WorldBounds.Overlaps(worldBoundsXZ);
                int detailChanges = 0;
                if (overlaps)
                {
                    detailChanges = ClearDetailsInRect(rec, worldBoundsXZ);
                    clearedDetails += detailChanges;
                }

                int treeChanges = 0;
                if (overlaps && clearGroundCoverTrees)
                    treeChanges += MarkGroundCoverTreesInRect(rec, worldBoundsXZ);
                if (explicitTreeIndices != null)
                    treeChanges += MarkExplicitTrees(rec, explicitTreeIndices);

                if (treeChanges > 0)
                {
                    ApplyTreeMask(rec);
                    removedTrees += treeChanges;
                }
                if (detailChanges > 0 || treeChanges > 0)
                    rec.Terrain.Flush();
            }
            return new VegetationClearResult(clearedDetails, removedTrees);
        }

        /// <summary>
        /// Clears multiple areas and explicit tree indices in a single batched pass (used when restoring saved state on load).
        /// </summary>
        public VegetationClearResult ClearBatch(IReadOnlyList<Rect> areas, IEnumerable<int> explicitTreeIndices = null, bool clearGroundCoverTrees = true)
        {
            int clearedDetails = 0;
            int removedTrees = 0;
            foreach (TerrainRecord rec in terrains)
            {
                if (rec.Terrain == null || rec.Data == null)
                    continue;
                int detailChanges = 0;
                int treeChanges = 0;
                if (areas != null)
                {
                    for (int i = 0; i < areas.Count; i++)
                    {
                        Rect area = areas[i];
                        if (!rec.WorldBounds.Overlaps(area))
                            continue;
                        detailChanges += ClearDetailsInRect(rec, area);
                        if (clearGroundCoverTrees)
                            treeChanges += MarkGroundCoverTreesInRect(rec, area);
                    }
                }
                clearedDetails += detailChanges;
                if (explicitTreeIndices != null)
                    treeChanges += MarkExplicitTrees(rec, explicitTreeIndices);

                if (treeChanges > 0)
                {
                    ApplyTreeMask(rec);
                    removedTrees += treeChanges;
                }
                if (detailChanges > 0 || treeChanges > 0)
                    rec.Terrain.Flush();
            }
            return new VegetationClearResult(clearedDetails, removedTrees);
        }

        /// <summary>Restores every modified terrain's detail layers and tree instances back to their pre-Play snapshot.</summary>
        public void Restore()
        {
            foreach (TerrainRecord rec in terrains)
            {
                if (rec.Data == null)
                    continue;
                if (rec.DetailsDirty && rec.OriginalDetails != null)
                {
                    for (int layer = 0; layer < rec.OriginalDetails.Length; layer++)
                        if (rec.OriginalDetails[layer] != null)
                            rec.Data.SetDetailLayer(0, 0, layer, rec.OriginalDetails[layer]);
                    rec.DetailsDirty = false;
                }
                if (rec.TreesDirty && rec.OriginalTrees != null)
                {
                    rec.Data.SetTreeInstances(rec.OriginalTrees, false);
                    if (rec.RemovedTrees != null)
                        Array.Clear(rec.RemovedTrees, 0, rec.RemovedTrees.Length);
                    rec.TreesDirty = false;
                }
                if (rec.Terrain != null)
                    rec.Terrain.Flush();
            }
        }

        private static bool HasDetailInRect(TerrainRecord rec, Rect area)
        {
            int layers = rec.Data.detailPrototypes.Length;
            if (layers == 0 || !TryDetailRange(rec, area, out int xMin, out int yMin, out int width, out int height))
                return false;
            for (int layer = 0; layer < layers; layer++)
            {
                int[,] patch = rec.Data.GetDetailLayer(xMin, yMin, width, height, layer);
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        if (patch[y, x] > 0)
                            return true;
            }
            return false;
        }

        private static int ClearDetailsInRect(TerrainRecord rec, Rect area)
        {
            int layers = rec.Data.detailPrototypes.Length;
            if (layers == 0 || !TryDetailRange(rec, area, out int xMin, out int yMin, out int width, out int height))
                return 0;

            rec.EnsureDetailsSnapshot();
            var zeros = new int[height, width];
            int cleared = 0;
            for (int layer = 0; layer < layers; layer++)
            {
                int[,] current = rec.Data.GetDetailLayer(xMin, yMin, width, height, layer);
                bool any = false;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        if (current[y, x] > 0)
                        {
                            any = true;
                            cleared++;
                        }
                if (any)
                {
                    rec.Data.SetDetailLayer(xMin, yMin, layer, zeros);
                    rec.DetailsDirty = true;
                }
            }
            return cleared;
        }

        private static bool TryDetailRange(TerrainRecord rec, Rect area, out int xMin, out int yMin, out int width, out int height)
        {
            int dw = rec.Data.detailWidth;
            int dh = rec.Data.detailHeight;
            if (dw <= 0 || dh <= 0 || rec.Size.x <= 0 || rec.Size.z <= 0)
            {
                xMin = yMin = width = height = 0;
                return false;
            }
            int x0 = Mathf.Clamp(Mathf.FloorToInt(((area.xMin - rec.Position.x) / rec.Size.x) * dw), 0, dw - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(((area.xMax - rec.Position.x) / rec.Size.x) * dw), 0, dw);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(((area.yMin - rec.Position.z) / rec.Size.z) * dh), 0, dh - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(((area.yMax - rec.Position.z) / rec.Size.z) * dh), 0, dh);
            xMin = x0;
            yMin = y0;
            width = x1 - x0;
            height = y1 - y0;
            return width > 0 && height > 0;
        }

        private static bool HasGroundCoverTreeInRect(TerrainRecord rec, Rect area)
        {
            TreeInstance[] source = rec.OriginalTrees ?? rec.Data.treeInstances;
            if (source == null || source.Length == 0)
                return false;
            for (int i = 0; i < source.Length; i++)
            {
                if (rec.RemovedTrees != null && rec.RemovedTrees[i])
                    continue;
                int proto = source[i].prototypeIndex;
                if (proto < 0 || proto >= rec.GroundCoverPrototypes.Length || !rec.GroundCoverPrototypes[proto])
                    continue;
                Vector3 pos = rec.TreeWorldPosition(source[i]);
                if (area.Contains(new Vector2(pos.x, pos.z)))
                    return true;
            }
            return false;
        }

        private static int MarkGroundCoverTreesInRect(TerrainRecord rec, Rect area)
        {
            if (rec.Data.treeInstanceCount == 0 && rec.OriginalTrees == null)
                return 0;
            rec.EnsureTreesSnapshot();
            int removed = 0;
            for (int i = 0; i < rec.OriginalTrees.Length; i++)
            {
                if (rec.RemovedTrees[i])
                    continue;
                int proto = rec.OriginalTrees[i].prototypeIndex;
                if (proto < 0 || proto >= rec.GroundCoverPrototypes.Length || !rec.GroundCoverPrototypes[proto])
                    continue;
                Vector3 pos = rec.TreeWorldPosition(rec.OriginalTrees[i]);
                if (area.Contains(new Vector2(pos.x, pos.z)))
                {
                    rec.RemovedTrees[i] = true;
                    removed++;
                }
            }
            return removed;
        }

        private static int MarkExplicitTrees(TerrainRecord rec, IEnumerable<int> indices)
        {
            rec.EnsureTreesSnapshot();
            int removed = 0;
            foreach (int index in indices)
            {
                if (index >= 0 && index < rec.OriginalTrees.Length && !rec.RemovedTrees[index])
                {
                    rec.RemovedTrees[index] = true;
                    removed++;
                }
            }
            return removed;
        }

        private static void ApplyTreeMask(TerrainRecord rec)
        {
            int kept = 0;
            for (int i = 0; i < rec.OriginalTrees.Length; i++)
                if (!rec.RemovedTrees[i])
                    kept++;
            var remaining = new TreeInstance[kept];
            int cursor = 0;
            for (int i = 0; i < rec.OriginalTrees.Length; i++)
                if (!rec.RemovedTrees[i])
                    remaining[cursor++] = rec.OriginalTrees[i];
            rec.Data.SetTreeInstances(remaining, false);
            rec.TreesDirty = true;
        }

        // Ground cover prototypes (grass, fern, small bush): no collider and short visual bounds.
        private static bool[] ClassifyGroundCover(TreePrototype[] prototypes)
        {
            if (prototypes == null || prototypes.Length == 0)
                return Array.Empty<bool>();
            var flags = new bool[prototypes.Length];
            for (int i = 0; i < prototypes.Length; i++)
            {
                GameObject prefab = prototypes[i]?.prefab;
                if (prefab == null)
                    continue;
                if (prefab.GetComponentInChildren<Collider>(true) != null)
                    continue;
                float height = EstimateHeight(prefab);
                flags[i] = height <= GroundCoverMaxHeight;
            }
            return flags;
        }

        private static float EstimateHeight(GameObject prefab)
        {
            float maxY = 0f;
            bool found = false;
            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                    continue;
                Bounds b = filter.sharedMesh.bounds;
                Vector3 lossy = filter.transform.lossyScale;
                float top = filter.transform.localPosition.y + b.max.y * Mathf.Abs(lossy.y);
                if (!found || top > maxY)
                {
                    maxY = top;
                    found = true;
                }
            }
            return found ? maxY : 1f;
        }
    }
}
