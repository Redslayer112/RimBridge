using System;
using System.Collections.Generic;
using RimBridge.Core;
using RimWorld;
using Verse;

namespace RimBridge
{
    /// <summary>
    /// Runs on the game's main thread. Builds immutable snapshots; the HTTP thread only reads them.
    /// Captured from GameComponentUpdate (every frame, incl. paused) but throttled by wall-clock time.
    /// </summary>
    public class BridgeComponent : GameComponent
    {
        private const long FastIntervalMs = 1000;
        private const long PausedIntervalMs = 3000;      // game paused: state changes only through the player's UI
        private const long IdleAfterMs = 60000;          // no client for this long (and no snapshot files): stop capturing
        private bool wasIdle;
        private const long TileIntervalMs = 30000;

        private long lastFast = -1000000, lastTile = -1000000;
        private string tileJson, envJson, accessJson, growthJson, roomsJson, logisticsJson;
        private long lastRooms = -1000000, lastLogistics = -1000000, roomsMs, logisticsMs;
        private int roomsTick, logisticsTick;
        private Dictionary<string, string> growthExtras = new Dictionary<string, string>();
        private GrowthJob growthJob;
        private long lastGrowthDoneMs = -1000000;
        private int tileTick, envTick, accessTick, growthTick;
        private long tileMs, envMs, accessMs, growthMs;
        private bool lastFair = true;
        private readonly HashSet<int> seenLetters = new HashSet<int>();
        private readonly Dictionary<int, string> mentalStates = new Dictionary<int, string>();

        public BridgeComponent(Game game) { }

        public override void StartedNewGame() { Reset(); }
        public override void LoadedGame() { Reset(); }

        private void Reset()
        {
            BridgeMod.Events.Clear(); Collectors.ClearMessageLogCache();
            BridgeMod.Store.Clear();
            seenLetters.Clear(); mentalStates.Clear();
            tileJson = envJson = accessJson = growthJson = roomsJson = logisticsJson = null; lastRooms = lastLogistics = -1000000; growthJob = null; growthExtras = new Dictionary<string, string>();
            lastGrowthDoneMs = -1000000; lastFast = lastTile = -1000000; job = null; cache.Clear();
        }

        private long updateCalls, lastDiagMs;
        private static readonly bool Diag = Environment.GetEnvironmentVariable("RIMBRIDGE_DIAG") == "1";

        public override void GameComponentUpdate()
        {
            updateCalls++;
            if (Diag && SnapshotStore.NowMs - lastDiagMs >= 5000)
            {
                lastDiagMs = SnapshotStore.NowMs;
                Log.Message("[RimBridge Live][diag] updates=" + updateCalls + " tick=" + Find.TickManager.TicksGame + " paused=" + Find.TickManager.Paused);
            }
            double u0 = PerfStats.NowMs;
            TestHooks.Tick();
            if (BridgeMod.Settings != null && BridgeMod.Settings.keepRunningInBackground && !UnityEngine.Application.runInBackground)
                UnityEngine.Application.runInBackground = true;
            long now = SnapshotStore.NowMs;
            double g0 = PerfStats.NowMs;
            // Resource use scales with demand: capture slows while the game is paused and stops while nobody asks for data
            // (snapshot files count as demand, because file readers cannot be detected).
            var demand = BridgeMod.Server != null ? BridgeMod.Server.Demand : null;
            bool filesOn = BridgeMod.Settings != null && BridgeMod.Settings.exportFiles;
            bool idle = demand != null && !filesOn && demand.MsSinceRequest > IdleAfterMs;
            bool paused = Find.TickManager.Paused && !TradeSession.Active;      // an open trade window changes without ticks
            long interval = paused ? PausedIntervalMs : FastIntervalMs;
            if (demand != null) { demand.Idle = idle; demand.Mode = idle ? "idle" : (paused ? "paused" : "live"); }
            if (wasIdle && !idle) lastFast = -1000000;                          // a client just asked: capture immediately
            wasIdle = idle;
            if (!idle)
            try { StepGrowth(now); } catch (Exception ex) { growthJob = null; Log.ErrorOnce("[RimBridge Live] growth failed: " + ex, 0x52494D43); }
            BridgeMod.Perf.Record("growth_step", PerfStats.NowMs - g0);
            if (job == null && !idle && now - lastFast >= interval)
            {
                lastFast = now;
                job = CaptureSteps(now).GetEnumerator(); jobStartMs = PerfStats.NowMs; jobCpuMs = 0;
            }
            if (job != null)
            {
                bool more = true;
                try { more = Pump(job, BudgetMs, ref jobCpuMs); }
                catch (Exception ex) { more = false; Log.ErrorOnce("[RimBridge Live] capture failed: " + ex, 0x52494D42); }
                if (!more)
                {
                    job = null;
                    BridgeMod.Perf.Record("capture_total", jobCpuMs);                          // CPU spent (sum of slices)
                    BridgeMod.Perf.Record("capture_latency", PerfStats.NowMs - jobStartMs);    // wall time a cycle takes
                }
            }
            // The whole bridge cost of this frame; this is what a player could feel as a hitch.
            BridgeMod.Perf.Record("frame_total", PerfStats.NowMs - u0);
        }

