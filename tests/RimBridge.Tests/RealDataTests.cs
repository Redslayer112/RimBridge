using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using RimBridge.Core;
using Xunit;

/// <summary>
/// Regression tests over sanitized captures of a real RimWorld 1.6.4633 colony (tests/fixtures/real-1.6.4633).
/// They pin the real shapes: every section parses, renders to markdown without loss, matches the golden output, keeps the fields
/// the MCP server relies on, and survives the exporter and the server unchanged. Golden files are refreshed with UPDATE_GOLDEN=1.
/// </summary>
public class RealDataTests : IDisposable
{
    private static readonly string Dir = FixtureDir();
    private static string FixtureDir()
    {
        string d = AppContext.BaseDirectory;
        while (d != null && !File.Exists(Path.Combine(d, "RimBridge.slnx"))) d = Path.GetDirectoryName(d);
        Assert.NotNull(d);
        return Path.Combine(d, "tests", "fixtures", "real-1.6.4633");
    }

    private static string Json(string name) { return File.ReadAllText(Path.Combine(Dir, name + ".json")); }
    private static JObj Obj(object o) { return (JObj)o; }
    private static object Get(JObj o, string key) { foreach (var kv in o) if (kv.Key == key) return kv.Value; return null; }
    private static List<object> Arr(object o) { return (List<object>)o; }

