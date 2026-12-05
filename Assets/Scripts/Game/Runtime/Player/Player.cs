using UnityEngine;
using UnityEngine.Serialization;

namespace PWTA.Game
{
    /// <summary>
    /// The player: a character that moves only where the map's baked navigation grid allows. It faces the mouse cursor and
    /// WASD moves relative to the camera (W away from it). A left click (hold for auto fire) shoots toward the cursor;
    /// Ctrl+left click plans a route and walks it. The character carries a weapon prefab (<see cref="HeldGun"/>), loaded into
    /// its hands on Start; the prefab's <see cref="GunDefinition"/> sets the rate of fire and the magazine, pushes the body
    /// back on each shot, and its weight slows walking and turning. Monsters' drops fly to it once it comes within its
    /// magnet radius.
    /// <para>
    /// The player puts its parts together and decides what happens each frame; the parts do the work:
    /// <see cref="GridMotor"/> (steps on the grid, stands on the ground), <see cref="RouteFollower"/> (planned walks),
    /// <see cref="PlayerMovement"/> (puts ground steps on the body: heading, measured speed),
    /// <see cref="PlayerAim"/> (what the cursor points at), <see cref="PlayerWeapon"/> (the gun and its model),
    /// <see cref="StatusLine"/> (messages), and the components on the
    /// same object, added when missing: <see cref="PlayerBody"/> (look and animation), <see cref="GameHud"/> (panel) and
    /// <see cref="GunSights"/> (aim guide, reload ring), <see cref="Crosshair"/> (the shaking aim mark, <see cref="AimSway"/>)
    /// and <see cref="PlayerDebugTools"/> (route and grid overlays, shock waves). Those components handle their own
    /// commands (<see cref="IPlayerCommandHandler"/>). Each frame <see cref="PlayerInput"/> reads the devices and
    /// <see cref="Step"/> acts on the commands. A <see cref="PlayerSpawnPoint"/> brings it into its world when Play starts;
    /// a player placed in the scene joins the scene's <see cref="GameWorld"/> on Start (and makes a default one, with a
    /// warning, if the scene has none).
    /// </para>
    /// <para>
    /// Moving: the player works out the velocity it wants (WASD, or along the route) and the heading. The body's Animator
    /// gets that velocity, and the body's <see cref="IStride"/> makes the steps: the code at once, or the walking clips'
    /// root motion when the Animator applies it. Either way the steps go through <see cref="PlayerMovement"/>.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerBody), typeof(GameHud), typeof(PlayerDebugTools))]
    [RequireComponent(typeof(GunSights), typeof(Crosshair))]
    public sealed class Player : GameEntity, IGunHolder
    {
        /// <summary>The navigation profile the character moves with (the map's first profile when it has none by this name).</summary>
        public const string ProfileName = "Character";

