using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using RimBridge.Core;
using Xunit;

/// <summary>Raw-socket behaviour of the built-in TCP server (the part HttpClient cannot exercise), port search and the fallback.</summary>
public class TcpTransportTests : IDisposable
{
    private readonly SnapshotStore store = new SnapshotStore();
    private readonly string token = Auth.GenerateToken();
    private readonly BridgeServer server;
    private readonly int port;

    public TcpTransportTests()
    {
        port = FreePort();
        server = new BridgeServer(store, new EventBuffer(5), token, port, null, () => true) { Backend = ServerBackend.Tcp, TcpReadTimeoutMs = 400 };
        Assert.True(server.Start());
        var s = new Snapshot { Tick = 5, GameVersion = "t", CapturedAtMs = SnapshotStore.NowMs };
        s.Sections["colony"] = "{\"wealth\":1}"; store.Publish(s);
    }

    public void Dispose() { server.Stop(); }

    private static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    /// <summary>Sends raw bytes and returns everything the server answers until it closes the connection.</summary>
    private async Task<string> Raw(string request, int? port0 = null)
    {
        using (var c = new TcpClient())
        {
            await c.ConnectAsync("127.0.0.1", port0 ?? port);
            var st = c.GetStream();
            byte[] b = Encoding.ASCII.GetBytes(request); await st.WriteAsync(b, 0, b.Length);
            var sb = new StringBuilder(); var buf = new byte[4096];
            c.ReceiveTimeout = 5000;
            try { int n; while ((n = await st.ReadAsync(buf, 0, buf.Length)) > 0) sb.Append(Encoding.ASCII.GetString(buf, 0, n)); } catch (IOException) { }
            return sb.ToString();
        }
    }

