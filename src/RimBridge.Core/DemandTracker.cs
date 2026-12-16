using System;

namespace RimBridge.Core
{
    /// <summary>
    /// Records when a client last asked for data, so the game-side capture can slow down while nobody asks.
    /// Written by HTTP threads (Touch) and the game thread (Idle, Mode); read by both.
    /// </summary>
    public sealed class DemandTracker
    {
        private long lastRequestMs = long.MinValue;
        private volatile bool idle;
        private volatile string mode = "live";

        /// <summary>Called for every authorized request.</summary>
        public void Touch() { System.Threading.Interlocked.Exchange(ref lastRequestMs, SnapshotStore.NowMs); }

        /// <summary>Milliseconds since the last authorized request (long.MaxValue when there never was one).</summary>
        public long MsSinceRequest
        {
            get { long t = System.Threading.Interlocked.Read(ref lastRequestMs); return t == long.MinValue ? long.MaxValue : SnapshotStore.NowMs - t; }
        }

        /// <summary>True while the game thread has paused capture because nobody asks. Cleared by the game thread after a request arrives.</summary>
        public bool Idle { get { return idle; } set { idle = value; } }

        /// <summary>"live" (1 s), "paused" (game paused, slower) or "idle" (no client): informational, shown in /health.</summary>
        public string Mode { get { return mode; } set { mode = value ?? "live"; } }
    }
}
