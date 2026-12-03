using System;

namespace HakoOnna.Rules
{
    // Her energy and her hunts (rework 7.1; numbers settled 2026-12-02, rework 7.17). Every number is a playtest
    // placeholder that GameConfig carries.
    public sealed class HuntSettings
    {
        // The energy itself.
        public double EnergyCap = 100;
        public double HuntThreshold = 60;         // the energy she needs to come out, the first time and every time
        public double DrainPerSecond = 4;         // while she is out and not holding anyone
        public double ExecuteCost = 10;           // taken once as she grabs; nothing drains while she holds
        public double ExecuteSeconds = 6;         // from the grab to the execution: the others' time to free them
        public double EmergeSeconds = 1.5;        // climbing out of the container, which costs nothing
        public double CooldownSeconds = 30;       // back in a container: no new hunt for this long

        // Where it comes from while she hides. Sounds are scaled by Heard().
        public double TimePerSecond = .15;
        public double VoicePerSecond = .6;        // per explorer talking
        public double RunPerSecond = .15;         // per explorer running
        public double DoorEnergy = .5;            // a door opened or shut
        public double ContainerEnergy = 1;        // a container opened or shut
        public double SearchEnergy = 2;           // a search finished
        public double UnlockEnergy = 1;           // a padlock or a locked door undone
        public double SafeWrongEnergy = 10;       // a wrong code on the safe
        public double ProximityRange = 6;         // an explorer this close to her container
        public double ProximityPerSecond = .3;    // per such explorer

        // V1.3 7.3: how a sound reaches her.
        public double HearingRange = 12;
        public double WallFactor = .5;            // another room on the same floor
        public double FloorFactor = .25;          // another floor

        // After a grab that caught nobody, and after a talisman threw her back: she can do nothing for this long.
        public double WhiffSeconds = .8;
        public double StunSeconds = 1.5;

        // The kill route (rework 2.6).
        public double Health = 300;

        // How much of a sound's energy reaches her from `distance` metres away.
        public double Heard(double amount, double distance, bool sameRoom, bool sameFloor)
        {
            if (!(distance >= 0) || !(HearingRange > 0)) return 0;
            double falloff = Math.Max(0, 1 - distance / HearingRange);
            return amount * falloff * (sameRoom ? 1 : sameFloor ? WallFactor : FloorFactor);
        }
    }

    // Hidden: in a container. Emerging: climbing out (no drain, cannot grab). Hunting: out and free. Holding: she has
    // someone and cannot move. Dead: beaten down (the kill route).
    public enum HuntPhase { Hidden, Emerging, Hunting, Holding, Dead }

    public sealed partial class MatchRules
    {
        private HuntSettings hunt = new HuntSettings();
        private double energy, health = -1;
        private double? huntClock;          // the moment the energy and the hunt were last brought up to date
        private double phaseEndsAt, busyUntil, cooldownUntil;
        private int held = -1;

        public HuntSettings Hunt
        {
            get => hunt;
            set => hunt = value ?? throw new ArgumentNullException(nameof(value));
        }

        public HuntPhase Phase { get; private set; }

        // Only her own screen may ever be told this number.
        public double Energy => energy;

        public double GhostHealth => health < 0 ? hunt.Health : health;

        // The explorer she is holding (-1: nobody).
        public int Held => held;

        // The last explorer a hunt took, and how many it has taken so far: the game watches the count go up.
        public int Executions { get; private set; }
        public int LastExecuted { get; private set; } = -1;

        // Out of energy in the open: the game must put her back in a container at once (ReturnTo with force).
        public bool MustReturn => Phase == HuntPhase.Hunting && energy <= 0 && !FinalHunt;

        // Missed a grab or thrown back by a talisman: she can neither grab nor move yet.
        public bool Staggered => Phase == HuntPhase.Hunting && now < busyUntil;

        public double CooldownLeft => Phase == HuntPhase.Hidden ? Math.Max(0, cooldownUntil - now) : 0;

        public bool CanHunt => hakoOnna != null && Phase == HuntPhase.Hidden && hakoOnna.ContainerId.HasValue &&
            energy >= hunt.HuntThreshold && now >= cooldownUntil && teamWin == Ending.None &&
            sealBox < 0;   // a talisman on her container keeps her in (MatchRules.Items.cs)

        // A sound, a search, someone near: only while she hides (V1.2 2.5: nothing is gained during a hunt).
        public void GainEnergy(double amount)
        {
            if (hakoOnna == null || Phase != HuntPhase.Hidden || !(amount > 0)) return;
            energy = Math.Min(hunt.EnergyCap, energy + amount);
        }

        // She comes out of her container, by her own choice. Whoever is opening it finds it empty.
        public bool StartHunt(int playerId)
        {
            if (!CanHunt || !players.TryGetValue(playerId, out var player) || player != hakoOnna) return false;
            hakoOnna.ContainerId = null;
            Phase = HuntPhase.Emerging;
            phaseEndsAt = now + hunt.EmergeSeconds;
            busyUntil = 0;
            return true;
        }

