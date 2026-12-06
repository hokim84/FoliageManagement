using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Approaches a building on the ground while its blaster tracks the player. Killed, it slumps over, frozen and burnt dark.</summary>
    [DisallowMultipleComponent]
    public sealed class RobotSphereEnemy : MonsterBehavior, IGunHolder
    {
        public const string MovingParameter = "Moving";
        public const string RollingParameter = "Rolling";
        public const string IdleState = "Idle", WalkState = "Walk", FoldState = "Fold", RollState = "Roll", UnfoldState = "Unfold";

        private static readonly int Moving = Animator.StringToHash(MovingParameter), Rolling = Animator.StringToHash(RollingParameter);
        [SerializeField] private Animator animator;
        [SerializeField] private CapsuleCollider hitbox;
        [SerializeField] private Transform blaster, barrel, muzzle;
        [SerializeField] private GunDefinition gunDefinition;
        [SerializeField, Tooltip("The bullet prefab its blaster fires. Empty: a default bullet.")] private BulletModel bullet;
        [SerializeField, Min(1)] private float attackRange = 28;
        [SerializeField, Min(0.1f)] private float rollSpeed = 4.5f;

        private readonly RaycastHit[] sightHits = new RaycastHit[20];
        private Monster owner;
        private RouteFollower route;
        private Gun gun;
        private Vector3 lastGoal;
        private float replanAt, lane, recoil;
        private bool traveling, rollRequested;
        private Vector3 barrelRest;
        private Player player;
        // The wreck's look: the renderers' own materials, and darkened copies made on the first death.
        private Renderer[] renderers;
        private Material[][] ownMaterials, burntMaterials;
        private bool wrecked;

        public int Shots => gun?.Shots ?? 0;
        internal override Vector3 Center => hitbox.transform.TransformPoint(hitbox.center);
        Transform IGunHolder.transform => owner.transform;

        internal override void Bind(Monster monster)
        {
            owner = monster;
            WorldGround ground = owner.World.Ground;
            route = new RouteFollower(new GridMotor(null, ground.Grid, ground.Profile), new StatusLine());
            lane = Random.Range(-1.75f, 1.75f);
            animator.applyRootMotion = false;
            barrelRest = barrel.localPosition;
        }

        internal override void Revive()
        {
            gun = new Gun(gunDefinition, this, bullet);
            route.Clear();
            replanAt = 0;
            traveling = rollRequested = false;
            recoil = 0;
            barrel.localPosition = barrelRest;
            animator.speed = 1;
            animator.Rebind();
            animator.Update(0);
            if (wrecked)
            {
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null)
                        renderers[i].sharedMaterials = ownMaterials[i];
                wrecked = false;
            }
        }

        internal override void ShowWreck()
        {
            route.Clear();
            traveling = rollRequested = false;
            animator.SetBool(Moving, false);
            animator.SetBool(Rolling, false);
            animator.speed = 0;
            // Slumped forward and to one side, sunk a little into the ground.
            transform.localRotation = Quaternion.Euler(Random.Range(24f, 34f), 0, Random.Range(-22f, 22f));
            transform.localPosition = Vector3.down * 0.18f;
            if (renderers == null)
                MakeBurntMaterials();
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null)
                    renderers[i].sharedMaterials = burntMaterials[i];
            wrecked = true;
        }

        private void MakeBurntMaterials()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            ownMaterials = new Material[renderers.Length][];
            burntMaterials = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++)
            {
                ownMaterials[i] = renderers[i].sharedMaterials;
                burntMaterials[i] = new Material[ownMaterials[i].Length];
                for (int k = 0; k < ownMaterials[i].Length; k++)
                    burntMaterials[i][k] = Burnt(ownMaterials[i][k]);
            }
        }

        private static Material Burnt(Material source)
        {
            if (source == null)
                return null;
            var copy = new Material(source) { name = source.name + " (Burnt)", hideFlags = HideFlags.DontSave };
            foreach (string property in new[] { "_BaseColor", "_Color" })
                if (copy.HasProperty(property))
                    copy.SetColor(property, copy.GetColor(property) * new Color(0.28f, 0.26f, 0.25f, 1));
            if (copy.HasProperty("_EmissionColor"))
                copy.SetColor("_EmissionColor", Color.black);
            return copy;
        }

        private void OnDestroy()
        {
            if (burntMaterials == null)
                return;
            foreach (var set in burntMaterials)
                foreach (var material in set)
                    GameWorld.Remove(material);
        }

        internal override void Move(float dt)
        {
            player = owner.World.Characters.LocalPlayer;
            Vector3 from = owner.transform.position;
            traveling = false;
            rollRequested = false;
            MapPrefabPlacement home = owner.World.Monsters.Home;
            if (home == null)
                return;

            Vector3 entrance = home.EntrancePosition;
            Vector3 outward = Vector3.ProjectOnPlane(home.EntranceForward, Vector3.up).normalized;
            Vector3 goal = entrance + outward * 2 + Vector3.Cross(Vector3.up, outward) * lane;
            Vector3 toGoal = Vector3.ProjectOnPlane(goal - from, Vector3.up);
            if (toGoal.sqrMagnitude < 0.36f)
            {
                route.Clear();
                return;
            }

            WorldGround ground = owner.World.Ground;
            bool useGrid = ground.Grid != null;
            if (useGrid)
            {
                route.ReplanIfBlocked(from);
                if (owner.World.Now >= replanAt && (!route.Active || (lastGoal - goal).sqrMagnitude > 0.25f))
                {
                    route.Clear();
                    if (route.PlanTo(from, goal) && route.Remaining(from) < 0.1f)
                        route.Clear();
                    lastGoal = goal;
                    replanAt = owner.World.Now + 1;
                }
            }

            traveling = !useGrid || route.Active;
            if (!traveling)
                return;
            rollRequested = !PlayerInRange(attackRange + (animator.GetBool(Rolling) ? 0 : 3));

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            bool rolling = state.IsName(RollState);
            if (state.IsName(FoldState) || state.IsName(UnfoldState) || (rolling && !rollRequested))
                return;

            Vector3 direction = useGrid ? route.DirectionFrom(from) : toGoal.normalized;
            float step = (rolling ? rollSpeed : owner.Definition.WanderSpeed) * dt;
            if (useGrid && !ground.CanMove(from, from + direction * Mathf.Min(step, 0.1f)))
            {
                route.Clear();
                traveling = rollRequested = false;
                return;
            }
            if (useGrid)
            {
                route.Advance(owner.transform, step);
                if (!route.Active)
                    replanAt = owner.World.Now + 2;
            }
            else
                owner.transform.position = from + Vector3.ClampMagnitude(toGoal, step);

            if (direction.sqrMagnitude > 1e-5f)
                owner.transform.rotation = Quaternion.RotateTowards(owner.transform.rotation, Quaternion.LookRotation(direction), 540 * dt);
        }

        internal override void Act(float dt)
        {
            animator.SetBool(Moving, traveling);
            animator.SetBool(Rolling, rollRequested);
            gun.Tick(dt);
            recoil = Mathf.MoveTowards(recoil, 0, dt * 0.55f);
            barrel.localPosition = barrelRest - Vector3.forward * recoil;

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            bool open = state.IsName(IdleState) || state.IsName(WalkState);
            blaster.gameObject.SetActive(open);
            if (!open)
                return;

            Vector3 aim = PlayerInRange(attackRange) ? player.Center - blaster.position : owner.transform.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(aim.normalized, Vector3.up)) > 0.99f ? owner.transform.forward : Vector3.up;
            if (aim.sqrMagnitude > 1e-6f)
                blaster.rotation = Quaternion.RotateTowards(blaster.rotation, Quaternion.LookRotation(aim, up), 400 * dt);

            if (!rollRequested && PlayerInRange(Mathf.Min(attackRange, gun.Projectile.Range)) && gun.Ready)
            {
                Vector3 shot = player.Center - muzzle.position;
                if (Vector3.Angle(muzzle.forward, shot) <= 5 && ClearShot(shot)
                    && gun.TryFire(owner.World, muzzle.position, shot))
                    recoil = 0.06f;
            }
        }

        private bool PlayerInRange(float range) => player != null && player.isActiveAndEnabled
            && (player.Center - Center).sqrMagnitude <= range * range;

        private bool ClearShot(Vector3 shot)
        {
            int count = Physics.RaycastNonAlloc(muzzle.position, shot.normalized, sightHits, shot.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = sightHits[i].collider.transform;
                if (!hit.IsChildOf(owner.transform) && !hit.IsChildOf(player.transform))
                    return false;
            }
            return count < sightHits.Length;
        }
    }
}
