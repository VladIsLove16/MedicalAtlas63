using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Atlas.RemoteControl.Core;

namespace Atlas.RemoteControl.Runtime
{
    internal sealed class PendingScenarioCommand
    {
        public readonly ScenarioCommand Command;
        public readonly TaskCompletionSource<ProtocolReply> Result =
            new TaskCompletionSource<ProtocolReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        private int stage; // 0 queued, 1 executing/completed, 2 timed out

        public PendingScenarioCommand(ScenarioCommand command) { Command = command; }
        public bool TryClaim() { return Interlocked.CompareExchange(ref stage, 1, 0) == 0; }
        public bool TryCancel() { return Interlocked.CompareExchange(ref stage, 2, 0) == 0; }
    }

    /// <summary>Bind only to a chosen LAN adapter, never 0.0.0.0 or loopback.</summary>
    internal static class LocalIPv4
    {
        public static IPAddress Select(string explicitAddress)
        {
            var candidates = new List<IPAddress>();
            IPAddress preferred = null;
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                var properties = adapter.GetIPProperties();
                var hasGateway = false;
                foreach (var gateway in properties.GatewayAddresses)
                    if (gateway.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !gateway.Address.Equals(IPAddress.Any)) hasGateway = true;
                foreach (var address in properties.UnicastAddresses)
                {
                    if (address.Address.AddressFamily != AddressFamily.InterNetwork ||
                        IPAddress.IsLoopback(address.Address) ||
                        address.Address.Equals(IPAddress.Any)) continue;
                    var octets = address.Address.GetAddressBytes();
                    // No cleartext demo service may bind an Internet-routable interface.
                    bool privateLan = octets[0] == 10 ||
                        (octets[0] == 172 && octets[1] >= 16 && octets[1] <= 31) ||
                        (octets[0] == 192 && octets[1] == 168);
                    if (!privateLan) continue;
                    candidates.Add(address.Address);
                    if (preferred == null && hasGateway) preferred = address.Address;
                }
            }
            if (!string.IsNullOrWhiteSpace(explicitAddress))
            {
                if (!IPAddress.TryParse(explicitAddress.Trim(), out var requested) ||
                    requested.AddressFamily != AddressFamily.InterNetwork ||
                    !candidates.Contains(requested))
                    throw new InvalidOperationException("Override IPv4 must belong to an active LAN adapter.");
                return requested;
            }
            if (preferred != null) return preferred;
            if (candidates.Count > 0) return candidates[0];
            throw new InvalidOperationException("No RFC1918 private LAN IPv4 address found.");
        }
    }

    /// <summary>Minimal single-request HTTP/1.1 TCP service. No Unity calls off main thread.</summary>
    internal sealed class AtlasLocalHttpServer : IDisposable
    {
        private const int MaxBodyBytes = 16 * 1024;
        private const int MaxHeaderBytes = 8 * 1024;
        private const int MaxClients = 16;
        private readonly IPAddress address;
        private readonly int port;
        private readonly RemoteRoomSession room;
        private readonly RemotePairingGate gate = new RemotePairingGate();
        private readonly Func<string> getCode;
        private readonly Action<PendingScenarioCommand> enqueue;
        private readonly object clientsLock = new object();
        private readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
        private TcpListener listener;
        private volatile bool running;

        public AtlasLocalHttpServer(IPAddress address, int port, RemoteRoomSession room,
            Func<string> getCode, Action<PendingScenarioCommand> enqueue)
        {
            this.address = address;
            this.port = port;
            this.room = room;
            this.getCode = getCode;
            this.enqueue = enqueue;
        }

        public void Start()
        {
            listener = new TcpListener(address, port);
            listener.Start(16);
            running = true;
            Task.Run((Action)AcceptLoop);
        }

        private void AcceptLoop()
        {
            while (running)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (SocketException) { if (!running) break; continue; }
                catch (ObjectDisposedException) { break; }

                lock (clientsLock)
                {
                    if (!running || clients.Count >= MaxClients) { client.Close(); continue; }
                    clients.Add(client);
                }
                Task.Run(() =>
                {
                    try { HandleClient(client); }
                    catch (IOException) { }
                    catch (SocketException) { }
                    catch (ObjectDisposedException) { }
                    catch (Exception) { /* Untrusted local input must not crash the server. */ }
                    finally
                    {
                        lock (clientsLock) clients.Remove(client);
                        client.Close();
                    }
                });
            }
        }

        private sealed class Request
        {
            public string Method;
            public string Path;
            public Dictionary<string, string> Headers;
            public NetworkStream Stream;
        }

        private void HandleClient(TcpClient client)
        {
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 5000;
            using (var stream = client.GetStream())
            {
                Request request;
                try { request = ReadHeaders(stream); }
                catch (Exception)
                {
                    Respond(stream, RemoteJson.Error(400, "bad_http_request", "Invalid HTTP headers"));
                    return;
                }
                if (!running)
                {
                    Respond(stream, RemoteJson.Error(503, "not_ready", "Service stopped"));
                    return;
                }
                if ((request.Method != "GET" && request.Method != "POST") ||
                    (request.Path != "/api/v1/status" &&
                     request.Path != "/api/v1/scenarios" && request.Path != "/api/v1/commands"))
                {
                    Respond(stream, RemoteJson.Error(404, "not_found", "Unknown path"));
                    return;
                }

                // v1.1: the demonstration catalog is public on the private LAN.
                // Its X-Atlas-Code header is ignored, even when incorrect.
                // GET status and POST commands still require the pairing code.
                if (RemoteEndpointAccess.RequiresPairingCode(request.Method, request.Path))
                {
                    var clientIp = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
                    request.Headers.TryGetValue("X-Atlas-Code", out var submitted);
                    var auth = gate.Check(clientIp, submitted, getCode(), DateTime.UtcNow);
                    if (auth != 200)
                    {
                        Respond(stream, auth == 429
                            ? RemoteJson.Error(429, "rate_limited", "Too many invalid codes")
                            : RemoteJson.Error(401, "unauthorized", "Invalid pairing code"));
                        return;
                    }
                }
                if (request.Method == "GET" && request.Path == "/api/v1/status")
                {
                    Respond(stream, new ProtocolReply(200, room.StatusJson()));
                    return;
                }
                if (request.Method == "GET" && request.Path == "/api/v1/scenarios")
                {
                    Respond(stream, new ProtocolReply(200, room.CatalogJson()));
                    return;
                }
                if (request.Method != "POST" || request.Path != "/api/v1/commands")
                {
                    Respond(stream, RemoteJson.Error(404, "not_found", "Unknown method"));
                    return;
                }
                if (!request.Headers.TryGetValue("Content-Type", out var contentType) ||
                    !(contentType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
                      contentType.StartsWith("application/json;", StringComparison.OrdinalIgnoreCase)) ||
                    !request.Headers.TryGetValue("Content-Length", out var lengthText) ||
                    !int.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture,
                        out var length) || length < 1 || length > MaxBodyBytes ||
                    request.Headers.ContainsKey("Transfer-Encoding"))
                {
                    Respond(stream, RemoteJson.Error(400, "invalid_body", "JSON body must be <=16 KiB"));
                    return;
                }
                var bytes = new byte[length];
                int offset = 0;
                try
                {
                    while (offset < bytes.Length)
                    {
                        int n = stream.Read(bytes, offset, bytes.Length - offset);
                        if (n == 0) throw new IOException("Short request body");
                        offset += n;
                    }
                    var text = new UTF8Encoding(false, true).GetString(bytes);
                    if (!ScenarioCommandJson.TryParse(text, out var command))
                    {
                        Respond(stream, RemoteJson.Error(400, "invalid_json", "Invalid command JSON"));
                        return;
                    }
                    var pending = new PendingScenarioCommand(command);
                    enqueue(pending);
                    if (!pending.Result.Task.Wait(TimeSpan.FromSeconds(8)))
                    {
                        if (pending.TryCancel())
                        {
                            Respond(stream, RemoteJson.Error(503, "not_ready", "Unity did not process command"));
                            return;
                        }
                        // Processing was already claimed; do not falsely declare it rejected.
                        pending.Result.Task.Wait(TimeSpan.FromSeconds(2));
                    }
                    if (pending.Result.Task.IsCompleted)
                        Respond(stream, pending.Result.Task.Result);
                    else
                        Respond(stream, RemoteJson.Error(503, "not_ready", "Unity response unavailable"));
                }
                catch (IOException)
                {
                    Respond(stream, RemoteJson.Error(400, "invalid_body", "Body was incomplete"));
                }
                catch (DecoderFallbackException)
                {
                    Respond(stream, RemoteJson.Error(400, "invalid_utf8", "Expected UTF-8"));
                }
                catch (AggregateException)
                {
                    Respond(stream, RemoteJson.Error(503, "not_ready", "Service stopped"));
                }
            }
        }

        private static Request ReadHeaders(NetworkStream stream)
        {
            var buffer = new byte[MaxHeaderBytes];
            var single = new byte[1];
            int len = 0;
            while (true)
            {
                if (len >= buffer.Length) throw new IOException("Header limit");
                if (stream.Read(single, 0, 1) != 1) throw new IOException("Closed");
                buffer[len++] = single[0];
                if (len >= 4 && buffer[len - 4] == 13 && buffer[len - 3] == 10 &&
                    buffer[len - 2] == 13 && buffer[len - 1] == 10) break;
            }
            var header = Encoding.ASCII.GetString(buffer, 0, len);
            var lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var requestParts = lines[0].Split(' ');
            if (requestParts.Length != 3 || requestParts[2] != "HTTP/1.1")
                throw new IOException("HTTP/1.1 required");
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length && lines[i].Length > 0; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon < 1) throw new IOException("Bad header");
                string key = lines[i].Substring(0, colon).Trim();
                if (headers.ContainsKey(key)) throw new IOException("Duplicate header");
                headers.Add(key, lines[i].Substring(colon + 1).Trim());
            }
            return new Request
            {
                Method = requestParts[0],
                Path = requestParts[1],
                Headers = headers,
                Stream = stream
            };
        }

        private static void Respond(NetworkStream stream, ProtocolReply reply)
        {
            byte[] body = Encoding.UTF8.GetBytes(reply.Json);
            string reason;
            switch (reply.StatusCode)
            {
                case 200: reason = "OK"; break;
                case 400: reason = "Bad Request"; break;
                case 401: reason = "Unauthorized"; break;
                case 404: reason = "Not Found"; break;
                case 409: reason = "Conflict"; break;
                case 429: reason = "Too Many Requests"; break;
                default: reason = "Service Unavailable"; break;
            }
            string header = "HTTP/1.1 " + reply.StatusCode + " " + reason +
                "\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " +
                body.Length.ToString(CultureInfo.InvariantCulture) +
                "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            var bytes = Encoding.ASCII.GetBytes(header);
            stream.Write(bytes, 0, bytes.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        public void Stop()
        {
            running = false;
            try { listener?.Stop(); } catch (Exception) { }
            lock (clientsLock)
                foreach (var client in clients)
                    try { client.Close(); } catch (Exception) { }
        }

        public void Dispose() { Stop(); }
    }
}
