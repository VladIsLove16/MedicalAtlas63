using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        // Android HttpURLConnection: connect 4s, read 5s. Keep server ACK
        // deadline below the Android read timeout (excluding upload time).
        private const int UnityAckTimeoutMs = 3500;
        private const int ClaimedAckGraceMs = 300;
        private const int ConnectionDrainMs = 900;
        private const int ResponsePeerCloseMs = 350;
        private readonly IPAddress address;
        private readonly int port;
        private readonly RemoteRoomSession room;
        private readonly RemotePairingGate gate = new RemotePairingGate();
        private readonly Func<string> getCode;
        private readonly Action<PendingScenarioCommand> enqueue;
        private readonly Action<string> diagnostics;
        private readonly object clientsLock = new object();
        private readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
        private TcpListener listener;
        private volatile bool running;

        public AtlasLocalHttpServer(IPAddress address, int port, RemoteRoomSession room,
            Func<string> getCode, Action<PendingScenarioCommand> enqueue,
            Action<string> diagnostics = null)
        {
            this.address = address;
            this.port = port;
            this.room = room;
            this.getCode = getCode;
            this.enqueue = enqueue;
            this.diagnostics = diagnostics;
        }

        internal int ListeningPort
        {
            get { return ((IPEndPoint)listener.LocalEndpoint).Port; }
        }

        private void Trace(string message)
        {
            try { diagnostics?.Invoke(message); }
            catch { /* Diagnostics must never break HTTP. */ }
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
                    catch (Exception ex) { Trace("HTTP worker error=" + ex.GetType().Name); }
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

        /// <summary>
        /// Single HTTP request per connection. The entire response is written before
        /// a half-close, and unread request bytes are drained before TCP close.
        /// This avoids Windows sending RST after an early 401 for a POST upload.
        /// </summary>
        private void HandleClient(TcpClient client)
        {
            var elapsed = Stopwatch.StartNew();
            var route = "unknown";
            var phase = "headers";
            int responseStatus = 0;
            client.ReceiveTimeout = 4000;
            client.SendTimeout = 4000;
            client.NoDelay = true;
            using (var stream = client.GetStream())
            {
                try
                {
                    ProtocolReply reply;
                    try
                    {
                        reply = ProcessRequest(stream, client, ref route, ref phase);
                    }
                    catch (DecoderFallbackException ex)
                    {
                        Trace("HTTP " + route + " phase=" + phase +
                              " error=" + ex.GetType().Name);
                        reply = RemoteJson.Error(400, "invalid_utf8", "Expected UTF-8");
                    }
                    catch (IOException ex)
                    {
                        Trace("HTTP " + route + " phase=" + phase +
                              " error=" + ex.GetType().Name);
                        reply = RemoteJson.Error(400, "invalid_body", "Incomplete HTTP request");
                    }
                    catch (Exception ex)
                    {
                        Trace("HTTP " + route + " phase=" + phase +
                              " error=" + ex.GetType().Name);
                        reply = RemoteJson.Error(503, "not_ready", "Server could not process request");
                    }

                    phase = "response";
                    responseStatus = reply.StatusCode;
                    int bodyBytes;
                    int responseBytes = Respond(stream, reply, out bodyBytes);
                    Trace("HTTP " + route + " status=" + responseStatus +
                          " bodyBytes=" + bodyBytes + " writtenBytes=" + responseBytes);
                    // Allow a Content-Length-aware client to finish reading and close
                    // before sending FIN. This also drains an already in-flight POST.
                    // Bounded wait: clients reading until EOF still get a timely FIN.
                    CompleteResponse(client, stream);
                }
                catch (Exception ex)
                {
                    Trace("HTTP " + route + " phase=" + phase +
                          " transport=" + ex.GetType().Name);
                }
                finally
                {
                    Trace("HTTP " + route + " status=" + responseStatus +
                          " durationMs=" + elapsed.ElapsedMilliseconds);
                }
            }
        }

        private ProtocolReply ProcessRequest(NetworkStream stream, TcpClient client,
            ref string route, ref string phase)
        {
            Request request;
            try { request = ReadHeaders(stream); }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException)
            {
                Trace("HTTP unknown malformed_headers=" + ex.GetType().Name);
                return RemoteJson.Error(400, "bad_http_request", "Invalid HTTP headers");
            }

            // Do not log request headers, request body, PIN, or untrusted raw path.
            if (request.Path == "/api/v1/status") route = request.Method + " status";
            else if (request.Path == "/api/v1/scenarios") route = request.Method + " scenarios";
            else if (request.Path == "/api/v1/commands") route = request.Method + " commands";
            if (!running)
                return RemoteJson.Error(503, "not_ready", "Service stopped");
            if ((request.Method != "GET" && request.Method != "POST") ||
                (request.Path != "/api/v1/status" &&
                 request.Path != "/api/v1/scenarios" && request.Path != "/api/v1/commands"))
                return RemoteJson.Error(404, "not_found", "Unknown path");

            // Only 100-continue is supported. Never issue 100 before checking
            // credentials, so unauthorized clients are not told to send a body.
            request.Headers.TryGetValue("Expect", out var expectation);
            bool wantsContinue = !string.IsNullOrEmpty(expectation) &&
                string.Equals(expectation.Trim(), "100-continue",
                    StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(expectation) && !wantsContinue)
                return RemoteJson.Error(400, "invalid_expect", "Unsupported expectation");

            // v1.1: only GET scenarios is public; ignore even an incorrect PIN.
            if (RemoteEndpointAccess.RequiresPairingCode(request.Method, request.Path))
            {
                var ip = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
                request.Headers.TryGetValue("X-Atlas-Code", out var code);
                int authentication = gate.Check(ip, code, getCode(), DateTime.UtcNow);
                if (authentication == 429)
                    return RemoteJson.Error(429, "rate_limited", "Too many invalid codes");
                if (authentication != 200)
                    return RemoteJson.Error(401, "unauthorized", "Invalid pairing code");
            }
            if (request.Method == "GET" && request.Path == "/api/v1/status")
                return new ProtocolReply(200, room.StatusJson());
            if (request.Method == "GET" && request.Path == "/api/v1/scenarios")
                return new ProtocolReply(200, room.CatalogJson());
            if (request.Method != "POST" || request.Path != "/api/v1/commands")
                return RemoteJson.Error(404, "not_found", "Unknown method");

            if (!request.Headers.TryGetValue("Content-Type", out var contentType) ||
                !(contentType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
                  contentType.StartsWith("application/json;", StringComparison.OrdinalIgnoreCase)) ||
                !request.Headers.TryGetValue("Content-Length", out var lengthText) ||
                !int.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture,
                    out var length) || length < 1 || length > MaxBodyBytes ||
                request.Headers.ContainsKey("Transfer-Encoding"))
                return RemoteJson.Error(400, "invalid_body", "JSON body must be <=16 KiB");

            // RFC 9110: send interim response so fixed-length clients can upload.
            // No 100 Continue is emitted on authentication/validation rejection.
            if (wantsContinue)
            {
                byte[] interim = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                stream.Write(interim, 0, interim.Length);
                stream.Flush();
                Trace("HTTP " + route + " interim=100");
            }

            phase = "body";
            var bytes = new byte[length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int n = stream.Read(bytes, offset, bytes.Length - offset);
                if (n <= 0) throw new IOException("Short HTTP request body");
                offset += n;
            }
            string json = new UTF8Encoding(false, true).GetString(bytes);
            if (!ScenarioCommandJson.TryParse(json, out var command))
                return RemoteJson.Error(400, "invalid_json", "Invalid command JSON");

            phase = "unity_queue";
            var pending = new PendingScenarioCommand(command);
            enqueue(pending);
            if (!pending.Result.Task.Wait(UnityAckTimeoutMs))
            {
                if (pending.TryCancel())
                {
                    Trace("HTTP " + route + " unity_queue=timeout_canceled");
                    return RemoteJson.Error(503, "not_ready", "Unity did not process command");
                }
                // Main thread claimed the command: it may have already applied
                // the state. Never return a *false* success on a timeout.
                if (!pending.Result.Task.Wait(ClaimedAckGraceMs))
                {
                    Trace("HTTP " + route + " unity_queue=timeout_ambiguous");
                    return RemoteJson.Error(503, "not_ready",
                        "Command outcome uncertain; refresh status");
                }
            }
            return pending.Result.Task.Result;
        }

        private static void CompleteResponse(TcpClient client, NetworkStream stream)
        {
            // HTTP body is delimited by Content-Length, not FIN. Give the peer
            // a short opportunity to consume the response and initiate close.
            // Retain the same bounded total inbound drain budget.
            var deadline = Stopwatch.StartNew();
            int remaining = MaxBodyBytes + MaxHeaderBytes;
            var buffer = new byte[2048];
            try
            {
                if (DrainUntil(client.Client, stream, deadline, ResponsePeerCloseMs,
                        buffer, ref remaining))
                    return; // peer has already closed its sending side
                client.Client.Shutdown(SocketShutdown.Send);
                DrainUntil(client.Client, stream, deadline, ConnectionDrainMs,
                    buffer, ref remaining);
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        // true only when the peer FIN was observed; all reads/time are bounded.
        private static bool DrainUntil(Socket socket, NetworkStream stream,
            Stopwatch deadline, int limitMs, byte[] buffer, ref int remaining)
        {
            while (remaining > 0 && deadline.ElapsedMilliseconds < limitMs)
            {
                int pollMs = Math.Min(50, Math.Max(1, limitMs - (int)deadline.ElapsedMilliseconds));
                if (!socket.Poll(pollMs * 1000, SelectMode.SelectRead)) continue;
                int available = socket.Available;
                if (available == 0) return true;
                int count = Math.Min(Math.Min(remaining, buffer.Length), available);
                int n = stream.Read(buffer, 0, count);
                if (n <= 0) return true;
                remaining -= n;
            }
            return false;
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

        private static int Respond(NetworkStream stream, ProtocolReply reply, out int bodyBytes)
        {
            byte[] body = Encoding.UTF8.GetBytes(reply.Json);
            bodyBytes = body.Length;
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
            var response = new byte[bytes.Length + body.Length];
            Buffer.BlockCopy(bytes, 0, response, 0, bytes.Length);
            Buffer.BlockCopy(body, 0, response, bytes.Length, body.Length);
            stream.Write(response, 0, response.Length);
            stream.Flush();
            return response.Length;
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
