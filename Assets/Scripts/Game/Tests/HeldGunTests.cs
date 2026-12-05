using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Weapon prefabs on their own: every one has its origin on the right hand's grip with the muzzle along +Z, mounts on the
    /// character's right-hand target, puts the left hand on its left grip, and makes its gun from its specs.
    /// </summary>
    public sealed class HeldGunTests
    {
        private const string RiflePath = "Assets/Weapons/Prefabs/Rifle.prefab";
        private const string K17Path = "Assets/Weapons/Prefabs/K17.prefab";
        private static readonly Pose RightHand = new Pose(new Vector3(0.2f, -0.07f, 0.18f), Quaternion.Euler(1, 10, 266));
        private GameObject character;

        [SetUp]
        public void SetUp() => character = new GameObject("Character");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(character);

        private ArmIkTargets CreateTargets() => ArmIkTargets.Create(character.transform,
            new Pose(new Vector3(0, 1.4f, 0) + RightHand.position, RightHand.rotation),
            new Pose(new Vector3(0.15f, 1.33f, 0.5f), Quaternion.identity), new Vector3(0, 1.4f, 0), Vector3.up);

        private static HeldGun Load(string path) => AssetDatabase.LoadAssetAtPath<HeldGun>(path);

        [Test]
        public void TheLeftTargetIsTheGunsLeftGripFromTheRightHandsTarget()
        {
            ArmIkTargets targets = CreateTargets();
            Vector3 right = targets.Right.localPosition;
            Quaternion rightRotation = targets.Right.localRotation;
            var left = new Pose(new Vector3(-0.05f, 0.01f, 0.37f), Quaternion.Euler(-40, 5, 170));
            targets.GripLeft(left);
            Assert.That(Vector3.Distance(targets.Left.localPosition, right + left.position), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(targets.Left.localRotation, left.rotation), Is.LessThan(0.01f));
            Assert.That(targets.Right.localPosition, Is.EqualTo(right), "the right hand's target is the character's own");
            Assert.That(targets.Right.localRotation, Is.EqualTo(rightRotation));
            Assert.That(targets.IsValid, Is.True, "the targets stay children of the frame");
        }

        [TestCase(RiflePath)]
        [TestCase(K17Path)]
        public void AMountedGunSitsOnTheRightHandWithItsLeftGripOnTheLeftTarget(string path)
        {
            HeldGun gun = Object.Instantiate(Load(path));
            try
            {
                ArmIkTargets targets = CreateTargets();
                targets.GripLeft(gun.LeftGripPose);
                gun.Mount(targets.Frame, targets.Right.localPosition, null);
                Assert.That(gun.transform.parent, Is.SameAs(targets.Frame));

                targets.Follow(Quaternion.Euler(-15, 40, 0), new Vector3(0.2f, 1.45f, 0), new Vector3(-0.2f, 1.45f, 0), 0.6f, 0.6f);
                Assert.That(Vector3.Distance(gun.transform.position, targets.Right.position), Is.LessThan(1e-4f), "origin on the right hand");
                Assert.That(Vector3.Distance(gun.LeftGrip.position, targets.Left.position), Is.LessThan(1e-4f));
                Assert.That(Quaternion.Angle(gun.LeftGrip.rotation, targets.Left.rotation), Is.LessThan(0.05f));
                Assert.That(Vector3.Angle(gun.transform.forward, targets.Frame.forward), Is.LessThan(0.01f), "the barrel along the aim");
            }
            finally
            {
                Object.DestroyImmediate(gun.gameObject);
            }
        }

        [TestCase(RiflePath)]
        [TestCase(K17Path)]
        public void EveryWeaponHasItsOriginOnTheGripAndItsMuzzleAlongPlusZ(string path)
        {
            HeldGun gun = Load(path);
            Assert.That(gun, Is.Not.Null, path);
            Assert.That(gun.Definition, Is.Not.Null, "specs");
            Assert.That(gun.transform.Find("Right Hand IK Target"), Is.Null, "the origin is the right hand's grip");
            Assert.That(gun.HasLeftGrip, Is.True);

            Vector3 muzzle = gun.Muzzle.localPosition;
            Assert.That(muzzle.z, Is.GreaterThan(0.4f), "the muzzle well ahead of the hand");
            Assert.That(Mathf.Abs(muzzle.x), Is.LessThan(0.03f), "the barrel on the hand's line");
            Assert.That(muzzle.y, Is.InRange(0.04f, 0.12f), "the bore a little above the wrist");
            Vector3 left = gun.LeftGripPose.position;
            Assert.That(left.z, Is.InRange(0.25f, 0.5f), "the left hand ahead of the right");

            // The origin lies between the stock and the muzzle, just under the receiver.
            Bounds bounds = ModelBounds(gun);
            Assert.That(bounds.min.z, Is.LessThan(0), "the stock behind the hand");
            Assert.That(bounds.max.z, Is.GreaterThan(0.4f));
            Assert.That(bounds.min.y, Is.LessThan(0), "the grip reaches below the wrist");
            Assert.That(Mathf.Abs(bounds.center.x), Is.LessThan(0.03f), "the gun centred on the hand");
            var flash = gun.Muzzle.GetComponent<Light>();
            Assert.That(flash, Is.Not.Null);
            Assert.That(flash.enabled, Is.False);
        }

        // The meshes' box in the gun's own frame.
        private static Bounds ModelBounds(HeldGun gun)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var filter in gun.GetComponentsInChildren<MeshFilter>())
            {
                Bounds local = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x, (i & 2) == 0 ? local.min.y : local.max.y,
                        (i & 4) == 0 ? local.min.z : local.max.z);
                    Vector3 point = gun.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (first)
                        bounds = new Bounds(point, Vector3.zero);
                    else
                        bounds.Encapsulate(point);
                    first = false;
                }
            }
            return bounds;
        }

        [Test]
        public void TheWeaponMakesItsGunFromThePrefabsSpecs()
        {
            var weapon = new PlayerWeapon(null);
            Assert.That(weapon.Gun.Definition, Is.Not.Null, "no prefab: a default gun");
            Assert.That(weapon.Muzzle, Is.Null);

            HeldGun prefab = Load(RiflePath);
            weapon.Equip(prefab);
            Gun gun = weapon.Gun;
            Assert.That(gun.Definition, Is.SameAs(prefab.Definition));
            Assert.That(gun.Ammo, Is.EqualTo(prefab.Definition.MagazineSize));
            Assert.That(weapon.Gun, Is.SameAs(gun), "made once");

            weapon.Equip(Load(K17Path));
            Assert.That(weapon.Gun, Is.Not.SameAs(gun), "a new weapon is a fresh gun");
            Assert.That(weapon.Gun.Definition, Is.SameAs(Load(K17Path).Definition));
        }
    }
}
