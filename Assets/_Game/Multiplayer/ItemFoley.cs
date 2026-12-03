using System.Collections.Generic;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // A sound of the things in the house played once where it happens, on this screen (the user, 2026-12-03: "没有声音
    // 的部分都做一下声音"): an oil lamp catching or going out, a trap set down or springing, a talisman burning, her
    // scream inside a sealed container. Picture only, every client plays its own. The sounds in a pawn's hands are
    // NetworkPlayer.ItemSounds.cs and NetworkPlayer.WeaponSounds.cs.
    internal static class ItemFoley
    {
        private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The checks (ItemShots, HandsShots): every name played on this screen, in order.
        internal static readonly List<string> Played = new List<string>();
#endif

        // A file under Resources ("Foley/Item_TrapSnap"); null if it is missing. Kept once loaded.
        internal static AudioClip Clip(string name)
        {
            if (clips.TryGetValue(name, out var clip)) return clip;
            clip = Resources.Load<AudioClip>(name);
            if (clip) clip.LoadAudioData();
            clips[name] = clip;
            return clip;
        }

        // Once at `point`, heard from `near` metres at full volume out to `far`. Returns the source (null: nothing
        // played), which is gone once the sound has ended.
        internal static AudioSource At(Vector3 point, string name, float volume = 1f, float near = 1.25f, float far = 12f,
            float delay = 0f, float pitch = 1f)
        {
            if (Application.isBatchMode) return null;
            var clip = Clip(name);
            if (!clip) return null;
            var made = new GameObject("Foley " + clip.name);
            made.transform.position = point;
            var source = HouseFoley.Source(made, volume);
            source.minDistance = near;
            source.maxDistance = far;
            source.pitch = pitch;
            source.clip = clip;
            if (delay > 0f) source.PlayDelayed(delay);
            else source.Play();
            Object.Destroy(made, delay + clip.length / Mathf.Max(.1f, pitch) + .2f);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Played.Add(clip.name);
#endif
            return source;
        }

        // Over and over at `point`, from `delay` seconds on, until the returned source is destroyed (her fists inside a
        // sealed container, the drum burning).
        internal static AudioSource Loop(Vector3 point, string name, float volume = 1f, float near = 1.25f, float far = 12f,
            float delay = 0f)
        {
            if (Application.isBatchMode) return null;
            var clip = Clip(name);
            if (!clip) return null;
            var made = new GameObject("Foley loop " + clip.name);
            made.transform.position = point;
            var source = HouseFoley.Source(made, volume);
            source.minDistance = near;
            source.maxDistance = far;
            source.clip = clip;
            source.loop = true;
            if (delay > 0f) source.PlayDelayed(delay);
            else source.Play();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Played.Add(clip.name);
#endif
            return source;
        }
    }
}
