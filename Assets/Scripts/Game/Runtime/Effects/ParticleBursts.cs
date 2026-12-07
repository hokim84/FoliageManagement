using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// One play of a particle effect prefab (a monster's hit effect): placed, played once, over when no particle of it is
    /// left; then its instance goes back to <see cref="ParticleBursts"/> for the next.
    /// </summary>
    public sealed class ParticleBurst : IEffect
    {
        private readonly Action<ParticleBurst> done;

        internal ParticleBurst(ParticleSystem instance, ParticleSystem prefab, Action<ParticleBurst> release)
        {
            System = instance;
            Prefab = prefab;
            done = release;
        }

        public ParticleSystem System { get; }
        public ParticleSystem Prefab { get; }

        /// <summary>Plays it at <paramref name="point"/>, its forward along <paramref name="facing"/>, <paramref name="scale"/> times its size, from the start.</summary>
        public void Play(Vector3 point, Vector3 facing, float scale = 1)
        {
            Quaternion turn = facing.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(facing) : Quaternion.identity;
            System.transform.SetPositionAndRotation(point, turn);
            System.transform.localScale = Vector3.one * scale;
            System.gameObject.SetActive(true);
            System.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            System.Play(true);
        }

        public bool Tick(float dt) => System == null || !System.IsAlive(true);

        public void Remove()
        {
            if (System != null)
            {
                System.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                System.gameObject.SetActive(false);
            }
            done(this);
        }
    }

    /// <summary>
    /// The particle bursts playing (monster hit effects) and a pool of instances per prefab: a turret's stream of hits
    /// reuses a handful. At most <see cref="MaxLive"/> play at once; one more restarts the oldest.
    /// <see cref="EffectManager"/> owns one; the instances go with the effects root.
    /// </summary>
    public sealed class ParticleBursts : IDisposable
    {
        public const int MaxLive = 24;

        private readonly Transform root;
        private readonly List<ParticleBurst> live = new List<ParticleBurst>();
        private readonly Dictionary<ParticleSystem, Stack<ParticleBurst>> pools = new Dictionary<ParticleSystem, Stack<ParticleBurst>>();

        /// <param name="parent">Where the instances go.</param>
        public ParticleBursts(Transform parent) => root = parent;

        /// <summary>Bursts playing now.</summary>
        public int Live => live.Count;
        /// <summary>Instances made so far.</summary>
        public int Made { get; private set; }

        public void Start(ParticleSystem prefab, Vector3 point, Vector3 facing, float scale = 1)
        {
            ParticleBurst burst;
            if (live.Count >= MaxLive)
            {
                burst = live[0]; // the oldest starts over here
                live.RemoveAt(0);
                if (burst.Prefab != prefab)
                {
                    burst.Remove();
                    burst = Take(prefab);
                }
            }
            else
                burst = Take(prefab);
            burst.Play(point, facing, scale);
            live.Add(burst);
        }

        public void Tick(float dt) => EffectManager.Run(live, dt);

        private ParticleBurst Take(ParticleSystem prefab)
        {
            Stack<ParticleBurst> pool = PoolOf(prefab);
            if (pool.Count > 0)
                return pool.Pop();
            ParticleSystem instance = UnityEngine.Object.Instantiate(prefab, root, false);
            instance.name = prefab.name;
            Made++;
            return new ParticleBurst(instance, prefab, b => PoolOf(b.Prefab).Push(b));
        }

        private Stack<ParticleBurst> PoolOf(ParticleSystem prefab)
        {
            if (!pools.TryGetValue(prefab, out Stack<ParticleBurst> pool))
                pools.Add(prefab, pool = new Stack<ParticleBurst>());
            return pool;
        }

        public void Dispose()
        {
            live.Clear();
            pools.Clear();
        }
    }
}
