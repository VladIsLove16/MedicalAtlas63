using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Atlas.RemoteControl.Core
{
    // Wire names are fixed by MedicalAtlasControl/docs/UNITY_INTEGRATION.md (v1).
    public enum ScenarioEvent
    {
        Start, Pause, Resume, Restart, Stop,
        VesselDamage, BloodPressureIncrease, BloodPressureDecrease, Arrhythmia
    }

    public enum RoomState { Ready, Running, Paused, Finished }

    public sealed class ScenarioCommand
    {
        public string RequestId;
        public string RoomId;
        public string ScenarioId;
        public string Event;
    }

    public sealed class ProtocolReply
    {
        public readonly int StatusCode;
        public readonly string Json;
        public readonly bool NewlyAccepted;

        public ProtocolReply(int statusCode, string json, bool newlyAccepted = false)
        {
            StatusCode = statusCode;
            Json = json;
            NewlyAccepted = newlyAccepted;
        }
    }

    public sealed class ScenarioDescriptor
    {
        public readonly string Id;
        public readonly string Title;
        public readonly string Description;
        public readonly string Icon;
        public readonly string[] Events;

        public ScenarioDescriptor(string id, string title, string description, string icon,
            params string[] events)
        {
            Id = id;
            Title = title;
            Description = description;
            Icon = icon;
            Events = (string[])events.Clone();
        }

        public bool Allows(string eventName)
        {
            foreach (var item in Events)
                if (string.Equals(item, eventName, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    public static class RemoteJson
    {
        public static string Quote(string value)
        {
            if (value == null) return "null";
            var result = new StringBuilder("\"");
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': result.Append("\\\""); break;
                    case '\\': result.Append("\\\\"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (c < 32)
                            result.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else result.Append(c);
                        break;
                }
            }
            return result.Append('"').ToString();
        }

        public static ProtocolReply Error(int status, string code, string message)
        {
            return new ProtocolReply(status,
                "{\"error\":" + Quote(code) + ",\"message\":" + Quote(message) + "}");
        }
    }

    /// <summary>
    /// Strict subset of JSON: command object with exactly four named string properties.
    /// No Newtonsoft package or UnityEngine dependency in the protocol.
    /// </summary>
    /// <summary>
    /// Protocol v1.1: only the read-only classroom demo catalog is public.
    /// Path and method are exact; unknown routes are rejected separately.
    /// </summary>
    public static class RemoteEndpointAccess
    {
        public static bool RequiresPairingCode(string method, string path)
        {
            return !string.Equals(method, "GET", StringComparison.Ordinal) ||
                !string.Equals(path, "/api/v1/scenarios", StringComparison.Ordinal);
        }
    }

    public static class ScenarioCommandJson
    {
        public static bool TryParse(string json, out ScenarioCommand command)
        {
            command = null;
            if (string.IsNullOrEmpty(json)) return false;
            int index = 0;
            SkipWhitespace(json, ref index);
            if (!Take(json, ref index, '{')) return false;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            SkipWhitespace(json, ref index);
            if (!Take(json, ref index, '}'))
            {
                do
                {
                    SkipWhitespace(json, ref index);
                    if (!ReadString(json, ref index, out var key)) return false;
                    SkipWhitespace(json, ref index);
                    if (!Take(json, ref index, ':')) return false;
                    SkipWhitespace(json, ref index);
                    if (!ReadString(json, ref index, out var value)) return false;
                    if (!(key == "requestId" || key == "roomId" ||
                          key == "scenarioId" || key == "event") ||
                        fields.ContainsKey(key)) return false;
                    fields.Add(key, value);
                    SkipWhitespace(json, ref index);
                    if (Take(json, ref index, '}')) break;
                    if (!Take(json, ref index, ',')) return false;
                } while (index < json.Length);
                if (index == 0 || json[index - 1] != '}') return false;
            }
            SkipWhitespace(json, ref index);
            if (index != json.Length || fields.Count != 4) return false;
            command = new ScenarioCommand
            {
                RequestId = fields["requestId"],
                RoomId = fields["roomId"],
                ScenarioId = fields["scenarioId"],
                Event = fields["event"]
            };
            return true;
        }

        private static bool ReadString(string json, ref int index, out string value)
        {
            value = null;
            if (!Take(json, ref index, '"')) return false;
            var result = new StringBuilder();
            while (index < json.Length)
            {
                var c = json[index++];
                if (c == '"') { value = result.ToString(); return true; }
                if (c < 32) return false;
                if (c != '\\') { result.Append(c); continue; }
                if (index >= json.Length) return false;
                var escape = json[index++];
                switch (escape)
                {
                    case '"': result.Append('"'); break;
                    case '\\': result.Append('\\'); break;
                    case '/': result.Append('/'); break;
                    case 'b': result.Append('\b'); break;
                    case 'f': result.Append('\f'); break;
                    case 'n': result.Append('\n'); break;
                    case 'r': result.Append('\r'); break;
                    case 't': result.Append('\t'); break;
                    case 'u':
                        if (index + 4 > json.Length) return false;
                        int num = 0;
                        for (int i = 0; i < 4; i++)
                        {
                            char h = json[index++];
                            int digit = h >= '0' && h <= '9' ? h - '0' :
                                h >= 'a' && h <= 'f' ? h - 'a' + 10 :
                                h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1;
                            if (digit < 0) return false;
                            num = (num << 4) | digit;
                        }
                        result.Append((char)num);
                        break;
                    default: return false;
                }
            }
            return false;
        }

        private static void SkipWhitespace(string json, ref int index)
        {
            while (index < json.Length)
            {
                var c = json[index];
                if (c != ' ' && c != '\r' && c != '\n' && c != '\t') break;
                index++;
            }
        }

        private static bool Take(string json, ref int index, char token)
        {
            if (index >= json.Length || json[index] != token) return false;
            index++;
            return true;
        }
    }

    /// <summary>Session state and idempotent ACKs; thread-safe reads, mutations on Unity main thread.</summary>
    public sealed class RemoteRoomSession
    {
        private const int CacheCapacity = 256;
        private readonly object gate = new object();
        private readonly Dictionary<string, ScenarioDescriptor> scenarios =
            new Dictionary<string, ScenarioDescriptor>(StringComparer.Ordinal);
        private readonly Dictionary<string, CachedCommand> cache =
            new Dictionary<string, CachedCommand>(StringComparer.Ordinal);
        private readonly Queue<string> cacheOrder = new Queue<string>();

        public readonly string RoomId;
        public readonly string RoomName;
        private RoomState state = RoomState.Ready;
        private string activeScenarioId;
        private int acceptedCount;
        private string lastEvent;

        private sealed class CachedCommand
        {
            public string Payload;
            public string Ack;
        }

        public RemoteRoomSession(string roomName)
        {
            if (string.IsNullOrWhiteSpace(roomName)) throw new ArgumentException("Room name required");
            RoomId = Guid.NewGuid().ToString("D");
            RoomName = roomName;
            Add(new ScenarioDescriptor("cardiac", "Кардиохирургический случай",
                "Тестовый демонстрационный сценарий (не клиническая модель)", "♡",
                "VesselDamage", "BloodPressureIncrease", "BloodPressureDecrease", "Arrhythmia"));
            Add(new ScenarioDescriptor("orientation", "Ориентация",
                "Тестовые события пространственной ориентации", "",
                "VesselDamage", "Arrhythmia"));
            Add(new ScenarioDescriptor("variation", "Вариативность",
                "Тестовые события анатомической вариативности", "",
                "BloodPressureIncrease", "BloodPressureDecrease"));
        }

        private void Add(ScenarioDescriptor item) { scenarios.Add(item.Id, item); }

        public RoomState State { get { lock (gate) return state; } }
        public string ActiveScenarioId { get { lock (gate) return activeScenarioId; } }
        public int AcceptedCount { get { lock (gate) return acceptedCount; } }
        public string LastEvent { get { lock (gate) return lastEvent; } }

        public string StatusJson()
        {
            lock (gate)
                return "{\"protocolVersion\":1,\"roomId\":" + RemoteJson.Quote(RoomId) +
                    ",\"roomName\":" + RemoteJson.Quote(RoomName) +
                    ",\"state\":" + RemoteJson.Quote(state.ToString()) +
                    ",\"activeScenarioId\":" + RemoteJson.Quote(activeScenarioId) + "}";
        }

        public string CatalogJson()
        {
            lock (gate)
            {
                var builder = new StringBuilder("{\"protocolVersion\":1,\"roomId\":");
                builder.Append(RemoteJson.Quote(RoomId)).Append(",\"scenarios\":[");
                bool first = true;
                // The wire order is stable, independent of Dictionary enumeration.
                foreach (var id in new[] { "cardiac", "orientation", "variation" })
                {
                    if (!first) builder.Append(',');
                    first = false;
                    var item = scenarios[id];
                    builder.Append("{\"id\":").Append(RemoteJson.Quote(item.Id));
                    builder.Append(",\"title\":").Append(RemoteJson.Quote(item.Title));
                    builder.Append(",\"description\":").Append(RemoteJson.Quote(item.Description));
                    builder.Append(",\"icon\":").Append(RemoteJson.Quote(item.Icon));
                    builder.Append(",\"events\":[");
                    for (int i = 0; i < item.Events.Length; i++)
                    {
                        if (i != 0) builder.Append(',');
                        builder.Append(RemoteJson.Quote(item.Events[i]));
                    }
                    builder.Append("]}");
                }
                return builder.Append("]}").ToString();
            }
        }

        public ProtocolReply Accept(ScenarioCommand command)
        {
            lock (gate)
            {
                if (command == null || !Guid.TryParseExact(command.RequestId, "D", out _) ||
                    string.IsNullOrEmpty(command.ScenarioId) || string.IsNullOrEmpty(command.Event))
                    return RemoteJson.Error(400, "invalid_command", "Invalid requestId, scenarioId or event");
                if (!Enum.TryParse(command.Event, false, out ScenarioEvent eventValue) ||
                    !string.Equals(eventValue.ToString(), command.Event, StringComparison.Ordinal))
                    return RemoteJson.Error(400, "invalid_event", "Unknown event");
                if (!Guid.TryParseExact(command.RoomId, "D", out _))
                    return RemoteJson.Error(400, "invalid_room", "roomId must be a UUID");
                if (!string.Equals(command.RoomId, RoomId, StringComparison.Ordinal))
                    return RemoteJson.Error(409, "room_mismatch", "Room was restarted");
                var fingerprint = command.RoomId + "\n" + command.ScenarioId + "\n" + command.Event;
                if (cache.TryGetValue(command.RequestId, out var prior))
                    return string.Equals(prior.Payload, fingerprint, StringComparison.Ordinal)
                        ? new ProtocolReply(200, prior.Ack)
                        : RemoteJson.Error(409, "request_conflict", "requestId used with different payload");
                if (!scenarios.TryGetValue(command.ScenarioId, out var scenario))
                    return RemoteJson.Error(404, "unknown_scenario", "Scenario not found");

                RoomState next = state;
                switch (eventValue)
                {
                    case ScenarioEvent.Start:
                        if (state != RoomState.Ready && state != RoomState.Finished)
                            return InvalidState();
                        next = RoomState.Running;
                        break;
                    case ScenarioEvent.Pause:
                        if (state != RoomState.Running || activeScenarioId != command.ScenarioId)
                            return InvalidState();
                        next = RoomState.Paused;
                        break;
                    case ScenarioEvent.Resume:
                        if (state != RoomState.Paused || activeScenarioId != command.ScenarioId)
                            return InvalidState();
                        next = RoomState.Running;
                        break;
                    case ScenarioEvent.Restart:
                        if ((state != RoomState.Running && state != RoomState.Paused) ||
                            activeScenarioId != command.ScenarioId)
                            return InvalidState();
                        next = RoomState.Running;
                        break;
                    case ScenarioEvent.Stop:
                        if ((state != RoomState.Running && state != RoomState.Paused) ||
                            activeScenarioId != command.ScenarioId)
                            return InvalidState();
                        next = RoomState.Finished;
                        break;
                    default:
                        if (state != RoomState.Running || activeScenarioId != command.ScenarioId)
                            return InvalidState();
                        if (!scenario.Allows(command.Event))
                            return RemoteJson.Error(400, "unsupported_event", "Event not allowed in scenario");
                        break;
                }

                state = next;
                if (eventValue == ScenarioEvent.Start) activeScenarioId = command.ScenarioId;
                acceptedCount++;
                lastEvent = command.Event;
                var ack = "{\"protocolVersion\":1,\"requestId\":" +
                    RemoteJson.Quote(command.RequestId) + ",\"roomId\":" +
                    RemoteJson.Quote(RoomId) + ",\"accepted\":true,\"state\":" +
                    RemoteJson.Quote(state.ToString()) + ",\"activeScenarioId\":" +
                    RemoteJson.Quote(activeScenarioId) + "}";
                cache.Add(command.RequestId, new CachedCommand { Payload = fingerprint, Ack = ack });
                cacheOrder.Enqueue(command.RequestId);
                if (cacheOrder.Count > CacheCapacity)
                    cache.Remove(cacheOrder.Dequeue());
                return new ProtocolReply(200, ack, true);
            }
        }

        private static ProtocolReply InvalidState()
        {
            return RemoteJson.Error(409, "invalid_state", "Command not allowed");
        }
    }

    /// <summary>Five incorrect codes per one-minute window per IP, then 429.</summary>
    public sealed class RemotePairingGate
    {
        private readonly object gate = new object();
        private readonly Dictionary<string, Queue<DateTime>> failures =
            new Dictionary<string, Queue<DateTime>>(StringComparer.Ordinal);

        public int Check(string clientIp, string submitted, string expected, DateTime utcNow)
        {
            clientIp = clientIp ?? "";
            lock (gate)
            {
                if (!failures.TryGetValue(clientIp, out var attempts))
                {
                    attempts = new Queue<DateTime>();
                    failures.Add(clientIp, attempts);
                }
                while (attempts.Count > 0 && utcNow - attempts.Peek() >= TimeSpan.FromMinutes(1))
                    attempts.Dequeue();
                if (attempts.Count >= 5) return 429;
                int diff = submitted == null || expected == null ? 1 :
                    submitted.Length ^ expected.Length;
                // Both strings are six ASCII digits in normal operation.
                for (int i = 0; i < 6; i++)
                {
                    char lhs = submitted != null && i < submitted.Length ? submitted[i] : '\0';
                    char rhs = expected != null && i < expected.Length ? expected[i] : '\0';
                    diff |= lhs ^ rhs;
                }
                if (diff == 0) return 200;
                attempts.Enqueue(utcNow);
                if (failures.Count > 512)
                {
                    var old = new List<string>();
                    foreach (var pair in failures)
                    {
                        while (pair.Value.Count > 0 &&
                               utcNow - pair.Value.Peek() >= TimeSpan.FromMinutes(1))
                            pair.Value.Dequeue();
                        if (pair.Value.Count == 0) old.Add(pair.Key);
                    }
                    foreach (var key in old) failures.Remove(key);
                }
                return 401;
            }
        }
    }
}
