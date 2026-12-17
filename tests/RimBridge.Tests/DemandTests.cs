using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using RimBridge.Core;
using Xunit;

public class DemandTests : IDisposable
{
    private readonly SnapshotStore store = new SnapshotStore();
    private readonly string token = Auth.GenerateToken();
    private readonly BridgeServer server;
    private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    private readonly int port;

    public DemandTests()
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        server = new BridgeServer(store, new EventBuffer(5), token, port, null, () => true) { Backend = ServerBackend.Tcp, IdleWaitMs = 1500 };
        Assert.True(server.Start());
    }

    public void Dispose() { server.Stop(); http.Dispose(); }

    private async Task<string> Get(string path)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:" + port + path);
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return await (await http.SendAsync(req)).Content.ReadAsStringAsync();
    }

    private void Publish(long ageMs, int tick = 10)
    {
        var s = new Snapshot { Tick = tick, GameVersion = "t", CapturedAtMs = SnapshotStore.NowMs - ageMs };
        s.Sections["colony"] = "{\"wealth\":1}"; store.Publish(s);
    }

    [Fact]
    public void TrackerCountsMillisecondsSinceTheLastRequest()
    {
        var d = new DemandTracker();
        Assert.Equal(long.MaxValue, d.MsSinceRequest);
        d.Touch(); Thread.Sleep(60);
        Assert.InRange(d.MsSinceRequest, 40, 20000);
        d.Touch(); Assert.True(d.MsSinceRequest < 40);
        Assert.Equal("live", d.Mode); d.Mode = "idle"; Assert.Equal("idle", d.Mode);
    }

    [Fact]
    public async Task EveryAuthorizedRequestCountsAsDemandButAnUnauthorizedOneDoesNot()
    {
        Publish(0);
        Assert.Equal(long.MaxValue, server.Demand.MsSinceRequest);
        using (var bad = new HttpClient()) { try { await bad.GetAsync("http://127.0.0.1:" + port + "/health"); } catch { } }
        Assert.Equal(long.MaxValue, server.Demand.MsSinceRequest);
        await Get("/health");
        Assert.True(server.Demand.MsSinceRequest < 2000);
    }

    [Fact]
    public async Task ARequestWakesIdleCaptureAndGetsAFreshSnapshotInsteadOfAStaleOne()
    {
        Publish(120000);                    // minutes-old snapshot: capture was idle
        server.Demand.Idle = true; server.Demand.Mode = "idle";
        var game = Task.Run(() => { Thread.Sleep(250); Publish(0, 99); server.Demand.Idle = false; });   // the game thread wakes and captures
        var sw = Stopwatch.StartNew();
        string body = await Get("/colony");
        await game;
        Assert.Contains("\"stale\":false", body); Assert.Contains("\"tick\":99", body);
        Assert.InRange(sw.ElapsedMilliseconds, 150, 8000);
    }

    [Fact]
    public async Task IfNoFreshSnapshotArrivesTheOldOneIsServedFlaggedStaleAndLaterRequestsAreNotDelayed()
    {
        server.IdleWaitMs = 300;
        Publish(120000); server.Demand.Idle = true;       // frozen game: Idle never clears
        var sw = Stopwatch.StartNew();
        string first = await Get("/colony");
        long firstMs = sw.ElapsedMilliseconds;
        Assert.Contains("\"stale\":true", first); Assert.InRange(firstMs, 250, 8000);
        sw.Restart(); string second = await Get("/colony");
        Assert.Contains("\"stale\":true", second); Assert.Equal(1, server.IdleWaitCount);      // counted, not timed: wall-clock limits are unreliable on shared CI runners
    }

    [Fact]
    public async Task HealthReportsPortBackendAndCaptureMode()
    {
        Publish(0); server.Demand.Mode = "paused";
        string h = await Get("/health");
        Assert.Contains("\"port\":" + port, h); Assert.Contains("\"backend\":\"tcp\"", h); Assert.Contains("\"capture_mode\":\"paused\"", h);
    }

    [Fact]
    public void ActivePortFileIsPartOfTheCleanup()
    {
        Assert.Contains("active_port.txt", FileCleaner.ConfigFiles);
    }
}
