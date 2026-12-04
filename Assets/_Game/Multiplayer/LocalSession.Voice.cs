using System.Collections.Generic;
using System.Linq;
using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The voice (VoiceChat) as far as the session carries it: who hears from where, and who starts with a walkie-talkie
    // (rework 7.4). Built on the game's own connection, so it works with rooms by address and needs nothing online
    // (the user, 2026-12-03: “还是自己做吧 因为玩家还得连外网”).
    public sealed partial class LocalSession
    {
        private int radioSeed;
        private List<int> radioSeats;

        internal VoiceChat Voice { get; private set; }

        // StartSession and the rooms, once the network runs (from ListenToLoot).
        private void ListenToVoice()
        {
            if (!Voice) Voice = gameObject.AddComponent<VoiceChat>();
            Voice.Begin(this, manager);
            var messages = manager.CustomMessagingManager;
            messages.RegisterNamedMessageHandler(VoiceChat.UpMessage, Voice.ReceiveUp);
            messages.RegisterNamedMessageHandler(VoiceChat.DownMessage, Voice.ReceiveDown);
            ListenToTeam();   // the teammate column (LocalSession.Team.cs, rework 7.11)
        }

        // Server: where a client's ears are, and how far a voice may be from them and still be sent. Her ears are in
        // the container she hides in, or on her while she is out, when they reach further (V1.3 10.1). The dead hear
        // what the teammate they watch hears (Spectator design 4.3). Those who got out of the gate are out of the voice
        // altogether: they neither talk nor hear (the user, 2026-12-03: “逃出去的人不能继续通话”), though they still
        // watch. False: this client hears nobody now.
        internal bool VoiceEar(ulong client, out Vector3 ear, out float range)
        {
            ear = default;
            range = Config.voiceRange;
            if (Rules != null && Rules.FateOf(checked((int)client)) == Fate.Escaped) return false;
            if (hiderClient == client)
            {
                if (Rules == null) return false;
                if (Rules.Phase == HuntPhase.Hidden)
                {
                    int? box = Rules.HakoOnnaContainer;
                    if (!box.HasValue || box.Value < 0 || box.Value >= Containers.Length) return false;
                    ear = Containers[box.Value].transform.position + Vector3.up * .6f;
                    return true;
                }
                if (!Hunt) return false;
                ear = Hunt.ServerPosition + Vector3.up * Config.huntEyeHeight;
                range *= Config.huntVoiceRangeScale;
                return true;
            }
            if (spectators.TryGetValue(client, out var watched))
            {
                if (!watched || !watched.IsSpawned) return false;
                ear = watched.Head;
                return true;
            }
            var pawn = PawnOf((long)client);
            if (!pawn || pawn.Taken) return false;
            ear = pawn.Head;
            return true;
        }

        // Server, as each explorer's pawn comes (NetworkPlayer.InitializeItems): does this seat start with a
        // walkie-talkie? `Radios` seats drawn from those taken, the same for the whole match.
        internal bool StartsWithRadio(int seat)
        {
            if (LootSeed == 0 || Rules == null) return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // The two-process voice check: everyone has one.
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-hakoAllRadios") >= 0) return true;
#endif
            if (radioSeats == null || radioSeed != LootSeed)
            {
                radioSeed = LootSeed;
                var seats = roomMode && lobby != null
                    ? lobby.Members.Where(member => !member.IsGhost && member.Seated).Select(member => member.Seat).ToList()
                    : Enumerable.Range(0, 3).ToList();   // the quick launches with -hakoLoot set up three explorers
                radioSeats = MatchRules.PickRadioSeats(seats, Rules.Items.Radios, new System.Random(LootSeed ^ 0x7AD10));
            }
            return radioSeats.Contains(seat);
        }
    }
}
