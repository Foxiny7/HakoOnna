using HakoOnna.Rules;
using NUnit.Framework;

namespace HakoOnna.Tests
{
    public sealed class LobbyRulesTests
    {
        private const ulong Host = 0, Ann = 1, Ben = 2, Cid = 3, Dee = 4, Eve = 5, Fay = 6;

        private static LobbyRules Room() => new LobbyRules(LobbyRules.DefaultMinExplorers, true);

        [Test]
        public void TheFirstToJoinOwnsTheRoomAndTheLongestHereTakesOver()
        {
            var room = Room();
            Assert.IsNull(room.Owner);
            Assert.IsTrue(room.Join(Ann, "Ann"));
            Assert.IsTrue(room.Join(Ben, "Ben"));
            Assert.IsTrue(room.Join(Cid, "Cid"));
            Assert.IsFalse(room.Join(Ben, "Ben again"), "one place per player");
            Assert.AreEqual(Ann, room.Owner);
            Assert.IsTrue(room.Leave(Ann));
            Assert.AreEqual(Ben, room.Owner);
            Assert.IsTrue(room.Leave(Cid));
            Assert.AreEqual(Ben, room.Owner);
            Assert.IsTrue(room.Leave(Ben));
            Assert.IsNull(room.Owner);
            Assert.IsFalse(room.Leave(Ben));
        }

        [Test]
        public void TheRoomHoldsSixAndShutsOnceTheMatchStarts()
        {
            var room = new LobbyRules(0, false);
            foreach (var id in new[] { Host, Ann, Ben, Cid, Dee, Eve })
                Assert.IsTrue(room.Join(id, "p" + id));
            Assert.AreEqual(LobbyRules.JoinCheck.Full, room.CanJoin());
            Assert.IsFalse(room.Join(Fay, "Fay"));
            room.Leave(Eve);
            Assert.AreEqual(LobbyRules.JoinCheck.Ok, room.CanJoin());
            foreach (var member in room.Members)
            {
                Assert.IsTrue(room.TakeSeat(member.Id, (int)member.Id));
                Assert.IsTrue(room.SetReady(member.Id, true));
            }
            Assert.IsTrue(room.Start(Host));
            Assert.AreEqual(LobbyRules.JoinCheck.Started, room.CanJoin());
            Assert.IsFalse(room.Join(Fay, "Fay"));
            Assert.IsFalse(room.TakeSeat(Host, LobbyRules.GhostSeat), "the line-up is fixed once it starts");
            Assert.IsFalse(room.StandUp(Ann));
        }

        [Test]
        public void ASeatHoldsOnePlayerAndMovingTakesBackReady()
        {
            var room = Room();
            room.Join(Ann, "Ann");
            room.Join(Ben, "Ben");
            Assert.IsTrue(room.TakeSeat(Ann, 2));
            Assert.IsFalse(room.TakeSeat(Ben, 2), "no two players on one character");
            Assert.IsTrue(room.TakeSeat(Ben, LobbyRules.GhostSeat));
            Assert.IsTrue(room.SetReady(Ann, true));
            Assert.IsTrue(room.TakeSeat(Ann, 2), "sitting where you sit changes nothing");
            Assert.IsTrue(room.Find(Ann).Ready);
            Assert.IsTrue(room.TakeSeat(Ann, 4));
            Assert.IsFalse(room.Find(Ann).Ready);
            Assert.IsNull(room.SeatedAt(2), "moving frees the old seat");
            Assert.AreEqual(Ann, room.SeatedAt(4).Id);
            Assert.IsFalse(room.TakeSeat(Ann, LobbyRules.SeatCount));
            Assert.IsFalse(room.TakeSeat(Ann, LobbyRules.NoSeat));
            Assert.IsFalse(room.TakeSeat(Cid, 0), "only players in the room sit");
            Assert.IsTrue(room.StandUp(Ann));
            Assert.IsFalse(room.Find(Ann).Seated);
            Assert.IsFalse(room.SetReady(Ann, true), "ready needs a seat");
            Assert.IsTrue(room.Leave(Ben));
            Assert.IsNull(room.SeatedAt(LobbyRules.GhostSeat), "leaving frees the seat");
        }

