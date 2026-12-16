using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading;

namespace RimBridge.Core
{
    /// <summary>
    /// Read-only JSON HTTP server bound to 127.0.0.1. Serves only pre-built snapshots;
    /// it never touches game objects.
    /// </summary>
    public sealed class BridgeServer
    {
        public const string ModVersion = "0.5.0";
        public const long FreshMs = 10000;

        public static readonly string[] SectionOrder = { "colony", "world", "colonists", "threats", "resources", "power", "farms", "infrastructure", "animals", "map", "environment", "tile", "growth", "access", "maps", "world_map", "alerts", "message_log", "trade", "quests", "incidents" };

        private readonly SnapshotStore store;
        private readonly EventBuffer events;
        private readonly string token;
        private readonly int port;
        private readonly Action<string> log;
        private readonly Func<bool> gameRunning;
        public PerfStats Perf;
        private HttpListener listener;
        private Thread thread;
        private volatile bool running;
        private int inflight;
        private const int MaxInflight = 16;

        public BridgeServer(SnapshotStore store, EventBuffer events, string token, int port, Action<string> log, Func<bool> gameRunning = null)
        {
            this.gameRunning = gameRunning;
            this.store = store; this.events = events; this.token = token; this.port = port;
            this.log = log ?? (s => { });
        }

        public int Port { get { return port; } }
        public bool Running { get { return running; } }

        public bool Start()
        {
            try
            {
                listener = new HttpListener();
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                running = true;
                thread = new Thread(Loop) { IsBackground = true, Name = "RimBridge-HTTP" };
                thread.Start();
                log("listening on 127.0.0.1:" + port);
                return true;
            }
            catch (Exception ex)
            {
                running = false;
                log("failed to start server: " + ex.Message);
                return false;
            }
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Close(); } catch { }
        }