        // She has caught someone. The fixed price is paid here; whatever she has left stays while she holds them.
        public bool Grab(int playerId, int explorerId)
        {
            if (Phase != HuntPhase.Hunting || now < busyUntil || !players.TryGetValue(playerId, out var player) ||
                player != hakoOnna || !players.TryGetValue(explorerId, out var explorer) || explorer.Role != Role.Explorer)
                return false;
            if (explorer.SearchContainerId.HasValue)
                CloseSearch(explorer, containers[explorer.SearchContainerId.Value]);
            if (!FinalHunt) energy = Math.Max(0, energy - hunt.ExecuteCost);   // the final hunt costs nothing (MatchRules.FinalHunt.cs)
            held = explorerId;
            Phase = HuntPhase.Holding;
            phaseEndsAt = now + hunt.ExecuteSeconds;
            return true;
        }

        public bool IsHeld(int explorerId) => held >= 0 && held == explorerId;

        // A grab that caught nobody.
        public void Whiff()
        {
            if (Phase == HuntPhase.Hunting && now >= busyUntil) busyUntil = now + hunt.WhiffSeconds;
        }

        // A talisman stuck on her (rework section 3): whoever she holds is free, and she is thrown back and dazed.
        // Returns the explorer freed (-1: she held nobody; the talisman still throws her back).
        public int Repel()
        {
            if (Phase != HuntPhase.Hunting && Phase != HuntPhase.Holding) return -1;
            int freed = held;
            held = -1;
            Phase = HuntPhase.Hunting;
            busyUntil = now + hunt.StunSeconds;
            return freed;
        }

        // A weapon hit her (rework 2.6): only while she is out. It never slows her and never frees the one she holds;
        // the last of her health ends the match for the team, and then whoever she holds lives.
        public bool Damage(int byExplorer, double amount)
        {
            if (hakoOnna == null || Phase == HuntPhase.Hidden || Phase == HuntPhase.Dead || !(amount > 0) ||
                !players.TryGetValue(byExplorer, out var striker) || striker.Role != Role.Explorer)
                return false;
            health = Math.Max(0, GhostHealth - amount);
            if (health > 0) return true;
            held = -1;
            Phase = HuntPhase.Dead;
            DeclareWin(Ending.Kill, byExplorer);
            return true;
        }

        // Back into a container: by her own choice (what energy is left stays), or put there when it ran out.
        // `force`: the last resort when every container is being handled; whoever is at this one is pushed off it.
        public bool ReturnTo(int playerId, int containerId, bool force = false)
        {
            // No way back during the final hunt (MatchRules.FinalHunt.cs).
            if (FinalHunt || Phase != HuntPhase.Hunting || !players.TryGetValue(playerId, out var player) || player != hakoOnna ||
                IsCorpse(containerId) || !containers.TryGetValue(containerId, out var box))   // never the yamabushi
                return false;
            if (box.SearcherId.HasValue)
            {
                if (!force) return false;
                CloseSearch(players[box.SearcherId.Value], box);
            }
            hakoOnna.ContainerId = containerId;
            Phase = HuntPhase.Hidden;
            cooldownUntil = now + hunt.CooldownSeconds;
            busyUntil = 0;
            return true;
        }

        // From AdvanceTo: the clock moved from `before` to `now`.
        private void AdvanceHunt()
        {
            if (hakoOnna == null || Phase == HuntPhase.Dead) return;
            // The first update after she arrived only starts the clock: the time before the match is not hers.
            double from = huntClock ?? now;
            huntClock = now;
            while (from < now)
            {
                switch (Phase)
                {
                    case HuntPhase.Hidden:
                        GainEnergy(hunt.TimePerSecond * (now - from));
                        from = now;
                        break;
                    case HuntPhase.Emerging:
                        if (now < phaseEndsAt) { from = now; break; }
                        from = Math.Max(from, phaseEndsAt);
                        Phase = HuntPhase.Hunting;
                        break;
                    case HuntPhase.Holding:
                        if (now < phaseEndsAt) { from = now; break; }
                        from = Math.Max(from, phaseEndsAt);
                        Execute();
                        break;
                    case HuntPhase.Hunting:
                        if (!FinalHunt) energy = Math.Max(0, energy - hunt.DrainPerSecond * (now - from));
                        from = now;
                        break;
                    default:
                        from = now;
                        break;
                }
            }
        }

        private void Execute()
        {
            int victim = held;
            held = -1;
            Phase = HuntPhase.Hunting;
            if (!players.TryGetValue(victim, out var explorer) || explorer.Role != Role.Explorer) return;
            TakeExplorer(explorer);
            LastExecuted = victim;
            Executions++;
        }

        // The one she held is gone from the match (a lost connection): she is free again.
        private void ReleaseIfHeld(int playerId)
        {
            if (held != playerId) return;
            held = -1;
            if (Phase == HuntPhase.Holding) Phase = HuntPhase.Hunting;
        }
    }
}
