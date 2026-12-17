using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace RimBridge.Core
{
    /// <summary>
    /// Mirrors the latest snapshot into a folder as one markdown file per section (health.md, colonists.md, ...), so a local
    /// agent can just read files. Runs on its own thread (never the game thread); files are rewritten atomically and only when
    /// their content changed. health.md is refreshed every cycle and says whether the data is stale.
    /// </summary>
    public sealed class SnapshotExporter
    {
        public const int IntervalMs = 3000;
        public static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>
        {
            {"colony", "game version, time, storyteller, DLCs, wealth, population"},
            {"world", "time of day, factions and their relations"},
            {"colonists", "every colonist: health, needs, mood thoughts, skills, traits, work, gear"},
            {"threats", "hostiles visible to the player"},
            {"resources", "stored resources, nutrition days"},
            {"power", "generation, consumption, batteries"},
            {"farms", "growing zones and hydroponics"},
            {"infrastructure", "buildings, zones, rooms, research"},
            {"animals", "colony animals, prisoners, slaves"},
            {"map", "biome, weather, temperature of the home map"},
            {"environment", "room temperatures, terrain, water, pollution"},
            {"tile", "visible ore, trees, plants, wild animals, soil"},
            {"growth", "fertility growth map per crop"},
            {"access", "forbidden / reachable counts"},
            {"maps", "every loaded map"},
            {"world_map", "settlements, caravans, sites on the world map"},
            {"alerts", "the game's alert list"},
            {"message_log", "recent letters and messages with text"},
            {"trade", "open trade window offers and prices"},
            {"quests", "offered and active quests with rewards"},
            {"incidents", "queued incidents (only with fair mode off)"},
            {"assignments", "Assign tab: outfit, drug, food and reading policies, allowed areas and each colonist's assignments"},
            {"bills", "production bills on every workbench"},
            {"rooms", "rooms with role, impressiveness, beauty, cleanliness, space and owners, and every bed with its owners"},
            {"conditions", "active game conditions on the map and the world, with time left, and the calendar"},
            {"dlc", "Biotech (genes, mechanitors, mechs), Ideology (ideoligion, precepts, roles) and Royalty (titles, permits, psylink)"},
            {"logistics", "defense (turrets, traps, walls), storage (stockpiles, shelves), work backlogs and food spoilage"},
            {"events", "recent letters and mental breaks (polled)"},
        };

        private readonly SnapshotStore store; private readonly EventBuffer events;
        private readonly Func<bool> gameRunning, enabled; private readonly string dir;
        private readonly Action<string> log; private readonly PerfStats perf;
        private readonly Dictionary<string, string> lastText = new Dictionary<string, string>();
        private readonly Dictionary<string, string> lastKey = new Dictionary<string, string>();   // section json + header the text was rendered from
        private Thread thread; private volatile bool running;
        private readonly object gate = new object();   // export thread vs the process-exit cleanup
        private readonly List<string> badSections = new List<string>();
        private string lastErr; private int errRepeats;
        private readonly string modVersion;

        public string Directory { get { return dir; } }

        public SnapshotExporter(SnapshotStore store, EventBuffer events, Func<bool> gameRunning, Func<bool> enabled, string dir, string modVersion, Action<string> log, PerfStats perf)
        {
            this.store = store; this.events = events; this.gameRunning = gameRunning; this.enabled = enabled; this.dir = dir;
            this.modVersion = modVersion; this.log = log ?? (s => { }); this.perf = perf;
        }

        public bool Start()
        {
            try
            {
                if (!FilePerms.PrepareFolder(dir)) { log("export folder refused (symlink or not restrictable): " + dir); return false; }
                running = true;
                RemoveOurLeftovers();
                thread = new Thread(Loop) { IsBackground = true, Name = "RimBridge-Export" };
                thread.Start();
                AppDomain.CurrentDomain.ProcessExit += (s, e) => DeleteAll();
                log("exporting markdown snapshots to " + dir);
                return true;
            }
            catch (Exception ex) { log("export disabled: " + ex.Message); return false; }
        }

        public void Stop() { running = false; }

        private void Loop()
        {
            while (running)
            {
                try { ExportOnce(); }
                catch (Exception ex)
                {
                    string m = ex.GetType().Name + ": " + ex.Message;       // same error every 3 s: log it once, then every 100th time
                    if (m != lastErr) { lastErr = m; errRepeats = 0; log("export error: " + m); }
                    else if (++errRepeats % 100 == 0) log("export error (still failing): " + m);
                }
                Thread.Sleep(IntervalMs);
            }
        }

        /// <summary>One export pass. Public for tests. Returns the number of files written.</summary>
        public int ExportOnce()
        {
            lock (gate) { return ExportLocked(); }
        }

        private int ExportLocked()
        {
            double t0 = PerfStats.NowMs;
            if (enabled != null && !enabled()) { DeleteAll(); return 0; }
            bool playing = true;
            try { playing = gameRunning == null || gameRunning(); } catch { }
            var snap = store.Current;
            int written = 0;
            if (!playing || snap == null)
            {
                foreach (string f in lastText.Keys.Where(k => k != "health").ToList()) { DeleteFile(f); lastText.Remove(f); lastKey.Remove(f); }
                written += WriteIfChanged("health", HealthText(null, false, playing));
                return written;
            }
            long age = SnapshotStore.NowMs - snap.CapturedAtMs;
            bool stale = age > BridgeServer.FreshMs;
            foreach (string name in BridgeServer.SectionOrder)
            {
                string json;
                if (!snap.Sections.TryGetValue(name, out json)) { if (lastText.ContainsKey(name)) { DeleteFile(name); lastText.Remove(name); lastKey.Remove(name); } continue; }
                int st; snap.SectionTicks.TryGetValue(name, out st);
                string desc; Descriptions.TryGetValue(name, out desc);
                string hdr = "game " + snap.GameVersion + " | section captured at tick " + st + " | fair mode " + (snap.FairMode ? "ON" : "OFF");
                string key = hdr + "\n" + json, prevKey;
                if (lastKey.TryGetValue(name, out prevKey) && prevKey == key && lastText.ContainsKey(name)) continue;   // unchanged: skip the render
                string rendered = MarkdownRenderer.Render(name, json, desc, hdr);
                if (rendered.Contains("(could not render:")) { if (!badSections.Contains(name)) badSections.Add(name); } else badSections.Remove(name);
                written += WriteIfChanged(name, rendered);
                lastKey[name] = key;
            }
            var ev = events.Since(Math.Max(0, snap.Tick - 120000));
            var ew = new JsonWriter().BeginArray();
            foreach (var e in ev) ew.BeginObject().Prop("tick", e.Tick).Prop("kind", e.Kind).Prop("label", e.Label).EndObject();
            written += WriteIfChanged("events", MarkdownRenderer.Render("events", ew.EndArray().ToString(), Descriptions["events"]));
            written += WriteIfChanged("health", HealthText(snap, stale, true));
            if (perf != null) perf.Record("export_total", PerfStats.NowMs - t0);
            return written;
        }

        private string HealthText(Snapshot snap, bool stale, bool playing)
        {
            var sb = new StringBuilder();
            sb.Append("# health\n\nRimBridge ").Append(modVersion).Append(" status. The other .md files in this folder contain the game data.\n\n");
            if (snap == null)
            {
                sb.Append("- game_loaded: no\n- note: ").Append(playing ? "no snapshot captured yet" : "main menu or loading").Append("\n");
                return sb.ToString();
            }
            long age = SnapshotStore.NowMs - snap.CapturedAtMs;
            sb.Append("- game_loaded: yes\n- game_version: ").Append(snap.GameVersion).Append('\n');
            sb.Append("- tick: ").Append(snap.Tick).Append('\n');
            sb.Append("- fair_mode: ").Append(snap.FairMode ? "ON (only what the player can see; no future events)" : "OFF (everything, including hidden info)").Append('\n');
            sb.Append("- stale: ").Append(stale ? "YES" : "no").Append('\n');
            sb.Append("- snapshot_age_s: ").Append((age / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            if (stale) sb.Append("- note: the game is not updating (window unfocused with Run in background off, or game hung). The data is the last known state.\n");
            if (badSections.Count > 0) sb.Append("- invalid_sections: ").Append(string.Join(", ", badSections)).Append(" (bridge bug: JSON could not be rendered)\n");
            if (snap.Errors.Count > 0) sb.Append("- errors: ").Append(string.Join("; ", snap.Errors)).Append('\n');
            if (perf != null)
            {
                var c = perf.Get("capture_total");
                if (c != null) sb.Append("- capture_ms: last ").Append(c.Last.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append(", avg ").Append(c.Avg.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append(", max ").Append(c.Max.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            }
            sb.Append("\n## files\n\n| file | tick | what |\n|---|---|---|\n");
            foreach (string name in BridgeServer.SectionOrder)
            {
                if (!snap.Sections.ContainsKey(name)) continue;
                int st; snap.SectionTicks.TryGetValue(name, out st);
                string d; Descriptions.TryGetValue(name, out d);
                sb.Append("| ").Append(name).Append(".md | ").Append(st).Append(" | ").Append(d).Append(" |\n");
            }
            sb.Append("| events.md | - | ").Append(Descriptions["events"]).Append(" |\n");
            return sb.ToString();
        }

        private int WriteIfChanged(string name, string text)
        {
            string prev;
            if (lastText.TryGetValue(name, out prev) && prev == text) return 0;
            string path = Path.Combine(dir, name + ".md");
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            FilePerms.RestrictToOwner(tmp, false);
            try { if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); }
            catch { File.Copy(tmp, path, true); File.Delete(tmp); }
            lastText[name] = text;
            return 1;
        }

        private void DeleteFile(string name)
        {
            try { string p = Path.Combine(dir, name + ".md"); if (File.Exists(p)) File.Delete(p); } catch { }
        }

        /// <summary>Removes every file the exporter wrote (game exit, export turned off).</summary>
        public void DeleteAll()
        {
            lock (gate) DeleteAllLocked();
        }

        /// <summary>Deletes files a previous (crashed) run left behind. Only files with RimBridge's own names are touched: the folder may be user-chosen.</summary>
        private void RemoveOurLeftovers()
        {
            var names = new List<string>(BridgeServer.SectionOrder) { "health", "events" };
            foreach (string n in names) { DeleteFile(n); try { File.Delete(Path.Combine(dir, n + ".md.tmp")); } catch { } }
        }

        private void DeleteAllLocked()
        {
            foreach (string k in lastText.Keys.ToList()) DeleteFile(k);
            lastText.Clear(); lastKey.Clear();
        }
    }
}
