using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Atlas.RemoteControl.Core;
#if ATLAS_WATSON_ENABLED
using WatsonWebserver;
using WatsonWebserver.Core;
using System.Diagnostics;
#endif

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

    /// <summary>
    /// Watson-only HTTP/1.1 adapter. Original custom TCP/HTTP implementation
    /// stays intact in the feature/remote-control-v1.1 Git branch, NOT here.
    /// HTTP parsing, 100-continue, framing and connection lifetime are Watson's.
    ///
    /// The project can import and compile WITHOUT Watson dependencies; the
    /// Editor installer enables ATLAS_WATSON_ENABLED after NuGet restore.
    /// </summary>
    internal sealed class AtlasLocalHttpServer : IDisposable
    {
        private const int MaxBodyBytes = 16 * 1024;
        private const int MainThreadTimeoutMs = 3400;
        private const int ClaimedGraceMs = 250;

        private readonly IPAddress address;
        private readonly int port;
        private readonly RemoteRoomSession room;
        private readonly RemotePairingGate gate = new RemotePairingGate();
        private readonly Func<string> getCode;
        private readonly Action<PendingScenarioCommand> enqueue;
        private readonly Action<string> diagnostics;
        private volatile bool running;

#if ATLAS_WATSON_ENABLED
        private Webserver server;
#endif

        public AtlasLocalHttpServer(IPAddress address, int port, RemoteRoomSession room,
            Func<string> getCode, Action<PendingScenarioCommand> enqueue,
            Action<string> diagnostics = null)
        {
            this.address = address ?? throw new ArgumentNullException(nameof(address));
            this.port = port;
            this.room = room ?? throw new ArgumentNullException(nameof(room));
            this.getCode = getCode ?? throw new ArgumentNullException(nameof(getCode));
            this.enqueue = enqueue ?? throw new ArgumentNullException(nameof(enqueue));
            this.diagnostics = diagnostics;
        }

        internal int ListeningPort => port;

        private void Trace(string message)
        {
            try { diagnostics?.Invoke(message); }
            catch { /* Logging must not break request processing. */ }
        }

        public void Start()
        {
#if ATLAS_WATSON_ENABLED
            if (running) return;
            var settings = new WebserverSettings(address.ToString(), port);
            settings.Protocols.EnableHttp1 = true;
            settings.Protocols.EnableHttp2 = false;
            settings.Protocols.EnableHttp3 = false;
            settings.IO.EnableKeepAlive = false;
            settings.IO.MaxRequests = 16;
            settings.IO.ReadTimeoutMs = 4000;
            settings.IO.MaxIncomingHeadersSize = 8192;
            settings.IO.MaxHeaderCount = 32;
            // Watson checks Content-Length BEFORE request payload allocation.
            // For a too-large request Watson may reject with its own 413; the
            // app's supported payloads are all <=16KiB.
            settings.IO.MaxRequestBodySize = MaxBodyBytes;
            server = new Webserver(settings, HandleAsync);
            try
            {
                running = true;
                server.Start();
                Trace("Watson HTTP started, port=" + port);
            }
            catch
            {
                running = false;
                server.Dispose();
                server = null;
                throw;
            }
#else
            throw new InvalidOperationException(
                "Watson Webserver is not installed. Use Tools > Medical Atlas > " +
                "Remote Control > Install Watson Webserver in the Unity Editor.");
#endif
        }

#if ATLAS_WATSON_ENABLED
        private async Task HandleAsync(HttpContextBase context)
        {
            var clock = Stopwatch.StartNew();
            var route = "unknown";
            var status = 503;
            try
            {
                var request = context.Request;
                string method = request.Method.ToString();
                string path = request.Url.RawWithoutQuery;
                if (path == "/api/v1/status") route = "status";
                else if (path == "/api/v1/scenarios") route = "scenarios";
                else if (path == "/api/v1/commands") route = "commands";
                if (method != "GET" && method != "POST") method = "other";

                ProtocolReply reply;
                if (!running)
                    reply = RemoteJson.Error(503, "not_ready", "Service stopped");
                else if (route == "unknown")
                    reply = RemoteJson.Error(404, "not_found", "Unknown path");
                else if (method != "GET" && method != "POST")
                    reply = RemoteJson.Error(404, "not_found", "Unknown method");
                else
                    reply = await DispatchAsync(context, method, path).ConfigureAwait(false);

                status = reply.StatusCode;
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.Headers["Cache-Control"] = "no-store";
                // Watson calculates HTTP framing/Content-Length and closes socket.
                await context.Response.Send(Encoding.UTF8.GetBytes(reply.Json), context.Token)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Never print X-Atlas-Code, headers, payload, request ID or stack trace.
                Trace("Watson HTTP " + route + " exception=" + ex.GetType().Name);
                if (!context.Response.ResponseStarted &&
                    !context.Token.IsCancellationRequested)
                {
                    try
                    {
                        var error = RemoteJson.Error(503, "not_ready",
                            "Server could not process request");
                        status = 503;
                        context.Response.StatusCode = 503;
                        context.Response.ContentType = "application/json; charset=utf-8";
                        await context.Response.Send(Encoding.UTF8.GetBytes(error.Json),
                            context.Token).ConfigureAwait(false);
                    }
                    catch (Exception sendError)
                    {
                        Trace("Watson HTTP " + route + " sendError=" +
                              sendError.GetType().Name);
                    }
                }
            }
            finally
            {
                Trace("Watson HTTP " + route + " status=" + status +
                      " elapsedMs=" + clock.ElapsedMilliseconds);
            }
        }

        private async Task<ProtocolReply> DispatchAsync(HttpContextBase ctx,
            string method, string path)
        {
            // GET scenarios v1.1 MUST NOT consult the pairing gate.
            if (RemoteEndpointAccess.RequiresPairingCode(method, path))
            {
                string ip = ctx.Request.Source.IpAddress ?? "unknown";
                string submitted = ctx.Request.RetrieveHeaderValue("X-Atlas-Code");
                int auth = gate.Check(ip, submitted, getCode(), DateTime.UtcNow);
                if (auth == 429)
                    return RemoteJson.Error(429, "rate_limited", "Too many invalid codes");
                if (auth != 200)
                    return RemoteJson.Error(401, "unauthorized", "Invalid pairing code");
            }
            if (method == "GET" && path == "/api/v1/status")
                return new ProtocolReply(200, room.StatusJson());
            if (method == "GET" && path == "/api/v1/scenarios")
                return new ProtocolReply(200, room.CatalogJson());
            if (method != "POST" || path != "/api/v1/commands")
                return RemoteJson.Error(404, "not_found", "Unknown method");

            var request = ctx.Request;
            var contentType = request.ContentType ?? "";
            if ((!contentType.Equals("application/json", StringComparison.OrdinalIgnoreCase) &&
                 !contentType.StartsWith("application/json;", StringComparison.OrdinalIgnoreCase)) ||
                request.ContentLength < 1 || request.ContentLength > MaxBodyBytes ||
                request.ChunkedTransfer)
                return RemoteJson.Error(400, "invalid_body", "JSON body must be <=16 KiB");

            // Request payload has already been framed by Watson, not by Unity.
            var bytes = request.DataAsBytes;
            if (bytes == null || bytes.Length != request.ContentLength ||
                bytes.Length > MaxBodyBytes)
                return RemoteJson.Error(400, "invalid_body", "Incomplete JSON body");
            string json;
            try { json = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException)
            {
                return RemoteJson.Error(400, "invalid_utf8", "Expected UTF-8");
            }
            if (!ScenarioCommandJson.TryParse(json, out var command))
                return RemoteJson.Error(400, "invalid_json", "Invalid command JSON");

            // Keep game-state mutations in Unity Update() only.
            var pending = new PendingScenarioCommand(command);
            enqueue(pending);

            var completed = await Task.WhenAny(pending.Result.Task,
                Task.Delay(MainThreadTimeoutMs, ctx.Token)).ConfigureAwait(false);
            if (completed != pending.Result.Task)
            {
                if (pending.TryCancel())
                {
                    Trace("Watson HTTP commands unity_queue=timeout_canceled");
                    return RemoteJson.Error(503, "not_ready", "Unity did not process command");
                }
                // Claimed on main thread; never blindly apply an automatic retry.
                completed = await Task.WhenAny(pending.Result.Task,
                    Task.Delay(ClaimedGraceMs)).ConfigureAwait(false);
                if (completed != pending.Result.Task)
                {
                    Trace("Watson HTTP commands unity_queue=timeout_uncertain");
                    return RemoteJson.Error(503, "not_ready",
                        "Command outcome uncertain; refresh status");
                }
            }
            return await pending.Result.Task.ConfigureAwait(false);
        }
#endif

        public void Stop()
        {
            running = false;
#if ATLAS_WATSON_ENABLED
            var previous = server;
            server = null;
            if (previous != null)
            {
                try { previous.Stop(); }
                finally { previous.Dispose(); }
            }
#endif
        }

        public void Dispose() => Stop();
    }
}
