using System;
using Atlas.RemoteControl.Core;
using NUnit.Framework;

namespace Atlas.RemoteControl.Tests
{
    public sealed class RemoteRoomSessionTests
    {
        private RemoteRoomSession room;

        [SetUp]
        public void SetUp() { room = new RemoteRoomSession("Учебная станция 1"); }

        private ScenarioCommand Command(string scenario, string name, string id = null)
        {
            return new ScenarioCommand
            {
                RequestId = id ?? Guid.NewGuid().ToString("D"),
                RoomId = room.RoomId,
                ScenarioId = scenario,
                Event = name
            };
        }

        [Test]
        public void InitialStatusAndCatalogMatchVersionOne()
        {
            Assert.That(room.StatusJson(), Does.Contain("\"protocolVersion\":1"));
            Assert.That(room.StatusJson(), Does.Contain("\"state\":\"Ready\""));
            Assert.That(room.StatusJson(), Does.Contain("\"activeScenarioId\":null"));
            Assert.That(room.CatalogJson(), Does.Contain("\"id\":\"cardiac\""));
            Assert.That(room.CatalogJson(), Does.Contain("\"id\":\"orientation\""));
            Assert.That(room.CatalogJson(), Does.Contain("\"id\":\"variation\""));
            Assert.That(room.CatalogJson(), Does.Not.Contain("\"events\":[\"Start\""));
        }

        [Test]
        public void StartPauseResumeStopAndNextScenario()
        {
            Assert.That(room.Accept(Command("cardiac", "Start")).StatusCode, Is.EqualTo(200));
            Assert.That(room.State, Is.EqualTo(RoomState.Running));
            Assert.That(room.Accept(Command("cardiac", "Pause")).StatusCode, Is.EqualTo(200));
            Assert.That(room.State, Is.EqualTo(RoomState.Paused));
            Assert.That(room.Accept(Command("cardiac", "Resume")).StatusCode, Is.EqualTo(200));
            Assert.That(room.State, Is.EqualTo(RoomState.Running));
            Assert.That(room.Accept(Command("cardiac", "Stop")).StatusCode, Is.EqualTo(200));
            Assert.That(room.State, Is.EqualTo(RoomState.Finished));
            Assert.That(room.ActiveScenarioId, Is.EqualTo("cardiac"));
            Assert.That(room.Accept(Command("variation", "Start")).StatusCode, Is.EqualTo(200));
            Assert.That(room.State, Is.EqualTo(RoomState.Running));
            Assert.That(room.ActiveScenarioId, Is.EqualTo("variation"));
        }

        [Test]
        public void RestartFromPausedReturnsRunning()
        {
            room.Accept(Command("cardiac", "Start"));
            room.Accept(Command("cardiac", "Pause"));
            Assert.That(room.Accept(Command("cardiac", "Restart")).StatusCode, Is.EqualTo(200));
            Assert.That(room.State, Is.EqualTo(RoomState.Running));
        }

        [Test]
        public void EducationalEventsDoNotChangeStateButCountOnce()
        {
            room.Accept(Command("cardiac", "Start"));
            var reply = room.Accept(Command("cardiac", "Arrhythmia"));
            Assert.That(reply.StatusCode, Is.EqualTo(200));
            Assert.That(reply.NewlyAccepted, Is.True);
            Assert.That(room.State, Is.EqualTo(RoomState.Running));
            Assert.That(room.LastEvent, Is.EqualTo("Arrhythmia"));
            Assert.That(room.AcceptedCount, Is.EqualTo(2));
        }

        [Test]
        public void UnsupportedEventDoesNotAlterCounter()
        {
            room.Accept(Command("orientation", "Start"));
            var reply = room.Accept(Command("orientation", "BloodPressureIncrease"));
            Assert.That(reply.StatusCode, Is.EqualTo(400));
            Assert.That(room.AcceptedCount, Is.EqualTo(1));
            Assert.That(room.LastEvent, Is.EqualTo("Start"));
        }

