using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace PWTA.MapTool
{
    /// <summary>Look of the ground on a map terrain: wet mud, standing water, parallax depth and exaggerated reflections.</summary>
    [Serializable]
    public struct MapGroundSettings
    {
        [Tooltip("How wet the mud layer is.")]
        [Range(0, 1)] public float wetness;
        [Tooltip("How wet every other layer is.")]
        [Range(0, 1)] public float otherWetness;
        [Tooltip("Water fills the mud layer height map below this level (0 = no puddles).")]
        [Range(0, 1)] public float puddleLevel;
        [Range(0.01f, 0.5f)] public float puddleSoftness;
        [Tooltip("How much wetness darkens the ground.")]
        [Range(0, 0.9f)] public float darkening;
        [Tooltip("Above 1 adds extra, exaggerated reflection and sun glint on wet surfaces.")]
        [Range(1, 4)] public float specularBoost;
        [Tooltip("Parallax occlusion depth in meters (0 = off).")]
        [Range(0, 0.25f)] public float parallaxDepth;
        [Tooltip("Parallax fades out up to this camera distance in meters.")]
        [Range(2, 60)] public float parallaxDistance;
        [Tooltip("Darkens and occludes the low parts of the layer height maps.")]
        [Range(0, 1)] public float cavity;
        [Tooltip("Animated rain ripples on standing water.")]
        [Range(0, 1)] public float ripple;
        [Tooltip("Colour multiplied onto the mud layer.")]
        public Color mudTint;
        [Tooltip("Strength of the glossy wet film (clear coat).")]
        [Range(0, 1)] public float wetFilm;
        [Tooltip("Hex-tiling: every layer texture is laid in randomly shifted and rotated cells so it does not repeat on a grid (0 = off). Scales the random rotation.")]
        [Range(0, 1)] public float antiTiling;
        [Tooltip("How sharply the hex cells blend; higher keeps more contrast in the overlaps.")]
        [Range(0, 1)] public float tilingContrast;
        [Tooltip("Hex cells per texture tile; lower keeps larger pieces of the texture intact.")]
        [Range(0.25f, 2)] public float tilingCells;
        [Tooltip("Large-scale variation of brightness, colour, wetness and water level across the map.")]
        [Range(0, 1)] public float macroVariation;
        [Tooltip("Size of the large-scale variation in meters.")]
        [Range(5, 150)] public float macroScale;
        [Tooltip("Breaks the borders between layers into irregular, height-driven patches.")]
        [Range(0, 1)] public float boundaryBreakup;

        public static MapGroundSettings Default => Preset("damp");

        public static readonly string[] PresetNames = { "dry_soil", "damp", "black_mud", "flooded" };

        public static string Describe(string preset) => preset switch
        {
            "dry_soil" => "Dry ground, a little relief, no water.",
            "damp" => "Damp mud with a few small puddles.",
            "black_mud" => "Black, wet tidal-flat mud: deep relief, glossy film and puddles in every hollow, exaggerated reflections.",
            "flooded" => "Waterlogged mud: wide standing water with rain ripples.",
            _ => ""
        };

        public static MapGroundSettings Preset(string name) => name switch
        {
            "dry_soil" => new MapGroundSettings
            {
                wetness = 0.1f, otherWetness = 0, puddleLevel = 0, puddleSoftness = 0.08f, darkening = 0.1f,
                specularBoost = 1, parallaxDepth = 0.03f, parallaxDistance = 15, cavity = 0.3f, ripple = 0,
                mudTint = Color.white, wetFilm = 0,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.35f, macroScale = 28, boundaryBreakup = 0.5f
            },
            "damp" => new MapGroundSettings
            {
                wetness = 0.55f, otherWetness = 0.15f, puddleLevel = 0.15f, puddleSoftness = 0.06f, darkening = 0.3f,
                specularBoost = 1.3f, parallaxDepth = 0.05f, parallaxDistance = 16, cavity = 0.4f, ripple = 0,
                mudTint = new Color(0.85f, 0.82f, 0.8f), wetFilm = 0.4f,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.5f, macroScale = 28, boundaryBreakup = 0.6f
            },
            "black_mud" => new MapGroundSettings
            {
                wetness = 1, otherWetness = 0.35f, puddleLevel = 0.3f, puddleSoftness = 0.05f, darkening = 0.55f,
                specularBoost = 2.2f, parallaxDepth = 0.09f, parallaxDistance = 18, cavity = 0.6f, ripple = 0,
                mudTint = new Color(0.38f, 0.33f, 0.3f), wetFilm = 0.85f,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.5f, macroScale = 28, boundaryBreakup = 0.6f
            },
            "flooded" => new MapGroundSettings
            {
                wetness = 1, otherWetness = 0.5f, puddleLevel = 0.6f, puddleSoftness = 0.04f, darkening = 0.6f,
                specularBoost = 2.5f, parallaxDepth = 0.06f, parallaxDistance = 18, cavity = 0.4f, ripple = 0.5f,
                mudTint = new Color(0.4f, 0.36f, 0.32f), wetFilm = 1,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.5f, macroScale = 28, boundaryBreakup = 0.6f
            },
            _ => throw new ArgumentException($"Unknown ground preset '{name}'. Choose one of: {string.Join(", ", PresetNames)}.")
        };
    }

    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Terrain))]
    [MovedFrom(false, sourceNamespace: "PWTA.MapTool", sourceAssembly: "PWTA.MapTool.Runtime", sourceClassName: "TerrainSurfaceTracks")]
    public sealed class MapGroundSurface : MonoBehaviour
    {
        [SerializeField] private TerrainLayer mudLayer;
        [SerializeField] private Texture2D tread;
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
        private Color32[] treadPixels;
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

        public void SetSurface(TerrainLayer layer, Texture2D treadPattern)
        {
            mudLayer = layer;
            tread = treadPattern;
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
            treadPixels = tread != null && tread.isReadable ? tread.GetPixels32() : null;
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

        // The caller supplies consecutive ground contacts and cumulative rolling distance.
        public void StampSegment(Vector3 from, Vector3 to, float width, float repeatDistance,
            float distanceAtStart, float pressure = 1)
        {
            if (mask == null || width <= 0 || repeatDistance <= 0 || pressure <= 0)
                return;

            var start = new Vector2(from.x, from.z);
            var delta = new Vector2(to.x, to.z) - start;
            float length = delta.magnitude;
            if (length < 0.0001f)
                return;
            Vector2 forward = delta / length;
            Vector2 right = new Vector2(forward.y, -forward.x);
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
                    float across = Vector2.Dot(offset, right) / width + 0.5f;
                    float phase = Mathf.Repeat((distanceAtStart + along) / repeatDistance, 1);
                    float pattern = SampleTread(across, phase);
                    int value = Mathf.RoundToInt(255 * Mathf.Clamp01(pressure * Mathf.SmoothStep(0, 1, edge * 2) * pattern));
                    int index = z * dimension + x;
                    if (value <= pixels[index])
                        continue;
                    pixels[index] = (byte)value;
                    dirty = true;
                }
            }
        }

        private float SampleTread(float across, float phase)
        {
            if (treadPixels == null)
                return 1;
            int x = Mathf.Clamp((int)(across * tread.width), 0, tread.width - 1);
            int y = Mathf.Clamp((int)(phase * tread.height), 0, tread.height - 1);
            return treadPixels[y * tread.width + x].r / 255f;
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