        private void StepGrowth(long now)
        {
            Map map = Collectors.PrimaryMap();
            if (map == null) return;
            bool fair = Collectors.Fair;
            if (fair != lastFair)
            {
                lastFair = fair; growthJson = null; tileJson = envJson = accessJson = roomsJson = logisticsJson = null; lastTile = lastRooms = lastLogistics = -1000000; growthJob = null;
                cache.Clear(); job = null; lastFast = -1000000;
                // Turning fair mode ON: stop serving the snapshot that still contains the revealed data (clients see 503 for a moment).
                if (fair) BridgeMod.Store.Clear();
            }
            if (growthJob == null)
            {
                if (growthJson != null && now - lastGrowthDoneMs < 60000) return;
                var crops = new List<ThingDef>();
                foreach (Zone z in map.zoneManager.AllZones)
                {
                    var gz = z as Zone_Growing;
                    ThingDef d = gz != null ? gz.GetPlantDefToGrow() : null;
                    if (d != null && !crops.Contains(d)) crops.Add(d);
                }
                foreach (string name in new[] { "Plant_Rice", "Plant_Potato", "Plant_Corn", "Plant_Healroot" })
                {
                    ThingDef d = DefDatabase<ThingDef>.GetNamed(name, false);
                    if (d != null && !crops.Contains(d) && crops.Count < 4) crops.Add(d);
                }
                growthJob = new GrowthJob(map, crops, fair);
            }
            growthJob.Step();
            if (growthJob.Done)
            {
                var extras = new Dictionary<string, string>();
                string json;
                growthJob.Build(out json, extras);
                growthJson = json; growthExtras = extras; growthJob = null; lastGrowthDoneMs = now; growthTick = Find.TickManager.TicksGame; growthMs = now;
            }
        }

        // Capture is time-sliced: every frame runs at most BudgetMs of bridge work, so there is no hitch even with
        // a big colony. A cycle is a chain of small steps (one section, one colonist, ~1000 things/cells each).
        private const double BudgetMs = 3.0;
        private IEnumerator<bool> job;
        private double jobStartMs, jobCpuMs;

        private static bool Pump(IEnumerator<bool> j, double budgetMs, ref double cpu)
        {
            double t0 = PerfStats.NowMs;
            while (PerfStats.NowMs - t0 < budgetMs)
            {
                if (!j.MoveNext()) { cpu += PerfStats.NowMs - t0; return false; }
            }
            cpu += PerfStats.NowMs - t0;
            return true;
        }

        /// <summary>Wraps a step sequence: an exception ends only that part, and its total CPU time is recorded as scan:name.</summary>
        private static IEnumerable<bool> Guard(string name, IEnumerable<bool> inner, Snapshot snap)
        {
            var e = inner.GetEnumerator();
            double cpu = 0;
            while (true)
            {
                bool ok;
                double t0 = PerfStats.NowMs;
                try { ok = e.MoveNext(); }
                catch (Exception ex) { snap.Errors.Add(name + ": " + ex.GetType().Name + ": " + ex.Message); ok = false; }
                cpu += PerfStats.NowMs - t0;
                if (!ok) break;
                yield return true;
            }
            BridgeMod.Perf.Record("scan:" + name, cpu);
        }

        // Sections that change slowly are rebuilt less often than once a second.
        private static readonly Dictionary<string, int> SlowerSections = new Dictionary<string, int>
        { { "world_map", 5000 }, { "infrastructure", 3000 }, { "farms", 3000 }, { "assignments", 3000 }, { "bills", 3000 }, { "dlc", 3000 } };
        private sealed class CachedSection { public long BuiltMs, Ms; public string Json; public int Tick; }
        private readonly Dictionary<string, CachedSection> cache = new Dictionary<string, CachedSection>();