        [Test]
        public void DuplicateIdSamePayloadReturnsOriginalAckWithoutSideEffects()
        {
            var id = Guid.NewGuid().ToString("D");
            var request = Command("cardiac", "Start", id);
            var first = room.Accept(request);
            var repeat = room.Accept(Command("cardiac", "Start", id));
            Assert.That(first.StatusCode, Is.EqualTo(200));
            Assert.That(repeat.StatusCode, Is.EqualTo(200));
            Assert.That(repeat.Json, Is.EqualTo(first.Json));
            Assert.That(repeat.NewlyAccepted, Is.False);
            Assert.That(room.AcceptedCount, Is.EqualTo(1));
        }

        [Test]
        public void DuplicateIdDifferentPayloadReturnsConflict()
        {
            var id = Guid.NewGuid().ToString("D");
            room.Accept(Command("cardiac", "Start", id));
            Assert.That(room.Accept(Command("cardiac", "Pause", id)).StatusCode,
                Is.EqualTo(409));
            Assert.That(room.AcceptedCount, Is.EqualTo(1));
        }

        [Test]
        public void RoomMismatchRejectedEvenWithKnownScenario()
        {
            var request = Command("cardiac", "Start");
            request.RoomId = Guid.NewGuid().ToString("D");
            Assert.That(room.Accept(request).StatusCode, Is.EqualTo(409));
            Assert.That(room.State, Is.EqualTo(RoomState.Ready));
        }

        [Test]
        public void InvalidRoomUuidReturnsBadRequest()
        {
            var command = Command("cardiac", "Start");
            command.RoomId = "not-a-uuid";
            Assert.That(room.Accept(command).StatusCode, Is.EqualTo(400));
            Assert.That(room.AcceptedCount, Is.Zero);
        }

        [Test]
        public void OldAcceptedRequestIdExpiresAfter256CachedSuccesses()
        {
            var startId = Guid.NewGuid().ToString("D");
            Assert.That(room.Accept(Command("cardiac", "Start", startId)).StatusCode,
                Is.EqualTo(200));
            for (int i = 0; i < 256; i++)
                Assert.That(room.Accept(Command("cardiac", "Arrhythmia")).StatusCode,
                    Is.EqualTo(200));
            // First ACK has been evicted; cannot replay an already-running Start.
            var retry = room.Accept(Command("cardiac", "Start", startId));
            Assert.That(retry.StatusCode, Is.EqualTo(409));
            Assert.That(room.AcceptedCount, Is.EqualTo(257));
        }

        [Test]
        public void WrongStateOrAnotherScenarioRejected()
        {
            Assert.That(room.Accept(Command("cardiac", "Pause")).StatusCode, Is.EqualTo(409));
            room.Accept(Command("cardiac", "Start"));
            Assert.That(room.Accept(Command("variation", "Stop")).StatusCode, Is.EqualTo(409));
            Assert.That(room.Accept(Command("cardiac", "Start")).StatusCode, Is.EqualTo(409));
            Assert.That(room.State, Is.EqualTo(RoomState.Running));
        }

        [Test]
        public void UnknownScenarioAndUnknownEventRejected()
        {
            Assert.That(room.Accept(Command("other", "Start")).StatusCode, Is.EqualTo(404));
            Assert.That(room.Accept(Command("cardiac", "NotAnEvent")).StatusCode, Is.EqualTo(400));
            Assert.That(room.Accept(Command("cardiac", "5")).StatusCode, Is.EqualTo(400));
            Assert.That(room.AcceptedCount, Is.Zero);
        }

        [Test]
        public void InvalidUuidIsRejected()
        {
            Assert.That(room.Accept(Command("cardiac", "Start", "not-a-uuid")).StatusCode,
                Is.EqualTo(400));
        }

