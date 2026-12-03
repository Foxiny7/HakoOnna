using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Her energy and her hunts, as far as the session carries them (rules: MatchRules.Hunt.cs, numbers: GameConfig;
    // the hunt itself: HuntView). The server turns what the explorers do into energy: every sound is weighed by how
    // far it is from the container she hides in, and by the walls and floors between (V1.3 7.3).
    public sealed partial class LocalSession
    {
        internal HuntView Hunt { get; private set; }

        // StartSession, once the network runs (from ListenToLoot).
        private void ListenToHunt()
        {
            if (!Hunt) Hunt = gameObject.AddComponent<HuntView>();
            Hunt.Begin(this, manager);
            manager.CustomMessagingManager.RegisterNamedMessageHandler(HuntView.Message, Hunt.Receive);
        }

        // Server, as a match's rules are made (SetUpMatch): the hunt's numbers from the config.
        private void SetUpHunt()
        {
            Rules.Hunt = Config.ToHuntSettings();
            Rules.FinalHuntSpeedBonus = Config.finalHuntSpeedBonus;
        }

        // An explorer's pawn by its client (the rules' player id); null when it is gone.
        internal NetworkPlayer PawnOf(long client)
        {
            if (client < 0 || !manager || manager.SpawnManager == null) return null;
            foreach (var spawned in manager.SpawnManager.SpawnedObjectsList)
                if (spawned.OwnerClientId == (ulong)client && spawned.TryGetComponent<NetworkPlayer>(out var pawn)) return pawn;
            return null;
        }

        // Server: a sound made at `where` that would be worth `amount` right beside her.
        internal void Hear(Vector3 where, double amount)
        {
            if (!manager || !manager.IsServer || Rules == null || Rules.Phase != HuntPhase.Hidden) return;
            int? box = Rules.HakoOnnaContainer;
            if (!box.HasValue || box.Value < 0 || box.Value >= Containers.Length) return;
            var hers = Containers[box.Value].transform.position;
            int from = Routes.RoomAt(where), to = Routes.RoomOf(box.Value);
            bool sameRoom = from >= 0 && from == to;
            bool sameFloor = from >= 0 && to >= 0 ? Routes.rooms[from].floor == Routes.rooms[to].floor : Mathf.Abs(where.y - hers.y) < 2f;
            Rules.GainEnergy(Rules.Hunt.Heard(amount, Vector3.Distance(where, hers), sameRoom, sameFloor));
        }

        // Server, per explorer and fixed update: someone close to the container she hides in, walls or not.
        internal void HearNear(Vector3 where, float seconds)
        {
            if (Rules == null || Rules.Phase != HuntPhase.Hidden) return;
            int? box = Rules.HakoOnnaContainer;
            if (!box.HasValue || box.Value < 0 || box.Value >= Containers.Length) return;
            if (Vector3.Distance(where, Containers[box.Value].transform.position) <= Rules.Hunt.ProximityRange)
                Rules.GainEnergy(Rules.Hunt.ProximityPerSecond * seconds);
        }

        // Server, from Tell: a padlock or a locked door undone is heard too.
        private void HearHouseEvent(HouseEvent what, int id)
        {
            if (Rules == null) return;
            switch (what)
            {
                case HouseEvent.BoxUnlocked:
                    if (id >= 0 && id < Containers.Length) Hear(Containers[id].transform.position, Rules.Hunt.UnlockEnergy);
                    break;
                case HouseEvent.DoorUnlocked:
                    if (id >= 0 && id < Doors.Length) Hear(Doors[id].transform.position, Rules.Hunt.UnlockEnergy);
                    break;
                case HouseEvent.GateUnlocked:
                    if (Gate) Hear(Gate.Threshold, Rules.Hunt.UnlockEnergy);
                    break;
            }
        }

        // Server, while an explorer hauls at the well (rework 2.2): energy by her straight distance from the well,
        // walls and floors or not, never less than the minimum. Per second of the ten the haul takes.
        internal void HearSalvage(float seconds, float haulSeconds)
        {
            if (Rules == null || Rules.Phase != HuntPhase.Hidden || haulSeconds <= 0f) return;
            int? box = Rules.HakoOnnaContainer;
            if (!box.HasValue || box.Value < 0 || box.Value >= Containers.Length) return;
            float far = Vector3.Distance(Containers[box.Value].transform.position, WellPoint);
            float whole = Mathf.Lerp(Config.salvageEnergyMax, Config.salvageEnergyMin, Mathf.Clamp01(far / Mathf.Max(.1f, Config.salvageEnergyRange)));
            Rules.GainEnergy(whole * seconds / haulSeconds);
        }
    }
}
