using UnityEngine;
using UnityEngine.Serialization;

namespace PWTA.Game
{
    /// <summary>
    /// The player: a character that moves only where the map's baked navigation grid allows. It faces the mouse cursor and
    /// WASD moves relative to the camera (W away from it). A left click (hold for auto fire) shoots toward the cursor;
    /// Ctrl+left click plans a route and walks it. The character carries a <see cref="GunDefinition"/>: it sets the rate of
    /// fire and the magazine, pushes the body back on each shot, and its weight slows walking and turning. Monsters' drops
    /// fly to it once it comes within its magnet radius.
    /// <para>
    /// The player puts its parts together and decides what happens each frame; the parts do the work:
    /// <see cref="GridMotor"/> (steps on the grid, stands on the ground), <see cref="RouteFollower"/> (planned walks),
    /// <see cref="PlayerMovement"/> (puts ground steps on the body: heading, recoil, measured speed),
    /// <see cref="PlayerAim"/> (what the cursor points at), <see cref="StatusLine"/> (messages), and the components on the
    /// same object, added when missing: <see cref="PlayerBody"/> (look and animation), <see cref="GameHud"/> (panel) and
    /// <see cref="GunSights"/> (aim guide, reload ring) and <see cref="PlayerDebugTools"/> (route and grid overlays, shock waves). Those components handle their own
    /// commands (<see cref="IPlayerCommandHandler"/>). Each frame <see cref="PlayerInput"/> reads the devices and
    /// <see cref="Step"/> acts on the commands. It joins the scene's <see cref="GameWorld"/> on Start (and makes a default
    /// one, with a warning, if the scene has none).
    /// </para>
    /// <para>
    /// Moving: the player works out the velocity it wants (WASD, or along the route) and the heading. The body's Animator
    /// gets that velocity, and the body's <see cref="IStride"/> makes the steps: the code at once, or the walking clips'
    /// root motion when the Animator applies it. Either way the steps go through <see cref="PlayerMovement"/>.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerBody), typeof(GameHud), typeof(PlayerDebugTools))]
    [RequireComponent(typeof(GunSights))]
    public sealed class Player : GameEntity, IGunHolder
    {
        /// <summary>The navigation profile the character moves with (the map's first profile when it has none by this name).</summary>
        public const string ProfileName = "Character";

