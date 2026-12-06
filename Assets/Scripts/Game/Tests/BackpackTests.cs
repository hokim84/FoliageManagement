using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace PWTA.Game
{
    public sealed class BackpackTests
    {
        [Test]
        public void CharacterPrefabHasUpperChestBoneAndAttachesBackpack()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Prefab/Character.prefab");
            Assert.That(prefab, Is.Not.Null, "Character.prefab exists");
            GameObject instance = Object.Instantiate(prefab);
            var ownedMaterials = new List<Material>();
            try
            {
                Animator animator = instance.GetComponentInChildren<Animator>(true);
                Assert.That(animator, Is.Not.Null);
                Transform upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                Assert.That(upperChest, Is.Not.Null, "UpperChest bone is mapped");

                CharacterBackpack backpack = CharacterBackpack.Attach(animator, null, ownedMaterials);
                Assert.That(backpack, Is.Not.Null);
                Transform mount = upperChest.Find("Backpack Mount");
                Assert.That(mount, Is.Not.Null, "backpack mounted under UpperChest");
                Assert.That(mount.GetComponent<SpringAttachment>(), Is.Not.Null);
                Assert.That(mount.GetComponentsInChildren<Collider>(true).Length, Is.Zero, "no colliders on backpack");
                Assert.That(mount.Find("Backpack Charm")?.GetComponent<SpringAttachment>(), Is.Not.Null, "charm has secondary spring");
            }
            finally
            {
                Object.DestroyImmediate(instance);
                foreach (Material m in ownedMaterials)
                    if (m != null) Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void SpringAttachmentTiltsBackOnForwardAccelerationAndSettles()
        {
            var go = new GameObject("SpringTest");
            try
            {
                var spring = go.AddComponent<SpringAttachment>();
                spring.Configure(Vector3.zero, Quaternion.identity);

                // Prime at rest
                float dt = 0.02f;
                Vector3 pos = Vector3.zero;
                spring.Step(pos, Quaternion.identity, dt);

                // Accelerate forward (+Z) over several steps
                float vz = 0f;
                for (int i = 0; i < 10; i++)
                {
                    vz += 12f * dt;
                    pos += new Vector3(0f, 0f, vz * dt);
                    spring.Step(pos, Quaternion.identity, dt);
                }
                Assert.That(spring.Pitch, Is.GreaterThan(0.5f), "forward acceleration tilts backpack backward (+pitch)");

                // Hold still until settled
                for (int i = 0; i < 120; i++)
                    spring.Step(pos, Quaternion.identity, dt);
                Assert.That(Mathf.Abs(spring.Pitch), Is.LessThan(0.5f), "damps smoothly back to rest");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SpringAttachmentSwingsOutwardClampsForwardPitchAndResetsOnSnap()
        {
            var go = new GameObject("SpringClampTest");
            try
            {
                var spring = go.AddComponent<SpringAttachment>();
                spring.Configure(Vector3.zero, Quaternion.identity);

                float dt = 0.02f;
                Vector3 pos = Vector3.zero;
                spring.Step(pos, Quaternion.identity, dt);

                // Move right (+X) with acceleration -> roll deflects positively
                float vx = 0f;
                for (int i = 0; i < 10; i++)
                {
                    vx += 12f * dt;
                    pos += new Vector3(vx * dt, 0f, 0f);
                    spring.Step(pos, Quaternion.identity, dt);
                }
                Assert.That(spring.Roll, Is.GreaterThan(0.5f), "lateral acceleration swings backpack outward");

                // Hard backward acceleration (-Z) must clamp forward pitch at -maxPitchForward (-2.5 deg)
                float vz = 0f;
                for (int i = 0; i < 15; i++)
                {
                    vz -= 25f * dt;
                    pos += new Vector3(0f, 0f, vz * dt);
                    spring.Step(pos, Quaternion.identity, dt);
                    Assert.That(spring.Pitch, Is.GreaterThanOrEqualTo(-2.501f), "never clips into torso beyond forward limit");
                }

                // Snap resets all deflection immediately
                spring.Snap();
                Assert.That(spring.Pitch, Is.Zero);
                Assert.That(spring.Roll, Is.Zero);
                Assert.That(spring.BounceY, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TestBackpackPrefabExistsAndIsWiredToPlayerCharacter()
        {
            GameObject backpackPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BackpackSetup.PrefabPath);
            Assert.That(backpackPrefab, Is.Not.Null, "TestBackpack.prefab exists");
            Assert.That(backpackPrefab.GetComponentsInChildren<Collider>(true).Length, Is.Zero, "prefab has no colliders");
            Assert.That(backpackPrefab.GetComponentsInChildren<SpringAttachment>(true).Length, Is.GreaterThanOrEqualTo(1),
                "prefab includes nested SpringAttachment on charm");

            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BackpackSetup.PlayerCharacterPrefabPath);
            Assert.That(playerPrefab, Is.Not.Null);
            var body = playerPrefab.GetComponent<PlayerBody>();
            Assert.That(body, Is.Not.Null);
            var serialized = new SerializedObject(body);
            Assert.That(serialized.FindProperty("backpackPrefab").objectReferenceValue, Is.EqualTo(backpackPrefab),
                "PlayerCharacter.prefab references TestBackpack.prefab");
        }
    }
}
