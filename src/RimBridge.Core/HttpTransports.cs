using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace RimBridge.Core
{
    public enum ServerBackend { Auto, HttpListener, Tcp }

    /// <summary>What every transport hands to <see cref="BridgeServer.Handle"/>.</summary>
    public sealed class HttpRequestInfo
    {
        public string Method;
        public string Path;        // decoded absolute path, e.g. "/colonists"
        public string Query;       // raw query string including the leading '?', or empty
        public string Authorization;
        public string Host;
    }

    public sealed class HttpResult
    {
        public int Status;
        public string ContentType;
        public byte[] Body;
    }

    internal interface IHttpTransport
    {
        string Name { get; }
        bool Start(out string error);
        void Stop();
    }

    internal static class HttpText
    {
        public static string Reason(int status)
        {
            switch (status)
            {
                case 200: return "OK"; case 400: return "Bad Request"; case 401: return "Unauthorized"; case 404: return "Not Found";
                case 405: return "Method Not Allowed"; case 408: return "Request Timeout"; case 431: return "Request Header Fields Too Large";
                case 500: return "Internal Server Error"; case 503: return "Service Unavailable"; default: return "Status";
            }
        }
    }

    /// <summary>System.Net.HttpListener transport (works without extra rights on Mono; may need a URL reservation on Windows .NET).</summary>
    internal sealed class HttpListenerTransport : IHttpTransport
    {
        private readonly BridgeServer server; private readonly int port;
        private HttpListener listener; private Thread thread;

        public HttpListenerTransport(BridgeServer server, int port) { this.server = server; this.port = port; }
        public string Name { get { return "httplistener"; } }

        public bool Start(out string error)
        {
            error = null;
            try
            {
                listener = new HttpListener();
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                thread = new Thread(Loop) { IsBackground = true, Name = "RimBridge-HTTP" };
                thread.Start();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                try { if (listener != null) listener.Close(); } catch { }
                return false;
            }
        }

        public void Stop() { try { if (listener != null) listener.Close(); } catch { } }

        private void Loop()
        {
            while (server.IsRunning)
            {
                HttpListenerContext ctx;
                try { ctx = listener.GetContext(); }
                catch { if (!server.IsRunning) return; continue; }
                // One slow or stalled client must not block everyone else: handle on the pool, with a cap on concurrent requests.
                if (!server.TryEnter()) { try { ctx.Response.Abort(); } catch { } continue; }
                var c = ctx;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var r = c.Request;
                        var info = new HttpRequestInfo
                        {
                            Method = r.HttpMethod, Path = r.Url.AbsolutePath, Query = r.Url.Query,
                            Authorization = r.Headers["Authorization"], Host = r.Headers["Host"]
                        };
                        var res = server.Handle(info);
                        c.Response.StatusCode = res.Status;
                        c.Response.ContentType = res.ContentType;
                        c.Response.AddHeader("Cache-Control", "no-store");
                        c.Response.AddHeader("X-Content-Type-Options", "nosniff");
                        c.Response.ContentLength64 = res.Body.Length;
                        c.Response.OutputStream.Write(res.Body, 0, res.Body.Length);
                        c.Response.OutputStream.Close();
                    }
                    catch (Exception ex) { server.Log("handler error: " + ex.GetType().Name + ": " + ex.Message); try { c.Response.Abort(); } catch { } }
                    finally { server.Leave(); }
                });
            }
        }
    }

    /// <summary>
    /// Minimal HTTP/1.1 server on a loopback TcpListener (no HttpListener, no URL reservation). Accepts GET only, rejects bodies and
    /// absolute-form targets, caps the request head at 8 KB, enforces a total read deadline and closes every connection after one response.
    /// The Host header is validated by <see cref="BridgeServer"/> (DNS-rebinding guard), exactly like the HttpListener path.
    /// </summary>
    internal sealed class TcpTransport : IHttpTransport
    {
        public const int MaxHeadBytes = 8192;
        private readonly BridgeServer server; private readonly int port; private readonly int readTimeoutMs;
        private TcpListener listener; private Thread thread;

        public TcpTransport(BridgeServer server, int port, int readTimeoutMs) { this.server = server; this.port = port; this.readTimeoutMs = readTimeoutMs; }
        public string Name { get { return "tcp"; } }

        public bool Start(out string error)
        {
            error = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start(32);
                thread = new Thread(Loop) { IsBackground = true, Name = "RimBridge-TCP" };
                thread.Start();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                try { if (listener != null) listener.Stop(); } catch { }
                return false;
            }
        }

        public void Stop() { try { if (listener != null) listener.Stop(); } catch { } }

        private void Loop()
        {
            while (server.IsRunning)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch { if (!server.IsRunning) return; continue; }
                if (!server.TryEnter()) { try { client.Close(); } catch { } continue; }
                var c = client;
                ThreadPool.QueueUserWorkItem(_ => { try { Serve(c); } finally { server.Leave(); try { c.Close(); } catch { } } });
            }
        }

        private void Serve(TcpClient client)
        {
            try
            {
                client.NoDelay = true; client.ReceiveTimeout = readTimeoutMs; client.SendTimeout = 5000;
                var stream = client.GetStream();
                HttpRequestInfo req; int errStatus; string errText;
                if (!ReadRequest(stream, readTimeoutMs, out req, out errStatus, out errText))
                {
                    if (errStatus != 0)
                    {
                        Respond(stream, new HttpResult { Status = errStatus, ContentType = "application/json; charset=utf-8", Body = Encoding.UTF8.GetBytes("{\"error\":\"" + errText + "\"}") });
                        LingeringClose(client, stream);
                    }
                    return;
                }
                Respond(stream, server.Handle(req));      // a complete GET leaves nothing unread, so no lingering close (it would hold a pool thread)
            }
            catch { /* timeouts, resets, garbage: drop the connection */ }
        }

        /// <summary>
        /// Closing a socket that still has unread incoming data makes Windows (and others) send a reset, which can destroy the response the
        /// client has not read yet. Send FIN first, then drain what the client is still sending for a moment.
        /// </summary>
        private static void LingeringClose(TcpClient client, Stream stream)
        {
            try
            {
                client.Client.Shutdown(SocketShutdown.Send);
                client.ReceiveTimeout = 250;
                var sink = new byte[4096]; int total = 0, n;
                while (total < 65536 && (n = stream.Read(sink, 0, sink.Length)) > 0) total += n;
            }
            catch { }
        }

        private static void Respond(Stream stream, HttpResult res)
        {
            var head = new StringBuilder();
            head.Append("HTTP/1.1 ").Append(res.Status).Append(' ').Append(HttpText.Reason(res.Status)).Append("\r\n");
            head.Append("Content-Type: ").Append(res.ContentType).Append("\r\n");
            head.Append("Content-Length: ").Append(res.Body.Length).Append("\r\n");
            head.Append("Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
            byte[] h = Encoding.ASCII.GetBytes(head.ToString());
            stream.Write(h, 0, h.Length);
            stream.Write(res.Body, 0, res.Body.Length);
            stream.Flush();
        }

        /// <summary>Reads and validates one request head. False with errStatus 0 = drop silently.</summary>
        internal static bool ReadRequest(Stream stream, int deadlineMs, out HttpRequestInfo req, out int errStatus, out string errText)
        {
            req = null; errStatus = 0; errText = null;
            var clock = Stopwatch.StartNew();
            var buf = new byte[MaxHeadBytes]; int len = 0, end = -1;
            while (end < 0)
            {
                if (clock.ElapsedMilliseconds > deadlineMs) { errStatus = 408; errText = "request timeout"; return false; }
                if (len >= buf.Length) { errStatus = 431; errText = "request head too large"; return false; }
                int n;
                try { n = stream.Read(buf, len, buf.Length - len); }
                catch (IOException) { errStatus = 408; errText = "request timeout"; return false; }
                if (n <= 0) return false;                       // peer closed
                len += n;
                end = IndexOfHeadEnd(buf, len);
            }
            string head = Encoding.ASCII.GetString(buf, 0, end);
            string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] rl = lines[0].Split(' ');
            if (rl.Length != 3 || !rl[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) { errStatus = 400; errText = "malformed request line"; return false; }
            string target = rl[1];
            if (target.Length == 0 || target[0] != '/') { errStatus = 400; errText = "request target must be an absolute path"; return false; }
            var r = new HttpRequestInfo { Method = rl[0] };
            int q = target.IndexOf('?');
            string rawPath = q < 0 ? target : target.Substring(0, q);
            r.Query = q < 0 ? "" : target.Substring(q);
            try { r.Path = Uri.UnescapeDataString(rawPath); } catch { errStatus = 400; errText = "malformed path"; return false; }
            foreach (char ch in r.Path) if (ch < 0x20 || ch == 0x7f) { errStatus = 400; errText = "malformed path"; return false; }
            int count = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.Length == 0) continue;
                if (++count > 64) { errStatus = 431; errText = "too many headers"; return false; }
                int c = l.IndexOf(':');
                if (c <= 0) { errStatus = 400; errText = "malformed header"; return false; }
                string name = l.Substring(0, c).Trim().ToLowerInvariant(), value = l.Substring(c + 1).Trim();
                switch (name)
                {
                    case "authorization": if (r.Authorization != null) { errStatus = 400; errText = "duplicate header"; return false; } r.Authorization = value; break;
                    case "host": if (r.Host != null) { errStatus = 400; errText = "duplicate header"; return false; } r.Host = value; break;
                    case "transfer-encoding": errStatus = 400; errText = "request bodies are not accepted"; return false;
                    case "content-length": if (value != "0") { errStatus = 400; errText = "request bodies are not accepted"; return false; } break;
                }
            }
            req = r;
            return true;
        }

        private static int IndexOfHeadEnd(byte[] b, int len)
        {
            for (int i = 3; i < len; i++)
                if (b[i - 3] == '\r' && b[i - 2] == '\n' && b[i - 1] == '\r' && b[i] == '\n') return i - 3;
            return -1;
        }
    }

    /// <summary>Tries consecutive ports, because another game instance or program may hold the configured one.</summary>
    public static class PortSearch
    {
        /// <summary>Returns the first server that starts on firstPort, firstPort+1, ...; null when none of the attempts bind.</summary>
        public static BridgeServer StartOnFirstFreePort(Func<int, BridgeServer> create, int firstPort, int attempts, Action<string> log)
        {
            for (int i = 0; i < attempts; i++)
            {
                int p = firstPort + i;
                if (p > 65535) break;
                var s = create(p);
                if (s.Start()) { if (i > 0 && log != null) log("port " + firstPort + " is in use; using " + p); return s; }
            }
            return null;
        }
    }
}