        [Header("Movement")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 3.5f;
        [SerializeField, Min(0.1f)] private float runSpeed = 7;
        [Header("Shooting (left click toward the cursor)")]
        [SerializeField, Tooltip("The gun the character carries. Empty: a default gun.")] private GunDefinition gun;
        [Header("Items (monsters' drops are pulled in when close)")]
        [SerializeField, FormerlySerializedAs("characterMagnetRadius"), Min(0), Tooltip("Meters; items this close to the character fly to it.")]
        private float magnetRadius = 3.5f;

        // Degrees per second the body turns: to the cursor, along a route, and to where it walks without a cursor.
        private const float AimTurnRate = 1440, RouteTurnRate = 720, WalkTurnRate = 720;
        // Walking away from where it faces is slower.
        private const float BackpedalFactor = 0.75f;
        private const float CenterHeight = 0.9f;

        private PlayerBody look;
        private GameHud hud;
        private PlayerDebugTools tools;
        private GunSights sights;
        private IPlayerCommandHandler[] handlers;
        private GameCamera view;
        private GridMotor motor;
        private RouteFollower route;
        private PlayerMovement movement;
        private readonly PlayerAim aim = new PlayerAim(Team.Player);
        private readonly StatusLine status = new StatusLine();

        private Vector3 spawn;
        // The world was made by this player (none in the scene), so it goes when the player does.
        private bool ownsWorld;
        private ItemCollector collector;
        private Gun weapon;

        public override Team Team => Team.Player;
        public override Vector3 Center => transform.position + Vector3.up * CenterHeight;
        /// <summary>The character model's Animator, when the body is a model that has one.</summary>
        public Animator CharacterAnimator => look != null ? look.Animator : null;
        /// <summary>How the body moves on the map's grid (null before Start).</summary>
        public GridMotor Motor => motor;
        /// <summary>The planned walk (null before Start).</summary>
        public RouteFollower Route => route;
        public PlayerAim Aim => aim;
        public StatusLine Status => status;
        /// <summary>Ground speed over the last frame (m/s).</summary>
        public float Speed => movement != null ? movement.Speed : 0;
        /// <summary>Compass yaw the body faces.</summary>
        public float Heading => movement != null ? movement.Heading : transform.eulerAngles.y;
        /// <summary>The player's item magnet (null until it joins a world).</summary>
        public ItemCollector Collector => collector;
        /// <summary>The gun the character carries (made from the gun asset on first use).</summary>
        public Gun Gun
        {
            get
            {
                if (weapon == null)
                {
                    weapon = new Gun(gun, this);
                    weapon.ReloadStarted += seconds => { if (look != null) look.Reloading(seconds); };
                }
                return weapon;
            }
        }
        /// <summary>The gun asset (null: a default gun). Setting it swaps the gun in hand.</summary>
        public GunDefinition GunDefinition
        {
            get => gun;
            set { gun = value; weapon = null; }
        }

        private void Awake()
        {
            look = Ensure<PlayerBody>();
            hud = Ensure<GameHud>();
            tools = Ensure<PlayerDebugTools>();
            sights = Ensure<GunSights>();
            handlers = GetComponents<IPlayerCommandHandler>();
            GridMotor.Preload(this, ProfileName);
        }

        private T Ensure<T>() where T : Component
        {
            var part = GetComponent<T>();
            return part != null ? part : gameObject.AddComponent<T>();
        }

        private void Start()
        {
            motor = GridMotor.ForMapOf(this, ProfileName);
            route = new RouteFollower(motor, status);
            movement = new PlayerMovement(transform, motor, route, transform.eulerAngles.y);
            spawn = transform.position;
            if (!motor.HasGrid)
                status.Show("No navigation grid. Bake it in Map Workspace → Navigation (or map_bake_navigation).", 1e9f);
            ResetToSpawn();
            look.Build(movement);
            JoinWorld();
            view = GameCamera.Follow(transform, Heading, World.Ground);
        }

        // The scene's world, or a default one (no monster kinds or drops set) when the scene has none.
        private void JoinWorld()
        {
            var world = GameWorld.Find();
            if (world == null)
            {
                Debug.LogWarning("No Game World in the scene: using a default one. Add Assets/Map Resources/Game World.prefab "
                    + "(map_add_play_tester places it) to set monsters and their drops.", this);
                world = GameWorld.Create(WorldGround.FromScene(), spawnMonsters: true);
                ownsWorld = true;
            }
            world.Characters.Add(this);
            // Items fly to the middle of the body, from as far as its magnet reaches.
            collector = world.Characters.AddCollector(transform, Center - transform.position, magnetRadius);
        }

        private void OnDestroy()
        {
            if (World == null)
                return;
            GameWorld world = World;
            world.Characters?.Remove(this);
            if (ownsWorld)
                Destroy(world.gameObject);
        }

        // ---------- Control (also used by tests and automation) ----------

        /// <summary>Back to where the player started (the nearest open spot to it), standing still with no route.</summary>
        public void ResetToSpawn()
        {
            transform.position = motor.OpenSpotNear(spawn, 20);
            route.Clear();
            movement.Teleported();
            look.Teleported();
        }

        /// <summary>Plans a route to <paramref name="world"/> (see <see cref="RouteFollower.PlanTo"/>).</summary>
        public bool SetDestination(Vector3 world) => route.PlanTo(transform.position, world);

        public void ClearRoute() => route.Clear();

        /// <summary>Points the aim at a world point, as the cursor would (for tests and automation).</summary>
        public void AimAt(Vector3 world) => aim.AimAt(world, transform.position);

        // ---------- Each frame ----------

        private void Update() => Step(PlayerInput.Read(hud.Covers), Mathf.Min(Time.deltaTime, 0.1f));

        /// <summary>Acts on one frame of <paramref name="commands"/> and moves the body by <paramref name="dt"/> seconds.</summary>
        public void Step(in PlayerCommands commands, float dt)
        {
            movement.Measure(dt);
            Gun.Tick(dt);
            route.ReplanIfBlocked(transform.position);
            if (commands.reset) ResetToSpawn();
            if (commands.reload) Gun.StartReload();
            if (commands.cancelRoute) route.Clear();

            Ray? cursorRay = null;
            if (commands.cursor.HasValue && CameraOrMain() is Camera camera)
                cursorRay = camera.ScreenPointToRay(commands.cursor.Value);
            foreach (var handler in handlers)
                handler.Handle(commands, cursorRay);
            aim.Update(cursorRay, transform.position, Gun.Projectile.Range);
            if (commands.routeToCursor && cursorRay.HasValue)
                RouteTo(cursorRay.Value);
            else if (commands.fire)
                Shoot(); // the gun keeps its own rate of fire

            Vector3 intended = Vector3.zero;
            if (motor.HasGrid)
            {
                if (commands.move != Vector2.zero)
                    route.Clear();
                intended = route.Active ? FollowRoute(commands.run, dt) : Walk(commands.move, commands.run, dt);
            }
            look.Animate(intended, Heading, aim.HasAim ? aim.Point : (Vector3?)null, dt);
            if (motor.HasGrid)
            {
                // Code strides move the body now; root motion moves it when the Animator plays (after Update).
                look.Stride?.Step(intended, dt);
                movement.Settle(dt);
            }
            tools.Refresh();
            sights.Refresh(SightState());
        }

        // The aim guide (none before joining a world) and the reload ring, which starts at the top of the screen.
        private GunSightState SightState() => new GunSightState
        {
            HasAim = aim.HasAim && World != null,
            Muzzle = Muzzle(),
            AimPoint = aim.Point,
            OnTarget = aim.Target != null,
            Reloading = Gun.Reloading,
            ReloadProgress = Gun.ReloadProgress,
            Feet = transform.position,
            RingStartYaw = view != null ? view.Yaw : Heading,
            Ground = motor?.Grid,
        };

        private Camera CameraOrMain() => view != null ? view.Camera : Camera.main;

        private void RouteTo(Ray ray)
        {
            if (Physics.Raycast(ray, out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore))
                SetDestination(hit.point);
            else
                status.Show("Click the ground.", 2);
        }

        // The body turns to the cursor; WASD is relative to the camera (W away from it), so it can strafe and backpedal.
        // Returns the velocity it wants (the stride makes the steps).
        private Vector3 Walk(Vector2 move, bool fast, float dt)
        {
            if (aim.HasAim)
                movement.Turn(aim.Yaw, AimTurnRate * Gun.TurnSpeedFactor * dt);
            if (move == Vector2.zero)
                return Vector3.zero;
            Quaternion camera = Quaternion.Euler(0, view != null ? view.Yaw : 0, 0);
            Vector3 wish = (camera * Vector3.forward * move.y + camera * Vector3.right * move.x).normalized;
            bool backward = aim.HasAim && Vector3.Dot(wish, Quaternion.Euler(0, aim.Yaw, 0) * Vector3.forward) < -0.3f;
            if (!aim.HasAim)
                movement.Turn(Yaw(wish), WalkTurnRate * dt);
            return wish * ((fast ? runSpeed : walkSpeed) * Gun.MoveSpeedFactor * (backward ? BackpedalFactor : 1));
        }

        // Along the route: the body turns toward the point it is heading for and wants to go there.
        private Vector3 FollowRoute(bool fast, float dt)
        {
            Vector3 direction = route.DirectionFrom(transform.position);
            if (direction != Vector3.zero)
                movement.Turn(Yaw(direction), RouteTurnRate * Gun.TurnSpeedFactor * dt);
            return direction * ((fast ? runSpeed : walkSpeed) * Gun.MoveSpeedFactor);
        }

        private static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        // ---------- Shooting ----------

        /// <summary>Where rounds leave: the rifle at the model's shoulder, or the capsule's lower gun.</summary>
        public Vector3 Muzzle()
        {
            float yaw = aim.HasAim ? aim.Yaw : Heading;
            bool model = look != null && look.HasModel;
            float up = model ? 1.4f : 1.1f;
            float ahead = model ? 0.7f : 0.45f;
            return transform.position + Vector3.up * up + Quaternion.Euler(0, yaw, 0) * Vector3.forward * ahead;
        }

        /// <summary>
        /// Pulls the trigger once toward the aim point (straight ahead without one). False while the gun cools down or
        /// reloads (an empty magazine starts the reload), or before the player has joined a world.
        /// </summary>
        public bool Shoot()
        {
            if (World == null)
                return false;
            Vector3 muzzle = Muzzle();
            if (!Gun.TryFire(World, muzzle, aim.HasAim ? aim.Point - muzzle : Quaternion.Euler(0, Heading, 0) * Vector3.forward))
                return false;
            look.Fired();
            return true;
        }

        /// <summary>The gun kicked: the character is pushed back.</summary>
        public void ApplyRecoil(Vector3 push) => movement?.Push(push);
    }
}
