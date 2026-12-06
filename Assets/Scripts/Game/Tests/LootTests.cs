using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>Wrecks: what a killed monster leaves, its loot, and when it goes. Each test in a temporary empty scene.</summary>
    public sealed class LootTests
    {
        private static void WithWorld(Action<GameWorld> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                world = GameWorld.Create();
                world.Characters.Anchor = new GameObject("Player").transform;
                world.Loot.Seed(11);
                test(world);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Monster KillOne(GameWorld world)
        {
            ItemTests.KillOne(world);
            return world.Monsters.All[world.Monsters.All.Count - 1];
        }

        [Test]
        public void AKilledMonsterLiesWhereItFellHoldingAFewStacksOfThePool()
        {
            WithWorld(world =>
            {
                var bolt = ItemTests.Kind("Bolt", 2, 1);
                var cell = ItemTests.Kind("Cell", 10, 1);
                world.LootSettings.SetPool(bolt, cell);
                Monster dead = KillOne(world);

                Assert.That(dead.Alive, Is.False);
                Assert.That(dead.gameObject.activeSelf, Is.True, "not gone: a wreck");
                MonsterWreck wreck = dead.Wreck;
                Assert.That(wreck.Available, Is.True);
                Assert.That(world.Loot.Wrecks, Has.Member(wreck));
                Assert.That(wreck.Contents.Capacity, Is.EqualTo(world.LootSettings.Slots));
                Assert.That(wreck.Contents.UsedSlots, Is.InRange(1, world.LootSettings.Slots));
                for (int i = 0; i < wreck.Contents.Capacity; i++)
                {
                    ItemStack stack = wreck.Contents[i];
                    if (!stack.IsEmpty)
                        Assert.That(stack.Item, Is.SameAs(bolt).Or.SameAs(cell));
                }
                Assert.That(wreck.Title, Does.Contain("잔해"));
                Assert.That(world.Items.ItemsOnGround, Is.Zero);
                Assert.That(world.Monsters.AliveCount, Is.Zero, "a wreck is not alive");

                // It no longer fights: no target, no movement.
                var targets = new System.Collections.Generic.List<ITarget>();
                world.CollectTargets(Team.Player, targets);
                Assert.That(targets, Is.Empty);
                Vector3 at = dead.transform.position;
                for (int i = 0; i < 20; i++) world.Tick(0.05f);
                Assert.That(dead.transform.position, Is.EqualTo(at));
                Object.DestroyImmediate(bolt);
                Object.DestroyImmediate(cell);
            });
        }

        [Test]
        public void TakingEverythingOutMakesTheWreckGoAndFreesTheBody()
        {
            WithWorld(world =>
            {
                Monster dead = KillOne(world);
                MonsterWreck wreck = dead.Wreck;
                ILootable gone = null;
                world.Loot.WreckCleared += lootable => gone = lootable;
                var backpack = new Inventory(20);

                // Not everything yet: it stays.
                wreck.Contents.QuickMoveTo(FirstUsed(wreck.Contents), backpack);
                world.Tick(0.1f);
                if (!wreck.Contents.IsEmpty)
                    Assert.That(wreck.Available, Is.True);

                wreck.Contents.TakeAllInto(backpack);
                Assert.That(wreck.Contents.IsEmpty, Is.True);
                Assert.That(backpack.IsEmpty, Is.False);
                world.Tick(0.02f);
                Assert.That(wreck.Available, Is.False);
                Assert.That(gone, Is.SameAs(wreck));
                Assert.That(dead.gameObject.activeSelf, Is.False);
                Assert.That(dead.AwaitingRespawn, Is.True);
                Assert.That(world.Loot.Wrecks, Is.Empty);
                Assert.That(world.Loot.Cleared, Is.EqualTo(1));
            });
        }

        [Test]
        public void AWreckNobodyEmptiesGoesAfterItsLifetime()
        {
            WithWorld(world =>
            {
                world.LootSettings.WreckLifetime = 2;
                Monster dead = KillOne(world);
                for (int i = 0; i < 18; i++) world.Tick(0.1f);
                Assert.That(dead.Wreck.Available, Is.True);
                for (int i = 0; i < 4; i++) world.Tick(0.1f);
                Assert.That(dead.Wreck.Available, Is.False);
                Assert.That(dead.Wreck.Contents.IsEmpty, Is.True, "what was left went with it");
                Assert.That(dead.AwaitingRespawn, Is.True);

                world.LootSettings.WreckLifetime = 0;
                Monster other = KillOne(world);
                for (int i = 0; i < 50; i++) world.Tick(0.2f);
                Assert.That(other.Wreck.Available, Is.True, "lifetime 0: until emptied");
            });
        }

        [Test]
        public void TooManyWrecksMakeTheOldestGo()
        {
            WithWorld(world =>
            {
                world.LootSettings.MaxWrecks = 2;
                Monster first = KillOne(world);
                Monster second = KillOne(world);
                Monster third = KillOne(world);
                Assert.That(world.Loot.Wrecks, Is.EqualTo(new[] { second.Wreck, third.Wreck }));
                Assert.That(first.AwaitingRespawn, Is.True);
                Assert.That(world.Loot.Cleared, Is.EqualTo(1));
            });
        }

        [Test]
        public void BringingTheBodyBackEndsItsWreck()
        {
            WithWorld(world =>
            {
                Monster dead = KillOne(world);
                world.Monsters.Respawn(dead, new Vector3(5, 0, 5));
                Assert.That(dead.Alive, Is.True);
                Assert.That(dead.Wreck.Available, Is.False);
                world.Tick(0.02f);
                Assert.That(world.Loot.Wrecks, Is.Empty);
                Assert.That(world.Loot.Cleared, Is.Zero, "it did not go: it came back");
                Assert.That(dead.gameObject.activeSelf, Is.True);
            });
        }

        [Test]
        public void TheNearestStandingWreckIsFoundByGroundDistance()
        {
            WithWorld(world =>
            {
                Monster dead = KillOne(world);
                Vector3 at = dead.transform.position;
                Assert.That(world.Loot.Nearest(at + new Vector3(0.5f, 3, 0), 0.8f), Is.SameAs(dead.Wreck));
                Assert.That(world.Loot.Nearest(at + new Vector3(2, 0, 0), 0.8f), Is.Null);
                world.Loot.Clear(dead.Wreck);
                Assert.That(world.Loot.Nearest(at, 0.8f), Is.Null);
            });
        }

        private static int FirstUsed(Inventory inventory)
        {
            for (int i = 0; i < inventory.Capacity; i++)
                if (!inventory[i].IsEmpty)
                    return i;
            return -1;
        }
    }
}
