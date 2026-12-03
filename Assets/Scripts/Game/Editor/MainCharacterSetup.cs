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
    /// <item>Gives the Mixamo T-Pose model a Humanoid avatar.</item>
    /// <item>Imports the rifle clips against that avatar, looping where they should. In the walking and running clips the
    /// body's travel becomes root motion, which moves the player's body (Apply Root Motion on, see RootMotionStride); the
    /// clips that stay in place (idle, fire, reload, death) bake it into the pose so they do not drift.</item>
    /// <item>Builds an upper-body mask (humanoid body parts).</item>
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

        private const string IdleClip = "Rifle Idle", IdleAnchorClip = "Rifle Idle Anchor";
        // Frames of the idle's start kept for the Move tree's middle (0.67 s at 30 fps, a run cycle).
        private const float IdleAnchorFrames = 20;

        // Clip file, whether it loops, and for the clips that travel their ground velocity (m/s; x right, y ahead): their
        // travel is root motion and they sit there in the Move blend tree. The rest keep their travel in the pose.
        // The speeds are the root motion measured in Play mode, one clip at a time; AnimationClip.averageSpeed reports the
        // walk 8% and the run 34% slow.
        private static readonly (string file, bool loop, Vector2? speed)[] Clips =
        {
            (IdleClip, true, null),
            ("Walk Forward", true, new Vector2(0, 1.84f)),
            ("Rifle Run", true, new Vector2(0, 4.13f)),
            ("Run Backward", true, new Vector2(0, -4.61f)),
            ("Run Left", true, new Vector2(-4.61f, 0)),
            ("Run Right", true, new Vector2(4.61f, 0)),
            ("Firing Rifle", false, null),
            ("Reloading", false, null),
            ("Death From Right", false, null),
        };

        [MenuItem("Planting Day/Set Up Main Character Animation")]
        public static string Run()
        {
            Avatar avatar = SetUpModel();
            foreach (var (file, loop, speed) in Clips)
                SetUpClip(file, loop, speed.HasValue, avatar);
            AvatarMask mask = BuildMask();
            AnimatorController controller = BuildController(mask);
            AttachAnimator(controller, avatar);
            AssetDatabase.SaveAssets();
            return $"Main character set up: avatar {avatar.name}, controller {ControllerPath}, mask {MaskPath}";
        }

        // Humanoid, not Generic: root motion then comes from the body's centre and orientation, the same for every clip.
        // A Generic rig with the hips as root node took each clip's travel in that clip's own hips frame (Walk Forward went
        // 40° to the left, Run Right went mostly forward), and without a root node the travel stayed in the pose.
        private static Avatar SetUpModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName = "";
            HumanDescription description = importer.humanDescription;
            description.rootMotionBoneName = "";
            importer.humanDescription = description;
            importer.SaveAndReimport();
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().First();
            if (!avatar.isHuman || !avatar.isValid)
                throw new System.InvalidOperationException($"{ModelPath}: the humanoid avatar did not map (check its Rig tab).");
            return avatar;
        }

        private static void SetUpClip(string file, bool loop, bool travels, Avatar avatar)
        {
            string path = $"{Folder}/{file}.fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
            importer.motionNodeName = "";
            var clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.name = file;
                clip.loopTime = loop;
                // Turning stays in the pose, as authored: Mixamo clips all face +Z, so their travel comes out in one frame
                // (from the body's orientation, Walk Forward went 17° left and Run Right mostly forward). Height stays in
                // the pose with the feet on the ground (the grid sets the body's height). Ground travel, from the body's
                // centre, becomes root motion in the clips that travel, which moves the body; the others keep it in the pose.
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = false;
                clip.heightFromFeet = true;
                clip.lockRootPositionXZ = !travels;
                clip.keepOriginalPositionXZ = false;
            }
            if (file == IdleClip && clips.Length > 0)
                clips = clips.Append(IdleAnchor(clips[0])).ToArray();
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        // The start of the idle, about as long as a run's cycle: the Move tree's still middle. The full idle (8.6 s) there
        // would slow every clip mixed with it, since a tree keeps its clips in step.
        private static ModelImporterClipAnimation IdleAnchor(ModelImporterClipAnimation idle)
        {
            var anchor = new ModelImporterClipAnimation
            {
                name = IdleAnchorClip,
                takeName = idle.takeName,
                firstFrame = idle.firstFrame,
                lastFrame = Mathf.Min(idle.lastFrame, idle.firstFrame + IdleAnchorFrames),
                loopTime = true,
                lockRootRotation = idle.lockRootRotation,
                keepOriginalOrientation = idle.keepOriginalOrientation,
                lockRootHeightY = idle.lockRootHeightY,
                keepOriginalPositionY = idle.keepOriginalPositionY,
                heightFromFeet = idle.heightFromFeet,
                lockRootPositionXZ = true,
                keepOriginalPositionXZ = idle.keepOriginalPositionXZ,
            };
            return anchor;
        }

        private static AnimationClip Clip(string file) => Clip(file, file);

        private static AnimationClip Clip(string file, string name) =>
            AssetDatabase.LoadAllAssetsAtPath($"{Folder}/{file}.fbx").OfType<AnimationClip>().First(c => c.name == name);

        // The spine and everything above it (arms, hands, head): firing and reloading play there over the legs' locomotion.
        // Humanoid body parts; the root (and so root motion) and the legs stay with the locomotion.
        private static AvatarMask BuildMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, MaskPath);
            }
            mask.transformCount = 0;
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                mask.SetHumanoidBodyPartActive(part, part != AvatarMaskBodyPart.Root && part != AvatarMaskBodyPart.LeftLeg
                    && part != AvatarMaskBodyPart.RightLeg && part != AvatarMaskBodyPart.LeftFootIK && part != AvatarMaskBodyPart.RightFootIK);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        // A layer over the upper body (override), last in the stack; returns its index.
        private static int AddUpperBodyLayer(AnimatorController controller, string name, AvatarMask mask, float weight)
        {
            controller.AddLayer(name);
            var layers = controller.layers;
            int index = layers.Length - 1;
            layers[index].avatarMask = mask;
            layers[index].defaultWeight = weight;
            layers[index].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;
            return index;
        }

        // Two layers, driven only by parameters the player sets:
        //   Locomotion (base): Idle, and Move (a 2D blend tree on the body's intended ground velocity in its own frame),
        //   switched by Moving.
        //   Actions (upper-body mask, override, weight 1): Hold (the idle's upper body) between actions; the Fire and
        //   Reload triggers play their clips over the legs and return to Hold when the clip ends.
        private static AnimatorController BuildController(AvatarMask mask)
        {
            AnimatorController controller = EmptyController();
            controller.AddParameter(PlayerBody.MovingParameter, AnimatorControllerParameterType.Bool);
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

            // Locomotion. Standing plays the full idle as its own state. In the Move tree's middle it would slow every clip
            // mixed with it, since a tree keeps its clips in step: the 8.6 s idle with a 0.5 s run slowed the run (and its
            // root motion) about nine times. The tree's middle is the idle's short start instead.
            var layers = controller.layers;
            layers[0].name = PlayerBody.LocomotionLayer;
            controller.layers = layers;
            AnimatorStateMachine locomotion = controller.layers[0].stateMachine;
            AnimatorState idle = locomotion.AddState(PlayerBody.IdleState);
            idle.motion = Clip(IdleClip);
            idle.writeDefaultValues = false;
            locomotion.defaultState = idle;
            // Move: each clip sits at its own ground speed (its root motion), so the intended velocity picks and mixes them
            // and the body travels at that velocity. The short idle in the middle lets it go slower than a clip (a backpedal
            // is half the back run) and keeps other directions' clips out of a pure strafe.
            AnimatorState move = controller.CreateBlendTreeInController(PlayerBody.MoveState, out BlendTree tree, 0);
            tree.blendType = BlendTreeType.FreeformDirectional2D;
            tree.blendParameter = PlayerBody.MoveXParameter;
            tree.blendParameterY = PlayerBody.MoveZParameter;
            tree.AddChild(Clip(IdleClip, IdleAnchorClip), Vector2.zero);
            foreach (var (file, _, speed) in Clips)
                if (speed.HasValue)
                    tree.AddChild(Clip(file), speed.Value);
            move.speedParameterActive = true;
            move.speedParameter = PlayerBody.MoveScaleParameter;
            move.writeDefaultValues = false;
            var start = idle.AddTransition(move);
            start.AddCondition(AnimatorConditionMode.If, 0, PlayerBody.MovingParameter);
            start.hasExitTime = false;
            start.duration = 0.15f;
            var stop = move.AddTransition(idle);
            stop.AddCondition(AnimatorConditionMode.IfNot, 0, PlayerBody.MovingParameter);
            stop.hasExitTime = false;
            stop.duration = 0.2f;
            locomotion.defaultState = idle;

            // Actions: the upper body's own state machine, always at full weight. Hold, between actions, is the idle's
            // rifle-ready upper body over the walk's or run's (an empty state did the same on this humanoid: it showed no
            // more of the arms' swing than the idle does). The torso still turns and sways with the hips; UpperBodyAim turns it to the aim.
            int actionLayer = AddUpperBodyLayer(controller, PlayerBody.ActionLayer, mask, 1);
            AnimatorStateMachine actions = controller.layers[actionLayer].stateMachine;
            AnimatorState hold = actions.AddState(PlayerBody.HoldState);
            hold.motion = Clip(IdleClip);
            hold.writeDefaultValues = false;
            actions.defaultState = hold;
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
                var back = state.AddTransition(hold);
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
                animator.applyRootMotion = true; // the walking clips move the player's body (PlayerBody picks RootMotionStride)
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
