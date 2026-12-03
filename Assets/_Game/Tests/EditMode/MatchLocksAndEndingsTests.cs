using HakoOnna.Rules;
using NUnit.Framework;

namespace HakoOnna.Tests
{
    // V1.4 steps 1, 3 and 4 (six places and stacking keys, three things to a container, padlocks) and how matches end
    // (rework 7.14: the gate, the three team routes, the ratings).
    public sealed class MatchLocksAndEndingsTests
    {
        private const int Ghost = 1, Explorer = 2, Other = 3, Box = 10, Spare = 20;

        private MatchRules rules;
        private MatchRules.Player explorer;

        [SetUp]
        public void SetUp()
        {
            // Search 2 s, transfer cooldown 3 s, unlock 1.5 s.
            rules = new MatchRules(new RulesSettings(2, 3, 1.5), ItemKind.Gasoline);
            rules.AddContainer(Box, ItemKind.Diary, ItemKind.Ofuda);
            rules.AddContainer(Spare);
            explorer = rules.AddExplorer(Explorer);
        }

        [Test]
        public void KeysOfAKindShareOnePlaceAndGoOneAtATime()
        {
            Assert.AreEqual(MatchRules.InventorySize, explorer.Capacity);
            Assert.AreEqual(1, explorer.Receive(ItemKind.BoxKey, 0));
            Assert.AreEqual(1, explorer.Receive(ItemKind.BoxKey, 4));
            Assert.AreEqual(2, explorer.Count(1));
            for (int slot = 2; slot < MatchRules.InventorySize; slot++)
                Assert.AreEqual(slot, explorer.Receive(ItemKind.Diary, slot));
            // The bag is full: one more of the same key still goes on its pile, anything else does not.
            Assert.AreEqual(-1, explorer.Receive(ItemKind.Diary, 0));
            Assert.AreEqual(-1, explorer.Receive(ItemKind.RoomKey, 0));
            Assert.AreEqual(1, explorer.Receive(ItemKind.BoxKey, 0));
            Assert.AreEqual(3, explorer.CountOf(ItemKind.BoxKey));
            Assert.IsTrue(explorer.TryDrop(1, out var dropped));
            Assert.AreEqual(ItemKind.BoxKey, dropped);
            Assert.AreEqual(2, explorer.Count(1));
            Assert.IsTrue(explorer.TryConsume(ItemKind.BoxKey));
            Assert.IsTrue(explorer.TryConsume(ItemKind.BoxKey));
            Assert.IsFalse(explorer.TryConsume(ItemKind.BoxKey));
            Assert.IsNull(explorer.Inventory[1]);
        }

        [Test]
        public void ABagAddsTwoPlacesAndTwoBagsAreTheMost()
        {
            Assert.AreEqual(MatchRules.Absorbed, explorer.Receive(ItemKind.Bag, 0));
            Assert.AreEqual(MatchRules.InventorySize + 2, explorer.Capacity);
            Assert.AreEqual(MatchRules.Absorbed, explorer.Receive(ItemKind.Bag, 0));
            Assert.AreEqual(MatchRules.MaxInventory, explorer.Capacity);
            Assert.AreEqual(-1, explorer.Receive(ItemKind.Bag, 0));
            Assert.AreEqual(9, explorer.Receive(ItemKind.Diary, 9));
            Assert.IsFalse(explorer.Has(ItemKind.Bag), "a bag is worn, not carried in a place");
        }

        [Test]
        public void TheHousePlanIsTheTeamsOnceTaken()
        {
            Assert.IsFalse(rules.TeamHasMap);
            Assert.AreEqual(MatchRules.Absorbed, explorer.Receive(ItemKind.Map, 0));
            Assert.IsTrue(rules.TeamHasMap);
            Assert.IsFalse(explorer.Has(ItemKind.Map));
        }

