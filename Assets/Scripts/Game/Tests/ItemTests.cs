using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// Items thrown on the ground (harvests) and the player pulls in, on open ground without a map (the floor is the drop's
    /// height), each test in a temporary empty scene like <see cref="GunTests"/>. Killed monsters leave wrecks instead
    /// (<see cref="LootTests"/>).
    /// </summary>
    public sealed class ItemTests
    {
        // A world, the player's transform (far away until a test brings it close) and its magnet (3.5 m, like the character).
        private static void WithItems(Action<GameWorld, ItemCollector, Transform> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                var player = new GameObject("Player").transform;
                player.position = new Vector3(0, 0, -100);
                world = GameWorld.Create();
                world.Characters.Anchor = player;
                var collector = world.Characters.AddCollector(player, Vector3.up * 0.9f, 3.5f);
                test(world, collector, player);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        internal static ItemDefinition Kind(string name, int value, float weight, float lifetime = 30)
        {
            var kind = ScriptableObject.CreateInstance<ItemDefinition>();
            kind.name = name;
            kind.Value = value;
            kind.DropWeight = weight;
            kind.Lifetime = lifetime;
            kind.hideFlags = HideFlags.DontSave;
            return kind;
        }

        internal static MonsterDefinition Monster(Vector2Int dropsPerKill, params ItemDefinition[] drops)
        {
            var kind = MonsterDefinition.CreateDefault();
            kind.DropsPerKill = dropsPerKill;
            kind.SetDrops(drops);
            return kind;
        }

        private static void Run(GameWorld world, float seconds)
        {
            for (float t = 0; t < seconds; t += 0.02f)
                world.Tick(0.02f);
        }

        // Kills one monster of the given kind standing at the origin with a single shot.
        internal static void KillOne(GameWorld world, MonsterDefinition kind = null)
        {
            int kills = world.Monsters.Kills;
            TestMonsters.Spawn(world, 1, kind, health: 1);
            var monster = world.Monsters.All[world.Monsters.All.Count - 1];
            monster.transform.position = Vector3.zero;
            Physics.SyncTransforms();
            var round = ProjectileDefinition.CreateDefault();
            round.Speed = 600;
            world.Projectiles.Fire(TestBullets.Of(round), new Vector3(0, 0.5f, -10), Vector3.forward, null, default);
            for (int i = 0; i < 5 && world.Monsters.Kills == kills; i++)
                world.Tick(0.02f);
            Object.DestroyImmediate(round);
            Assert.That(world.Monsters.Kills, Is.EqualTo(kills + 1));
        }

        [Test]
        public void ThrownItemsLandAroundWhereTheyCameFrom()
        {
            WithItems((world, collector, player) =>
            {
                var items = world.Items;
                items.Drop(new Vector3(0, 0.6f, 0), 0, 4);
                Assert.That(items.ItemsOnGround, Is.EqualTo(4));
                Run(world, 2);
                Assert.That(items.ItemsOnGround, Is.EqualTo(4), "nobody near: they stay");
                foreach (Transform child in items.Root)
                {
                    if (!child.gameObject.activeSelf || child.name != "Item")
                        continue;
                    Vector3 p = child.position;
                    Assert.That(p.y, Is.GreaterThanOrEqualTo(0), "resting on the floor, not below it");
                    Assert.That(p.y, Is.LessThan(0.5f), "came down");
                    Assert.That(new Vector2(p.x, p.z).magnitude, Is.GreaterThan(0.5f), "thrown out from where they came from");
                }
            });
        }

        [Test]
        public void AKillThrowsNothingOnTheGround()
        {
            WithItems((world, collector, player) =>
            {
                var kind = Monster(new Vector2Int(3, 5));
                KillOne(world, kind);
                Run(world, 1);
                Assert.That(world.Items.ItemsOnGround, Is.Zero, "the loot stays in the wreck");
                Object.DestroyImmediate(kind);
            });
        }

        [Test]
        public void TheMagnetPutsWhatItCatchesInTheBackpack()
        {
            WithItems((world, collector, player) =>
            {
                var coin = Kind("Coin", 1, 1);
                coin.MaxStack = 10;
                var backpack = new Inventory(2);
                world.Characters.RemoveCollector(collector);
                collector = world.Characters.AddCollector(player, Vector3.up * 0.9f, 10, new BackpackReceiver(backpack));
                player.position = new Vector3(0, 0, 1.5f);
                world.Items.Drop(new Vector3(0, 0.6f, 0), 0, 12, new[] { coin });
                Run(world, 3);
                Assert.That(backpack.CountOf(coin), Is.EqualTo(12));
                Assert.That(backpack.UsedSlots, Is.EqualTo(2), "10 and 2");
                Assert.That(collector.PickedUp, Is.EqualTo(12));
                Assert.That(world.Items.ItemsOnGround, Is.Zero);
                Object.DestroyImmediate(coin);
            });
        }

        [Test]
        public void AFullBackpackLeavesItemsOnTheGround()
        {
            WithItems((world, collector, player) =>
            {
                var coin = Kind("Coin", 1, 1);
                coin.MaxStack = 3;
                var gem = Kind("Gem", 5, 1);
                var backpack = new Inventory(1);
                world.Characters.RemoveCollector(collector);
                collector = world.Characters.AddCollector(player, Vector3.up * 0.9f, 10, new BackpackReceiver(backpack));
                player.position = new Vector3(0, 0, 1.5f);
                world.Items.Drop(new Vector3(0, 0.6f, 0), 0, 5, new[] { coin });
                world.Items.Drop(new Vector3(0, 0.6f, 0), 0, 2, new[] { gem });
                Run(world, 3);
                Assert.That(backpack.CountOf(coin), Is.EqualTo(3), "one slot of three coins");
                Assert.That(backpack.CountOf(gem), Is.Zero);
                Assert.That(world.Items.ItemsOnGround, Is.EqualTo(4), "two coins and two gems wait on the ground");
                Assert.That(world.Items.Pulled, Is.Zero, "nothing flies to a full backpack");
                Assert.That(world.Items.PickedUp, Is.EqualTo(3));

                backpack.RemoveAt(0);
                Run(world, 3);
                Assert.That(world.Items.ItemsOnGround, Is.EqualTo(2), "room again: one kind takes the slot, the other still waits");
                Assert.That(backpack.CountOf(coin) + backpack.CountOf(gem), Is.EqualTo(2));
                Object.DestroyImmediate(coin);
                Object.DestroyImmediate(gem);
            });
        }

        // The backpack of a test player.
        private sealed class BackpackReceiver : IItemReceiver
        {
            private readonly Inventory backpack;
            public BackpackReceiver(Inventory backpack) => this.backpack = backpack;
            public bool CanAccept(ItemDefinition item, int count) => backpack.CanAccept(item, count);
            public int Receive(ItemDefinition item, int count) => count - backpack.Add(item, count);
        }

        [Test]
        public void TheMagnetPullsItemsInOnlyAfterTheDelay()
        {
            WithItems((world, collector, player) =>
            {
                var items = world.Items;
                var coin = Kind("Coin", 1, 1);
                var gem = Kind("Gem", 5, 1);
                // Within the magnet from the start, wherever the burst throws them (up to about 6 m).
                // A magnet that reaches 10 m instead of the body's.
                world.Characters.RemoveCollector(collector);
                collector = world.Characters.AddCollector(player, Vector3.up * 0.9f, 10);
                player.position = new Vector3(0, 0, 1.5f);
                items.Drop(new Vector3(0, 0.6f, 0), 0, 6, new[] { coin, gem });
                Run(world, world.ItemSettings.PickupDelay * 0.8f);
                Assert.That(items.PickedUp, Is.Zero, "the burst is seen before the magnet takes them");
                Assert.That(items.Pulled, Is.Zero);

                Run(world, 2);
                Assert.That(items.ItemsOnGround, Is.Zero);
                Assert.That(items.PickedUp, Is.EqualTo(6));
                Assert.That(collector.PickedUp, Is.EqualTo(6));
                items.Collected.TryGetValue(coin, out int coins);
                items.Collected.TryGetValue(gem, out int gems);
                Assert.That(coins + gems, Is.EqualTo(6));
                Assert.That(items.TotalValue, Is.EqualTo(coins + gems * 5));
                Assert.That(collector.Value, Is.EqualTo(items.TotalValue));
                Object.DestroyImmediate(coin);
                Object.DestroyImmediate(gem);
            });
        }

        [Test]
        public void ItemsOutOfReachStayAndOnceCaughtFollow()
        {
            WithItems((world, collector, player) =>
            {
                var items = world.Items;
                // A magnet that reaches 10 m instead of the body's.
                world.Characters.RemoveCollector(collector);
                collector = world.Characters.AddCollector(player, Vector3.up * 0.9f, 10);
                items.Drop(Vector3.up * 0.6f, 0, 4);
                player.position = new Vector3(0, 0, 20);
                Run(world, 2);
                Assert.That(items.ItemsOnGround, Is.EqualTo(4), "out of the magnet's reach");
                Assert.That(items.Pulled, Is.Zero);

                // Step in, then walk away: caught items keep flying to the player.
                player.position = Vector3.zero;
                world.Tick(0.02f);
                Assert.That(items.Pulled, Is.EqualTo(4));
                player.position = new Vector3(0, 0, 12);
                Run(world, 2);
                Assert.That(items.PickedUp, Is.EqualTo(4));
            });
        }

        [Test]
        public void ItemsLeftLyingVanish()
        {
            WithItems((world, collector, player) =>
            {
                var items = world.Items;
                var shortLived = Kind("Spark", 1, 1, lifetime: 1.5f);
                items.Drop(Vector3.up * 0.6f, 0, 3, new[] { shortLived });
                Run(world, 1);
                Assert.That(items.ItemsOnGround, Is.EqualTo(3));
                Run(world, 1);
                Assert.That(items.ItemsOnGround, Is.Zero);
                Assert.That(items.PickedUp, Is.Zero);
                Object.DestroyImmediate(shortLived);
            });
        }

        [Test]
        public void KindsDropByWeight()
        {
            WithItems((world, collector, player) =>
            {
                var always = Kind("Always", 1, 1);
                var never = Kind("Never", 1, 0);
                var kinds = new[] { never, always };
                for (int i = 0; i < 50; i++)
                    Assert.That(world.Items.PickKind(kinds), Is.SameAs(always));
                Assert.That(world.Items.PickKind(new ItemDefinition[0]), Is.SameAs(world.Items.Fallback), "nothing listed: the default coin");
                Object.DestroyImmediate(always);
                Object.DestroyImmediate(never);
            });
        }
    }
}
