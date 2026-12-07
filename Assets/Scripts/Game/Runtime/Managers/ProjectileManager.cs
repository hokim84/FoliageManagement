using System;
using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// Rounds in flight: <see cref="Fire(Gun, Vector3, Vector3)"/> launches a <see cref="Bullet"/> of the gun's bullet prefab
    /// (<see cref="BulletModel"/>; a default bullet without one) and starts the gun's foliage wave. Each tick every bullet
    /// flies itself and shows its own impacts on what is not a target (a target shows its own); the manager counts what they
    /// hit (<see cref="Damaged"/>), answers misses (startled monsters, an impact wave on the foliage, <see cref="Missed"/>),
    /// keeps spent rounds until their trails fade and pools them, one pool of prefab copies per bullet prefab.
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
        private readonly Dictionary<BulletModel, Stack<Bullet>> pools = new Dictionary<BulletModel, Stack<Bullet>>();
        // Spent bullets whose trail is still fading out behind the impact.
        private readonly List<Bullet> fading = new List<Bullet>();
        // Per bullet prefab, the impact set of its rounds without one: its spark colour on everything.
        private readonly Dictionary<BulletModel, ImpactSet> sparks = new Dictionary<BulletModel, ImpactSet>();
        private Transform root;
        private BulletModel defaultBullet;

        public int Shots { get; private set; }
        /// <summary>Rounds that damaged something.</summary>
        public int Hits { get; private set; }
        /// <summary>Ricochet bounces across all rounds.</summary>
        public int Ricochets { get; private set; }
        public int BulletsInFlight => bullets.Count;
        /// <summary>Spent bullets whose trails have not faded yet.</summary>
        public int FadingTrails => fading.Count;
        /// <summary>Where the last shot's foliage wave started (the muzzle tip plus the gun's offset).</summary>
        public Vector3 LastFireWaveOrigin { get; private set; }
        /// <summary>Holds the bullets (pooled ones included).</summary>
        public Transform Root => root != null ? root : root = World.CreateRoot("Projectiles");
        /// <summary>The bullet fired without a prefab: a small orange round with a short trail (made on first use).</summary>
        public BulletModel DefaultBullet => defaultBullet != null ? defaultBullet : defaultBullet = MakeDefaultBullet();
        /// <summary>Copies of bullet prefabs made so far (in flight, fading or pooled).</summary>
        public int BulletCopies { get; private set; }
        /// <summary>Something took damage from a round: the target, the hit, and the round's damage left after it.</summary>
        public event Action<IDamageable, DamageInfo> Hit;
        /// <summary>A gun fired a round: the gun, its muzzle and the round's direction (camera shake listens).</summary>
        public event Action<Gun, Vector3, Vector3> GunFired;

        /// <summary>Fires one round of <paramref name="gun"/> (its bullet prefab, per-shot foliage wave and muzzle shock) for its holder, and tells <see cref="GunFired"/>.</summary>
        public void Fire(Gun gun, Vector3 origin, Vector3 direction)
        {
            Fire(gun.Bullet, origin, direction, gun.Holder, gun.Definition.FireShock, gun.Definition.FireGrassShock);
            if (direction.sqrMagnitude < 1e-8f)
                return;
            World.Effects.MuzzleShock(origin, direction, gun.Definition.FireDistortion);
            GunFired?.Invoke(gun, origin, direction);
        }

        /// <summary>
        /// Fires one round of the <paramref name="bullet"/> prefab (null: <see cref="DefaultBullet"/>) from
        /// <paramref name="origin"/> along <paramref name="direction"/>. <paramref name="holder"/> is who fires: its colliders are skipped, its team is spared, kills are
        /// credited to it and monsters run from where it stands (null: nobody; monsters run from the local player).
        /// <paramref name="shock"/> is the foliage wave started at the muzzle tip, moved by its offset along the shot;
        /// <paramref name="grassShock"/> the procedural grass wave started at the same spot (default: none).
        /// </summary>
        public void Fire(BulletModel bullet, Vector3 origin, Vector3 direction, IGunHolder holder, FoliageShock shock,
            GrassShockSettings grassShock = default)
        {
            if (direction.sqrMagnitude < 1e-8f)
                return;
            Shots++;
            BulletModel template = bullet != null ? bullet : DefaultBullet;
            Bullet round = PoolOf(template).Count > 0 ? PoolOf(template).Pop() : NewBullet(template);
            Transform shooter = Present(holder) ? holder.transform : null;
            Transform source = shooter != null ? shooter : World.Characters.Anchor;
            round.Launch(origin, direction, shooter, source != null ? source.position : origin);
            bullets.Add(round);
            Vector3 waveAt = shock.Origin(origin, direction);
            if (World.Effects.FireWave(waveAt, shock))
                LastFireWaveOrigin = waveAt;
            // The shooter is the wave's source: its shots carry one held wave on, another gun's start their own.
            World.Effects.GrassShock(waveAt, grassShock, (object)holder ?? template, direction);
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
                PoolOf(fading[i].Template).Push(fading[i]);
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

        /// <summary>A bullet hit <paramref name="target"/>: the damage (the target shows the hit), the count and <see cref="Hit"/>.</summary>
        internal void Damaged(Bullet bullet, IDamageable target, in DamageInfo damage)
        {
            Hits++;
            target.TakeDamage(damage);
            Hit?.Invoke(target, damage);
        }

        /// <summary>A bullet stopped on ground, a wall or a turret: monsters close by run, and the foliage around it ripples.</summary>
        internal void Missed(Bullet bullet, Vector3 point, Vector3 shooterPosition)
        {
            World.Monsters.Startle(point, bullet.Projectile.StartleRadius, shooterPosition);
            World.Effects.ImpactWave(point + Vector3.up * 0.3f, bullet.Projectile.ImpactShock);
        }

        /// <summary>A bullet bounced off ground or an enemy at an acute angle (it shows the glancing hit itself).</summary>
        internal void Ricocheted(Bullet bullet, Vector3 point, Vector3 reflectedDirection) => Ricochets++;

        /// <summary>What the ground and props are made of, for a bullet's impacts.</summary>
        internal ISurfaceProbe Surfaces => World.Surfaces;
        /// <summary>Where a bullet's impacts draw.</summary>
        internal IImpactView ImpactView => World.Effects.Impacts;

        private Stack<Bullet> PoolOf(BulletModel template)
        {
            if (!pools.TryGetValue(template, out Stack<Bullet> pool))
                pools.Add(template, pool = new Stack<Bullet>());
            return pool;
        }

        // A copy of the prefab under the root, hidden until launched, and its spark set (made once per prefab).
        private Bullet NewBullet(BulletModel template)
        {
            BulletModel copy = Object.Instantiate(template, Root);
            copy.name = template.name;
            copy.gameObject.SetActive(false);
            // A prefab should have none; a collider on a round would stop the other rounds.
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            BulletCopies++;
            if (!sparks.TryGetValue(template, out ImpactSet spark))
                sparks.Add(template, spark = ImpactSet.Create(template.name + " Sparks", FlashImpact.Create(template.name + " Spark", template.SparkColor)));
            return new Bullet(this, template, copy, spark);
        }

        private BulletModel MakeDefaultBullet()
        {
            var effects = World.Effects;
            var trailColor = new Color(1f, 0.45f, 0.1f) * 3;
            BulletModel model = BulletModel.Create("Default Bullet", null,
                effects.Emissive("Default Bullet", new Color(1f, 0.8f, 0.4f), new Color(1f, 0.55f, 0.15f) * 8),
                effects.Keep(EffectManager.Additive(trailColor)), trailColor * 1.5f, parent: Root);
            model.gameObject.SetActive(false); // a template, never flown itself
            return model;
        }

        protected internal override void Shutdown()
        {
            bullets.Clear();
            fading.Clear();
            pools.Clear();
            foreach (ImpactSet spark in sparks.Values)
            {
                GameWorld.Remove(spark.Fallback);
                GameWorld.Remove(spark);
            }
            sparks.Clear();
            defaultBullet = null;
            if (root != null)
                GameWorld.Remove(root.gameObject);
        }
    }
}
