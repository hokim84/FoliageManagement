using UnityEngine;
using UnityEngine.InputSystem;

namespace PWTA.Game
{
    /// <summary>What the player does to the camera in one frame.</summary>
    public struct CameraControls
    {
        /// <summary>Mouse movement while orbiting (pixels); zero when not orbiting.</summary>
        public Vector2 Orbit;
        /// <summary>Wheel steps: positive zooms in.</summary>
        public float Zoom;
        /// <summary>Cursor as -1..1 from the screen centre; null keeps the look-ahead where it is (orbiting, no mouse).</summary>
        public Vector2? Cursor;
    }

    /// <summary>
    /// Third-person orbit camera for <see cref="Player"/>: right drag orbits, the wheel zooms, the view leans towards the
    /// cursor while the player stays in the middle of the screen, pulled further it tilts to look ahead, and close up it
    /// tilts towards the horizon (<see cref="CameraFraming"/>). It stays above the ground. Shots shake it
    /// (<see cref="Shake"/>, <see cref="CameraShake"/>) on top of all that.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class GameCamera : MonoBehaviour, ICameraShake
    {
        private const float MinPitch = -10, MaxPitch = 85;

        [SerializeField] private Transform target;
        [SerializeField, Range(MinPitch, MaxPitch)] private float pitch = 24;
        [SerializeField] private float yaw;
        [SerializeField, Min(1)] private float distance = 11;
        [SerializeField] private Vector2 distanceRange = new Vector2(3, 60);
        [SerializeField, Min(0)] private float orbitSensitivity = 0.18f;
        [SerializeField, Min(0)] private float followSharpness = 10;
        [SerializeField] private float targetHeight = 1.4f;
        [SerializeField] private CameraFraming framing = new CameraFraming();
        [SerializeField, Min(0), Tooltip("The camera keeps at least this far above the ground.")]
        private float groundClearance = 0.6f;
        [SerializeField, Tooltip("How far shots can shake the view and how fast the shake wears off.")]
        private CameraShakeTuning shakeTuning = CameraShakeTuning.Default;

        // Body point kept inside the screen limit, as a share of the target height.
        private const float SubjectHeight = 0.6f;

        private Vector3 focus;
        private Vector3 shift;
        private Vector2 cursor;
        private float ahead;
        private float viewPitch;
        private WorldGround ground;
        private CameraShake shaking;

        /// <summary>Compass yaw of the view; movement input is relative to it.</summary>
        public float Yaw => yaw;
        /// <summary>The orbit's pitch, as dragged; the view may tilt lower (<see cref="ViewPitch"/>).</summary>
        public float Pitch => pitch;
        public float Distance => distance;
        /// <summary>The pitch shown now, after the close-up tilt and looking ahead.</summary>
        public float ViewPitch => viewPitch;
        /// <summary>How far (0..1) the view has tilted to look ahead because the cursor pulled past the screen limit.</summary>
        public float Ahead => ahead;
        /// <summary>How far the view has slid from the player (cursor look-ahead and close-up lead).</summary>
        public Vector3 Shift => shift;
        /// <summary>How shaken the view is now (0..1).</summary>
        public float ShakeTrauma => shaking?.Trauma ?? 0;
        /// <summary>The shake now (made on the first shot).</summary>
        public CameraShake Shaking => shaking;
        /// <summary>What it orbits (set by <see cref="Follow"/>).</summary>
        public Transform Target => target;
        public Camera Camera => GetComponent<Camera>();

        private float Closeness => framing.Closeness(distance, distanceRange.x);

        /// <summary>
        /// The main camera (made when the scene has none) orbiting <paramref name="followed"/>, looking along
        /// <paramref name="startYaw"/>, kept above <paramref name="worldGround"/> when given, with URP post-processing on
        /// so the map's volume (tonemapping, colour) and the Game World's (bloom on emissive rounds and sparks) show in play.
        /// </summary>
        public static GameCamera Follow(Transform followed, float startYaw, WorldGround worldGround = null)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Game Camera") { tag = "MainCamera" };
                camera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
                camera.farClipPlane = 1500;
            }
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)
                UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera).renderPostProcessing = true;
            var view = camera.GetComponent<GameCamera>();
            if (view == null)
                view = camera.gameObject.AddComponent<GameCamera>();
            view.Attach(followed, startYaw, worldGround);
            return view;
        }

        /// <summary>Orbits <paramref name="followed"/> from compass <paramref name="startYaw"/>, kept above <paramref name="worldGround"/> (none: no floor).</summary>
        public void Attach(Transform followed, float startYaw, WorldGround worldGround = null)
        {
            target = followed;
            yaw = startYaw;
            ground = worldGround;
            SnapToTarget();
        }

        /// <summary>Jumps to the target with no slide.</summary>
        public void SnapToTarget()
        {
            if (target == null)
                return;
            focus = target.position + Vector3.up * targetHeight;
            shift = Vector3.zero;
            ahead = 0;
            viewPitch = framing.Pitch(pitch, Closeness);
            Apply();
        }

        private void LateUpdate()
        {
            if (target != null)
                Step(ReadControls(), Time.unscaledDeltaTime);
        }

        private bool holdLook;

        public void Shake(float trauma, Vector3 kick) => (shaking ??= new CameraShake(shakeTuning, GetHashCode())).Add(trauma, kick);

        /// <summary>While true the cursor does not move the look-ahead: it stays where it is (an inventory window is open).</summary>
        public void HoldLook(bool hold) => holdLook = hold;

        private CameraControls ReadControls()
        {
            var controls = new CameraControls();
            var mouse = Mouse.current;
            if (mouse == null)
                return controls;
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                controls.Zoom = Mathf.Sign(scroll);
            if (mouse.rightButton.isPressed)
                controls.Orbit = mouse.delta.ReadValue();
            else if (Application.isFocused && !holdLook)
                controls.Cursor = CameraFraming.CursorFromScreen(mouse.position.ReadValue(), new Vector2(Screen.width, Screen.height));
            return controls;
        }

        /// <summary>
        /// One frame: orbit and zoom; slide towards the cursor as far as the player stays inside the screen limit; tilt to
        /// look ahead by as much as the cursor pulls past it; then ease everything.
        /// </summary>
        public void Step(CameraControls controls, float dt)
        {
            if (target == null)
                return;
            yaw += controls.Orbit.x * orbitSensitivity;
            pitch = Mathf.Clamp(pitch - controls.Orbit.y * orbitSensitivity, MinPitch, MaxPitch);
            if (Mathf.Abs(controls.Zoom) > 0.01f)
                distance = Mathf.Clamp(distance * Mathf.Pow(0.9f, controls.Zoom), distanceRange.x, distanceRange.y);
            if (controls.Cursor.HasValue)
                cursor = controls.Cursor.Value;

            Camera view = Camera;
            float fov = view.fieldOfView, aspect = view.aspect;
            Vector3 subject = target.position + Vector3.up * (targetHeight * SubjectHeight);
            Vector3 wantedFocus = target.position + Vector3.up * targetHeight;
            float closeness = Closeness;
            float orbitPitch = framing.Pitch(pitch, closeness);
            Vector3 lead = framing.Lead(yaw, closeness);

            // Past the point where the player reaches the screen limit, the cursor tilts the camera instead.
            float pull = framing.Pull(cursor);
            ahead = Mathf.Lerp(ahead, framing.Overflow(pull), 1 - Mathf.Exp(-framing.ForwardSharpness * dt));
            viewPitch = framing.AheadPitch(orbitPitch, ahead);

            Vector3 toLimit = framing.SlideToLimit(cursor, subject, wantedFocus + lead, viewPitch, yaw, distance, fov, aspect);
            Vector3 wantedShift = lead + toLimit * framing.SlideShare(pull);
            focus = Vector3.Lerp(focus, wantedFocus, 1 - Mathf.Exp(-followSharpness * dt));
            shift = Vector3.Lerp(shift, wantedShift, 1 - Mathf.Exp(-framing.ShiftSharpness * dt));
            // Never let the player out of the limit, even while the slide eases or the pitch changes.
            shift *= framing.AllowedShare(subject, focus, shift, viewPitch, yaw, distance, fov, aspect);
            shaking?.Tick(dt, Quaternion.Euler(viewPitch, yaw, 0));
            Apply();
        }

        private void Apply()
        {
            Vector3 lookAt = focus + shift;
            Quaternion rotation = Quaternion.Euler(viewPitch, yaw, 0);
            Vector3 position = lookAt - rotation * Vector3.forward * distance;
            if (ground != null)
            {
                float floor = ground.Height(position, float.NegativeInfinity) + groundClearance;
                if (position.y < floor)
                {
                    // Up a slope behind the player: rise above it and keep looking at the same point.
                    position.y = floor;
                    rotation = Quaternion.LookRotation(lookAt - position);
                }
            }
            if (shaking != null)
            {
                position += shaking.Offset;
                rotation *= Quaternion.Euler(shaking.Angles);
            }
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