    private string Ok(string path = "/colony", string extra = "") { return "GET " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\nAuthorization: Bearer " + token + "\r\n" + extra + "\r\n"; }

    [Fact] public async Task ServesAValidRequestAndClosesTheConnection()
    {
        string r = await Raw(Ok());
        Assert.StartsWith("HTTP/1.1 200 OK", r); Assert.Contains("Connection: close", r); Assert.Contains("Cache-Control: no-store", r);
        Assert.Contains("\"wealth\":1", r); Assert.Contains("Content-Length: ", r);
    }

    [Fact] public async Task PercentEncodedPathsAreDecoded() { Assert.StartsWith("HTTP/1.1 200", await Raw(Ok("/col%6Fny"))); }

    [Fact] public async Task ForeignHostHeaderIsRejected()
    {
        string r = await Raw("GET /colony HTTP/1.1\r\nHost: evil.example.com\r\nAuthorization: Bearer " + token + "\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 400", r);
        Assert.StartsWith("HTTP/1.1 400", await Raw("GET /colony HTTP/1.1\r\nHost: 127.0.0.1:" + (port + 1) + "\r\nAuthorization: Bearer " + token + "\r\n\r\n"));   // wrong port
        Assert.StartsWith("HTTP/1.1 400", await Raw("GET /colony HTTP/1.0\r\nAuthorization: Bearer " + token + "\r\n\r\n"));                                          // no Host
        Assert.StartsWith("HTTP/1.1 200", await Raw("GET /colony HTTP/1.1\r\nHost: localhost:" + port + "\r\nAuthorization: Bearer " + token + "\r\n\r\n"));
    }

    [Fact] public async Task RejectsMalformedAndUnsupportedRequests()
    {
        Assert.StartsWith("HTTP/1.1 400", await Raw("garbage\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 400", await Raw("GET http://127.0.0.1/colony HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"));                   // absolute-form target
        Assert.StartsWith("HTTP/1.1 400", await Raw(Ok("/colony", "Content-Length: 5\r\n").Replace("\r\n\r\n", "\r\n\r\nhello")));          // body
        Assert.StartsWith("HTTP/1.1 400", await Raw(Ok("/colony", "Transfer-Encoding: chunked\r\n")));
        Assert.StartsWith("HTTP/1.1 400", await Raw(Ok("/colony", "Authorization: Bearer second\r\n")));                                   // duplicate header
        Assert.StartsWith("HTTP/1.1 405", await Raw(Ok().Replace("GET", "POST")));
        Assert.StartsWith("HTTP/1.1 405", await Raw(Ok().Replace("GET", "HEAD")));
        Assert.StartsWith("HTTP/1.1 401", await Raw("GET /colony HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 200", await Raw(Ok()));   // still serving after all of that
    }

    [Fact] public async Task OversizedHeadersAreRefused()
    {
        string r = await Raw(Ok("/colony", "X-Pad: " + new string('a', 9000) + "\r\n"));
        Assert.StartsWith("HTTP/1.1 431", r);
        Assert.StartsWith("HTTP/1.1 200", await Raw(Ok()));
    }

    [Fact] public async Task AStalledClientIsDroppedAndOthersAreServed()
    {
        using (var slow = new TcpClient())
        {
            await slow.ConnectAsync("127.0.0.1", port);
            var st = slow.GetStream(); var half = Encoding.ASCII.GetBytes("GET /colony HTTP/1.1\r\nHost: 127.0.0.1"); await st.WriteAsync(half, 0, half.Length);
            Assert.StartsWith("HTTP/1.1 200", await Raw(Ok()));                       // not blocked by the stalled connection
            slow.ReceiveTimeout = 3000;
            var buf = new byte[512]; int n = 0;
            try { n = await st.ReadAsync(buf, 0, buf.Length); } catch (IOException) { }
            string answer = Encoding.ASCII.GetString(buf, 0, Math.Max(0, n));
            Assert.True(n == 0 || answer.StartsWith("HTTP/1.1 408"), "stalled connection must be closed (408 or silent close), got: " + answer);
        }
    }

    [Fact] public void ListensOnLoopbackOnly()
    {
        foreach (var ep in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
            if (ep.Port == port) Assert.True(IPAddress.IsLoopback(ep.Address), "bound to " + ep.Address);
    }
}

public class PortSelectionTests
{
    private static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
    private static BridgeServer Make(int p) { return new BridgeServer(new SnapshotStore(), new EventBuffer(5), "t", p, null, () => true); }

    [Fact] public void PicksTheNextFreePortWhenTheFirstIsTaken()
    {
        int first = FreePort();      // other tests allocate nearby ports at the same time, so only "a later port within the attempts" is asserted
        var blocker = new TcpListener(IPAddress.Loopback, first); blocker.Start();
        try
        {
            var logs = new System.Collections.Generic.List<string>();
            var s = PortSearch.StartOnFirstFreePort(Make, first, 10, logs.Add);
            try { Assert.NotNull(s); Assert.InRange(s.Port, first + 1, first + 9); Assert.Contains(logs, l => l.Contains("in use")); }
            finally { if (s != null) s.Stop(); }
        }
        finally { blocker.Stop(); }
    }

    [Fact] public void ReturnsNullWhenEveryAttemptIsTaken()
    {
        int first = FreePort();
        var blocker = new TcpListener(IPAddress.Loopback, first); blocker.Start();
        try { Assert.Null(PortSearch.StartOnFirstFreePort(Make, first, 1, null)); } finally { blocker.Stop(); }
    }

    [Fact] public void StartIsStrictAndReportsAnOccupiedPort()
    {
        int p = FreePort(); var blocker = new TcpListener(IPAddress.Loopback, p); blocker.Start();
        try { var logs = new System.Collections.Generic.List<string>(); var s = new BridgeServer(new SnapshotStore(), new EventBuffer(5), "t", p, logs.Add); Assert.False(s.Start()); Assert.Contains(logs, l => l.Contains("port in use")); }
        finally { blocker.Stop(); }
    }

    private sealed class FailingTransport : IHttpTransport
    {
        public string Name { get { return "failing"; } }
        public bool Start(out string error) { error = "simulated: URL reservation required"; return false; }
        public void Stop() { }
    }

    [Fact] public async Task AutoFallsBackToTcpWhenHttpListenerCannotStart()
    {
        int p = FreePort(); var logs = new System.Collections.Generic.List<string>();
        var s = new BridgeServer(new SnapshotStore(), new EventBuffer(5), "tok", p, logs.Add, () => true) { HttpListenerFactory = (srv, port) => new FailingTransport() };
        try
        {
            Assert.True(s.Start()); Assert.Equal("tcp", s.BackendName); Assert.Contains(logs, l => l.Contains("built-in TCP server"));
            using (var http = new System.Net.Http.HttpClient())
            {
                var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, "http://127.0.0.1:" + p + "/health");
                req.Headers.TryAddWithoutValidation("Authorization", "Bearer tok");
                string body = await (await http.SendAsync(req)).Content.ReadAsStringAsync();
                Assert.Contains("\"backend\":\"tcp\"", body); Assert.Contains("\"port\":" + p, body);
            }
        }
        finally { s.Stop(); }
    }

    [Fact] public void ForcedHttpListenerDoesNotFallBack()
    {
        int p = FreePort();
        var s = new BridgeServer(new SnapshotStore(), new EventBuffer(5), "t", p, null) { Backend = ServerBackend.HttpListener, HttpListenerFactory = (srv, port) => new FailingTransport() };
        Assert.False(s.Start());
    }
}
