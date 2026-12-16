using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace RimBridge.Core
{
    /// <summary>Immutable once published. Sections are pre-serialized JSON.</summary>
    public sealed class Snapshot
    {
        public int Tick;
        public string GameVersion;
        public long CapturedAtMs;               // Stopwatch-based wall clock at capture
        public bool FairMode = true;            // false only when the player explicitly turned fair mode off
        public Dictionary<string, string> Sections = new Dictionary<string, string>();
        public Dictionary<string, int> SectionTicks = new Dictionary<string, int>();   // game tick at which each section was actually captured
        public Dictionary<string, long> SectionMs = new Dictionary<string, long>();    // wall-clock capture time per section (ticks do not advance while paused)
        public Dictionary<string, string> Extras = new Dictionary<string, string>();   // large blobs, not part of /all-info
        public List<string> Errors = new List<string>();
    }

    /// <summary>Atomic reference swap; readers never see a half-written snapshot.</summary>
    public sealed class SnapshotStore
    {
        private static readonly Stopwatch clock = Stopwatch.StartNew();
        private volatile Snapshot current;

        public static long NowMs { get { return clock.ElapsedMilliseconds; } }

        public void Publish(Snapshot s) { current = s; }
        public Snapshot Current { get { return current; } }
        public void Clear() { current = null; }

        /// <summary>True when a snapshot exists and was captured within maxAgeMs (game still updating).</summary>
        public bool IsFresh(long maxAgeMs)
        {
            var s = current;
            return s != null && NowMs - s.CapturedAtMs <= maxAgeMs;
        }
    }
}
