using System;
using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The monsters: spawns them at random open spots of the local player's area (<see cref="MonsterSettings.SpawnDistance"/>
    /// away, where the ground lets them walk), ticks each one, and when one dies counts the kill, raises
    /// <see cref="Killed"/> (the world bursts it and drops its loot) and brings it back after
    /// <see cref="MonsterSettings.RespawnDelay"/>.
    /// </summary>
    public sealed class MonsterManager : GameManager, ITargetSource
    {
        private readonly List<Monster> monsters = new List<Monster>();
        private readonly List<(Monster monster, float at)> respawns = new List<(Monster, float)>();
        private MonsterDefinition fallback;
        private Transform root;
        private MapPrefabPlacement home;
        private bool homeLocated;

        internal MapPrefabPlacement Home
        {
            get
            {
                if (homeLocated)
                    return home;
                homeLocated = true;
                string name = World.MonsterSettings.HomePlacement;
                if (string.IsNullOrWhiteSpace(name))
                    return null;
                foreach (GameObject sceneRoot in World.gameObject.scene.GetRootGameObjects())
                    foreach (var placement in sceneRoot.GetComponentsInChildren<MapPrefabPlacement>())
                        if (placement.name == name && placement.Settings.hasEntrance)
                            return home = placement;
                return null;
            }
        }

        public IReadOnlyList<Monster> All => monsters;
        public int AliveCount { get { int n = 0; foreach (var m in monsters) if (m != null && m.Alive) n++; return n; } }
        public int Kills { get; private set; }
        /// <summary>A monster died; the transform is the shooter that killed it (null for nobody in particular).</summary>
        public event Action<Monster, Transform> Killed;
        /// <summary>Holds the monsters.</summary>
        public Transform Root => root != null ? root : root = World.CreateRoot("Monsters");

        private MonsterDefinition Fallback => fallback != null ? fallback : fallback = MonsterDefinition.CreateDefault();

        /// <summary>A random kind from the world's settings (a default test shape when it lists none).</summary>
        public MonsterDefinition PickKind()
        {
            var kinds = World.MonsterSettings.Kinds;
            int valid = 0;
            if (kinds != null)
                foreach (var kind in kinds)
                    if (kind != null) valid++;
            if (valid == 0)
                return Fallback;
            int pick = UnityEngine.Random.Range(0, valid);
            foreach (var kind in kinds)
                if (kind != null && pick-- == 0)
                    return kind;
            return Fallback;
        }

        /// <summary>
        /// Spawns <paramref name="count"/> monsters of <paramref name="kind"/> (random kinds when null) around the local
        /// player. <paramref name="health"/> above 0 replaces the kind's health.
        /// </summary>
        public void Spawn(int count, MonsterDefinition kind = null, float health = 0)
        {
            for (int i = 0; i < count; i++)
            {
                MonsterDefinition use = kind != null ? kind : PickKind();
                var monster = new GameObject($"{use.name} {monsters.Count + 1}").AddComponent<Monster>();
                monster.transform.SetParent(Root, false);
                monster.transform.position = SpawnPoint();
                monster.World = World;
                monster.Build(use, health > 0 ? health : use.Health, World.Effects.LitTemplate);
                monsters.Add(monster);
            }
        }

        /// <summary>Monsters within <paramref name="radius"/> of <paramref name="point"/> run from <paramref name="from"/>.</summary>
        public void Startle(Vector3 point, float radius, Vector3 from)
        {
            foreach (var monster in monsters)
                if (monster != null && monster.Alive && (monster.transform.position - point).sqrMagnitude <= radius * radius)
                    monster.Startle(from);
        }

        /// <summary>The nearest living monster to <paramref name="point"/> within <paramref name="range"/> (ground distance), or null.</summary>
        public Monster Nearest(Vector3 point, float range = float.MaxValue)
        {
            Monster best = null;
            float bestDistance = range * range;
            foreach (var monster in monsters)
            {
                if (monster == null || !monster.Alive)
                    continue;
                Vector3 d = monster.transform.position - point;
                float flat = d.x * d.x + d.z * d.z;
                if (flat <= bestDistance)
                {
                    best = monster;
                    bestDistance = flat;
                }
            }
            return best;
        }

        public void CollectTargets(List<ITarget> into)
        {
            foreach (var monster in monsters)
                if (monster != null && monster.Alive && monster.gameObject.activeInHierarchy)
                    into.Add(monster);
        }

        // Called by a monster whose health ran out.
        internal void Died(Monster monster, Transform killer)
        {
            Kills++;
            Killed?.Invoke(monster, killer);
            World.ReportKill(monster, killer);
            monster.gameObject.SetActive(false);
            respawns.Add((monster, World.Now + World.MonsterSettings.RespawnDelay));
        }

        protected internal override void Tick(float dt)
        {
            foreach (var monster in monsters)
                if (monster != null) monster.Tick(dt);
            for (int i = respawns.Count - 1; i >= 0; i--)
            {
                if (World.Now < respawns[i].at)
                    continue;
                var monster = respawns[i].monster;
                respawns.RemoveAt(i);
                if (monster == null)
                    continue;
                monster.transform.position = SpawnPoint();
                monster.Revive();
            }
        }

        private Vector3 SpawnPoint()
        {
            Transform anchor = World.Characters.Anchor;
            Vector3 center = anchor != null ? anchor.position : World.transform.position;
            return World.Ground.FindSpawnPoint(center, World.MonsterSettings.SpawnDistance);
        }

        protected internal override void Shutdown()
        {
            monsters.Clear();
            respawns.Clear();
            if (root != null)
                GameWorld.Remove(root.gameObject);
            GameWorld.Remove(fallback);
        }
    }
}