    private readonly string temp = Path.Combine(Path.GetTempPath(), "rb-real-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(temp, true); } catch { } }

    [Fact]
    public void EverySectionHasAFixtureThatParses()
    {
        foreach (string s in BridgeServer.SectionOrder.Concat(new[] { "events", "trade_open" }))
        {
            Assert.True(File.Exists(Path.Combine(Dir, s + ".json")), "missing fixture: " + s);
            Assert.NotNull(MiniJson.Parse(Json(s)));
        }
    }

    [Fact]
    public void EverySectionRendersToMarkdownWithoutLoss()
    {
        foreach (string s in BridgeServer.SectionOrder)
        {
            string md = MarkdownRenderer.Render(s, Json(s), "fixture");
            Assert.DoesNotContain("could not render", md);
            Assert.False(Regex.IsMatch(md, @"\bNaN\b|\[object|\bundefined\b"), s + " contains an unrendered value");
            Assert.True(md.Length < 60000, s + " renders to " + md.Length + " characters");
        }
    }

    [Fact]
    public void MarkdownMatchesTheGoldenFiles()
    {
        string golden = Path.Combine(Dir, "golden"); Directory.CreateDirectory(golden);
        bool update = Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1";
        var changed = new List<string>();
        foreach (string s in BridgeServer.SectionOrder.Concat(new[] { "trade_open" }))
        {
            string name = s == "trade_open" ? "trade" : s;
            string md = MarkdownRenderer.Render(name, Json(s), "game 1.6.4633 | fixture").Replace("\r\n", "\n");
            string file = Path.Combine(golden, s + ".md");
            if (update || !File.Exists(file)) { File.WriteAllText(file, md); continue; }
            if (File.ReadAllText(file).Replace("\r\n", "\n") != md) changed.Add(s);
        }
        Assert.True(changed.Count == 0, "markdown changed for: " + string.Join(", ", changed) + " (run with UPDATE_GOLDEN=1 if intended)");
    }

    [Fact]
    public void ColonistsKeepEveryFieldTheMcpServerReads()
    {
        var list = Arr(MiniJson.Parse(Json("colonists")));
        Assert.True(list.Count >= 10);
        foreach (JObj c in list)
        {
            foreach (string k in new[] { "name", "full_name", "location", "health_pct", "downed", "drafted", "job", "needs", "skills", "traits", "mood_thoughts", "injuries", "work", "gear" })
                Assert.True(Get(c, k) != null || k == "job", "colonist is missing " + k);
            var needs = Obj(Get(c, "needs")); Assert.NotNull(Get(needs, "mood")); Assert.NotNull(Get(needs, "mood_break_min"));
            Assert.IsType<JObj>(Get(c, "skills")); Assert.IsType<List<object>>(Get(c, "traits"));
            var work = Obj(Get(c, "work")); Assert.IsType<bool>(Get(work, "manual_priorities")); Assert.IsType<JObj>(Get(work, "priorities")); Assert.IsType<List<object>>(Get(work, "cannot_do"));
            Assert.Matches(@"^[A-Za-z]+ \d+(-\d+)?(, [A-Za-z]+ \d+(-\d+)?)*$", (string)Get(c, "schedule"));
            Assert.False(string.IsNullOrEmpty((string)Get(c, "schedule_now")));
            foreach (JObj t in Arr(Get(c, "mood_thoughts"))) { Assert.True(Get(t, "label") != null || (double)Get(t, "mood_offset") == 0, "a thought without a label must at least be neutral");   // the capture predates the label fallback in the mod
                 Assert.IsType<double>(Get(t, "mood_offset")); Assert.IsType<double>(Get(t, "count")); }
            foreach (JObj i in Arr(Get(c, "injuries"))) { Assert.NotNull(Get(i, "label")); Assert.IsType<bool>(Get(i, "permanent")); Assert.IsType<bool>(Get(i, "needs_treatment")); }
        }
    }

    [Fact]
    public void AssignmentsKeepTheirContractAndPolicyCountsAddUp()
    {
        var a = Obj(MiniJson.Parse(Json("assignments")));
        var colonists = Arr(Get(a, "colonists")); Assert.True(colonists.Count >= 10);
        foreach (JObj c in colonists)
            foreach (string k in new[] { "name", "outfit", "drug_policy", "food_policy", "allowed_area" }) Assert.True(Get(c, k) is string, "assignment is missing " + k);
        foreach (var (list, field) in new[] { ("outfits", "outfit"), ("drug_policies", "drug_policy"), ("food_policies", "food_policy") })
        {
            var policies = Arr(Get(a, list)); Assert.NotEmpty(policies);
            double used = 0; foreach (JObj p in policies) { Assert.True(Get(p, "name") is string); used += (double)Get(p, "colonists"); }
            Assert.Equal(colonists.Count, (int)used);          // every colonist uses exactly one policy of each kind
        }
        foreach (JObj area in Arr(Get(a, "areas"))) { Assert.True(Get(area, "name") is string); Assert.IsType<double>(Get(area, "cells")); }
    }

    [Fact]
    public void PeopleHaveAKindAndPrisonersCarryTheirInteractionMode()
    {
        var people = Arr(MiniJson.Parse(Json("colonists"))); int colonists = 0;
        foreach (JObj p in people)
        {
            string kind = (string)Get(p, "kind"); Assert.Contains(kind, new[] { "colonist", "slave", "prisoner" });
            if (kind == "colonist") colonists++;
            if (kind == "prisoner") { var pr = Obj(Get(p, "prisoner")); Assert.True(Get(pr, "mode") is string); Assert.IsType<double>(Get(pr, "resistance")); }
            else Assert.Null(Get(p, "prisoner"));
        }
        Assert.True(colonists >= 10);
        var animals = Obj(MiniJson.Parse(Json("animals")));
        Assert.Null(Get(animals, "prisoners")); Assert.Null(Get(animals, "slaves"));      // people are listed with the colonists
    }

    [Fact]
    public void RoomsListFurnitureWithoutWiringOrAnimalBeds()
    {
        var rooms = Arr(Get(Obj(MiniJson.Parse(Json("rooms"))), "rooms"));
        Assert.Contains(rooms.Cast<JObj>(), r => Get(r, "furniture") is JObj f && f.Count > 0);
        foreach (JObj r in rooms) foreach (var kv in Obj(Get(r, "furniture")))
        { Assert.DoesNotContain("conduit", kv.Key, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("animal sleeping", kv.Key); Assert.IsType<double>(kv.Value); }
    }

    [Fact]
    public void OreVeinsAreCountedOnlyFromUncoveredCellsAndAddUp()
    {
        var tile = Obj(MiniJson.Parse(Json("tile")));
        var cells = Obj(Get(tile, "ore_cells")); var veins = Arr(Get(tile, "ore_veins"));
        var perType = new Dictionary<string, double>();
        foreach (JObj v in veins) { string ore = (string)Get(v, "ore"); perType[ore] = perType.GetValueOrDefault(ore) + (double)Get(v, "cells"); Assert.IsType<double>(Get(v, "distance")); Assert.Contains((string)Get(v, "direction"), new[] { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" }); }
        foreach (var kv in perType) Assert.True(kv.Value <= (double)Get(cells, kv.Key), kv.Key + ": the listed veins cannot hold more cells than were counted");   // listed veins are capped at the 30 nearest
    }

    [Fact]
    public void ResearchListsFinishedProjectsAndAvailableOnes()
    {
        var r = Obj(Get(Obj(MiniJson.Parse(Json("infrastructure"))), "research"));
        var finished = Arr(Get(r, "finished_projects")); Assert.Equal((int)(double)Get(r, "finished"), finished.Count);
        foreach (object f in finished) Assert.True(f is string s && s.Length > 0);
        foreach (JObj a in Arr(Get(r, "available"))) { Assert.True(Get(a, "def") is string && Get(a, "label") is string); Assert.IsType<double>(Get(a, "cost")); Assert.True(Get(a, "tech_level") is string); }
    }

    [Fact]
    public void RoomsAndBedsKeepTheirContract()
    {
        var r = Obj(MiniJson.Parse(Json("rooms")));
        var rooms = Arr(Get(r, "rooms")); Assert.NotEmpty(rooms); Assert.True((double)Get(r, "room_count") >= rooms.Count);
        foreach (JObj room in rooms)
        {
            foreach (string k in new[] { "cells", "temperature_c", "impressiveness", "beauty", "cleanliness", "space", "wealth" }) Assert.IsType<double>(Get(room, k));
            Assert.IsType<bool>(Get(room, "prison_cell")); Assert.IsType<List<object>>(Get(room, "owners"));
            if (Get(room, "impressiveness_stage") != null) Assert.True(Get(room, "impressiveness_stage") is string s && s.Length > 0);
        }
        foreach (JObj bed in Arr(Get(r, "beds"))) { Assert.True(Get(bed, "bed") is string); Assert.IsType<bool>(Get(bed, "medical")); Assert.IsType<List<object>>(Get(bed, "owners")); }
        Assert.IsType<double>(Get(r, "animal_sleeping_spots"));
    }

    [Fact]
    public void ConditionsDlcAndLogisticsKeepTheirContract()
    {
        var c = Obj(MiniJson.Parse(Json("conditions")));
        Assert.IsType<List<object>>(Get(c, "map")); Assert.IsType<List<object>>(Get(c, "world")); Assert.True(Get(c, "season") is string); Assert.IsType<double>(Get(c, "day_of_season"));
        foreach (JObj cond in Arr(Get(c, "map"))) { Assert.True(Get(cond, "def") is string && Get(cond, "label") is string); Assert.IsType<bool>(Get(cond, "permanent")); }

        var d = Obj(MiniJson.Parse(Json("dlc")));
        foreach (string k in new[] { "biotech", "ideology", "royalty" }) Assert.IsType<bool>(Get(d, k));
        if ((bool)Get(d, "biotech")) foreach (JObj x in Arr(Get(d, "xenotypes"))) { Assert.True(Get(x, "name") is string && Get(x, "xenotype") is string); Assert.IsType<List<object>>(Get(x, "genes")); }
        if ((bool)Get(d, "ideology")) { var i = Obj(Get(d, "ideoligion")); Assert.True(Get(i, "name") is string); Assert.IsType<List<object>>(Get(i, "precepts")); Assert.IsType<List<object>>(Get(i, "roles")); }

        var l = Obj(MiniJson.Parse(Json("logistics")));
        var backlogs = Obj(Get(l, "backlogs")); foreach (string k in new[] { "items_to_haul", "filth_to_clean", "buildings_to_repair", "blueprints_waiting", "construction_frames" }) Assert.IsType<double>(Get(backlogs, k));
        var sp = Obj(Get(l, "spoilage")); Assert.True((double)Get(sp, "rotting_within_2_days") + (double)Get(sp, "already_rotting") <= (double)Get(sp, "perishable_stacks"));
        foreach (JObj z in Arr(Get(Obj(Get(l, "storage")), "stockpiles"))) { Assert.True(Get(z, "name") is string && Get(z, "priority") is string); Assert.IsType<double>(Get(z, "stored_stacks")); }
        Assert.IsType<JObj>(Get(Obj(Get(l, "defense")), "turrets"));
    }

    [Fact]
    public void BillsKeepTheirContract()
    {
        var b = Obj(MiniJson.Parse(Json("bills")));
        var benches = Arr(Get(b, "workbenches")); Assert.NotEmpty(benches);
        int total = 0;
        foreach (JObj bench in benches)
        {
            Assert.True(Get(bench, "bench") is string && Get(bench, "def") is string); Assert.IsType<bool>(Get(bench, "powered"));
            foreach (JObj bill in Arr(Get(bench, "bills")))
            {
                total++;
                Assert.True(Get(bill, "recipe") is string); Assert.IsType<bool>(Get(bill, "suspended")); Assert.IsType<double>(Get(bill, "skill_min")); Assert.IsType<double>(Get(bill, "skill_max"));
                string mode = (string)Get(bill, "repeat_mode");
                if (mode == "RepeatCount") Assert.IsType<double>(Get(bill, "remaining"));
                if (mode == "TargetCount") Assert.IsType<double>(Get(bill, "target"));
            }
        }
        Assert.Equal(total, (int)(double)Get(b, "total_bills"));
    }

    [Fact]
    public void AnimalTrainingKeepsItsContract()
    {
        var a = Obj(MiniJson.Parse(Json("animals")));
        var training = Arr(Get(a, "training")); Assert.NotEmpty(training);
        foreach (JObj t in training)
        {
            Assert.True(Get(t, "name") is string && Get(t, "kind") is string && Get(t, "allowed_area") is string);
            var learned = Arr(Get(t, "learned")); var can = Arr(Get(t, "can_learn"));
            Assert.Empty(learned.Intersect(can));              // a skill is either learned or still learnable, never both
        }
    }

    [Fact]
    public void ScheduleRunsCoverAll24HoursExactlyOnce()
    {
        foreach (JObj c in Arr(MiniJson.Parse(Json("colonists"))))
        {
            int hours = 0, next = 0;
            foreach (string run in ((string)Get(c, "schedule")).Split(new[] { ", " }, StringSplitOptions.None))
            {
                var m = Regex.Match(run, @" (\d+)(?:-(\d+))?$"); int a = int.Parse(m.Groups[1].Value), b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : a;
                Assert.Equal(next, a); Assert.True(b >= a); hours += b - a + 1; next = b + 1;
            }
            Assert.Equal(24, hours);
        }
    }

    [Fact]
    public void QuestsTradeWorldAndAlertsKeepTheirContract()
    {
        var q = Obj(MiniJson.Parse(Json("quests")));
        foreach (JObj quest in Arr(Get(q, "offered")))
        {
            foreach (string k in new[] { "id", "name", "state", "factions", "requirements", "reward_choices" }) Assert.NotNull(Get(quest, k));
            Assert.Null(Get(quest, "threat_points"));       // fair mode: quest internals are absent
            Assert.Null(Get(quest, "challenge_rating"));
            foreach (JObj opt in Arr(Get(quest, "reward_choices"))) { Assert.IsType<double>(Get(opt, "total_market_value")); Assert.NotEmpty(Arr(Get(opt, "rewards"))); }
        }
        var t = Obj(MiniJson.Parse(Json("trade_open")));
        Assert.Equal(true, Get(t, "window_open"));
        foreach (string side in new[] { "player_can_buy", "player_can_sell" })
            foreach (JObj row in Arr(Get(t, side))) { Assert.NotNull(Get(row, "label")); Assert.IsType<double>(Get(row, "count")); Assert.IsType<double>(Get(row, "price_each")); }
        Assert.IsType<bool>(Get(Obj(MiniJson.Parse(Json("trade"))), "window_open"));
        var wm = Obj(MiniJson.Parse(Json("world_map")));
        foreach (string k in new[] { "settlements_total", "settlements_by_faction", "settlements", "player_settlements", "caravans", "sites" }) Assert.NotNull(Get(wm, k));
        foreach (JObj f in Arr(Get(wm, "settlements_by_faction"))) { Assert.NotNull(Get(f, "faction")); Assert.IsType<double>(Get(f, "settlements")); Assert.IsType<double>(Get(f, "nearest_distance_tiles")); }
        foreach (JObj a in Arr(MiniJson.Parse(Json("alerts")))) { Assert.NotNull(Get(a, "label")); Assert.NotNull(Get(a, "priority")); Assert.NotNull(Get(a, "explanation")); }
        Assert.Equal(false, Get(Obj(MiniJson.Parse(Json("incidents"))), "available"));      // fair mode hides the incident queue
        Assert.Null(Get(Obj(MiniJson.Parse(Json("colony"))), "threat_points_now"));
    }

    [Fact]
    public void ExporterWritesEveryFixtureSectionAsValidMarkdown()
    {
        var snap = new Snapshot { Tick = 100, GameVersion = "1.6.4633", CapturedAtMs = SnapshotStore.NowMs };
        foreach (string s in BridgeServer.SectionOrder) { snap.Sections[s] = Json(s); snap.SectionTicks[s] = 100; }
        var store = new SnapshotStore(); store.Publish(snap);
        var e = new SnapshotExporter(store, new EventBuffer(5), () => true, () => true, temp, "t", null, new PerfStats());
        Assert.True(FilePerms.PrepareFolder(temp)); e.ExportOnce();
        foreach (string s in BridgeServer.SectionOrder) Assert.True(new FileInfo(Path.Combine(temp, s + ".md")).Length > 20, s);
        string health = File.ReadAllText(Path.Combine(temp, "health.md"));
        Assert.DoesNotContain("invalid_sections", health); Assert.Contains("colonists.md", health);
        long total = Directory.GetFiles(temp, "*.md").Sum(f => new FileInfo(f).Length);
        Assert.InRange(total, 20000, 150000);
    }

    [Fact]
    public async Task ServerServesRealShapesAsValidJsonAndMarkdown()
    {
        var snap = new Snapshot { Tick = 100, GameVersion = "1.6.4633", CapturedAtMs = SnapshotStore.NowMs };
        foreach (string s in BridgeServer.SectionOrder) snap.Sections[s] = Json(s);
        var store = new SnapshotStore(); store.Publish(snap);
        string token = Auth.GenerateToken();
        int port;
        var server = TestPort.Start(p => new BridgeServer(store, new EventBuffer(5), token, p, null, () => true) { Backend = ServerBackend.Tcp }, out port);
        try
        {
            using (var http = new HttpClient())
            {
                async Task<string> Get(string path)
                {
                    var req = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:" + port + path); req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                    var res = await http.SendAsync(req); Assert.Equal(200, (int)res.StatusCode); return await res.Content.ReadAsStringAsync();
                }
                foreach (string s in BridgeServer.SectionOrder) Assert.NotNull(MiniJson.Parse(await Get("/" + s)));       // the envelope plus the real section is valid JSON
                Assert.NotNull(MiniJson.Parse(await Get("/snapshot")));
                string md = await Get("/snapshot?format=md");
                Assert.DoesNotContain("could not render", md); Assert.Contains("# colonists", md);
            }
        }
        finally { server.Stop(); }
    }
}