        [Test]
        public void StartingNeedsHerThreeExplorersEveryoneSeatedAndTheOthersReady()
        {
            var room = Room();
            foreach (var id in new[] { Host, Ann, Ben, Cid })
                room.Join(id, "p" + id);
            Assert.AreEqual(LobbyRules.StartCheck.NotOwner, room.CanStart(Ann));
            Assert.AreEqual(LobbyRules.StartCheck.Unseated, room.CanStart(Host));
            room.TakeSeat(Host, 0);
            room.TakeSeat(Ann, 1);
            room.TakeSeat(Ben, 2);
            room.TakeSeat(Cid, 3);
            Assert.AreEqual(LobbyRules.StartCheck.NotReady, room.CanStart(Host));
            foreach (var id in new[] { Ann, Ben, Cid })
                room.SetReady(id, true);
            Assert.AreEqual(LobbyRules.StartCheck.NoGhost, room.CanStart(Host));
            room.TakeSeat(Cid, LobbyRules.GhostSeat);
            Assert.AreEqual(LobbyRules.StartCheck.NotReady, room.CanStart(Host), "Cid moved, so Cid is not ready");
            room.SetReady(Cid, true);
            Assert.AreEqual(LobbyRules.StartCheck.Ok, room.CanStart(Host));
            Assert.AreEqual(3, room.ExplorerCount);
            room.Leave(Ben);
            Assert.AreEqual(LobbyRules.StartCheck.TooFewExplorers, room.CanStart(Host));
            room.Join(Dee, "Dee");
            room.TakeSeat(Dee, 4);
            room.SetReady(Dee, true);
            Assert.IsFalse(room.Start(Ann), "only the owner starts");
            Assert.IsTrue(room.Start(Host));
            Assert.IsTrue(room.Started);
            Assert.AreEqual(LobbyRules.StartCheck.Started, room.CanStart(Host));
        }

        [Test]
        public void DevelopmentRoomsStartWithWhoeverIsSeated()
        {
            var room = new LobbyRules(0, false);
            room.Join(Host, "Host");
            Assert.AreEqual(LobbyRules.StartCheck.Unseated, room.CanStart(Host));
            room.TakeSeat(Host, LobbyRules.GhostSeat);
            Assert.IsTrue(room.Start(Host), "a room of one, for testing");
        }

        [Test]
        public void RequestsGoThroughTheSameRules()
        {
            var room = new LobbyRules(1, false);
            room.Join(Host, "Host");
            room.Join(Ann, "Ann");
            Assert.IsTrue(room.Apply(Ann, LobbyRules.Ask.Seat, 3));
            Assert.IsFalse(room.Apply(Host, LobbyRules.Ask.Seat, 3));
            Assert.IsTrue(room.Apply(Host, LobbyRules.Ask.Seat, 0));
            Assert.IsFalse(room.Apply(Host, LobbyRules.Ask.Start, 0), "Ann is not ready");
            Assert.IsTrue(room.Apply(Ann, LobbyRules.Ask.Ready, 1));
            Assert.IsFalse(room.Apply(Ann, LobbyRules.Ask.Start, 0));
            Assert.IsTrue(room.Apply(Ann, LobbyRules.Ask.Stand, 0));
            Assert.IsFalse(room.Find(Ann).Ready);
            Assert.IsFalse(room.Apply(Ann, (LobbyRules.Ask)99, 0));
            Assert.IsTrue(room.Apply(Ann, LobbyRules.Ask.Seat, 1));
            Assert.IsTrue(room.Apply(Ann, LobbyRules.Ask.Ready, 1));
            Assert.IsTrue(room.Apply(Host, LobbyRules.Ask.Start, 0));
        }

        [Test]
        public void ClientsGetAnExactCopy()
        {
            var room = Room();
            room.Join(Ann, "Ann");
            room.Join(Ben, "小野");
            room.Join(Cid, "");
            room.TakeSeat(Ann, LobbyRules.GhostSeat);
            room.TakeSeat(Ben, 1);
            room.SetReady(Ben, true);
            room.Leave(Ann);
            var copy = LobbyRules.Read(room.Write());
            Assert.IsNotNull(copy);
            Assert.AreEqual(room.Owner, copy.Owner);
            Assert.AreEqual(room.Started, copy.Started);
            Assert.AreEqual(room.MinExplorers, copy.MinExplorers);
            Assert.AreEqual(room.NeedsGhost, copy.NeedsGhost);
            Assert.AreEqual(room.Members.Count, copy.Members.Count);
            for (int i = 0; i < room.Members.Count; i++)
            {
                Assert.AreEqual(room.Members[i].Id, copy.Members[i].Id);
                Assert.AreEqual(room.Members[i].Name, copy.Members[i].Name);
                Assert.AreEqual(room.Members[i].Seat, copy.Members[i].Seat);
                Assert.AreEqual(room.Members[i].Ready, copy.Members[i].Ready);
            }
            Assert.IsNull(LobbyRules.Read(null));
            Assert.IsNull(LobbyRules.Read(new byte[] { 1, 2 }));
            Assert.IsNull(LobbyRules.Read(new byte[] { 9, 3, 1, 0, 0 }));
        }

