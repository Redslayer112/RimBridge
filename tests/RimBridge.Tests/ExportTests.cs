using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using RimBridge.Core;
using Xunit;

public class MarkdownTests
{
    [Fact]
    public void ParsesAndKeepsOrder()
    {
        var o = (JObj)MiniJson.Parse("{\"b\":1,\"a\":[true,null,\"x\\n\\u0041\"],\"c\":{\"d\":2.5}}");
        Assert.Equal(new[] { "b", "a", "c" }, o.Select(kv => kv.Key).ToArray());
        var a = (System.Collections.Generic.List<object>)o[1].Value;
        Assert.Equal("x\nA", a[2]);
    }

    [Fact]
    public void RejectsBrokenJson()
    {
        Assert.Throws<FormatException>(() => MiniJson.Parse("{\"a\":}"));
        Assert.Throws<FormatException>(() => MiniJson.Parse("[1,2] x"));
    }

    [Fact]
    public void ScalarsBecomeBulletsAndNullsVanish()
    {
        string md = MarkdownRenderer.Render("colony", "{\"tick\":12,\"paused\":true,\"gone\":null,\"name\":\"Bob\"}");
        Assert.Contains("- tick: 12", md); Assert.Contains("- paused: yes", md); Assert.Contains("- name: Bob", md);
        Assert.DoesNotContain("gone", md);
    }

    [Fact]
    public void FlatRecordListsBecomeTables()
    {
        string md = MarkdownRenderer.Render("t", "{\"items\":[{\"item\":\"steel\",\"count\":5,\"x\":null},{\"item\":\"gold\",\"count\":2,\"x\":null}]}");
        Assert.Contains("| item | count |", md);
        Assert.Contains("| steel | 5 |", md);
        Assert.DoesNotContain("| x", md);   // all-null column dropped
    }

    [Fact]
    public void ComplexRecordsGetAHeadingPerItem()
    {
        string md = MarkdownRenderer.Render("colonists", "[{\"name\":\"Ann\",\"needs\":{\"mood\":0.5},\"skills\":[{\"skill\":\"Cooking\",\"level\":4}]}]");
        Assert.Contains("### Ann", md);
        Assert.Contains("- needs: mood=0.5", md);
        Assert.Contains("| skill | level |", md);
    }

    [Fact]
    public void SameInputGivesSameText()
    {
        string j = "{\"a\":[1,2,3],\"b\":{\"c\":\"d\"}}";
        Assert.Equal(MarkdownRenderer.Render("x", j, "h"), MarkdownRenderer.Render("x", j, "h"));
    }

    [Fact]
    public void BadJsonDoesNotThrow()
    {
        Assert.Contains("could not render", MarkdownRenderer.Render("x", "{oops"));
    }

    [Fact]
    public void JsonWriterOmitsNullStringsAndNaN()
    {
        string j = new JsonWriter().BeginObject().Prop("a", (string)null).Prop("b", double.NaN).Prop("c", 1).EndObject().ToString();
        Assert.Equal("{\"c\":1}", j);
    }
}

public class PerfTests
{
    [Fact]
    public void TracksLastAvgMaxAndWindow()
    {
        var p = new PerfStats();
        for (int i = 1; i <= 10; i++) p.Record("x", i);
        var r = p.Get("x");
        Assert.Equal(10, r.Last); Assert.Equal(5.5, r.Avg); Assert.Equal(10, r.Max); Assert.Equal(10, r.Count);
        for (int i = 0; i < 200; i++) p.Record("x", 1);      // old big values leave the 120-sample window
        Assert.Equal(1, p.Get("x").Max); Assert.Equal(10, p.Get("x").MaxEver);
        Assert.Contains("\"name\":\"x\"", p.ToJson());
    }
}

