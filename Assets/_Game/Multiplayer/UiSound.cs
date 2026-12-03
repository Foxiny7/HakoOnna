using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The sounds of the menus and the HUD (UI proposal 11.5): the pen's scratch when the choice moves, a wooden clack
    // for taking it, paper slid aside for going back, a damped bell under a notice, a dull knock for a refusal, and
    // the bag's rustle when another thing comes to hand. Not in the world: straight to the ears, never positioned.
    // Clips are Resources/Foley/UI_<cue>.wav; one that is missing is simply silent.
    internal static class UiSound
    {
        internal enum Cue { Move, Confirm, Back, Notice, Denied, Slot }

        // How loud each plays against the others 【占位】, on top of the volume setting (AudioListener).
        private static readonly float[] Volumes = { .45f, .7f, .55f, .6f, .7f, .5f };
        private static readonly AudioClip[] clips = new AudioClip[Volumes.Length];
        private static readonly bool[] loaded = new bool[Volumes.Length];
        private static AudioSource source;

        internal static void Play(Cue cue)
        {
            if (Application.isBatchMode) return;
            int at = (int)cue;
            if (!loaded[at])
            {
                loaded[at] = true;
                clips[at] = Resources.Load<AudioClip>("Foley/UI_" + cue);
            }
            if (!clips[at]) return;
            if (!source)
            {
                var holder = new GameObject("UiSound");
                Object.DontDestroyOnLoad(holder);
                source = holder.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
            }
            source.PlayOneShot(clips[at], Volumes[at]);
        }
    }
}
