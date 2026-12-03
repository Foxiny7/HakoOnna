using System.Collections.Generic;
using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The sounds of using the things in the bag, at the explorer's hands, on every screen near (the user, 2026-12-03:
    // "没有声音的部分都做一下声音"): the flashlight's switch, the tonic drunk, a talisman pushed, the dip needle, the blood
    // mirror, her photo frame and the kokkuri sheet held up, the camera's shutter, a battery or a roll of film put in.
    // The weapons have their own (NetworkPlayer.WeaponSounds.cs); what happens in the house rather than in the hands (a
    // lamp catching, a trap, a talisman burning) plays where it happens (ItemFoley, LocalSession.Items.cs).
    // Files: Assets/_Game/Resources/Foley/Item_*.wav and Ofuda_Stick.wav (Tools~/sfx_items.py prints each one's
    // moment, ItemCueAt); the switch is the gate intro's TorchClick. Volumes and distances 【占位】.
    public sealed partial class NetworkPlayer
    {
        // Stop: what is still playing of a battery or a film being put in, when that is let go of.
        internal enum ItemCue : byte { Stop, LampClick, Tonic, Ofuda, Needle, Mirror, Photo, Kokkuri, Shutter, Battery, Film }

        private static readonly string[] ItemCueFile =
        {
            null, "Intro/TorchClick", "Foley/Item_Tonic", "Foley/Ofuda_Stick", "Foley/Item_Needle", "Foley/Item_Mirror",
            "Foley/Item_Photo", "Foley/Item_Kokkuri", "Foley/Item_Shutter", "Foley/Item_Battery", "Foley/Item_Film",
        };
        // Where in each file its moment is (seconds from the start): the bottle at the lips, the paper meeting the wood.
        private static readonly float[] ItemCueAt = { 0f, 0f, .239f, .027f, .006f, .006f, .006f, .006f, .01f, .006f, .006f };
        // When that moment comes in the hands' animation (ExplorerHands: the drink's clip is 1.33 s with the bottle at
        // the mouth from 28 % of it, the push's .5 s at its furthest at 35 %); 0: at once.
        private static readonly float[] ItemCueMoment = { 0f, 0f, .37f, .175f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        private static readonly float[] ItemCueVolume = { 0f, .55f, .7f, .8f, .55f, .55f, .55f, .55f, .8f, .6f, .6f };
        private const float ItemNear = 1.2f, ItemFar = 10f;

        private readonly List<(float at, ItemCue cue)> itemQueue = new List<(float, ItemCue)>();
        private AudioSource itemSource, itemLong;

        // Server: a sound of this explorer's hands, for everyone.
        [Rpc(SendTo.Everyone)]
        private void ItemSoundRpc(ItemCue cue) => QueueItem(cue);

        // HandsUse: the tonic, a talisman. HandsActRpc Raise: the things held up to the eyes.
        private void ItemUsed(int kind)
        {
            switch ((ItemKind)kind)
            {
                case ItemKind.Tonic: QueueItem(ItemCue.Tonic); break;
                case ItemKind.Ofuda: QueueItem(ItemCue.Ofuda); break;
                case ItemKind.DipNeedle: QueueItem(ItemCue.Needle); break;
                case ItemKind.BloodMirror: QueueItem(ItemCue.Mirror); break;
                case ItemKind.PhotoFrame: QueueItem(ItemCue.Photo); break;
                case ItemKind.Kokkuri: QueueItem(ItemCue.Kokkuri); break;
            }
        }

        private void QueueItem(ItemCue cue)
        {
            if (cue == ItemCue.Stop)
            {
                itemQueue.Clear();
                if (itemLong) itemLong.Stop();
                return;
            }
            itemQueue.Add((Time.time + Mathf.Max(0f, ItemCueMoment[(int)cue] - ItemCueAt[(int)cue]), cue));
        }

        // The hands are cleared or take something else: what was still to come is not heard.
        private void CancelItemSounds() => itemQueue.Clear();

        // UpdateHands, every frame.
        private void PlayItemSounds()
        {
            for (int i = itemQueue.Count - 1; i >= 0; i--)
            {
                if (Time.time < itemQueue[i].at) continue;
                var cue = itemQueue[i].cue;
                itemQueue.RemoveAt(i);
                PlayItem(cue);
            }
        }

        private void PlayItem(ItemCue cue)
        {
            if (Application.isBatchMode) return;
            var clip = ItemFoley.Clip(ItemCueFile[(int)cue]);
            if (!clip) return;
            if (!itemSource)
            {
                // At the hands, chest high, like the weapons'. The second one plays the long sounds (a battery, a
                // film) as its own clip, so that letting go can stop them.
                var emitter = new GameObject("Item sound");
                emitter.transform.SetParent(transform, false);
                emitter.transform.localPosition = new Vector3(0f, 1.3f, .3f);
                itemSource = HouseFoley.Source(emitter, 1f);
                itemLong = HouseFoley.Source(emitter, 1f);
                itemSource.minDistance = itemLong.minDistance = ItemNear;
                itemSource.maxDistance = itemLong.maxDistance = ItemFar;
            }
            if (cue == ItemCue.Battery || cue == ItemCue.Film)
            {
                itemLong.clip = clip;
                itemLong.volume = ItemCueVolume[(int)cue];
                itemLong.Play();
            }
            else itemSource.PlayOneShot(clip, ItemCueVolume[(int)cue]);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ItemFoley.Played.Add(clip.name);
#endif
        }
    }
}
