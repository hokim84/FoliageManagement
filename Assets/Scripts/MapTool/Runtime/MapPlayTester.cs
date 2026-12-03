using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PWTA.MapTool
{
    /// <summary>
    /// Play-mode terrain tester: a character or a vehicle that moves only where the map's baked
    /// navigation grid allows. The character faces the mouse cursor and WASD moves relative to the camera (W away from
    /// it); the vehicle drives with WASD. A left click (hold for auto fire) shoots toward the cursor at the wandering
    /// <see cref="MapTestEnemy"/> shapes; Ctrl+left click asks the grid's A* for a route and follows it as straight
    /// segments. Heights come from the grid (terrain and road surfaces).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapPlayTester : MonoBehaviour
    {
        public enum BodyKind { Character, Vehicle }

        [SerializeField] private BodyKind body = BodyKind.Character;
        [Header("Character")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 3.5f;
        [SerializeField, Min(0.1f)] private float runSpeed = 7;
        [Header("Vehicle")]
        [SerializeField, Min(0.1f)] private float vehicleSpeed = 14;
        [SerializeField, Min(0.1f)] private float reverseSpeed = 5;
        [SerializeField, Min(0.1f)] private float acceleration = 6;
        [SerializeField, Range(5, 45)] private float steering = 32;
        [SerializeField, Min(0.5f)] private float wheelBase = 2.6f;
        [SerializeField] private bool leaveTireTracks = true;
        [Header("Display")]
        [SerializeField] private bool showHud = true;
        [SerializeField] private bool showGrid;
        [SerializeField] private bool lightsOn = true;
        [SerializeField, Min(2)] private float gridOverlayRadius = 10;
        [SerializeField, Tooltip("What the G overlay colours cells by. Shift+G cycles.")] private MapNavDebugMode gridOverlayMode = MapNavDebugMode.Blocking;
        [Header("Foliage shock wave (middle click or F at the cursor)")]
        [SerializeField, Min(0)] private float shockStrength = FoliageShockwave.DefaultStrength;
        [SerializeField, Min(1)] private float shockRadius = FoliageShockwave.DefaultRadius;
        [SerializeField, Min(1)] private float shockSpeed = FoliageShockwave.DefaultSpeed;
        [Header("Foliage push (plants lean away from the body)")]
        [SerializeField, Min(0.05f)] private float characterPushRadius = 0.5f;
        [SerializeField, Min(0)] private float characterPushStrength = 1f;
        [SerializeField, Min(0.05f)] private float vehiclePushRadius = 2.4f;
        [SerializeField, Min(0)] private float vehiclePushStrength = 1.3f;
        [SerializeField, Min(0)] private float pushRecovery = 0.2f;
        [Header("Shooting (left click toward the cursor)")]
        [SerializeField] private bool spawnEnemies = true;
        [SerializeField, Min(0)] private int enemyCount = 8;
        [SerializeField, Min(1)] private int enemyHealth = 4;
        [SerializeField, Min(0.02f), Tooltip("Seconds between shots while the button is held.")] private float fireInterval = 0.12f;

        private const float VehicleHalfLength = 1.5f, VehicleHalfWidth = 0.8f;
        private const float TrackWidth = 0.38f;
        // Ground aim points are raised to an enemy's middle so shots fly level over the ground instead of into it.
        private const float AimHeight = 0.5f;
        private static readonly Vector3[] RearWheels = { new Vector3(-0.78f, 0, -1.1f), new Vector3(0.78f, 0, -1.1f) };

        private MapTerrainRoot map;
        private MapNavigation navigation;
        private MapNavigationGrid grid;
        private MapNavProfile characterProfile, vehicleProfile;
        private readonly List<int> occupantScratch = new List<int>();
        private MapGroundSurface groundSurface;
        private MapRoad[] roads = new MapRoad[0];
        private MapPlayTesterCamera view;

        private Vector3 spawn;
        private float heading, speed, steerInput;
        private readonly List<Vector3> route = new List<Vector3>();
        // Object index version the route and the overlay were last checked against (actors and object state change the grid).
        private int routeActorVersion, overlayActorVersion;
        private int routeIndex;
        private Vector3 destination;
        private bool hasDestination;
        private string status = "";
        private float statusUntil;
        private Vector3 rejectedPoint;
        private float rejectedUntil;

        private Transform visual;
        private readonly List<Transform> wheels = new List<Transform>();
        private readonly List<Light> lamps = new List<Light>();
        private readonly Vector3[] previousContacts = new Vector3[2];
        private bool hasContacts;

        private LineRenderer routeLine, marker;
        private Material lineMaterial;
        private readonly List<Material> materials = new List<Material>();
        private MeshFilter gridOverlay;
        private Vector2Int overlayCell = new Vector2Int(int.MinValue, 0);
        private Rect hudRect;
        private MapPlayTesterCombat combat;
        private LineRenderer aimLine;
        private Vector3 aimPoint;
        private float aimYaw, nextShot;
        private bool hasAim;
        private MapTestEnemy aimEnemy;
        private MapTestTurret[] turrets = new MapTestTurret[0];
        private readonly StringBuilder hud = new StringBuilder();

        public BodyKind Body => body;
        public MapNavigationGrid Grid => grid;
        /// <summary>Navigation profile of the current body: "Character" or "Vehicle" from the map's MapNavigation.</summary>
        public MapNavProfile Profile => body == BodyKind.Vehicle ? vehicleProfile : characterProfile;
        public IReadOnlyList<Vector3> Route => route;
        public bool HasDestination => hasDestination;
        public string Status => status;
        public float Speed => speed;
        /// <summary>Bullets, enemies and hit counts (null before Start).</summary>
        public MapPlayTesterCombat Combat => combat;
        /// <summary>Compass yaw the body faces.</summary>
        public float Heading => heading;

        // Builds both bodies' views while the scene loads, so the first click or Tab does not stall.
        private void Awake()
        {
            var root = GetComponentInParent<MapTerrainRoot>();
            if (root == null)
                root = FindAnyObjectByType<MapTerrainRoot>();
            var nav = root != null ? root.GetComponent<MapNavigation>() : null;
            if (nav != null)
                nav.Prepare(new[] { "Character", "Vehicle" }.Where(name => nav.FindProfile(name) != null));
        }

        private void Start()
        {
            map = GetComponentInParent<MapTerrainRoot>();
            if (map == null)
                map = FindAnyObjectByType<MapTerrainRoot>();
            navigation = map != null ? map.GetComponent<MapNavigation>() : null;
            grid = navigation != null && navigation.Grid != null && !navigation.Grid.NeedsRebake ? navigation.Grid : null;
            ResolveProfiles();
            groundSurface = map != null && map.Terrain != null ? map.Terrain.GetComponent<MapGroundSurface>() : null;
            roads = map != null ? map.GetComponentsInChildren<MapRoad>() : new MapRoad[0];
            heading = transform.eulerAngles.y;
            spawn = transform.position;
            if (grid == null)
                SetStatus("No navigation grid. Bake it in Map Workspace → Navigation (or map_bake_navigation).", 1e9f);
            ResetToSpawn();
            BuildHelpers();
            BuildBody();
            SetupCamera();
            SetupCombat();
        }

        private void SetupCombat()
        {
            combat = new GameObject("Play Tester Combat").AddComponent<MapPlayTesterCombat>();
            combat.Setup(transform, grid, characterProfile, map != null ? map.Terrain : null);
            // Each shot sets off the same foliage wave as a middle click, at the body.
            combat.fireShock = shockStrength;
            combat.fireShockRadius = shockRadius;
            combat.fireShockSpeed = shockSpeed;
            if (spawnEnemies && enemyCount > 0)
                combat.SpawnEnemies(enemyCount, enemyHealth);
            turrets = FindObjectsByType<MapTestTurret>(FindObjectsSortMode.InstanceID);
            foreach (var turret in turrets)
                turret.Bind(combat);
        }

        private void OnDestroy()
        {
            foreach (var material in materials)
                if (material != null) Destroy(material);
            if (lineMaterial != null) Destroy(lineMaterial);
            if (routeLine != null) Destroy(routeLine.gameObject);
            if (marker != null) Destroy(marker.gameObject);
            if (aimLine != null) Destroy(aimLine.gameObject);
            if (combat != null) Destroy(combat.gameObject);
            if (gridOverlay != null) { Destroy(gridOverlay.sharedMesh); Destroy(gridOverlay.gameObject); }
        }

        // ---------- Public control (also used by tests and automation) ----------

        public void SetBody(BodyKind kind)
        {
            if (body == kind && visual != null)
                return;
            body = kind;
            speed = 0;
            hasContacts = false;
            // The other body has its own profile: a route planned for it may not fit, and the spot may be too tight.
            ClearRoute();
            overlayCell = new Vector2Int(int.MinValue, 0);
            if (grid != null && !grid.IsWalkable(Profile, transform.position) &&
                grid.TryFindOpenCell(Profile, transform.position, 8, out Vector3 open))
                transform.position = open;
            BuildBody();
            Place();
        }

        private void ResolveProfiles()
        {
            // The character uses the profile named Character (else the first); the vehicle Vehicle (else the character's).
            characterProfile = navigation != null ? navigation.FindProfile("Character") ?? navigation.GetProfile(null)
                : grid != null ? grid.DefaultProfile : null;
            vehicleProfile = (navigation != null ? navigation.FindProfile("Vehicle") : null) ?? characterProfile;
        }

        public void ResetToSpawn()
        {
            Vector3 start = spawn;
            if (grid != null && !grid.IsWalkable(Profile, start) && grid.TryFindOpenCell(Profile, start, 20, out Vector3 open))
                start = open;
            transform.position = start;
            speed = 0;
            hasContacts = false;
            ClearRoute();
            Place();
        }

        /// <summary>
        /// Plan a grid route to a world point. A blocked point, or one in an area this body cannot reach, falls back to the
        /// nearest open cell within 4 m in the body's own connected area.
        /// </summary>
        public bool SetDestination(Vector3 world)
        {
            if (grid == null)
                return false;
            NavigationBlock block = grid.BlockAt(Profile, world);
            Vector3 goal = world;
            string note = "";
            if (block != NavigationBlock.None || !grid.AreConnected(Profile, transform.position, world))
            {
                if (!grid.TryFindOpenCell(Profile, world, 4, out goal, transform.position))
                {
                    Reject(world, block != NavigationBlock.None ? $"Destination blocked ({block})."
                        : $"Destination is in an area the {Profile.name} cannot reach.");
                    return false;
                }
                note = block != NavigationBlock.None ? $" (clicked cell blocked: {block}; using nearest reachable cell)"
                    : " (clicked cell is in an unreachable area; using nearest reachable cell)";
            }
            if (!grid.TryFindPath(Profile, transform.position, goal, route))
            {
                ClearRoute();
                Reject(world, "No route: the destination is not connected on the grid.");
                return false;
            }
            route[route.Count - 1] = new Vector3(goal.x, grid.SampleHeight(goal), goal.z);
            grid.Smooth(Profile, transform.position, route);
            routeIndex = 0;
            destination = goal;
            hasDestination = true;
            routeActorVersion = grid.ObjectsVersion;
            SetStatus($"Route {RemainingDistance():0.0} m, {route.Count} segments{note}", 4);
            return true;
        }

        public void ClearRoute()
        {
            route.Clear();
            routeIndex = 0;
            hasDestination = false;
        }

        // ---------- Update ----------

        /// <summary>After a moving actor or an object change altered the grid, plans again to the same goal if the rest of the route is now closed.</summary>
        private void ReplanIfBlocked()
        {
            if (grid == null || !hasDestination || routeActorVersion == grid.ObjectsVersion)
                return;
            routeActorVersion = grid.ObjectsVersion;
            Vector3 from = transform.position;
            for (int i = routeIndex; i < route.Count; i++)
            {
                if (!grid.CanTraverse(Profile, from, route[i]))
                {
                    if (SetDestination(destination))
                        SetStatus("Route changed: something moved into the way.", 2);
                    return;
                }
                from = route[i];
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            ReplanIfBlocked();
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            Vector2 move = Vector2.zero;
            bool fast = false, brake = false;
            if (keyboard != null)
            {
                if (keyboard.tabKey.wasPressedThisFrame) SetBody(body == BodyKind.Character ? BodyKind.Vehicle : BodyKind.Character);
                if (keyboard.rKey.wasPressedThisFrame) ResetToSpawn();
                if (keyboard.gKey.wasPressedThisFrame)
                {
                    if (keyboard.shiftKey.isPressed)
                    {
                        showGrid = true;
                        gridOverlayMode = (MapNavDebugMode)(((int)gridOverlayMode + 1) % System.Enum.GetValues(typeof(MapNavDebugMode)).Length);
                        SetStatus($"Grid overlay: {gridOverlayMode}", 2);
                    }
                    else
                        showGrid = !showGrid;
                    overlayCell.x = int.MinValue;
                }
                if (keyboard.hKey.wasPressedThisFrame) showHud = !showHud;
                if (keyboard.lKey.wasPressedThisFrame) { lightsOn = !lightsOn; foreach (var lamp in lamps) lamp.enabled = lightsOn; }
                if (keyboard.escapeKey.wasPressedThisFrame) ClearRoute();
                move.x = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0);
                move.y = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0);
                fast = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                brake = keyboard.spaceKey.isPressed;
                if (keyboard.fKey.wasPressedThisFrame && mouse != null)
                    ShockwaveAt(mouse.position.ReadValue());
            }
            bool ctrl = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
            if (mouse != null)
            {
                Vector2 cursor = mouse.position.ReadValue();
                UpdateAim(cursor);
                if (ctrl && mouse.leftButton.wasPressedThisFrame && !OverHud(cursor))
                    ClickTo(cursor);
                else if (!ctrl && mouse.leftButton.isPressed && !OverHud(cursor) && Time.time >= nextShot)
                {
                    Shoot();
                    nextShot = Time.time + fireInterval;
                }
            }
            if (mouse != null && mouse.middleButton.wasPressedThisFrame && !OverHud(mouse.position.ReadValue()))
                ShockwaveAt(mouse.position.ReadValue());

            if (grid != null)
            {
                if (move != Vector2.zero && hasDestination)
                    ClearRoute();
                if (body == BodyKind.Character)
                {
                    if (hasDestination) FollowRoute(fast ? runSpeed : walkSpeed, 720, dt);
                    else DriveCharacter(move, fast, dt);
                }
                else
                {
                    if (hasDestination) FollowRouteVehicle(dt);
                    else DriveVehicle(move, brake, dt);
                }
                Place();
                StampTracks();
            }
            UpdateHelpers();
        }

        // Where the cursor points: an enemy's middle, the ground hit raised by AimHeight, or far along the cursor ray when it
        // hits nothing. No aim when it points at the body.
        private void UpdateAim(Vector2 screen)
        {
            hasAim = false;
            aimEnemy = null;
            Camera camera = view != null ? view.GetComponent<Camera>() : Camera.main;
            if (camera == null || OverHud(screen))
                return;
            Ray ray = camera.ScreenPointToRay(screen);
            if (Physics.Raycast(ray, out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore))
            {
                aimEnemy = hit.collider.GetComponentInParent<MapTestEnemy>();
                aimPoint = aimEnemy != null ? aimEnemy.Center : hit.point + Vector3.up * AimHeight;
            }
            else
            {
                // Nothing under the cursor (sky): aim at the point on the cursor's ray a bullet range past the body, so the
                // shot flies along the direction the cursor shows in 3D.
                float reach = Vector3.Distance(ray.origin, transform.position) + (combat != null ? combat.bulletRange : 70);
                aimPoint = ray.GetPoint(reach);
            }
            var flat = new Vector3(aimPoint.x - transform.position.x, 0, aimPoint.z - transform.position.z);
            if (flat.sqrMagnitude < 0.25f)
                return;
            aimYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            hasAim = true;
        }

        private Vector3 Muzzle()
        {
            float yaw = hasAim ? aimYaw : heading;
            return transform.position + Vector3.up * (body == BodyKind.Vehicle ? 1.75f : 1.1f)
                + Quaternion.Euler(0, yaw, 0) * Vector3.forward * (body == BodyKind.Vehicle ? 0.6f : 0.45f);
        }

        /// <summary>Fires one bullet toward the aim point (straight ahead without one).</summary>
        public void Shoot()
        {
            if (combat == null)
                return;
            Vector3 muzzle = Muzzle();
            combat.Fire(muzzle, hasAim ? aimPoint - muzzle : Quaternion.Euler(0, heading, 0) * Vector3.forward);
        }

        /// <summary>Points the aim at a world point, as the cursor would (for tests and automation).</summary>
        public void AimAt(Vector3 world)
        {
            aimPoint = world;
            var flat = new Vector3(world.x - transform.position.x, 0, world.z - transform.position.z);
            hasAim = flat.sqrMagnitude >= 0.25f;
            if (hasAim) aimYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        }

        private void ClickTo(Vector2 screen)
        {
            Camera camera = view != null ? view.GetComponent<Camera>() : Camera.main;
            if (camera == null)
                return;
            Ray ray = camera.ScreenPointToRay(screen);
            if (Physics.Raycast(ray, out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore))
                SetDestination(hit.point);
            else
                SetStatus("Click the ground.", 2);
        }

        // Sets off a shock wave where the cursor hits the ground (or anything with a collider).
        private void ShockwaveAt(Vector2 screen)
        {
            Camera camera = view != null ? view.GetComponent<Camera>() : Camera.main;
            if (camera == null)
                return;
            if (Physics.Raycast(camera.ScreenPointToRay(screen), out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore))
                FoliageShockwave.Trigger(hit.point + Vector3.up * 0.5f, shockStrength, shockRadius, shockSpeed);
            else
                SetStatus("Point at the ground for a shock wave.", 2);
        }

        private void DriveCharacter(Vector2 move, bool fast, float dt)
        {
            speed = 0;
            // The body turns to the cursor; WASD is relative to the camera (W away from it), so it can strafe and backpedal.
            if (hasAim)
                heading = Mathf.MoveTowardsAngle(heading, aimYaw, 1440 * dt);
            if (move == Vector2.zero)
                return;
            float yaw = view != null ? view.Yaw : 0;
            Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            Vector3 wish = (forward * move.y + right * move.x).normalized;
            // Moving away from where it faces is slower.
            bool backward = hasAim && Vector3.Dot(wish, Quaternion.Euler(0, aimYaw, 0) * Vector3.forward) < -0.3f;
            float step = (fast ? runSpeed : walkSpeed) * (backward ? 0.75f : 1) * dt;
            if (TryMove(wish * step))
                speed = step / dt;
            if (!hasAim)
                heading = Mathf.MoveTowardsAngle(heading, Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg, 720 * dt);
        }

        // Straight move if the grid allows it, else slide along X or Z.
        private bool TryMove(Vector3 delta)
        {
            Vector3 from = transform.position;
            foreach (Vector3 option in new[] { delta, new Vector3(delta.x, 0, 0), new Vector3(0, 0, delta.z) })
            {
                if (option.sqrMagnitude < 1e-10f)
                    continue;
                if (grid.CanTraverse(Profile, from, from + option))
                {
                    transform.position = from + option;
                    return true;
                }
            }
            return false;
        }

        private void DriveVehicle(Vector2 move, bool brake, float dt)
        {
            float target = move.y > 0 ? vehicleSpeed * move.y : move.y < 0 ? -reverseSpeed : 0;
            float rate = brake ? acceleration * 3 : Mathf.Sign(target) != Mathf.Sign(speed) && Mathf.Abs(speed) > 0.1f ? acceleration * 2 : acceleration;
            speed = Mathf.MoveTowards(speed, brake ? 0 : target, rate * dt);
            steerInput = Mathf.MoveTowards(steerInput, move.x, 3 * dt);
            if (Mathf.Abs(speed) < 0.01f)
                return;
            float yawRate = speed / wheelBase * Mathf.Tan(steerInput * steering * Mathf.Deg2Rad) * Mathf.Rad2Deg;
            float nextHeading = heading + yawRate * dt;
            Vector3 forward = Quaternion.Euler(0, nextHeading, 0) * Vector3.forward;
            Vector3 from = transform.position, to = from + forward * speed * dt;
            // The Vehicle profile's radius covers the body, so the centre path is enough.
            if (grid.CanTraverse(Profile, from, to))
            {
                transform.position = to;
                heading = nextHeading;
            }
            else
            {
                speed = 0;
                SetStatus("Bump: the grid blocks the vehicle here.", 1.5f);
            }
        }

        private void FollowRoute(float moveSpeed, float turnRate, float dt)
        {
            float remaining = moveSpeed * dt;
            speed = moveSpeed;
            while (remaining > 0 && routeIndex < route.Count)
            {
                Vector3 position = transform.position, target = route[routeIndex];
                var flat = new Vector3(target.x - position.x, 0, target.z - position.z);
                float distance = flat.magnitude;
                if (distance > 1e-4f && turnRate > 0)
                    heading = Mathf.MoveTowardsAngle(heading, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, turnRate * dt);
                if (distance <= remaining)
                {
                    transform.position = new Vector3(target.x, position.y, target.z);
                    remaining -= distance;
                    routeIndex++;
                }
                else
                {
                    transform.position = position + flat / distance * remaining;
                    remaining = 0;
                }
            }
            if (routeIndex >= route.Count)
                Arrive();
        }

        // The vehicle steers toward the current segment and slows for sharp turns; position stays on the validated segments.
        private void FollowRouteVehicle(float dt)
        {
            if (routeIndex >= route.Count) { Arrive(); return; }
            Vector3 position = transform.position, target = route[routeIndex];
            var flat = new Vector3(target.x - position.x, 0, target.z - position.z);
            float wanted = flat.sqrMagnitude > 1e-6f ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : heading;
            heading = Mathf.MoveTowardsAngle(heading, wanted, 110 * dt);
            float alignment = Mathf.Cos(Mathf.DeltaAngle(heading, wanted) * Mathf.Deg2Rad);
            float left = RemainingDistance();
            float cruise = vehicleSpeed * 0.75f * Mathf.Clamp(alignment, 0.12f, 1) * Mathf.Clamp(left / 8, 0.25f, 1);
            speed = Mathf.MoveTowards(speed, cruise, acceleration * 1.5f * dt);
            float keep = speed;
            FollowRoute(Mathf.Max(0.3f, speed), 0, dt);
            speed = hasDestination ? keep : 0;
        }

        private void Arrive()
        {
            ClearRoute();
            speed = 0;
            SetStatus("Arrived.", 2);
        }

        private float RemainingDistance()
        {
            float total = 0;
            Vector3 previous = transform.position;
            for (int i = routeIndex; i < route.Count; i++)
            {
                total += Vector2.Distance(new Vector2(previous.x, previous.z), new Vector2(route[i].x, route[i].z));
                previous = route[i];
            }
            return total;
        }

        // ---------- Placement, ground contact and tracks ----------

        private void Place()
        {
            Vector3 position = transform.position;
            if (grid != null)
                position.y = grid.SampleHeight(position);
            else if (map != null && map.Terrain != null)
                position.y = map.Terrain.SampleHeight(position) + map.Terrain.GetPosition().y;
            transform.position = position;
            Quaternion yaw = Quaternion.Euler(0, heading, 0);
            if (body == BodyKind.Vehicle && grid != null)
            {
                Vector3 forward = yaw * Vector3.forward, right = yaw * Vector3.right;
                float front = grid.SampleHeight(position + forward * VehicleHalfLength);
                float back = grid.SampleHeight(position - forward * VehicleHalfLength);
                float rightSide = grid.SampleHeight(position + right * VehicleHalfWidth);
                float leftSide = grid.SampleHeight(position - right * VehicleHalfWidth);
                Vector3 tiltForward = (forward * (VehicleHalfLength * 2) + Vector3.up * (front - back)).normalized;
                Vector3 tiltRight = (right * (VehicleHalfWidth * 2) + Vector3.up * (rightSide - leftSide)).normalized;
                Quaternion tilted = Quaternion.LookRotation(tiltForward, Vector3.Cross(tiltForward, tiltRight));
                transform.rotation = Quaternion.Slerp(transform.rotation, tilted, 1 - Mathf.Exp(-12 * Time.deltaTime));
                float spin = speed * Time.deltaTime / 0.4f * Mathf.Rad2Deg;
                foreach (var wheel in wheels) wheel.Rotate(Vector3.right, spin, Space.Self);
            }
            else
                transform.rotation = yaw;
        }

        private void StampTracks()
        {
            if (body != BodyKind.Vehicle || !leaveTireTracks || groundSurface == null || grid == null)
                return;
            for (int i = 0; i < RearWheels.Length; i++)
            {
                Vector3 contact = transform.TransformPoint(RearWheels[i]);
                contact.y = grid.SampleHeight(contact);
                if (hasContacts && Vector2.Distance(new Vector2(contact.x, contact.z),
                        new Vector2(previousContacts[i].x, previousContacts[i].z)) > 0.02f)
                {
                    groundSurface.StampSegment(previousContacts[i], contact, TrackWidth);
                }
                if (!hasContacts || Vector2.Distance(new Vector2(contact.x, contact.z), new Vector2(previousContacts[i].x, previousContacts[i].z)) > 0.02f)
                    previousContacts[i] = contact;
            }
            hasContacts = true;
        }

        // ---------- Visuals ----------

        private Material Surface(Color color)
        {
            Material source = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
            var material = source != null ? new Material(source) : new Material(Shader.Find("Standard"));
            material.color = color;
            material.hideFlags = HideFlags.DontSave;
            materials.Add(material);
            return material;
        }

        private Transform Part(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, Vector3 euler = default)
        {
            var part = GameObject.CreatePrimitive(type);
            var collider = part.GetComponent<Collider>();
            collider.enabled = false; // clicks must reach the ground, not the tester
            Destroy(collider);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(euler);
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part.transform;
        }

        private void BuildBody()
        {
            if (visual != null)
                Destroy(visual.gameObject);
            wheels.Clear();
            lamps.Clear();
            visual = new GameObject(body == BodyKind.Vehicle ? "Vehicle" : "Character").transform;
            visual.SetParent(transform, false);
            var push = visual.gameObject.AddComponent<FoliageInteractor>();
            bool vehicle = body == BodyKind.Vehicle;
            push.Radius = vehicle ? vehiclePushRadius : characterPushRadius;
            push.Strength = vehicle ? vehiclePushStrength : characterPushStrength;
            push.Recovery = pushRecovery;
            if (body == BodyKind.Character)
            {
                Material coat = Surface(new Color(0.85f, 0.42f, 0.12f)), dark = Surface(new Color(0.12f, 0.13f, 0.15f));
                Part(PrimitiveType.Capsule, visual, new Vector3(0, 0.9f, 0), new Vector3(0.6f, 0.9f, 0.6f), coat);
                Part(PrimitiveType.Cube, visual, new Vector3(0, 1.5f, 0.24f), new Vector3(0.36f, 0.14f, 0.16f), dark);
                AddLamp(LightType.Point, new Vector3(0.25f, 1.2f, 0.2f), Vector3.zero, 1.4f, 6);
            }
            else
            {
                Material paint = Surface(new Color(0.38f, 0.42f, 0.3f)), dark = Surface(new Color(0.08f, 0.08f, 0.09f)),
                    glass = Surface(new Color(0.15f, 0.2f, 0.25f));
                Part(PrimitiveType.Cube, visual, new Vector3(0, 0.75f, 0), new Vector3(1.8f, 0.65f, 3.6f), paint);
                Part(PrimitiveType.Cube, visual, new Vector3(0, 1.35f, -0.25f), new Vector3(1.6f, 0.6f, 1.9f), glass);
                foreach (var x in new[] { -0.9f, 0.9f })
                    foreach (var z in new[] { -1.1f, 1.2f })
                        wheels.Add(Part(PrimitiveType.Cylinder, visual, new Vector3(x, 0.4f, z), new Vector3(0.8f, 0.15f, 0.8f), dark, new Vector3(0, 0, 90)));
                AddLamp(LightType.Spot, new Vector3(-0.55f, 0.85f, 1.85f), new Vector3(8, 0, 0), 9, 32);
                AddLamp(LightType.Spot, new Vector3(0.55f, 0.85f, 1.85f), new Vector3(8, 0, 0), 9, 32);
            }
        }

        private void AddLamp(LightType type, Vector3 position, Vector3 euler, float intensity, float range)
        {
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(visual, false);
            lamp.transform.localPosition = position;
            lamp.transform.localRotation = Quaternion.Euler(euler);
            lamp.type = type;
            lamp.color = new Color(1f, 0.88f, 0.7f);
            lamp.intensity = intensity;
            lamp.range = range;
            lamp.spotAngle = 65;
            lamp.shadows = LightShadows.None;
            lamp.enabled = lightsOn;
            lamps.Add(lamp);
        }

        private void BuildHelpers()
        {
            Shader unlit = Shader.Find("Sprites/Default");
            lineMaterial = new Material(unlit != null ? unlit : Shader.Find("Universal Render Pipeline/Unlit"));
            routeLine = Line("Route", 0.14f, false);
            marker = Line("Destination", 0.08f, true);
            aimLine = Line("Aim", 0.025f, false);
            var overlay = new GameObject("Grid Overlay");
            gridOverlay = overlay.AddComponent<MeshFilter>();
            overlay.AddComponent<MeshRenderer>().sharedMaterial = lineMaterial;
            gridOverlay.sharedMesh = new Mesh { name = "Grid Overlay", hideFlags = HideFlags.DontSave };
        }

        private LineRenderer Line(string name, float width, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.widthMultiplier = width;
            line.loop = loop;
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            return line;
        }

        private void UpdateHelpers()
        {
            if (routeLine == null)
                return;
            if (hasDestination && grid != null)
            {
                routeLine.positionCount = route.Count - routeIndex + 1;
                routeLine.SetPosition(0, transform.position + Vector3.up * 0.2f);
                for (int i = routeIndex; i < route.Count; i++)
                    routeLine.SetPosition(i - routeIndex + 1, new Vector3(route[i].x, grid.SampleHeight(route[i]) + 0.2f, route[i].z));
                routeLine.startColor = routeLine.endColor = new Color(0.3f, 0.9f, 1f, 0.9f);
                Circle(destination, new Color(0.3f, 0.9f, 1f, 1f));
            }
            else
            {
                routeLine.positionCount = 0;
                if (Time.time < rejectedUntil) Circle(rejectedPoint, new Color(1f, 0.25f, 0.2f, 1f));
                else marker.positionCount = 0;
            }
            UpdateGridOverlay();
            if (hasAim && combat != null)
            {
                Vector3 muzzle = Muzzle();
                aimLine.positionCount = 2;
                aimLine.SetPosition(0, muzzle);
                aimLine.SetPosition(1, muzzle + Vector3.ClampMagnitude(aimPoint - muzzle, 25));
                aimLine.startColor = new Color(1f, 0.6f, 0.2f, 0.7f);
                aimLine.endColor = aimEnemy != null ? new Color(1f, 0.2f, 0.15f, 0.9f) : new Color(1f, 0.6f, 0.2f, 0.1f);
            }
            else
                aimLine.positionCount = 0;
        }

        private void Circle(Vector3 center, Color color)
        {
            const int segments = 24;
            marker.positionCount = segments;
            marker.startColor = marker.endColor = color;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                var point = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 0.7f;
                point.y = (grid != null ? grid.SampleHeight(point) : center.y) + 0.15f;
                marker.SetPosition(i, point);
            }
        }

        // Nearby cells as the current body's profile sees them, in the Scene overlay's colours (MapNavDebug).
        private void UpdateGridOverlay()
        {
            var renderer = gridOverlay.GetComponent<MeshRenderer>();
            renderer.enabled = showGrid && grid != null;
            if (!renderer.enabled || !grid.TryGetCell(transform.position, out int cx, out int cz))
                return;
            if (overlayCell == new Vector2Int(cx, cz) && overlayActorVersion == grid.ObjectsVersion)
                return;
            overlayCell = new Vector2Int(cx, cz);
            overlayActorVersion = grid.ObjectsVersion;
            int reach = Mathf.CeilToInt(gridOverlayRadius / grid.CellSize);
            var cells = new RectInt(cx - reach, cz - reach, reach * 2 + 1, reach * 2 + 1);
            MapNavDebug.BuildMesh(gridOverlay.sharedMesh, grid, grid.GetView(Profile), gridOverlayMode, cells, 0.06f, 1, occupantScratch, 0.05f);
        }

        private void SetupCamera()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Play Tester Camera") { tag = "MainCamera" };
                camera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
                camera.farClipPlane = 1500;
            }
            // Post-processing on, so the map's volume (tonemapping, bloom on emissive bullets) shows in play.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset)
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            view = camera.GetComponent<MapPlayTesterCamera>();
            if (view == null)
                view = camera.gameObject.AddComponent<MapPlayTesterCamera>();
            view.target = transform;
            view.yaw = heading;
            view.SnapToTarget();
        }

        // ---------- HUD ----------

        private void SetStatus(string text, float seconds)
        {
            status = text;
            statusUntil = Time.time + seconds;
        }

        private void Reject(Vector3 point, string text)
        {
            rejectedPoint = point;
            rejectedUntil = Time.time + 1.5f;
            SetStatus(text, 3);
        }

        private bool OverHud(Vector2 screen) => showHud && hudRect.Contains(new Vector2(screen.x, Screen.height - screen.y));

        private void OnGUI()
        {
            if (!showHud)
                return;
            hud.Clear();
            hud.AppendLine($"<b>Map play tester — {body}</b>   (Tab: switch)");
            hud.AppendLine(body == BodyKind.Character
                ? "Mouse: facing · WASD/arrows move (camera-relative), Shift run"
                : "W/S throttle and reverse, A/D steer, Space brake");
            hud.AppendLine("Left click (hold): shoot at the cursor · Ctrl+left click: grid A* route · Right drag: orbit · Wheel: zoom");
            hud.AppendLine($"R reset · G grid overlay ({gridOverlayMode}, Shift+G next) · L lights · Esc cancel route · H hide");
            hud.AppendLine("Middle click / F: shock wave on foliage");
            Vector3 p = transform.position;
            hud.AppendLine($"Position {p.x:0.0}, {p.y:0.00}, {p.z:0.0}   Speed {Mathf.Abs(speed):0.0} m/s");
            if (combat != null)
                hud.AppendLine($"Enemies {combat.AliveCount}/{combat.Enemies.Count} · shots {combat.Shots}, hits {combat.Hits}, kills {combat.Kills}"
                    + (aimEnemy != null ? $" · aiming at {aimEnemy.name} ({aimEnemy.Health}/{aimEnemy.MaxHealth})" : ""));
            foreach (var turret in turrets)
            {
                if (turret == null)
                    continue;
                var target = turret.Target;
                string tracking = target != null
                    ? $"{target.name} at {Vector2.Distance(new Vector2(target.transform.position.x, target.transform.position.z), new Vector2(turret.transform.position.x, turret.transform.position.z)):0} m"
                    : "no target";
                hud.AppendLine($"{turret.name}: {tracking} · shots {turret.Shots}, kills {turret.Kills}");
            }
            if (map != null && map.Terrain != null)
                hud.AppendLine(GroundInfo(p));
            if (grid != null && grid.TryGetCell(p, out int cx, out int cz))
            {
                hud.AppendLine(MapNavDebug.Describe(grid, grid.GetView(Profile), cx, cz, occupantScratch));
                var objects = grid.Objects;
                if (objects != null && objects.TryFindNearest(p, MapNavKind.All, 3, out int nearest))
                {
                    var record = objects.Get(nearest);
                    hud.AppendLine($"Nearest {record.kind} '{record.label}' {objects.Distance(nearest, new Vector2(p.x, p.z)):0.0} m");
                }
            }
            if (hasDestination)
                hud.AppendLine($"Route: {RemainingDistance():0.0} m left, waypoint {routeIndex + 1}/{route.Count}");
            if (Time.time < statusUntil && status.Length > 0)
                hud.AppendLine(status);
            var style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, richText = true, fontSize = 13, wordWrap = true };
            style.padding = new RectOffset(10, 10, 8, 8);
            float height = style.CalcHeight(new GUIContent(hud.ToString()), 420);
            hudRect = new Rect(10, 10, 420, height);
            GUI.Box(hudRect, hud.ToString(), style);
        }

        private string GroundInfo(Vector3 p)
        {
            Terrain terrain = map.Terrain;
            TerrainData data = terrain.terrainData;
            Vector3 local = p - terrain.GetPosition();
            float u = Mathf.Clamp01(local.x / data.size.x), v = Mathf.Clamp01(local.z / data.size.z);
            string surface = "";
            if (data.alphamapLayers > 0)
            {
                int ax = Mathf.Min((int)(u * data.alphamapWidth), data.alphamapWidth - 1);
                int az = Mathf.Min((int)(v * data.alphamapHeight), data.alphamapHeight - 1);
                float[,,] weights = data.GetAlphamaps(ax, az, 1, 1);
                int best = 0;
                for (int i = 1; i < data.alphamapLayers; i++) if (weights[0, 0, i] > weights[0, 0, best]) best = i;
                TerrainLayer layer = data.terrainLayers.Length > best ? data.terrainLayers[best] : null;
                surface = $", {(layer != null ? layer.name : $"layer {best}")} {weights[0, 0, best] * 100:0}%";
            }
            string road = "";
            foreach (MapRoad r in roads)
                if (r != null && r.Covers(new Vector2(p.x, p.z))) { road = $", on road '{r.name}'"; break; }
            return $"Ground slope {data.GetSteepness(u, v):0.0}°{surface}{road}";
        }
    }
}
