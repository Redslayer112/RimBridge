using System;
using System.Collections.Generic;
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
        public const string ModVersion = "0.8.0";
        public const long FreshMs = 10000;

        public static readonly string[] SectionOrder = { "colony", "world", "colonists", "threats", "resources", "power", "farms", "infrastructure", "animals", "map", "environment", "tile", "growth", "access", "maps", "world_map", "alerts", "message_log", "trade", "quests", "incidents", "assignments", "bills", "rooms", "conditions", "dlc", "logistics" };

        private readonly SnapshotStore store;
        private readonly EventBuffer events;
        private readonly string token;
        private readonly int port;
        private readonly Action<string> log;
        private readonly Func<bool> gameRunning;
        public PerfStats Perf;
        public readonly DemandTracker Demand = new DemandTracker();
        /// <summary>How long a request waits for the game thread to wake from idle capture before answering with the old snapshot.</summary>
        public int IdleWaitMs = 2000;
        private long lastIdleWaitMs = long.MinValue / 2;
        internal int IdleWaitCount;                     // number of waits actually performed (test seam)
        /// <summary>Transport selection; set before Start(). Auto tries HttpListener and falls back to the built-in TCP server.</summary>
        public ServerBackend Backend = ServerBackend.Auto;
        /// <summary>Read timeout for the TCP transport (whole request must arrive within this time).</summary>
        public int TcpReadTimeoutMs = 5000;
        private IHttpTransport transport;
        internal Func<BridgeServer, int, IHttpTransport> HttpListenerFactory = (srv, p) => new HttpListenerTransport(srv, p);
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
        /// <summary>"httplistener" or "tcp" once started.</summary>
        public string BackendName { get { return transport != null ? transport.Name : null; } }

        /// <summary>Strict: binds exactly the configured port (see <see cref="PortSearch"/> for a search).</summary>
        public bool Start()
        {
            string lastError = null;
            if (PortInUse(port)) { log("failed to start server on port " + port + ": port in use"); running = false; return false; }
            running = true;   // before a transport starts: its accept loop checks this flag from the first moment
            if (Backend != ServerBackend.Tcp)
            {
                var t = HttpListenerFactory(this, port);
                if (t.Start(out lastError)) return Started(t);
            }
            if (Backend != ServerBackend.HttpListener)
            {
                var t = new TcpTransport(this, port, TcpReadTimeoutMs);
                string err;
                if (t.Start(out err)) { if (lastError != null) log("HttpListener unavailable (" + lastError + "); using the built-in TCP server"); return Started(t); }
                lastError = err;
            }
            running = false;
            log("failed to start server on port " + port + ": " + lastError);
            return false;
        }

        private static bool PortInUse(int p)
        {
            try { var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, p); probe.Start(); probe.Stop(); return false; }
            catch (System.Net.Sockets.SocketException) { return true; }
        }

        private bool Started(IHttpTransport t)
        {
            transport = t; running = true;
            log("listening on 127.0.0.1:" + port + " (" + t.Name + ")");
            return true;
        }

        public void Stop()
        {
            running = false;
            try { if (transport != null) transport.Stop(); } catch { }
        }

        internal bool TryEnter()
        {
            if (Interlocked.Increment(ref inflight) > MaxInflight) { Interlocked.Decrement(ref inflight); return false; }
            return true;
        }
        internal void Leave() { Interlocked.Decrement(ref inflight); }
        internal bool IsRunning { get { return running; } }
        internal void Log(string s) { log(s); }

        /// <summary>Transport-neutral entry point: request in, response out. Never throws.</summary>
        public HttpResult Handle(HttpRequestInfo req)
        {
            double t0 = PerfStats.NowMs;
            try { return HandleCore(req); }
            catch (Exception ex)
            {
                log("handler error: " + ex.GetType().Name + ": " + ex.Message);
                return Json(500, "{\"error\":\"internal error\"}");
            }
            finally { if (Perf != null) Perf.Record("http_request", PerfStats.NowMs - t0); }
        }

        /// <summary>
        /// Capture is idle because nobody asked for a while. The request that just arrived wakes it (the game thread notices within a frame);
        /// wait briefly for the fresh snapshot instead of answering with a minutes-old one. At most one wait per few seconds, so a frozen
        /// game cannot delay every request.
        /// </summary>
        private void WaitForWake()
        {
            long start = SnapshotStore.NowMs;
            if (start - lastIdleWaitMs < IdleWaitMs * 2) return;
            Interlocked.Increment(ref IdleWaitCount);
            lastIdleWaitMs = long.MaxValue / 2;           // concurrent requests during this wait do not start another one
            while (SnapshotStore.NowMs - start < IdleWaitMs && !store.IsFresh(FreshMs)) Thread.Sleep(40);
            lastIdleWaitMs = SnapshotStore.NowMs;         // the cooldown runs from the end of the wait, so a slow client keeps its margin
        }

        /// <summary>DNS-rebinding guard: the Host header must name loopback (with this server's port, or none).</summary>
        internal bool HostAllowed(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            string h = host.Trim().ToLowerInvariant(), p = null;
            int i = h.LastIndexOf(':');
            if (i > 0 && h.IndexOf(']') < i) { p = h.Substring(i + 1); h = h.Substring(0, i); }
            if (h != "127.0.0.1" && h != "localhost") return false;
            return p == null || p == port.ToString();
        }

        private HttpResult HandleCore(HttpRequestInfo req)
        {
            if (!HostAllowed(req.Host)) return Json(400, "{\"error\":\"invalid Host header\"}");
            if (req.Method != "GET") return Json(405, "{\"error\":\"read-only: GET only\"}");
            if (!Auth.Check(req.Authorization, token)) return Json(401, "{\"error\":\"missing or invalid bearer token\"}");

            string path = (req.Path ?? "/").TrimEnd('/');
            if (path.Length == 0) path = "/";
            Dictionary<string, string> query;
            try { query = ParseQuery(req.Query); }
            catch (UriFormatException) { return Json(400, "{\"error\":\"malformed query string\"}"); }
            Demand.Touch();
            if (Demand.Idle) WaitForWake();
            var snap = store.Current;
            bool fresh = store.IsFresh(FreshMs);
            // gameRunning reads only the game's program state (a plain static), never game objects.
            bool playing = true;
            try { playing = gameRunning == null || gameRunning(); } catch { }

            if (path == "/health")
            {
                var w = new JsonWriter().BeginObject();
                w.Prop("ok", true).Prop("mod_version", ModVersion).Prop("port", port).Prop("backend", BackendName).Prop("capture_mode", Demand.Mode).Prop("game_loaded", playing && snap != null).Prop("stale", playing && snap != null && !fresh);
                if (snap != null) w.Prop("fair_mode", snap.FairMode);
                if (snap != null)
                {
                    w.Prop("game_version", snap.GameVersion).Prop("tick", snap.Tick)
                     .Prop("snapshot_age_ms", SnapshotStore.NowMs - snap.CapturedAtMs);
                    var cap = Perf != null ? Perf.Get("capture_total") : null;
                    if (cap != null) w.Prop("capture_ms_last", Math.Round(cap.Last, 2)).Prop("capture_ms_avg", Math.Round(cap.Avg, 2)).Prop("capture_ms_max", Math.Round(cap.Max, 2));
                }
                w.EndObject();
                return Json(200, w.ToString());
            }

            if (path == "/perf")
            {
                var pw = new JsonWriter().BeginObject().Prop("game_loaded", playing && snap != null);
                pw.Name("data").Raw(Perf != null ? Perf.ToJson() : "{}").EndObject();
                return Json(200, pw.ToString());
            }

            if (!playing || snap == null)
            {
                return Json(503, "{\"error\":\"no game loaded (main menu, loading, or no snapshot captured yet)\"}");
            }
            // A game that is loaded but not updating (window unfocused with Run in background off) is effectively
            // frozen, so its last snapshot is still an accurate picture. Serve it, flagged stale.
            bool stale = !fresh;

            string fmt;
            bool md = query.TryGetValue("format", out fmt) && (fmt == "md" || fmt == "text");
            HttpResult mdResult;
            if (md && TryMarkdown(path, query, snap, stale, out mdResult)) return mdResult;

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
                return Json(200, w.ToString());
            }

            if (path == "/snapshot" || path == "/all-info")   // /all-info is the old name, kept for older rimbridge-mcp versions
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
                return Json(200, w.ToString());
            }

            if (path == "/growth/grid")
            {
                string crop;
                if (!query.TryGetValue("crop", out crop) || string.IsNullOrEmpty(crop)) { return Json(400, "{\"error\":\"missing ?crop=<plant defName>\"}"); }
                string grid;
                if (!snap.Extras.TryGetValue("growth_grid:" + crop, out grid)) { return Json(404, "{\"error\":\"no grid for that crop (not computed yet or unknown crop)\"}"); }
                var gw = Envelope(snap, stale);
                gw.Name("data").Raw(grid).EndObject();
                return Json(200, gw.ToString());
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
                return Json(200, w.ToString());
            }

            return Json(404, "{\"error\":\"unknown endpoint\"}");
        }

        private bool TryMarkdown(string path, Dictionary<string, string> query, Snapshot snap, bool stale, out HttpResult result)
        {
            result = null;
            string head = "game " + snap.GameVersion + " | tick " + snap.Tick + " | fair mode " + (snap.FairMode ? "ON" : "OFF") + (stale ? " | STALE (game not updating; last known state)" : "");
            var sb = new StringBuilder();
            if (path == "/snapshot" || path == "/all-info")   // /all-info is the old name, kept for older rimbridge-mcp versions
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
            result = Result(200, "text/markdown; charset=utf-8", sb.ToString());
            return true;
        }

        private static JsonWriter Envelope(Snapshot snap, bool stale)
        {
            var w = new JsonWriter().BeginObject();
            w.Prop("tick", snap.Tick).Prop("game_version", snap.GameVersion)
             .Prop("snapshot_age_ms", SnapshotStore.NowMs - snap.CapturedAtMs).Prop("fair_mode", snap.FairMode);
            w.Prop("stale", stale);
            if (stale)
                w.Prop("stale_reason", "The game is not updating (window unfocused with Options > Run in background off, "
                     + "or game hung). The data is the last known state. Focusing the window or enabling Run in background resumes updates.");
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

        private static HttpResult Json(int status, string json) { return Result(status, "application/json; charset=utf-8", json); }

        private static HttpResult Result(int status, string contentType, string body)
        {
            return new HttpResult { Status = status, ContentType = contentType, Body = Encoding.UTF8.GetBytes(body) };
        }
    }
}
