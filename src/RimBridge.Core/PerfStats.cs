using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace RimBridge.Core
{
    /// <summary>Thread-safe timing stats: last, window average / p95 / max (last 120 samples), count, max ever.</summary>
    public sealed class PerfStats
    {
        private const int Window = 120;
        private sealed class Stat
        {
            public readonly double[] Ring = new double[Window];
            public int Count, Next; public double Last, MaxEver;
        }
        private readonly object gate = new object();
        private readonly Dictionary<string, Stat> stats = new Dictionary<string, Stat>();

        public static double NowMs { get { return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency; } }

        public void Record(string name, double ms)
        {
            lock (gate)
            {
                Stat s;
                if (!stats.TryGetValue(name, out s)) stats[name] = s = new Stat();
                s.Last = ms; s.Ring[s.Next] = ms; s.Next = (s.Next + 1) % Window; s.Count++;
                if (ms > s.MaxEver) s.MaxEver = ms;
            }
        }

        public sealed class Row { public string Name; public double Last, Avg, P95, Max, MaxEver; public int Count; }

        public List<Row> Rows()
        {
            lock (gate)
            {
                var rows = new List<Row>();
                foreach (var kv in stats)
                {
                    int n = Math.Min(kv.Value.Count, Window);
                    var w = kv.Value.Ring.Take(n).OrderBy(x => x).ToArray();
                    rows.Add(new Row
                    {
                        Name = kv.Key, Last = kv.Value.Last, Count = kv.Value.Count, MaxEver = kv.Value.MaxEver,
                        Avg = n == 0 ? 0 : w.Average(), Max = n == 0 ? 0 : w[n - 1], P95 = n == 0 ? 0 : w[Math.Min(n - 1, (int)(n * 0.95))]
                    });
                }
                return rows.OrderBy(r => r.Name, StringComparer.Ordinal).ToList();
            }
        }

        public Row Get(string name) { return Rows().FirstOrDefault(r => r.Name == name); }

        public string ToJson()
        {
            var w = new JsonWriter().BeginObject();
            w.Prop("unit", "ms").Prop("window_samples", Window);
            w.Name("timers").BeginArray();
            foreach (var r in Rows())
                w.BeginObject().Prop("name", r.Name).Prop("last", Math.Round(r.Last, 3)).Prop("avg", Math.Round(r.Avg, 3))
                 .Prop("p95", Math.Round(r.P95, 3)).Prop("max_recent", Math.Round(r.Max, 3)).Prop("max_ever", Math.Round(r.MaxEver, 3)).Prop("count", r.Count).EndObject();
            return w.EndArray().EndObject().ToString();
        }
    }
}