public class ExporterTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "rimbridge-test-" + Guid.NewGuid().ToString("N"));
    private readonly SnapshotStore store = new SnapshotStore();
    private readonly EventBuffer events = new EventBuffer(10);
    private bool playing = true, enabled = true;

    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    private SnapshotExporter Make() { return new SnapshotExporter(store, events, () => playing, () => enabled, dir, "0.1.0", null, new PerfStats()); }

    private void Publish(int tick, string colony = "{\"tick\":1,\"wealth\":5}")
    {
        var s = new Snapshot { Tick = tick, GameVersion = "1.6.t", CapturedAtMs = SnapshotStore.NowMs };
        s.Sections["colony"] = colony; s.SectionTicks["colony"] = tick;
        s.Sections["colonists"] = "[{\"name\":\"Ann\",\"age\":30}]"; s.SectionTicks["colonists"] = tick;
        store.Publish(s);
    }

    [Fact]
    public void WritesOneFilePerSectionPlusHealthAndEvents()
    {
        Publish(100);
        var e = Make(); Assert.True(FilePerms.PrepareFolder(dir));
        e.ExportOnce();
        foreach (var f in new[] { "health.md", "colony.md", "colonists.md", "events.md" }) Assert.True(File.Exists(Path.Combine(dir, f)), f);
        Assert.Contains("wealth: 5", File.ReadAllText(Path.Combine(dir, "colony.md")));
        string h = File.ReadAllText(Path.Combine(dir, "health.md"));
        Assert.Contains("game_loaded: yes", h); Assert.Contains("stale: no", h); Assert.Contains("colonists.md", h);
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    [Fact]
    public void UnchangedSectionsAreNotRewritten()
    {
        Publish(100); var e = Make(); FilePerms.PrepareFolder(dir);
        e.ExportOnce();
        var t0 = File.GetLastWriteTimeUtc(Path.Combine(dir, "colonists.md"));
        System.Threading.Thread.Sleep(30);
        Publish(100);
        e.ExportOnce();   // health.md may refresh (age text), data files must not
        Assert.Equal(t0, File.GetLastWriteTimeUtc(Path.Combine(dir, "colonists.md")));
    }

    [Fact]
    public void ChangedSectionIsRewritten()
    {
        Publish(100); var e = Make(); FilePerms.PrepareFolder(dir); e.ExportOnce();
        Publish(200, "{\"tick\":2,\"wealth\":9}");
        Assert.True(e.ExportOnce() >= 1);
        Assert.Contains("wealth: 9", File.ReadAllText(Path.Combine(dir, "colony.md")));
    }

    [Fact]
    public void StaleSnapshotIsFlaggedInHealth()
    {
        Publish(100); store.Current.CapturedAtMs = SnapshotStore.NowMs - 60000;
        var e = Make(); FilePerms.PrepareFolder(dir); e.ExportOnce();
        string h = File.ReadAllText(Path.Combine(dir, "health.md"));
        Assert.Contains("stale: YES", h); Assert.Contains("last known state", h);
    }

    [Fact]
    public void LeavingTheGameRemovesDataFilesAndSaysSo()
    {
        Publish(100); var e = Make(); FilePerms.PrepareFolder(dir); e.ExportOnce();
        playing = false; e.ExportOnce();
        Assert.False(File.Exists(Path.Combine(dir, "colonists.md")));
        Assert.Contains("game_loaded: no", File.ReadAllText(Path.Combine(dir, "health.md")));
    }

    [Fact]
    public void DisablingTheSettingDeletesEverything()
    {
        Publish(100); var e = Make(); FilePerms.PrepareFolder(dir); e.ExportOnce();
        enabled = false; e.ExportOnce();
        Assert.Empty(Directory.GetFiles(dir, "*.md"));
    }

    [Fact]
    public void FolderAndFilesAreOwnerOnlyOnUnix()
    {
        if (!FilePerms.IsUnix) return;
        Publish(100); var e = Make(); FilePerms.PrepareFolder(dir); e.ExportOnce();
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(dir));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(dir, "health.md")));
    }

    [Fact]
    public void RefusesASymlinkedFolder()
    {
        if (!FilePerms.IsUnix) return;
        string target = Directory.CreateDirectory(dir + "-target").FullName;
        try { Directory.CreateSymbolicLink(dir, target); Assert.False(FilePerms.PrepareFolder(dir)); }
        finally { try { File.Delete(dir); Directory.Delete(target, true); } catch { } }
    }

    [Fact]
    public void SecretFileIsOwnerOnly()
    {
        if (!FilePerms.IsUnix) return;
        Directory.CreateDirectory(dir);
        string f = Path.Combine(dir, "token.txt");
        File.WriteAllText(f, "x"); File.SetUnixFileMode(f, (UnixFileMode)0x1B4);   // 0664 like the old version
        FilePerms.RestrictToOwner(f, false);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(f));
    }
}