        private void Loop()
        {
            while (running)
            {
                HttpListenerContext ctx = null;
                try { ctx = listener.GetContext(); }
                catch { if (!running) return; continue; }
                // One slow or stalled client must not block everyone else: handle on the pool, with a cap on concurrent requests.
                if (Interlocked.Increment(ref inflight) > MaxInflight)
                {
                    Interlocked.Decrement(ref inflight);
                    try { ctx.Response.Abort(); } catch { }
                    continue;
                }
                var c = ctx;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { Handle(c); }
                    catch (Exception ex)
                    {
                        log("handler error: " + ex.GetType().Name + ": " + ex.Message);
                        try { Write(c, 500, "{\"error\":\"internal error\"}"); } catch { }
                    }
                    finally { Interlocked.Decrement(ref inflight); }
                });
            }
        }

        private void Handle(HttpListenerContext ctx)
        {
            double t0 = PerfStats.NowMs;
            try { HandleCore(ctx); }
            finally { if (Perf != null) Perf.Record("http_request", PerfStats.NowMs - t0); }
        }

        private void HandleCore(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            if (req.HttpMethod != "GET") { Write(ctx, 405, "{\"error\":\"read-only: GET only\"}"); return; }
            if (!Auth.Check(req.Headers["Authorization"], token)) { Write(ctx, 401, "{\"error\":\"missing or invalid bearer token\"}"); return; }

            string path = req.Url.AbsolutePath.TrimEnd('/');
            if (path.Length == 0) path = "/";
            Dictionary<string, string> query;
            try { query = ParseQuery(req.Url.Query); }
            catch (UriFormatException) { Write(ctx, 400, "{\"error\":\"malformed query string\"}"); return; }
            var snap = store.Current;
            bool fresh = store.IsFresh(FreshMs);
            // gameRunning reads only the game's program state (a plain static), never game objects.
            bool playing = true;
            try { playing = gameRunning == null || gameRunning(); } catch { }

            if (path == "/health")
            {
                var w = new JsonWriter().BeginObject();
                w.Prop("ok", true).Prop("mod_version", ModVersion).Prop("game_loaded", playing && snap != null).Prop("stale", playing && snap != null && !fresh);
                if (snap != null) w.Prop("fair_mode", snap.FairMode);
                if (snap != null)
                {
                    w.Prop("game_version", snap.GameVersion).Prop("tick", snap.Tick)
                     .Prop("snapshot_age_ms", SnapshotStore.NowMs - snap.CapturedAtMs);
                    var cap = Perf != null ? Perf.Get("capture_total") : null;
                    if (cap != null) w.Prop("capture_ms_last", Math.Round(cap.Last, 2)).Prop("capture_ms_avg", Math.Round(cap.Avg, 2)).Prop("capture_ms_max", Math.Round(cap.Max, 2));
                }
                w.EndObject();
                Write(ctx, 200, w.ToString());
                return;
            }

            if (path == "/perf")
            {
                var pw = new JsonWriter().BeginObject().Prop("game_loaded", playing && snap != null);
                pw.Name("data").Raw(Perf != null ? Perf.ToJson() : "{}").EndObject();
                Write(ctx, 200, pw.ToString());
                return;
            }

            if (!playing || snap == null)
            {
                Write(ctx, 503, "{\"error\":\"no game loaded (main menu, loading, or no snapshot captured yet)\"}");
                return;
            }
            // A game that is loaded but not updating (window unfocused with Run in background off) is effectively
            // frozen, so its last snapshot is still an accurate picture. Serve it, flagged stale.
            bool stale = !fresh;

            string fmt;
            bool md = query.TryGetValue("format", out fmt) && (fmt == "md" || fmt == "text");
            if (md && TryMarkdown(ctx, path, query, snap, stale)) return;

            if (path == "/events")
            {
                int since = 0;
                string sv;
                if (query.TryGetValue("since", out sv)) int.TryParse(sv, out since);
                var list = events.Since(since);
                var w = Envelope(snap, stale);
                w.Name("data").BeginArray();
                foreach (var e in list)
                    w.BeginObject().Prop("id", e.Id).Prop("tick", e.Tick).Prop("kind", e.Kind).Prop("label", e.Label).Prop("text", e.Text).EndObject();
                w.EndArray().EndObject();
                Write(ctx, 200, w.ToString());
                return;
            }

            if (path == "/all-info")
            {
                string only;
                HashSet<string> wanted = null;
                if (query.TryGetValue("sections", out only) && only.Length > 0)
                    wanted = new HashSet<string>(only.Split(','));
                var w = Envelope(snap, stale);
                w.Name("section_ticks").BeginObject();
                foreach (var kv in snap.SectionTicks) if (wanted == null || wanted.Contains(kv.Key)) w.Prop(kv.Key, kv.Value);
                w.EndObject();
                w.Name("section_age_ms").BeginObject();
                foreach (var kv in snap.SectionMs) if (wanted == null || wanted.Contains(kv.Key)) w.Prop(kv.Key, SnapshotStore.NowMs - kv.Value);
                w.EndObject();
                w.Name("data").BeginObject();
                foreach (var name in SectionOrder)
                {
                    if (wanted != null && !wanted.Contains(name)) continue;
                    string json;
                    if (snap.Sections.TryGetValue(name, out json)) w.Name(name).Raw(json);
                }
                if (wanted == null || wanted.Contains("events"))
                {
                    w.Name("events").BeginArray();
                    foreach (var e in events.Since(Math.Max(0, snap.Tick - 60000)))
                        w.BeginObject().Prop("tick", e.Tick).Prop("kind", e.Kind).Prop("label", e.Label).EndObject();
                    w.EndArray();
                }
                w.EndObject().EndObject();
                Write(ctx, 200, w.ToString());
                return;
            }

            if (path == "/growth/grid")
            {
                string crop;
                if (!query.TryGetValue("crop", out crop) || string.IsNullOrEmpty(crop)) { Write(ctx, 400, "{\"error\":\"missing ?crop=<plant defName>\"}"); return; }
                string grid;
                if (!snap.Extras.TryGetValue("growth_grid:" + crop, out grid)) { Write(ctx, 404, "{\"error\":\"no grid for that crop (not computed yet or unknown crop)\"}"); return; }
                var gw = Envelope(snap, stale);
                gw.Name("data").Raw(grid).EndObject();
                Write(ctx, 200, gw.ToString());
                return;
            }

            string section = path.TrimStart('/');
            string body;
            if (Array.IndexOf(SectionOrder, section) >= 0 && snap.Sections.TryGetValue(section, out body))
            {
                var w = Envelope(snap, stale);
                int sectionTick; long sectionMs;
                w.Prop("section_age_ms", snap.SectionMs.TryGetValue(section, out sectionMs) ? SnapshotStore.NowMs - sectionMs : SnapshotStore.NowMs - snap.CapturedAtMs);
                w.Prop("section_tick", snap.SectionTicks.TryGetValue(section, out sectionTick) ? sectionTick : snap.Tick);
                w.Name("data").Raw(body).EndObject();
                Write(ctx, 200, w.ToString());
                return;
            }

            Write(ctx, 404, "{\"error\":\"unknown endpoint\"}");
        }

        private bool TryMarkdown(HttpListenerContext ctx, string path, Dictionary<string, string> query, Snapshot snap, bool stale)
        {
            string head = "game " + snap.GameVersion + " | tick " + snap.Tick + " | fair mode " + (snap.FairMode ? "ON" : "OFF") + (stale ? " | STALE (game not updating; last known state)" : "");
            var sb = new StringBuilder();
            if (path == "/all-info")
            {
                string only; HashSet<string> wanted = null;
                if (query.TryGetValue("sections", out only) && only.Length > 0) wanted = new HashSet<string>(only.Split(','));
                foreach (var name in SectionOrder)
                {
                    string json;
                    if ((wanted == null || wanted.Contains(name)) && snap.Sections.TryGetValue(name, out json)) sb.Append(MarkdownRenderer.Render(name, json, head)).Append('\n');
                }
            }
            else
            {
                string section = path.TrimStart('/'), body;
                if (Array.IndexOf(SectionOrder, section) < 0 || !snap.Sections.TryGetValue(section, out body)) return false;
                sb.Append(MarkdownRenderer.Render(section, body, head));
            }
            byte[] buf = Encoding.UTF8.GetBytes(sb.ToString());
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/markdown; charset=utf-8";
            ctx.Response.AddHeader("Cache-Control", "no-store");
            ctx.Response.AddHeader("X-Content-Type-Options", "nosniff");
            ctx.Response.ContentLength64 = buf.Length;
            ctx.Response.OutputStream.Write(buf, 0, buf.Length);
            ctx.Response.OutputStream.Close();
            return true;
        }

        private static JsonWriter Envelope(Snapshot snap, bool stale)
        {
            var w = new JsonWriter().BeginObject();
            w.Prop("tick", snap.Tick).Prop("game_version", snap.GameVersion)
             .Prop("snapshot_age_ms", SnapshotStore.NowMs - snap.CapturedAtMs).Prop("fair_mode", snap.FairMode);
            w.Prop("stale", stale);
            if (stale)
                w.Prop("stale_reason", "The game is not updating: the window is probably unfocused with Options > Run in background off, "
                     + "or the game is hung. The game is effectively frozen, so this is its last known state. Refocus the window or turn on Run in background.");
            if (snap.Errors.Count > 0)
            {
                w.Name("errors").BeginArray();
                foreach (var e in snap.Errors) w.Value(e);
                w.EndArray();
            }
            return w;
        }

        public static Dictionary<string, string> ParseQuery(string q)
        {
            var d = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(q)) return d;
            foreach (var part in q.TrimStart('?').Split('&'))
            {
                if (part.Length == 0) continue;
                int i = part.IndexOf('=');
                string k = i < 0 ? part : part.Substring(0, i);
                string v = i < 0 ? "" : part.Substring(i + 1);
                d[Uri.UnescapeDataString(k)] = Uri.UnescapeDataString(v);
            }
            return d;
        }

        private static void Write(HttpListenerContext ctx, int status, string json)
        {
            byte[] buf = Encoding.UTF8.GetBytes(json);
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.AddHeader("Cache-Control", "no-store");
            ctx.Response.AddHeader("X-Content-Type-Options", "nosniff");
            ctx.Response.ContentLength64 = buf.Length;
            ctx.Response.OutputStream.Write(buf, 0, buf.Length);
            ctx.Response.OutputStream.Close();
        }
    }
}