        [Test]
        public void AContainerHoldsThreeThingsEachInItsOwnPlace()
        {
            Assert.AreEqual(1, explorer.Receive(ItemKind.Tonic, 1));
            Assert.IsTrue(rules.BeginSearch(Explorer, Box));
            rules.AdvanceTo(2);
            // The flashlight goes into the one free place, and then the container is full.
            Assert.AreEqual(2, rules.ExchangeWithContainer(Explorer, Box, 0, false, -1));
            Assert.AreEqual(-1, rules.ExchangeWithContainer(Explorer, Box, 1, false, -1));
            // The one pointed at is the one taken; its place stays empty.
            Assert.AreEqual(1, rules.ExchangeWithContainer(Explorer, Box, 0, true, 1));
            Assert.AreEqual(ItemKind.Ofuda, explorer.Inventory[0]);
            CollectionAssert.AreEqual(new ItemKind?[] { ItemKind.Diary, null, ItemKind.Flashlight }, rules.ContainerItems(Box));
            Assert.AreEqual(-1, rules.ExchangeWithContainer(Explorer, Box, 3, true, 1), "nothing in that place any more");
            // Put back into a named place.
            Assert.AreEqual(1, rules.ExchangeWithContainer(Explorer, Box, 1, false, 1));
            Assert.AreEqual(ItemKind.Tonic, rules.ContainerItems(Box)[1]);
        }

        [Test]
        public void APadlockNeedsABoxKeyHeldForTheFullTime()
        {
            rules.LockContainer(Box);
            Assert.IsFalse(rules.BeginSearch(Explorer, Box), "locked: no search");
            Assert.IsFalse(rules.BeginUnlock(Explorer, Box), "no key: only a rattle");
            explorer.Receive(ItemKind.BoxKey, 1);
            explorer.Receive(ItemKind.BoxKey, 1);

            // Letting go early costs nothing.
            Assert.IsTrue(rules.BeginUnlock(Explorer, Box));
            rules.AdvanceTo(1);
            Assert.IsTrue(rules.EndSearch(Explorer, Box));
            rules.AdvanceTo(5);
            Assert.IsTrue(rules.IsLocked(Box));
            Assert.AreEqual(2, explorer.CountOf(ItemKind.BoxKey));

            Assert.IsTrue(rules.BeginUnlock(Explorer, Box));
            rules.AdvanceTo(6.4);
            Assert.IsTrue(rules.IsLocked(Box));
            rules.AdvanceTo(6.5);
            Assert.IsFalse(rules.IsLocked(Box));
            Assert.AreEqual(1, explorer.CountOf(ItemKind.BoxKey), "one key spent");
            Assert.IsFalse(rules.BeginUnlock(Explorer, Box), "it stays unlocked");
            Assert.IsTrue(rules.BeginSearch(Explorer, Box));
        }

        [Test]
        public void UnlockingOpensNothingAndSheTakesNobodyUntilTheSearch()
        {
            rules.LockContainer(Box);
            rules.PlaceHakoOnna(Ghost, Box);
            explorer.Receive(ItemKind.BoxKey, 1);
            Assert.IsTrue(rules.BeginUnlock(Explorer, Box));
            rules.AdvanceTo(1.5);
            Assert.AreEqual(Role.Explorer, explorer.Role, "unlocking is not searching");
            Assert.AreEqual(0, rules.SearchProgress(Box));
            Assert.IsTrue(rules.BeginSearch(Explorer, Box));
            rules.AdvanceTo(3.5);
            Assert.AreEqual(Role.Spectator, explorer.Role);
            Assert.AreEqual(Fate.Taken, rules.FateOf(Explorer));
        }

        [Test]
        public void ALockBeingWorkedIsBusyForEveryoneElse()
        {
            rules.LockContainer(Spare);
            var ghost = rules.PlaceHakoOnna(Ghost, Box);
            var other = rules.AddExplorer(Other);
            explorer.Receive(ItemKind.BoxKey, 1);
            other.Receive(ItemKind.BoxKey, 1);
            // She may hide in a locked container, but not while someone is at its lock.
            Assert.IsTrue(rules.CanHideIn(Spare));
            Assert.IsTrue(rules.BeginUnlock(Explorer, Spare));
            Assert.IsFalse(rules.BeginUnlock(Other, Spare), "one at a time");
            Assert.IsFalse(rules.TryTransfer(Ghost, Spare));
            rules.AdvanceTo(1.5);
            Assert.AreEqual(1, other.CountOf(ItemKind.BoxKey), "only the one who worked it paid");
            Assert.IsTrue(rules.TryTransfer(Ghost, Spare));
            Assert.AreEqual(Spare, ghost.ContainerId);
        }

