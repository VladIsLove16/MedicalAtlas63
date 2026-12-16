#if ATLAS_WATSON_ENABLED
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Atlas.RemoteControl.Core;
using Atlas.RemoteControl.Runtime;
using NUnit.Framework;

namespace Atlas.RemoteControl.Tests
{
    /// <summary>
    /// Real loopback TCP tests; no Android or Unity main-thread emulation.
    /// They detect incomplete HTTP bodies, early-401 TCP resets and Expect handling.
    /// </summary>
    public sealed class RemoteHttpTransportTests
    {
        private const string Pin = "246810";
        private RemoteRoomSession room;
        private AtlasLocalHttpServer server;
        private ConcurrentQueue<string> diagnostics;
        private int port;

        [SetUp]
        public void SetUp()
        {
            room = new RemoteRoomSession("TCP smoke");
            diagnostics = new ConcurrentQueue<string>();
            // Watson needs a concrete port; request an ephemeral localhost port.
            var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            int availablePort = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();
            // Unit test callback simulates the Unity Update acceptance point.
            server = new AtlasLocalHttpServer(IPAddress.Loopback, availablePort, room,
                () => Pin, item =>
                {
                    if (item.TryClaim())
                        item.Result.TrySetResult(room.Accept(item.Command));
                }, message => diagnostics.Enqueue(message));
            server.Start();
            port = server.ListeningPort;
        }

        [TearDown]
        public void TearDown()
        {
            server?.Stop();
        }

        private string StartBody()
        {
            return "{\"requestId\":\"" + Guid.NewGuid().ToString("D") +
                "\",\"roomId\":\"" + room.RoomId +
                "\",\"scenarioId\":\"cardiac\",\"event\":\"Start\"}";
        }

        private static string PostHeaders(int contentBytes, string pin, bool expect = false)
        {
            return "POST /api/v1/commands HTTP/1.1\r\n" +
                "Host: localhost\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Content-Length: " + contentBytes + "\r\n" +
                (pin == null ? "" : "X-Atlas-Code: " + pin + "\r\n") +
                (expect ? "Expect: 100-continue\r\n" : "") +
                "Connection: close\r\n\r\n";
        }

        private TcpClient Connect()
        {
            var client = new TcpClient();
            client.Connect(IPAddress.Loopback, port);
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 5000;
            return client;
        }

        private static string ReadAll(NetworkStream stream)
        {
            using (var buffer = new MemoryStream())
            {
                var chunk = new byte[1024];
                int count;
                while ((count = stream.Read(chunk, 0, chunk.Length)) > 0)
                    buffer.Write(chunk, 0, count);
                return Encoding.UTF8.GetString(buffer.ToArray());
            }
        }

        private static string ReadHeader(NetworkStream stream)
        {
            var bytes = new MemoryStream();
            int state = 0;
            while (bytes.Length < 4096)
            {
                int next = stream.ReadByte();
                if (next < 0) throw new IOException("EOF before 100-continue header");
                bytes.WriteByte((byte)next);
                state = state == 0 ? (next == '\r' ? 1 : 0) :
                    state == 1 ? (next == '\n' ? 2 : 0) :
                    state == 2 ? (next == '\r' ? 3 : 0) :
                    next == '\n' ? 4 : 0;
                if (state == 4) return Encoding.ASCII.GetString(bytes.ToArray());
            }
            throw new IOException("Interim header exceeded limit");
        }

        private string SendRaw(string request)
        {
            using (var client = Connect())
            using (var stream = client.GetStream())
            {
                var bytes = Encoding.UTF8.GetBytes(request);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
                return ReadAll(stream);
            }
        }

        private static void AssertComplete(string raw, int status)
        {
            Assert.That(raw, Does.StartWith("HTTP/1.1 " + status + " "));
            int delimiter = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            Assert.That(delimiter, Is.GreaterThan(0));
            string header = raw.Substring(0, delimiter);
            var match = Regex.Match(header, @"(?im)^Content-Length: (\d+)\r?$");
            Assert.That(match.Success, Is.True, "Missing Content-Length");
            int advertised = int.Parse(match.Groups[1].Value);
            string body = raw.Substring(delimiter + 4);
            Assert.That(Encoding.UTF8.GetByteCount(body), Is.EqualTo(advertised),
                "Server closed TCP before entire JSON response was transmitted");
            Assert.That(body, Does.StartWith("{"));
            Assert.That(body, Does.EndWith("}"));
        }

        [Test]
        public void EagerUnauthorizedPostBodyGetsComplete401WithoutSocketReset()
        {
            var body = StartBody();
            string request = PostHeaders(Encoding.UTF8.GetByteCount(body), null) + body;
            string response = SendRaw(request);
            AssertComplete(response, 401);
            Assert.That(response, Does.Contain("\"error\":\"unauthorized\""));
            Assert.That(room.AcceptedCount, Is.Zero);
        }

