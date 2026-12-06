using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Handles farming mode interactions on the <see cref="Player"/>: crop selection (Q/E or HUD),
    /// tile hovering, context-sensitive mouse actions (Plant / Water / Harvest / Pull), automatic
    /// walk-to-tile via <see cref="RouteFollower"/> when out of reach, animation timing, and the
    /// ground <see cref="FarmOverlay"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFarming : MonoBehaviour, IPlayerCommandHandler
    {
        private const float ActionCommitShare = 0.45f;

        private Player owner;
        private FarmOverlay overlay;
        private FarmManager subscribedFarm;

        private int selectedCropIndex;
        private Vector2Int? hoveredCell;
        private FarmabilityReason hoveredReason = FarmabilityReason.OutOfBounds;
        private FarmActionKind hoveredAction = FarmActionKind.None;

        // Queued order when the player clicked a tile beyond InteractReach.
        private bool hasPendingOrder;
        private Vector2Int pendingCell;
        private FarmActionKind pendingAction;
        private CropDefinition pendingCrop;

        // Active animation state.
        private bool performingAction;
        private FarmActionKind activeAction;
        private Vector2Int activeCell;
        private CropDefinition activeCrop;
        private float actionElapsed, actionDuration;
        private bool actionCommitted;

        private Player Owner => owner != null ? owner : owner = GetComponent<Player>();
        public FarmManager Farm => Owner != null && Owner.World != null ? Owner.World.Farm : null;
        public bool IsFarmingMode => Owner != null && Owner.Mode == PlayerMode.Farming;
        public bool IsPerformingAction => performingAction;
        public FarmActionKind ActiveAction => performingAction ? activeAction : FarmActionKind.None;
        public float ActionProgress => performingAction && actionDuration > 0.001f ? Mathf.Clamp01(actionElapsed / actionDuration) : 0f;
        public Vector3 ActiveTileCenter => Farm != null ? Farm.CellToWorld(activeCell) : transform.position;

        public Vector2Int? HoveredCell => hoveredCell;
        public FarmabilityReason HoveredReason => hoveredReason;
        public FarmActionKind HoveredAction => hoveredAction;
        public IFarmTile HoveredTile => hoveredCell.HasValue && Farm != null && Farm.TryGetTile(hoveredCell.Value, out IFarmTile tile) ? tile : null;

        public int SelectedCropIndex
        {
            get
            {
                FarmManager farm = Farm;
                int count = farm != null ? farm.Crops.Count : 0;
                if (count == 0)
                    return 0;
                selectedCropIndex = ((selectedCropIndex % count) + count) % count;
                return selectedCropIndex;
            }
        }

        public CropDefinition SelectedCrop
        {
            get
            {
                FarmManager farm = Farm;
                if (farm == null || farm.Crops.Count == 0)
                    return null;
                return farm.Crops[SelectedCropIndex];
            }
        }

        public void SelectCrop(int index)
        {
            FarmManager farm = Farm;
            if (farm == null || farm.Crops.Count == 0)
                return;
            int count = farm.Crops.Count;
            selectedCropIndex = ((index % count) + count) % count;
            Owner.Status.Show($"Seed: {SelectedCrop.DisplayName}", 1.5f);
        }

        public void Handle(in PlayerCommands commands, Ray? cursorRay)
        {
            EnsureFarmSubscription();
            if (!IsFarmingMode)
            {
                hoveredCell = null;
                hoveredAction = FarmActionKind.None;
                return;
            }

            if (commands.prevCrop) SelectCrop(SelectedCropIndex - 1);
            if (commands.nextCrop) SelectCrop(SelectedCropIndex + 1);

            if (commands.cancelRoute || commands.roll || commands.move != Vector2.zero)
                CancelAll();

            UpdateHover(cursorRay);

            // A click on a wreck opens it instead (the looting part claims it).
            if (Owner.ClickClaimed())
                return;
            if (commands.farmPrimary && hoveredCell.HasValue)
                TryRequestAction(hoveredCell.Value, secondary: false);
            else if (commands.farmSecondary && hoveredCell.HasValue)
                TryRequestAction(hoveredCell.Value, secondary: true);
        }

        /// <summary>Advances pending walk-to-tile orders and active farming action timers.</summary>
        public void Tick(float dt, PlayerBody body)
        {
            EnsureFarmSubscription();
            if (!IsFarmingMode)
            {
                CancelAll(body);
                overlay?.Hide();
                return;
            }

            if (performingAction)
            {
                actionElapsed += dt;
                if (!actionCommitted && actionElapsed >= actionDuration * ActionCommitShare)
                {
                    actionCommitted = true;
                    CommitActiveAction();
                }
                if (actionElapsed >= actionDuration)
                {
                    performingAction = false;
                    activeAction = FarmActionKind.None;
                }
            }
            else if (hasPendingOrder)
            {
                TickPendingOrder(body);
            }

            RefreshOverlay();
        }

        /// <summary>Cancels any pending walk order and active farming animation.</summary>
        public void CancelAll(PlayerBody body = null)
        {
            hasPendingOrder = false;
            if (performingAction)
            {
                performingAction = false;
                activeAction = FarmActionKind.None;
                (body ?? GetComponent<PlayerBody>())?.CancelFarmAction();
            }
        }

        private void TryRequestAction(Vector2Int cell, bool secondary)
        {
            FarmManager farm = Farm;
            if (farm == null)
                return;

            FarmActionKind action = secondary ? farm.ResolveSecondaryAction(cell) : farm.ResolvePrimaryAction(cell);
            if (action == FarmActionKind.None)
            {
                FarmabilityReason reason = farm.EvaluateCell(cell);
                if (reason != FarmabilityReason.Farmable)
                    Owner.Status.Show($"Cannot farm here ({reason}).", 1.8f);
                else if (farm.TryGetTile(cell, out IFarmTile tile) && tile.HasCrop && tile.Watered && !tile.IsMature)
                    Owner.Status.Show($"{tile.Crop.DisplayName} is watered ({tile.GrowthProgress * 100f:0}%).", 1.8f);
                return;
            }

            CropDefinition crop = action == FarmActionKind.Plant ? SelectedCrop : null;
            if (IsWithinReach(cell, farm))
            {
                hasPendingOrder = false;
                Owner.ClearRoute();
                StartAction(cell, action, crop, GetComponent<PlayerBody>());
                return;
            }

            // Walk close to the tile using the existing A* RouteFollower, then act upon arrival.
            Vector3 tileCenter = farm.CellToWorld(cell);
            Vector3 fromTile = transform.position - tileCenter;
            fromTile.y = 0f;
            Vector3 approachDir = fromTile.sqrMagnitude > 1e-4f ? fromTile.normalized : -transform.forward;
            Vector3 approachPoint = tileCenter + approachDir * Mathf.Max(0.6f, farm.InteractReach * 0.72f);
            if (Owner.Motor != null && Owner.Motor.HasGrid)
            {
                if (!Owner.SetDestination(approachPoint))
                {
                    Owner.Status.Show("Cannot reach that tile.", 1.8f);
                    return;
                }
            }
            hasPendingOrder = true;
            pendingCell = cell;
            pendingAction = action;
            pendingCrop = crop;
        }

        private void TickPendingOrder(PlayerBody body)
        {
            FarmManager farm = Farm;
            if (farm == null)
            {
                hasPendingOrder = false;
                return;
            }

            if (IsWithinReach(pendingCell, farm))
            {
                hasPendingOrder = false;
                Owner.ClearRoute();
                StartAction(pendingCell, pendingAction, pendingCrop, body);
                return;
            }

            // Route finished without getting within reach (e.g., blocked).
            if (Owner.Route == null || !Owner.Route.Active)
                hasPendingOrder = false;
        }

        private bool IsWithinReach(Vector2Int cell, FarmManager farm)
        {
            Vector3 center = farm.CellToWorld(cell);
            Vector2 delta = new Vector2(center.x - transform.position.x, center.z - transform.position.z);
            return delta.magnitude <= farm.InteractReach;
        }

        private void StartAction(Vector2Int cell, FarmActionKind action, CropDefinition crop, PlayerBody body)
        {
            performingAction = true;
            activeAction = action;
            activeCell = cell;
            activeCrop = crop;
            actionElapsed = 0f;
            actionCommitted = false;
            actionDuration = body != null ? body.PlayFarmAction(action) : 0.6f;
            if (actionDuration <= 0.01f)
            {
                actionCommitted = true;
                CommitActiveAction();
                performingAction = false;
                activeAction = FarmActionKind.None;
            }
        }

        private void CommitActiveAction()
        {
            FarmManager farm = Farm;
            if (farm == null)
                return;

            if (!farm.TryPerform(activeAction, activeCell, activeCrop))
                return;

            switch (activeAction)
            {
                case FarmActionKind.Clear:
                    Owner.Status.Show("Cleared plot (ready to plant).", 1.8f);
                    break;
                case FarmActionKind.Plant:
                    Owner.Status.Show($"Planted {activeCrop?.DisplayName ?? "crop"}.", 1.8f);
                    break;
                case FarmActionKind.Water:
                    Owner.Status.Show("Watered crop.", 1.5f);
                    break;
                case FarmActionKind.Harvest:
                    Owner.Status.Show("Harvested!", 2f);
                    break;
                case FarmActionKind.Pull:
                    Owner.Status.Show("Cleared tile.", 1.5f);
                    break;
            }
            overlay?.MarkDirty();
        }

        private void UpdateHover(Ray? cursorRay)
        {
            FarmManager farm = Farm;
            if (farm == null || !cursorRay.HasValue)
            {
                hoveredCell = null;
                hoveredAction = FarmActionKind.None;
                return;
            }

            if (TryRaycastGround(cursorRay.Value, out Vector3 hitPoint))
            {
                Vector2Int cell = farm.WorldToCell(hitPoint);
                hoveredCell = cell;
                hoveredReason = farm.EvaluateCell(cell);
                hoveredAction = farm.ResolvePrimaryAction(cell);
            }
            else
            {
                hoveredCell = null;
                hoveredAction = FarmActionKind.None;
            }
        }

        private bool TryRaycastGround(Ray ray, out Vector3 point)
        {
            if (Physics.Raycast(ray, out RaycastHit hit, 2000f, ~0, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                return true;
            }
            var plane = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));
            if (plane.Raycast(ray, out float enter) && enter > 0f && enter < 2000f)
            {
                point = ray.GetPoint(enter);
                return true;
            }
            point = default;
            return false;
        }

        private void RefreshOverlay()
        {
            FarmManager farm = Farm;
            if (farm == null)
                return;
            overlay ??= new FarmOverlay();
            overlay.Refresh(farm, transform.position, hoveredCell, hoveredAction, hoveredReason);
        }

        private void EnsureFarmSubscription()
        {
            FarmManager farm = Farm;
            if (farm == subscribedFarm)
                return;
            if (subscribedFarm != null)
                subscribedFarm.TileChanged -= OnFarmTileChanged;
            subscribedFarm = farm;
            if (subscribedFarm != null)
                subscribedFarm.TileChanged += OnFarmTileChanged;
        }

        private void OnFarmTileChanged(IFarmTile _) => overlay?.MarkDirty();

        private void OnDisable()
        {
            CancelAll();
            overlay?.Hide();
        }

        private void OnDestroy()
        {
            if (subscribedFarm != null)
                subscribedFarm.TileChanged -= OnFarmTileChanged;
            overlay?.Dispose();
            overlay = null;
        }
    }
}
