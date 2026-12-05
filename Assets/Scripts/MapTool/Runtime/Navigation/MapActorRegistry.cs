using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The moving <see cref="INaviActor"/>s on a <see cref="MapObjectIndex"/>: their ids, the outline each was last put on
    /// the map with, and <see cref="MapObjectIndex.IgnoreActor"/> scopes. Runtime only. It reports every change to its
    /// index through the callback, which bumps the index's version and raises <see cref="MapObjectIndex.Changed"/>.
    /// </summary>
    internal sealed class MapActorRegistry
    {
        private sealed class Entry
        {
            public int id;
            public INaviActor actor;
            public MapNavOccupant occupant;
            /// <summary>Open ignore scopes; while above 0 it blocks nobody.</summary>
            public int ignored;
        }

        /// <summary>Reports an outline change and whether it affects routes or needs to be restamped.</summary>
        public delegate void ChangeHandler(int id, Rect area, bool moved, bool affectsRoutes, bool restamp);

        private readonly List<Entry> entries = new List<Entry>();
        private readonly Func<int> firstId;
        private readonly ChangeHandler changed;
        private int nextSerial;

        /// <param name="firstId">The index's baked object count: actor ids start there.</param>
        public MapActorRegistry(Func<int> firstId, ChangeHandler changed)
        {
            this.firstId = firstId;
            this.changed = changed;
        }

        public int Count
        {
            get
            {
                Prune();
                return entries.Count;
            }
        }

        public bool Contains(int id) => FindById(id) != null;

        public bool TryGet(int id, out INaviActor actor, out MapNavOccupant occupant)
        {
            var entry = FindById(id);
            actor = entry?.actor;
            occupant = entry?.occupant ?? default;
            return entry != null;
        }

        public INaviActor ActorOf(int id) => FindById(id)?.actor;

        public int IdOf(INaviActor actor) => Find(actor)?.id ?? -1;

        public bool TryGetOccupant(INaviActor actor, out MapNavOccupant occupant)
        {
            var entry = Find(actor);
            occupant = entry?.occupant ?? default;
            return entry != null;
        }

        /// <summary>Adds the actor (it gets an id) or moves its outline; nothing when the outline is unchanged. A destroyed actor is removed.</summary>
        public void Update(INaviActor actor, bool blocksMovement)
        {
            if (actor == null)
                throw new ArgumentNullException(nameof(actor));
            if (IsDestroyed(actor))
            {
                Remove(actor);
                return;
            }
            Prune();
            var entry = Find(actor);
            var occupant = ToOccupant(actor, entry?.occupant.label, blocksMovement);
            bool affectsRoutes = occupant.blocks || (entry?.occupant.blocks ?? false);
            Rect area;
            if (entry == null)
            {
                entry = new Entry { id = firstId() + nextSerial++, actor = actor, occupant = occupant };
                entries.Add(entry);
                area = occupant.Bounds(0);
            }
            else
            {
                if (SameOutline(entry.occupant, occupant))
                    return;
                area = MapObjectIndex.Union(entry.occupant.Bounds(0), occupant.Bounds(0));
                entry.occupant = occupant;
            }
            changed(entry.id, area, true, affectsRoutes, affectsRoutes && entry.ignored == 0);
        }

        public bool Remove(INaviActor actor)
        {
            if (actor == null)
                return false;
            for (int i = 0; i < entries.Count; i++)
                if (ReferenceEquals(entries[i].actor, actor))
                {
                    RemoveAt(i);
                    return true;
                }
            return false;
        }

        /// <summary>Opens an ignore scope; false when the actor is not on the map.</summary>
        public bool BeginIgnore(INaviActor actor)
        {
            var entry = Find(actor);
            if (entry == null)
                return false;
            if (entry.ignored++ == 0 && entry.occupant.blocks)
                changed(entry.id, entry.occupant.Bounds(0), false, true, true);
            return true;
        }

        public void EndIgnore(INaviActor actor)
        {
            var entry = Find(actor);
            if (entry != null && entry.ignored > 0 && --entry.ignored == 0 && entry.occupant.blocks)
                changed(entry.id, entry.occupant.Bounds(0), false, true, true);
        }

        public bool AnyWithin(Vector3 world, float radius, bool markersOnly = false)
        {
            if (!markersOnly)
                Prune();
            var point = new Vector2(world.x, world.z);
            foreach (var entry in entries)
                if ((!markersOnly || !entry.occupant.blocks) && !IsDestroyed(entry.actor) && entry.occupant.Distance(point) <= radius)
                    return true;
            return false;
        }

        /// <summary>Actors of the given kinds within the radius, nearest first. Clears <paramref name="results"/>.</summary>
        public int GetInRadius(Vector3 world, float radius, List<INaviActor> results, MapNavKind kinds)
        {
            results.Clear();
            Prune();
            var point = new Vector2(world.x, world.z);
            var found = new List<Entry>();
            foreach (var entry in entries)
                if ((entry.occupant.kind & kinds) != 0 && entry.occupant.Distance(point) <= radius)
                    found.Add(entry);
            found.Sort((a, b) => a.occupant.Distance(point).CompareTo(b.occupant.Distance(point)));
            foreach (var entry in found)
                results.Add(entry.actor);
            return results.Count;
        }

        /// <summary>Outlines of the actors that block now and overlap the area. Clears <paramref name="results"/>.</summary>
        public int GetBlocking(Rect area, List<MapNavOccupant> results)
        {
            results.Clear();
            foreach (var entry in entries)
                if (entry.occupant.blocks && entry.ignored == 0 && !IsDestroyed(entry.actor) && MapObjectIndex.Overlaps(entry.occupant.Bounds(0), area))
                    results.Add(entry.occupant);
            return results.Count;
        }

        /// <summary>Adds the ids of actors of the given kinds whose bounds overlap the area (no clearing).</summary>
        public void AddOverlapping(Rect area, MapNavKind kinds, List<int> ids)
        {
            foreach (var entry in entries)
                if ((entry.occupant.kind & kinds) != 0 && MapObjectIndex.Overlaps(entry.occupant.Bounds(0), area))
                    ids.Add(entry.id);
        }

        /// <summary>Drops actors whose Unity object was destroyed without <see cref="Remove"/>.</summary>
        public void Prune()
        {
            for (int i = entries.Count - 1; i >= 0; i--)
                if (IsDestroyed(entries[i].actor))
                    RemoveAt(i);
        }

        /// <summary>Forgets every actor without reporting; ids keep counting up.</summary>
        public void Clear() => entries.Clear();

        private void RemoveAt(int index)
        {
            var entry = entries[index];
            entries.RemoveAt(index);
            changed(entry.id, entry.occupant.Bounds(0), true, entry.occupant.blocks, entry.occupant.blocks && entry.ignored == 0);
        }

        private Entry Find(INaviActor actor)
        {
            if (actor == null)
                return null;
            foreach (var entry in entries)
                if (ReferenceEquals(entry.actor, actor))
                    return entry;
            return null;
        }

        private Entry FindById(int id)
        {
            if (id < firstId())
                return null;
            foreach (var entry in entries)
                if (entry.id == id)
                    return entry;
            return null;
        }

        // A destroyed component is still a C# reference; Unity's == says it is gone.
        private static bool IsDestroyed(INaviActor actor) => actor is UnityEngine.Object unityObject && unityObject == null;

        private static MapNavOccupant ToOccupant(INaviActor actor, string label, bool blocksMovement)
        {
            Vector3 position = actor.NavPosition;
            Vector2 half = actor.NavHalfExtents;
            return new MapNavOccupant
            {
                kind = actor.NavKind,
                shape = actor.NavShape,
                source = MapNavSource.Actor,
                blocks = blocksMovement,
                center = new Vector2(position.x, position.z),
                halfExtents = new Vector2(Mathf.Max(0, half.x), Mathf.Max(0, half.y)),
                yaw = actor.NavYaw,
                height = actor.NavHeight,
                label = label ?? (actor is UnityEngine.Object unityObject ? unityObject.name : actor.GetType().Name),
                sourceKey = "actor"
            };
        }

        private static bool SameOutline(in MapNavOccupant a, in MapNavOccupant b) =>
            a.kind == b.kind && a.shape == b.shape && a.center == b.center && a.halfExtents == b.halfExtents &&
            a.yaw == b.yaw && a.height == b.height && a.blocks == b.blocks;
    }
}