        private IEnumerable<bool> CaptureSteps(long startMs)
        {
            // Fair mode is read live by the collectors; remember it, and drop the whole cycle if the player flips it midway.
            bool fairAtStart = Collectors.Fair;
            var snap = new Snapshot
            {
                Tick = Find.TickManager.TicksGame,
                GameVersion = VersionControl.CurrentVersionString,
                FairMode = Collectors.Fair,
                CapturedAtMs = startMs
            };
            Map map = Collectors.PrimaryMap();

            var fast = new List<KeyValuePair<string, Func<string>>>
            {
                new KeyValuePair<string, Func<string>>("colony", () => Collectors.Colony(map)),
                new KeyValuePair<string, Func<string>>("world", () => Collectors.World(map)),
                new KeyValuePair<string, Func<string>>("threats", () => Collectors.Threats(map)),
                new KeyValuePair<string, Func<string>>("resources", () => Collectors.Resources(map)),
                new KeyValuePair<string, Func<string>>("map", () => Collectors.MapInfo(map)),
                new KeyValuePair<string, Func<string>>("power", () => Collectors.Power(map)),
                new KeyValuePair<string, Func<string>>("farms", () => Collectors.Farms(map)),
                new KeyValuePair<string, Func<string>>("infrastructure", () => Collectors.Infrastructure(map)),
                new KeyValuePair<string, Func<string>>("animals", () => Collectors.Animals(map)),
                new KeyValuePair<string, Func<string>>("maps", () => Collectors.Maps()),
                new KeyValuePair<string, Func<string>>("world_map", () => Collectors.WorldMap()),
                new KeyValuePair<string, Func<string>>("alerts", () => Collectors.Alerts()),
                new KeyValuePair<string, Func<string>>("message_log", () => Collectors.MessageLog()),
                new KeyValuePair<string, Func<string>>("trade", () => Collectors.Trade(map)),
                new KeyValuePair<string, Func<string>>("quests", () => Collectors.Quests()),
                new KeyValuePair<string, Func<string>>("incidents", () => Collectors.Incidents()),
                new KeyValuePair<string, Func<string>>("assignments", () => Collectors.Assignments(map)),
                new KeyValuePair<string, Func<string>>("bills", () => Collectors.Bills(map)),
                new KeyValuePair<string, Func<string>>("conditions", () => Collectors.Conditions(map)),
                new KeyValuePair<string, Func<string>>("dlc", () => Collectors.Dlc(map)),
            };
            foreach (var kv in fast)
            {
                int interval;
                CachedSection cs;
                if (SlowerSections.TryGetValue(kv.Key, out interval) && cache.TryGetValue(kv.Key, out cs) && startMs - cs.BuiltMs < interval)
                {
                    snap.Sections[kv.Key] = cs.Json; snap.SectionTicks[kv.Key] = cs.Tick; snap.SectionMs[kv.Key] = cs.Ms;   // reuse: changes rarely
                }
                else
                {
                    Section(snap, kv.Key, kv.Value);
                    if (SlowerSections.ContainsKey(kv.Key) && snap.Sections.ContainsKey(kv.Key))
                        cache[kv.Key] = new CachedSection { BuiltMs = startMs, Json = snap.Sections[kv.Key], Tick = snap.SectionTicks[kv.Key], Ms = snap.SectionMs[kv.Key] };
                }
                yield return true;
            }

            // colonists: one step per colonist (each can cost several ms: mood thoughts, health, skills...)
            double cpu = 0;
            var cw = new JsonWriter().BeginArray();
            List<Pawn> colonists = null;
            try { colonists = map != null ? Collectors.AllColonists() : new List<Pawn>(); } catch (Exception ex) { snap.Errors.Add("colonists: " + ex.Message); }
            if (colonists != null)
                foreach (Pawn p in colonists)
                {
                    double t0 = PerfStats.NowMs;
                    if (!p.Destroyed)
                    {
                        Pawn pawn = p;   // a failing colonist is dropped on its own; the rest of the list stays valid JSON
                        cw.Item(x => Collectors.WriteColonist(x, pawn),
                                ex => snap.Errors.Add("colonist " + pawn.LabelShort + ": " + ex.GetType().Name + ": " + ex.Message));
                    }
                    cpu += PerfStats.NowMs - t0;
                    yield return true;
                }
            snap.Sections["colonists"] = cw.EndArray().ToString();
            snap.SectionTicks["colonists"] = Find.TickManager.TicksGame; snap.SectionMs["colonists"] = SnapshotStore.NowMs;
            BridgeMod.Perf.Record("section:colonists", cpu);

            // slow scans (every 30 s), each spread over many frames
            if (startMs - lastTile >= TileIntervalMs || tileJson == null)
            {
                lastTile = startMs;
                string res = null;
                foreach (bool b in Guard("tile", Collectors.TileSteps(map, r => res = r), snap)) yield return true;
                if (res != null) { tileJson = res; tileTick = Find.TickManager.TicksGame; tileMs = SnapshotStore.NowMs; }
                res = null;
                foreach (bool b in Guard("environment", Collectors.EnvironmentSteps(map, r => res = r), snap)) yield return true;
                if (res != null) { envJson = res; envTick = Find.TickManager.TicksGame; envMs = SnapshotStore.NowMs; }
                res = null;
                foreach (bool b in Guard("access", Collectors.AccessSteps(map, r => res = r), snap)) yield return true;
                if (res != null) { accessJson = res; accessTick = Find.TickManager.TicksGame; accessMs = SnapshotStore.NowMs; }
            }
            // Rooms and logistics: time-sliced like the scans above, rebuilt every few seconds.
            if (startMs - lastRooms >= 5000 || roomsJson == null)
            {
                lastRooms = startMs; string res = null;
                foreach (bool b in Guard("rooms", Collectors.RoomSteps(map, r => res = r), snap)) yield return true;
                if (res != null) { roomsJson = res; roomsTick = Find.TickManager.TicksGame; roomsMs = SnapshotStore.NowMs; }
            }
            if (startMs - lastLogistics >= 8000 || logisticsJson == null)
            {
                lastLogistics = startMs; string res = null;
                foreach (bool b in Guard("logistics", Collectors.LogisticsSteps(map, r => res = r), snap)) yield return true;
                if (res != null) { logisticsJson = res; logisticsTick = Find.TickManager.TicksGame; logisticsMs = SnapshotStore.NowMs; }
            }
            if (roomsJson != null) { snap.Sections["rooms"] = roomsJson; snap.SectionTicks["rooms"] = roomsTick; snap.SectionMs["rooms"] = roomsMs; }
            if (logisticsJson != null) { snap.Sections["logistics"] = logisticsJson; snap.SectionTicks["logistics"] = logisticsTick; snap.SectionMs["logistics"] = logisticsMs; }
            // Slow sections are cached between scans; report the tick each one was really captured at.
            if (tileJson != null) { snap.Sections["tile"] = tileJson; snap.SectionTicks["tile"] = tileTick; snap.SectionMs["tile"] = tileMs; }
            if (envJson != null) { snap.Sections["environment"] = envJson; snap.SectionTicks["environment"] = envTick; snap.SectionMs["environment"] = envMs; }
            if (accessJson != null) { snap.Sections["access"] = accessJson; snap.SectionTicks["access"] = accessTick; snap.SectionMs["access"] = accessMs; }
            if (growthJson != null) { snap.Sections["growth"] = growthJson; snap.SectionTicks["growth"] = growthTick; snap.SectionMs["growth"] = growthMs; snap.Extras = growthExtras; }

            try { PollEvents(snap.Tick, map); }
            catch (Exception ex) { snap.Errors.Add("events: " + ex.Message); }

            if (Collectors.Fair != fairAtStart)
            {
                // The player flipped fair mode during this cycle: the data is a mix of both modes, so discard it and start over.
                tileJson = envJson = accessJson = roomsJson = logisticsJson = null; lastTile = lastRooms = lastLogistics = -1000000; lastFast = -1000000; cache.Clear();
                yield break;
            }
            snap.CapturedAtMs = SnapshotStore.NowMs;     // freshness = when the snapshot was completed
            BridgeMod.Store.Publish(snap);
        }

