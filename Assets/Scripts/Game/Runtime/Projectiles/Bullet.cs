using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// One round. It flies straight, raycasting each step nearest first: an <see cref="IDamageable"/> of a hostile team
    /// takes damage and the round passes through while it has penetration left; the shooter's own colliders and its own
    /// team are passed without harm; anything else (ground, walls, turrets) stops it. It tells its
    /// <see cref="ProjectileManager"/> about each hit and miss. It shows itself with a copy of its bullet prefab
    /// (<see cref="BulletModel"/>); a spent round hides its body but keeps its trail until it has faded.
    /// </summary>
    public sealed class Bullet
    {
        private readonly ProjectileManager owner;
        private readonly Transform view;
        private readonly Renderer body;
        private readonly TrailRenderer trail;
        private readonly float trailTime;
        // Targets it already hit, so a pierced one is not hit twice.
        private readonly List<IDamageable> struck = new List<IDamageable>();
        private Vector3 position, velocity;
        private float travelled, fadeUntil, damage;
        private int pierceLeft;
        // Who fired (null: nobody in particular), its team, and where it stood, which monsters run from.
        private Transform shooter;
        private Team team;
        private Vector3 shooterPosition;

        /// <param name="template">The bullet prefab (or the default bullet) <paramref name="copy"/> was made from.</param>
        /// <param name="copy">This round's own copy of the prefab, which it moves and shows.</param>
        /// <param name="spark">The material of the sparks where it hits.</param>
        public Bullet(ProjectileManager owner, BulletModel template, BulletModel copy, Material spark)
        {
            this.owner = owner;
            Template = template;
            Projectile = template.Definition;
            Spark = spark;
            view = copy.transform;
            body = copy.Body;
            trail = copy.Trail;
            trailTime = copy.TrailTime;
        }

        /// <summary>The bullet prefab it was made from (its pool).</summary>
        public BulletModel Template { get; }
        public ProjectileDefinition Projectile { get; }
        public Material Spark { get; }
        public Vector3 Position => position;

        /// <summary>
        /// Sends the round from <paramref name="origin"/> along <paramref name="direction"/> for <paramref name="firedBy"/>
        /// (null: nobody), who stood at <paramref name="firedFrom"/>.
        /// </summary>
        public void Launch(Vector3 origin, Vector3 direction, Transform firedBy, Vector3 firedFrom)
        {
            velocity = direction.normalized * Projectile.Speed;
            position = origin;
            travelled = 0;
            damage = Projectile.Damage;
            pierceLeft = Projectile.Penetration;
            struck.Clear();
            shooter = firedBy;
            team = GameEntity.TeamOf(firedBy);
            shooterPosition = firedFrom;
            view.SetPositionAndRotation(origin, Quaternion.LookRotation(velocity));
            if (body != null)
                body.enabled = true;
            view.gameObject.SetActive(true);
            if (trail != null)
            {
                trail.Clear(); // a pooled bullet must not streak from where it last landed
                trail.emitting = true;
            }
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
                    owner.Missed(this, hit.point, shooterPosition);
                    stop = hit.point;
                    return true;
                }
                if (!target.Alive || struck.Contains(target) || !Teams.Hostile(team, target.Team))
                    continue;
                struck.Add(target);
                owner.Damaged(this, target, new DamageInfo(damage, team, velocity, hit.point, shooterPosition, shooter));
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
            if (body != null)
                body.enabled = false;
            if (trail != null)
                trail.emitting = false;
            fadeUntil = now + trailTime;
        }

        public bool HasFaded(float now) => now >= fadeUntil;

        /// <summary>Hides the round for the pool.</summary>
        public void Park() => view.gameObject.SetActive(false);
    }
}
