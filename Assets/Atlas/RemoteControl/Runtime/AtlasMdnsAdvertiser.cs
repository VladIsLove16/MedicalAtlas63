using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Atlas.RemoteControl.Runtime
{
    /// <summary>
    /// Small dependency-free IPv4 DNS-SD/mDNS responder for the demo LAN.
    /// Announces PTR(_medicalatlas._tcp.local), SRV, TXT, A and service enumeration.
    /// Not a production-quality multi-interface Bonjour replacement.
    /// </summary>
    internal sealed class AtlasMdnsAdvertiser : IDisposable
    {
        private const string ServiceType = "_medicalatlas._tcp.local.";
        private const string ServiceEnumeration = "_services._dns-sd._udp.local.";
        private static readonly IPAddress Multicast = IPAddress.Parse("224.0.0.251");
        private readonly IPEndPoint multicastEndpoint = new IPEndPoint(Multicast, 5353);
        private readonly IPAddress localAddress;
        private readonly int port;
        private readonly string instanceName;
        private readonly string hostName;
        private UdpClient socket;
        private Thread thread;
        private volatile bool running;

        public AtlasMdnsAdvertiser(IPAddress ipv4, int port, string roomName, string roomId)
        {
            if (ipv4 == null || ipv4.AddressFamily != AddressFamily.InterNetwork ||
                IPAddress.IsLoopback(ipv4)) throw new ArgumentException("LAN IPv4 required");
            // A DNS label must not exceed 63 *UTF-8 bytes*.
            string label = (roomName ?? "").Trim();
            if (label.Contains(".") || Encoding.UTF8.GetByteCount(label) == 0 ||
                Encoding.UTF8.GetByteCount(label) > 63)
                throw new ArgumentException(
                    "Room name must be one UTF-8 DNS label (1-63 bytes, without dots)");
            localAddress = ipv4;
            this.port = port;
            instanceName = label + "." + ServiceType;
            hostName = "medicalatlas-" + roomId.Substring(0, 8) + ".local.";
        }

        public void Start()
        {
            socket = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                socket.Client.SetSocketOption(SocketOptionLevel.Socket,
                    SocketOptionName.ReuseAddress, true);
                socket.Client.Bind(new IPEndPoint(IPAddress.Any, 5353));
                socket.JoinMulticastGroup(Multicast, localAddress);
                socket.Client.SetSocketOption(SocketOptionLevel.IP,
                    SocketOptionName.MulticastInterface, localAddress.GetAddressBytes());
                socket.MulticastLoopback = true;
                socket.Client.ReceiveTimeout = 1000;
                running = true;
                Send(BuildResponse(120), multicastEndpoint);
                thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "Atlas mDNS" };
                thread.Start();
            }
            catch
            {
                Stop();
                throw;
            }
        }

        private void ReceiveLoop()
        {
            DateTime nextAnnounce = DateTime.UtcNow.AddMinutes(1);
            try
            {
                Thread.Sleep(250);
                if (running) Send(BuildResponse(120), multicastEndpoint);
            }
            catch (Exception) { /* Network may vanish after initial successful registration. */ }

            while (running)
            {
                try
                {
                    // Refresh cached DNS-SD records before the 120-second TTL expires.
                    if (DateTime.UtcNow >= nextAnnounce)
                    {
                        Send(BuildResponse(120), multicastEndpoint);
                        nextAnnounce = DateTime.UtcNow.AddMinutes(1);
                    }
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    var data = socket.Receive(ref remote);
                    if (!IsRelevantQuestion(data, out bool unicast)) continue;
                    if (!running) break;
                    Send(BuildResponse(120), unicast ? remote : multicastEndpoint);
                }
                catch (SocketException) { if (!running) break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception) { if (!running) break; }
            }
        }

        private void Send(byte[] packet, IPEndPoint remote)
        {
            socket.Send(packet, packet.Length, remote);
        }

        private bool IsRelevantQuestion(byte[] data, out bool wantsUnicast)
        {
            wantsUnicast = false;
            if (data == null || data.Length < 12 ||
                (Read16(data, 2) & 0x8000) != 0) return false;
            int questions = Read16(data, 4), p = 12;
            if (questions > 32) return false;
            bool relevant = false;
            for (int i = 0; i < questions; i++)
            {
                string name = ReadName(data, ref p, 0);
                if (p + 4 > data.Length) return false;
                int type = Read16(data, p), qclass = Read16(data, p + 2);
                p += 4;
                bool match = string.Equals(name, ServiceType, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, ServiceEnumeration, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, instanceName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, hostName, StringComparison.OrdinalIgnoreCase);
                if (match && (type == 12 || type == 33 || type == 16 ||
                              type == 1 || type == 255))
                {
                    relevant = true;
                    if ((qclass & 0x8000) != 0) wantsUnicast = true;
                }
            }
            return relevant;
        }

        private static string ReadName(byte[] data, ref int position, int depth)
        {
            if (depth > 8) throw new InvalidDataException("DNS compression loop");
            var labels = new List<string>();
            while (true)
            {
                if (position >= data.Length) throw new InvalidDataException("Short DNS name");
                int length = data[position++];
                if (length == 0) break;
                if ((length & 0xC0) == 0xC0)
                {
                    if (position >= data.Length) throw new InvalidDataException("Short DNS pointer");
                    int target = ((length & 0x3F) << 8) | data[position++];
                    var redirect = target;
                    labels.Add(ReadName(data, ref redirect, depth + 1).TrimEnd('.'));
                    break;
                }
                if ((length & 0xC0) != 0 || position + length > data.Length)
                    throw new InvalidDataException("Invalid DNS label");
                labels.Add(Encoding.UTF8.GetString(data, position, length));
                position += length;
            }
            return string.Join(".", labels) + ".";
        }

        private static int Read16(byte[] b, int offset)
        {
            return (b[offset] << 8) | b[offset + 1];
        }

        private sealed class DnsWriter
        {
            private readonly MemoryStream stream = new MemoryStream();
            public void U16(int n) { stream.WriteByte((byte)(n >> 8)); stream.WriteByte((byte)n); }
            public void U32(int n) { U16((int)((uint)n >> 16)); U16(n); }
            public void Bytes(byte[] data) { stream.Write(data, 0, data.Length); }
            public void Name(string fullName)
            {
                foreach (string part in fullName.TrimEnd('.').Split('.'))
                {
                    byte[] data = Encoding.UTF8.GetBytes(part);
                    if (data.Length > 63) throw new InvalidDataException("DNS label >63 bytes");
                    stream.WriteByte((byte)data.Length);
                    Bytes(data);
                }
                stream.WriteByte(0);
            }
            public byte[] Result() { return stream.ToArray(); }
        }

        private static byte[] Ptr(string target)
        {
            var data = new DnsWriter(); data.Name(target); return data.Result();
        }

        private byte[] Srv()
        {
            var data = new DnsWriter();
            data.U16(0); data.U16(0); data.U16(port); data.Name(hostName);
            return data.Result();
        }

        private static byte[] Txt()
        {
            var data = new List<byte>();
            foreach (var value in new[] { "txtvers=1", "protocolVersion=1" })
            {
                byte[] encoded = Encoding.UTF8.GetBytes(value);
                data.Add((byte)encoded.Length);
                data.AddRange(encoded);
            }
            return data.ToArray();
        }

        private static void Record(DnsWriter writer, string name, int type,
            bool cacheFlush, int ttl, byte[] payload)
        {
            writer.Name(name);
            writer.U16(type);
            writer.U16(cacheFlush ? 0x8001 : 1);
            writer.U32(ttl);
            writer.U16(payload.Length);
            writer.Bytes(payload);
        }

        private byte[] BuildResponse(int ttl)
        {
            var writer = new DnsWriter();
            writer.U16(0);        // mDNS transaction ID
            writer.U16(0x8400);   // response, authoritative
            writer.U16(0);        // questions
            writer.U16(5);        // answers
            writer.U16(0); writer.U16(0); // authority and additional
            Record(writer, ServiceEnumeration, 12, false, ttl, Ptr(ServiceType));
            Record(writer, ServiceType, 12, false, ttl, Ptr(instanceName));
            Record(writer, instanceName, 33, true, ttl, Srv());
            Record(writer, instanceName, 16, true, ttl, Txt());
            Record(writer, hostName, 1, true, ttl, localAddress.GetAddressBytes());
            return writer.Result();
        }

        public void Stop()
        {
            if (running)
            {
                try { Send(BuildResponse(0), multicastEndpoint); } catch (Exception) { }
            }
            running = false;
            try { socket?.Close(); } catch (Exception) { }
            socket = null;
            // Do not wait for a background thread from Unity OnDisable.
        }

        public void Dispose() { Stop(); }
    }
}
