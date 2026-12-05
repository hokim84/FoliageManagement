using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>The materials of one kind of round: its body, its trail and its sparks (made once per projectile asset).</summary>
    public sealed class ProjectileLook
    {
        public ProjectileLook(Material bullet, Material trail, Material spark)
        {
            Bullet = bullet;
            Trail = trail;
            Spark = spark;
        }

        public Material Bullet { get; }
        public Material Trail { get; }
        public Material Spark { get; }
    }

    /// <summary>
    /// One round. It flies straight, raycasting each step nearest first: an <see cref="IDamageable"/> of a hostile team
    /// takes damage and the round passes through while it has penetration left; the shooter's own colliders and its own
    /// team are passed without harm; anything else (ground, walls, turrets) stops it. It tells its
    /// <see cref="ProjectileManager"/> about each hit and miss. A spent round keeps its trail until it has faded.
    /// </summary>
    public sealed class Bullet
    {
        private readonly ProjectileManager owner;
        private readonly Transform view;
        private readonly MeshRenderer mesh;
        private readonly TrailRenderer trail;
        // Targets it already hit, so a pierced one is not hit twice.
        private readonly List<IDamageable> struck = new List<IDamageable>();
        private ProjectileLook look;
        private Vector3 position, velocity;
        private float travelled, fadeUntil, damage;
        private int pierceLeft;
        // Who fired (null: nobody in particular), its team, and where it stood, which monsters run from.
        private Transform shooter;
        private Team team;
        private Vector3 shooterPosition;

        public Bullet(ProjectileManager owner, Transform bulletView, TrailRenderer bulletTrail)
        {
            this.owner = owner;
            view = bulletView;
            mesh = bulletView.GetComponent<MeshRenderer>();
            trail = bulletTrail;
        }

        public ProjectileDefinition Projectile { get; private set; }
        public Vector3 Position => position;

        /// <summary>
        /// Sends the round from <paramref name="origin"/> along <paramref name="direction"/> for <paramref name="firedBy"/>
        /// (null: nobody), who stood at <paramref name="firedFrom"/>.
        /// </summary>
        public void Launch(ProjectileDefinition projectile, ProjectileLook roundLook, Vector3 origin, Vector3 direction,
            Transform firedBy, Vector3 firedFrom)
        {
            Projectile = projectile;
            look = roundLook;
            velocity = direction.normalized * projectile.Speed;
            position = origin;
            travelled = 0;
            damage = projectile.Damage;
            pierceLeft = projectile.Penetration;
            struck.Clear();
            shooter = firedBy;
            team = GameEntity.TeamOf(firedBy);
            shooterPosition = firedFrom;
            view.SetPositionAndRotation(origin, Quaternion.LookRotation(velocity) * Quaternion.Euler(90, 0, 0));
            // The capsule mesh is 1 m across and 2 m long: the body is BodyWidth across and 0.6 m long at size 1.
            view.localScale = new Vector3(projectile.BodyWidth, 0.3f, projectile.BodyWidth) * projectile.Size;
            mesh.sharedMaterial = look.Bullet;
            mesh.enabled = true;
            view.gameObject.SetActive(true);
            trail.sharedMaterial = look.Trail;
            trail.time = projectile.TrailTime;
            trail.widthMultiplier = projectile.TrailWidth * projectile.Size;
            trail.Clear(); // a pooled bullet must not streak from where it last landed
            trail.emitting = projectile.TrailTime > 0;
        }

        /// <summary>Flies <paramref name="dt"/> seconds. True when the round is spent: it stopped on something or ran out of range.</summary>
        public bool Fly(float dt)
        {
            float speed = velocity.magnitude;
            float step = speed * dt;
            Vector3 direction = velocity / speed;
            if (HitAlong(direction, step, out Vector3 stop))
            {
                view.position = stop; // the trail ends at the impact
                return true;
            }
            position += direction * step;
            travelled += step;
            view.position = position;
            return travelled >= Projectile.Range;
        }

        // Everything along this step, nearest first. True when the round stopped, at stop.
        private bool HitAlong(Vector3 direction, float step, out Vector3 stop)
        {
            stop = default;
            int count = owner.CastSorted(position, direction, step, out RaycastHit[] hits);
            for (int k = 0; k < count; k++)
            {
                RaycastHit hit = hits[k];
                if (shooter != null && hit.collider.transform.IsChildOf(shooter))
                    continue;
                // A trigger only counts if it explicitly accepts projectile hits on the collider object.
                var target = hit.collider.isTrigger ? hit.collider.GetComponent<IDamageable>() :
                    hit.collider.GetComponentInParent<IDamageable>();
                if (target == null)
                {
                    if (hit.collider.isTrigger)
                        continue;
                    owner.Missed(this, hit.point, look, shooterPosition);
                    stop = hit.point;
                    return true;
                }
                if (!target.Alive || struck.Contains(target) || !Teams.Hostile(team, target.Team))
                    continue;
                struck.Add(target);
                owner.Damaged(target, new DamageInfo(damage, team, velocity, hit.point, shooterPosition, shooter), look);
                if (pierceLeft <= 0)
                {
                    stop = hit.point;
                    return true;
                }
                pierceLeft--;
                damage *= Projectile.PenetrationDamageKeep;
            }
            return false;
        }

        /// <summary>The round disappears at <paramref name="now"/>, but its trail stays until it has faded.</summary>
        public void Retire(float now)
        {
            mesh.enabled = false;
            trail.emitting = false;
            fadeUntil = now + Projectile.TrailTime;
        }

        public bool HasFaded(float now) => now >= fadeUntil;

        /// <summary>Hides the round for the pool.</summary>
        public void Park() => view.gameObject.SetActive(false);
    }
}
