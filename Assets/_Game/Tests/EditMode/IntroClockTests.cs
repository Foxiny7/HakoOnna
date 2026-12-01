using HakoOnna.Rules;
using NUnit.Framework;

namespace HakoOnna.Tests
{
    public sealed class IntroClockTests
    {
        [Test]
        public void RunsItsLengthFromTheStart()
        {
            var clock = new IntroClock(10);
            Assert.AreEqual(10 + IntroClock.Length, clock.End);
            Assert.IsFalse(clock.Over(clock.End - .01));
            Assert.IsTrue(clock.Over(clock.End));
            Assert.IsFalse(clock.Skipped);
        }

        [Test]
        public void SkipsOnlyWhenEveryoneAsked()
        {
            var present = new[] { 1ul, 2ul, 3ul };
            var clock = new IntroClock(0);
            Assert.IsTrue(clock.Ask(1, present, 2));
            Assert.IsTrue(clock.Ask(2, present, 3));
            Assert.IsFalse(clock.Skipped);
            Assert.AreEqual(IntroClock.Length, clock.End);
            Assert.IsTrue(clock.Ask(3, present, 4));
            Assert.IsTrue(clock.Skipped);
            Assert.AreEqual(4 + IntroClock.SkipLead, clock.End);
        }

        [Test]
        public void OneVoteEachAndOnlyFromThoseInTheMatch()
        {
            var present = new[] { 1ul, 2ul };
            var clock = new IntroClock(0);
            Assert.IsTrue(clock.Ask(1, present, 1));
            Assert.IsFalse(clock.Ask(1, present, 2));
            Assert.IsFalse(clock.Ask(7, present, 2));
            Assert.IsFalse(clock.Voted(7));
            Assert.IsFalse(clock.Skipped);
        }

        [Test]
        public void ALoneVoterSkipsAtOnce()
        {
            var clock = new IntroClock(0);
            Assert.IsTrue(clock.Ask(5, new[] { 5ul }, 6));
            Assert.IsTrue(clock.Skipped);
            Assert.AreEqual(6 + IntroClock.SkipLead, clock.End);
        }

        [Test]
        public void SomeoneLeavingCanCompleteTheSkip()
        {
            var clock = new IntroClock(0);
            Assert.IsTrue(clock.Ask(1, new[] { 1ul, 2ul }, 3));
            Assert.IsFalse(clock.Skipped);
            Assert.IsTrue(clock.Leave(2, new[] { 1ul }, 5));
            Assert.IsTrue(clock.Skipped);
            Assert.AreEqual(5 + IntroClock.SkipLead, clock.End);
        }

        [Test]
        public void ALeaversVoteGoesWithThem()
        {
            var clock = new IntroClock(0);
            Assert.IsTrue(clock.Ask(1, new[] { 1ul, 2ul, 3ul }, 3));
            Assert.IsTrue(clock.Leave(1, new[] { 2ul, 3ul }, 4));
            Assert.IsFalse(clock.Voted(1));
            Assert.IsFalse(clock.Skipped);
            Assert.IsFalse(clock.Leave(9, new[] { 2ul, 3ul }, 4));
        }

        [Test]
        public void NobodyLeftSkipsNothing()
        {
            var clock = new IntroClock(0);
            Assert.IsFalse(clock.Leave(1, new ulong[0], 4));
            Assert.IsFalse(clock.Skipped);
            Assert.AreEqual(IntroClock.Length, clock.End);
        }

        [Test]
        public void ASkipNeverEndsItLater()
        {
            var clock = new IntroClock(0);
            Assert.IsTrue(clock.Ask(1, new[] { 1ul }, IntroClock.Length - .5));
            Assert.IsTrue(clock.Skipped);
            Assert.AreEqual(IntroClock.Length, clock.End);
        }

        [Test]
        public void NothingCountsOnceItIsOver()
        {
            var clock = new IntroClock(0);
            Assert.IsFalse(clock.Ask(1, new[] { 1ul }, IntroClock.Length + 1));
            Assert.IsFalse(clock.Skipped);
            Assert.IsFalse(clock.Voted(1));
        }
    }
}
