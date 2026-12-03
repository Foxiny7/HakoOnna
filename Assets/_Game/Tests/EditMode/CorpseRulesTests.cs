using System.Linq;
using HakoOnna.Rules;
using NUnit.Framework;

namespace HakoOnna.Tests
{
    // Rework 2.5: the yamabushi's body is searched like a container, but she never hides in it and it holds 1–3 of
    // tonic, omamori and batteries.
    public sealed class CorpseRulesTests
    {
        private const int Ghost = 1, Explorer = 2, Other = 3, Box = 10;
        private const int Corpse = MatchRules.CorpseId;

        private MatchRules rules;
        private MatchRules.Player explorer;
        private double now;

        [SetUp]
        public void SetUp()
        {
            rules = new MatchRules(new RulesSettings(2, 3, 1.5), ItemKind.Gasoline);
            rules.AddContainer(Box);
            rules.AddCorpse(ItemKind.Tonic, ItemKind.Batteries);
            explorer = rules.AddExplorer(Explorer);
            rules.AddExplorer(Other);
            rules.PlaceHakoOnna(Ghost, Box);
            now = 1000;
            rules.AdvanceTo(now);
        }

        private void Wait(double seconds)
        {
            now += seconds;
            rules.AdvanceTo(now);
        }

        [Test]
        public void SheNeverHidesInTheBody()
        {
            Assert.IsFalse(rules.CanHideIn(Corpse));
            Assert.IsFalse(rules.TryTransfer(Ghost, Corpse));
            var fresh = new MatchRules(new RulesSettings(2, 3, 1.5), ItemKind.Gasoline);
            fresh.AddCorpse();
            Assert.Throws<System.InvalidOperationException>(() => fresh.PlaceHakoOnna(Ghost, Corpse));
        }

        [Test]
        public void TheBodyIsSearchedLikeAContainer()
        {
            Assert.IsTrue(rules.BeginSearch(Explorer, Corpse));
            Assert.IsFalse(rules.BeginSearch(Other, Corpse), "one explorer at a time");
            Wait(2);
            Assert.AreEqual(1, rules.SearchProgress(Corpse));
            Assert.AreEqual(Role.Explorer, explorer.Role, "nobody is taken at the body");
            int place = rules.ExchangeWithContainer(Explorer, Corpse, 1, true, -1);
            Assert.AreEqual(0, place);
            Assert.AreEqual(ItemKind.Tonic, explorer.Inventory[1]);
            Assert.AreEqual(ItemKind.Batteries, rules.ContainerItems(Corpse)[1]);
            Assert.AreEqual(0, rules.ExchangeWithContainer(Explorer, Corpse, 1, false, -1), "things go back onto him");
            Assert.IsTrue(rules.EndSearch(Explorer, Corpse));
            Assert.IsTrue(rules.BeginSearch(Other, Corpse));
        }

        [Test]
        public void TheBodyHoldsOneToThreeOfThePool()
        {
            var random = new System.Random(7);
            var counts = new int[MatchRules.CorpseMax + 1];
            for (int i = 0; i < 3000; i++)
            {
                var items = MatchRules.RollCorpse(random);
                Assert.That(items.Length, Is.InRange(MatchRules.CorpseMin, MatchRules.CorpseMax));
                Assert.That(items.All(kind => MatchRules.CorpsePool.Contains(kind)));
                counts[items.Length]++;
            }
            for (int n = MatchRules.CorpseMin; n <= MatchRules.CorpseMax; n++)
                Assert.That(counts[n], Is.InRange(850, 1150), "evenly 1–3");
            CollectionAssert.AreEquivalent(new[] { ItemKind.Tonic, ItemKind.Omamori, ItemKind.Batteries }, MatchRules.CorpsePool);
        }
    }
}
