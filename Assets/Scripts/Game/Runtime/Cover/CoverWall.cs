using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A low wall a body can crouch behind. Its outline and height come from its box collider (which also stops rounds and
    /// sight lines). A <c>MapNavActor</c> on the same object keeps it on the navigation grid. It joins the scene's world's
    /// <see cref="CoverManager"/> on Start (<see cref="Join"/> for tests) and leaves when destroyed.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CoverWall : MonoBehaviour, ICover
    {
        private BoxCollider box;
        private GameWorld world;

        /// <summary>The wall's outline on the ground and its top, from the box collider as it stands now.</summary>
        public CoverBox Box
        {
            get
            {
                if (box == null)
                    box = GetComponent<BoxCollider>();
                Vector3 scale = transform.lossyScale;
                Vector3 size = Vector3.Scale(box.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                Vector3 center = transform.TransformPoint(box.center);
                return new CoverBox(center, new Vector2(size.x, size.z) * 0.5f, transform.eulerAngles.y, center.y + size.y * 0.5f);
            }
        }

        public bool TryCover(Vector3 feet, float reach, out CoverSpot spot)
        {
            spot = default;
            if (!isActiveAndEnabled)
                return false;
            spot = Box.Nearest(feet);
            return spot.Distance <= reach;
        }

        /// <summary>Puts the wall in <paramref name="target"/>'s cover (leaving any other world's).</summary>
        public void Join(GameWorld target)
        {
            if (world == target)
                return;
            Leave();
            world = target;
            world?.Covers?.Add(this);
        }

        private void Leave()
        {
            if (world != null && world.Covers != null)
                world.Covers.Remove(this);
            world = null;
        }

        private void Start()
        {
            if (world == null)
                Join(GameWorld.Find());
        }

        private void OnDestroy() => Leave();
    }
}
