using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The scene's monster spawn points: the ones in the scene are added when the world starts in Play (any that start later
    /// add themselves, <see cref="MonsterSpawnPoint.Join"/>), and each tick every point brings what its schedule says. They are
    /// the only source of monsters: the world spawns none itself.
    /// </summary>
    public sealed class SpawnManager : GameManager
    {
        private readonly List<MonsterSpawnPoint> points = new List<MonsterSpawnPoint>();

        public IReadOnlyList<MonsterSpawnPoint> All => points;

        protected internal override void Initialize()
        {
            if (Application.isPlaying)
                foreach (var point in Object.FindObjectsByType<MonsterSpawnPoint>())
                    point.Join(World);
        }

        /// <summary>Adds <paramref name="point"/> (once). Points add themselves through <see cref="MonsterSpawnPoint.Join"/>.</summary>
        public void Add(MonsterSpawnPoint point)
        {
            if (point != null && !points.Contains(point))
                points.Add(point);
        }

        public void Remove(MonsterSpawnPoint point) => points.Remove(point);

        protected internal override void Tick(float dt)
        {
            for (int i = points.Count - 1; i >= 0; i--)
            {
                if (points[i] == null)
                    points.RemoveAt(i);
                else if (points[i].isActiveAndEnabled || !Application.isPlaying)
                    points[i].Tick(dt);
            }
        }

        protected internal override void Shutdown() => points.Clear();
    }
}
