using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// A test tool, not part of the game: starts a procedural grass shock wave at this object's position, from the
    /// inspector's Trigger button (edit mode and Play), on Play start, or every few seconds. Move the object to choose the
    /// spot. Needs no input settings.
    /// With a hold shorter than the repeat time every wave is new; with a hold longer than it, the tester acts like a gun
    /// firing without stopping (its waves carry on).
    /// </summary>
    [AddComponentMenu("Map Tool/Grass Shock Tester")]
    public sealed class GrassShockTester : MonoBehaviour
    {
        [SerializeField] private GrassShockSettings shock = GrassShockSettings.Default;
        [SerializeField, Tooltip("Start a wave as soon as Play starts.")]
        private bool triggerOnStart = true;
        [SerializeField, Min(0), Tooltip("Seconds between waves in Play (0: only on Start or the button).")]
        private float repeatEvery = 4;

        private float nextWave = float.PositiveInfinity;

        public GrassShockSettings Shock => shock;

        /// <summary>Starts a wave here, through this scene's foliage effects.</summary>
        [ContextMenu("Trigger Shock Wave")]
        public void Trigger()
        {
            FoliageEffects effects = FoliageEffects.For(this);
            if (effects == null)
                return;
            effects.GrassWaves.Trigger(transform.position, shock, this);
            nextWave = Time.time + repeatEvery;
        }

        private void Start()
        {
            if (triggerOnStart)
                Trigger();
            else if (repeatEvery > 0)
                nextWave = Time.time + repeatEvery;
        }

        private void Update()
        {
            if (repeatEvery > 0 && Time.time >= nextWave)
                Trigger();
        }

        private void OnDrawGizmosSelected()
        {
            // The max radius, where the wave has faded out, and the ring it holds down after one second.
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.9f);
            DrawCircle(transform.position, shock.MaxRadius);
            Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.6f);
            DrawCircle(transform.position, Mathf.Min(shock.Speed, shock.MaxRadius));
            DrawCircle(transform.position, Mathf.Max(0, Mathf.Min(shock.Speed, shock.MaxRadius) - shock.Width));
        }

        private static void DrawCircle(Vector3 center, float radius)
        {
            const int segments = 64;
            Vector3 previous = center + new Vector3(radius, 0, 0);
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2 / segments;
                Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
