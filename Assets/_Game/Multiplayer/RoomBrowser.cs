using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The menu's view of the rooms on the game's own server (RoomServer, RoomStatus; UI proposal 10.9). While a page
    // needs it, every room is asked how it is twice a second; what comes back is kept with the time the answer took.
    // It also claims an empty room for the main menu's 开始游戏. Main thread only: the menu calls Tick every frame and
    // Dispose when the page goes.
    internal sealed class RoomBrowser : IDisposable
    {
        internal sealed class Room
        {
            internal int Number;              // 1 … RoomStatus.MaxRooms
            internal RoomStatus.Info Info;
            internal int Ping;                // milliseconds there and back
            internal float HeardAt = -1f;     // Time.realtimeSinceStartup of the last answer
        }

        private const float AskEvery = .5f;       // seconds between two rounds of questions
        private const float Forget = 2.5f;        // a room silent this long has gone (or is loading a fresh room)
        private const float GiveUp = 3f;          // no answer at all this long: the server can't be reached
        private const float ClaimAgain = .3f;     // a claim with no answer yet is sent again

        private readonly Room[] rooms = new Room[RoomStatus.MaxRooms];
        private readonly Dictionary<uint, (int index, long sentAt)> asked = new Dictionary<uint, (int, long)>();
        private readonly byte[] buffer = new byte[RoomStatus.PacketSize * 2];
        private readonly System.Random random = new System.Random();
        // The last answer from any room (at first: when the page opened).
        private float heardAt = Time.realtimeSinceStartup;
        private Task<IPAddress[]> lookup;
        private IPAddress server;
        private Socket socket;
        private bool failed;
        private float askedAt = float.NegativeInfinity;
        private uint claimToken;
        private int claimIndex = -1;
        private float claimSentAt;

        internal RoomBrowser()
        {
            for (int i = 0; i < rooms.Length; i++) rooms[i] = new Room { Number = i + 1 };
            var address = RoomServer.Address;
            if (IPAddress.TryParse(address, out var literal))
                server = literal;
            else
            {
                try { lookup = Dns.GetHostAddressesAsync(address); }
                catch (Exception e) when (e is ArgumentException || e is SocketException) { failed = true; }
            }
        }

        // Some room has answered since the page opened.
        internal bool HeardAny { get; private set; }

        // No room has answered for a while (not since the page opened, or not any more), the server's name can't be
        // found, or this PC can't send.
        internal bool Unreachable => failed || Time.realtimeSinceStartup - heardAt > GiveUp;

        // The rooms heard from lately, in number order.
        internal IEnumerable<Room> Rooms
        {
            get
            {
                float now = Time.realtimeSinceStartup;
                return rooms.Where(room => room.HeardAt >= 0f && now - room.HeardAt < Forget);
            }
        }

        // The answer to the last claim: true if the room is held for this player, false if not, null while waiting.
        internal bool? ClaimAnswer { get; private set; }

        // The main menu's 开始游戏: hold room `number` (empty, see RoomStatus.Info.Free) for this player while they join.
        internal void Claim(int number)
        {
            claimIndex = number - 1;
            claimToken = NewToken();
            ClaimAnswer = null;
            SendClaim();
        }

        internal void Tick()
        {
            if (failed) return;
            if (server == null)
            {
                if (lookup == null || !lookup.IsCompleted) return;
                if (lookup.Status == TaskStatus.RanToCompletion && lookup.Result.Length > 0)
                    server = lookup.Result.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? lookup.Result[0];
                lookup = null;
                if (server == null)
                {
                    failed = true;
                    return;
                }
            }
            if (socket == null && !Open()) return;
            Receive();
            float now = Time.realtimeSinceStartup;
            if (now - askedAt >= AskEvery)
            {
                askedAt = now;
                AskAll();
            }
            if (claimIndex >= 0 && ClaimAnswer == null && now - claimSentAt >= ClaimAgain) SendClaim();
        }

        private bool Open()
        {
            try
            {
                bool v6 = server.AddressFamily == AddressFamily.InterNetworkV6;
                socket = new Socket(server.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
                RoomBeacon.IgnoreBounces(socket);
                // Rooms on this PC (a test) are asked from this PC's own address only.
                var local = IPAddress.IsLoopback(server) ? v6 ? IPAddress.IPv6Loopback : IPAddress.Loopback
                    : v6 ? IPAddress.IPv6Any : IPAddress.Any;
                socket.Bind(new IPEndPoint(local, 0));
                return true;
            }
            catch (SocketException)
            {
                socket?.Close();
                socket = null;
                failed = true;
                return false;
            }
        }

        private void AskAll()
        {
            // Questions that were never answered (rooms not running) are dropped a round later.
            if (asked.Count > rooms.Length * 4) asked.Clear();
            for (int i = 0; i < rooms.Length; i++)
            {
                uint token = NewToken();
                asked[token] = (i, Stopwatch.GetTimestamp());
                Send(RoomStatus.Request(RoomStatus.Kind.Query, token), i);
            }
        }

        private void SendClaim()
        {
            if (claimIndex < 0 || socket == null) return;
            claimSentAt = Time.realtimeSinceStartup;
            Send(RoomStatus.Request(RoomStatus.Kind.Claim, claimToken), claimIndex);
        }

        private void Send(byte[] packet, int index)
        {
            try { socket.SendTo(packet, new IPEndPoint(server, RoomServer.StatusPort(index + 1))); }
            catch (SocketException) { }   // full send buffer or no network: the next round asks again
        }

        private void Receive()
        {
            while (true)
            {
                EndPoint from = new IPEndPoint(server.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
                int length;
                try
                {
                    if (socket.Available == 0) return;
                    length = socket.ReceiveFrom(buffer, ref from);
                }
                catch (SocketException) { return; }
                if (!(from is IPEndPoint end) || !end.Address.Equals(server) ||
                    !RoomStatus.TryReadReply(buffer, length, out var token, out var info))
                    continue;
                int index = end.Port - RoomServer.StatusPort(1);
                if (index < 0 || index >= rooms.Length) continue;
                var room = rooms[index];
                if (index == claimIndex && token == claimToken && ClaimAnswer == null) ClaimAnswer = info.Granted;
                if (asked.TryGetValue(token, out var question) && question.index == index)
                {
                    asked.Remove(token);
                    room.Ping = (int)((Stopwatch.GetTimestamp() - question.sentAt) * 1000 / Stopwatch.Frequency);
                }
                room.Info = info;
                room.HeardAt = heardAt = Time.realtimeSinceStartup;
                HeardAny = true;
            }
        }

        private uint NewToken()
        {
            uint token;
            do token = (uint)random.Next(1, int.MaxValue) ^ (uint)random.Next(0, 2) << 31;
            while (token == 0 || asked.ContainsKey(token));
            return token;
        }

        public void Dispose()
        {
            socket?.Close();
            socket = null;
            failed = true;
        }
    }
}
