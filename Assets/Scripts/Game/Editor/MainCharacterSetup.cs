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
    /// <item>Builds the animator controller: a Locomotion layer (2D blend tree, roll and death) and an Actions
    /// layer (Fire, Reload) over the upper body.</item>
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
        /// <summary>The weapon prefab a new play tester carries (the model loads into the character's hands at run time).</summary>
        public const string WeaponPrefabPath = "Assets/Weapons/Prefabs/K17.prefab";
        public const string ControllerPath = Folder + "/MainCharacter.controller";
        public const string MaskPath = Folder + "/MainCharacter Upper Body.mask";
        private const string ModelPath = Folder + "/T-Pose.fbx";

        private const string IdleClip = "Rifle Idle", IdleAnchorClip = "Rifle Idle Anchor";
        private const string RollClip = "Running Dive Roll", DeathClip = "Fall Over", KickClip = "Kicking";
        private const string Roll = RootMotionStride.RollState, Dead = "Dead";
        private const string PlantTreeClip = "Plant Tree", WateringClip = "Watering", PullPlantClip = "Pull Plant";
        // Frames of the idle's start kept for the Move tree's middle (0.67 s at 30 fps, a run cycle).
        private const float IdleAnchorFrames = 20;
        // Cover: crouched behind a wall, still or walking along it. The Crouch state plays a 2D tree on the body's intended
        // velocity (MoveX, MoveZ); each walk sits at its root motion's ground velocity (m/s; x right, y ahead), measured by
        // sampling the clip on the character (the same method gives Walk Forward 1.86 m/s, 1.84 in Play). The left walk
        // goes 45° forward of straight left; the player turns the body to match (CoverSettings.LeftWalkTravel).
        private const string CrouchIdleClip = "Idle Crouching", CrouchLeftClip = "Walk Crouching Forward Left",
            CrouchRightClip = "Walk Crouching Right", CrouchTree = "Crouch Move";
        private static readonly Vector2 CrouchLeftVelocity = new Vector2(-1.39f, 1.39f), CrouchRightVelocity = new Vector2(1.97f, 0);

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

        private static void ImportLocomotionClips(Avatar avatar)
        {
            SetUpClip(RollClip, false, true, avatar);
            SetUpClip(DeathClip, false, false, avatar);
            SetUpClip(KickClip, false, false, avatar);
            SetUpClip(CrouchIdleClip, true, false, avatar);
            SetUpClip(CrouchLeftClip, true, true, avatar);
            SetUpClip(CrouchRightClip, true, true, avatar);
            SetUpClip(PlantTreeClip, false, false, avatar);
            SetUpClip(WateringClip, false, false, avatar);
            SetUpClip(PullPlantClip, false, false, avatar);
        }

        [MenuItem("Planting Day/Set Up Main Character Animation")]
        public static string Run()
        {
            Avatar avatar = SetUpModel();
            foreach (var (file, loop, speed) in Clips)
                SetUpClip(file, loop, speed.HasValue, avatar);
            ImportLocomotionClips(avatar);
            AvatarMask mask = BuildMask();
            AnimatorController controller = BuildController(mask);
            AttachAnimator(controller, avatar);
            AssetDatabase.SaveAssets();
            return $"Main character set up: avatar {avatar.name}, controller {ControllerPath}, mask {MaskPath}";
        }

        [MenuItem("Planting Day/Update Main Character Locomotion Clips")]
        public static void UpdateLocomotionClips()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().First();
            ImportLocomotionClips(avatar);
            AddLocomotionStates(controller);
            AddCoverStates(controller);
            AddFarmingStates(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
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
            // A clip set up before keeps its frame range (a hand-trimmed roll stays trimmed); a new one takes the whole take.
            var clips = importer.clipAnimations.Where(clip => clip.name == file).ToArray();
            if (clips.Length == 0)
                clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.name = file;
                clip.loopTime = loop;
                // Grid movement uses authored ground travel. The player sets the body heading and ground height.
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = false;
                clip.heightFromFeet = true;
                clip.lockRootPositionXZ = !travels;
                clip.keepOriginalPositionXZ = false;
            }
            if (file == IdleClip && clips.Length > 0)
                clips = clips.Append(HeldStart(clips[0], IdleAnchorClip, IdleAnchorFrames)).ToArray();
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        // The first frames of a clip as a looping clip of their own, in place. The idle's start, about as long as a run's
        // cycle, is the Move tree's still middle: the full idle (8.6 s) there would slow every clip mixed with it, since a
        // tree keeps its clips in step.
        private static ModelImporterClipAnimation HeldStart(ModelImporterClipAnimation source, string name, float frames)
        {
            var start = new ModelImporterClipAnimation
            {
                name = name,
                takeName = source.takeName,
                firstFrame = source.firstFrame,
                lastFrame = Mathf.Min(source.lastFrame, source.firstFrame + frames),
                loopTime = true,
                lockRootRotation = source.lockRootRotation,
                keepOriginalOrientation = source.keepOriginalOrientation,
                lockRootHeightY = source.lockRootHeightY,
                keepOriginalPositionY = source.keepOriginalPositionY,
                heightFromFeet = source.heightFromFeet,
                lockRootPositionXZ = true,
                keepOriginalPositionXZ = source.keepOriginalPositionXZ,
            };
            return start;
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
            layers[index].iKPass = true;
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
            AddLocomotionStates(controller);

            // Actions: the upper body's own state machine, always at full weight. Hold, between actions, is the idle's
            // rifle-ready upper body over the walk's or run's (an empty state did the same on this humanoid: it showed no
            // more of the arms' swing than the idle does). Hold also supplies the reference pose for arm IK.
            // At rest the layer weighs nothing: the locomotion's own upper body shows (walks, crouches) and arm IK aims the
            // rifle. PlayerBody raises it while a reload plays.
            int actionLayer = AddUpperBodyLayer(controller, PlayerBody.ActionLayer, mask, 0);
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
            AddCoverStates(controller);
            AddFarmingStates(controller);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void AddLocomotionStates(AnimatorController controller)
        {
            var machine = controller.layers.First(layer => layer.name == PlayerBody.LocomotionLayer).stateMachine;
            var idle = machine.states.First(child => child.state.name == PlayerBody.IdleState).state;
            var move = machine.states.First(child => child.state.name == PlayerBody.MoveState).state;
            AddParameterIfMissing(controller, Roll, AnimatorControllerParameterType.Trigger);
            AddParameterIfMissing(controller, Dead, AnimatorControllerParameterType.Bool);
            AddParameterIfMissing(controller, PlayerBody.KickParameter, AnimatorControllerParameterType.Trigger);

            var roll = SetMotion(machine, Roll, RollClip, new Vector3(580, 120));
            var death = SetMotion(machine, "Death", DeathClip, new Vector3(580, 240));
            var kick = SetMotion(machine, PlayerBody.KickState, KickClip, new Vector3(580, 340));
            kick.speed = PlayerBody.KickStateSpeed;

            foreach (var action in new[] { idle, move })
            {
                var toKick = AddTransition(action, kick, PlayerBody.KickParameter, AnimatorConditionMode.If);
                toKick.duration = 0.06f;
                var toRoll = AddTransition(action, roll, Roll, AnimatorConditionMode.If);
                action.transitions = action.transitions.OrderByDescending(transition => transition == toRoll).ToArray();
            }
            AddTransition(roll, move, PlayerBody.MovingParameter, AnimatorConditionMode.If, waitForClip: true);
            AddTransition(roll, idle, PlayerBody.MovingParameter, AnimatorConditionMode.IfNot, waitForClip: true);
            // Remove any early-cancel Roll transition from Kick so the full kick animation plays out.
            kick.transitions = kick.transitions.Where(t => t.destinationState != roll).ToArray();
            var kickToMove = AddTransition(kick, move, PlayerBody.MovingParameter, AnimatorConditionMode.If, waitForClip: true);
            kickToMove.exitTime = 0.92f;
            kickToMove.duration = 0.12f;
            var kickToIdle = AddTransition(kick, idle, PlayerBody.MovingParameter, AnimatorConditionMode.IfNot, waitForClip: true);
            kickToIdle.exitTime = 0.92f;
            kickToIdle.duration = 0.12f;
            if (!machine.anyStateTransitions.Any(transition => transition.destinationState == death))
            {
                var toDeath = machine.AddAnyStateTransition(death);
                toDeath.AddCondition(AnimatorConditionMode.If, 0, Dead);
                toDeath.hasExitTime = false;
                toDeath.hasFixedDuration = true;
                toDeath.duration = 0.08f;
                toDeath.canTransitionToSelf = false;
            }
            AddTransition(death, idle, Dead, AnimatorConditionMode.IfNot);
            EditorUtility.SetDirty(controller);
        }

        // Cover: the Crouch bool crouches the whole body. Locomotion plays the crouch tree (still, or walking along the
        // wall) from Idle or Move and stands back into whichever Moving asks for (or rolls out of it); Actions
        // holds the same tree's upper body in place of Hold, so a reload that raises the layer ends in a crouch, not the
        // idle's upright chest. The player only fires once it has stood up.
        private static void AddCoverStates(AnimatorController controller)
        {
            AddParameterIfMissing(controller, PlayerBody.CrouchParameter, AnimatorControllerParameterType.Bool);
            BlendTree hold = CrouchMoveTree(controller);

            var locomotion = controller.layers.First(layer => layer.name == PlayerBody.LocomotionLayer).stateMachine;
            var idle = locomotion.states.First(child => child.state.name == PlayerBody.IdleState).state;
            var move = locomotion.states.First(child => child.state.name == PlayerBody.MoveState).state;
            var roll = locomotion.states.First(child => child.state.name == Roll).state;
            var crouch = SetMotion(locomotion, PlayerBody.CrouchState, hold, new Vector3(580, 0));
            foreach (var standing in new[] { idle, move })
                AddTransition(standing, crouch, PlayerBody.CrouchParameter, AnimatorConditionMode.If).duration = 0.25f;
            var toIdle = AddTransition(crouch, idle, PlayerBody.CrouchParameter, AnimatorConditionMode.IfNot);
            AddConditionIfMissing(toIdle, PlayerBody.MovingParameter, AnimatorConditionMode.IfNot);
            toIdle.duration = 0.2f;
            var toMove = AddTransition(crouch, move, PlayerBody.CrouchParameter, AnimatorConditionMode.IfNot);
            AddConditionIfMissing(toMove, PlayerBody.MovingParameter, AnimatorConditionMode.If);
            toMove.duration = 0.2f;
            AddTransition(crouch, roll, Roll, AnimatorConditionMode.If);
            crouch.transitions = crouch.transitions.OrderByDescending(transition => transition.destinationState == roll).ToArray();

            var actions = controller.layers.First(layer => layer.name == PlayerBody.ActionLayer).stateMachine;
            var standingHold = actions.states.First(child => child.state.name == PlayerBody.HoldState).state;
            var crouchHold = SetMotion(actions, PlayerBody.CrouchHoldState, hold, new Vector3(300, 240));
            AddTransition(standingHold, crouchHold, PlayerBody.CrouchParameter, AnimatorConditionMode.If).duration = 0.25f;
            AddTransition(crouchHold, standingHold, PlayerBody.CrouchParameter, AnimatorConditionMode.IfNot).duration = 0.2f;
            EditorUtility.SetDirty(controller);
        }

        // Farming: full-body in-place actions (Plant Tree, Watering, Pull Plant) on Locomotion. Triggered from Idle or Move,
        // return to Idle/Move when finished, and can be cancelled early via CancelFarmAction.
        private static void AddFarmingStates(AnimatorController controller)
        {
            AddParameterIfMissing(controller, PlayerBody.PlantTreeParameter, AnimatorControllerParameterType.Trigger);
            AddParameterIfMissing(controller, PlayerBody.WateringParameter, AnimatorControllerParameterType.Trigger);
            AddParameterIfMissing(controller, PlayerBody.PullPlantParameter, AnimatorControllerParameterType.Trigger);
            AddParameterIfMissing(controller, PlayerBody.CancelFarmActionParameter, AnimatorControllerParameterType.Trigger);

            var locomotion = controller.layers.First(layer => layer.name == PlayerBody.LocomotionLayer).stateMachine;
            var idle = locomotion.states.First(child => child.state.name == PlayerBody.IdleState).state;
            var move = locomotion.states.First(child => child.state.name == PlayerBody.MoveState).state;

            var specs = new[]
            {
                (stateName: PlayerBody.PlantTreeState, trigger: PlayerBody.PlantTreeParameter, clip: PlantTreeClip, pos: new Vector3(580, 360)),
                (stateName: PlayerBody.WateringState, trigger: PlayerBody.WateringParameter, clip: WateringClip, pos: new Vector3(580, 440)),
                (stateName: PlayerBody.PullPlantState, trigger: PlayerBody.PullPlantParameter, clip: PullPlantClip, pos: new Vector3(580, 520)),
            };

            foreach (var (stateName, trigger, clip, pos) in specs)
            {
                AnimatorState farmState = SetMotion(locomotion, stateName, clip, pos);
                foreach (var from in new[] { idle, move })
                {
                    var enter = AddTransition(from, farmState, trigger, AnimatorConditionMode.If);
                    enter.duration = 0.12f;
                }
                AddTransition(farmState, move, PlayerBody.MovingParameter, AnimatorConditionMode.If, waitForClip: true);
                AddTransition(farmState, idle, PlayerBody.MovingParameter, AnimatorConditionMode.IfNot, waitForClip: true);
                AddCancelTransition(farmState, idle, PlayerBody.CancelFarmActionParameter);
            }
            EditorUtility.SetDirty(controller);
        }

        private static void AddCancelTransition(AnimatorState from, AnimatorState to, string trigger)
        {
            if (from.transitions.Any(t => t.destinationState == to && !t.hasExitTime
                    && t.conditions.Any(c => c.parameter == trigger)))
                return;
            var cancel = from.AddTransition(to);
            cancel.AddCondition(AnimatorConditionMode.If, 0, trigger);
            cancel.hasExitTime = false;
            cancel.hasFixedDuration = true;
            cancel.duration = 0.1f;
        }

        // Idle Crouching in the middle, the crouch walks at their ground velocities. Kept in the controller asset and emptied,
        // not replaced, when the setup runs again.
        private static BlendTree CrouchMoveTree(AnimatorController controller)
        {
            var tree = AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>().FirstOrDefault(t => t.name == CrouchTree);
            if (tree == null)
            {
                tree = new BlendTree { name = CrouchTree, hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(tree, controller);
            }
            tree.children = new ChildMotion[0];
            tree.blendType = BlendTreeType.FreeformDirectional2D;
            tree.blendParameter = PlayerBody.MoveXParameter;
            tree.blendParameterY = PlayerBody.MoveZParameter;
            tree.AddChild(Clip(CrouchIdleClip), Vector2.zero);
            tree.AddChild(Clip(CrouchLeftClip), CrouchLeftVelocity);
            tree.AddChild(Clip(CrouchRightClip), CrouchRightVelocity);
            EditorUtility.SetDirty(tree);
            return tree;
        }

        private static void AddConditionIfMissing(AnimatorStateTransition transition, string parameter, AnimatorConditionMode mode)
        {
            if (!transition.conditions.Any(condition => condition.parameter == parameter))
                transition.AddCondition(mode, 0, parameter);
        }

        private static void AddParameterIfMissing(AnimatorController controller, string name, AnimatorControllerParameterType type)
        {
            if (!controller.parameters.Any(parameter => parameter.name == name))
                controller.AddParameter(name, type);
        }

        private static AnimatorState SetMotion(AnimatorStateMachine machine, string name, string file, Vector3 position) =>
            SetMotion(machine, name, Clip(file), position);

        private static AnimatorState SetMotion(AnimatorStateMachine machine, string name, Motion motion, Vector3 position)
        {
            var state = machine.states.FirstOrDefault(child => child.state.name == name).state;
            if (state == null)
            {
                state = machine.AddState(name, position);
                state.writeDefaultValues = false;
            }
            state.motion = motion;
            return state;
        }

        private static AnimatorStateTransition AddTransition(AnimatorState from, AnimatorState to, string parameter, AnimatorConditionMode condition,
            bool waitForClip = false)
        {
            var transition = from.transitions.FirstOrDefault(existing => existing.destinationState == to);
            if (transition != null)
                return transition;
            transition = from.AddTransition(to);
            transition.AddCondition(condition, 0, parameter);
            transition.hasExitTime = waitForClip;
            transition.exitTime = 0.95f;
            transition.hasFixedDuration = true;
            transition.duration = 0.1f;
            return transition;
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
