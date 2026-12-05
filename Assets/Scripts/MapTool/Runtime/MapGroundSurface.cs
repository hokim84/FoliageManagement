using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace PWTA.MapTool
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Terrain))]
    [MovedFrom(false, sourceNamespace: "PWTA.MapTool", sourceAssembly: "PWTA.MapTool.Runtime", sourceClassName: "TerrainSurfaceTracks")]
    public sealed class MapGroundSurface : MonoBehaviour
    {
        [SerializeField] private TerrainLayer mudLayer;
        [SerializeField, Range(128, 4096)] private int resolution = 1024;
        [SerializeField, Range(0, 1)] private float wetness = 0.7f;
        [SerializeField, Min(0)] private float rutDepth = 0.025f;
        [SerializeField] private bool hasGround;
        [SerializeField] private MapGroundSettings ground = MapGroundSettings.Default;
        [Tooltip("Layers with a direction (ruts, ploughed rows) that hex-tiling may only rotate slightly.")]
        [SerializeField] private TerrainLayer[] directionalLayers = Array.Empty<TerrainLayer>();

        /// <summary>Hex-tiling rotation range (fraction of +-180 degrees) for ordinary layers: enough to hide the
        /// repeat without turning streaky scans into a herringbone.</summary>
        public const float FreeRotation = 0.35f;
        /// <summary>Directional layers (ruts, rows) are only shifted, never rotated: even +-15 degrees kinks long
        /// parallel lines into chevrons. They also get cells twice as large so the lines stay long.</summary>
        public const float DirectionalRotation = 0f;

        private static readonly int TrackMapId = Shader.PropertyToID("_MapTrackMask");
        private static readonly int TrackAreaId = Shader.PropertyToID("_MapTrackArea");
        private static readonly int MudChannelId = Shader.PropertyToID("_MapMudChannel");
        private static readonly int SurfaceId = Shader.PropertyToID("_MapMudSurface");
        private static readonly int GroundAId = Shader.PropertyToID("_MapGroundA");
        private static readonly int GroundBId = Shader.PropertyToID("_MapGroundB");
        private static readonly int GroundTintId = Shader.PropertyToID("_MapGroundTint");
        private static readonly int TilingId = Shader.PropertyToID("_MapTiling");
        private static readonly int TilingRotationId = Shader.PropertyToID("_MapTilingRotation");
        private static readonly int TilingCellsId = Shader.PropertyToID("_MapTilingCells");
        private static readonly int MacroId = Shader.PropertyToID("_MapMacro");

        private Terrain terrain;
        private Texture2D mask;
        private MaterialPropertyBlock properties;
        private bool dirty;

        public TerrainLayer MudLayer => mudLayer;

        public TerrainLayer[] DirectionalLayers => directionalLayers ?? Array.Empty<TerrainLayer>();

        public void SetDirectionalLayers(TerrainLayer[] layers)
        {
            directionalLayers = layers ?? Array.Empty<TerrainLayer>();
            Initialize();
        }

        public MapGroundSettings Ground
        {
            get
            {
                if (hasGround)
                    return ground;
                // Components saved before ground settings existed keep their wetness.
                var legacy = MapGroundSettings.Default;
                legacy.wetness = wetness;
                return legacy;
            }
        }

        public void SetGround(MapGroundSettings settings)
        {
            ground = settings;
            wetness = settings.wetness;
            hasGround = true;
            Initialize();
        }

        public void SetMudLayer(TerrainLayer layer)
        {
            mudLayer = layer;
            Initialize();
        }

        private void OnEnable() => Initialize();

        private void OnValidate()
        {
            if (isActiveAndEnabled)
                Initialize();
        }

        private void Initialize()
        {
            terrain = GetComponent<Terrain>();
            properties ??= new MaterialPropertyBlock();
            if (Application.IsPlaying(gameObject) && mask == null)
            {
                int dimension = Mathf.Min(Mathf.ClosestPowerOfTwo(resolution), SystemInfo.maxTextureSize);
                mask = new Texture2D(dimension, dimension, TextureFormat.R8, false, true)
                {
                    name = "Session tire tracks",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                var initialPixels = mask.GetRawTextureData<byte>();
                for (int i = 0; i < initialPixels.Length; i++)
                    initialPixels[i] = 0;
                mask.Apply(false);
            }
            Bind();
        }

        public void Bind()
        {
            if (terrain == null)
                terrain = GetComponent<Terrain>();
            if (terrain == null || terrain.terrainData == null)
                return;
            properties ??= new MaterialPropertyBlock();
            Vector3 position = terrain.GetPosition();
            Vector3 size = terrain.terrainData.size;
            int channel = Array.IndexOf(terrain.terrainData.terrainLayers, mudLayer);
            var weights = Vector4.zero;
            if (mudLayer != null && channel >= 0 && channel < 4)
                weights[channel] = 1;
            MapGroundSettings g = Ground;
            terrain.GetSplatMaterialPropertyBlock(properties);
            properties.SetTexture(TrackMapId, mask != null ? mask : Texture2D.blackTexture);
            properties.SetVector(TrackAreaId, new Vector4(position.x, position.z, 1 / size.x, 1 / size.z));
            properties.SetVector(MudChannelId, weights);
            properties.SetVector(SurfaceId, new Vector4(g.wetness, rutDepth, mask != null ? 1f / mask.width : 1f, g.otherWetness));
            properties.SetVector(GroundAId, new Vector4(g.puddleLevel, g.puddleSoftness, g.darkening, g.specularBoost));
            properties.SetVector(GroundBId, new Vector4(g.parallaxDepth, g.parallaxDistance, g.cavity, g.ripple));
            properties.SetVector(GroundTintId, new Vector4(g.mudTint.r, g.mudTint.g, g.mudTint.b, g.wetFilm));
            float cells = g.tilingCells > 0 ? g.tilingCells : 0.7f;
            var rotation = Vector4.one * FreeRotation;
            var cellsPerLayer = Vector4.one * cells;
            TerrainLayer[] layers = terrain.terrainData.terrainLayers;
            for (int i = 0; i < Mathf.Min(4, layers.Length); i++)
                if (layers[i] != null && Array.IndexOf(DirectionalLayers, layers[i]) >= 0)
                {
                    rotation[i] = DirectionalRotation;
                    cellsPerLayer[i] = cells * 0.5f;
                }
            properties.SetVector(TilingId, new Vector4(g.antiTiling, g.tilingContrast, cells, g.boundaryBreakup));
            properties.SetVector(TilingRotationId, rotation);
            properties.SetVector(TilingCellsId, cellsPerLayer);
            float macroInfluence = Mathf.Min(1, g.macroVariation * 2);
            properties.SetVector(MacroId, new Vector4(g.macroVariation, g.macroScale > 0 ? g.macroScale : 28, macroInfluence, macroInfluence));
            terrain.SetSplatMaterialPropertyBlock(properties);
        }

        /// <summary>Presses a track of <paramref name="width"/> meters between two consecutive ground contacts.</summary>
        public void StampSegment(Vector3 from, Vector3 to, float width, float pressure = 1)
        {
            if (mask == null || width <= 0 || pressure <= 0)
                return;

            var start = new Vector2(from.x, from.z);
            var delta = new Vector2(to.x, to.z) - start;
            float length = delta.magnitude;
            if (length < 0.0001f)
                return;
            Vector2 forward = delta / length;
            Vector3 origin = terrain.GetPosition();
            Vector3 size = terrain.terrainData.size;
            int dimension = mask.width;
            var step = new Vector2(size.x / dimension, size.z / dimension);
            Vector2 end = start + delta;
            float radius = width * 0.5f;
            var min = Vector2.Min(start, end) - Vector2.one * radius;
            var max = Vector2.Max(start, end) + Vector2.one * radius;
            int xMin = Mathf.Max(0, Mathf.FloorToInt((min.x - origin.x) / step.x));
            int xMax = Mathf.Min(dimension - 1, Mathf.FloorToInt((max.x - origin.x) / step.x));
            int zMin = Mathf.Max(0, Mathf.FloorToInt((min.y - origin.z) / step.y));
            int zMax = Mathf.Min(dimension - 1, Mathf.FloorToInt((max.y - origin.z) / step.y));
            var pixels = mask.GetRawTextureData<byte>();
            for (int z = zMin; z <= zMax; z++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    var world = new Vector2(origin.x + (x + 0.5f) * step.x, origin.z + (z + 0.5f) * step.y);
                    Vector2 offset = world - start;
                    float along = Vector2.Dot(offset, forward);
                    Vector2 nearest = start + forward * Mathf.Clamp(along, 0, length);
                    float edge = Mathf.Clamp01(1 - (world - nearest).magnitude / radius);
                    if (edge <= 0)
                        continue;
                    int value = Mathf.RoundToInt(255 * Mathf.Clamp01(pressure * Mathf.SmoothStep(0, 1, edge * 2)));
                    int index = z * dimension + x;
                    if (value <= pixels[index])
                        continue;
                    pixels[index] = (byte)value;
                    dirty = true;
                }
            }
        }


        private void LateUpdate()
        {
            if (!dirty)
                return;
            mask.Apply(false);
            dirty = false;
        }

        private void OnDisable()
        {
            if (mask != null)
            {
                if (Application.isPlaying)
                    Destroy(mask);
                else
                    DestroyImmediate(mask);
            }
            mask = null;
            dirty = false;
            Bind();
        }
    }
}
