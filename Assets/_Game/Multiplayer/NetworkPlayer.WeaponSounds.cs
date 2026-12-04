using System.Collections.Generic;
using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The weapons' sounds (user 2026-12-03: "猎枪和近战要有音效"): Foley/Weapon_*.wav, made by Tools~/sfx_weapon.py from
    // the ElevenLabs flow "武器音效（猎枪、柴刀、镰刀、木刀）" (which take and why: Import~/sfx_weapon/nodes.json).
    // Every client plays them on its own copy of this explorer, in 3D, timed to the hands (NetworkPlayer.Hands.cs,
    // ExplorerHands): a blade's swish as it comes down, the shot the moment the swing arrives, a dry click on empty
    // barrels, and the reload's lever, shells and snap as the gun opens, takes them and shuts. Her being struck is the
    // hunt's own sound (Hunt_Hit, HuntView). Presentation only; a dedicated server, with no model, plays none.
    public sealed partial class NetworkPlayer
    {
        // HitBlade, HitWood: a blade or the wooden sword meeting a wall, a post or the furniture (2026-12-03; made with
        // the item sounds, Tools~/sfx_items.py, which prints their moments).
        private enum WeaponCue : byte { Nata, Kama, Bokken, Shot, Empty, Open, Shell, Close, HitBlade, HitWood }

        private static readonly string[] WeaponCueFile =
        {
            "Weapon_Nata", "Weapon_Kama", "Weapon_Bokken", "Weapon_Shot", "Weapon_Empty", "Weapon_Open", "Weapon_Shell", "Weapon_Close",
            "Weapon_HitBlade", "Weapon_HitWood",
        };
        // Where each file's moment is, in seconds (sfx_weapon.py prints them): it is started that much before the
        // animation gets there. A new cut there changes these.
        private static readonly float[] WeaponCueAt = { .044f, .169f, .067f, .006f, .028f, .026f, .217f, .027f, .008f, .007f };
        // 【占位】 How loud each is, and how far: the shot is heard through the house, the rest close by.
        private static readonly float[] WeaponCueVolume = { .8f, .75f, .85f, 1f, .6f, .6f, .55f, .65f, .8f, .8f };
        // The blade reaches what it meets a moment after the swish's peak.
        private const float StrikeAfterChop = .03f;
        private const float WeaponNear = 1.5f, WeaponFar = 12f, ShotNear = 5f, ShotFar = 45f;
        // The blades' chop, seconds after the swing starts (the art's first-person keys: Item_Nata .30 of 1.32 s,
        // Item_Kama .39 of 0.99 s (the tip crossing the front, 2026-12-03 redo), Item_Bokken .38 of 1.53 s, ItemArtSetup.Holds.cs): the swish peaks there.
        private const float NataChop = .40f, KamaChop = .39f, BokkenChop = .58f;
        // The reload (ExplorerHands.GunTick): the lever at 0.10 s and the barrels down at 0.32 s (one file), each shell
        // home 0.41 s into its 0.55 s, the barrels shut 0.22 s into the 0.3 s at the end.
        private const float GunOpenAt = .10f, GunOpen = .4f, GunShell = .55f, ShellHome = .41f, GunShut = .22f;
        // Clicking an empty gun as fast as one can: no more than this often.
        private const float EmptyEvery = .2f;

        private static AudioClip[] weaponClips;
        private AudioSource weaponNear, weaponFar;
        private readonly List<(float at, WeaponCue cue)> weaponQueue = new();
        private float emptyHeard = -1f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // HandsShots: the sounds this copy has played, by file name.
        internal readonly List<string> TestWeaponSounds = new();
#endif

        // HandsUse: a swing or a shot just began on this copy.
        private void WeaponUsed(int kind)
        {
            switch ((ItemKind)kind)
            {
                case ItemKind.Nata: QueueWeapon(WeaponCue.Nata, NataChop - WeaponCueAt[(int)WeaponCue.Nata]); break;
                case ItemKind.Kama: QueueWeapon(WeaponCue.Kama, KamaChop - WeaponCueAt[(int)WeaponCue.Kama]); break;
                case ItemKind.Bokken: QueueWeapon(WeaponCue.Bokken, BokkenChop - WeaponCueAt[(int)WeaponCue.Bokken]); break;
                case ItemKind.Shotgun: QueueWeapon(WeaponCue.Shot, 0f); break;
            }
        }

        // SwungRpc: the swing met a wall, a post or the furniture (the server's cast along the swing; sound only).
        private void WeaponStruck(int kind)
        {
            float chop = kind == (int)ItemKind.Nata ? NataChop : kind == (int)ItemKind.Kama ? KamaChop :
                kind == (int)ItemKind.Bokken ? BokkenChop : -1f;
            if (chop < 0f) return;
            var cue = kind == (int)ItemKind.Bokken ? WeaponCue.HitWood : WeaponCue.HitBlade;
            QueueWeapon(cue, chop + StrikeAfterChop - WeaponCueAt[(int)cue]);
        }

        // HandsActRpc Reload: the gun opens, takes `shells` and shuts, over ExplorerHands.ReloadSeconds(shells).
        private void WeaponReloaded(int shells)
        {
            shells = Mathf.Clamp(shells, 1, 2);
            QueueWeapon(WeaponCue.Open, GunOpenAt - WeaponCueAt[(int)WeaponCue.Open]);
            for (int j = 0; j < shells; j++)
                QueueWeapon(WeaponCue.Shell, GunOpen + j * GunShell + ShellHome - WeaponCueAt[(int)WeaponCue.Shell]);
            QueueWeapon(WeaponCue.Close, GunOpen + shells * GunShell + GunShut - WeaponCueAt[(int)WeaponCue.Close]);
        }

        // HandsActRpc Empty: the trigger on empty barrels.
        private void WeaponEmpty()
        {
            if (Time.time - emptyHeard < EmptyEvery) return;
            emptyHeard = Time.time;
            QueueWeapon(WeaponCue.Empty, 0f);
        }

        // The hands are cleared or take something else: what was still to come of a reload is not heard.
        private void CancelWeaponSounds() => weaponQueue.Clear();

        private void QueueWeapon(WeaponCue cue, float delay) => weaponQueue.Add((Time.time + Mathf.Max(0f, delay), cue));

        // UpdateHands, every frame.
        private void PlayWeaponSounds()
        {
            for (int i = weaponQueue.Count - 1; i >= 0; i--)
            {
                if (Time.time < weaponQueue[i].at) continue;
                var cue = weaponQueue[i].cue;
                weaponQueue.RemoveAt(i);
                PlayWeapon(cue);
            }
        }

        private void PlayWeapon(WeaponCue cue)
        {
            if (weaponClips == null)
            {
                weaponClips = new AudioClip[WeaponCueFile.Length];
                for (int i = 0; i < weaponClips.Length; i++)
                {
                    weaponClips[i] = Resources.Load<AudioClip>("Foley/" + WeaponCueFile[i]);
                    if (weaponClips[i]) weaponClips[i].LoadAudioData();
                }
            }
            var clip = weaponClips[(int)cue];
            if (!clip) return;
            bool shot = cue == WeaponCue.Shot;
            var source = shot ? weaponFar : weaponNear;
            if (!source)
            {
                // At the hands, chest high: the owner's ears are at the eyes just above it.
                var emitter = new GameObject(shot ? "Shot sound" : "Weapon sound");
                emitter.transform.SetParent(transform, false);
                emitter.transform.localPosition = new Vector3(.15f, 1.25f, .35f);
                source = HouseFoley.Source(emitter, 1f);
                source.minDistance = shot ? ShotNear : WeaponNear;
                source.maxDistance = shot ? ShotFar : WeaponFar;
                if (shot) weaponFar = source;
                else weaponNear = source;
            }
            // A blade a little higher or lower each time, so two swings in a row are not the same sound.
            source.pitch = cue <= WeaponCue.Bokken || cue >= WeaponCue.HitBlade ? Random.Range(.96f, 1.04f) : 1f;
            source.PlayOneShot(clip, WeaponCueVolume[(int)cue]);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            TestWeaponSounds.Add(clip.name);
#endif
        }
    }
}