        [Test]
        public void TheMatchEndsWhenNobodyIsLeftInTheHouse()
        {
            rules.PlaceHakoOnna(Ghost, Box);
            rules.AddExplorer(Other);
            Assert.AreEqual(Ending.None, rules.Ending);
            Assert.IsTrue(rules.Escape(Explorer));
            Assert.IsFalse(rules.Escape(Explorer), "only once");
            Assert.AreEqual(Role.Spectator, explorer.Role);
            Assert.AreEqual(Ending.None, rules.Ending, "one is still inside");
            Assert.IsTrue(rules.BeginSearch(Other, Box));
            rules.AdvanceTo(2);
            // One got out, one was taken: an escape, each rated on their own account.
            Assert.AreEqual(Ending.Escape, rules.Ending);
            Assert.AreEqual(Rating.B, rules.RatingOf(Explorer));
            Assert.AreEqual(Rating.D, rules.RatingOf(Other));
        }

        [Test]
        public void EveryoneTakenIsHerMatch()
        {
            rules.PlaceHakoOnna(Ghost, Box);
            Assert.IsTrue(rules.BeginSearch(Explorer, Box));
            rules.AdvanceTo(2);
            Assert.AreEqual(Ending.Taken, rules.Ending);
            Assert.AreEqual(Rating.D, rules.RatingOf(Explorer));
            Assert.IsFalse(rules.DeclareWin(Ending.Seal, Explorer), "nobody is left to win");
        }

        [Test]
        public void ATeamWinRatesTheFinisherTheLivingAndTheTaken()
        {
            rules.PlaceHakoOnna(Ghost, Box);
            rules.AddExplorer(Other);
            rules.AddExplorer(4);
            Assert.IsTrue(rules.BeginSearch(Other, Box));
            rules.AdvanceTo(2);
            Assert.IsFalse(rules.DeclareWin(Ending.Escape, Explorer), "the gate is nobody's team win");
            Assert.IsTrue(rules.DeclareWin(Ending.Seal, Explorer));
            Assert.AreEqual(Ending.Seal, rules.Ending);
            Assert.AreEqual(Rating.S, rules.RatingOf(Explorer), "stuck the second talisman");
            Assert.AreEqual(Rating.A, rules.RatingOf(4));
            Assert.AreEqual(Rating.C, rules.RatingOf(Other));
            Assert.IsFalse(rules.DeclareWin(Ending.Kill, 4), "already over");
            Assert.IsFalse(rules.Escape(4), "already over");
        }

        [Test]
        public void TheFireIsTheTeamsAndAPersonalRouteIsAlwaysAnS()
        {
            rules.AddExplorer(Other);
            rules.CompletePersonalRoute(Other);
            Assert.IsTrue(rules.DeclareWin(Ending.Burn, Explorer));
            Assert.AreEqual(Rating.A, rules.RatingOf(Explorer), "lighting the fire is not an S");
            Assert.AreEqual(Rating.S, rules.RatingOf(Other));
            Assert.IsTrue(rules.PersonalRouteDone(Other));
        }

        [Test]
        public void ALostConnectionIsNotAnEscape()
        {
            rules.AddExplorer(Other);
            rules.RemoveExplorer(Other);
            Assert.AreEqual(Fate.Left, rules.FateOf(Other));
            Assert.AreEqual(Ending.None, rules.Ending);
            Assert.IsTrue(rules.Escape(Explorer));
            rules.RemoveExplorer(Explorer);
            Assert.AreEqual(Fate.Escaped, rules.FateOf(Explorer), "the fate outlives the pawn");
            Assert.AreEqual(Ending.Escape, rules.Ending);
        }
    }
}
