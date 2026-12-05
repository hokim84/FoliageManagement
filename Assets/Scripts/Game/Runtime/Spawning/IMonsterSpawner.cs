using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Something that brings monsters into the world on its own schedule (a <see cref="MonsterSpawnPoint"/>). Its monsters
    /// carry it as <see cref="Monster.Spawner"/>; when they die, the spawner brings them back (the world never does).
    /// </summary>
    public interface IMonsterSpawner
    {
        Transform transform { get; }
    }
}