        [Test]
        public void TheJoinRequestCarriesTheBuildAndTheNameAndIsToldApartFromTheTestByte()
        {
            Assert.IsTrue(LobbyRules.TryReadJoin(LobbyRules.JoinPayload("0.1.0", "  由香 "), out var version, out var name));
            Assert.AreEqual("0.1.0", version);
            Assert.AreEqual("由香", name);
            Assert.IsFalse(LobbyRules.TryReadJoin(new byte[] { 1 }, out _, out _), "the -hakoMode launches send one byte");
            Assert.IsFalse(LobbyRules.TryReadJoin(new byte[] { 0 }, out _, out _));
            Assert.IsFalse(LobbyRules.TryReadJoin(null, out _, out _));
            var older = LobbyRules.JoinPayload("0.1.0", "Ann");
            older[2] = LobbyRules.ProtocolVersion + 1;
            Assert.IsFalse(LobbyRules.TryReadJoin(older, out _, out _));
            var cut = LobbyRules.JoinPayload("0.1.0", "Ann");
            System.Array.Resize(ref cut, 5);
            Assert.IsFalse(LobbyRules.TryReadJoin(cut, out _, out _));
        }

        [Test]
        public void AddressesTakeAnOptionalPort()
        {
            Assert.IsTrue(LobbyRules.TryParseAddress(" 192.168.1.5 ", 7777, out var host, out var port));
            Assert.AreEqual(("192.168.1.5", (ushort)7777), (host, port));
            Assert.IsTrue(LobbyRules.TryParseAddress("hako.example.com:9000", 7777, out host, out port));
            Assert.AreEqual(("hako.example.com", (ushort)9000), (host, port));
            Assert.IsTrue(LobbyRules.TryParseAddress("[::1]:7000", 7777, out host, out port));
            Assert.AreEqual(("::1", (ushort)7000), (host, port));
            Assert.IsTrue(LobbyRules.TryParseAddress("[fe80::1]", 7777, out host, out port));
            Assert.AreEqual(("fe80::1", (ushort)7777), (host, port));
            Assert.IsTrue(LobbyRules.TryParseAddress("fe80::1", 7777, out host, out port), "IPv6 without brackets keeps the default port");
            Assert.AreEqual(("fe80::1", (ushort)7777), (host, port));
            foreach (var bad in new[] { "", "   ", null, ":7777", "host:", "host:0", "host:65536", "host:77a", "a b", "[::1", "[]:1", "[::1]7777", "http://x" })
                Assert.IsFalse(LobbyRules.TryParseAddress(bad, 7777, out _, out _), bad ?? "null");
            Assert.IsTrue(LobbyRules.TryParsePort("65535", out port));
            Assert.AreEqual(65535, port);
            Assert.IsFalse(LobbyRules.TryParsePort("-1", out _));
            Assert.IsFalse(LobbyRules.TryParsePort("+80", out _));
        }

        [Test]
        public void NamesAreOneShortLine()
        {
            Assert.AreEqual("", LobbyRules.CleanName(null));
            Assert.AreEqual("", LobbyRules.CleanName(" \t\n "));
            Assert.AreEqual("Kenta Ono", LobbyRules.CleanName(" Kenta\t\tOno\n"));
            Assert.AreEqual(LobbyRules.MaxNameLength, LobbyRules.CleanName(new string('a', 40)).Length);
            // A character outside the BMP straddling the limit is dropped whole, not cut in half.
            var name = new string('a', LobbyRules.MaxNameLength - 1) + "\U0001F47B";
            Assert.AreEqual(new string('a', LobbyRules.MaxNameLength - 1), LobbyRules.CleanName(name));
        }
    }
}
