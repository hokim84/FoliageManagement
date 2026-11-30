using UnityEngine;
using UnityEngine.InputSystem;

namespace PWTA.MapTool
{
    /// <summary>Third-person orbit camera for <see cref="MapPlayTester"/>: right drag orbits, the wheel zooms.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class MapPlayTesterCamera : MonoBehaviour
    {
        public Transform target;
        [Range(-10, 85)] public float pitch = 24;
        public float yaw;
        [Min(1)] public float distance = 11;
        public Vector2 distanceRange = new Vector2(3, 60);
        [Min(0)] public float orbitSensitivity = 0.18f;
        [Min(0)] public float followSharpness = 10;
        public float targetHeight = 1.4f;

        private Vector3 focus;

        /// <summary>Compass yaw of the view; movement input is relative to it.</summary>
        public float Yaw => yaw;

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
