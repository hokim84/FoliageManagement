using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Monsters for tests: made at the origin with no spawn point (tests move them where they need them).</summary>
    internal static class TestMonsters
    {
        /// <summary>
        /// <paramref name="count"/> monsters of <paramref name="kind"/> (random world kinds when null) at the origin;
        /// <paramref name="health"/> above 0 replaces the kind's health.
        /// </summary>
        public static void Spawn(GameWorld world, int count, MonsterDefinition kind = null, float health = 0)
        {
            for (int i = 0; i < count; i++)
                world.Monsters.SpawnAt(kind, Vector3.zero, null, health);
        }
    }
}