        [Test]
        public void ContractV11PublicCatalogDoesNotRequirePairingCode()
        {
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "GET", "/api/v1/scenarios"), Is.False);
            Assert.That(room.CatalogJson(), Does.Contain("\"protocolVersion\":1"));
            Assert.That(room.CatalogJson(), Does.Contain("\"roomId\":\""));
            Assert.That(room.AcceptedCount, Is.Zero);
        }

        [Test]
        public void ContractV11StatusAndCommandsRemainProtected()
        {
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "GET", "/api/v1/status"), Is.True);
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "POST", "/api/v1/commands"), Is.True);
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "GET", "/api/v1/commands"), Is.True);
        }

        [Test]
        public void ContractV11OnlyExactGetCatalogIsPublic()
        {
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "POST", "/api/v1/scenarios"), Is.True);
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "GET", "/api/v1/Scenarios"), Is.True);
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "get", "/api/v1/scenarios"), Is.True);
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(
                "GET", "/api/v1/scenarios/"), Is.True);
            Assert.That(RemoteEndpointAccess.RequiresPairingCode(null, null), Is.True);
        }

        [Test]
        public void ParserAcceptsExactFourStringFields()
        {
            string json = "{\"event\":\"Start\",\"scenarioId\":\"cardiac\"," +
                "\"roomId\":\"r\",\"requestId\":\"id\"}";
            Assert.That(ScenarioCommandJson.TryParse(json, out var request), Is.True);
            Assert.That(request.Event, Is.EqualTo("Start"));
            Assert.That(request.ScenarioId, Is.EqualTo("cardiac"));
        }

        [TestCase("{\"event\":1,\"scenarioId\":\"cardiac\",\"roomId\":\"r\",\"requestId\":\"x\"}")]
        [TestCase("{\"event\":\"Start\",\"event\":\"Stop\",\"scenarioId\":\"cardiac\",\"roomId\":\"r\",\"requestId\":\"x\"}")]
        [TestCase("{\"event\":\"Start\",\"scenarioId\":\"cardiac\",\"roomId\":\"r\"}")]
        [TestCase("{\"event\":\"Start\",\"scenarioId\":\"cardiac\",\"roomId\":\"r\",\"requestId\":\"x\",}")]
        [TestCase("[]")]
        public void ParserRejectsMalformedRequests(string json)
        {
            Assert.That(ScenarioCommandJson.TryParse(json, out _), Is.False);
        }

        [Test]
        public void PairingGateRateLimitsAndExpires()
        {
            var pairing = new RemotePairingGate();
            var now = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
            Assert.That(pairing.Check("192.168.1.5", "000042", "000042", now), Is.EqualTo(200));
            for (int i = 0; i < 5; i++)
                Assert.That(pairing.Check("192.168.1.5", "999999", "000042", now),
                    Is.EqualTo(401));
            Assert.That(pairing.Check("192.168.1.5", "000042", "000042", now),
                Is.EqualTo(429));
            Assert.That(pairing.Check("192.168.1.6", "000042", "000042", now),
                Is.EqualTo(200));
            Assert.That(pairing.Check("192.168.1.5", "000042", "000042",
                now.AddSeconds(61)), Is.EqualTo(200));
        }

        [Test]
        public void SessionIdsChangeAfterRestart()
        {
            var other = new RemoteRoomSession("Учебная станция 1");
            Assert.That(other.RoomId, Is.Not.EqualTo(room.RoomId));
            Assert.That(other.State, Is.EqualTo(RoomState.Ready));
        }

        [Test]
        public void AckPreservesOriginalRequestId()
        {
            var id = Guid.NewGuid().ToString("D");
            var reply = room.Accept(Command("cardiac", "Start", id));
            Assert.That(reply.Json, Does.Contain("\"requestId\":\"" + id + "\""));
            Assert.That(reply.Json, Does.Contain("\"accepted\":true"));
            Assert.That(reply.Json, Does.Contain("\"activeScenarioId\":\"cardiac\""));
        }

        [Test]
        public void JsonQuotesControlAndUnicode()
        {
            Assert.That(RemoteJson.Quote("A\n\t\"♡"),
                Is.EqualTo("\"A\\n\\t\\\"♡\""));
        }
    }
}
