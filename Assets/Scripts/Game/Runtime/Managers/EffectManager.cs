using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PWTA.Game
{
    /// <summary>
    /// Short-lived visuals and the materials every manager shares: impact sparks (<see cref="Flash"/>), the
    /// <see cref="Debris"/> a killed monster bursts into, and foliage shock waves (one per shot; impact waves throttled by
    /// <see cref="EffectSettings.MinWaveInterval"/>), and the procedural grass's waves (<see cref="GrassShock"/>: kills,
    /// impacts and shots; several travel at once, and a gun firing without stopping holds its wave on), and the ring of bent
    /// air each shot pushes from the muzzle (<see cref="MuzzleShock"/>, pooled: a turret fires 16 a second).
    /// Each effect runs itself (<see cref="IEffect"/>); the manager makes, ticks and removes them. Materials made through <see cref="Keep"/> are destroyed when the world shuts down.
    /// </summary>
    public sealed class EffectManager : GameManager
    {
        private readonly List<Debris> debris = new List<Debris>();
        private readonly List<Flash> sparks = new List<Flash>();
        private readonly List<Material> materials = new List<Material>();
        private MuzzleShocks muzzleShocks;
        private ParticleBursts hitBursts;
        private IImpactView impacts;
        private Material litTemplate, deathSpark, kickSpark, poofSpark, wreckMarker;
        private Transform root;
        private float lastImpactWave = float.NegativeInfinity;
        // The world's scene's foliage effects, found on the first wave in Play.
        private FoliageEffects foliage;

        /// <summary>The render pipeline's default lit material, copied: the base of every lit game material.</summary>
        public Material LitTemplate
        {
            get
            {
                if (litTemplate == null)
                {
                    Material source = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
                    litTemplate = Keep(source != null ? new Material(source) : new Material(Shader.Find("Standard")));
                }
                return litTemplate;
            }
        }

        /// <summary>Holds debris and sparks.</summary>
        public Transform Root => root != null ? root : root = World.CreateRoot("Effects");
        /// <summary>Foliage shock waves started by shots and impacts.</summary>
        public int FoliageWaves { get; private set; }
        /// <summary>Procedural grass shock waves sent (<see cref="GrassShock"/>; a held wave carried on counts again).</summary>
        public int GrassShocks { get; private set; }
        /// <summary>Muzzle shocks fired (<see cref="MuzzleShock"/>; counted in Edit Mode too, where none is drawn).</summary>
        public int Distortions { get; private set; }
        /// <summary>Muzzle shocks on screen now.</summary>
        public int DistortionCount => muzzleShocks?.Live ?? 0;
        /// <summary>Muzzle shock objects made so far (the pool reuses them).</summary>
        public int DistortionViews => muzzleShocks?.Made ?? 0;
        /// <summary>Hit effects started (<see cref="HitBurst"/>; counted in Edit Mode too, where none plays).</summary>
        public int HitBursts { get; private set; }
        /// <summary>Hit effects playing now.</summary>
        public int HitBurstCount => hitBursts?.Live ?? 0;
        /// <summary>Hit effect instances made so far (the pool reuses them).</summary>
        public int HitBurstViews => hitBursts?.Made ?? 0;

        private FoliageEffects Foliage => foliage != null ? foliage : foliage = FoliageEffects.For(World.gameObject.scene);
        /// <summary>Bits a killed monster breaks off as it falls to a wreck.</summary>
        public const int WreckPieces = 4;
        public int SparkCount => sparks.Count;
        public int DebrisCount => debris.Count;

        /// <summary>Destroyed with the world. Returns <paramref name="material"/>.</summary>
        public Material Keep(Material material)
        {
            material.hideFlags = HideFlags.DontSave;
            materials.Add(material);
            return material;
        }

        /// <summary>URP particle unlit shader set to additive blending, tinted with an HDR colour (vertex colours fade it).</summary>
        public static Material Additive(Color hdr)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                return new Material(Shader.Find("Sprites/Default")) { color = hdr };
            var material = new Material(shader);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 2);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", hdr);
            return material;
        }

        /// <summary>A lit material with an HDR glow, kept with the world.</summary>
        public Material Emissive(string name, Color color, Color emission)
        {
            var material = Keep(new Material(LitTemplate));
            material.name = name;
            material.color = color;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return material;
        }

        /// <summary>A primitive without its collider or shadows, under <paramref name="parent"/> (the effects root when null).</summary>
        public Transform MakeShape(string name, PrimitiveType type, Material material, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            GameWorld.Remove(go.GetComponent<Collider>());
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.transform.SetParent(parent != null ? parent : Root, false);
            return go.transform;
        }

        /// <summary>A flash that swells to <paramref name="size"/> meters and vanishes in 0.15 s.</summary>
        public void Spark(Vector3 point, float size, Material material)
        {
            var view = MakeShape("Spark", PrimitiveType.Sphere, material);
            view.position = point;
            sparks.Add(new Flash(view, size));
        }

        /// <summary>A bright impact flash (melee kick / heavy knockback) at <paramref name="point"/>.</summary>
        public void ImpactSpark(Vector3 point, float size = 0.6f)
        {
            if (kickSpark == null)
                kickSpark = Keep(Additive(new Color(1f, 0.85f, 0.45f) * 4f));
            Spark(point, size, kickSpark);
        }

        /// <summary>
        /// A hit monster bursts: <paramref name="pieces"/> cubes of its material fly out and bounce, and a hot flash
        /// <paramref name="flash"/> meters across.
        /// </summary>
        public void Burst(Monster monster, int pieces = 10, float flash = 1.2f)
        {
            var renderer = monster.Shape != null ? monster.Shape.GetComponent<Renderer>() : null;
            Material material = renderer != null ? renderer.sharedMaterial : LitTemplate;
            Vector3 center = monster.Center;
            for (int i = 0; i < pieces; i++)
            {
                var view = MakeShape("Debris", PrimitiveType.Cube, material);
                var scale = Vector3.one * Random.Range(0.12f, 0.28f);
                view.localScale = scale;
                view.position = center + Random.insideUnitSphere * 0.3f;
                var velocity = Random.insideUnitSphere * 4 + Vector3.up * Random.Range(3f, 6f);
                debris.Add(new Debris(view, World.Ground, velocity, Random.onUnitSphere));
            }
            if (deathSpark == null)
                deathSpark = Keep(Additive(new Color(1f, 0.45f, 0.1f) * 4.5f));
            Spark(center, flash, deathSpark);
        }

        /// <summary>A soft pale flash where something vanished (an emptied wreck).</summary>
        public void Poof(Vector3 point, float size = 1.1f)
        {
            if (poofSpark == null)
                poofSpark = Keep(Additive(new Color(0.85f, 0.8f, 0.7f) * 1.6f));
            Spark(point, size, poofSpark);
        }

        /// <summary>The additive line material of the ring that marks a wreck (shared, kept with the world).</summary>
        public Material WreckMarker => wreckMarker != null ? wreckMarker : wreckMarker = Keep(Additive(Color.white));

        /// <summary>A shot's foliage wave (never throttled). False when the shock has no strength.</summary>
        public bool FireWave(Vector3 at, FoliageShock shock)
        {
            if (shock.Strength <= 0)
                return false;
            if (Application.isPlaying)
                Foliage?.Shockwaves.Trigger(at, shock.Strength, shock.Radius, shock.Speed, shock.Decay, shock.Hold);
            FoliageWaves++;
            return true;
        }

        /// <summary>
        /// A round's impact wave, at most one per <see cref="EffectSettings.MinWaveInterval"/>; with it, the small grass wave
        /// (<see cref="EffectSettings.ImpactGrassShock"/>) unless a stronger grass wave is still moving.
        /// </summary>
        public bool ImpactWave(Vector3 at, float strength)
        {
            if (strength <= 0 || World.Now - lastImpactWave < World.EffectSettings.MinWaveInterval)
                return false;
            lastImpactWave = World.Now;
            if (Application.isPlaying)
                Foliage?.Shockwaves.Trigger(at, strength, 4, 18, 4);
            FoliageWaves++;
            GrassShock(at, World.EffectSettings.ImpactGrassShock);
            return true;
        }

        /// <summary>
        /// A shock wave through the procedural grass from <paramref name="at"/> (world; only XZ matters), with
        /// <paramref name="shock"/> or the world's <see cref="EffectSettings.GrassShock"/>. It travels alongside the waves
        /// already moving (see <see cref="GrassShockwaves"/>). With a hold, another wave from the same
        /// <paramref name="source"/> within the hold carries this one on instead of starting anew. False when the shock has
        /// no strength.
        /// </summary>
        public bool GrassShock(Vector3 at, GrassShockSettings? shock = null, object source = null, Vector3? direction = null)
        {
            GrassShockSettings settings = shock ?? World.EffectSettings.GrassShock;
            if (settings.Strength <= 0)
                return false;
            if (Application.isPlaying)
                Foliage?.GrassWaves.Trigger(at, settings, source, direction);
            GrassShocks++;
            return true;
        }

        /// <summary>
        /// A shot's muzzle shock from <paramref name="muzzle"/> along <paramref name="direction"/>: a ring of bent air
        /// (<see cref="MuzzleDistortion"/>). Drawn in Play only, with the <see cref="EffectSettings.MuzzleDistortion"/>
        /// material and a pipeline that keeps the Opaque Texture. False when the shock has no strength.
        /// </summary>
        public bool MuzzleShock(Vector3 muzzle, Vector3 direction, MuzzleDistortionSettings shock)
        {
            if (shock.Strength <= 0)
                return false;
            Distortions++;
            Material material = World.EffectSettings.MuzzleDistortion;
            if (!Application.isPlaying || material == null || !SceneColorAvailable())
                return true;
            (muzzleShocks ??= new MuzzleShocks(Root)).Start(shock.Origin(muzzle, direction), direction, shock, material);
            return true;
        }

        /// <summary>
        /// Plays <paramref name="prefab"/> (a <see cref="ParticleImpact"/>'s particle effect), <paramref name="scale"/> times its size,
        /// once at <paramref name="point"/>, its forward along <paramref name="facing"/>. Played in Play only; false without a prefab.
        /// </summary>
        public bool HitBurst(ParticleSystem prefab, Vector3 point, Vector3 facing, float scale = 1)
        {
            if (prefab == null)
                return false;
            HitBursts++;
            if (Application.isPlaying)
                (hitBursts ??= new ParticleBursts(Root)).Start(prefab, point, facing, scale);
            return true;
        }

        /// <summary>Where impact effects draw (<see cref="ImpactEffect"/>); setup code and tests may put their own.</summary>
        public IImpactView Impacts { get => impacts ??= new ImpactView(this); internal set => impacts = value; }

        // The distortion reads the opaque picture; without it the quad would show a blank.
        private static bool SceneColorAvailable()
        {
            var pipeline = UniversalRenderPipeline.asset;
            return pipeline != null && pipeline.supportsCameraOpaqueTexture;
        }

        protected internal override void Tick(float dt)
        {
            Run(debris, dt);
            Run(sparks, dt);
            muzzleShocks?.Tick(dt);
            hitBursts?.Tick(dt);
        }

        // Ticks every effect of the list and removes those that are over.
        internal static void Run<T>(List<T> effects, float dt) where T : IEffect
        {
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                if (!effects[i].Tick(dt))
                    continue;
                effects[i].Remove();
                effects.RemoveAt(i);
            }
        }

        protected internal override void Shutdown()
        {
            debris.Clear();
            sparks.Clear();
            muzzleShocks?.Dispose();
            muzzleShocks = null;
            hitBursts?.Dispose();
            hitBursts = null;
            impacts = null;
            if (root != null)
                GameWorld.Remove(root.gameObject);
            foreach (var material in materials)
                GameWorld.Remove(material);
            materials.Clear();
        }
    }
}
