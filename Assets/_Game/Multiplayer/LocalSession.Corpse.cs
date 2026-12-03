using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Rework 2.5: the yamabushi's body in the Genkan, set in by the art's scene patch 2c
    // (HouseBlockoutGenerator.Yamabushi.cs). Its search runs as a container's under MatchRules.CorpseId
    // (NetworkPlayer.Corpse.cs); this only finds the parts of the model the search needs.
    public sealed partial class LocalSession
    {
        internal const string CorpseName = "Yamabushi_Corpse";

        internal sealed class YamabushiCorpse
        {
            public Transform Root;
            public Collider Collider;      // the body only: the legs and the trunk block the way, the staff does not
            public Transform Stand;        // where the searcher stands, its forward away from him (like InteractPoint)
            public Transform[] Places;     // Slot_0–2: on the right thigh, on the floor by the left knee and by the right hand
            public Transform Focus;        // the middle of the three, where the view settles once he is open
        }

        private YamabushiCorpse corpse;
        private bool corpseLooked;

        // Null in a house without him (an old scene, or the quick tests' rooms).
        internal YamabushiCorpse Corpse
        {
            get
            {
                if (corpseLooked) return corpse;
                corpseLooked = true;
                var root = GameObject.Find(CorpseName);
                if (!root) return null;
                var collider = root.transform.Find("Collider")?.GetComponent<Collider>();
                var stand = root.transform.Find("InteractPoint");
                var places = new Transform[MatchRules.ContainerCapacity];
                foreach (var part in root.GetComponentsInChildren<Transform>(true))
                    for (int i = 0; i < places.Length; i++)
                        if (part.name == "Slot_" + i) places[i] = part;
                if (!collider || !stand || System.Array.IndexOf(places, null) >= 0)
                {
                    Debug.LogError("[HakoOnna] The yamabushi's body lacks its Collider, InteractPoint or Slot_0–2; it cannot be searched.");
                    return null;
                }
                var focus = new GameObject("SearchFocus").transform;
                focus.SetParent(root.transform, false);
                focus.position = (places[0].position + places[1].position + places[2].position) / 3f;
                corpse = new YamabushiCorpse { Root = root.transform, Collider = collider, Stand = stand, Places = places, Focus = focus };
                return corpse;
            }
        }

        // Server, match start, after the containers: what lies on him, from the match's own seed (none in the quick
        // tests, which place nothing).
        private void PlaceCorpse()
        {
            Rules.AddCorpse(LootSeed == 0 ? System.Array.Empty<ItemKind>() : MatchRules.RollCorpse(new System.Random(LootSeed ^ 0x5A3B1)));
        }
    }
}
