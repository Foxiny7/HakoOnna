using System.Linq;
using HakoOnna.Rules;
using NUnit.Framework;

namespace HakoOnna.Tests
{
    // Rework 2.5: the yamabushi's body holds 1–3 of tonic, omamori and batteries, which fall onto the floor the first
    // time an explorer goes through him (2026-12-03); she never hides in him.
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

        [Test]
        public void SheNeverHidesInTheBody()
        {
            Assert.IsFalse(rules.CanHideIn(Corpse));
            Assert.IsFalse(rules.TryTransfer(Ghost, Corpse));
            var fresh = new MatchRules(new RulesSettings(2, 3, 1.5), ItemKind.Gasoline);
            fresh.AddCorpse();
            Assert.Throws<System.InvalidOperationException>(() => fresh.PlaceHakoOnna(Ghost, Corpse));
        }

        // The user 2026-12-03: no search view on him; E throws what lies on him onto the floor, once.
        [Test]
        public void TheBodyIsNotSearchedButEmptiedOntoTheFloorOnce()
        {
            Assert.IsFalse(rules.BeginSearch(Explorer, Corpse), "he is no container to search");
            Assert.IsFalse(rules.CorpseSpilled);
            CollectionAssert.IsEmpty(rules.SpillCorpse(Ghost), "only a living explorer goes through him");
            Assert.IsFalse(rules.CorpseSpilled);
            CollectionAssert.AreEqual(new[] { ItemKind.Tonic, ItemKind.Batteries }, rules.SpillCorpse(Explorer));
            Assert.IsTrue(rules.CorpseSpilled);
            Assert.That(rules.ContainerItems(Corpse).All(item => !item.HasValue), "nothing is left on him");
            CollectionAssert.IsEmpty(rules.SpillCorpse(Other), "the second one finds nothing");
            Assert.AreEqual(Role.Explorer, explorer.Role, "nobody is taken at the body");
            Assert.AreEqual(0, explorer.CountOf(ItemKind.Tonic) + explorer.CountOf(ItemKind.Batteries),
                "the things go to the floor, not the bag");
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
