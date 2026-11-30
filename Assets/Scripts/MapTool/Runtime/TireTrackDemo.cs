using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class TireTrackDemo : MonoBehaviour
    {
        [SerializeField] private MapGroundSurface surface;
        [SerializeField] private Terrain terrain;
        [SerializeField] private Vector2[] waypoints;
        [SerializeField] private float speed = 5;

        private readonly Vector3[] previousContacts = new Vector3[2];
        private readonly float[] rollingDistances = new float[2];
        private readonly bool[] hadContact = new bool[2];
        private int nextPoint = 1;

        public void Configure(MapGroundSurface trackSurface, Terrain ground, Vector2[] route)
        {
            surface = trackSurface;
            terrain = ground;
            waypoints = route;
        }

        private void Update()
        {
            if (terrain == null || surface == null || waypoints == null || nextPoint >= waypoints.Length)
                return;

            var position = new Vector2(transform.position.x, transform.position.z);
            Vector2 direction = waypoints[nextPoint] - position;
            if (direction.sqrMagnitude < 0.0001f)
            {
                nextPoint++;
                return;
            }

            Quaternion heading = Quaternion.LookRotation(new Vector3(direction.x, 0, direction.y));
            transform.rotation = Quaternion.RotateTowards(transform.rotation, heading, 120 * Time.deltaTime);
            Vector2 next = Vector2.MoveTowards(position, waypoints[nextPoint], speed * Time.deltaTime);
            var world = new Vector3(next.x, 0, next.y);
            world.y = terrain.SampleHeight(world) + terrain.GetPosition().y;
            transform.position = world;

            var collider = terrain.GetComponent<TerrainCollider>();
            for (int wheel = 0; wheel < 2; wheel++)
            {
                float sideways = wheel == 0 ? -0.78f : 0.78f;
                Vector3 contact = transform.TransformPoint(new Vector3(sideways, 0, -0.8f));
                Vector3 rayOrigin = contact + Vector3.up * 0.6f;
                if (collider == null || !collider.Raycast(new Ray(rayOrigin, Vector3.down), out RaycastHit hit, 1.1f))
                {
                    hadContact[wheel] = false;
                    continue;
                }

                if (hadContact[wheel])
                {
                    surface.StampSegment(previousContacts[wheel], hit.point, 0.38f, 0.41f, rollingDistances[wheel]);
                    Vector3 delta = hit.point - previousContacts[wheel];
                    rollingDistances[wheel] += new Vector2(delta.x, delta.z).magnitude;
                }
                previousContacts[wheel] = hit.point;
                hadContact[wheel] = true;
            }
        }
    }
}
