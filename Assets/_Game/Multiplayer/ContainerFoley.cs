using HakoOnna.Art;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    internal sealed class ContainerFoley : MonoBehaviour
    {
        private AudioSource source;
        private AudioClip opened, closed, shriek;
        // The padlock (V1.4 locked containers; audio brief 12): yanked without a key, sprung by one, landing.
        private AudioClip lockRattled, lockOpened, lockLanded;

        internal void Bind(ContainerVisual container, string kind)
        {
            source = HouseFoley.Source(gameObject, .75f);
            opened = Resources.Load<AudioClip>("Foley/Open_" + kind);
            closed = Resources.Load<AudioClip>("Foley/Close_" + kind);
            shriek = Resources.Load<AudioClip>("Foley/HiderShriek");
            container.Opened += Open;
            container.GrabPlayed += Open;
            container.Closed += Close;
            lockRattled = Resources.Load<AudioClip>("Foley/Padlock_Rattle");
            lockOpened = Resources.Load<AudioClip>("Foley/Padlock_Unlock");
            lockLanded = Resources.Load<AudioClip>("Foley/Padlock_Drop");
            // A container shaken while it has no padlock (the hunt's effects) makes only its lid's noise.
            container.LockRattled += () => { if (container.IsLocked) Shot(lockRattled); };
            container.Unlocked += () => Shot(lockOpened);
            container.LockDropped += () => Shot(lockLanded);
        }

        internal Transform Shriek(Transform apparition)
        {
            var emitter = new GameObject("Shriek");
            emitter.transform.SetParent(apparition, false);
            var voice = HouseFoley.Source(emitter, 1f);
            voice.PlayOneShot(shriek);
            Destroy(emitter, shriek.length + .1f);
            return emitter.transform;
        }

        private void Open() => Play(opened);
        internal void Close() => Play(closed);

        private void Play(AudioClip clip)
        {
            source.clip = clip;
            source.Play();
        }

        // Over whatever the container is playing.
        private void Shot(AudioClip clip)
        {
            if (!clip) return;
            source.PlayOneShot(clip);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ItemFoley.Played.Add(clip.name);
#endif
        }
    }
}
