using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// The muzzle shocks on screen (<see cref="MuzzleDistortion"/>) and the quads they draw on: a quad that is done goes
    /// back to the pool for the next shot (a turret fires 16 a second). <see cref="EffectManager"/> owns one;
    /// <see cref="Dispose"/> destroys the shared quad mesh (the quads go with the effects root).
    /// </summary>
    public sealed class MuzzleShocks : IDisposable
    {
        private readonly Transform root;
        private readonly List<MuzzleDistortion> live = new List<MuzzleDistortion>();
        private readonly Stack<MuzzleDistortion> pool = new Stack<MuzzleDistortion>();
        private readonly System.Random tears = new System.Random();
        private Mesh quad;

        /// <param name="parent">Where the quads go.</param>
        public MuzzleShocks(Transform parent) => root = parent;

        /// <summary>Shocks on screen now.</summary>
        public int Live => live.Count;
        /// <summary>Quads made so far.</summary>
        public int Made { get; private set; }

        /// <summary>A blast at <paramref name="at"/> for a shot along <paramref name="shot"/>, drawn with <paramref name="material"/>; each tears its own way.</summary>
        public void Start(Vector3 at, Vector3 shot, MuzzleDistortionSettings shock, Material material)
        {
            MuzzleDistortion ring = pool.Count > 0 ? pool.Pop() : Make(material);
            ring.Start(at, shot, shock, (float)tears.NextDouble() * 100);
            live.Add(ring);
        }

        public void Tick(float dt) => EffectManager.Run(live, dt);

        private MuzzleDistortion Make(Material material)
        {
            var go = new GameObject("Muzzle Shock", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.GetComponent<MeshFilter>().sharedMesh = Quad;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Made++;
            return new MuzzleDistortion(renderer, pool.Push);
        }

        // A quad of -1..1 that the shader turns to the camera; its bounds hold it whichever way it turns.
        private Mesh Quad
        {
            get
            {
                if (quad != null)
                    return quad;
                quad = new Mesh
                {
                    name = "Muzzle Shock Quad",
                    hideFlags = HideFlags.DontSave,
                    vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) },
                    triangles = new[] { 0, 2, 1, 0, 3, 2 },
                    bounds = new Bounds(Vector3.zero, Vector3.one * 2.5f),
                };
                return quad;
            }
        }

        public void Dispose()
        {
            live.Clear();
            pool.Clear();
            GameWorld.Remove(quad);
            quad = null;
        }
    }
}
