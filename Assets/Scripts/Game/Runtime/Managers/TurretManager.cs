using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The turrets: the scene's are added when the world starts (and any that start later add themselves); each tick they
    /// pick hostile targets from the world (<see cref="GameWorld.CollectTargets"/>), aim and fire through
    /// <see cref="ProjectileManager"/>. Each turret counts its own kills (<see cref="IKillCredit"/>).
    /// </summary>
    public sealed class TurretManager : GameManager
    {
        private readonly List<Turret> turrets = new List<Turret>();

        public IReadOnlyList<Turret> All => turrets;

        protected internal override void Initialize()
        {
            if (Application.isPlaying)
                foreach (var turret in Object.FindObjectsByType<Turret>(FindObjectsSortMode.InstanceID))
                    Add(turret);
        }

        /// <summary>Runs <paramref name="turret"/> in this world (once; it leaves any other world).</summary>
        public void Add(Turret turret)
        {
            if (turret == null || turrets.Contains(turret))
                return;
            if (turret.World != null && turret.World != World && turret.World.Turrets != null)
                turret.World.Turrets.Remove(turret);
            turrets.Add(turret);
            turret.World = World;
        }

        public void Remove(Turret turret)
        {
            if (turrets.Remove(turret) && turret != null && turret.World == World)
                turret.World = null;
        }

        protected internal override void Tick(float dt)
        {
            Physics.SyncTransforms(); // targets just moved
            for (int i = turrets.Count - 1; i >= 0; i--)
            {
                if (turrets[i] == null)
                    turrets.RemoveAt(i);
                else if (turrets[i].isActiveAndEnabled || !Application.isPlaying)
                    turrets[i].Tick(dt);
            }
        }

        protected internal override void Shutdown()
        {
            foreach (var turret in turrets)
                if (turret != null && turret.World == World)
                    turret.World = null;
            turrets.Clear();
        }
    }
}
