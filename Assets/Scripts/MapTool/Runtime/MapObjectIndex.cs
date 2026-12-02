using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>One object standing on a map, as baked into a <see cref="MapObjectIndex"/>.</summary>
    [Serializable]
    public struct MapObjectRecord
    {
        [Tooltip("Stable key: placement ID, GlobalObjectId, tree:<terrain tree index>, layer:<layer instance index>, manual:<x,z> or actor.")]
        public string sourceKey;
        public MapNavSource source;
        public MapNavKind kind;
        public string resourceId;
        public string label;
        [Tooltip("World pivot.")]
        public Vector3 position;
        public float yaw;
        public bool hasEntrance;
        public Vector3 entrancePosition;
        public Vector3 entranceForward;
        [Tooltip("Its outline parts in the index's part table: partStart .. partStart + partCount - 1. 0 parts: it blocks no profile.")]
        public int partStart;
        public int partCount;
    }

    /// <summary>What changed: an object (or moving actor) and the world X/Z area its outline covered before and after.</summary>
    public readonly struct MapObjectChange
    {
        public readonly int id;
        public readonly Rect area;

        public MapObjectChange(int id, Rect area)
        {
            this.id = id;
            this.area = area;
        }
    }

    /// <summary>
    /// The objects of a map as data, independent of how movers find their way: every placement, tree object, terrain
    /// tree, layer instance and manual block with its outline parts, a spatial index, and runtime state (objects removed or
    /// made passable, moving <see cref="INaviActor"/>s). Objects without a GameObject (terrain trees, layer foliage) keep their
    /// identity here. Pathfinding (the navigation grid today) reads the outlines and follows <see cref="Changed"/>; scene
    /// objects are found through <see cref="MapObjectRoot.Resolve"/>.
    /// <para>
    /// Ids: 0 .. <see cref="Count"/> - 1 are baked objects; moving actors get ids from <see cref="Count"/> up, never reused
    /// while the index is loaded. Ground cover (grass, ferns) is not listed; the grid keeps it as density.
    /// </para>
    /// </summary>
    public sealed class MapObjectIndex : ScriptableObject
    {
        public const float DefaultBucketSize = 4f;

        [SerializeField] private MapObjectRecord[] records = Array.Empty<MapObjectRecord>();
        [SerializeField] private Rect[] recordBounds = Array.Empty<Rect>();
        [SerializeField] private MapNavOccupant[] parts = Array.Empty<MapNavOccupant>();
        [SerializeField] private int[] partRecord = Array.Empty<int>();
        [SerializeField] private Vector2 bucketOrigin;
        [SerializeField] private float bucketSize = DefaultBucketSize;
        [SerializeField] private int bucketWidth;
        [SerializeField] private int bucketDepth;
        [SerializeField] private int[] bucketStart = Array.Empty<int>();
        [SerializeField] private int[] bucketRecords = Array.Empty<int>();

        /// <summary>A registered moving actor and the outline it was last stamped with.</summary>
        private sealed class ActorEntry
        {
            public int id;
            public INaviActor actor;
            public MapNavOccupant occupant;
            /// <summary>Open <see cref="IgnoreActor"/> scopes; while above 0 it blocks nobody.</summary>
            public int ignored;
        }

        // Runtime only, never saved. Reset by MapObjectRoot when its scene starts or stops.
        [NonSerialized] private bool[] inactive;
        [NonSerialized] private sbyte[] blocksOverride;
        [NonSerialized] private List<ActorEntry> actors;
        [NonSerialized] private int nextActorSerial;
        [NonSerialized] private int version;
        [NonSerialized] private Dictionary<string, int> byKey;
        [NonSerialized] private int[] visited;
        [NonSerialized] private int visitGeneration;

        /// <summary>An object was removed or restored, made passable, or a moving actor appeared, moved or went away.</summary>
        public event Action<MapObjectChange> Changed;
        /// <summary>All runtime state was dropped (<see cref="ResetRuntimeState"/>).</summary>
        public event Action RuntimeReset;

        /// <summary>Baked objects. Moving actors are counted by <see cref="ActorCount"/>.</summary>
        public int Count => records?.Length ?? 0;
        public int PartCount => parts?.Length ?? 0;
        /// <summary>Goes up on every change that can move a path: state, actors. Compare it to know when to replan.</summary>
        public int Version => version;

        // ------------------------------------------------------------------------------------------ bake

        /// <summary>
        /// Replaces the baked objects. Parts of a record must be contiguous (<see cref="MapObjectRecord.partStart"/>).
        /// <paramref name="area"/> is the map's world X/Z area; buckets also cover objects outside it. Drops runtime state.
        /// </summary>
        public void SetBakedData(IList<MapObjectRecord> newRecords, IList<MapNavOccupant> newParts, Rect area, float bucket = DefaultBucketSize)
        {
            records = new MapObjectRecord[newRecords.Count];
            newRecords.CopyTo(records, 0);
            parts = new MapNavOccupant[newParts.Count];
            newParts.CopyTo(parts, 0);
            partRecord = new int[parts.Length];
            recordBounds = new Rect[records.Length];
            for (int id = 0; id < records.Length; id++)
            {
                var record = records[id];
                if (record.partCount < 0 || record.partStart < 0 || record.partStart + record.partCount > parts.Length)
                    throw new ArgumentException($"Object {id} ({record.label}) has parts outside the part table.");
                for (int p = record.partStart; p < record.partStart + record.partCount; p++)
                    partRecord[p] = id;
                recordBounds[id] = ComputeBounds(record);
            }
            BuildBuckets(area, Mathf.Max(0.5f, bucket));
            byKey = null;
            visited = null;
            ResetRuntimeState();
        }

        private Rect ComputeBounds(in MapObjectRecord record)
        {
            if (record.partCount == 0)
                return new Rect(record.position.x, record.position.z, 0, 0);
            Rect bounds = parts[record.partStart].Bounds(0);
            for (int p = record.partStart + 1; p < record.partStart + record.partCount; p++)
                bounds = Union(bounds, parts[p].Bounds(0));
            return bounds;
        }

        private void BuildBuckets(Rect area, float size)
        {
            Rect all = area;
            foreach (var bounds in recordBounds)
                all = Union(all, bounds);
            bucketSize = size;
            bucketOrigin = all.min;
            bucketWidth = Mathf.Max(1, Mathf.CeilToInt(all.width / size) + 1);
            bucketDepth = Mathf.Max(1, Mathf.CeilToInt(all.height / size) + 1);
            var perBucket = new List<int>[bucketWidth * bucketDepth];
            int total = 0;
            for (int id = 0; id < recordBounds.Length; id++)
            {
                BucketRange(recordBounds[id], out int minX, out int minZ, out int maxX, out int maxZ);
                for (int z = minZ; z <= maxZ; z++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        (perBucket[z * bucketWidth + x] ??= new List<int>()).Add(id);
                        total++;
                    }
            }
            bucketStart = new int[perBucket.Length + 1];
            bucketRecords = new int[total];
            int cursor = 0;
            for (int i = 0; i < perBucket.Length; i++)
            {
                bucketStart[i] = cursor;
                if (perBucket[i] != null)
                    foreach (int id in perBucket[i])
                        bucketRecords[cursor++] = id;
            }
            bucketStart[perBucket.Length] = cursor;
        }

        private void BucketRange(Rect area, out int minX, out int minZ, out int maxX, out int maxZ)
        {
            minX = Mathf.Clamp(Mathf.FloorToInt((area.xMin - bucketOrigin.x) / bucketSize), 0, bucketWidth - 1);
            maxX = Mathf.Clamp(Mathf.FloorToInt((area.xMax - bucketOrigin.x) / bucketSize), 0, bucketWidth - 1);
            minZ = Mathf.Clamp(Mathf.FloorToInt((area.yMin - bucketOrigin.y) / bucketSize), 0, bucketDepth - 1);
            maxZ = Mathf.Clamp(Mathf.FloorToInt((area.yMax - bucketOrigin.y) / bucketSize), 0, bucketDepth - 1);
        }

        // ------------------------------------------------------------------------------------------ objects

        public bool IsValid(int id) => id >= 0 && id < Count || FindActorById(id) != null;
        public bool IsActor(int id) => id >= Count && FindActorById(id) != null;

        /// <summary>The object with this id. A moving actor is described from its last outline (one part, partStart -1).</summary>
        public MapObjectRecord Get(int id)
        {
            if (id >= 0 && id < Count)
                return records[id];
            var entry = FindActorById(id) ?? throw new ArgumentOutOfRangeException(nameof(id), $"No object {id}.");
            var occupant = entry.occupant;
            return new MapObjectRecord
            {
                sourceKey = occupant.sourceKey, source = MapNavSource.Actor, kind = occupant.kind, label = occupant.label,
                position = new Vector3(occupant.center.x, entry.actor.NavPosition.y, occupant.center.y), yaw = occupant.yaw,
                partStart = -1, partCount = 1
            };
        }

        /// <summary>The moving actor behind an id, or null for baked objects.</summary>
        public INaviActor GetActor(int id) => FindActorById(id)?.actor;

        /// <summary>Id of a moving actor on the index, or -1.</summary>
        public int IdOf(INaviActor actor) => FindActor(actor)?.id ?? -1;

        /// <summary>Id of the baked object with this source key (placement ID, tree:&lt;i&gt;, ...), or -1.</summary>
        public int FindBySourceKey(string sourceKey)
        {
            if (string.IsNullOrEmpty(sourceKey))
                return -1;
            if (byKey == null)
            {
                byKey = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int id = 0; id < Count; id++)
                    if (!string.IsNullOrEmpty(records[id].sourceKey) && !byKey.ContainsKey(records[id].sourceKey))
                        byKey.Add(records[id].sourceKey, id);
            }
            return byKey.TryGetValue(sourceKey, out int found) ? found : -1;
        }

        /// <summary>A part of the part table, with any <see cref="SetBlocks"/> override applied.</summary>
        public MapNavOccupant GetPart(int partIndex)
        {
            var part = parts[partIndex];
            int id = partRecord[partIndex];
            if (blocksOverride != null && blocksOverride[id] >= 0)
                part.blocks = blocksOverride[id] == 1;
            return part;
        }

        /// <summary>The object a part belongs to.</summary>
        public int ObjectOfPart(int partIndex) => partRecord[partIndex];

        /// <summary>Outline parts of an object (overrides applied); a moving actor has one. Clears and fills <paramref name="results"/>.</summary>
        public int GetParts(int id, List<MapNavOccupant> results)
        {
            results.Clear();
            if (id >= 0 && id < Count)
            {
                for (int p = records[id].partStart; p < records[id].partStart + records[id].partCount; p++)
                    results.Add(GetPart(p));
            }
            else if (FindActorById(id) is ActorEntry entry)
                results.Add(entry.occupant);
            return results.Count;
        }

        /// <summary>World X/Z rectangle around the object's outline (its pivot point when it has no parts).</summary>
        public Rect Bounds(int id)
        {
            if (id >= 0 && id < Count)
                return recordBounds[id];
            var entry = FindActorById(id) ?? throw new ArgumentOutOfRangeException(nameof(id), $"No object {id}.");
            return entry.occupant.Bounds(0);
        }

        /// <summary>Distance from a world X/Z point to the object's outline (0 inside; to its pivot when it has no parts).</summary>
        public float Distance(int id, Vector2 point)
        {
            if (id >= 0 && id < Count)
            {
                var record = records[id];
                if (record.partCount == 0)
                    return Vector2.Distance(point, new Vector2(record.position.x, record.position.z));
                float best = float.PositiveInfinity;
                for (int p = record.partStart; p < record.partStart + record.partCount; p++)
                    best = Mathf.Min(best, parts[p].Distance(point));
                return best;
            }
            var entry = FindActorById(id) ?? throw new ArgumentOutOfRangeException(nameof(id), $"No object {id}.");
            return entry.occupant.Distance(point);
        }

        // ------------------------------------------------------------------------------------------ state

        /// <summary>False once the object is gone (felled, destroyed): it blocks nobody and queries skip it. Moving actors: true.</summary>
        public bool IsActive(int id) => !(id >= 0 && id < Count) || inactive == null || !inactive[id];

        /// <summary>Removes a baked object from the map (false) or puts it back (true). Pathfinding follows at once.</summary>
        public void SetActive(int id, bool active)
        {
            RequireBaked(id);
            inactive ??= new bool[Count];
            if (inactive[id] == !active)
                return;
            inactive[id] = !active;
            RaiseChanged(id, recordBounds[id]);
        }

        /// <summary>Whether the object's parts block, overriding the bake (an opened door: false). Null goes back to the bake.</summary>
        public void SetBlocks(int id, bool? blocks)
        {
            RequireBaked(id);
            blocksOverride ??= NewOverrides();
            sbyte value = blocks.HasValue ? (sbyte)(blocks.Value ? 1 : 0) : (sbyte)-1;
            if (blocksOverride[id] == value)
                return;
            blocksOverride[id] = value;
            RaiseChanged(id, recordBounds[id]);
        }

        /// <summary>The <see cref="SetBlocks"/> override of a baked object, or null.</summary>
        public bool? GetBlocksOverride(int id)
        {
            RequireBaked(id);
            return blocksOverride == null || blocksOverride[id] < 0 ? (bool?)null : blocksOverride[id] == 1;
        }

        /// <summary>True when some baked object is inactive or has a blocks override (moving actors do not count).</summary>
        public bool HasStateChanges
        {
            get
            {
                if (inactive != null)
                    foreach (bool off in inactive)
                        if (off) return true;
                if (blocksOverride != null)
                    foreach (sbyte value in blocksOverride)
                        if (value >= 0) return true;
                return false;
            }
        }

        /// <summary>Drops every runtime change: all objects active with their baked blocking, no moving actors.</summary>
        public void ResetRuntimeState()
        {
            inactive = null;
            blocksOverride = null;
            actors = null;
            version++;
            RuntimeReset?.Invoke();
        }

        private sbyte[] NewOverrides()
        {
            var result = new sbyte[Count];
            for (int i = 0; i < result.Length; i++)
                result[i] = -1;
            return result;
        }

        private void RequireBaked(int id)
        {
            if (id < 0 || id >= Count)
                throw new ArgumentOutOfRangeException(nameof(id), $"{id} is not a baked object (0..{Count - 1}). Moving actors change through UpdatePosition and RemoveActor.");
        }

        private void RaiseChanged(int id, Rect area)
        {
            version++;
            Changed?.Invoke(new MapObjectChange(id, area));
        }

        // ------------------------------------------------------------------------------------------ queries

        /// <summary>
        /// Objects (baked and moving) of the given kinds whose outline is within <paramref name="radius"/> of the point,
        /// nearest first, each once. Clears and fills <paramref name="results"/> with ids.
        /// </summary>
        public int QueryRadius(Vector3 world, float radius, List<int> results, MapNavKind kinds = MapNavKind.All, bool includeInactive = false)
        {
            var point = new Vector2(world.x, world.z);
            QueryRect(new Rect(point.x - radius, point.y - radius, radius * 2, radius * 2), results, kinds, includeInactive);
            int kept = 0;
            for (int i = 0; i < results.Count; i++)
                if (Distance(results[i], point) <= radius)
                    results[kept++] = results[i];
            results.RemoveRange(kept, results.Count - kept);
            results.Sort((a, b) => Distance(a, point).CompareTo(Distance(b, point)));
            return results.Count;
        }

        /// <summary>Objects at a world point: its outline contains the point.</summary>
        public int QueryPoint(Vector3 world, List<int> results, MapNavKind kinds = MapNavKind.All) => QueryRadius(world, 0, results, kinds);

        /// <summary>Objects whose bounds overlap a world X/Z rectangle, baked ones by id, then moving actors. Clears <paramref name="results"/>.</summary>
        public int QueryRect(Rect area, List<int> results, MapNavKind kinds = MapNavKind.All, bool includeInactive = false)
        {
            results.Clear();
            PruneDestroyedActors();
            if (Count > 0)
            {
                BeginVisit();
                BucketRange(area, out int minX, out int minZ, out int maxX, out int maxZ);
                for (int z = minZ; z <= maxZ; z++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        int bucket = z * bucketWidth + x;
                        for (int i = bucketStart[bucket]; i < bucketStart[bucket + 1]; i++)
                        {
                            int id = bucketRecords[i];
                            if (visited[id] == visitGeneration)
                                continue;
                            visited[id] = visitGeneration;
                            if ((records[id].kind & kinds) != 0 && (includeInactive || IsActive(id)) && Overlaps(recordBounds[id], area))
                                results.Add(id);
                        }
                    }
                results.Sort();
            }
            if (actors != null)
                foreach (var entry in actors)
                    if ((entry.occupant.kind & kinds) != 0 && Overlaps(entry.occupant.Bounds(0), area))
                        results.Add(entry.id);
            return results.Count;
        }

        /// <summary>Nearest object of the given kinds whose outline is within <paramref name="maxDistance"/>.</summary>
        public bool TryFindNearest(Vector3 world, MapNavKind kinds, float maxDistance, out int id)
        {
            var found = new List<int>();
            QueryRadius(world, maxDistance, found, kinds);
            id = found.Count > 0 ? found[0] : -1;
            return id >= 0;
        }

        /// <summary>
        /// Parts of active baked objects standing in a grid cell: the part's centre lies in it, or its outline is within half
        /// a cell of the cell's centre. In part order. Clears and fills <paramref name="partIndices"/>.
        /// </summary>
        public int GetPartsInCell(Rect cell, List<int> partIndices)
        {
            partIndices.Clear();
            float half = cell.width * 0.5f;
            Vector2 center = cell.center;
            CollectParts(new Rect(cell.xMin - half, cell.yMin - half, cell.width * 2, cell.height * 2), partIndices);
            int kept = 0;
            for (int i = 0; i < partIndices.Count; i++)
            {
                int p = partIndices[i];
                var part = parts[p];
                bool own = part.center.x >= cell.xMin && part.center.x < cell.xMax && part.center.y >= cell.yMin && part.center.y < cell.yMax;
                if (own || part.Distance(center) <= half)
                    partIndices[kept++] = p;
            }
            partIndices.RemoveRange(kept, partIndices.Count - kept);
            return partIndices.Count;
        }

        /// <summary>Parts of active baked objects whose bounds overlap a world X/Z rectangle, in part order.</summary>
        public int GetActivePartsInRect(Rect area, List<int> partIndices)
        {
            partIndices.Clear();
            CollectParts(area, partIndices);
            return partIndices.Count;
        }

        private void CollectParts(Rect area, List<int> partIndices)
        {
            if (Count == 0)
                return;
            BeginVisit();
            BucketRange(area, out int minX, out int minZ, out int maxX, out int maxZ);
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    int bucket = z * bucketWidth + x;
                    for (int i = bucketStart[bucket]; i < bucketStart[bucket + 1]; i++)
                    {
                        int id = bucketRecords[i];
                        if (visited[id] == visitGeneration)
                            continue;
                        visited[id] = visitGeneration;
                        if (!IsActive(id) || !Overlaps(recordBounds[id], area))
                            continue;
                        var record = records[id];
                        for (int p = record.partStart; p < record.partStart + record.partCount; p++)
                            if (Overlaps(parts[p].Bounds(0), area))
                                partIndices.Add(p);
                    }
                }
            partIndices.Sort();
        }

        private void BeginVisit()
        {
            if (visited == null || visited.Length != Count)
            {
                visited = new int[Count];
                visitGeneration = 0;
            }
            if (++visitGeneration == int.MaxValue)
            {
                Array.Clear(visited, 0, visited.Length);
                visitGeneration = 1;
            }
        }

        // Closed rectangles: a zero-size rectangle (an object with no parts, a point query) still overlaps what touches it.
        private static bool Overlaps(Rect a, Rect b) => a.xMin <= b.xMax && b.xMin <= a.xMax && a.yMin <= b.yMax && b.yMin <= a.yMax;

        private static Rect Union(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        // ------------------------------------------------------------------------------------------ moving actors

        public int ActorCount
        {
            get
            {
                PruneDestroyedActors();
                return actors?.Count ?? 0;
            }
        }

        /// <summary>
        /// Puts <paramref name="actor"/> on the map where it is now: adds it on the first call (it gets an id), afterwards
        /// moves its outline. Does nothing when the outline has not changed. A destroyed actor is removed instead.
        /// </summary>
        public void UpdatePosition(INaviActor actor)
        {
            if (actor == null)
                throw new ArgumentNullException(nameof(actor));
            if (IsDestroyed(actor))
            {
                RemoveActor(actor);
                return;
            }
            PruneDestroyedActors();
            actors ??= new List<ActorEntry>();
            var entry = FindActor(actor);
            var occupant = ToOccupant(actor, entry?.occupant.label);
            Rect changed;
            if (entry == null)
            {
                entry = new ActorEntry { id = Count + nextActorSerial++, actor = actor, occupant = occupant };
                actors.Add(entry);
                changed = occupant.Bounds(0);
            }
            else
            {
                if (SameOutline(entry.occupant, occupant))
                    return;
                changed = Union(entry.occupant.Bounds(0), occupant.Bounds(0));
                entry.occupant = occupant;
            }
            version++;
            if (entry.ignored == 0)
                Changed?.Invoke(new MapObjectChange(entry.id, changed));
        }

        /// <summary>Takes <paramref name="actor"/> off the map. False when it was not on it.</summary>
        public bool RemoveActor(INaviActor actor)
        {
            if (actors == null || actor == null)
                return false;
            for (int i = 0; i < actors.Count; i++)
                if (ReferenceEquals(actors[i].actor, actor))
                {
                    RemoveActorAt(i);
                    return true;
                }
            return false;
        }

        /// <summary>
        /// Lifts <paramref name="actor"/>'s outline until the returned scope is disposed, so its own path queries are not
        /// blocked by itself: <c>using (objects.IgnoreActor(this)) grid.TryFindPath(...)</c>. Scopes nest.
        /// </summary>
        public ActorIgnoreScope IgnoreActor(INaviActor actor)
        {
            var entry = FindActor(actor);
            if (entry == null)
                return default;
            if (entry.ignored++ == 0)
                Changed?.Invoke(new MapObjectChange(entry.id, entry.occupant.Bounds(0)));
            return new ActorIgnoreScope(this, actor);
        }

        /// <summary>Ends an <see cref="IgnoreActor"/> scope: the actor blocks again.</summary>
        public readonly struct ActorIgnoreScope : IDisposable
        {
            private readonly MapObjectIndex index;
            private readonly INaviActor actor;

            internal ActorIgnoreScope(MapObjectIndex index, INaviActor actor)
            {
                this.index = index;
                this.actor = actor;
            }

            public void Dispose()
            {
                if (index == null)
                    return;
                var entry = index.FindActor(actor);
                if (entry != null && entry.ignored > 0 && --entry.ignored == 0)
                    index.Changed?.Invoke(new MapObjectChange(entry.id, entry.occupant.Bounds(0)));
            }
        }

        /// <summary>The outline <paramref name="actor"/> was last put on the map with. False when it is not on it.</summary>
        public bool TryGetActorOccupant(INaviActor actor, out MapNavOccupant occupant)
        {
            var entry = FindActor(actor);
            occupant = entry?.occupant ?? default;
            return entry != null;
        }

        /// <summary>Moving actors of the given kinds within <paramref name="radius"/> of the point, nearest first.</summary>
        public int GetActorsInRadius(Vector3 world, float radius, List<INaviActor> results, MapNavKind kinds = MapNavKind.All)
        {
            results.Clear();
            PruneDestroyedActors();
            if (actors == null)
                return 0;
            var point = new Vector2(world.x, world.z);
            var found = new List<ActorEntry>();
            foreach (var entry in actors)
                if ((entry.occupant.kind & kinds) != 0 && entry.occupant.Distance(point) <= radius)
                    found.Add(entry);
            found.Sort((a, b) => a.occupant.Distance(point).CompareTo(b.occupant.Distance(point)));
            foreach (var entry in found)
                results.Add(entry.actor);
            return results.Count;
        }

        /// <summary>
        /// Outlines of the moving actors that currently block (not inside an <see cref="IgnoreActor"/> scope) whose bounds
        /// overlap the area. Clears and fills <paramref name="results"/>.
        /// </summary>
        public int GetActiveActorOccupants(Rect area, List<MapNavOccupant> results)
        {
            results.Clear();
            if (actors != null)
                foreach (var entry in actors)
                    if (entry.ignored == 0 && !IsDestroyed(entry.actor) && Overlaps(entry.occupant.Bounds(0), area))
                        results.Add(entry.occupant);
            return results.Count;
        }

        /// <summary>Drops actors whose Unity object was destroyed without <see cref="RemoveActor"/>.</summary>
        public void PruneDestroyedActors()
        {
            if (actors == null)
                return;
            for (int i = actors.Count - 1; i >= 0; i--)
                if (IsDestroyed(actors[i].actor))
                    RemoveActorAt(i);
        }

        private void RemoveActorAt(int index)
        {
            var entry = actors[index];
            actors.RemoveAt(index);
            version++;
            if (entry.ignored == 0)
                Changed?.Invoke(new MapObjectChange(entry.id, entry.occupant.Bounds(0)));
        }

        private ActorEntry FindActor(INaviActor actor)
        {
            if (actors == null || actor == null)
                return null;
            foreach (var entry in actors)
                if (ReferenceEquals(entry.actor, actor))
                    return entry;
            return null;
        }

        private ActorEntry FindActorById(int id)
        {
            if (actors == null || id < Count)
                return null;
            foreach (var entry in actors)
                if (entry.id == id)
                    return entry;
            return null;
        }

        // A destroyed component is still a C# reference; Unity's == says it is gone.
        private static bool IsDestroyed(INaviActor actor) => actor is UnityEngine.Object unityObject && unityObject == null;

        private static MapNavOccupant ToOccupant(INaviActor actor, string label)
        {
            Vector3 position = actor.NavPosition;
            Vector2 half = actor.NavHalfExtents;
            return new MapNavOccupant
            {
                kind = actor.NavKind,
                shape = actor.NavShape,
                source = MapNavSource.Actor,
                blocks = true,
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
            a.yaw == b.yaw && a.height == b.height;
    }
}
