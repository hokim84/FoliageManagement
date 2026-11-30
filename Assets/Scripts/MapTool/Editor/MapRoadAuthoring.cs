using System;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

namespace PWTA.MapTool
{
    /// <summary>Roads as spline meshes on top of a map: creation, editing, materials and description.</summary>
    public static class MapRoadAuthoring
    {
        public const string RoadsObjectName = "Roads";

        public static MapRoad[] Roads(MapTerrainRoot map) => map.GetComponentsInChildren<MapRoad>(true);

        public static MapRoad Find(MapTerrainRoot map, string id) =>
            Roads(map).FirstOrDefault(road => road.Id == id) ?? throw new ArgumentException($"No road with id '{id}' on this map.");

        public static MapRoadProfile ParseProfile(string text)
        {
            string value = (text ?? "").Trim().Replace("_", "");
            if (Enum.TryParse(value, true, out MapRoadProfile profile) && Enum.IsDefined(typeof(MapRoadProfile), profile))
                return profile;
            throw new ArgumentException($"Unknown road profile '{text}'. Choose one of: {string.Join(", ", ProfileNames)}.");
        }

        public static string[] ProfileNames => Enum.GetNames(typeof(MapRoadProfile)).Select(name => name.ToLowerInvariant()).ToArray();

        /// <summary>Parse "x,z; x,z; ..." world coordinates.</summary>
        public static Vector2[] ParsePoints(string text)
        {
            var points = (text ?? "").Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(pair =>
            {
                string[] parts = pair.Split(',');
                if (parts.Length != 2 || !float.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float x) ||
                    !float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float z) || !float.IsFinite(x) || !float.IsFinite(z))
                    throw new ArgumentException($"'{pair.Trim()}' is not an 'x,z' point.");
                return new Vector2(x, z);
            }).ToArray();
            if (points.Length < 2)
                throw new ArgumentException("A road needs at least two points, written as 'x,z; x,z'.");
            return points;
        }

        public static MapRoad Create(MapTerrainRoot map, string name, Vector2[] points, bool closed, MapRoadProfile profile,
            float width, float lift, float shoulder, TerrainLayer surface)
        {
            TerrainData data = MapWorkspace.GetData(map);
            Transform parent = map.transform.Find(RoadsObjectName);
            if (parent == null)
            {
                var group = new GameObject(RoadsObjectName);
                Undo.RegisterCreatedObjectUndo(group, "Add road");
                group.transform.SetParent(map.transform, false);
                parent = group.transform;
            }
            var roadObject = new GameObject(string.IsNullOrWhiteSpace(name) ? $"Road {Roads(map).Length + 1}" : name.Trim());
            roadObject.SetActive(false);
            roadObject.transform.SetParent(parent, false);
            MapRoad road;
            try
            {
                roadObject.AddComponent<SplineContainer>();
                road = roadObject.AddComponent<MapRoad>();
                SetPoints(map, road, points, closed);
                road.Surface = surface ?? DefaultSurface(data);
                road.GetComponent<MeshRenderer>().sharedMaterial = Material(map, road.Surface);
                road.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                road.Configure(map.Terrain, profile, width, lift, shoulder);
                roadObject.SetActive(true);
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(roadObject);
                throw;
            }
            Undo.RegisterCreatedObjectUndo(roadObject, "Add road");
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return road;
        }

        public static void SetPoints(MapTerrainRoot map, MapRoad road, Vector2[] points, bool closed)
        {
            Vector3 origin = map.Terrain.GetPosition();
            Vector3 size = map.Terrain.terrainData.size;
            foreach (Vector2 p in points)
                if (p.x < origin.x || p.x > origin.x + size.x || p.y < origin.z || p.y > origin.z + size.z)
                    throw new ArgumentException($"Road point ({p.x}, {p.y}) is outside the terrain.");
            var container = road.Container;
            Undo.RecordObject(container, "Edit road points");
            Transform t = road.transform;
            var knots = points.Select(p =>
            {
                var world = new Vector3(p.x, map.Terrain.SampleHeight(new Vector3(p.x, 0, p.y)) + origin.y, p.y);
                return (float3)t.InverseTransformPoint(world);
            });
            container.Spline = new Spline(knots, TangentMode.AutoSmooth, closed);
            EditorUtility.SetDirty(container);
        }

        public static void Edit(MapTerrainRoot map, MapRoad road, Vector2[] points, bool? closed, MapRoadProfile? profile,
            float width, float lift, float shoulder, TerrainLayer surface)
        {
            Undo.RecordObject(road, "Edit road");
            if (points != null || closed.HasValue)
            {
                Vector2[] current = points ?? road.Container.Spline.Select(knot =>
                {
                    Vector3 world = road.transform.TransformPoint(knot.Position);
                    return new Vector2(world.x, world.z);
                }).ToArray();
                SetPoints(map, road, current, closed ?? road.Container.Spline.Closed);
            }
            if (surface != null)
            {
                var renderer = road.GetComponent<MeshRenderer>();
                Undo.RecordObject(renderer, "Edit road surface");
                road.Surface = surface;
                renderer.sharedMaterial = Material(map, surface);
            }
            road.Configure(map.Terrain, profile ?? road.Profile, width >= 0 ? width : road.Width,
                lift >= 0 ? lift : road.Lift, shoulder >= 0 ? shoulder : road.Shoulder);
            EditorUtility.SetDirty(road);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        public static void Remove(MapTerrainRoot map, MapRoad road)
        {
            Undo.DestroyObjectImmediate(road.gameObject);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        /// <summary>Rebuild every road, for example after the terrain heights changed.</summary>
        public static int RebuildAll(MapTerrainRoot map)
        {
            var roads = Roads(map);
            foreach (var road in roads)
                road.Rebuild();
            RefreshMaterials(map);
            return roads.Length;
        }

        /// <summary>Update the road materials to the map's current ground look (tint, wet darkening, gloss).</summary>
        public static void RefreshMaterials(MapTerrainRoot map)
        {
            foreach (var road in Roads(map))
                if (road.Surface != null && !string.IsNullOrEmpty(map.gameObject.scene.path))
                    road.GetComponent<MeshRenderer>().sharedMaterial = Material(map, road.Surface);
        }

        public static TerrainLayer DefaultSurface(TerrainData data) =>
            data.terrainLayers.FirstOrDefault(layer => layer != null &&
                (layer.name.IndexOf("road", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 layer.name.IndexOf("asphalt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 layer.name.IndexOf("gravel", StringComparison.OrdinalIgnoreCase) >= 0))
            ?? data.terrainLayers.FirstOrDefault(layer => layer != null)
            ?? throw new InvalidOperationException("The map has no Terrain Layer to texture the road with.");

        public static TerrainLayer ResolveSurface(MapTerrainRoot map, string surface)
        {
            if (string.IsNullOrWhiteSpace(surface))
                return null;
            TerrainData data = MapWorkspace.GetData(map);
            if (int.TryParse(surface, out int index))
            {
                if (index < 0 || index >= data.terrainLayers.Length)
                    throw new ArgumentException($"Surface {index} is not a layer of this map.");
                return data.terrainLayers[index];
            }
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(surface);
            if (layer != null)
                return layer;
            var record = MapResourceLibrary.Load()?.resources.FirstOrDefault(item => item.id == surface);
            return record?.asset as TerrainLayer ?? throw new ArgumentException(
                $"'{surface}' is not a layer index, Terrain Layer path or catalog surface ID.");
        }

        /// <summary>A URP Lit material that uses a Terrain Layer's textures (mask map: R metallic, G AO, A smoothness).</summary>
        public static Material Material(MapTerrainRoot map, TerrainLayer layer)
        {
            string folder = Path.GetDirectoryName(map.gameObject.scene.path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(folder))
                throw new InvalidOperationException("Save the map scene before adding roads.");
            string path = $"{folder}/{layer.name} Road.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Complex Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            // Complex Lit for the clear coat that wet roads use, like the terrain's wet film.
            var complex = Shader.Find("Universal Render Pipeline/Complex Lit");
            if (complex != null && material.shader != complex)
                material.shader = complex;
            Vector2 tile = new Vector2(Mathf.Max(layer.tileSize.x, 0.1f), Mathf.Max(layer.tileSize.y, 0.1f));
            material.SetTexture("_BaseMap", layer.diffuseTexture);
            material.SetTextureScale("_BaseMap", new Vector2(1 / tile.x, 1 / tile.y));
            material.SetColor("_BaseColor", Color.white);
            if (layer.normalMapTexture != null)
            {
                material.SetTexture("_BumpMap", layer.normalMapTexture);
                material.SetFloat("_BumpScale", layer.normalScale);
                material.EnableKeyword("_NORMALMAP");
            }
            if (layer.maskMapTexture != null)
            {
                material.SetTexture("_MetallicGlossMap", layer.maskMapTexture);
                material.SetTexture("_OcclusionMap", layer.maskMapTexture);
                material.SetFloat("_Smoothness", Mathf.Clamp01(layer.maskMapRemapMax.w));
                material.SetFloat("_OcclusionStrength", 1);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.EnableKeyword("_OCCLUSIONMAP");
            }
            else
            {
                material.SetFloat("_Smoothness", layer.smoothness);
                material.SetFloat("_Metallic", layer.metallic);
            }
            // Match the terrain's ground look so a dirt road made of the mud layer reads as the same wet mud.
            var ground = map.Terrain != null ? map.Terrain.GetComponent<MapGroundSurface>() : null;
            if (ground != null)
            {
                MapGroundSettings g = ground.Ground;
                bool mud = ground.MudLayer == layer;
                float wet = mud ? g.wetness : g.otherWetness;
                Color tint = (mud ? g.mudTint : Color.white) * (1 - wet * g.darkening);
                tint.a = 1;
                material.SetColor("_BaseColor", tint);
                float smoothness = material.GetFloat("_Smoothness");
                material.SetFloat("_Smoothness", Mathf.Lerp(smoothness, 0.5f + 0.2f * wet, wet * 0.6f));
                float film = Mathf.Clamp01(wet * Mathf.Max(g.wetFilm, 0.3f) * 0.6f);
                material.SetFloat("_ClearCoatMask", film);
                material.SetFloat("_ClearCoatSmoothness", 0.82f);
                // URP derives the _CLEARCOAT keyword from this toggle when it validates the material.
                material.SetFloat("_ClearCoat", film > 0.01f ? 1 : 0);
                if (film > 0.01f)
                    material.EnableKeyword("_CLEARCOAT");
                else
                    material.DisableKeyword("_CLEARCOAT");
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        public static object Describe(MapRoad road)
        {
            var renderer = road.GetComponent<MeshRenderer>();
            return new
            {
                id = road.Id,
                name = road.name,
                profile = road.Profile.ToString().ToLowerInvariant(),
                width = road.Width,
                lift = road.Lift,
                shoulder = road.Shoulder,
                closed = road.Container.Spline.Closed,
                length = Mathf.Round(road.Length * 10) / 10,
                points = road.Container.Spline.Select(knot =>
                {
                    Vector3 world = road.transform.TransformPoint(knot.Position);
                    return new { x = Mathf.Round(world.x * 100) / 100, z = Mathf.Round(world.z * 100) / 100 };
                }).ToArray(),
                material = renderer.sharedMaterial != null ? AssetDatabase.GetAssetPath(renderer.sharedMaterial) : null
            };
        }
    }
}
