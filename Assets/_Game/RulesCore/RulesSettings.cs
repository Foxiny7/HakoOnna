using System;

namespace HakoOnna.Rules
{
    public sealed class RulesSettings
    {
        public RulesSettings(double searchSeconds, double transferCooldownSeconds, double unlockSeconds = 1.5)
        {
            if (!(searchSeconds > 0) || double.IsInfinity(searchSeconds * 2))
                throw new ArgumentOutOfRangeException(nameof(searchSeconds));
            if (!(transferCooldownSeconds >= 0) || double.IsInfinity(transferCooldownSeconds))
                throw new ArgumentOutOfRangeException(nameof(transferCooldownSeconds));
            if (!(unlockSeconds > 0) || double.IsInfinity(unlockSeconds))
                throw new ArgumentOutOfRangeException(nameof(unlockSeconds));

            SearchSeconds = searchSeconds;
            TransferCooldownSeconds = transferCooldownSeconds;
            UnlockSeconds = unlockSeconds;
        }

        public double SearchSeconds { get; }
        public double TransferCooldownSeconds { get; }
        // V1.4 3.1: how long E is held on a locked container before the box key is spent.
        public double UnlockSeconds { get; }
    }
}
