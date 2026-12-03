using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine.Serialization;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// What the <see cref="Player"/> looks like: the <see cref="characterPrefab"/> model and its Animator (or a capsule), its
    /// lamp and the foliage push around it. The player builds it with <see cref="Build"/> and feeds it the body's motion and
    /// actions each frame.
    /// <para>
    /// The model's Animator owns its animation: the code only sets parameters. The Locomotion layer is a 2D blend tree on
    /// the body's ground velocity (<c>MoveX</c>, <c>MoveZ</c>, played faster by <c>MoveScale</c>); the Actions layer
    /// (upper body) plays Fire and Reload over it on their triggers and otherwise passes the locomotion through. See
    /// MainCharacterSetup, which builds the controller from these names.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerBody : MonoBehaviour, IPlayerCommandHandler
    {
        /// <summary>Animator parameters the character model is driven by (see MainCharacterSetup).</summary>
        public const string MoveXParameter = "MoveX", MoveZParameter = "MoveZ", MoveScaleParameter = "MoveScale",
            FireParameter = "Fire", ReloadParameter = "Reload", ReloadSpeedParameter = "ReloadSpeed";
        /// <summary>Layers of the controller: movement below, the upper body's actions over it.</summary>
        public const string LocomotionLayer = "Locomotion", ActionLayer = "Actions";
        /// <summary>States of the Actions layer.</summary>
        public const string EmptyState = "Empty", FireState = "Fire", ReloadState = "Reload";
        /// <summary>The reload clip; its length sets how fast it plays to fit the gun's reload time.</summary>
        public const string ReloadClip = "Reloading";
        private static readonly int MoveXId = Animator.StringToHash(MoveXParameter), MoveZId = Animator.StringToHash(MoveZParameter),
            MoveScaleId = Animator.StringToHash(MoveScaleParameter), FireId = Animator.StringToHash(FireParameter),
            ReloadId = Animator.StringToHash(ReloadParameter), ReloadSpeedId = Animator.StringToHash(ReloadSpeedParameter);
        // Ground speed of the fastest locomotion clips: faster than this, the animation plays faster too.
        private const float ClipRunSpeed = 4.4f;

        [Header("Character")]
        [Tooltip("Model of the character body (MainCharacter.prefab). Its Animator, if any, gets the MoveX/MoveZ/MoveScale "
            + "floats and the Fire trigger. Empty: a capsule.")]
        [SerializeField] private GameObject characterPrefab;
        [Header("Foliage push (plants lean away from the body)")]
        [SerializeField, FormerlySerializedAs("characterPushRadius"), Min(0.05f)] private float pushRadius = 0.5f;
        [SerializeField, FormerlySerializedAs("characterPushStrength"), Min(0)] private float pushStrength = 1f;
        [SerializeField, Min(0)] private float pushRecovery = 0.2f;
        [Header("Lamp (L toggles)")]
        [SerializeField] private bool lightsOn = true;

        private Transform visual;
        // The character model's Animator (null for the capsule) and what drives it.
        private Animator animator;
        private bool animatorHasMove, animatorHasFire, animatorHasReload;
        private float reloadClipLength;
        private Vector3 lastPosition;
        private readonly List<Light> lamps = new List<Light>();
        private readonly List<Material> materials = new List<Material>();

        /// <summary>The character model's Animator, when the character body is a model that has one.</summary>
        public Animator Animator => animator;
        /// <summary>True when the character is the prefab model (it holds its rifle at the shoulder).</summary>
        public bool HasModel => animator != null;
        public Transform Visual => visual;
        public bool LightsOn => lightsOn;
        /// <summary>The character model (null: a capsule). Editor code sets it through the serialized field.</summary>
        public GameObject CharacterPrefab => characterPrefab;
        public float PushRadius => pushRadius;
        public float PushStrength => pushStrength;

        public void Handle(in PlayerCommands commands, Ray? cursorRay)
        {
            if (commands.toggleLights)
                SetLights(!lightsOn);
        }

        /// <summary>Builds the body's look (again, replacing the old one).</summary>
        public void Build()
        {
            if (visual != null)
                Destroy(visual.gameObject);
            lamps.Clear();
            visual = new GameObject("Character").transform;
            visual.SetParent(transform, false);
            var push = visual.gameObject.AddComponent<FoliageInteractor>();
            push.Radius = pushRadius;
            push.Strength = pushStrength;
            push.Recovery = pushRecovery;
            animator = null;
            if (characterPrefab != null)
                BuildCharacterModel();
            else
            {
                Material coat = Surface(new Color(0.85f, 0.42f, 0.12f)), dark = Surface(new Color(0.12f, 0.13f, 0.15f));
                Part(PrimitiveType.Capsule, visual, new Vector3(0, 0.9f, 0), new Vector3(0.6f, 0.9f, 0.6f), coat);
                Part(PrimitiveType.Cube, visual, new Vector3(0, 1.5f, 0.24f), new Vector3(0.36f, 0.14f, 0.16f), dark);
            }
            AddLamp(LightType.Point, new Vector3(0.25f, 1.2f, 0.2f), Vector3.zero, 1.4f, 6);
        }

        public void SetLights(bool on)
        {
            lightsOn = on;
            foreach (var lamp in lamps)
                if (lamp != null) lamp.enabled = on;
        }

        /// <summary>The body teleported (reset): no locomotion across the jump.</summary>
        public void Teleported() => lastPosition = transform.position;

        /// <summary>A shot: the character's upper body plays the firing clip (again from the start on every shot).</summary>
        public void Fired()
        {
            if (animator != null && animatorHasFire)
                animator.SetTrigger(FireId);
        }

        /// <summary>A reload of <paramref name="seconds"/>: the upper body plays the reload clip, sped up or slowed to fit.</summary>
        public void Reloading(float seconds)
        {
            if (animator == null || !animatorHasReload)
                return;
            if (reloadClipLength > 0)
                animator.SetFloat(ReloadSpeedId, reloadClipLength / Mathf.Max(0.05f, seconds));
            animator.ResetTrigger(FireId);
            animator.SetTrigger(ReloadId);
        }

        /// <summary>
        /// Locomotion follows the body's real ground velocity in its own frame (<paramref name="heading"/>; strafing and
        /// backpedalling included).
        /// </summary>
        public void Animate(float heading, float dt)
        {
            Vector3 position = transform.position;
            Vector3 velocity = dt > 0 ? (position - lastPosition) / dt : Vector3.zero;
            lastPosition = position;
            if (animator == null || !animator.isActiveAndEnabled)
                return;
            velocity.y = 0;
            if (velocity.sqrMagnitude > 30 * 30)
                velocity = Vector3.zero; // a reset jumped the body
            if (animatorHasMove)
            {
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0, heading, 0)) * velocity;
                animator.SetFloat(MoveXId, local.x, 0.08f, dt);
                animator.SetFloat(MoveZId, local.z, 0.08f, dt);
                animator.SetFloat(MoveScaleId, Mathf.Max(1, velocity.magnitude / ClipRunSpeed), 0.2f, dt);
            }
        }

        // The character prefab stands at the body's feet facing its heading. Its colliders go (clicks and rounds must pass),
        // and its Animator is driven from the body's movement and shots.
        private void BuildCharacterModel()
        {
            GameObject model = Instantiate(characterPrefab, visual, false);
            model.name = characterPrefab.name;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                Destroy(collider);
            }
            animator = model.GetComponentInChildren<Animator>();
            if (animator == null)
                return;
            animator.applyRootMotion = false; // the grid moves the body, not the clips
            animatorHasMove = animatorHasFire = animatorHasReload = false;
            foreach (var parameter in animator.parameters)
            {
                if (parameter.nameHash == MoveXId) animatorHasMove = true;
                if (parameter.nameHash == FireId) animatorHasFire = true;
                if (parameter.nameHash == ReloadId) animatorHasReload = true;
            }
            reloadClipLength = 0;
            if (animator.runtimeAnimatorController != null)
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name == ReloadClip)
                        reloadClipLength = clip.length;
            lastPosition = transform.position;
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

        private void AddLamp(LightType type, Vector3 position, Vector3 euler, float intensity, float range)
        {
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(visual, false);
            lamp.transform.localPosition = position;
            lamp.transform.localRotation = Quaternion.Euler(euler);
            lamp.type = type;
            lamp.color = new Color(1f, 0.88f, 0.7f);
            lamp.intensity = intensity;
            lamp.range = range;
            lamp.spotAngle = 65;
            lamp.shadows = LightShadows.None;
            lamp.enabled = lightsOn;
            lamps.Add(lamp);
        }

        private void OnDestroy()
        {
            foreach (var material in materials)
                if (material != null) Destroy(material);
        }
    }
}