public class ServerFormatTests : IDisposable
{
    private readonly SnapshotStore store = new SnapshotStore();
    private readonly BridgeServer server; private readonly string token = Auth.GenerateToken();
    private readonly HttpClient http = new HttpClient(); private readonly int port; private readonly PerfStats perf = new PerfStats();

    public ServerFormatTests()
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        server = new BridgeServer(store, new EventBuffer(5), token, port, null, () => true) { Perf = perf };
        Assert.True(server.Start());
        var s = new Snapshot { Tick = 7, GameVersion = "t", CapturedAtMs = SnapshotStore.NowMs };
        s.Sections["colonists"] = "[{\"name\":\"Ann\",\"age\":30}]"; s.Sections["colony"] = "{\"wealth\":5}";
        store.Publish(s); perf.Record("capture_total", 2.5);
    }
    public void Dispose() { server.Stop(); http.Dispose(); }

    private async Task<(int, string, string)> Get(string path)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:" + port + path);
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var res = await http.SendAsync(req);
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync(), res.Content.Headers.ContentType.MediaType);
    }

    [Fact]
    public async Task SectionAsMarkdown()
    {
        var (c, body, type) = await Get("/colonists?format=md");
        Assert.Equal(200, c); Assert.Equal("text/markdown", type); Assert.Contains("# colonists", body); Assert.Contains("Ann", body);
    }

    [Fact]
    public async Task AllInfoAsMarkdownRespectsSections()
    {
        var (_, body, _) = await Get("/all-info?format=md&sections=colony");
        Assert.Contains("# colony", body); Assert.DoesNotContain("# colonists", body);
    }

    [Fact]
    public async Task PerfEndpointAndHealthShowCaptureCost()
    {
        var (c, body, _) = await Get("/perf");
        Assert.Equal(200, c); Assert.Contains("capture_total", body);
        Assert.Contains("capture_ms_last", (await Get("/health")).Item2);
        Assert.NotNull(perf.Get("http_request"));
    }
}

public class RobustnessTests
{
    [Fact]
    public void ThrowingItemBuilderLeavesValidJson()
    {
        var errors = new System.Collections.Generic.List<string>();
        var w = new JsonWriter().BeginArray();
        w.Item(x => x.BeginObject().Prop("ok", 1).EndObject());
        w.Item(x => { x.BeginObject().Prop("half", 1); throw new InvalidOperationException("boom"); }, ex => errors.Add(ex.Message));
        w.Item(x => x.BeginObject().Prop("also", 2).EndObject());
        string json = w.EndArray().ToString();
        Assert.Equal("[{\"ok\":1},{\"also\":2}]", json);
        Assert.Single(errors);
        Assert.NotNull(MiniJson.Parse(json));
    }

    [Fact]
    public void EverySectionHasADescriptionForTheExport()
    {
        foreach (string s in BridgeServer.SectionOrder) Assert.True(SnapshotExporter.Descriptions.ContainsKey(s), "missing description: " + s);
    }

    [Fact]
    public void DetectsSymlinksOnUnix()
    {
        if (!FilePerms.IsUnix) return;
        string dir = Path.Combine(Path.GetTempPath(), "rb-sym-" + Guid.NewGuid().ToString("N"));
        string target = Directory.CreateDirectory(dir + "-t").FullName;
        try
        {
            Directory.CreateSymbolicLink(dir, target);
            Assert.True(FilePerms.IsSymlink(dir));
            Assert.False(FilePerms.IsSymlink(target));
        }
        finally { try { File.Delete(dir); Directory.Delete(target, true); } catch { } }
    }

