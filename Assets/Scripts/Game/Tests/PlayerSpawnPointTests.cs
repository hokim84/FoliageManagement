using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PWTA.Game
{
    /// <summary>The local player comes in at a <see cref="PlayerSpawnPoint"/> (each test in a temporary empty scene).</summary>
    public sealed class PlayerSpawnPointTests
    {
        private static void WithWorld(Action<GameWorld, Player> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                world = GameWorld.Create();
                // Stands in for the player prefab (Awake does not run in Edit Mode, so nothing is built).
                var prefab = new GameObject("Player Prefab").AddComponent<Player>();
                prefab.gameObject.SetActive(false);
                test(world, prefab);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static PlayerSpawnPoint Point(string name, Player prefab, Vector3 position, float yaw, Transform parent = null)
        {
            var point = new GameObject(name).AddComponent<PlayerSpawnPoint>();
            point.transform.SetParent(parent, false);
            point.transform.SetPositionAndRotation(position, Quaternion.Euler(10, yaw, 5));
            point.Configure(prefab);
            return point;
        }

        [Test]
        public void ThePlayerComesInAtThePointFacingItsForwardAndBecomesTheLocalPlayer()
        {
            WithWorld((world, prefab) =>
            {
                var map = new GameObject("Map").transform;
                PlayerSpawnPoint point = Point("Near the house", prefab, new Vector3(64, 9, 106), 180, map);

                Player player = world.Characters.SpawnLocalPlayer(new[] { point });
                Assert.That(player, Is.Not.Null);
                Assert.That(player, Is.Not.SameAs(prefab), "a copy comes in, not the prefab");
                Assert.That(player.name, Is.EqualTo(prefab.name));
                Assert.That(Vector3.Distance(player.transform.position, point.transform.position), Is.LessThan(1e-4f));
                Assert.That(Mathf.DeltaAngle(player.transform.eulerAngles.y, 180), Is.EqualTo(0).Within(0.01f));
                Assert.That(Quaternion.Angle(player.transform.rotation, Quaternion.Euler(0, 180, 0)), Is.LessThan(0.01f), "upright: yaw only");
                Assert.That(player.transform.parent, Is.SameAs(map), "on the point's map");
                Assert.That(world.Characters.LocalPlayer, Is.SameAs(player));
                Assert.That(player.World, Is.SameAs(world));
                Assert.That(world.Characters.Anchor, Is.SameAs(player.transform), "monsters spawn around it");
            });
        }

        [Test]
        public void SeveralPointsUseTheFirstAndNoPrefabOrNoPointBringsNobody()
        {
            WithWorld((world, prefab) =>
            {
                Assert.That(world.Characters.SpawnLocalPlayer(new PlayerSpawnPoint[0]), Is.Null);

                PlayerSpawnPoint empty = Point("Empty", null, Vector3.zero, 0);
                LogAssert.Expect(LogType.Warning, new Regex("has no player prefab"));
                Assert.That(world.Characters.SpawnLocalPlayer(new[] { empty }), Is.Null);
                Assert.That(world.Characters.LocalPlayer, Is.Null);

                PlayerSpawnPoint first = Point("First", prefab, new Vector3(1, 0, 2), 90);
                PlayerSpawnPoint second = Point("Second", prefab, new Vector3(30, 0, 40), 0);
                LogAssert.Expect(LogType.Warning, new Regex("2 Player Spawn Points.*'First'"));
                Player player = world.Characters.SpawnLocalPlayer(new[] { first, second });
                Assert.That(Vector3.Distance(player.transform.position, first.transform.position), Is.LessThan(1e-4f));
                Assert.That(world.Characters.Players.Count, Is.EqualTo(1));
            });
        }
    }
}
