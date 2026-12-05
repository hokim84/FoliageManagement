using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine.Serialization;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// What the <see cref="Player"/> looks like: the <see cref="characterPrefab"/> model and its Animator (or a capsule), the
    /// gun model in its hands (<see cref="Hold"/>) and the foliage push around it. The player builds it with <see cref="Build"/>
    /// and feeds it the body's intended motion and actions each frame.
    /// <para>
    /// The model's Animator owns its animation: the code only sets parameters. The Locomotion layer stands in Idle, or
    /// while <c>Moving</c> plays Move, a 2D blend tree on the body's intended ground velocity (<c>MoveX</c>, <c>MoveZ</c>,
    /// played faster by <c>MoveScale</c> past the run clips' speed); the Actions layer (upper body) plays Fire and Reload
    /// over it on their triggers, and between them Hold, the idle's upper body. See MainCharacterSetup, which builds the
    /// controller from these names.
    /// </para>
    /// <para>
    /// On a humanoid model, <see cref="ArmAim"/> aligns the hands to the aim after animation, gripping the held gun.
    /// </para>
    /// <para>
    /// The body also decides where the ground steps come from (<see cref="Stride"/>): with the model's Apply Root Motion on,
    /// the walking clips move the body (<see cref="RootMotionStride"/>); otherwise, and for the capsule, the code does
    /// (<see cref="ScriptedStride"/>). Crouched behind cover (<see cref="Crouch"/>) the crouch walks' root motion moves it.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerBody : MonoBehaviour
    {
        /// <summary>Animator parameters the character model is driven by (see MainCharacterSetup).</summary>
        public const string MovingParameter = "Moving", MoveXParameter = "MoveX", MoveZParameter = "MoveZ",
            MoveScaleParameter = "MoveScale", FireParameter = "Fire", ReloadParameter = "Reload", ReloadSpeedParameter = "ReloadSpeed",
            CrouchParameter = "Crouch";
        /// <summary>Layers of the controller: movement below, the upper body's actions over it.</summary>
        public const string LocomotionLayer = "Locomotion", ActionLayer = "Actions";
        /// <summary>States of the Locomotion layer.</summary>
        public const string IdleState = "Idle", MoveState = "Move", CrouchState = "Crouch";
        /// <summary>States of the Actions layer.</summary>
        public const string HoldState = "Hold", FireState = "Fire", ReloadState = "Reload", CrouchHoldState = "CrouchHold";
        /// <summary>The reload clip; its length sets how fast it plays to fit the gun's reload time.</summary>
        public const string ReloadClip = "Reloading";
        private static readonly int MovingId = Animator.StringToHash(MovingParameter), MoveXId = Animator.StringToHash(MoveXParameter),
            MoveZId = Animator.StringToHash(MoveZParameter), MoveScaleId = Animator.StringToHash(MoveScaleParameter),
            FireId = Animator.StringToHash(FireParameter), ReloadId = Animator.StringToHash(ReloadParameter),
            ReloadSpeedId = Animator.StringToHash(ReloadSpeedParameter), CrouchId = Animator.StringToHash(CrouchParameter);
        // Below this intended speed (m/s) the legs stand in Idle.
        private const float MovingSpeed = 0.05f;
        // Ground speed of the fastest locomotion clips (run 4.13 m/s, back and side runs 4.61): faster than this, the
        // animation, and so its root motion, plays faster too.
        private const float ClipRunSpeed = 4.4f;

        [Header("Character")]
        [Tooltip("Character model prefab or its child instance on this player. Its Animator gets the MoveX/MoveZ/MoveScale "
            + "floats and the Fire trigger. Empty: a capsule.")]
        [SerializeField] private GameObject characterPrefab;
        [SerializeField, Range(0, 1)]
        [Tooltip("How strongly both arms follow the aim. Zero plays the animated arm pose. Humanoid models only.")]
        private float armAimWeight = 1;
        [Header("Foliage push (plants lean away from the body)")]
        [SerializeField, Min(0.05f)] private float pushRadius = 0.5f;
        [SerializeField, Min(0)] private float pushStrength = 1f;
        [SerializeField, Min(0)] private float pushRecovery = 0.2f;
        private Transform visual;
        // The character model's Animator (null for the capsule) and what drives it.
        private Animator animator;
        private bool animatorHasMove, animatorHasMoving, animatorHasFire, animatorHasReload, animatorHasCrouch;
        private float reloadClipLength;
        private bool crouched;
        // The Actions layer rests at the controller's weight (0: the locomotion's upper body shows) and is raised to full
        // while a reload plays, fading in and out over ActionFade seconds.
        private const float ActionFade = 0.15f;
        private int actionLayer = -1;
        private float actionRestWeight, reloadRemaining;
        private ArmAim armAim;
        private HeldGun held;
        private readonly List<Material> materials = new List<Material>();

        /// <summary>The character model's Animator, when the character body is a model that has one.</summary>
        public Animator Animator => animator;
        /// <summary>True when the character is the prefab model (it holds its rifle at the shoulder).</summary>
        public bool HasModel => animator != null;
        public Transform Visual => visual;
        /// <summary>Where the body's ground steps come from: the clips' root motion or the code (null before <see cref="Build"/>).</summary>
        public IStride Stride { get; private set; }
        /// <summary>True while the body crouches (behind cover).</summary>
        public bool Crouched => crouched;
        /// <summary>The character model (null: a capsule). Editor code sets it through the serialized field.</summary>
        public GameObject CharacterPrefab => characterPrefab;
        public float PushRadius => pushRadius;
        public float PushStrength => pushStrength;
        /// <summary>How strongly both arms follow the aim (0..1).</summary>
        public float ArmAimWeight
        {
            get => armAimWeight;
            set => armAimWeight = Mathf.Clamp01(value);
        }

        /// <summary>
        /// Builds the body's look (again, replacing the old one) and its <see cref="Stride"/>, whose steps go to
        /// <paramref name="traveler"/>.
        /// </summary>
        public void Build(IGroundTraveler traveler)
        {
            // A model nested in the player keeps its instance references (the gun is loaded separately, see Hold).
            bool useChildModel = characterPrefab != null && characterPrefab.transform.IsChildOf(transform);
            if (visual != null)
            {
                if (useChildModel && characterPrefab.transform.IsChildOf(visual))
                    characterPrefab.transform.SetParent(transform, false);
                visual.gameObject.SetActive(false);
                Destroy(visual.gameObject);
            }
            visual = new GameObject("Character").transform;
            visual.SetParent(transform, false);
            var push = visual.gameObject.AddComponent<FoliageInteractor>();
            push.Radius = pushRadius;
            push.Strength = pushStrength;
            push.Recovery = pushRecovery;
            animator = null;
            armAim = null;
            held = null; // went with the old visual
            Stride = new ScriptedStride(traveler);
            crouched = false;
            actionLayer = -1;
            reloadRemaining = 0;
            if (characterPrefab != null)
                BuildCharacterModel(traveler, useChildModel);
            else
            {
                Material coat = Surface(new Color(0.85f, 0.42f, 0.12f)), dark = Surface(new Color(0.12f, 0.13f, 0.15f));
                Part(PrimitiveType.Capsule, visual, new Vector3(0, 0.9f, 0), new Vector3(0.6f, 0.9f, 0.6f), coat);
                Part(PrimitiveType.Cube, visual, new Vector3(0, 1.5f, 0.24f), new Vector3(0.36f, 0.14f, 0.16f), dark);
            }
        }

        /// <summary>
        /// Loads <paramref name="weapon"/> (a weapon prefab) into the model's hands, in place of the gun held before; returns
        /// the instance. Only a humanoid model with arm aim holds one: null for the capsule, and for no prefab.
        /// </summary>
        internal HeldGun Hold(HeldGun weapon)
        {
            if (held != null)
            {
                held.gameObject.SetActive(false);
                Destroy(held.gameObject);
            }
            held = null;
            armAim?.Hold(null);
            if (weapon == null || armAim == null)
                return null;
            held = Instantiate(weapon);
            held.name = weapon.name;
            RemoveColliders(held.gameObject);
            armAim.Hold(held);
            return held;
        }

        /// <summary>The body teleported (reset): the legs stop at once instead of easing out (and, with root motion, walking on).</summary>
        public void Teleported()
        {
            armAim?.ResetAim();
            if (animator == null || !animatorHasMove)
                return;
            animator.SetFloat(MoveXId, 0);
            animator.SetFloat(MoveZId, 0);
            if (animatorHasMoving)
                animator.SetBool(MovingId, false);
        }

        /// <summary>
        /// A successful shot restarts the firing pose, unless a reload has begun: the last round starts the reload before
        /// the shot is reported, and a Fire trigger then would cut the reload clip off (Any State → Fire).
        /// </summary>
        public void Fired()
        {
            if (animator != null && animatorHasFire && FireRestartsPose(reloadRemaining))
                animator.SetTrigger(FireId);
        }

        /// <summary>A shot restarts the firing pose only while no reload is playing (<paramref name="reloadRemaining"/> seconds left).</summary>
        internal static bool FireRestartsPose(float reloadRemaining) => reloadRemaining <= 0;

        /// <summary>A reload of <paramref name="seconds"/>: the upper body plays the reload clip, sped up or slowed to fit.</summary>
        public void Reloading(float seconds)
        {
            if (animator == null || !animatorHasReload)
                return;
            if (reloadClipLength > 0)
                animator.SetFloat(ReloadSpeedId, reloadClipLength / Mathf.Max(0.05f, seconds));
            animator.ResetTrigger(FireId);
            animator.SetTrigger(ReloadId);
            reloadRemaining = seconds;
        }

        /// <summary>
        /// Locomotion follows the body's intended ground velocity (m/s, world) in its own frame (<paramref name="heading"/>;
        /// strafing and backpedalling included). Intended, not measured: with root motion the clips make the movement, so
        /// a measured velocity would never start them.
        /// </summary>
        public void Animate(Vector3 intendedVelocity, float heading, float dt)
        {
            WeighActions(dt);
            if (animator == null || !animator.isActiveAndEnabled || !animatorHasMove)
                return;
            var velocity = new Vector3(intendedVelocity.x, 0, intendedVelocity.z);
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(0, heading, 0)) * velocity;
            if (animatorHasMoving)
                animator.SetBool(MovingId, velocity.magnitude > MovingSpeed);
            animator.SetFloat(MoveXId, local.x, 0.08f, dt);
            animator.SetFloat(MoveZId, local.z, 0.08f, dt);
            animator.SetFloat(MoveScaleId, Mathf.Max(1, velocity.magnitude / ClipRunSpeed), 0.2f, dt);
        }

        /// <summary>
        /// Crouches the body behind cover (or stands it up): the Animator gets <c>Crouch</c>, and its crouch tree plays still or
        /// walking sideways on <c>MoveX</c> (the body faces the wall).
        /// </summary>
        public void Crouch(bool crouch)
        {
            if (crouch == crouched)
                return;
            crouched = crouch;
            if (animator != null && animatorHasCrouch)
                animator.SetBool(CrouchId, crouch);
        }

        /// <summary>Hands to the aim while firing, and while <paramref name="raised"/> (up over cover, about to fire).</summary>
        // The Actions layer shows while a reload plays (it would not at its rest weight 0), and fades back as it ends.
        private void WeighActions(float dt)
        {
            if (animator == null || actionLayer < 0)
                return;
            reloadRemaining = Mathf.Max(0, reloadRemaining - dt);
            float target = ActionTargetWeight(reloadRemaining, actionRestWeight);
            float weight = Mathf.MoveTowards(animator.GetLayerWeight(actionLayer), target, dt / ActionFade);
            animator.SetLayerWeight(actionLayer, weight);
        }

        /// <summary>Full while more than the fade-out of a reload is left, else the layer's rest weight.</summary>
        internal static float ActionTargetWeight(float reloadRemaining, float restWeight) =>
            reloadRemaining > ActionFade ? 1 : restWeight;

        internal void AimArms(Vector3? direction, bool reloading, bool raised = false) =>
            armAim?.SetAim(direction, armAimWeight, reloading, raised);

        // The character prefab stands at the body's feet facing its heading. Its colliders go (clicks and rounds must pass),
        // and its Animator is driven from the body's intended movement and shots. With the Animator's Apply Root Motion on
        // (and a locomotion tree to make it), the clips' root motion moves the body.
        private void BuildCharacterModel(IGroundTraveler traveler, bool useChildModel)
        {
            GameObject model = useChildModel ? characterPrefab : Instantiate(characterPrefab, visual, false);
            if (useChildModel)
                model.transform.SetParent(visual, false);
            model.name = characterPrefab.name;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            RemoveColliders(model);
            animator = model.GetComponentInChildren<Animator>();
            if (animator == null)
                return;
            animatorHasMove = animatorHasMoving = animatorHasFire = animatorHasReload = animatorHasCrouch = false;
            foreach (var parameter in animator.parameters)
            {
                if (parameter.nameHash == MoveXId) animatorHasMove = true;
                if (parameter.nameHash == MovingId) animatorHasMoving = true;
                if (parameter.nameHash == FireId) animatorHasFire = true;
                if (parameter.nameHash == ReloadId) animatorHasReload = true;
                if (parameter.nameHash == CrouchId) animatorHasCrouch = true;
            }
            // Before the stride: binding samples Hold once, before root motion can move the player.
            armAim = ArmAim.Bind(animator);
            actionLayer = animator.GetLayerIndex(ActionLayer);
            actionRestWeight = actionLayer >= 0 ? animator.GetLayerWeight(actionLayer) : 0;
            reloadClipLength = 0;
            if (animator.runtimeAnimatorController != null)
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name == ReloadClip)
                        reloadClipLength = clip.length;
            // The one place the kind of stride is chosen; everything after only talks to IStride.
            if (animator.applyRootMotion && animatorHasMove)
            {
                var rootMotion = animator.GetComponent<RootMotionStride>();
                if (rootMotion == null)
                    rootMotion = animator.gameObject.AddComponent<RootMotionStride>();
                rootMotion.Bind(traveler);
                Stride = rootMotion;
            }
        }

        private static void RemoveColliders(GameObject root)
        {
            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                Destroy(collider);
            }
        }

        private Material Surface(Color color)
        {
            Material source = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
            var material = source != null ? new Material(source) : new Material(Shader.Find("Standard"));
            material.color = color;
            material.hideFlags = HideFlags.DontSave;
            materials.Add(material);
            return material;
        }

        private static void Part(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            var collider = part.GetComponent<Collider>();
            collider.enabled = false; // clicks must reach the ground, not the body
            Destroy(collider);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private void OnDestroy()
        {
            foreach (var material in materials)
                if (material != null) Destroy(material);
        }
    }
}
