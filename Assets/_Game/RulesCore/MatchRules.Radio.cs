using System;
using System.Collections.Generic;

namespace HakoOnna.Rules
{
    // The walkie-talkies (rework 7.4, charge 7.9): two to a match, handed at random to two explorers at the start. Held
    // in the bag, a key sends the voice to every other living explorer whose bag holds one with charge left. Only the
    // talking spends charge; standing by and listening spend none. Flat, it neither sends nor receives.
    // Like the flashlight's, the charge is each explorer's own (MatchRules.Items.cs): a radio handed on or picked up
    // brings no charge of its own 【建议偏差】(7.9 suggests the charge stays with the radio).
    public sealed partial class MatchRules
    {
        private readonly Dictionary<int, double> radioLeft = new Dictionary<int, double>();

        // 1 full, 0 flat.
        public double RadioCharge(int playerId) =>
            items.RadioSeconds <= 0 ? 1 : (radioLeft.TryGetValue(playerId, out double left) ? left : items.RadioSeconds) / items.RadioSeconds;

        private bool RadioLive(int playerId, out Player player) =>
            Carrier(playerId, out player) && player.Has(ItemKind.Radio) && RadioCharge(playerId) > 0;

        // Every other living explorer a call from this one would reach, by player id (ascending). Empty when the
        // talker has no live radio, or nobody else carries one (rework 7.4: then the key does nothing).
        // `near`: those within radioMuteRange of the talker (the caller knows where everyone is). The user, 2026-12-03:
        // “俩个人在一定距离内禁言步话机” — two people that close hear each other and get nothing over the radio.
        public List<int> RadioListeners(int playerId, Func<int, bool> near = null)
        {
            var listeners = new List<int>();
            if (!RadioLive(playerId, out _)) return listeners;
            foreach (var pair in players)
                if (pair.Key != playerId && RadioLive(pair.Key, out _) && (near == null || !near(pair.Key))) listeners.Add(pair.Key);
            listeners.Sort();
            return listeners;
        }

        // `seconds` of speech into the radio. The charge goes down only when the call reaches someone; the listeners
        // it reaches (empty: nothing went out).
        public List<int> TalkOnRadio(int playerId, double seconds, Func<int, bool> near = null)
        {
            var listeners = RadioListeners(playerId, near);
            if (listeners.Count == 0 || items.RadioSeconds <= 0) return listeners;
            double had = radioLeft.TryGetValue(playerId, out double left) ? left : items.RadioSeconds;
            radioLeft[playerId] = Math.Max(0, had - Math.Max(0, seconds));
            return listeners;
        }

        // One battery from the bag, with the radio in hand: it is full again (rework 7.9).
        public bool SwapRadioBattery(int playerId)
        {
            if (!Holder(playerId, ItemKind.Radio, out var player) || RadioCharge(playerId) >= 1 ||
                !player.TryConsume(ItemKind.Batteries)) return false;
            radioLeft[playerId] = items.RadioSeconds;
            return true;
        }

        // Which seats start with a radio: `count` different ones drawn from those taken (all of them when there are no
        // more), in ascending order.
        public static List<int> PickRadioSeats(IReadOnlyList<int> seats, int count, Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            var pool = new List<int>();
            if (seats != null)
                foreach (int seat in seats)
                    if (!pool.Contains(seat)) pool.Add(seat);
            pool.Sort();
            var picked = new List<int>();
            while (picked.Count < count && pool.Count > 0)
            {
                int at = random.Next(pool.Count);
                picked.Add(pool[at]);
                pool.RemoveAt(at);
            }
            picked.Sort();
            return picked;
        }
    }
}