    [Fact]
    public void ExporterRemovesOnlyItsOwnLeftoversAtStart()
    {
        string dir = Path.Combine(Path.GetTempPath(), "rb-left-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "colonists.md"), "old"); File.WriteAllText(Path.Combine(dir, "notes.md"), "mine");
            var e = new SnapshotExporter(new SnapshotStore(), new EventBuffer(5), () => true, () => true, dir, "t", null, null);
            Assert.True(e.Start()); e.Stop();
            Assert.False(File.Exists(Path.Combine(dir, "colonists.md")));
            Assert.True(File.Exists(Path.Combine(dir, "notes.md")));      // a file RimBridge did not create is left alone
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async System.Threading.Tasks.Task PerfAnswersAtMainMenuAndSlowClientsDoNotBlockOthers()
    {
        var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); l.Start();
        int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        string token = Auth.GenerateToken();
        var server = new BridgeServer(new SnapshotStore(), new EventBuffer(5), token, port, null, () => false) { Perf = new PerfStats() };
        Assert.True(server.Start());
        try
        {
            // a client that connects and sends nothing must not stall the listener
            using (var idle = new System.Net.Sockets.TcpClient())
            {
                await idle.ConnectAsync("127.0.0.1", port);
                using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                {
                    var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, "http://127.0.0.1:" + port + "/perf");
                    req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                    var res = await http.SendAsync(req);
                    Assert.Equal(200, (int)res.StatusCode);
                    Assert.Contains("\"game_loaded\":false", await res.Content.ReadAsStringAsync());
                }
            }
        }
        finally { server.Stop(); }
    }
}

public class FileCleanerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "rb-clean-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(root, true); } catch { } }

    [Fact]
    public void DeletesOnlyRimBridgeFilesAndEmptyFolders()
    {
        string cfg = Path.Combine(root, "Config", "RimBridge"), exp = Path.Combine(root, "export");
        Directory.CreateDirectory(cfg); Directory.CreateDirectory(exp);
        foreach (string f in new[] { "token.txt", "port.txt", "export_dir.txt" }) File.WriteAllText(Path.Combine(cfg, f), "x");
        foreach (string f in new[] { "health.md", "colonists.md", "events.md", "alerts.md.tmp" }) File.WriteAllText(Path.Combine(exp, f), "x");
        var r = FileCleaner.Clean(cfg, exp);
        Assert.Empty(r.Failed);
        Assert.False(Directory.Exists(cfg)); Assert.False(Directory.Exists(exp));    // both empty afterwards, so removed
        Assert.True(r.Deleted.Count >= 9);
    }

    [Fact]
    public void KeepsFilesItDidNotCreateAndTheirFolder()
    {
        string cfg = Path.Combine(root, "cfg"), exp = Path.Combine(root, "exp");
        Directory.CreateDirectory(cfg); Directory.CreateDirectory(exp);
        File.WriteAllText(Path.Combine(cfg, "token.txt"), "x"); File.WriteAllText(Path.Combine(cfg, "notes.txt"), "keep");
        File.WriteAllText(Path.Combine(exp, "health.md"), "x"); File.WriteAllText(Path.Combine(exp, "my-notes.md"), "keep");
        FileCleaner.Clean(cfg, exp);
        Assert.False(File.Exists(Path.Combine(cfg, "token.txt"))); Assert.True(File.Exists(Path.Combine(cfg, "notes.txt")));
        Assert.False(File.Exists(Path.Combine(exp, "health.md"))); Assert.True(File.Exists(Path.Combine(exp, "my-notes.md")));
    }

    [Fact]
    public void MissingOrNullFoldersAreFine()
    {
        Assert.Empty(FileCleaner.Clean(null, null).Failed);
        Assert.Empty(FileCleaner.Clean(Path.Combine(root, "nope"), Path.Combine(root, "nope2")).Deleted);
    }
}
