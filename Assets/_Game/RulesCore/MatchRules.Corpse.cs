using System;

namespace HakoOnna.Rules
{
    // Rework 2.5: the yamabushi's body in the Genkan. It is searched like a container (the same time and energy, one
    // explorer at a time, things put back up to three), but she never hides in it and it never takes a lock. What lies
    // on him is made apart from the containers' loot and counts against nothing: 1–3 things, evenly, from the pool.
    public sealed partial class MatchRules
    {
        // Far past any container number of the house (HouseGraph.containers), so the two never meet.
        public const int CorpseId = 1 << 20;
        public const int CorpseMin = 1, CorpseMax = ContainerCapacity;

        // User 2026-11-29 (rework 7.6) and 2026-12-01 (7.9): tonic, omamori and batteries only.
        public static readonly ItemKind[] CorpsePool = { ItemKind.Tonic, ItemKind.Omamori, ItemKind.Batteries };

        public static bool IsCorpse(int containerId) => containerId == CorpseId;

        // Match start: the body and what lies on it.
        public Container AddCorpse(params ItemKind[] items) => AddContainer(CorpseId, items);

        // 1–3 things, each drawn from the pool by itself (two of a kind may lie on him). 【建议】
        public static ItemKind[] RollCorpse(Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            var items = new ItemKind[random.Next(CorpseMin, CorpseMax + 1)];
            for (int i = 0; i < items.Length; i++) items[i] = CorpsePool[random.Next(CorpsePool.Length)];
            return items;
        }
    }
}
