using UnityEngine;

namespace PWTA.Game
{
    /// <summary>A short-lived visual the <see cref="EffectManager"/> runs until it is done.</summary>
    public interface IEffect
    {
        /// <summary>Advances it <paramref name="dt"/> seconds. True when it is over (the manager then calls <see cref="Remove"/>).</summary>
        bool Tick(float dt);
        void Remove();
    }

    /// <summary>A piece of a burst body: flies out, falls, bounces off the ground, spins and shrinks away.</summary>
    public sealed class Debris : IEffect
    {
        public const float Seconds = 1.6f;
        // Seconds at the end over which it shrinks to nothing.
        private const float ShrinkSeconds = 0.6f;

        private readonly Transform view;
        private readonly WorldGround ground;
        private readonly Vector3 spinAxis, scale;
        private Vector3 velocity;
        private float age;

        public Debris(Transform pieceView, WorldGround worldGround, Vector3 launch, Vector3 spin)
        {
            view = pieceView;
            ground = worldGround;
            velocity = launch;
            spinAxis = spin;
            scale = pieceView.localScale;
        }

        public bool Tick(float dt)
        {
            age += dt;
            velocity += Physics.gravity * dt;
            Vector3 position = view.position + velocity * dt;
            float floor = ground.Height(position) + scale.y * 0.5f;
            if (position.y < floor)
            {
                position.y = floor;
                velocity = new Vector3(velocity.x * 0.5f, -velocity.y * 0.3f, velocity.z * 0.5f);
            }
            view.position = position;
            view.Rotate(spinAxis, 540 * dt, Space.World);
            view.localScale = scale * Mathf.Clamp01((Seconds - age) / ShrinkSeconds);
            return age >= Seconds;
        }

        public void Remove() => GameWorld.Remove(view.gameObject);
    }

    /// <summary>A spark: a sphere that swells to its size and vanishes.</summary>
    public sealed class Flash : IEffect
    {
        public const float Seconds = 0.15f;
        private const float StartSize = 0.05f;

        private readonly Transform view;
        private readonly float size;
        private float age;

        public Flash(Transform flashView, float maxSize)
        {
            view = flashView;
            size = maxSize;
            view.localScale = Vector3.one * StartSize;
        }

        public bool Tick(float dt)
        {
            age += dt;
            view.localScale = Vector3.one * Mathf.Lerp(StartSize, size, age / Seconds);
            return age >= Seconds;
        }

        public void Remove() => GameWorld.Remove(view.gameObject);
    }
}
