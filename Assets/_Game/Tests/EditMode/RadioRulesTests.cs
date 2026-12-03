using System;
using HakoOnna.Rules;
using NUnit.Framework;

namespace HakoOnna.Tests
{
    // The walkie-talkies (MatchRules.Radio.cs): rework 7.4 and its charge, 7.9.
    public sealed class RadioRulesTests
    {
        private const int Ghost = 1, Explorer = 2, Other = 3, Third = 4, Box = 0;

        private MatchRules rules;
        private MatchRules.Player explorer, other, third;

        [SetUp]
        public void SetUp()
        {
            rules = new MatchRules(new RulesSettings(2, 3, 1.5), ItemKind.Gasoline);
            rules.AddContainer(Box);
            explorer = rules.AddExplorer(Explorer);
            other = rules.AddExplorer(Other);
            third = rules.AddExplorer(Third);
            rules.PlaceHakoOnna(Ghost, Box);
            rules.AdvanceTo(0);
        }

        private static void Give(MatchRules.Player player, ItemKind kind) =>
            Assert.GreaterOrEqual(player.Receive(kind, 1), 0, kind.ToString());

        [Test]
        public void WithoutASecondRadioNothingGoesOut()
        {
            Give(explorer, ItemKind.Radio);
            Assert.IsEmpty(rules.TalkOnRadio(Explorer, 10));
            Assert.AreEqual(1, rules.RadioCharge(Explorer), 1e-9, "a call that reaches nobody spends nothing");
            Assert.IsEmpty(rules.TalkOnRadio(Other, 10), "no radio, no call");
        }

        [Test]
        public void TalkingSpendsTheChargeAndListeningDoesNot()
        {
            Give(explorer, ItemKind.Radio);
            Give(other, ItemKind.Radio);
            CollectionAssert.AreEqual(new[] { Other }, rules.TalkOnRadio(Explorer, 90));
            Assert.AreEqual(.5, rules.RadioCharge(Explorer), 1e-9, "three minutes of talking on a full battery");
            Assert.AreEqual(1, rules.RadioCharge(Other), 1e-9);
            Assert.AreEqual(1, rules.RadioCharge(Third), 1e-9, "each explorer's own");
        }

        [Test]
        public void AFlatRadioNeitherSendsNorReceives()
        {
            Give(explorer, ItemKind.Radio);
            Give(other, ItemKind.Radio);
            rules.TalkOnRadio(Explorer, 500);
            Assert.AreEqual(0, rules.RadioCharge(Explorer), 1e-9);
            Assert.IsEmpty(rules.TalkOnRadio(Explorer, 1), "flat: it cannot send");
            Assert.IsEmpty(rules.TalkOnRadio(Other, 1), "and nothing reaches it");
            Assert.AreEqual(1, rules.RadioCharge(Other), 1e-9);
        }

        [Test]
        public void ABatteryFillsTheRadio()
        {
            Give(explorer, ItemKind.Radio);
            Give(other, ItemKind.Radio);
            Assert.IsFalse(rules.SwapRadioBattery(Explorer), "full already");
            rules.TalkOnRadio(Explorer, 120);
            Assert.IsFalse(rules.SwapRadioBattery(Explorer), "no battery");
            Give(explorer, ItemKind.Batteries);
            Assert.IsTrue(rules.SwapRadioBattery(Explorer));
            Assert.AreEqual(1, rules.RadioCharge(Explorer), 1e-9);
            Assert.IsFalse(explorer.Has(ItemKind.Batteries), "the battery is used up");
            Assert.IsFalse(rules.SwapRadioBattery(Other), "a radio with charge left wants none");
        }

        [Test]
        public void EveryChargedRadioHearsTheCall()
        {
            Give(explorer, ItemKind.Radio);
            Give(other, ItemKind.Radio);
            Give(third, ItemKind.Radio);
            CollectionAssert.AreEqual(new[] { Explorer, Third }, rules.RadioListeners(Other));
        }

        [Test]
        public void NobodyCloseByGetsTheCall()
        {
            Give(explorer, ItemKind.Radio);
            Give(other, ItemKind.Radio);
            Give(third, ItemKind.Radio);
            CollectionAssert.AreEqual(new[] { Third }, rules.TalkOnRadio(Explorer, 18, id => id == Other), "the one close by is left out");
            Assert.AreEqual(.9, rules.RadioCharge(Explorer), 1e-9);
            Assert.IsEmpty(rules.TalkOnRadio(Explorer, 18, id => true), "everyone close by: nothing goes out");
            Assert.AreEqual(.9, rules.RadioCharge(Explorer), 1e-9, "and nothing is spent");
        }

        [Test]
        public void TwoDifferentSeatsStartWithARadio()
        {
            var seats = new[] { 0, 2, 3, 4 };
            for (int seed = 0; seed < 50; seed++)
            {
                var picked = MatchRules.PickRadioSeats(seats, 2, new Random(seed));
                Assert.AreEqual(2, picked.Count);
                Assert.AreNotEqual(picked[0], picked[1]);
                CollectionAssert.IsSubsetOf(picked, seats);
                CollectionAssert.AreEqual(picked, MatchRules.PickRadioSeats(seats, 2, new Random(seed)), "the same for the whole match");
            }
            CollectionAssert.AreEqual(new[] { 3 }, MatchRules.PickRadioSeats(new[] { 3 }, 2, new Random(1)), "alone: the one seat");
            Assert.IsEmpty(MatchRules.PickRadioSeats(Array.Empty<int>(), 2, new Random(1)));
        }
    }
}
