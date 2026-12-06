using UnityEngine;
using Random = UnityEngine.Random;

namespace PWTA.Game
{
    /// <summary>
    /// One dropped item. It moves itself through three motions: flying (thrown out, falling and bouncing), resting (bobbing
    /// on the ground) and pulled (flying to the collector whose magnet caught it). Each <see cref="Tick"/> says whether it
    /// stays, reached its collector, or ran out of time on the ground; the <see cref="ItemManager"/> counts and recycles it.
    /// </summary>
    public sealed class Item
    {
        /// <summary>What happened to an item in one tick.</summary>
        public enum Fate { Stays, Collected, Expired }

        /// <summary>An item this close to its collector's point is picked up.</summary>
        public const float CollectDistance = 0.45f;
        // Slower than this on the ground after a bounce, a flying item comes to rest.
        private const float RestSpeed = 0.8f;
        private const float BlinkSeconds = 3;

        // ---------- Motions (state objects: each moves the item and says which motion comes next) ----------

        private abstract class Motion
        {
            /// <summary>A magnet may catch the item, and its time on the ground runs out.</summary>
            public virtual bool Loose => true;
            public abstract Motion Step(Item item, float dt);
        }

        // Gravity and bounces; slow enough on the ground, it rests.
        private sealed class Flying : Motion
        {
            public override Motion Step(Item item, float dt)
            {
                item.velocity += Physics.gravity * dt;
                item.position += item.velocity * dt;
                item.view.Rotate(item.spinAxis, 540 * dt, Space.World);
                float ground = item.world.Ground.Height(item.position, item.floor) + item.half;
                if (item.position.y >= ground)
                    return this;
                item.position.y = ground;
                if (item.velocity.y < 0)
                    item.velocity = new Vector3(item.velocity.x * 0.5f, -item.velocity.y * 0.35f, item.velocity.z * 0.5f);
                if (item.velocity.magnitude >= RestSpeed)
                    return this;
                item.velocity = Vector3.zero;
                item.restHeight = ground;
                return Resting;
            }
        }

        // Hovers a little above the ground, bobbing and turning.
        private sealed class Restful : Motion
        {
            public override Motion Step(Item item, float dt)
            {
                item.position.y = item.restHeight + 0.08f + 0.05f * Mathf.Sin(item.age * 3 + item.phase);
                item.view.Rotate(Vector3.up, 90 * dt, Space.World);
                return this;
            }
        }

        // Straight at the collector, faster every tick. A collector that went away drops the item again.
        private sealed class Pulling : Motion
        {
            public override bool Loose => false;

            public override Motion Step(Item item, float dt)
            {
                ItemCollector collector = item.Collector;
                if (collector == null || !collector.Active || !collector.Accepts(item.Definition))
                {
                    item.Collector = null;
                    item.velocity = Vector3.zero;
                    return Thrown;
                }
                ItemSettings settings = item.world.ItemSettings;
                item.pullSpeed = Mathf.Min(settings.MagnetMaxSpeed, item.pullSpeed + settings.MagnetAcceleration * dt);
                Vector3 to = collector.Point - item.position;
                float distance = to.magnitude;
                float step = item.pullSpeed * dt;
                if (distance <= CollectDistance + step)
                {
                    item.position = collector.Point;
                    return Caught;
                }
                item.position += to / distance * step;
                item.view.Rotate(Vector3.up, 720 * dt, Space.World);
                return this;
            }
        }

        // At the collector: nothing more to do.
        private sealed class Done : Motion
        {
            public override bool Loose => false;
            public override Motion Step(Item item, float dt) => this;
        }

        // The motions hold no state of their own, so every item shares them.
        private static readonly Motion Thrown = new Flying(), Resting = new Restful(), Pulled = new Pulling(), Caught = new Done();

        // ---------- The item ----------

        private readonly GameWorld world;
        private readonly Transform view;
        private readonly MeshRenderer mesh;
        private Motion motion = Thrown;
        private Vector3 position, velocity, spinAxis;
        private float age, floor, restHeight, pullSpeed, half, phase;

        /// <summary>An item of <paramref name="shape"/> shown by <paramref name="itemView"/> (a primitive with a mesh renderer).</summary>
        public Item(GameWorld world, PrimitiveType shape, Transform itemView)
        {
            this.world = world;
            Shape = shape;
            view = itemView;
            mesh = itemView.GetComponent<MeshRenderer>();
        }

        public PrimitiveType Shape { get; }
        public ItemDefinition Definition { get; private set; }
        /// <summary>The collector pulling it in (null while it is loose).</summary>
        public ItemCollector Collector { get; private set; }
        public Vector3 Position => position;
        /// <summary>True while it flies to a collector.</summary>
        public bool IsPulled => motion == Pulled;

        /// <summary>
        /// Throws a <paramref name="kind"/> item out of <paramref name="center"/> with <paramref name="launch"/> velocity.
        /// <paramref name="floorY"/> is the ground height where the map has no grid or terrain.
        /// </summary>
        public void Launch(ItemDefinition kind, Material body, Vector3 center, Vector3 launch, float floorY)
        {
            Definition = kind;
            Collector = null;
            motion = Thrown;
            position = center;
            velocity = launch;
            spinAxis = Random.onUnitSphere;
            age = 0;
            floor = floorY;
            pullSpeed = 0;
            half = kind.Size * 0.5f;
            phase = Random.value * 10;
            float size = kind.Size;
            view.localScale = Shape == PrimitiveType.Capsule || Shape == PrimitiveType.Cylinder
                ? new Vector3(size, size * 0.5f, size) : Vector3.one * size;
            view.SetPositionAndRotation(center, Random.rotation);
            mesh.sharedMaterial = body;
            mesh.enabled = true;
            view.gameObject.SetActive(true);
        }

        /// <summary>Ages and moves the item by <paramref name="dt"/> seconds; a magnet in reach catches it once it may be picked up.</summary>
        public Fate Tick(float dt)
        {
            age += dt;
            if (motion.Loose && age >= world.ItemSettings.PickupDelay)
            {
                ItemCollector catcher = world.Characters.CollectorFor(position, Definition);
                if (catcher != null)
                {
                    Collector = catcher;
                    pullSpeed = Mathf.Max(2, velocity.magnitude);
                    motion = Pulled;
                }
            }
            motion = motion.Step(this, dt);
            view.position = position;
            if (motion == Caught)
                return Fate.Collected;
            if (!motion.Loose)
            {
                mesh.enabled = true;
                return Fate.Stays;
            }
            float left = Definition.Lifetime - age;
            if (left <= 0)
                return Fate.Expired;
            mesh.enabled = left > BlinkSeconds || Mathf.Repeat(age * 8, 1) < 0.6f; // blinks before it goes
            return Fate.Stays;
        }

        /// <summary>Its collector would not take it: it drops where it is and lies there.</summary>
        public void Refuse()
        {
            Collector = null;
            velocity = Vector3.zero;
            motion = Thrown;
        }

        /// <summary>Hides the item for the pool.</summary>
        public void Park()
        {
            Collector = null;
            view.gameObject.SetActive(false);
        }
    }
}
