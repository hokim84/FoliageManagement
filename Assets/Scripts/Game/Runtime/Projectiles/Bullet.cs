using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// One round. It flies straight, raycasting each step nearest first: an <see cref="IDamageable"/> of a hostile team
    /// takes damage and the round passes through while it has penetration left; the shooter's own colliders and its own
    /// team are passed without harm; anything else (ground, walls, turrets) stops it. A target shows the hit itself from the
    /// round's <see cref="Impacts"/>; on anything else the round tells the surface (<see cref="ISurfaceProbe"/>) and shows
    /// its impact there. It tells its <see cref="ProjectileManager"/> about each hit and miss. It shows itself with a copy of its bullet prefab
    /// (<see cref="BulletModel"/>); a spent round hides its body but keeps its trail until it has faded.
    /// </summary>
    public sealed class Bullet
    {
        private readonly ProjectileManager owner;
        private readonly ImpactSet sparks;
        private readonly Transform view;
        private readonly Renderer body;
        private readonly TrailRenderer trail;
        private readonly float trailTime;
        // Targets it already hit, so a pierced one is not hit twice.
        private readonly List<IDamageable> struck = new List<IDamageable>();
        private Vector3 position, velocity;
        private float travelled, fadeUntil, damage;
        private int pierceLeft, ricochetsLeft;
        // Who fired (null: nobody in particular), its team, and where it stood, which monsters run from.
        private Transform shooter;
        private Team team;
        private Vector3 shooterPosition;

        /// <param name="template">The bullet prefab (or the default bullet) <paramref name="copy"/> was made from.</param>
        /// <param name="copy">This round's own copy of the prefab, which it moves and shows.</param>
        /// <param name="sparks">Its impacts when its round names none (the prefab's spark colour on everything).</param>
        public Bullet(ProjectileManager owner, BulletModel template, BulletModel copy, ImpactSet sparks)
        {
            this.owner = owner;
            Template = template;
            Projectile = template.Definition;
            this.sparks = sparks;
            view = copy.transform;
            body = copy.Body;
            trail = copy.Trail;
            trailTime = copy.TrailTime;
        }

        /// <summary>The bullet prefab it was made from (its pool).</summary>
        public BulletModel Template { get; }
        public ProjectileDefinition Projectile { get; }
        /// <summary>What its hits look like on each surface: its round's set, else the prefab's spark.</summary>
        public ImpactSet Impacts => Projectile.Impacts != null ? Projectile.Impacts : sparks;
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
            ricochetsLeft = Projectile.MaxRicochets;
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
            float remainingTime = dt;
            for (int bounce = 0; bounce < 4 && remainingTime > 1e-6f; bounce++)
            {
                float speed = velocity.magnitude;
                if (speed < 1e-4f)
                    return true;
                float step = speed * remainingTime;
                Vector3 direction = velocity / speed;
                StepOutcome outcome = HitAlong(direction, step, out Vector3 stop, out float usedDistance);
                if (outcome == StepOutcome.Stopped)
                {
                    view.position = stop; // the trail ends at the impact
                    return true;
                }
                if (outcome == StepOutcome.Ricocheted)
                {
                    travelled += usedDistance;
                    remainingTime = Mathf.Max(0f, remainingTime - usedDistance / speed);
                    if (travelled >= Projectile.Range)
                        return true;
                    continue;
                }
                position += direction * step;
                travelled += step;
                view.position = position;
                return travelled >= Projectile.Range;
            }
            return travelled >= Projectile.Range;
        }

        private enum StepOutcome { Clear, Stopped, Ricocheted }

        /// <summary>
        /// Grazing angle (degrees, 0 = parallel to surface, 90 = perpendicular) and its quadratic ricochet probability.
        /// Exposed for deterministic Edit Mode tests.
        /// </summary>
        public static float RicochetProbability(Vector3 direction, Vector3 normal, float maxAngle, float maxChance)
        {
            if (maxAngle <= 0f || maxChance <= 0f)
                return 0f;
            float sinGrazing = Mathf.Clamp01(Vector3.Dot(-direction.normalized, normal.normalized));
            float grazingAngle = Mathf.Asin(sinGrazing) * Mathf.Rad2Deg;
            if (grazingAngle >= maxAngle)
                return 0f;
            float t = 1f - grazingAngle / maxAngle;
            return maxChance * t * t;
        }

        // Everything along this step, nearest first.
        private StepOutcome HitAlong(Vector3 direction, float step, out Vector3 stop, out float usedDistance)
        {
            stop = default;
            usedDistance = step;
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
                    bool glanced = TryRicochet(direction, hit);
                    ShowImpact(hit, direction, glanced);
                    if (glanced)
                    {
                        usedDistance = hit.distance;
                        return StepOutcome.Ricocheted;
                    }
                    stop = hit.point;
                    return StepOutcome.Stopped;
                }
                if (!target.Alive || struck.Contains(target) || !Teams.Hostile(team, target.Team))
                    continue;
                struck.Add(target);
                owner.Damaged(this, target, new DamageInfo(damage, team, velocity, hit.point, shooterPosition, shooter, hit.normal, Impacts));
                if (pierceLeft <= 0)
                {
                    // Glancing off a target: it has shown the hit already.
                    if (TryRicochet(direction, hit))
                    {
                        usedDistance = hit.distance;
                        return StepOutcome.Ricocheted;
                    }
                    stop = hit.point;
                    return StepOutcome.Stopped;
                }
                pierceLeft--;
                damage *= Projectile.PenetrationDamageKeep;
            }
            return StepOutcome.Clear;
        }

        // The ground, a wall, a prop or a turret: the round tells what it is made of and shows its own look on it.
        private void ShowImpact(in RaycastHit hit, Vector3 direction, bool glanced) =>
            ImpactSet.Show(Impacts, owner.Surfaces.SurfaceAt(hit), owner.ImpactView, new Impact(hit.point, hit.normal, direction, glanced));

        private bool TryRicochet(Vector3 direction, in RaycastHit hit)
        {
            if (ricochetsLeft <= 0 || hit.normal.sqrMagnitude < 1e-6f)
                return false;
            float chance = RicochetProbability(direction, hit.normal, Projectile.RicochetMaxAngle, Projectile.RicochetMaxChance);
            if (chance <= 0f || Random.value >= chance)
                return false;

            Vector3 normal = hit.normal.normalized;
            Vector3 reflected = Vector3.Reflect(direction, normal).normalized;
            if (Projectile.RicochetSpread > 0f)
                reflected = Gun.Scatter(reflected, Projectile.RicochetSpread, Random.value, Random.value);
            // Keep the ricocheted round above the impacted surface so it does not re-intersect immediately.
            float intoSurface = Vector3.Dot(reflected, normal);
            if (intoSurface < 0.08f)
                reflected = (reflected + normal * (0.08f - intoSurface)).normalized;

            ricochetsLeft--;
            float newSpeed = velocity.magnitude * Projectile.RicochetSpeedKeep;
            velocity = reflected * newSpeed;
            damage *= Projectile.RicochetDamageKeep;
            position = hit.point + normal * 0.02f;
            view.SetPositionAndRotation(hit.point, Quaternion.LookRotation(reflected));
            owner.Ricocheted(this, hit.point, reflected);
            return true;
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