        private static void Section(Snapshot snap, string name, Func<string> build)
        {
            double t0 = PerfStats.NowMs;
            try { snap.Sections[name] = build(); snap.SectionTicks[name] = Find.TickManager.TicksGame; snap.SectionMs[name] = SnapshotStore.NowMs; }
            catch (Exception ex) { snap.Errors.Add(name + ": " + ex.GetType().Name + ": " + ex.Message); }
            BridgeMod.Perf.Record("section:" + name, PerfStats.NowMs - t0);
        }

        /// <summary>Hook-free event capture: new letters + colonist mental-state changes.</summary>
        private void PollEvents(int tick, Map map)
        {
            foreach (Letter l in Find.LetterStack.LettersListForReading)
            {
                if (!seenLetters.Add(l.ID)) continue;
                BridgeMod.Events.Add(l.arrivalTick > 0 ? l.arrivalTick : tick, "letter",
                    Collectors.Clean(l.Label.ToString()), l.def != null ? l.def.defName : "");
            }
            if (map == null) return;
            foreach (Pawn p in Collectors.AllColonists())
            {
                string cur = p.MentalState != null ? p.MentalState.def.defName : null;
                string prev;
                mentalStates.TryGetValue(p.thingIDNumber, out prev);
                if (cur != prev)
                {
                    mentalStates[p.thingIDNumber] = cur;
                    if (cur != null)
                        BridgeMod.Events.Add(tick, "mental_break", p.LabelShort + ": " + cur, p.MentalState.def.defName);
                }
            }
        }
    }
}
