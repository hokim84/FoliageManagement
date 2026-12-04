using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// Rounds in flight: <see cref="Fire(Gun, Vector3, Vector3)"/> launches a <see cref="Bullet"/> straight along the aim,
    /// starts the gun's foliage wave and makes each round's materials once. Each tick every bullet flies itself; the
    /// manager counts what they hit (<see cref="Damaged"/>), answers misses (sparks, startled monsters, an impact wave on
    /// the foliage, <see cref="Missed"/>), keeps spent rounds until their trails fade and pools them.
    /// </summary>
    public sealed class ProjectileManager : GameManager
    {
        private sealed class HitDistance : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        private readonly RaycastHit[] stepHits = new RaycastHit[32];
        private readonly HitDistance byDistance = new HitDistance();
        private readonly List<Bullet> bullets = new List<Bullet>();
        private readonly Stack<Bullet> pool = new Stack<Bullet>();
        // Spent bullets whose trail is still fading out behind the impact.
        private readonly List<Bullet> fading = new List<Bullet>();
        private readonly Dictionary<ProjectileDefinition, ProjectileLook> looks = new Dictionary<ProjectileDefinition, ProjectileLook>();
        private Transform root;

        public int Shots { get; private set; }
        /// <summary>Rounds that damaged something.</summary>
        public int Hits { get; private set; }
        public int BulletsInFlight => bullets.Count;
        /// <summary>Spent bullets whose trails have not faded yet.</summary>
        public int FadingTrails => fading.Count;
        /// <summary>Where the last shot's foliage wave started (the muzzle tip plus the gun's offset).</summary>
        public Vector3 LastFireWaveOrigin { get; private set; }
        /// <summary>Holds the bullets (pooled ones included).</summary>
        public Transform Root => root != null ? root : root = World.CreateRoot("Projectiles");
        /// <summary>Something took damage from a round: the target, the hit, and the round's damage left after it.</summary>
        public event Action<IDamageable, DamageInfo> Hit;

        /// <summary>Fires one round of <paramref name="gun"/> (its projectile and per-shot foliage wave) for its holder.</summary>
        public void Fire(Gun gun, Vector3 origin, Vector3 direction) =>
            Fire(gun.Projectile, origin, direction, gun.Holder, gun.Definition.FireShock);

        /// <summary>
        /// Fires one <paramref name="projectile"/> from <paramref name="origin"/> along <paramref name="direction"/> (guns do
        /// not scatter). <paramref name="holder"/> is who fires: its colliders are skipped, its team is spared, kills are
        /// credited to it and monsters run from where it stands (null: nobody; monsters run from the local player).
        /// <paramref name="shock"/> is the foliage wave started at the muzzle tip, moved by its offset along the shot.
        /// </summary>
        public void Fire(ProjectileDefinition projectile, Vector3 origin, Vector3 direction, IGunHolder holder, FoliageShock shock)
        {
            if (projectile == null || direction.sqrMagnitude < 1e-8f)
                return;
            Shots++;
            Bullet bullet = pool.Count > 0 ? pool.Pop() : NewBullet();
            Transform shooter = Present(holder) ? holder.transform : null;
            Transform source = shooter != null ? shooter : World.Characters.Anchor;
            bullet.Launch(projectile, LookOf(projectile), origin, direction, shooter, source != null ? source.position : origin);
            bullets.Add(bullet);
            Vector3 waveAt = shock.Origin(origin, direction);
            if (World.Effects.FireWave(waveAt, shock))
                LastFireWaveOrigin = waveAt;
        }

        // A holder that is still there (a destroyed component compares equal to null only through UnityEngine.Object).
        private static bool Present(IGunHolder holder) => holder is Object component ? component != null : holder != null;

        protected internal override void Tick(float dt)
        {
            Physics.SyncTransforms();
            for (int i = bullets.Count - 1; i >= 0; i--)
            {
                if (!bullets[i].Fly(dt))
                    continue;
                Bullet spent = bullets[i];
                bullets.RemoveAt(i);
                spent.Retire(World.Now);
                fading.Add(spent);
            }
            for (int i = fading.Count - 1; i >= 0; i--)
            {
                if (!fading[i].HasFaded(World.Now))
                    continue;
                fading[i].Park();
                pool.Push(fading[i]);
                fading.RemoveAt(i);
            }
        }

        /// <summary>Everything a ray from <paramref name="from"/> meets within <paramref name="distance"/>, nearest first (for bullets).</summary>
        internal int CastSorted(Vector3 from, Vector3 direction, float distance, out RaycastHit[] hits)
        {
            int count = Physics.RaycastNonAlloc(from, direction, stepHits, distance, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(stepHits, 0, count, byDistance);
            hits = stepHits;
            return count;
        }

        /// <summary>A bullet hit <paramref name="target"/>: a spark, the damage, the count and <see cref="Hit"/>.</summary>
        internal void Damaged(IDamageable target, in DamageInfo damage, ProjectileLook look)
        {
            World.Effects.Spark(damage.Point, 0.6f, look.Spark);
            Hits++;
            target.TakeDamage(damage);
            Hit?.Invoke(target, damage);
        }

        /// <summary>A bullet stopped on ground, a wall or a turret: monsters close by run, and the foliage around it ripples.</summary>
        internal void Missed(Bullet bullet, Vector3 point, ProjectileLook look, Vector3 shooterPosition)
        {
            World.Effects.Spark(point, 0.4f, look.Spark);
            World.Monsters.Startle(point, bullet.Projectile.StartleRadius, shooterPosition);
            World.Effects.ImpactWave(point + Vector3.up * 0.3f, bullet.Projectile.ImpactShock);
        }

        // The round's lit, emissive material and its additive trail and spark materials.
        private ProjectileLook LookOf(ProjectileDefinition projectile)
        {
            if (looks.TryGetValue(projectile, out ProjectileLook look))
                return look;
            var effects = World.Effects;
            look = new ProjectileLook(effects.Emissive(projectile.name, new Color(1f, 0.8f, 0.4f), projectile.Emission),
                effects.Keep(EffectManager.Additive(projectile.TrailColor)),
                effects.Keep(EffectManager.Additive(projectile.TrailColor * 1.5f)));
            looks.Add(projectile, look);
            return look;
        }

        private Bullet NewBullet()
        {
            Transform view = World.Effects.MakeShape("Bullet", PrimitiveType.Capsule, World.Effects.LitTemplate, Root);
            var trail = view.gameObject.AddComponent<TrailRenderer>();
            trail.minVertexDistance = 0.1f;
            trail.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
            trail.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) },
            };
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.autodestruct = false;
            return new Bullet(this, view, trail);
        }

        protected internal override void Shutdown()
        {
            bullets.Clear();
            fading.Clear();
            pool.Clear();
            looks.Clear();
            if (root != null)
                GameWorld.Remove(root.gameObject);
        }
    }
}
