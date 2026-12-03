using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>
    /// Makes MainCharacter.prefab ready to be the play tester's character body. It does five things:
    /// <list type="bullet">
    /// <item>Gives the Mixamo T-Pose model a Generic avatar whose root is the hips.</item>
    /// <item>Imports the rifle clips against that avatar, looping where they should. The hips' travel becomes root motion,
    /// which the Animator discards, so the clips play in place.</item>
    /// <item>Builds an upper-body mask.</item>
    /// <item>Builds the animator controller: a Locomotion layer (2D blend tree) and an Actions layer (Fire, Reload) over the
    /// upper body.</item>
    /// <item>Puts an Animator on the prefab's model.</item>
    /// </list>
    /// Safe to run again; it rebuilds the controller and mask.
    /// </summary>
    public static class MainCharacterSetup
    {
        public const string Folder = "Assets/Characters";
        // Found by GUID, so it can be moved or renamed in the Project window.
        private const string PrefabGuid = "6cde8abad09e1a843bb304146a72526a";
        /// <summary>The character model prefab (Assets/Characters/Prefab/Character.prefab when this was written).</summary>
        public static string PrefabPath => AssetDatabase.GUIDToAssetPath(PrefabGuid);
        public const string ControllerPath = Folder + "/MainCharacter.controller";
        public const string MaskPath = Folder + "/MainCharacter Upper Body.mask";
        private const string ModelPath = Folder + "/T-Pose.fbx";
        private const string RootBone = "mixamorig:Hips";

        // Clip file, whether it loops, and where it sits in the locomotion blend tree (its own ground speed, m/s).
        private static readonly (string file, bool loop, Vector2? blend)[] Clips =
        {
            ("Rifle Idle", true, Vector2.zero),
            ("Walk Forward", true, new Vector2(0, 1.84f)),
            ("Rifle Run", true, new Vector2(0, 4.13f)),
            ("Run Backward", true, new Vector2(0, -4.6f)),
            ("Run Left", true, new Vector2(-4.6f, 0)),
            ("Run Right", true, new Vector2(4.6f, 0)),
            ("Firing Rifle", false, null),
            ("Reloading", false, null),
            ("Death From Right", false, null),
        };

        [MenuItem("Planting Day/Set Up Main Character Animation")]
        public static string Run()
        {
            Avatar avatar = SetUpModel();
            foreach (var (file, loop, _) in Clips)
                SetUpClip(file, loop, avatar);
            AvatarMask mask = BuildMask();
            AnimatorController controller = BuildController(mask);
            AttachAnimator(controller, avatar);
            AssetDatabase.SaveAssets();
            return $"Main character set up: avatar {avatar.name}, controller {ControllerPath}, mask {MaskPath}";
        }

        private static Avatar SetUpModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName = RootBone;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().First();
        }

        private static void SetUpClip(string file, bool loop, Avatar avatar)
        {
            string path = $"{Folder}/{file}.fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
            importer.motionNodeName = RootBone;
            var clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.name = file;
                clip.loopTime = loop;
                // Turning and height stay in the pose; ground travel becomes root motion (dropped: the tester moves the body).
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = true;
                clip.lockRootPositionXZ = false;
                clip.keepOriginalPositionXZ = false;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        private static AnimationClip Clip(string file) =>
            AssetDatabase.LoadAllAssetsAtPath($"{Folder}/{file}.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));

        // The spine and everything above it (arms, head): firing and reloading play there over the legs' locomotion.
        private static AvatarMask BuildMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, MaskPath);
            }
            mask.transformCount = 0;
            mask.AddTransformPath(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).transform, true);
            for (int i = 0; i < mask.transformCount; i++)
                mask.SetTransformActive(i, mask.GetTransformPath(i).Contains("mixamorig:Spine"));
            EditorUtility.SetDirty(mask);
            return mask;
        }

        // Two layers, driven only by parameters the player sets:
        //   Locomotion (base): one 2D blend tree on the body's ground velocity in its own frame.
        //   Actions (upper-body mask, override, weight 1): Empty passes the locomotion through; the Fire and Reload triggers
        //   play their clips over the legs and return to Empty when the clip ends.
        private static AnimatorController BuildController(AvatarMask mask)
        {
            AnimatorController controller = EmptyController();
            controller.AddParameter(PlayerBody.MoveXParameter, AnimatorControllerParameterType.Float);
            controller.AddParameter(PlayerBody.MoveZParameter, AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = PlayerBody.MoveScaleParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1,
            });
            controller.AddParameter(PlayerBody.FireParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(PlayerBody.ReloadParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = PlayerBody.ReloadSpeedParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1,
            });

            // Locomotion: each clip sits at its own ground speed, so the tree picks and mixes them by the real velocity.
            var layers = controller.layers;
            layers[0].name = PlayerBody.LocomotionLayer;
            controller.layers = layers;
            AnimatorState locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.FreeformDirectional2D;
            tree.blendParameter = PlayerBody.MoveXParameter;
            tree.blendParameterY = PlayerBody.MoveZParameter;
            foreach (var (file, _, blend) in Clips)
                if (blend.HasValue)
                    tree.AddChild(Clip(file), blend.Value);
            locomotion.speedParameterActive = true;
            locomotion.speedParameter = PlayerBody.MoveScaleParameter;
            locomotion.writeDefaultValues = false;

            // Actions: the upper body's own state machine, always at full weight.
            controller.AddLayer(PlayerBody.ActionLayer);
            layers = controller.layers;
            layers[1].avatarMask = mask;
            layers[1].defaultWeight = 1;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;
            AnimatorStateMachine actions = controller.layers[1].stateMachine;
            // No motion and no write-defaults: the layer writes nothing, so the locomotion below shows.
            AnimatorState empty = actions.AddState(PlayerBody.EmptyState);
            empty.writeDefaultValues = false;
            actions.defaultState = empty;
            AnimatorState fire = actions.AddState(PlayerBody.FireState);
            fire.motion = Clip("Firing Rifle");
            fire.writeDefaultValues = false;
            AnimatorState reload = actions.AddState(PlayerBody.ReloadState);
            reload.motion = Clip(PlayerBody.ReloadClip);
            reload.writeDefaultValues = false;
            reload.speedParameterActive = true;
            reload.speedParameter = PlayerBody.ReloadSpeedParameter;

            // Reload first: it wins when both triggers are set in one frame.
            var toReload = actions.AddAnyStateTransition(reload);
            toReload.AddCondition(AnimatorConditionMode.If, 0, PlayerBody.ReloadParameter);
            toReload.hasExitTime = false;
            toReload.duration = 0.1f;
            toReload.canTransitionToSelf = false;
            // Every shot restarts the firing clip, so held fire keeps the rifle up.
            var toFire = actions.AddAnyStateTransition(fire);
            toFire.AddCondition(AnimatorConditionMode.If, 0, PlayerBody.FireParameter);
            toFire.hasExitTime = false;
            toFire.duration = 0.03f;
            toFire.canTransitionToSelf = true;
            foreach (var (state, fade) in new[] { (fire, 0.2f), (reload, 0.15f) })
            {
                var back = state.AddTransition(empty);
                back.hasExitTime = true;
                back.exitTime = 1;
                back.duration = fade;
            }
            EditorUtility.SetDirty(controller);
            return controller;
        }

        // The controller asset with no parameters and one empty base layer. An existing asset is emptied in place, so its
        // GUID, and every reference to it, stays.
        private static AnimatorController EmptyController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                return AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            foreach (var part in AssetDatabase.LoadAllAssetsAtPath(ControllerPath))
                if (part != null && part != controller)
                    Object.DestroyImmediate(part, true);
            controller.parameters = new AnimatorControllerParameter[0];
            var machine = new AnimatorStateMachine { name = "Base Layer", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(machine, controller);
            controller.layers = new[] { new AnimatorControllerLayer { name = "Base Layer", stateMachine = machine, defaultWeight = 1 } };
            return controller;
        }

        private static void AttachAnimator(AnimatorController controller, Avatar avatar)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Transform model = root.transform.Find("T-Pose");
                if (model == null)
                    model = root.transform;
                var animator = model.GetComponent<Animator>();
                if (animator == null)
                    animator = model.gameObject.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.avatar = avatar;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
