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
    /// <see cref="PlayerAim"/> (what the cursor points at), <see cref="StatusLine"/> (messages), and the components on the
    /// same object, added when missing: <see cref="PlayerBody"/> (look and animation), <see cref="GameHud"/> (panel) and
    /// <see cref="PlayerDebugTools"/> (route, aim and grid overlays, shock waves). Those components handle their own
    /// commands (<see cref="IPlayerCommandHandler"/>). Each frame <see cref="PlayerInput"/> reads the devices and
    /// <see cref="Step"/> acts on the commands. It joins the scene's <see cref="GameWorld"/> on Start (and makes a default
    /// one, with a warning, if the scene has none).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerBody), typeof(GameHud), typeof(PlayerDebugTools))]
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

        // 1/s: how fast the gun's push on the body dies out.
        private const float RecoilDamping = 10;
        // Degrees per second the body turns: to the cursor, along a route, and to where it walks without a cursor.
        private const float AimTurnRate = 1440, RouteTurnRate = 720, WalkTurnRate = 720;
        // Walking away from where it faces is slower.
        private const float BackpedalFactor = 0.75f;
        private const float CenterHeight = 0.9f;

        private PlayerBody look;
        private GameHud hud;
        private PlayerDebugTools tools;
        private IPlayerCommandHandler[] handlers;
        private GameCamera view;
        private GridMotor motor;
        private RouteFollower route;
        private readonly PlayerAim aim = new PlayerAim(Team.Player);
        private readonly StatusLine status = new StatusLine();

        private Vector3 spawn;
        private float heading, speed;
        // The world was made by this player (none in the scene), so it goes when the player does.
        private bool ownsWorld;
        private ItemCollector collector;
        private Gun weapon;
        private Vector3 recoilVelocity;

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
        public float Speed => speed;
        /// <summary>Compass yaw the body faces.</summary>
        public float Heading => heading;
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
            heading = transform.eulerAngles.y;
            spawn = transform.position;
            if (!motor.HasGrid)
                status.Show("No navigation grid. Bake it in Map Workspace → Navigation (or map_bake_navigation).", 1e9f);
            ResetToSpawn();
            look.Build();
            view = GameCamera.Follow(transform, heading);
            JoinWorld();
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
            speed = 0;
            route.Clear();
            motor.Stand(transform, heading);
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

            if (motor.HasGrid)
            {
                if (commands.move != Vector2.zero)
                    route.Clear();
                if (route.Active)
                {
                    speed = (commands.run ? runSpeed : walkSpeed) * Gun.MoveSpeedFactor;
                    route.Advance(transform, speed, RouteTurnRate * Gun.TurnSpeedFactor, ref heading, dt);
                    if (!route.Active)
                        speed = 0;
                }
                else
                    Walk(commands.move, commands.run, dt);
                StepRecoil(dt);
                motor.Stand(transform, heading);
            }
            look.Animate(heading, dt);
            tools.Refresh();
        }

        private Camera CameraOrMain() => view != null ? view.Camera : Camera.main;

        private void RouteTo(Ray ray)
        {
            if (Physics.Raycast(ray, out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore))
                SetDestination(hit.point);
            else
                status.Show("Click the ground.", 2);
        }

        // The body turns to the cursor; WASD is relative to the camera (W away from it), so it can strafe and backpedal.
        private void Walk(Vector2 move, bool fast, float dt)
        {
            speed = 0;
            if (aim.HasAim)
                heading = Mathf.MoveTowardsAngle(heading, aim.Yaw, AimTurnRate * Gun.TurnSpeedFactor * dt);
            if (move == Vector2.zero)
                return;
            Quaternion camera = Quaternion.Euler(0, view != null ? view.Yaw : 0, 0);
            Vector3 wish = (camera * Vector3.forward * move.y + camera * Vector3.right * move.x).normalized;
            bool backward = aim.HasAim && Vector3.Dot(wish, Quaternion.Euler(0, aim.Yaw, 0) * Vector3.forward) < -0.3f;
            float step = (fast ? runSpeed : walkSpeed) * Gun.MoveSpeedFactor * (backward ? BackpedalFactor : 1) * dt;
            if (motor.TryMove(transform, wish * step))
                speed = step / dt;
            if (!aim.HasAim)
                heading = Mathf.MoveTowardsAngle(heading, Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg, WalkTurnRate * dt);
        }

        // ---------- Shooting ----------

        /// <summary>Where rounds leave: the rifle at the model's shoulder, or the capsule's lower gun.</summary>
        public Vector3 Muzzle()
        {
            float yaw = aim.HasAim ? aim.Yaw : heading;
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
            if (!Gun.TryFire(World, muzzle, aim.HasAim ? aim.Point - muzzle : Quaternion.Euler(0, heading, 0) * Vector3.forward))
                return false;
            look.Fired();
            return true;
        }

        /// <summary>The gun kicked: the character is pushed back.</summary>
        public void ApplyRecoil(Vector3 push) => recoilVelocity += new Vector3(push.x, 0, push.z);

        // The kick slides the body back where the grid allows, dying out quickly. A route in progress is not pushed off.
        private void StepRecoil(float dt)
        {
            if (route.Active || recoilVelocity.sqrMagnitude < 1e-4f)
            {
                recoilVelocity = Vector3.zero;
                return;
            }
            motor.TryMove(transform, recoilVelocity * dt);
            recoilVelocity *= Mathf.Exp(-RecoilDamping * dt);
        }
    }
}
