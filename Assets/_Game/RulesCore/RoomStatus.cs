using System;
using System.IO;
using System.Text;

namespace HakoOnna.Rules
{
    // The rooms on the game's own server (Docs/HakoOnna_UI_Proposal.md 10.9). Every room there is one dedicated server
    // (-hakoMode dedicated) and answers on its status port, its game port + StatusOffset, with what the room list shows:
    // the owner's name, how many are in, whether the match has started and the build's version. Nothing of a match
    // travels, not even who sits where.
    //
    // Two requests, both exactly PacketSize bytes: a query (what is the room like now) and a claim. The main menu's
    // 开始游戏 claims an empty room before joining it, so two players opening rooms at the same moment don't land in the
    // same one; the room is held for the claimer for ClaimSeconds. The answer is never longer than the request, so the
    // port can't be used to multiply anyone's traffic.
    public static class RoomStatus
    {
        // The rooms' game ports are the first port and the ones after it, at most MaxRooms of them, so that no status
        // port falls on a game port.
        public const int StatusOffset = 10;
        public const int MaxRooms = StatusOffset;
        public const int PacketSize = 128;
        public const double ClaimSeconds = 15;
        // Bump when the packets change.
        public const byte Format = 1;

        private const int MaxVersionLength = 40;
        private static readonly byte[] Marker = { (byte)'H', (byte)'K', (byte)'R', (byte)'S' };

        public enum Kind : byte { Query = 1, Claim = 2, Reply = 3 }

        [Flags]
        private enum Flags : byte { Started = 1, Claimed = 2, Granted = 4 }

        // What a room says about itself.
        public struct Info
        {
            public string Version;
            public string Owner;      // the owner's name as they typed it (may be empty)
            public int Players;
            public bool Started;
            public bool Claimed;      // empty, and held for someone opening it
            public bool Granted;      // the answer to a claim: held for the one who asked

            // Shown in the list: someone is in it.
            public bool Listed => Players > 0;
            // The menu's 开始游戏 may take it.
            public bool Free => Players == 0 && !Started && !Claimed;
            public bool Full => Players >= LobbyRules.Capacity;
        }

        // A query or a claim, padded to PacketSize. `token` comes back in the answer (the asker's own number).
        public static byte[] Request(Kind kind, uint token)
        {
            if (kind != Kind.Query && kind != Kind.Claim)
                throw new ArgumentException("A request is a query or a claim.", nameof(kind));
            var packet = new byte[PacketSize];
            WriteHeader(packet, kind, token);
            return packet;
        }

        // Server: false for anything that is not a whole request of this format (short packets are dropped).
        public static bool TryReadRequest(byte[] data, int length, out Kind kind, out uint token)
        {
            kind = 0;
            token = 0;
            if (data == null || length < PacketSize || length > data.Length || !ReadHeader(data, out kind, out token))
                return false;
            return kind == Kind.Query || kind == Kind.Claim;
        }

        // Server: the answer to a request with this token. A name or version too long for the packet is cut.
        public static byte[] Reply(uint token, Info info)
        {
            var owner = LobbyRules.CleanName(info.Owner);
            var version = info.Version ?? "";
            if (version.Length > MaxVersionLength) version = version.Substring(0, MaxVersionLength);
            while (true)
            {
                var packet = Write(token, info, version, owner);
                if (packet.Length <= PacketSize || owner.Length == 0)
                    return packet.Length <= PacketSize ? packet : Write(token, info, "", "");
                owner = owner.Substring(0, Math.Max(0, owner.Length - (char.IsLowSurrogate(owner[owner.Length - 1]) ? 2 : 1)));
            }
        }

        // Client: false for anything that is not an answer of this format.
        public static bool TryReadReply(byte[] data, int length, out uint token, out Info info)
        {
            info = default;
            token = 0;
            if (data == null || length > data.Length || length > PacketSize || !ReadHeader(data, out var kind, out token) ||
                kind != Kind.Reply)
                return false;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(data, HeaderBytes, length - HeaderBytes), Encoding.UTF8))
                {
                    var flags = (Flags)reader.ReadByte();
                    info.Players = reader.ReadByte();
                    info.Version = reader.ReadString();
                    info.Owner = LobbyRules.CleanName(reader.ReadString());
                    info.Started = (flags & Flags.Started) != 0;
                    info.Claimed = (flags & Flags.Claimed) != 0;
                    info.Granted = (flags & Flags.Granted) != 0;
                    return info.Players <= LobbyRules.Capacity;
                }
            }
            catch (EndOfStreamException) { return false; }
            catch (IOException) { return false; }
            catch (ArgumentException) { return false; }
        }

        private const int HeaderBytes = 10;   // marker, format, kind, token

        private static void WriteHeader(byte[] packet, Kind kind, uint token)
        {
            Buffer.BlockCopy(Marker, 0, packet, 0, Marker.Length);
            packet[4] = Format;
            packet[5] = (byte)kind;
            packet[6] = (byte)token;
            packet[7] = (byte)(token >> 8);
            packet[8] = (byte)(token >> 16);
            packet[9] = (byte)(token >> 24);
        }

        private static bool ReadHeader(byte[] data, out Kind kind, out uint token)
        {
            kind = 0;
            token = 0;
            if (data.Length < HeaderBytes || data[4] != Format)
                return false;
            for (int i = 0; i < Marker.Length; i++)
                if (data[i] != Marker[i]) return false;
            kind = (Kind)data[5];
            token = data[6] | (uint)data[7] << 8 | (uint)data[8] << 16 | (uint)data[9] << 24;
            return true;
        }

        private static byte[] Write(uint token, Info info, string version, string owner)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                var header = new byte[HeaderBytes];
                WriteHeader(header, Kind.Reply, token);
                writer.Write(header);
                var flags = (info.Started ? Flags.Started : 0) | (info.Claimed ? Flags.Claimed : 0) |
                            (info.Granted ? Flags.Granted : 0);
                writer.Write((byte)flags);
                writer.Write((byte)Math.Max(0, Math.Min(info.Players, LobbyRules.Capacity)));
                writer.Write(version);
                writer.Write(owner);
                writer.Flush();
                return stream.ToArray();
            }
        }

        // Server: an empty room held for whoever claimed it, for ClaimSeconds. Times are the server's own seconds.
        public sealed class Hold
        {
            private uint holder;
            private double until = double.NegativeInfinity;

            public bool Active(double now) => now < until;

            // True if the room is now held for `by` (also when it already was: a claim sent again renews it). Never while
            // someone is in the room or its match has started.
            public bool TryClaim(uint by, double now, int players, bool started)
            {
                if (players > 0 || started || Active(now) && holder != by)
                    return false;
                holder = by;
                until = now + ClaimSeconds;
                return true;
            }

            // Someone came in: there is nothing left to hold.
            public void Release() => until = double.NegativeInfinity;
        }
    }
}