        [Header("Movement")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 3.5f;
        [SerializeField, Min(0.1f)] private float runSpeed = 7;
        [Header("Shooting (left click toward the cursor)")]
        [SerializeField, Tooltip("The weapon prefab the character carries: its model, grips, muzzle and gun specs. "
            + "Empty: a default gun with no model.")]
        private HeldGun weapon;
        [Header("Items (monsters' drops are pulled in when close)")]
        [SerializeField, Min(0), Tooltip("Meters; items this close to the character fly to it.")]
        private float magnetRadius = 3.5f;
        [Header("Cover (crouches behind low walls)")]
        [SerializeField] private CoverSettings coverSettings = new CoverSettings();
        [Header("Aim sway (the crosshair shakes; shots go where it is)")]
        [SerializeField] private AimSwaySettings aimSway = new AimSwaySettings();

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
        private RootMotionStride rootStride;
        private readonly PlayerAim aim = new PlayerAim(Team.Player);
        private readonly StatusLine status = new StatusLine();
        private PlayerCover cover;
        private AimSway sway;
        private PlayerProjectileTarget hitbox;

        private Vector3 spawn;
        // The world was made by this player (none in the scene), so it goes when the player does.
        private bool ownsWorld;
        private ItemCollector collector;
        private PlayerWeapon loadout;

        public override Team Team => Team.Player;
        public override Vector3 Center =>
            transform.position + Vector3.up * (cover != null && cover.Crouched ? cover.Settings.CrouchCenterHeight : CenterHeight);
        /// <summary>The character model's Animator, when the body is a model that has one.</summary>
        public Animator CharacterAnimator => look != null ? look.Animator : null;
        /// <summary>The held gun model's muzzle (null before Start, and for a body that holds no model).</summary>
        public Transform MuzzleTransform => Loadout.Muzzle;
        /// <summary>How the body moves on the map's grid (null before Start).</summary>
        public GridMotor Motor => motor;
        /// <summary>The planned walk (null before Start).</summary>
        public RouteFollower Route => route;
        public PlayerAim Aim => aim;
        public StatusLine Status => status;
        /// <summary>Whether the body is in cover behind a low wall, crouched or up to shoot (null before Awake).</summary>
        public PlayerCover Cover => cover;
        /// <summary>Ground speed over the last frame (m/s).</summary>
        public float Speed => movement != null ? movement.Speed : 0;
        /// <summary>Compass yaw the body faces.</summary>
        public float Heading => movement != null ? movement.Heading : transform.eulerAngles.y;
        /// <summary>The shake on the aim (null before Awake).</summary>
        public AimSway Sway => sway;
        /// <summary>The mouse cursor (pixels) last frame, when it was over the game; <see cref="AimScreen"/> is where it aimed.</summary>
        public Vector2? CursorScreen { get; private set; }
        /// <summary>The shaken cursor (pixels) the player aimed and shot at last frame.</summary>
        public Vector2? AimScreen { get; private set; }
        /// <summary>The player's item magnet (null until it joins a world).</summary>
        public ItemCollector Collector => collector;
        /// <summary>The gun the character carries (made from the weapon prefab's specs on first use).</summary>
        public Gun Gun => Loadout.Gun;
        /// <summary>The weapon: the gun and the model in the hands.</summary>
        public PlayerWeapon Loadout
        {
            get
            {
                if (loadout == null)
                {
                    loadout = new PlayerWeapon(this, seconds => { if (look != null) look.Reloading(seconds); });
                    loadout.Equip(weapon);
                }
                return loadout;
            }
        }
        /// <summary>The weapon prefab (null: a default gun). Setting it swaps the gun and, once the body is built, the model in hand.</summary>
        public HeldGun Weapon
        {
            get => weapon;
            set
            {
                weapon = value;
                Loadout.Equip(value);
                if (movement != null) // the body is built (Start has run)
                    Loadout.Show(look);
            }
        }

        private void Awake()
        {
            look = Ensure<PlayerBody>();
            hud = Ensure<GameHud>();
            tools = Ensure<PlayerDebugTools>();
            sights = Ensure<GunSights>();
            handlers = GetComponents<IPlayerCommandHandler>();
            cover = new PlayerCover(coverSettings);
            sway = new AimSway(aimSway, System.Environment.TickCount);
            Ensure<Crosshair>();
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
            rootStride = look.Stride as RootMotionStride;
            Loadout.Show(look);
            JoinWorld();
            hitbox = PlayerProjectileTarget.AddTo(this);
            view = GameCamera.Follow(transform, Heading, World.Ground);
        }

        // The world that brought it in, else the scene's world, else a default one (no monster kinds or drops set).
        private void JoinWorld()
        {
            var world = World != null ? World : GameWorld.Find();
            if (world == null)
            {
                Debug.LogWarning("No Game World in the scene: using a default one. Add Assets/Map Resources/Game World.prefab "
                    + "(map_add_play_tester places it) to set monsters and their drops.", this);
                world = GameWorld.Create(WorldGround.FromScene());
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

        private void OnDisable() => loadout?.Stop();

        // ---------- Control (also used by tests and automation) ----------

        /// <summary>Back to where the player started (the nearest open spot to it), standing still with no route.</summary>
        public void ResetToSpawn()
        {
            transform.position = motor.OpenSpotNear(spawn, 20);
            route.Clear();
            movement.Teleported();
            look.Teleported();
            cover.Leave();
            sway.Settle();
            ShowCover();
        }

        /// <summary>Plans a route to <paramref name="world"/> (see <see cref="RouteFollower.PlanTo"/>).</summary>
        public bool SetDestination(Vector3 world) => route.PlanTo(transform.position, world);

        public void ClearRoute() => route.Clear();

        /// <summary>Points the aim at a world point, as the cursor would (for tests and automation).</summary>
        public void AimAt(Vector3 world) => aim.AimAt(world, transform.position);

        // ---------- Each frame ----------

        private void Update() => Step(PlayerInput.Read(hud.Covers), Mathf.Min(Time.deltaTime, 0.1f));

        private void LateUpdate() => sights.Refresh(SightState());

        /// <summary>Acts on one frame of <paramref name="commands"/> and moves the body by <paramref name="dt"/> seconds.</summary>
        public void Step(in PlayerCommands commands, float dt)
        {
            movement.Measure(dt);
            Loadout.Tick(dt);
            route.ReplanIfBlocked(transform.position);
            if (commands.reset) ResetToSpawn();
            if (commands.reload) Gun.StartReload();
            if (commands.cancelRoute) route.Clear();

            // Clicks (routes, shock waves) go where the cursor is; the gun aims at the shaken point.
            sway.Tick(dt, Speed / Mathf.Max(0.1f, runSpeed * Gun.MoveSpeedFactor), cover.InCover);
            Ray? cursorRay = null, aimRay = null;
            CursorScreen = commands.cursor;
            AimScreen = commands.cursor.HasValue ? sway.Shake(commands.cursor.Value, Screen.height) : (Vector2?)null;
            if (commands.cursor.HasValue && CameraOrMain() is Camera camera)
            {
                cursorRay = camera.ScreenPointToRay(commands.cursor.Value);
                aimRay = camera.ScreenPointToRay(AimScreen.Value);
            }
            foreach (var handler in handlers)
                handler.Handle(commands, cursorRay);
            aim.Update(aimRay, transform.position, Gun.Projectile.Range);
            if (commands.roll && motor.HasGrid && rootStride?.TryRoll() == true)
            {
                route.Clear();
                if (commands.move != Vector2.zero)
                    movement.Turn(Yaw(MoveDirection(commands.move)), 180);
            }
            bool rolling = rootStride?.Rolling == true;
            bool routing = !rolling && commands.routeToCursor && cursorRay.HasValue;
            if (routing)
                RouteTo(cursorRay.Value);

            Vector3 wish = Vector3.zero;
            if (motor.HasGrid)
            {
                if (commands.move != Vector2.zero)
                    route.Clear();
                wish = route.Active ? FollowRoute(commands.run, dt) : Walk(commands.move, commands.run, dt, rolling);
            }
            // Cover decides how the body moves and whether it is up to shoot over the wall.
            bool trigger = !rolling && !routing && commands.fire;
            TakeCover(wish, trigger, rolling, dt);
            Vector3 intended = cover.Steer(wish);
            if (trigger)
                Shoot(); // the gun keeps its own rate of fire; in cover the first shot waits until the body is up

            look.Animate(intended, Heading, dt);
            if (motor.HasGrid)
            {
                // Code strides move the body now; root motion moves it when the Animator plays (after Update).
                Vector3 strideDirection = rolling ? Quaternion.Euler(0, Heading, 0) * Vector3.forward : intended;
                look.Stride?.Step(strideDirection, dt);
                movement.Settle();
            }
            tools.Refresh();
            look.AimArms(!rolling && aim.HasAim && World != null ? aim.Point - Muzzle() : (Vector3?)null, Gun.Reloading,
                raised: cover.InCover && !cover.Crouched);
        }

        // Read the height after the rifle has followed the animated hands, keeping the guide on the player's centreline.
        private GunSightState SightState()
        {
            Vector3 feet = transform.position;
            Vector3 guideOrigin = new Vector3(feet.x, Muzzle().y, feet.z);
            return new GunSightState
            {
                HasAim = aim.HasAim && World != null,
                GuideOrigin = guideOrigin,
                AimPoint = aim.Point,
                OnTarget = aim.Target != null,
                Reloading = Gun.Reloading,
                ReloadProgress = Gun.ReloadProgress,
                Feet = feet,
                RingStartYaw = view != null ? view.Yaw : Heading,
                Ground = motor?.Grid,
            };
        }

        // The nearest wall within reach (none while rolling or on a route) sets the cover; the body and hitbox follow it.
        private void TakeCover(Vector3 wish, bool trigger, bool rolling, float dt)
        {
            bool blocked = rolling || route.Active;
            CoverSpot? near = null;
            if (!blocked && World != null && World.Covers != null
                && World.Covers.TryFindNearest(transform.position, cover.Settings.Reach, out CoverSpot spot))
                near = spot;
            cover.Tick(near, wish, trigger, blocked, dt);
            if (cover.Crouched)
                movement.Turn(cover.FacingYaw, AimTurnRate * dt);
            ShowCover();
        }

        private void ShowCover()
        {
            look.Crouch(cover.Crouched);
            hitbox?.Crouch(cover.Crouched);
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
        // Returns the velocity it wants (the stride makes the steps).
        private Vector3 Walk(Vector2 move, bool fast, float dt, bool rolling)
        {
            // Crouched behind a wall the body faces the wall (see TakeCover), not the cursor.
            if (!rolling && aim.HasAim && !cover.Crouched)
                movement.Turn(aim.Yaw, AimTurnRate * Gun.TurnSpeedFactor * dt);
            if (move == Vector2.zero)
                return Vector3.zero;
            Vector3 wish = MoveDirection(move);
            bool backward = aim.HasAim && Vector3.Dot(wish, Quaternion.Euler(0, aim.Yaw, 0) * Vector3.forward) < -0.3f;
            if (!rolling && !aim.HasAim && !cover.Crouched)
                movement.Turn(Yaw(wish), WalkTurnRate * dt);
            return wish * ((fast ? runSpeed : walkSpeed) * Gun.MoveSpeedFactor * (backward ? BackpedalFactor : 1));
        }

        private Vector3 MoveDirection(Vector2 move)
        {
            Quaternion camera = Quaternion.Euler(0, view != null ? view.Yaw : 0, 0);
            return camera * new Vector3(move.x, 0, move.y).normalized;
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

        /// <summary>The equipped gun's muzzle, with an estimated origin for bodies without a muzzle pivot.</summary>
        public Vector3 Muzzle()
        {
            Transform muzzle = MuzzleTransform;
            if (muzzle != null)
                return muzzle.position;
            float yaw = aim.HasAim ? aim.Yaw : Heading;
            bool model = look != null && look.HasModel;
            float up = model ? 1.4f : 1.1f;
            float ahead = model ? 0.7f : 0.45f;
            return transform.position + Vector3.up * up + Quaternion.Euler(0, yaw, 0) * Vector3.forward * ahead;
        }

        /// <summary>
        /// Pulls the trigger once toward the aim point (straight ahead without one). False while the gun cools down or
        /// reloads (an empty magazine starts the reload), while the body is still standing up in cover, or before the player
        /// has joined a world.
        /// </summary>
        public bool Shoot()
        {
            if (World == null || rootStride?.Rolling == true || !cover.ReadyToFire)
                return false;
            Vector3 muzzle = Muzzle();
            if (!Gun.TryFire(World, muzzle, aim.HasAim ? aim.Point - muzzle : Quaternion.Euler(0, Heading, 0) * Vector3.forward))
                return false;
            look.Fired();
            Loadout.Fired();
            sway.Kick(Gun.Definition.AimKick, cover.InCover, ScreenAimLine(muzzle));
            return true;
        }

        // The screen direction from the muzzle to the cursor: the shot's kick goes across it.
        private Vector2 ScreenAimLine(Vector3 muzzle)
        {
            if (!CursorScreen.HasValue || !(CameraOrMain() is Camera camera))
                return Vector2.up;
            return CursorScreen.Value - (Vector2)camera.WorldToScreenPoint(muzzle);
        }
    }
}
