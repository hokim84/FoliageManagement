namespace PWTA.Game
{
    /// <summary>
    /// One kind of game object's keeper (characters, monsters, projectiles, …). <see cref="GameWorld"/> creates every manager,
    /// calls <see cref="Initialize"/> on all of them in order, then <see cref="Tick"/> each frame in the same order, and
    /// <see cref="Shutdown"/> in reverse when the world goes away. Managers are plain classes: they reach each other through
    /// <see cref="World"/> (for example <c>World.Monsters</c>), never through statics.
    /// </summary>
    public abstract class GameManager
    {
        public GameWorld World { get; private set; }

        internal void Attach(GameWorld world) => World = world;

        /// <summary>Runs once all managers exist, so others can be looked up here.</summary>
        protected internal virtual void Initialize() { }

        protected internal virtual void Tick(float dt) { }

        /// <summary>Destroys what the manager made (objects, materials). Runs in reverse creation order.</summary>
        protected internal virtual void Shutdown() { }
    }
}
