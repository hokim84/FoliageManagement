using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Side an entity fights on. Rounds never hurt their own team; <see cref="Neutral"/> hurts everyone else.</summary>
    public enum Team
    {
        Neutral,
        Player,
        Monster,
    }

    /// <summary>One hit: how much, which way, where, and who dealt it (the shooter's root, null for nobody). A value.</summary>
    public readonly struct DamageInfo
    {
        public DamageInfo(float amount, Team sourceTeam, Vector3 direction = default, Vector3 point = default,
            Vector3 sourcePosition = default, Transform source = null)
        {
            Amount = amount;
            SourceTeam = sourceTeam;
            Direction = direction;
            Point = point;
            SourcePosition = sourcePosition;
            Source = source;
        }

        public float Amount { get; }
        public Team SourceTeam { get; }
        /// <summary>Travel direction of what hit (knockback pushes this way).</summary>
        public Vector3 Direction { get; }
        public Vector3 Point { get; }
        /// <summary>Where the source stood when it fired (a scared target runs from here).</summary>
        public Vector3 SourcePosition { get; }
        /// <summary>The shooter's root (kills are credited to it), or null.</summary>
        public Transform Source { get; }
    }

    /// <summary>Anything a round can hurt. Found from a collider with <c>GetComponentInParent&lt;IDamageable&gt;()</c>.</summary>
    public interface IDamageable
    {
        Team Team { get; }
        bool Alive { get; }
        Vector3 Center { get; }
        void TakeDamage(in DamageInfo damage);
    }

    /// <summary>
    /// Something that can be aimed at and fought: a damageable with a body in the world. Turrets pick and lead it, the
    /// player's aim locks on it, the HUD shows its health. Found from a collider with
    /// <c>GetComponentInParent&lt;ITarget&gt;()</c>, or from the world with <see cref="GameWorld.CollectTargets"/>.
    /// </summary>
    public interface ITarget : IDamageable
    {
        /// <summary>The root of its body (position, name; colliders under it belong to it).</summary>
        Transform Body { get; }
        /// <summary>Ground velocity, m/s, for leading shots.</summary>
        Vector3 Velocity { get; }
        float Health { get; }
        float MaxHealth { get; }
    }

    /// <summary>A manager that has targets in the world (monsters today). <see cref="GameWorld"/> asks every source.</summary>
    public interface ITargetSource
    {
        /// <summary>Adds its living, active targets to <paramref name="into"/>.</summary>
        void CollectTargets(List<ITarget> into);
    }

    /// <summary>Something that wants to know when a round it fired killed (a turret counts its kills).</summary>
    public interface IKillCredit
    {
        void CreditKill(ITarget victim);
    }

    public static class Teams
    {
        /// <summary>True when a round from <paramref name="attacker"/> hurts <paramref name="target"/>.</summary>
        public static bool Hostile(Team attacker, Team target) => attacker == Team.Neutral || target == Team.Neutral || attacker != target;
    }

    public static class Targets
    {
        /// <summary>True for null and for a target whose object was destroyed (an interface hides Unity's null check).</summary>
        public static bool IsGone(ITarget target) => target == null || (target is Object unityObject && unityObject == null);

        /// <summary>True when <paramref name="target"/> is there, alive, active and hostile to <paramref name="attacker"/>.</summary>
        public static bool IsEnemy(ITarget target, Team attacker) =>
            !IsGone(target) && target.Alive && target.Body.gameObject.activeInHierarchy && Teams.Hostile(attacker, target.Team);

        /// <summary>The living hostile target that owns <paramref name="collider"/>, or null.</summary>
        public static ITarget EnemyAt(Collider collider, Team attacker)
        {
            var target = collider != null ? collider.GetComponentInParent<ITarget>() : null;
            return IsEnemy(target, attacker) ? target : null;
        }
    }
}
