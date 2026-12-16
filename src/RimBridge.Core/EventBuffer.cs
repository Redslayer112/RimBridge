using System.Collections.Generic;

namespace RimBridge.Core
{
    public sealed class BridgeEvent
    {
        public long Id;
        public int Tick;
        public string Kind;
        public string Label;
        public string Text;
    }

    /// <summary>Thread-safe bounded ring buffer of events.</summary>
    public sealed class EventBuffer
    {
        private readonly object gate = new object();
        private readonly Queue<BridgeEvent> q = new Queue<BridgeEvent>();
        private readonly int capacity;
        private long nextId = 1;

        public EventBuffer(int capacity) { this.capacity = capacity; }

        public void Add(int tick, string kind, string label, string text)
        {
            lock (gate)
            {
                q.Enqueue(new BridgeEvent { Id = nextId++, Tick = tick, Kind = kind, Label = label, Text = text });
                while (q.Count > capacity) q.Dequeue();
            }
        }

        /// <summary>Events with Tick &gt;= sinceTick, oldest first.</summary>
        public List<BridgeEvent> Since(int sinceTick)
        {
            lock (gate)
            {
                var res = new List<BridgeEvent>();
                foreach (var e in q) if (e.Tick >= sinceTick) res.Add(e);
                return res;
            }
        }

        public int Count { get { lock (gate) return q.Count; } }

        public void Clear() { lock (gate) q.Clear(); }
    }
}
