using System;
using System.Net;
using System.Net.Sockets;
using RimBridge.Core;

/// <summary>Picks a free loopback port and starts the server on it; retries when a parallel test takes the port in between.</summary>
internal static class TestPort
{
    public static BridgeServer Start(Func<int, BridgeServer> make, out int port)
    {
        for (int i = 0; i < 20; i++)
        {
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
            port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            var s = make(port);
            if (s.Start()) return s;
        }
        throw new InvalidOperationException("no free loopback port after 20 attempts");
    }
}