        [Test]
        public void UnauthorizedExpectStillReturns401WithValidJson()
        {
            var body = StartBody();
            // With a real HTTP library the interim 100 may be emitted before
            // application-level PIN check. Send the small body eagerly and
            // validate the final 401 response, not the interim ordering.
            string raw = SendRaw(PostHeaders(Encoding.UTF8.GetByteCount(body),
                "wrong-code", true) + body);
            int final = raw.IndexOf("HTTP/1.1 401 ", StringComparison.Ordinal);
            Assert.That(final, Is.GreaterThanOrEqualTo(0));
            AssertComplete(raw.Substring(final), 401);
            Assert.That(room.AcceptedCount, Is.Zero);
        }

        [Test]
        public void AuthorizedExpectGets100ThenCompleteAckAfterBody()
        {
            var body = StartBody();
            using (var client = Connect())
            using (var stream = client.GetStream())
            {
                var header = Encoding.ASCII.GetBytes(PostHeaders(
                    Encoding.UTF8.GetByteCount(body), Pin, true));
                stream.Write(header, 0, header.Length);
                stream.Flush();
                Assert.That(ReadHeader(stream), Does.StartWith("HTTP/1.1 100 Continue\r\n"));
                var payload = Encoding.UTF8.GetBytes(body);
                stream.Write(payload, 0, payload.Length);
                stream.Flush();
                var response = ReadAll(stream);
                AssertComplete(response, 200);
                Assert.That(response, Does.Contain("\"accepted\":true"));
                Assert.That(response, Does.Contain("\"state\":\"Running\""));
            }
            Assert.That(room.AcceptedCount, Is.EqualTo(1));
        }

        [Test]
        public void PublicCatalogStaysUnauthenticatedWhileStatusRequiresPin()
        {
            string catalog = SendRaw("GET /api/v1/scenarios HTTP/1.1\r\nHost: localhost\r\n\r\n");
            AssertComplete(catalog, 200);
            Assert.That(catalog, Does.Contain("\"roomId\":\"" + room.RoomId + "\""));
            string badPinCatalog = SendRaw("GET /api/v1/scenarios HTTP/1.1\r\n" +
                "Host: localhost\r\nX-Atlas-Code: wrong-code\r\n\r\n");
            AssertComplete(badPinCatalog, 200);
            string unauthorized = SendRaw("GET /api/v1/status HTTP/1.1\r\nHost: localhost\r\n\r\n");
            AssertComplete(unauthorized, 401);
            string authorized = SendRaw("GET /api/v1/status HTTP/1.1\r\n" +
                "Host: localhost\r\nX-Atlas-Code: " + Pin + "\r\n\r\n");
            AssertComplete(authorized, 200);
        }

        [Test]
        public void RepeatedCatalogAndCommandRepliesHaveCompleteUtf8Bodies()
        {
            const string catalogRequest = "GET /api/v1/scenarios HTTP/1.1\r\n" +
                "Host: localhost\r\nConnection: close\r\n\r\n";
            for (int i = 0; i < 10; i++)
                AssertComplete(SendRaw(catalogRequest), 200);

            foreach (string ev in new[] { "Start", "Pause", "Resume", "Stop" })
            {
                string body = "{\"requestId\":\"" + Guid.NewGuid().ToString("D") +
                    "\",\"roomId\":\"" + room.RoomId +
                    "\",\"scenarioId\":\"cardiac\",\"event\":\"" + ev + "\"}";
                string raw = SendRaw(PostHeaders(Encoding.UTF8.GetByteCount(body), Pin) + body);
                AssertComplete(raw, 200);
                Assert.That(raw, Does.Contain("\"accepted\":true"));
                AssertComplete(SendRaw(catalogRequest), 200);
            }
            Assert.That(room.AcceptedCount, Is.EqualTo(4));
        }

        [Test]
        public void DiagnosticsReportStatusWithoutExposingCodeOrPayload()
        {
            string body = StartBody();
            string response = SendRaw(PostHeaders(Encoding.UTF8.GetByteCount(body),
                "invalid-code") + body);
            AssertComplete(response, 401);
            Assert.That(SpinWait.SpinUntil(() => !diagnostics.IsEmpty, 1500), Is.True);
            string message = string.Join("\n", diagnostics.ToArray());
            Assert.That(message, Does.Contain("status=401"));
            Assert.That(message, Does.Not.Contain(Pin));
            Assert.That(message, Does.Not.Contain("invalid-code"));
            Assert.That(message, Does.Not.Contain(body));
        }
    }
}

#endif // ATLAS_WATSON_ENABLED (NuGet plugin must be installed first)
