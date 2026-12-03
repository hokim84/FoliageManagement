using UnityEngine;
using UnityEngine.InputSystem;

namespace PWTA.Game
{
    /// <summary>Third-person orbit camera for <see cref="Player"/>: right drag orbits, the wheel zooms.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class GameCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField, Range(-10, 85)] private float pitch = 24;
        [SerializeField] private float yaw;
        [SerializeField, Min(1)] private float distance = 11;
        [SerializeField] private Vector2 distanceRange = new Vector2(3, 60);
        [SerializeField, Min(0)] private float orbitSensitivity = 0.18f;
        [SerializeField, Min(0)] private float followSharpness = 10;
        [SerializeField] private float targetHeight = 1.4f;

        private Vector3 focus;

        /// <summary>Compass yaw of the view; movement input is relative to it.</summary>
        public float Yaw => yaw;
        /// <summary>What it orbits (set by <see cref="Follow"/>).</summary>
        public Transform Target => target;
        public Camera Camera => GetComponent<Camera>();

        /// <summary>
        /// The main camera (made when the scene has none) orbiting <paramref name="followed"/>, looking along
        /// <paramref name="startYaw"/>, with URP post-processing on so the map's volume (tonemapping, bloom on emissive
        /// rounds) shows in play.
        /// </summary>
        public static GameCamera Follow(Transform followed, float startYaw)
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
            view.target = followed;
            view.yaw = startYaw;
            view.SnapToTarget();
            return view;
        }

        public void SnapToTarget()
        {
            if (target == null)
                return;
            focus = target.position + Vector3.up * targetHeight;
            Apply();
        }

        private void LateUpdate()
        {
            if (target == null)
                return;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    yaw += delta.x * orbitSensitivity;
                    pitch = Mathf.Clamp(pitch - delta.y * orbitSensitivity, -10, 85);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                    distance = Mathf.Clamp(distance * Mathf.Pow(0.9f, Mathf.Sign(scroll)), distanceRange.x, distanceRange.y);
            }
            Vector3 wanted = target.position + Vector3.up * targetHeight;
            focus = Vector3.Lerp(focus, wanted, 1 - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime));
            Apply();
        }

        private void Apply()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
            transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
        }
    }
}
