using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// What a killed <see cref="Monster"/> leaves where it fell: its broken body, holding loot the player takes
    /// (<see cref="ILootable"/>), marked by a ring on the ground (bright while the cursor is on it). It stands until it is
    /// emptied or its lifetime runs out (<see cref="Tick"/>); then <see cref="LootManager"/> lets it fall and the monster
    /// leaves until its spawn point brings it back. One per monster, added when the monster is made.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MonsterWreck : MonoBehaviour, ILootable
    {
        private const int MarkerPoints = 48;
        private const float MarkerLift = 0.06f;
        private static readonly Color MarkerIdle = new Color(1f, 0.78f, 0.38f, 0.45f);
        private static readonly Color MarkerHover = new Color(1f, 0.72f, 0.28f, 1f);

        private Monster owner;
        private Inventory contents;
        private LineRenderer marker;
        private float age;
        private bool standing, highlighted;

        public string Title => owner != null && owner.Definition != null ? $"{owner.Definition.name} 잔해" : "잔해";
        public Inventory Contents => contents;
        public Vector3 Center => owner != null ? owner.Center : transform.position;
        public bool Available => standing && this != null && isActiveAndEnabled;
        /// <summary>True from the monster's death until the wreck falls.</summary>
        public bool Standing => standing;
        /// <summary>Seconds since it fell.</summary>
        public float Age => age;
        public bool Highlighted => highlighted;
        internal Monster Owner => owner;

        internal void Bind(Monster monster) => owner = monster;

        /// <summary>The monster just died: an empty wreck of <paramref name="slots"/> slots, ringed with <paramref name="markerMaterial"/>.</summary>
        internal void Stand(int slots, Material markerMaterial)
        {
            if (contents == null || contents.Capacity != slots)
                contents = new Inventory(slots);
            else
                contents.Clear();
            age = 0;
            standing = true;
            highlighted = false;
            ShowMarker(markerMaterial);
        }

        /// <summary>Ages it by <paramref name="dt"/>; true once it should go (emptied, older than <paramref name="lifetime"/> when above 0, or no longer standing).</summary>
        internal bool Tick(float dt, float lifetime)
        {
            if (!standing)
                return true;
            age += dt;
            return contents.IsEmpty || (lifetime > 0 && age >= lifetime);
        }

        /// <summary>No longer a wreck: whatever is left goes with it.</summary>
        internal void Fall()
        {
            standing = false;
            highlighted = false;
            contents?.Clear();
            if (marker != null)
                marker.enabled = false;
        }

        public void SetHighlighted(bool on)
        {
            on &= standing;
            if (highlighted == on)
                return;
            highlighted = on;
            PaintMarker();
        }

        private void ShowMarker(Material material)
        {
            if (marker == null)
            {
                var ring = new GameObject("Wreck Marker");
                ring.transform.SetParent(transform, false);
                marker = ring.AddComponent<LineRenderer>();
                marker.useWorldSpace = false;
                marker.loop = true;
                marker.positionCount = MarkerPoints;
                marker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                marker.receiveShadows = false;
                marker.numCornerVertices = 2;
            }
            marker.sharedMaterial = material;
            marker.transform.localPosition = Vector3.up * MarkerLift;
            float radius = Radius();
            for (int i = 0; i < MarkerPoints; i++)
            {
                float angle = i * Mathf.PI * 2 / MarkerPoints;
                marker.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius));
            }
            marker.enabled = true;
            PaintMarker();
        }

        private void PaintMarker()
        {
            if (marker == null)
                return;
            Color color = highlighted ? MarkerHover : MarkerIdle;
            marker.startColor = marker.endColor = color;
            marker.widthMultiplier = highlighted ? 0.07f : 0.04f;
        }

        // A little wider than the body.
        private float Radius()
        {
            float extent = 0.4f;
            foreach (var part in GetComponentsInChildren<Collider>())
            {
                Vector3 size = part.bounds.extents;
                extent = Mathf.Max(extent, Mathf.Max(size.x, size.z));
            }
            return Mathf.Min(extent, 1.5f) + 0.25f;
        }
    }
}
