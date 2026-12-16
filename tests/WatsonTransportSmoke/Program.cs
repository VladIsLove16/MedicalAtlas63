using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Atlas.RemoteControl.Core;
using Atlas.RemoteControl.Runtime;

internal static class Program
{
    // Independent .NET smoke test: exercises production Watson adapter WITHOUT Unity.
    // The delegate below stands in for Unity Update, not a Unity integration test.
    private const string Code = "246810";
    private static int accepted;

    private static async Task<int> Main()
    {
        try
        {
            await Run().ConfigureAwait(false);
            Console.WriteLine("PASS: Watson HTTP/1.1 transport and v1.1 contract (.NET host)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    private static async Task Run()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var room = new RemoteRoomSession("Watson test room");
        using (var server = new AtlasLocalHttpServer(IPAddress.Loopback, port, room,
            () => Code,
            pending =>
            {
                if (pending.TryClaim())
                {
                    var reply = room.Accept(pending.Command);
                    if (reply.NewlyAccepted) Interlocked.Increment(ref accepted);
                    pending.Result.TrySetResult(reply);
                }
            }))
        {
            server.Start();
            var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
            using (var client = new HttpClient(handler))
            {
                client.BaseAddress = new Uri("http://127.0.0.1:" + port + "/");
                client.Timeout = TimeSpan.FromSeconds(7);

                for (int i = 0; i < 20; i++)
                {
                    var response = await client.GetAsync("api/v1/scenarios");
                    Require(response.StatusCode == HttpStatusCode.OK, "Catalog status");
                    string json = await response.Content.ReadAsStringAsync();
                    using (var root = JsonDocument.Parse(json))
                    {
                        Require(root.RootElement.GetProperty("roomId").GetString() == room.RoomId,
                            "Catalog UUID");
                        Require(root.RootElement.GetProperty("protocolVersion").GetInt32() == 1,
                            "protocolVersion must remain 1");
                    }
                }

                var anonStatus = await client.GetAsync("api/v1/status");
                Require(anonStatus.StatusCode == HttpStatusCode.Unauthorized, "Status needs PIN");

                var startId = Guid.NewGuid().ToString("D");
                var start = CommandJson(room.RoomId, startId, "Start");
                var early401 = await Send(client, start, null);
                Require(early401.StatusCode == HttpStatusCode.Unauthorized, "POST needs PIN");
                Require(accepted == 0, "Early 401 must not execute Start");
                await EnsureJson(early401, "error");

                var status = new HttpRequestMessage(HttpMethod.Get, "api/v1/status");
                status.Headers.Add("X-Atlas-Code", Code);
                var paired = await client.SendAsync(status);
                Require(paired.StatusCode == HttpStatusCode.OK, "Valid PIN status");
                await EnsureJson(paired, "roomId");

                var first = await Send(client, start, Code, true);
                Require(first.StatusCode == HttpStatusCode.OK, "Start ACK (Expect continue)");
                await EnsureJson(first, "accepted");
                Require(accepted == 1, "Start must execute once");

                var repeated = await Send(client, start, Code);
                Require(repeated.StatusCode == HttpStatusCode.OK, "Repeat ACK");
                Require(accepted == 1, "Duplicate requestId must not reapply command");

                var conflict = await Send(client, CommandJson(room.RoomId, startId, "Stop"), Code);
                Require(conflict.StatusCode == HttpStatusCode.Conflict,
                    "Same requestId different event must return 409");

                foreach (string ev in new[] { "Arrhythmia", "Pause", "Resume", "Stop" })
                {
                    var reply = await Send(client,
                        CommandJson(room.RoomId, Guid.NewGuid().ToString("D"), ev), Code);
                    Require(reply.StatusCode == HttpStatusCode.OK, "Expected 200 for " + ev);
                    await EnsureJson(reply, "requestId");
                }
                Require(accepted == 5, "Expected 5 accepted unique events, got " + accepted);
                var finished = new HttpRequestMessage(HttpMethod.Get, "api/v1/status");
                finished.Headers.Add("X-Atlas-Code", Code);
                var finishedReply = await client.SendAsync(finished);
                using (var doc = JsonDocument.Parse(await finishedReply.Content.ReadAsStringAsync()))
                    Require(doc.RootElement.GetProperty("state").GetString() == "Finished",
                        "Final room state");
            }
        }
    }

    private static string CommandJson(string roomId, string requestId, string ev) =>
        "{\"requestId\":\"" + requestId +
        "\",\"roomId\":\"" + roomId +
        "\",\"scenarioId\":\"cardiac\",\"event\":\"" + ev + "\"}";

    private static async Task<HttpResponseMessage> Send(
        HttpClient client, string payload, string code, bool expectContinue = false)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/commands");
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        if (code != null) request.Headers.Add("X-Atlas-Code", code);
        if (expectContinue) request.Headers.ExpectContinue = true;
        return await client.SendAsync(request);
    }

    private static async Task EnsureJson(HttpResponseMessage response, string key)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync();
        if (response.Content.Headers.ContentLength.HasValue)
            Require(response.Content.Headers.ContentLength.Value == bytes.Length,
                "Incomplete Content-Length body");
        using (var doc = JsonDocument.Parse(bytes))
            Require(doc.RootElement.TryGetProperty(key, out _),
                "Missing JSON property " + key);
    }

    private static void Require(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException(why);
    }
}
