using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Turns everything standing on a map into <see cref="MapObjectIndex"/> records with outline parts: prefab placements,
    /// tree objects, terrain trees, layer foliage and manual blocks. Plants without colliders (grass, ferns) become ground
    /// cover instead and get no record.
    /// <para>
    /// The outline of a prefab comes, in order, from a <see cref="MapNavFootprint"/> on its root, a single vertical
    /// capsule or sphere collider (a trunk), or a fit to its colliders (or meshes) above the lowest height any profile is
    /// stopped by. Objects that block no profile (low rocks, branches, prefabs marked passable) are still recorded, with no
    /// parts, so they stay reachable as data.
    /// </para>
    /// </summary>
    internal sealed class MapObjectCollector
    {
        private sealed class Template
        {
            public bool cover;
            public bool passable;
            public MapNavKind kind;
            public MapNavFootprintShape[] parts;
            /// <summary>Outline fitted per instance scale instead of <see cref="parts"/>.</summary>
            public bool fit;
            public string resourceId;
            public string label;
        }

        private static readonly string[] CoverWords = { "grass", "fern", "clover", "flower", "plant", "weed", "moss", "perennial" };
        private static readonly string[] BushWords = { "bush", "shrub", "juniper", "hedge" };
        private static readonly string[] RockWords = { "rock", "stone", "boulder", "cliff", "granite", "slussen" };
        private static readonly string[] TreeWords = { "tree", "pine", "oak", "birch", "spruce", "fir", "maple" };
        /// <summary>Fitted outlines are shared by instances whose scale differs by less than this factor.</summary>
        private const float ScaleStep = 1.05f;
        private const float SinkStep = 0.05f;

        public readonly List<MapObjectRecord> records = new List<MapObjectRecord>();
        /// <summary>Per record, its scene object (null for terrain trees, layer instances and manual blocks).</summary>
        public readonly List<UnityEngine.Object> sceneObjects = new List<UnityEngine.Object>();
        public readonly List<MapNavOccupant> parts = new List<MapNavOccupant>();
        public readonly List<Vector2> coverPoints = new List<Vector2>();
        /// <summary>Per <see cref="MapNavKind"/> bit, the height an occupant must exceed to be recorded.</summary>
        public readonly float[] recordedStep;
        /// <summary>Objects recorded without an outline because no profile is stopped by them.</summary>
        public int passableObjects;
        public readonly HashSet<GameObject> footprintPrefabs = new HashSet<GameObject>();
        public readonly HashSet<GameObject> fittedPrefabs = new HashSet<GameObject>();

        private readonly MapNavigation navigation;
        private readonly Dictionary<GameObject, Template> templates = new Dictionary<GameObject, Template>();
        private readonly Dictionary<GameObject, MapNavFootprintFit.Geometry> geometries = new Dictionary<GameObject, MapNavFootprintFit.Geometry>();
        private readonly Dictionary<(GameObject, int, int), MapNavFootprintShape[]> fits = new Dictionary<(GameObject, int, int), MapNavFootprintShape[]>();
        private readonly Dictionary<UnityEngine.Object, MapResourceRecord> catalog = new Dictionary<UnityEngine.Object, MapResourceRecord>();
        private Terrain terrain;

        public MapObjectCollector(MapNavigation navigation)
        {
            this.navigation = navigation;
            recordedStep = MapNavigationGrid.RecordThresholds(navigation.profiles);
            var library = MapResourceLibrary.Load();
            if (library != null)
                foreach (var record in library.resources)
                    if (record?.asset != null && !catalog.ContainsKey(record.asset))
                        catalog.Add(record.asset, record);
        }

        public void Collect(MapTerrainRoot map)
        {
            terrain = map.Terrain;
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                AddPlacement(placement);

            foreach (var tree in map.GetComponentsInChildren<MapFoliageTreeObject>())
            {
                var prefab = PrefabUtility.GetCorrespondingObjectFromSource(tree.gameObject);
                if (prefab == null)
                    continue;
                Vector3 scale = MapFoliagePrefabs.InstanceScale(prefab, tree.transform.lossyScale);
                AddInstance(prefab, tree.transform.position, tree.transform.eulerAngles.y, scale.x, scale.y, false,
                    MapNavSource.TreeObject, GlobalObjectId.GetGlobalObjectIdSlow(tree.gameObject).ToString(), tree.gameObject);
            }

            var data = terrain.terrainData;
            Vector3 origin = terrain.GetPosition();
            var prototypes = data.treePrototypes;
            var trees = data.treeInstances;
            for (int i = 0; i < trees.Length; i++)
            {
                var tree = trees[i];
                if (tree.prototypeIndex < 0 || tree.prototypeIndex >= prototypes.Length || prototypes[tree.prototypeIndex].prefab == null)
                    continue;
                var position = new Vector3(origin.x + tree.position.x * data.size.x, origin.y + tree.position.y * data.size.y,
                    origin.z + tree.position.z * data.size.z);
                // Terrain trees stand on the terrain surface whatever their stored height.
                AddInstance(prototypes[tree.prototypeIndex].prefab, position, tree.rotation * Mathf.Rad2Deg, tree.widthScale,
                    tree.heightScale, true, MapNavSource.TerrainTree, $"tree:{i}", null);
            }

            // Baked layer foliage is already in the terrain trees; counting the layer too would double it.
            var layer = map.GetComponent<MapFoliageLayer>();
            if (layer != null && !layer.TerrainBaked)
            {
                int index = 0;
                foreach (var instance in layer.AllInstances())
                {
                    if (instance.prefab != null)
                        AddInstance(instance.prefab, instance.position, instance.yaw, instance.scale, instance.scale, false,
                            MapNavSource.LayerInstance, $"layer:{index}", null);
                    index++;
                }
            }

            foreach (Rect area in navigation.manualBlocksXZ)
            {
                string key = $"manual:{area.x:0.##},{area.y:0.##}";
                var record = BeginRecord(MapNavSource.Manual, MapNavKind.Manual, key, null, "Manual block",
                    new Vector3(area.center.x, GroundAt(new Vector3(area.center.x, 0, area.center.y)), area.center.y), 0);
                parts.Add(new MapNavOccupant
                {
                    kind = MapNavKind.Manual, shape = MapNavShape.Box, source = MapNavSource.Manual, blocks = true,
                    center = area.center, halfExtents = area.size * 0.5f, height = 100, label = "Manual block", sourceKey = key
                });
                EndRecord(record, null);
            }
        }

        private MapObjectRecord BeginRecord(MapNavSource source, MapNavKind kind, string key, string resourceId, string label,
            Vector3 position, float yaw, MapPrefabPlacement entranceOf = null)
        {
            var record = new MapObjectRecord
            {
                sourceKey = key, source = source, kind = kind, resourceId = resourceId, label = label,
                position = position, yaw = yaw, partStart = parts.Count
            };
            if (entranceOf != null && entranceOf.Settings.hasEntrance)
            {
                record.hasEntrance = true;
                record.entrancePosition = entranceOf.EntrancePosition;
                record.entranceForward = entranceOf.EntranceForward;
            }
            return record;
        }

        private void EndRecord(MapObjectRecord record, UnityEngine.Object sceneObject)
        {
            record.partCount = parts.Count - record.partStart;
            records.Add(record);
            sceneObjects.Add(sceneObject);
        }

        private void AddPlacement(MapPrefabPlacement placement)
        {
            var prefab = PrefabUtility.GetCorrespondingObjectFromSource(placement.gameObject);
            MapResourceRecord record = null;
            if (prefab != null)
                catalog.TryGetValue(prefab, out record);
            bool blocks = placement.Settings.blocksMovement;

            MapNavKind kind = KindFromCatalog(record, placement.name) ?? (placement.Settings.hasEntrance ? MapNavKind.Building : MapNavKind.Prop);
            // A Navigation Footprint with shapes (or marked passable / ground cover) on the prefab wins over the
            // placement's footprint rectangle.
            var footprint = prefab != null ? prefab.GetComponent<MapNavFootprint>() : null;
            if (footprint != null)
            {
                var template = GetTemplate(prefab);
                if (template.cover || template.passable || template.parts != null)
                {
                    if (footprint.kind != MapNavKind.None)
                        kind = footprint.kind;
                    Vector3 scale = MapFoliagePrefabs.InstanceScale(prefab, placement.transform.lossyScale);
                    AddInstance(prefab, placement.transform.position, placement.transform.eulerAngles.y, scale.x, scale.y, false,
                        MapNavSource.Placement, placement.Id, placement.gameObject, blocks, alwaysRecord: true, kind: kind,
                        placement: placement, label: placement.name);
                    return;
                }
            }

            Vector3[] corners = placement.FootprintCorners();
            Vector2 a = XZ(corners[0]), b = XZ(corners[1]), d = XZ(corners[3]);
            Vector2 alongX = b - a, alongZ = d - a;
            var placed = BeginRecord(MapNavSource.Placement, kind, placement.Id, record?.id, placement.name,
                placement.transform.position, placement.transform.eulerAngles.y, placement);
            parts.Add(new MapNavOccupant
            {
                kind = kind, shape = MapNavShape.Box, source = MapNavSource.Placement, blocks = blocks,
                center = (XZ(corners[0]) + XZ(corners[2])) * 0.5f,
                halfExtents = new Vector2(alongX.magnitude, alongZ.magnitude) * 0.5f,
                yaw = Mathf.Atan2(-alongX.y, alongX.x) * Mathf.Rad2Deg,
                // A footprint rectangle has no height of its own; it blocks every profile.
                height = 100,
                label = placement.name, sourceKey = placement.Id, resourceId = record?.id
            });
            EndRecord(placed, placement.gameObject);
        }

        /// <param name="onGround">Stand the pivot on the terrain surface (terrain trees) instead of at its own height.</param>
        /// <param name="blocks">False records the object without letting it block (placements with Blocks Movement off).</param>
        /// <param name="alwaysRecord">Record parts even when they block no profile (placements).</param>
        private void AddInstance(GameObject prefab, Vector3 position, float yaw, float widthScale, float heightScale, bool onGround,
            MapNavSource source, string key, UnityEngine.Object sceneObject, bool blocks = true, bool alwaysRecord = false, MapNavKind? kind = null,
            MapPrefabPlacement placement = null, string label = null)
        {
            var template = GetTemplate(prefab);
            if (template.cover)
            {
                coverPoints.Add(XZ(position));
                return;
            }
            MapNavKind occupantKind = kind ?? template.kind;
            float ground = GroundAt(position);
            float pivot = onGround ? ground : position.y;
            var record = BeginRecord(source, occupantKind, key, template.resourceId, label ?? template.label,
                new Vector3(position.x, pivot, position.z), yaw, placement);
            float threshold = alwaysRecord ? float.NegativeInfinity : MapNavigationGrid.RecordThreshold(recordedStep, occupantKind);
            if (template.passable || float.IsPositiveInfinity(threshold))
            {
                passableObjects++;
                EndRecord(record, sceneObject);
                return;
            }
            Vector3 scale = MapFoliagePrefabs.WorldScale(prefab, widthScale, heightScale);
            float sx = Mathf.Abs(scale.x), sz = Mathf.Abs(scale.z);
            bool mirrored = scale.x * scale.z < 0;
            float sy = Mathf.Max(1e-4f, Mathf.Abs(scale.y));
            // Placements (alwaysRecord) only get here with fixed parts, so a fit always has a real threshold.
            var shapes = template.fit ? Fitted(prefab, sy, threshold, ground - pivot) : template.parts;

            int first = -1;
            foreach (var part in shapes)
            {
                // Height above the ground where the object stands, so sunk instances count only what sticks out.
                float height = pivot + part.height * sy - ground;
                if (height <= threshold)
                    continue;
                var half = part.HalfExtents;
                Vector3 offset = Quaternion.Euler(0, yaw, 0) * new Vector3(part.center.x * scale.x, 0, part.center.y * scale.z);
                if (first < 0)
                    first = parts.Count;
                parts.Add(new MapNavOccupant
                {
                    kind = occupantKind, shape = part.shape, source = source, blocks = blocks,
                    center = new Vector2(position.x + offset.x, position.z + offset.z),
                    halfExtents = part.shape == MapNavShape.Circle ? new Vector2(half.x * Mathf.Max(sx, sz), 0) : new Vector2(half.x * sx, half.y * sz),
                    yaw = yaw + (mirrored ? -part.yaw : part.yaw), height = height, label = template.label, sourceKey = key,
                    resourceId = template.resourceId, partOffset = parts.Count - first
                });
            }
            if (first < 0)
                passableObjects++;
            EndRecord(record, sceneObject);
        }

        private float GroundAt(Vector3 position) => terrain.SampleHeight(position) + terrain.GetPosition().y;

        private MapNavFootprintFit.Geometry GeometryOf(GameObject prefab)
        {
            if (!geometries.TryGetValue(prefab, out var geometry))
                geometries[prefab] = geometry = MapNavFootprintFit.Collect(prefab);
            return geometry;
        }

        /// <summary>
        /// Outline of the part of <paramref name="prefab"/> that sticks out above <paramref name="threshold"/> meters over
        /// the ground, for an instance of vertical scale <paramref name="scale"/> whose pivot is <paramref name="sink"/>
        /// meters below the ground. Shared by instances of similar scale and sink, rounded towards the larger outline.
        /// </summary>
        private MapNavFootprintShape[] Fitted(GameObject prefab, float scale, float threshold, float sink)
        {
            int scaleBucket = Mathf.FloorToInt(Mathf.Log(scale) / Mathf.Log(ScaleStep));
            int sinkBucket = Mathf.FloorToInt(Mathf.Max(0, sink) / SinkStep);
            if (fits.TryGetValue((prefab, scaleBucket, sinkBucket), out var parts))
                return parts;
            float largest = Mathf.Pow(ScaleStep, scaleBucket + 1), smallest = Mathf.Pow(ScaleStep, scaleBucket);
            float sunk = sinkBucket * SinkStep;
            float from = (threshold + sunk) / largest;
            float to = (MapNavFootprintFit.DefaultTop + sunk + SinkStep) / smallest;
            parts = MapNavFootprintFit.TryFit(GeometryOf(prefab), from, to, out var shape) ? new[] { shape } : Array.Empty<MapNavFootprintShape>();
            return fits[(prefab, scaleBucket, sinkBucket)] = parts;
        }

        private Template GetTemplate(GameObject prefab)
        {
            if (templates.TryGetValue(prefab, out var template))
                return template;
            var footprint = prefab.GetComponent<MapNavFootprint>();
            catalog.TryGetValue(prefab, out var record);
            template = new Template { label = prefab.name, resourceId = record?.id };
            templates[prefab] = template;
            string name = prefab.name.ToLowerInvariant();
            var colliders = MapNavFootprintFit.SolidColliders(prefab);

            bool cover = footprint != null
                ? footprint.mode == MapNavFootprintMode.GroundCover
                : colliders.Length == 0 && (record != null ? record.kind == MapResourceKind.Grass && !Has(name, BushWords)
                    : Has(name, CoverWords) && !Has(name, BushWords));
            if (cover)
            {
                template.cover = true;
                return template;
            }
            template.kind = footprint != null && footprint.kind != MapNavKind.None ? footprint.kind
                : KindFromCatalog(record, name) ?? KindFromName(name) ?? MapNavKind.Prop;
            if (footprint != null && footprint.mode == MapNavFootprintMode.Passable)
            {
                template.passable = true;
                return template;
            }
            if (footprint != null && footprint.shapes != null && footprint.shapes.Count > 0)
            {
                footprintPrefabs.Add(prefab);
                template.parts = footprint.shapes.GetRange(0, Mathf.Min(footprint.shapes.Count, MapNavFootprint.MaxShapes)).ToArray();
                return template;
            }

            var geometry = GeometryOf(prefab);
            if (colliders.Length == 1 && (colliders[0] is SphereCollider || colliders[0] is CapsuleCollider capsule && capsule.direction == 1))
            {
                // A trunk: a circle the size of the collider, as tall as the collider.
                var collider = colliders[0];
                Matrix4x4 local = prefab.transform.worldToLocalMatrix * collider.transform.localToWorldMatrix;
                Vector3 center = collider is SphereCollider sphere ? sphere.center : ((CapsuleCollider)collider).center;
                float radius = collider is SphereCollider sphere2 ? sphere2.radius : ((CapsuleCollider)collider).radius;
                Vector3 c = local.MultiplyPoint3x4(center);
                float scale = Mathf.Max(local.GetColumn(0).magnitude, local.GetColumn(2).magnitude);
                template.parts = new[] { MapNavFootprintShape.Circle(new Vector2(c.x, c.z), radius * scale, Mathf.Max(0.01f, geometry.top)) };
            }
            else if (colliders.Length == 0 && template.kind == MapNavKind.Tree && !geometry.IsEmpty)
            {
                // No collider: guess a trunk from the crown width of the coarsest mesh.
                Bounds bounds = geometry.bounds;
                template.parts = new[]
                {
                    MapNavFootprintShape.Circle(new Vector2(bounds.center.x, bounds.center.z),
                        Mathf.Max(0.15f, 0.08f * Mathf.Max(bounds.extents.x, bounds.extents.z)), Mathf.Max(0.01f, bounds.max.y))
                };
            }
            else
            {
                template.fit = true;
                fittedPrefabs.Add(prefab);
            }
            return template;
        }

        private static MapNavKind? KindFromCatalog(MapResourceRecord record, string name)
        {
            if (record == null)
                return null;
            name = (name ?? "").ToLowerInvariant();
            string tags = record.tags != null ? string.Join(" ", record.tags).ToLowerInvariant() : "";
            switch (record.kind)
            {
                case MapResourceKind.Tree: return Has(name, BushWords) || Has(tags, BushWords) ? MapNavKind.Bush : MapNavKind.Tree;
                case MapResourceKind.Building: return MapNavKind.Building;
                case MapResourceKind.Grass: return MapNavKind.Bush;
                case MapResourceKind.Prop: return Has(name, RockWords) || Has(tags, RockWords) ? MapNavKind.Rock : MapNavKind.Prop;
                default: return null;
            }
        }

        private static MapNavKind? KindFromName(string name)
        {
            if (Has(name, RockWords)) return MapNavKind.Rock;
            if (Has(name, BushWords)) return MapNavKind.Bush;
            if (Has(name, TreeWords)) return MapNavKind.Tree;
            return null;
        }

        private static bool Has(string text, string[] words) => Array.Exists(words, word => text.Contains(word));

        private static Vector2 XZ(Vector3 value) => new Vector2(value.x, value.z);
    }
}
