using HakoOnna.Rules;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HakoOnna
{
    [CreateAssetMenu(menuName = "Hako Onna/Game Config", fileName = "GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        [SerializeField, Min(0.01f)] private float searchSeconds = 2f;
        // Her wait between two transfers (the user, 2026-12-03: 20 s; it was a 3 s test value).
        [SerializeField, Min(0f)] private float transferCooldownSeconds = 20f;
        [SerializeField, Min(0.01f)] private float walkSpeed = 3f;
        [SerializeField, Min(0.01f)] private float runSpeed = 5f;
        [SerializeField, Min(0.001f)] private float mouseSensitivity = 0.1f;
        [SerializeField, Min(0.1f)] private float playerHeight = 1.65f;
        [SerializeField, Min(0.01f)] private float playerRadius = 0.22f;
        [SerializeField, Min(0.1f)] private float eyeHeight = 1.58f;

        [SerializeField, Min(0.1f)] private float searchReach = 2.5f;
        [SerializeField, Min(.1f)] private float rollHearingRange = 12f;
        [SerializeField] private Vector3 rollVolumes = new(.6f, .8f, 1f);
        public float RollVolume(int level) => rollVolumes[level - 1];
        [Min(.1f)] public float mapOrbitDistance = 28f;
        [Min(0f)] public float mapFloorGap = 5f;
        public Key explorerMapKey = Key.Tab;
        // V1.4 3.7: a container a teammate opened turns green on my map once I have seen it from at most this far.
        [Min(0f)] public float mapSeenRange = 10f;
        public Key crouchKey = Key.LeftCtrl;
        [Min(.01f)] public float crouchSpeed = 1.5f;
        [Min(.1f)] public float crouchEyeHeight = .95f;
        [Min(.1f)] public float crouchHeight = 1.1f;
        [Range(0, 1)] public float crouchStepVolume = .3f;
        [Range(0, 1)] public float crouchStepRange = .4f;
        [Min(.01f)] public float crouchStepDistance = .8f;
        [Min(0f)] public float viewBlendSeconds = .25f;
        public bool showExplorersInRoomView;
        public bool quickHopEnabled;
        [Min(.1f)] public float quickHopHoldSeconds = .35f;
        [SerializeField, Min(0f)] private float safeLockSeconds = 20f;
        // V1.4 3.1 / 3.3 【占位】: holding E with the right key in the bag, on a container's padlock and on a locked door.
        [Min(.1f)] public float unlockSeconds = 1.5f;
        [Min(.1f)] public float doorUnlockSeconds = 2f;
        public float SafeLockSeconds => safeLockSeconds;
        public float RollHearingRange => rollHearingRange;
        public float SearchReach => searchReach;
        public float WalkSpeed => walkSpeed;
        public float RunSpeed => runSpeed;
        [SerializeField, Min(.1f)] private float jumpHeight = .65f;
        // 【占位】 Gravity times this while falling (the user, 2026-12-03: land sooner, more like real life). The rise is
        // untouched, so the jump is still jumpHeight high: 0.36 s up, 0.26 s down (0.36 at 1), 0.62 s in the air (0.73).
        [SerializeField, Min(1f)] private float fallGravityScale = 2f;
        [SerializeField, Min(.1f)] private float sprintSeconds = 6;
        [SerializeField, Min(.1f)] private float recoverySeconds = 8;
        [SerializeField, Min(0)] private float recoveryDelay = 1;
        [SerializeField, Range(.01f, 1)] private float resumeStamina = .3f;
        public float JumpHeight => jumpHeight;
        public float FallGravityScale => fallGravityScale;
        public float SprintSeconds => sprintSeconds;
        public float RecoverySeconds => recoverySeconds;
        public float RecoveryDelay => recoveryDelay;
        public float ResumeStamina => resumeStamina;
        public float MouseSensitivity => mouseSensitivity;
        public float PlayerHeight => playerHeight;
        public float PlayerRadius => playerRadius;
        public float EyeHeight => eyeHeight;

        // Her energy and her hunts (rework 7.17, 2026-12-02). All 【占位】 until playtests.
        [Header("Hunt energy")]
        [Min(1f)] public float energyCap = 100f;
        [Min(0f)] public float huntThreshold = 60f;
        [Min(0f)] public float huntDrainPerSecond = 4f;
        [Min(0f)] public float executeCost = 10f;
        [Min(.1f)] public float executeSeconds = 6f;
        [Min(0f)] public float emergeSeconds = 1.5f;
        [Min(0f)] public float huntCooldownSeconds = 30f;
        [Min(0f)] public float energyPerSecond = .15f;
        [Min(0f)] public float voicePerSecond = .6f;
        [Min(0f)] public float runEnergyPerSecond = .15f;
        [Min(0f)] public float doorEnergy = .5f;
        [Min(0f)] public float containerEnergy = 1f;
        [Min(0f)] public float searchEnergy = 2f;
        [Min(0f)] public float unlockEnergy = 1f;
        [Min(0f)] public float safeWrongEnergy = 10f;
        [Min(0f)] public float proximityRange = 6f;
        [Min(0f)] public float proximityPerSecond = .3f;
        [Min(.1f)] public float hearingRange = 12f;
        [Range(0, 1)] public float wallFactor = .5f;
        [Range(0, 1)] public float floorFactor = .25f;
        [Min(0f)] public float whiffSeconds = .8f;
        [Min(0f)] public float stunSeconds = 1.5f;
        [Min(1f)] public float ghostHealth = 300f;
        // Hauling at the well (rework 2.2): the whole haul is worth this much right beside her, falling to the least
        // at `salvageEnergyRange` metres and beyond; walls and floors do not count.
        [Min(0f)] public float salvageEnergyMax = 10f;
        [Min(0f)] public float salvageEnergyMin = 3f;
        [Min(.1f)] public float salvageEnergyRange = 30f;
        // The final hunt (rework 2.2): this much faster than `huntSpeed`.
        [Min(0f)] public float finalHuntSpeedBonus = .2f;
        [Header("Hunt movement")]
        // A little faster than an explorer's run (the user, 2026-12-02).
        [Min(.1f)] public float huntSpeed = 5.5f;
        [Min(.1f)] public float grabRange = 1.2f;
        [Min(0f)] public float knockbackDistance = 4f;
        [Min(.1f)] public float returnRange = 3f;
        // Her eyes when she is out: an ordinary first-person height whichever way she moves (the user, 2026-12-02).
        // Both follow her size (HakoOnnaHunter.Stature = 1.4: she stands 1.68 m; the user, 2026-12-02).
        [Min(.1f)] public float huntEyeHeight = 1.54f;
        [Min(.1f)] public float huntHeight = 1.68f;
        public Key huntKey = Key.H;
        [Min(0f)] public float huntHoldSeconds = 1f;

        // What the things in the bag do (rework 2.1, 2.6, section 3, 7.6–7.15; rules: MatchRules.Items.cs). The user's
        // values: sealSeconds, selfRescueSeconds, flashlightChargeSeconds, the trap's 60 % and 5 s, the three minutes of
        // the photo frame and the kokkuri sheet. Everything else is 【占位】 until playtests.
        [Header("Items")]
        [Min(.1f)] public float sealSeconds = 20f;
        [Min(.1f)] public float ofudaStickSeconds = 1.5f;
        // How close to her a talisman can be stuck on her.
        [Min(.1f)] public float ofudaReach = 2.5f;
        // A talisman wasted on an empty container burns loudly: this much energy right beside her.
        [Min(0f)] public float ofudaBurnEnergy = 5f;
        [Min(.1f)] public float selfRescueSeconds = 2f;
        [Min(0f)] public float selfRescueGraceSeconds = .25f;
        [Range(1, 6)] public int selfRescueKeyCount = 3;
        [Min(.1f)] public float tonicHoldSeconds = 1f;
        [Min(0f)] public float tonicSeconds = 15f;
        [Min(0f)] public float dipNeedleCooldown = 60f;
        [Min(0f)] public float bloodMirrorCooldown = 180f;
        [Min(0f)] public float photoFrameCooldown = 180f;
        [Min(0f)] public float kokkuriCooldown = 180f;
        [Min(0f)] public float mirrorNearRange = 6f;
        [Min(0f)] public float mirrorMidRange = 15f;
        // The photo frame and the kokkuri sheet used with her within `hearingRange`.
        [Min(0f)] public float intelEnergy = 10f;
        // The thermometer's middle step: enough for the special transfer, which is not built yet.
        [Min(0f)] public float transferThreshold = 30f;
        [Min(0f)] public float kamaDamage = 2f;
        [Min(.05f)] public float kamaSeconds = 1f;      // the approved swings: sickle .99 s, wooden sword 1.53, nata 1.32, shot .63 (ExplorerHands)
        [Min(.1f)] public float kamaReach = 1.4f;
        [Min(0f)] public float bokkenDamage = 2f;
        [Min(.05f)] public float bokkenSeconds = 1.55f;
        [Min(.1f)] public float bokkenReach = 2.1f;
        [Min(0f)] public float nataDamage = 3f;
        [Min(.05f)] public float nataSeconds = 1.35f;
        [Min(.1f)] public float nataReach = 1.7f;
        [Min(0f)] public float shellDamage = 10f;
        [Min(.05f)] public float shotSeconds = .65f;
        [Min(.1f)] public float shotgunRange = 12f;
        // Half the angle of the shot's spread, and of a blade's swing (degrees).
        [Range(1, 45)] public float shotgunSpread = 6f;
        [Range(5, 80)] public float meleeArc = 35f;
        // Rework 2.6: "a", still to be settled by the user.
        [Min(1)] public int shellsPerBox = 4;
        [Min(1f)] public float flashlightChargeSeconds = 360f;
        // Under this share of the charge the beam dims and flickers.
        [Range(0, 1)] public float flashlightLowCharge = .2f;
        [Min(.1f)] public float batterySwapSeconds = 2f;
        // Rework 7.4 / 7.9: walkie-talkies per match, and seconds of talking on a full battery (the user's value).
        [Min(0)] public int radiosPerMatch = 2;
        [Min(1f)] public float radioChargeSeconds = 180f;

        // The voice (V1.3 phase 10; VoiceChat). All 【占位】 until playtests. The push-to-talk key is V1.3 10.2's; the
        // radio's is T (the user, 2026-12-03: “步话机按T 说话不要B”; T has been free since the flashlight went to the
        // right mouse button).
        [Header("Voice")]
        public Key voiceKey = Key.V;
        public Key radioKey = Key.T;
        // 【建议】 Two explorers this close get nothing from each other over the radio (the user, 2026-12-03).
        [Min(0f)] public float radioMuteRange = 10f;
        // How far a voice carries; beyond it nothing is sent. Walls and floors are weighed with wallFactor / floorFactor.
        [Min(1f)] public float voiceRange = 20f;
        // She hears further while she is out (V1.3 10.1, phase 8).
        [Min(1f)] public float huntVoiceRangeScale = 1.5f;
        // The open microphone opens above this level (root mean square) and stays open a moment after.
        [Range(0, .5f)] public float openMicLevel = .02f;
        [Min(0f)] public float openMicHoldSeconds = .4f;
        [Min(.1f)] public float trapSetSeconds = 2f;
        [Range(.05f, 1)] public float trapSpeed = .4f;
        [Min(0f)] public float trapSeconds = 5f;
        [Min(.05f)] public float trapRadius = .35f;
        [Min(.1f)] public float filmLoadSeconds = 2f;
        [Min(1)] public int shotsPerRoll = 3;
        // Rework 7.14: how close and how near the middle of the picture she must be for Miho's photograph, and how
        // close she must have come to Kenta in a hunt he lives through.
        [Min(.1f)] public float photoRange = 8f;
        [Range(5, 60)] public float photoAngle = 30f;
        [Min(.1f)] public float narrowEscapeRange = 6f;
        // Rework 7.11: this close to the safe opens the gate route's tasks.
        [Min(.1f)] public float taskSafeRange = 3f;

        public ItemSettings ToItemSettings() => new ItemSettings
        {
            SealSeconds = sealSeconds, SelfRescueSeconds = selfRescueSeconds, SelfRescueGrace = selfRescueGraceSeconds,
            SelfRescueKeyCount = selfRescueKeyCount, TonicSeconds = tonicSeconds, DipNeedleCooldown = dipNeedleCooldown,
            BloodMirrorCooldown = bloodMirrorCooldown, PhotoFrameCooldown = photoFrameCooldown, KokkuriCooldown = kokkuriCooldown,
            TransferThreshold = transferThreshold, KamaDamage = kamaDamage, KamaSeconds = kamaSeconds,
            BokkenDamage = bokkenDamage, BokkenSeconds = bokkenSeconds, NataDamage = nataDamage, NataSeconds = nataSeconds,
            ShellDamage = shellDamage, ShotSeconds = shotSeconds, ShellsPerBox = shellsPerBox,
            LampSeconds = flashlightChargeSeconds, Radios = radiosPerMatch, RadioSeconds = radioChargeSeconds, TrapSpeed = trapSpeed, TrapSeconds = trapSeconds, ShotsPerRoll = shotsPerRoll,
        };

        public HuntSettings ToHuntSettings() => new HuntSettings
        {
            EnergyCap = energyCap, HuntThreshold = huntThreshold, DrainPerSecond = huntDrainPerSecond,
            ExecuteCost = executeCost, ExecuteSeconds = executeSeconds, EmergeSeconds = emergeSeconds,
            CooldownSeconds = huntCooldownSeconds, TimePerSecond = energyPerSecond, VoicePerSecond = voicePerSecond,
            RunPerSecond = runEnergyPerSecond, DoorEnergy = doorEnergy, ContainerEnergy = containerEnergy,
            SearchEnergy = searchEnergy, UnlockEnergy = unlockEnergy, SafeWrongEnergy = safeWrongEnergy,
            ProximityRange = proximityRange, ProximityPerSecond = proximityPerSecond, HearingRange = hearingRange,
            WallFactor = wallFactor, FloorFactor = floorFactor, WhiffSeconds = whiffSeconds, StunSeconds = stunSeconds,
            Health = ghostHealth,
        };

        public RulesSettings ToRulesSettings()
        {
            return new RulesSettings(searchSeconds, transferCooldownSeconds, unlockSeconds);
        }
    }
}
