using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// Opening wrecks on the <see cref="Player"/>: the wreck under the cursor lights up, a left click on it opens it when
    /// within reach (<see cref="LootSettings.Reach"/>) or walks there first, and the open one closes when the player walks
    /// off, it goes, or Esc is pressed. While the cursor is on a wreck the click is its own (<see cref="IClickClaimer"/>): the
    /// gun holds fire. The loot window shows <see cref="Current"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerLooting : MonoBehaviour, IPlayerCommandHandler, IClickClaimer
    {
        // A click on the ground this close to a wreck counts as on it (wrecks are small from above).
        private const float HoverSnap = 0.8f;
        // The open wreck closes past this many times the reach.
        private const float CloseFactor = 1.5f;
        private const float RayLength = 300;

        private readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly IComparer<RaycastHit> nearestFirst = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));
        private Player owner;
        private ApproachOrder approach;
        private ILootable hovered, pending, current;
        private bool clickHeld;

        private Player Owner => owner != null ? owner : owner = GetComponent<Player>();
        private ApproachOrder Approach => approach ??= new ApproachOrder(Owner);
        private GameWorld World => Owner != null ? Owner.World : null;
        private float Reach => World != null ? World.LootSettings.Reach : 2.2f;

        /// <summary>The wreck under the cursor, or null.</summary>
        public ILootable Hovered => Alive(hovered) ? hovered : null;
        /// <summary>The open wreck, or null.</summary>
        public ILootable Current => Alive(current) ? current : null;
        public bool IsOpen => Current != null;
        /// <summary>The wreck the player walks to, to open it on arrival (null: none).</summary>
        public ILootable Pending => Alive(pending) ? pending : null;
        public bool ClaimsClick => Hovered != null || clickHeld;

        public event Action<ILootable> Opened;
        public event Action Closed;

        public void Handle(in PlayerCommands commands, Ray? cursorRay)
        {
            if (!commands.fire && !commands.interact)
                clickHeld = false;
            SetHovered(Find(cursorRay));
            if (commands.interact && Hovered != null)
            {
                clickHeld = true;
                Request(Hovered);
            }
            if (commands.cancelRoute)
            {
                CancelPending();
                Close();
            }
            else if (Pending != null && (commands.move != Vector2.zero || commands.roll))
                CancelPending();
            TickPending();
            KeepOpen();
        }

        /// <summary>Opens <paramref name="target"/> now when within reach, else walks there and opens it on arrival.</summary>
        public void Request(ILootable target)
        {
            if (!Alive(target))
                return;
            if (Approach.Within(target.Center, Reach))
            {
                CancelPending();
                Open(target);
                return;
            }
            if (Approach.Start(target.Center, Reach))
                pending = target;
            else
                Owner.Status.Show("거기까지 갈 수 없습니다.", 1.8f);
        }

        /// <summary>Shows <paramref name="target"/> in the loot window (closing any other).</summary>
        public void Open(ILootable target)
        {
            if (!Alive(target) || target == current)
                return;
            Close();
            current = target;
            Opened?.Invoke(target);
        }

        public void Close()
        {
            if (current == null)
                return;
            current = null;
            Closed?.Invoke();
        }

        private void CancelPending()
        {
            pending = null;
            Approach.Cancel();
        }

        private void TickPending()
        {
            if (pending == null)
                return;
            if (!Alive(pending))
            {
                CancelPending();
                return;
            }
            switch (Approach.Tick())
            {
                case ApproachOrder.Progress.Arrived:
                    ILootable arrived = pending;
                    pending = null;
                    Open(arrived);
                    break;
                case ApproachOrder.Progress.Failed:
                case ApproachOrder.Progress.None:
                    pending = null;
                    break;
            }
        }

        private void KeepOpen()
        {
            if (current != null && (!Alive(current) || !Approach.Within(current.Center, Reach * CloseFactor)))
                Close();
        }

        private void SetHovered(ILootable next)
        {
            if (next == hovered)
                return;
            if (Alive(hovered))
                hovered.SetHighlighted(false);
            hovered = next;
            if (Alive(hovered))
                hovered.SetHighlighted(true);
        }

        // The wreck the cursor is on: the first collider along the ray that belongs to one, else a wreck close to where the
        // ray meets the ground.
        private ILootable Find(Ray? ray)
        {
            if (!ray.HasValue || World == null)
                return null;
            int count = Physics.RaycastNonAlloc(ray.Value, hits, RayLength, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(hits, 0, count, nearestFirst);
            for (int i = 0; i < count; i++)
            {
                Collider hit = hits[i].collider;
                if (hit.transform.IsChildOf(transform))
                    continue;
                ILootable lootable = hit.GetComponentInParent<ILootable>();
                if (Alive(lootable))
                    return lootable;
                if (hit.isTrigger)
                    continue;
                return World.Loot.Nearest(hits[i].point, HoverSnap);
            }
            return null;
        }

        private static bool Alive(ILootable lootable) =>
            lootable != null && !(lootable is Object unity && unity == null) && lootable.Available;

        private void OnDisable()
        {
            SetHovered(null);
            CancelPending();
            Close();
        }
    }
}
