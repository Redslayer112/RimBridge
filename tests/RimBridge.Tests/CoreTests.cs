using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using RimBridge.Core;
using Xunit;

public class JsonWriterTests
{
    [Fact]
    public void WritesNestedStructuresWithCommas()
    {
        var w = new JsonWriter().BeginObject()
            .Prop("a", 1).Prop("b", "x")
            .Name("arr").BeginArray().Value(1).Value(2).BeginObject().Prop("k", true).EndObject().EndArray()
            .Name("empty").BeginArray().EndArray()
            .EndObject();
        Assert.Equal("{\"a\":1,\"b\":\"x\",\"arr\":[1,2,{\"k\":true}],\"empty\":[]}", w.ToString());
    }

    [Theory]
    [InlineData("quote\"back\\slash", "\"quote\\\"back\\\\slash\"")]
    [InlineData("line\nbreak\ttab", "\"line\\nbreak\\ttab\"")]
    [InlineData("ctl\u0001", "\"ctl\\u0001\"")]
    [InlineData("Ünïcödé 日本語 🎲", "\"Ünïcödé 日本語 🎲\"")]
    public void EscapesStrings(string input, string expected)
    {
        Assert.Equal(expected, new JsonWriter().Value(input).ToString());
    }

    [Fact]
    public void NullAndNonFiniteBecomeNull()
    {
        Assert.Equal("[null,null,null]", new JsonWriter().BeginArray().Value((string)null).Value(double.NaN).Value(double.PositiveInfinity).EndArray().ToString());
    }

    [Fact]
    public void RawEmbedsFragmentAndEmptyBecomesNull()
    {
        Assert.Equal("{\"x\":{\"y\":1},\"z\":null}", new JsonWriter().BeginObject().Name("x").Raw("{\"y\":1}").Name("z").Raw("").EndObject().ToString());
    }

    [Fact]
    public void DoublesUseInvariantCulture()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("1.5", new JsonWriter().Value(1.5).ToString());
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }
}

public class EventBufferTests
{
    [Fact]
    public void KeepsOnlyCapacityNewestInOrder()
    {
        var b = new EventBuffer(3);
        for (int i = 1; i <= 5; i++) b.Add(i * 10, "k", "l" + i, "t");
        var all = b.Since(0);
        Assert.Equal(new[] { "l3", "l4", "l5" }, all.Select(e => e.Label).ToArray());
        Assert.Equal(new long[] { 3, 4, 5 }, all.Select(e => e.Id).ToArray());
    }

    [Fact]
    public void SinceFiltersByTick()
    {
        var b = new EventBuffer(10);
        b.Add(5, "k", "a", ""); b.Add(15, "k", "b", ""); b.Add(25, "k", "c", "");
        Assert.Equal(new[] { "b", "c" }, b.Since(10).Select(e => e.Label).ToArray());
        Assert.Empty(b.Since(26));
    }

    [Fact]
    public void ConcurrentAddsDoNotCorrupt()
    {
        var b = new EventBuffer(100);
        Parallel.For(0, 1000, i => b.Add(i, "k", "l", ""));
        Assert.Equal(100, b.Count);
        var ids = b.Since(0).Select(e => e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}

public class AuthTests
{
    [Fact]
    public void AcceptsOnlyExactBearerToken()
    {
        string t = Auth.GenerateToken();
        Assert.True(t.Length >= 30);
        Assert.True(Auth.Check("Bearer " + t, t));
        Assert.False(Auth.Check(null, t));
        Assert.False(Auth.Check("", t));
        Assert.False(Auth.Check(t, t));
        Assert.False(Auth.Check("Bearer wrong", t));
        Assert.False(Auth.Check("Bearer " + t + "x", t));
        Assert.False(Auth.Check("bearer " + t, t));
        Assert.False(Auth.Check("Bearer " + t, ""));
    }

    [Fact]
    public void TokensAreUnique()
    {
        Assert.NotEqual(Auth.GenerateToken(), Auth.GenerateToken());
    }
}

public class SnapshotStoreTests
{
    [Fact]
    public void ReadersNeverSeeHalfWrittenSnapshot()
    {
        var store = new SnapshotStore();
        bool torn = false;
        var stop = new CancellationTokenSource();
        var reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                var s = store.Current;
                if (s == null) continue;
                // Invariant: every section value equals the tick.
                foreach (var v in s.Sections.Values) if (v != s.Tick.ToString()) torn = true;
            }
        });
        for (int i = 0; i < 20000; i++)
        {
            var s = new Snapshot { Tick = i };
            for (int k = 0; k < 8; k++) s.Sections["s" + k] = i.ToString();
            store.Publish(s);
        }
        stop.Cancel(); reader.Wait();
        Assert.False(torn);
    }

    [Fact]
    public void FreshnessReflectsAgeAndClear()
    {
        var store = new SnapshotStore();
        Assert.False(store.IsFresh(1000));
        store.Publish(new Snapshot { CapturedAtMs = SnapshotStore.NowMs });
        Assert.True(store.IsFresh(1000));
        store.Publish(new Snapshot { CapturedAtMs = SnapshotStore.NowMs - 10000 });
        Assert.False(store.IsFresh(1000));
        store.Clear();
        Assert.Null(store.Current);
    }
}

