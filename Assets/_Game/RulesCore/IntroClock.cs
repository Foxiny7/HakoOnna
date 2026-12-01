using System;
using System.Collections.Generic;

namespace HakoOnna.Rules
{
    // The gate intro's clock (Docs/HakoOnna_UI_Proposal.md 4 and 10.8). The server decides when the intro starts and
    // ends, and every screen plays it from those two times. It is skipped only when every player still in the match has
    // asked to skip (the user, 2026-12-01); it then ends a moment later, so each screen can go to black first.
    // Times are seconds on the server's clock (NGO ServerTime). Nothing here knows Unity.
    public sealed class IntroClock
    {
        // 【建议】 How long the intro runs: about 18 s of story (UI proposal 4.1), then the camera flies into the eyes.
        public const double Length = 20.0;
        // From the last skip to the end: each screen goes to black and comes back on the fly into the eyes.
        public const double SkipLead = 1.8;

        private readonly HashSet<ulong> votes = new HashSet<ulong>();

        public IntroClock(double start, double length = Length)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException(nameof(length));
            Start = start;
            End = start + length;
        }

        public double Start { get; }
        public double End { get; private set; }
        public bool Skipped { get; private set; }

        public bool Over(double now) => now >= End;

        public bool Voted(ulong player) => votes.Contains(player);

        // A player asks to skip. `present` = everyone still in the match, her too (they all watch it). True when the
        // vote counts (a second one from the same player, or one after the end, changes nothing).
        public bool Ask(ulong player, ICollection<ulong> present, double now)
        {
            if (Skipped || Over(now) || !present.Contains(player) || !votes.Add(player)) return false;
            Check(present, now);
            return true;
        }

        // A player left the match: their vote goes, and everyone still there may now have asked. True if anything
        // changed.
        public bool Leave(ulong player, ICollection<ulong> present, double now)
        {
            bool changed = votes.Remove(player);
            return Check(present, now) || changed;
        }

        private bool Check(ICollection<ulong> present, double now)
        {
            if (Skipped || Over(now) || present.Count == 0) return false;
            foreach (var player in present)
                if (!votes.Contains(player)) return false;
            Skipped = true;
            End = Math.Min(End, now + SkipLead);
            return true;
        }
    }
}
