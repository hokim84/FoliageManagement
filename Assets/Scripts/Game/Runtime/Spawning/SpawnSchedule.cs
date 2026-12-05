using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// When a spawn point brings monsters: <see cref="InitialCount"/> at once when it first becomes active, then one every
    /// <see cref="Interval"/> seconds while fewer than <see cref="MaxAlive"/> of its monsters live, until it has brought
    /// <see cref="TotalLimit"/> (0: no limit). The clock only runs while the point is active and has room, so the next monster
    /// comes a whole interval after a place opens. No time or scene: call <see cref="Tick"/>, spawn that many, then
    /// <see cref="Record"/> how many came.
    /// </summary>
    public sealed class SpawnSchedule
    {
        private float clock;
        private bool started;

        public SpawnSchedule(int initialCount, float interval, int maxAlive, int totalLimit = 0)
        {
            InitialCount = Mathf.Max(0, initialCount);
            Interval = Mathf.Max(0.1f, interval);
            MaxAlive = Mathf.Max(1, maxAlive);
            TotalLimit = Mathf.Max(0, totalLimit);
        }

        public int InitialCount { get; }
        /// <summary>Seconds between monsters (at least 0.1).</summary>
        public float Interval { get; }
        public int MaxAlive { get; }
        /// <summary>Most monsters the point ever brings (0: no limit).</summary>
        public int TotalLimit { get; }
        /// <summary>Monsters brought so far.</summary>
        public int Spawned { get; private set; }
        /// <summary>True once the point has brought <see cref="TotalLimit"/>.</summary>
        public bool Exhausted => TotalLimit > 0 && Spawned >= TotalLimit;

        /// <summary>
        /// How many monsters to bring now, with <paramref name="alive"/> of the point's alive, after <paramref name="dt"/>
        /// seconds. Nothing while not <paramref name="active"/> (the clock waits too).
        /// </summary>
        public int Tick(float dt, int alive, bool active)
        {
            if (!active || Exhausted)
                return 0;
            int room = Mathf.Max(0, MaxAlive - alive);
            if (TotalLimit > 0)
                room = Mathf.Min(room, TotalLimit - Spawned);
            if (!started)
            {
                started = true;
                return Mathf.Min(InitialCount, room);
            }
            if (room == 0)
            {
                clock = 0;
                return 0;
            }
            clock += dt;
            return clock >= Interval ? 1 : 0;
        }

        /// <summary><paramref name="count"/> monsters came (fewer than asked when no open spot was found: the rest retry next tick).</summary>
        public void Record(int count)
        {
            if (count <= 0)
                return;
            Spawned += count;
            clock = 0;
        }
    }
}
