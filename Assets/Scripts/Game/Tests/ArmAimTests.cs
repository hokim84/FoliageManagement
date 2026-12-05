using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PWTA.Game
{
    public sealed class ArmAimTests
    {
        private static readonly Vector3 RightShoulder = new Vector3(0.23f, 0, 0);
        private static readonly Vector3 LeftShoulder = new Vector3(-0.23f, 0, 0);
        private static readonly Pose RightHand = new Pose(new Vector3(0, -0.12f, 0.28f), Quaternion.Euler(0, 30, 0));
        private static readonly Pose LeftHand = new Pose(new Vector3(0, -0.12f, 0.41f), Quaternion.Euler(0, -30, 0));
        private GameObject character;

        [SetUp]
        public void SetUp() => character = new GameObject("Character");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(character);

        private ArmIkTargets CreateTargets() =>
            ArmIkTargets.Create(character.transform, RightHand, LeftHand, Vector3.zero, Vector3.up);

        [Test]
        public void AimRotatesBothGoalsWithTheirOriginalGapAndRelativeRotation()
        {
            ArmIkTargets targets = CreateTargets();
            Quaternion facing = Quaternion.Euler(10, 5, 0);
            float weight = targets.Follow(facing, RightShoulder, LeftShoulder, 0.6f, 0.67f);
            Transform right = targets.Right, left = targets.Left;
            Assert.That(weight, Is.EqualTo(1));
            Assert.That(Vector3.Angle(left.position - right.position, facing * Vector3.forward), Is.LessThan(0.1f));
            Assert.That(Vector3.Distance(left.position, right.position), Is.EqualTo(0.13f).Within(0.001f));
            Assert.That(Quaternion.Angle(right.rotation, facing * RightHand.rotation), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(left.rotation, facing * LeftHand.rotation), Is.LessThan(0.1f));
        }

        [Test]
        public void TheWholeGripMovesInwardWhenOneWristCannotReach()
        {
            ArmIkTargets targets = CreateTargets();
            Vector3 shoulder = LeftShoulder + Vector3.left * 0.16f;
            float weight = targets.Follow(Quaternion.Euler(0, 90, 0), RightShoulder, shoulder, 0.6f, 0.67f);
            Transform right = targets.Right, left = targets.Left;
            Assert.That(weight, Is.EqualTo(1));
            Assert.That(Vector3.Distance(shoulder, left.position), Is.LessThan(0.67f));
            Assert.That(Vector3.Angle(left.position - right.position, Vector3.right), Is.LessThan(0.1f));
            Assert.That(Vector3.Distance(left.position, right.position), Is.EqualTo(0.13f).Within(0.001f));
        }

        [Test]
        public void HandsReleaseTogetherWhenThereIsNoCommonReach()
        {
            ArmIkTargets targets = CreateTargets();
            float weight = targets.Follow(Quaternion.identity, RightShoulder, LeftShoulder, 0.1f, 0.1f);
            Assert.That(weight, Is.Zero);
        }

        [Test]
        public void LocalTargetEditsSurviveAimingAndMoveTheWorldGoals()
        {
            ArmIkTargets targets = CreateTargets();
            Transform right = targets.Right;
            Transform left = targets.Left;
            Assert.That(character.transform.Find("Arm IK Targets/Right Hand IK Target"), Is.SameAs(right));
            Assert.That(character.transform.Find("Arm IK Targets/Left Hand IK Target"), Is.SameAs(left));

            right.localPosition += Vector3.up * 0.08f;
            left.localRotation = Quaternion.Euler(8, 15, 0);
            Vector3 raised = right.localPosition;
            Quaternion rotation = left.localRotation;
            Quaternion aim = Quaternion.Euler(5, 28, 0);
            targets.Follow(aim, RightShoulder, LeftShoulder, 0.6f, 0.67f);

            Assert.That(right.localPosition, Is.EqualTo(raised));
            Assert.That(Quaternion.Angle(left.localRotation, rotation), Is.LessThan(0.1f));
            Assert.That(Vector3.Distance(right.position - left.position, aim * (raised - left.localPosition)), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(left.rotation, aim * rotation), Is.LessThan(0.1f));
        }

        [Test]
        public void TheCharacterPrefabReferencesItsEditableHandTargets()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainCharacterSetup.PrefabPath);
            var animator = prefab.GetComponentInChildren<Animator>();
            var component = animator.GetComponent<ArmAim>();
            Assert.That(component, Is.Not.Null);
            var data = new SerializedObject(component);
            var right = data.FindProperty("rightHandTarget").objectReferenceValue as Transform;
            var left = data.FindProperty("leftHandTarget").objectReferenceValue as Transform;
            ArmIkTargets authored = ArmIkTargets.FromPrefab(animator.transform, right, left);
            Assert.That(authored, Is.Not.Null);
            Assert.That(authored.Right, Is.SameAs(animator.transform.Find("Arm IK Targets/Right Hand IK Target")));
            Assert.That(authored.Left, Is.SameAs(animator.transform.Find("Arm IK Targets/Left Hand IK Target")));
            var socket = data.FindProperty("carrySocket").objectReferenceValue as Transform;
            Assert.That(socket, Is.Not.Null, "a held gun rests at the carry socket");
            Assert.That(socket.IsChildOf(animator.transform), Is.True);
            Assert.That(socket.parent.name, Does.Contain("RightHand"), "on the right wrist");
        }

        [TestCase(false, false, 0f, false, 0f)]
        [TestCase(false, true, 0.5f, false, 0.4f)]
        [TestCase(true, true, 0f, false, 0.8f)]
        [TestCase(true, true, 0.5f, false, 0.8f)]
        [TestCase(true, false, 0.5f, false, 0.4f)]
        [TestCase(true, false, 1f, false, 0f)]
        [TestCase(true, true, 0f, true, 0f)]
        public void AnEvaluatedFireStateControlsBothHandWeights(bool current, bool next, float progress, bool reloading, float expected)
        {
            Assert.That(ArmAim.FiringWeight(current, next, progress, reloading), Is.EqualTo(expected).Within(0.001f));
        }

        [Test]
        public void TheSerializedControllerRunsIkOnTheActionsLayerOnly()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(MainCharacterSetup.ControllerPath);
            var layers = controller.layers;
            Assert.That(layers[0].iKPass, Is.False);
            Assert.That(layers[1].name, Is.EqualTo(PlayerBody.ActionLayer));
            Assert.That(layers[1].iKPass, Is.True);
            Assert.That(layers[1].avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK), Is.True);
            Assert.That(layers[1].avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK), Is.True);
        }
    }
}
