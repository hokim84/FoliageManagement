using System;
using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The monsters: makes one where it is asked (<see cref="SpawnAt"/>, by spawn points and tests), ticks each one, and when
    /// one dies counts the kill, lays it down as a wreck and raises <see cref="Killed"/> (the world fills the wreck with
    /// loot). A dead monster stays down until its wreck goes and its spawn point brings it back (<see cref="Respawn"/>); the
    /// manager never does.
    /// </summary>
    public sealed class MonsterManager : GameManager, ITargetSource
    {
        private readonly List<Monster> monsters = new List<Monster>();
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
        /// A new monster of <paramref name="kind"/> (a random kind when null) at <paramref name="position"/>, belonging to
        /// <paramref name="spawner"/> (null: nobody's), which brings it back when it dies (see <see cref="Respawn"/>).
        /// <paramref name="health"/> above 0 replaces the kind's health.
        /// </summary>
        public Monster SpawnAt(MonsterDefinition kind, Vector3 position, IMonsterSpawner spawner = null, float health = 0)
        {
            MonsterDefinition use = kind != null ? kind : PickKind();
            return Create(use, position, health > 0 ? health : use.Health, spawner);
        }

        /// <summary>Brings a dead <paramref name="monster"/> back at <paramref name="position"/> with full health.</summary>
        public void Respawn(Monster monster, Vector3 position)
        {
            if (monster == null)
                return;
            monster.transform.position = position;
            monster.Revive();
        }

        private Monster Create(MonsterDefinition kind, Vector3 position, float health, IMonsterSpawner spawner)
        {
            var monster = new GameObject($"{kind.name} {monsters.Count + 1}").AddComponent<Monster>();
            monster.transform.SetParent(Root, false);
            monster.transform.position = position;
            monster.World = World;
            monster.Spawner = spawner;
            var wreck = monster.gameObject.AddComponent<MonsterWreck>();
            wreck.Bind(monster);
            monster.Wreck = wreck;
            monster.Build(kind, health, World.Effects.LitTemplate);
            monsters.Add(monster);
            return monster;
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
            monster.ShowWreck();
            Killed?.Invoke(monster, killer);
            World.ReportKill(monster, killer);
        }

        protected internal override void Tick(float dt)
        {
            foreach (var monster in monsters)
                if (monster != null) monster.Tick(dt);
        }

        protected internal override void Shutdown()
        {
            monsters.Clear();
            if (root != null)
                GameWorld.Remove(root.gameObject);
            GameWorld.Remove(fallback);
        }
    }
}
