using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Something that pulls items in: items within <see cref="Radius"/> of its <see cref="Point"/> fly to it once they may
    /// be picked up. Players get one when they join (<see cref="CharacterManager.AddCollector"/>). With a receiver (the
    /// player's backpack) what it catches goes there, and it only pulls items the receiver has room for.
    /// </summary>
    public sealed class ItemCollector
    {
        private readonly Transform owner;
        private readonly Vector3 offset;
        private readonly IItemReceiver receiver;

        public ItemCollector(Transform owner, Vector3 offset, float radius, IItemReceiver receiver = null)
        {
            this.owner = owner;
            this.offset = offset;
            this.receiver = receiver;
            Radius = radius;
        }

        /// <summary>Meters the magnet reaches.</summary>
        public float Radius { get; }
        public bool Active => owner != null && owner.gameObject.activeInHierarchy && Radius > 0;
        /// <summary>Where items fly to: the owner's position plus the offset (the middle of the body).</summary>
        public Vector3 Point => owner.position + offset;
        /// <summary>Items this collector picked up, and the sum of their values.</summary>
        public int PickedUp { get; private set; }
        public int Value { get; private set; }

        /// <summary>True when it may pull an item of <paramref name="kind"/> (its receiver, if any, has room for one).</summary>
        public bool Accepts(ItemDefinition kind) => receiver == null || receiver.CanAccept(kind, 1);

        /// <summary>An item of <paramref name="kind"/> reached it: into the receiver, and counted. False when the receiver refused it.</summary>
        internal bool Took(ItemDefinition kind)
        {
            if (receiver != null && receiver.Receive(kind, 1) < 1)
                return false;
            PickedUp++;
            Value += kind.Value;
            return true;
        }
    }

    /// <summary>
    /// The players and what they collect with. The first player to join is the <see cref="LocalPlayer"/>, and its
    /// transform the <see cref="Anchor"/> monsters spawn around (tests may set the anchor to any transform).
    /// When Play starts the scene's <see cref="PlayerSpawnPoint"/> brings the local player (<see cref="SpawnLocalPlayer"/>),
    /// unless the scene already has a player placed in it.
    /// </summary>
    public sealed class CharacterManager : GameManager
    {
        private readonly List<Player> players = new List<Player>();
        private readonly List<ItemCollector> collectors = new List<ItemCollector>();
        private Transform anchor;

        public IReadOnlyList<Player> Players => players;
        public IReadOnlyList<ItemCollector> Collectors => collectors;
        public Player LocalPlayer => players.Count > 0 ? players[0] : null;

        /// <summary>Where monsters spawn around and shots from nobody in particular come from (the local player by default).</summary>
        public Transform Anchor
        {
            get => anchor != null ? anchor : LocalPlayer != null ? LocalPlayer.transform : null;
            set => anchor = value;
        }

        protected internal override void Initialize()
        {
            // The world starting in Play is the scene's entry point: the one place that looks the spawn points up.
            if (Application.isPlaying && Object.FindAnyObjectByType<Player>() == null)
                SpawnLocalPlayer(Object.FindObjectsByType<PlayerSpawnPoint>(FindObjectsInactive.Exclude));
        }

        /// <summary>
        /// The local player, brought in at the first of <paramref name="points"/> (a warning when there are several, none
        /// when there are none). Null when no player came in.
        /// </summary>
        public Player SpawnLocalPlayer(IReadOnlyList<PlayerSpawnPoint> points)
        {
            if (points == null || points.Count == 0)
                return null;
            if (points.Count > 1)
                Debug.LogWarning($"{points.Count} Player Spawn Points in the scene: the player comes in at '{points[0].name}'.", points[0]);
            return points[0].Spawn(World);
        }

        /// <summary>Adds <paramref name="player"/> to this world.</summary>
        public void Add(Player player)
        {
            if (player == null || players.Contains(player))
                return;
            players.Add(player);
            player.World = World;
        }

        public void Remove(Player player)
        {
            if (!players.Remove(player) || player == null)
                return;
            if (player.Collector != null)
                RemoveCollector(player.Collector);
            if (player.World == World)
                player.World = null;
        }

        /// <summary>A magnet on <paramref name="owner"/> putting what it catches into <paramref name="receiver"/> (see <see cref="ItemCollector"/>).</summary>
        public ItemCollector AddCollector(Transform owner, Vector3 offset, float radius, IItemReceiver receiver = null)
        {
            var collector = new ItemCollector(owner, offset, radius, receiver);
            collectors.Add(collector);
            return collector;
        }

        public void RemoveCollector(ItemCollector collector) => collectors.Remove(collector);

        /// <summary>
        /// The active collector whose magnet reaches <paramref name="point"/> and is nearest, or null. With
        /// <paramref name="kind"/>, only collectors that accept it.
        /// </summary>
        public ItemCollector CollectorFor(Vector3 point, ItemDefinition kind = null)
        {
            ItemCollector best = null;
            float bestDistance = float.MaxValue;
            foreach (var collector in collectors)
            {
                if (!collector.Active || (kind != null && !collector.Accepts(kind)))
                    continue;
                float distance = (collector.Point - point).sqrMagnitude;
                if (distance <= collector.Radius * collector.Radius && distance < bestDistance)
                {
                    best = collector;
                    bestDistance = distance;
                }
            }
            return best;
        }

        protected internal override void Shutdown()
        {
            foreach (var player in players)
                if (player != null && player.World == World)
                    player.World = null;
            players.Clear();
            collectors.Clear();
        }
    }
}
