using HakoOnna.Art;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The doors' sounds (audio brief 6 and 12; the user, 2026-12-03: "做"): a door sliding open or shut, a locked one
    // yanked, and its lock turning when a key opens it (LocalSession.Loot.cs). Picture only: every client plays its own
    // as its DoorVisual moves, which the server's IsOpen and DoorChangedRpc drive on every screen; a door put straight
    // into place (a late joiner, a new match) makes no sound.
    internal sealed class DoorFoley : MonoBehaviour
    {
        // Where each kind's files have the stop (opening) and the knock (closing), in seconds: the animation lengths
        // the house generator gives that kind (HouseBlockoutGenerator.Doors.cs, DoorTiming), as sfx_doors.py cut them.
        // A door whose animation is shorter or longer has its sound started that much later or further in.
        private static readonly (string kind, float open, float close)[] Moments =
        {
            ("Fusuma", .5f, .42f), ("Shoji", .5f, .42f), ("Itado", .7f, .6f), ("Koshi", .75f, .65f),
            ("Kura", 1.4f, 1.2f), ("Stall", .6f, .5f),
        };

        private DoorVisual door;
        private AudioSource source;
        private AudioClip opened, closed, rattled, unlocked;
        private float openMoment, closeMoment;

        internal static void Bind(DoorVisual door) => door.gameObject.AddComponent<DoorFoley>().Set(door);

        // LocalSession.Loot.cs, a key used on the door (V1.4 3.4): the bolt turning, on every screen.
        internal static void Unlock(DoorVisual door)
        {
            var foley = door ? door.GetComponent<DoorFoley>() : null;
            if (foley) foley.Shot(foley.unlocked);
        }

        // Which of the house's doors this is, from what the generator built: the toilet stall's hinged door and the
        // garden glass doors by name, the storehouse door, the front door and the plank doors by their slower
        // animation, and of the paper doors the shoji by their translucent paper (a fusuma's paper is in its frame).
        // The glass doors (only rattled until V1.4 opened two of them with a garden key) slide like the front door.
        internal static string KindOf(DoorVisual door)
        {
            if (door.name == "Door_Benjo_Stall") return "Stall";
            if (door.name.StartsWith("GlassDoor_")) return "Glass";
            if (door.OpenSeconds >= 1.2f) return "Kura";
            if (door.OpenSeconds >= .73f) return "Koshi";
            if (door.OpenSeconds >= .65f) return "Itado";
            foreach (Transform leaf in door.transform)
                if (leaf.Find("Paper")) return "Shoji";
            return "Fusuma";
        }

        private void Set(DoorVisual visual)
        {
            door = visual;
            source = HouseFoley.Source(gameObject, .75f);
            string kind = KindOf(door);
            string slides = kind == "Glass" ? "Koshi" : kind;
            foreach (var (name, open, close) in Moments)
                if (name == slides) { openMoment = open; closeMoment = close; }
            opened = Resources.Load<AudioClip>("Foley/DoorOpen_" + slides);
            closed = Resources.Load<AudioClip>("Foley/DoorClose_" + slides);
            rattled = Resources.Load<AudioClip>(kind == "Glass" ? "Foley/DoorRattle_Glass" : "Foley/DoorRattle_Wood");
            unlocked = Resources.Load<AudioClip>("Foley/Door_Unlock");
            door.Opened += () => Slide(opened, openMoment - door.OpenSeconds);
            door.Closed += () => Slide(closed, closeMoment - door.CloseSeconds);
            door.Rattled += () => Shot(rattled);
        }

        // `early`: how much sooner the file's stop comes than this door's: skipped (or, when negative, waited for).
        private void Slide(AudioClip clip, float early)
        {
            if (!clip) return;
            source.Stop();
            source.clip = clip;
            if (early < 0f) source.PlayDelayed(-early);
            else
            {
                source.Play();
                source.time = Mathf.Min(early, clip.length - .05f);
            }
            Heard(clip);
        }

        private void Shot(AudioClip clip)
        {
            if (!clip) return;
            source.PlayOneShot(clip);
            Heard(clip);
        }

        private static void Heard(AudioClip clip)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ItemFoley.Played.Add(clip.name);
#endif
        }
    }
}
