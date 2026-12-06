using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// Attaches a backpack (custom prefab or procedural dummy pack) to a humanoid character's upper-back bone
    /// (<see cref="HumanBodyBones.UpperChest"/>, falling back to <see cref="HumanBodyBones.Chest"/>) with
    /// <see cref="SpringAttachment"/> secondary physics for the main pack and a livelier dangling charm tag.
    /// </summary>
    internal sealed class CharacterBackpack
    {
        private readonly SpringAttachment mainSpring;
        private readonly SpringAttachment[] childSprings;

        private CharacterBackpack(SpringAttachment mainSpring, SpringAttachment[] childSprings)
        {
            this.mainSpring = mainSpring;
            this.childSprings = childSprings;
        }

        public static CharacterBackpack Attach(Animator animator, GameObject customPrefab, List<Material> ownedMaterials)
        {
            if (animator == null || !animator.isHuman || !animator.avatar.isValid)
                return null;

            Transform bone = animator.GetBoneTransform(HumanBodyBones.UpperChest)
                ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            if (bone == null)
                return null;

            // Align the mount frame to the character's forward/up axes so local +Z is forward and -Z is back
            // regardless of the source rig's local bone orientation.
            Quaternion alignedLocalRot = Quaternion.Inverse(bone.rotation) * animator.transform.rotation;
            Vector3 worldBackOffset = animator.transform.TransformVector(new Vector3(0f, 0.04f, -0.14f));
            Vector3 alignedLocalPos = bone.InverseTransformVector(worldBackOffset);

            var mount = new GameObject("Backpack Mount");
            mount.transform.SetParent(bone, false);
            var mainSpring = mount.AddComponent<SpringAttachment>();
            mainSpring.Configure(
                alignedLocalPos,
                alignedLocalRot,
                swingStiffness: 140f,
                swingDamping: 22f,
                inertia: 0.55f,
                gravity: 0.10f,
                pitchBackLimit: 10f,
                pitchForwardLimit: 2.5f,
                rollLimit: 8f,
                verticalMaxBounce: 0.065f,
                verticalBounceStiffness: 115f,
                verticalBounceDamping: 13f,
                verticalBounceInertia: 0.012f);

            SpringAttachment[] childSprings;
            if (customPrefab != null)
            {
                GameObject instance = Object.Instantiate(customPrefab, mount.transform, false);
                instance.name = customPrefab.name;
                StripColliders(instance);
                childSprings = instance.GetComponentsInChildren<SpringAttachment>(true);
            }
            else
            {
                SpringAttachment charm = BuildDummyBackpack(mount.transform, ownedMaterials);
                childSprings = charm != null ? new[] { charm } : System.Array.Empty<SpringAttachment>();
            }

            return new CharacterBackpack(mainSpring, childSprings);
        }

        public void Snap()
        {
            mainSpring?.Snap();
            if (childSprings != null)
                for (int i = 0; i < childSprings.Length; i++)
                    childSprings[i]?.Snap();
        }

        private static SpringAttachment BuildDummyBackpack(Transform parent, List<Material> ownedMaterials)
        {
            Material canvas = MakeMaterial("BackpackCanvas", new Color(0.32f, 0.36f, 0.24f), ownedMaterials);
            Material leather = MakeMaterial("BackpackLeather", new Color(0.28f, 0.18f, 0.11f), ownedMaterials);
            Material bedroll = MakeMaterial("BackpackBedroll", new Color(0.62f, 0.54f, 0.38f), ownedMaterials);
            Material brass = MakeMaterial("BackpackBrass", new Color(0.85f, 0.68f, 0.24f), ownedMaterials);

            // Pivot sits at top strap level (0, 0, 0), so the pack hangs down (-Y) and back (-Z).
            Part(PrimitiveType.Cube, "Body", parent, new Vector3(0f, -0.17f, -0.09f), Vector3.zero, new Vector3(0.30f, 0.38f, 0.17f), canvas);
            Part(PrimitiveType.Cube, "TopFlap", parent, new Vector3(0f, 0.01f, -0.095f), new Vector3(8f, 0f, 0f), new Vector3(0.31f, 0.06f, 0.19f), leather);
            Part(PrimitiveType.Cube, "FrontPocket", parent, new Vector3(0f, -0.23f, -0.185f), Vector3.zero, new Vector3(0.21f, 0.16f, 0.055f), leather);
            Part(PrimitiveType.Cube, "Buckle", parent, new Vector3(0f, -0.15f, -0.215f), Vector3.zero, new Vector3(0.055f, 0.045f, 0.02f), brass);

            // Strapped bedroll cylinder across the top of the pack.
            Part(PrimitiveType.Cylinder, "Bedroll", parent, new Vector3(0f, 0.075f, -0.085f), new Vector3(0f, 0f, 90f), new Vector3(0.095f, 0.18f, 0.095f), bedroll);

            // Side utility strap with a livelier dangling brass tag (second spring).
            var charmPivot = new GameObject("Backpack Charm");
            charmPivot.transform.SetParent(parent, false);
            var charmSpring = charmPivot.AddComponent<SpringAttachment>();
            charmSpring.Configure(
                new Vector3(0.165f, -0.08f, -0.11f),
                Quaternion.identity,
                swingStiffness: 95f,
                swingDamping: 14f,
                inertia: 1.2f,
                gravity: 0.22f,
                pitchBackLimit: 24f,
                pitchForwardLimit: 14f,
                rollLimit: 20f,
                verticalMaxBounce: 0.012f);
            Part(PrimitiveType.Cylinder, "CharmCord", charmPivot.transform, new Vector3(0f, -0.045f, 0f), Vector3.zero, new Vector3(0.012f, 0.045f, 0.012f), leather);
            Part(PrimitiveType.Sphere, "CharmTag", charmPivot.transform, new Vector3(0f, -0.105f, 0f), Vector3.zero, new Vector3(0.055f, 0.065f, 0.025f), brass);

            return charmSpring;
        }

        private static Material MakeMaterial(string name, Color color, List<Material> ownedMaterials)
        {
            Material source = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
            var material = source != null ? new Material(source) : new Material(Shader.Find("Standard"));
            material.name = name;
            material.color = color;
            material.hideFlags = HideFlags.DontSave;
            ownedMaterials?.Add(material);
            return material;
        }

        private static void Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            StripColliders(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static void StripColliders(GameObject root)
        {
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }
        }
    }
}