/// <summary>The full server behaviour, run once per transport (HttpListener and the built-in TCP server).</summary>
public abstract class ServerTestsBase : IDisposable
{
    private readonly SnapshotStore store = new SnapshotStore();
    private readonly EventBuffer events = new EventBuffer(50);
    private readonly BridgeServer server;
    private readonly string token = Auth.GenerateToken();
    private readonly HttpClient http = new HttpClient();
    private readonly int port;
    private volatile bool playing = true;

    protected ServerTestsBase(ServerBackend backend)
    {
        server = TestPort.Start(p => new BridgeServer(store, events, token, p, null, () => playing) { Backend = backend }, out port);
        Assert.Equal(backend == ServerBackend.Tcp ? "tcp" : "httplistener", server.BackendName);
    }

    public void Dispose() { server.Stop(); http.Dispose(); }

    private async Task<(int, string)> Get(string path, string tok = "default")
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:" + port + path);
        if (tok == "default") tok = token;
        if (tok != null) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + tok);
        var res = await http.SendAsync(req);
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    private void PublishFresh(int tick = 100)
    {
        var s = new Snapshot { Tick = tick, GameVersion = "1.6.test", CapturedAtMs = SnapshotStore.NowMs };
        s.Sections["colonists"] = "[{\"name\":\"Engie\"}]";
        s.Sections["colony"] = "{\"wealth\":1}";
        s.Sections["quests"] = "{\"offered\":[]}";
        store.Publish(s);
    }

    [Fact]
    public async Task RejectsMissingOrWrongToken()
    {
        Assert.Equal(401, (await Get("/health", null)).Item1);
        Assert.Equal(401, (await Get("/health", "nope")).Item1);
        Assert.Equal(200, (await Get("/health")).Item1);
    }

    [Fact]
    public async Task HealthWorksAtMenuAndOthersReturn503()
    {
        var (c, body) = await Get("/health");
        Assert.Equal(200, c);
        Assert.Contains("\"game_loaded\":false", body);
        Assert.Equal(503, (await Get("/colonists")).Item1);
        Assert.Equal(503, (await Get("/snapshot")).Item1);
    }

    [Fact]
    public async Task StaleSnapshotIsServedFlaggedNotRefused()
    {
        var s = new Snapshot { Tick = 42, CapturedAtMs = SnapshotStore.NowMs - 60000 };
        s.Sections["colonists"] = "[]";
        store.Publish(s);
        var (c, body) = await Get("/colonists");
        Assert.Equal(200, c);
        Assert.Contains("\"stale\":true", body);
        Assert.Contains("Run in background", body);
        Assert.Contains("\"tick\":42", body);
        Assert.Contains("\"stale\":true", (await Get("/health")).Item2);
    }

    [Fact]
    public async Task FreshSnapshotIsNotStale()
    {
        PublishFresh();
        Assert.Contains("\"stale\":false", (await Get("/colonists")).Item2);
    }

    [Fact]
    public async Task LeavingTheGameReturns503EvenWithAnOldSnapshot()
    {
        PublishFresh();
        playing = false;
        Assert.Equal(503, (await Get("/colonists")).Item1);
        Assert.Contains("\"game_loaded\":false", (await Get("/health")).Item2);
    }

    [Fact]
    public async Task ReportsPerSectionCaptureTicks()
    {
        PublishFresh(500);
        var s = store.Current; s.SectionTicks["colonists"] = 500; s.SectionTicks["colony"] = 440;
        Assert.Contains("\"section_tick\":440", (await Get("/colony")).Item2);
        var all = (await Get("/snapshot")).Item2;
        Assert.Contains("\"section_ticks\":{\"colonists\":500,\"colony\":440}", all);
    }

    [Fact]
    public async Task SectionEndpointWrapsDataInEnvelope()
    {
        PublishFresh(321);
        var (c, body) = await Get("/colonists");
        Assert.Equal(200, c);
        Assert.Contains("\"tick\":321", body);
        Assert.Contains("\"game_version\":\"1.6.test\"", body);
        Assert.Contains("\"data\":[{\"name\":\"Engie\"}]", body);
    }

    [Fact]
    public async Task TheOldAllInfoNameStillWorksAsAnAlias()
    {
        PublishFresh();
        var (c1, old) = await Get("/all-info?sections=quests"); var (c2, now) = await Get("/snapshot?sections=quests");
        Assert.Equal(200, c1); Assert.Equal(200, c2); Assert.Contains("\"quests\"", old); Assert.Contains("\"quests\"", now);
    }

    [Fact]
    public async Task SnapshotCombinesAndFiltersSections()
    {
        PublishFresh();
        events.Add(90, "letter", "Raid", "");
        var (c, body) = await Get("/snapshot");
        Assert.Equal(200, c);
        Assert.Contains("\"colonists\":[{\"name\":\"Engie\"}]", body);
        Assert.Contains("\"quests\":{\"offered\":[]}", body);
        Assert.Contains("\"events\":[", body);
        var (_, filtered) = await Get("/snapshot?sections=quests");
        Assert.Contains("\"quests\"", filtered);
        Assert.DoesNotContain("\"colonists\"", filtered);
        Assert.DoesNotContain("\"events\"", filtered);
    }

    [Fact]
    public async Task EventsHonorsSince()
    {
        PublishFresh(500);
        events.Add(10, "letter", "old", ""); events.Add(400, "letter", "new", "");
        var (_, body) = await Get("/events?since=100");
        Assert.Contains("\"new\"", body);
        Assert.DoesNotContain("\"old\"", body);
    }

    [Fact]
    public async Task IsReadOnlyAndRejectsUnknown()
    {
        PublishFresh();
        var req = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:" + port + "/colonists");
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        Assert.Equal(405, (int)(await http.SendAsync(req)).StatusCode);
        Assert.Equal(404, (await Get("/nope")).Item1);
    }

    [Fact]
    public async Task BoundToLoopbackOnly()
    {
        // Prefix is 127.0.0.1; verify the listening socket is not on a wildcard address.
        var props = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
        var ep = props.GetActiveTcpListeners().Where(e => e.Port == port).ToList();
        Assert.NotEmpty(ep);
        Assert.All(ep, e => Assert.True(IPAddress.IsLoopback(e.Address)));
        await Task.CompletedTask;
    }

    [Fact]
    public void OccupiedPortFailsSoftly()
    {
        var logs = new List<string>();
        var other = new BridgeServer(store, events, token, port, logs.Add);
        Assert.False(other.Start());
        Assert.Contains(logs, l => l.Contains("failed to start"));
    }

    [Fact]
    public void QueryParsingHandlesEdgeCases()
    {
        var q = BridgeServer.ParseQuery("?a=1&b=x%20y&c&=z");
        Assert.Equal("1", q["a"]); Assert.Equal("x y", q["b"]); Assert.Equal("", q["c"]);
    }
}

public class HttpListenerServerTests : ServerTestsBase { public HttpListenerServerTests() : base(ServerBackend.HttpListener) { } }
public class TcpServerTests : ServerTestsBase { public TcpServerTests() : base(ServerBackend.Tcp) { } }
