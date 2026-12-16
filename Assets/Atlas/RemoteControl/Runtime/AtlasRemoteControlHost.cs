using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using Atlas.RemoteControl.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.RemoteControl.Runtime
{
    /// <summary>
    /// Optional isolated scene component; no changes to AtlasWorkspace or anatomy content.
    /// HTTP workers only enqueue commands. This component owns state changes on Unity Update.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AtlasRemoteControlHost : MonoBehaviour
    {
        [Header("Trusted classroom LAN only (HTTP, no TLS)")]
        [SerializeField] private string roomName = "Учебная станция 1";
        [Range(1024, 65535)]
        [SerializeField] private int httpPort = 8080;
        [Tooltip("Leave empty to pick a LAN adapter with IPv4 gateway. Supply local LAN IPv4 if multiple.")]
        [SerializeField] private string localIPv4Override = "";

        [Header("Serialized Canvas debug panel")]
        [SerializeField] private Text statusText;
        [SerializeField] private Text recentEventsText;
        [SerializeField] private Button rotatePairingCodeButton;

        private readonly ConcurrentQueue<PendingScenarioCommand> pending =
            new ConcurrentQueue<PendingScenarioCommand>();
        private readonly object queueGate = new object();
        private readonly ConcurrentQueue<string> networkDiagnostics =
            new ConcurrentQueue<string>();
        private int networkDiagnosticsCount;
        private bool previousRunInBackground;
        private bool changedRunInBackground;
        private readonly Queue<string> recent = new Queue<string>();
        private RemoteRoomSession room;
        private AtlasLocalHttpServer http;
        private AtlasMdnsAdvertiser mdns;
        private string pairingCode;
        private IPAddress localAddress;
        private int pendingCount;
        private volatile bool shuttingDown;
        private string startupError;
        private float refreshAt;

        public void BindDebugPanel(Text status, Text eventsText, Button rotateButton)
        {
            statusText = status;
            recentEventsText = eventsText;
            rotatePairingCodeButton = rotateButton;
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            // HTTP commands require Update() even when Unity loses keyboard focus
            // to Android Studio, a terminal, or a phone-mirroring window.
            previousRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            changedRunInBackground = true;
            if (rotatePairingCodeButton != null)
                rotatePairingCodeButton.onClick.AddListener(RotatePairingCode);
            StartService();
        }

        private void StartService()
        {
            shuttingDown = false;
            startupError = null;
            recent.Clear();
            if (room != null) return;
            try
            {
                if (httpPort < 1024 || httpPort > 65535)
                    throw new InvalidOperationException("HTTP port must be 1024-65535.");
                localAddress = LocalIPv4.Select(localIPv4Override);
                room = new RemoteRoomSession(roomName.Trim());
                pairingCode = CreatePairingCode();
                http = new AtlasLocalHttpServer(localAddress, httpPort, room,
                    () => Volatile.Read(ref pairingCode), Enqueue, ReportHttpDiagnostic);
                http.Start();
                mdns = new AtlasMdnsAdvertiser(localAddress, httpPort, room.RoomName,
                    room.RoomId);
                mdns.Start();
                Debug.Log("Medical Atlas Control: LAN HTTP + mDNS started on " +
                          localAddress + ":" + httpPort + " (code shown on local Canvas only).", this);
            }
            catch (Exception ex)
            {
                startupError = ex.GetType().Name + ": " + ex.Message;
                StopService();
                Debug.LogWarning("Medical Atlas Control not started: " + startupError, this);
            }
            RefreshPanel();
        }

        private static string CreatePairingCode()
        {
            var bytes = new byte[4];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            uint sample = BitConverter.ToUInt32(bytes, 0);
            return (sample % 1000000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        }

        public void RotatePairingCode()
        {
            if (room == null || shuttingDown) return;
            Interlocked.Exchange(ref pairingCode, CreatePairingCode());
            RefreshPanel();
            // Never print pairing code to Console or persistent logs.
        }

        private void Enqueue(PendingScenarioCommand command)
        {
            lock (queueGate)
            {
                if (shuttingDown || room == null)
                {
                    command.TryCancel();
                    command.Result.TrySetResult(RemoteJson.Error(503, "not_ready", "Room unavailable"));
                    return;
                }
                if (Interlocked.Increment(ref pendingCount) > 64)
                {
                    Interlocked.Decrement(ref pendingCount);
                    command.TryCancel();
                    command.Result.TrySetResult(RemoteJson.Error(503, "not_ready", "Command queue full"));
                    return;
                }
                pending.Enqueue(command);
            }
        }

        private void ReportHttpDiagnostic(string line)
        {
            // HTTP workers cannot call UnityEngine.Debug: queue only safe,
            // preformatted route/status/error-type diagnostics (never headers).
            networkDiagnostics.Enqueue(line);
            if (Interlocked.Increment(ref networkDiagnosticsCount) > 128 &&
                networkDiagnostics.TryDequeue(out _))
                Interlocked.Decrement(ref networkDiagnosticsCount);
        }

        private void Update()
        {
            int logged = 0;
            while (logged++ < 24 && networkDiagnostics.TryDequeue(out var line))
            {
                Interlocked.Decrement(ref networkDiagnosticsCount);
                if (line.Contains(" error=") || line.Contains(" transport=") ||
                    line.Contains(" status=401") || line.Contains(" status=503") ||
                    line.Contains(" status=429") || line.Contains(" status=400") ||
                    line.Contains(" status=409"))
                    Debug.LogWarning("[AtlasRemote] " + line, this);
                else
                    Debug.Log("[AtlasRemote] " + line, this);
            }

            int drained = 0;
            while (drained++ < 32 && pending.TryDequeue(out var command))
            {
                Interlocked.Decrement(ref pendingCount);
                if (!command.TryClaim()) continue; // timed-out request
                ProtocolReply reply;
                try
                {
                    reply = shuttingDown || room == null
                        ? RemoteJson.Error(503, "not_ready", "Room unavailable")
                        : room.Accept(command.Command);
                    if (reply.NewlyAccepted)
                    {
                        recent.Enqueue(room.AcceptedCount + ": " + command.Command.ScenarioId +
                            " / " + command.Command.Event + " / " + room.State);
                        while (recent.Count > 8) recent.Dequeue();
                    }
                }
                catch (Exception)
                {
                    reply = RemoteJson.Error(503, "not_ready", "Unity failed to handle event");
                }
                command.Result.TrySetResult(reply);
            }
            if (Time.unscaledTime >= refreshAt)
            {
                refreshAt = Time.unscaledTime + 0.25f;
                RefreshPanel();
            }
        }

        private void RefreshPanel()
        {
            if (statusText != null)
            {
                if (room == null)
                {
                    statusText.text = "Medical Atlas Control: OFFLINE\n" +
                                      (startupError ?? "Module stopped");
                }
                else
                {
                    statusText.text = "Medical Atlas Control / classroom debug\n" +
                        "Room: " + room.RoomName + "\n" +
                        "Address: " + localAddress + ":" + httpPort + "\n" +
                        "mDNS: _medicalatlas._tcp.local.\n" +
                        "Pairing code: " + pairingCode + " (DO NOT SCREENSHOT)\n" +
                        "State: " + room.State + " | Scenario: " +
                            (room.ActiveScenarioId ?? "none") + "\n" +
                        "Last event: " + (room.LastEvent ?? "none") +
                            " | Accepted commands: " + room.AcceptedCount;
                }
            }
            if (recentEventsText != null)
                recentEventsText.text = recent.Count == 0 ? "No commands received yet." :
                    string.Join("\n", recent);
        }

        private void StopService()
        {
            lock (queueGate)
            {
                shuttingDown = true;
                while (pending.TryDequeue(out var command))
                {
                    Interlocked.Decrement(ref pendingCount);
                    command.TryCancel();
                    command.Result.TrySetResult(RemoteJson.Error(503, "not_ready", "Room stopped"));
                }
            }
            try { mdns?.Stop(); } catch (Exception) { }
            mdns = null;
            try { http?.Stop(); } catch (Exception) { }
            http = null;
            room = null;
            pairingCode = null;
            localAddress = null;
            RefreshPanel();
        }

        private void OnDisable()
        {
            if (rotatePairingCodeButton != null)
                rotatePairingCodeButton.onClick.RemoveListener(RotatePairingCode);
            StopService();
            if (changedRunInBackground)
            {
                Application.runInBackground = previousRunInBackground;
                changedRunInBackground = false;
            }
        }

        private void OnApplicationQuit() { StopService(); }
    }
}
