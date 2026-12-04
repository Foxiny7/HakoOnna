using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using HakoOnna.Rules;

namespace HakoOnna.Multiplayer
{
    // A dedicated room's answers to the room list (RoomStatus, Docs/HakoOnna_UI_Proposal.md 10.9) on its status port.
    // It answers from a thread of its own, so an answer leaves at once whatever the server's frame is doing, and the
    // time the list shows is the network's. LocalSession tells it what the room is like after every change.
    internal sealed class RoomBeacon : IDisposable
    {
        private readonly Socket socket;
        private readonly object gate = new object();
        private readonly RoomStatus.Hold hold = new RoomStatus.Hold();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private RoomStatus.Info info;
        private volatile bool closed;

        private RoomBeacon(Socket socket, string version)
        {
            this.socket = socket;
            info.Version = version;
            info.Owner = "";
            new Thread(Answer) { IsBackground = true, Name = "Hako room status" }.Start();
        }

        // Null, with an error in the log, if the port can't be had: the room still runs, only the list can't see it.
        internal static RoomBeacon Open(string address, ushort port, string version)
        {
            Socket socket = null;
            try
            {
                var at = IPAddress.Parse(address);
                socket = new Socket(at.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
                IgnoreBounces(socket);
                socket.Bind(new IPEndPoint(at, port));
                return new RoomBeacon(socket, version);
            }
            catch (Exception e) when (e is SocketException || e is FormatException)
            {
                socket?.Close();
                UnityEngine.Debug.LogError("[Hako] The room status port " + port + " could not be opened: " + e.Message);
                return null;
            }
        }

        // On Windows a packet that bounced (its receiver has gone) turns up as an error on the next receive, which would
        // stop the loop for nothing: switch that report off.
        internal static void IgnoreBounces(Socket socket)
        {
            const int SioUdpConnReset = -1744830452;
            try { socket.IOControl(SioUdpConnReset, new byte[] { 0, 0, 0, 0 }, null); }
            catch (Exception) { }   // not Windows, nothing to switch off
        }

        // What the room is like now. Someone coming in ends the hold on it.
        internal void Publish(int players, bool started, string owner)
        {
            lock (gate)
            {
                info.Players = players;
                info.Started = started;
                info.Owner = owner ?? "";
                if (players > 0) hold.Release();
            }
        }

        private void Answer()
        {
            var buffer = new byte[RoomStatus.PacketSize * 2];
            while (!closed)
            {
                EndPoint from = new IPEndPoint(socket.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
                int length;
                try { length = socket.ReceiveFrom(buffer, ref from); }
                catch (SocketException)
                {
                    if (closed) return;
                    continue;
                }
                catch (ObjectDisposedException) { return; }
                if (!RoomStatus.TryReadRequest(buffer, length, out var kind, out var token))
                    continue;
                byte[] reply;
                lock (gate)
                {
                    double now = clock.Elapsed.TotalSeconds;
                    var answer = info;
                    if (kind == RoomStatus.Kind.Claim)
                        answer.Granted = hold.TryClaim(token, now, info.Players, info.Started);
                    answer.Claimed = info.Players == 0 && hold.Active(now);
                    reply = RoomStatus.Reply(token, answer);
                }
                try { socket.SendTo(reply, from); }
                catch (SocketException) { }
                catch (ObjectDisposedException) { return; }
            }
        }

        public void Dispose()
        {
            closed = true;
            socket.Close();
        }
    }
}
