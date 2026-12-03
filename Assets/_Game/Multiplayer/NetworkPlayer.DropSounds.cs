using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // A thing put down on the floor (G) is heard where it lands (audio brief 7, 8.1 and 12; the user, 2026-12-03:
    // "做"): Foley/Drop_<kind>_<floor>, one file for each kind of thing below on each of three floors. Picture only;
    // whether a dropped thing is a noise she gains energy from (V1.2 2.5) is 【待定】 in the brief, so the rules do not
    // hear it.
    public sealed partial class NetworkPlayer
    {
        // What a thing sounds like landing, by what it is made of (the takes each kind is cut from: sfx_doors.py).
        internal static string DropSound(ItemKind kind)
        {
            switch (kind)
            {
                case ItemKind.Diary: case ItemKind.WellClue: case ItemKind.CalendarPage: case ItemKind.Map:
                case ItemKind.Kokkuri: case ItemKind.Ofuda: case ItemKind.Omamori:
                    return "Paper";
                case ItemKind.GateKey: case ItemKind.BoxKey: case ItemKind.RoomKey: case ItemKind.GardenKey:
                case ItemKind.CarKey: case ItemKind.Batteries:
                    return "Key";
                case ItemKind.Radio: case ItemKind.Camera:
                    return "Plastic";
                case ItemKind.Tonic: case ItemKind.BloodMirror: case ItemKind.DipNeedle: case ItemKind.Thermometer:
                case ItemKind.PhotoFrame:
                    return "Glass";
                case ItemKind.Flashlight: case ItemKind.MetalDetector: case ItemKind.Kama:
                    return "Metal";
                case ItemKind.Nata: case ItemKind.Pulley: case ItemKind.Trap: case ItemKind.Pliers: case ItemKind.RustyChain:
                    return "Iron";
                case ItemKind.Bokken: case ItemKind.Bucket: case ItemKind.Firewood: case ItemKind.WhiteWoodenStake:
                    return "Timber";
                case ItemKind.Shotgun:
                    return "Gun";
                case ItemKind.Gasoline:
                    return "Can";
                case ItemKind.Rope: case ItemKind.Bag: case ItemKind.MaryDoll:
                    return "Soft";
                case ItemKind.Remains:
                    return "Bones";
                default:   // the matches, the box of shells, the film
                    return "Box";
            }
        }

        // The floor the drop files know: Wood; Tatami (and the garden's earth); Stone (the doma, the tiles, the gravel).
        // Above every floor but still indoors, it is a piece of furniture: wood.
        private string DropFloor(Vector3 point)
        {
            var surface = session.Foley.SurfaceAt(point);
            if (surface == FootSurface.Earth && session.Foley.IsInside(point)) return "Wood";
            return surface == FootSurface.Wood ? "Wood" : surface == FootSurface.Tatami || surface == FootSurface.Earth
                ? "Tatami" : "Stone";
        }

        // Server, DropGroundRpc, once the thing is out: everyone hears it land, once (someone joining later only sees
        // it lying there).
        [Rpc(SendTo.Everyone)]
        private void DroppedRpc(Vector3 point, ItemKind kind)
        {
            ItemFoley.At(point, "Foley/Drop_" + DropSound(kind) + "_" + DropFloor(point), .75f,
                pitch: Random.Range(.95f, 1.05f));
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // ItemShots: G on what is in hand.
        internal void TestDrop() => DropGroundRpc();
#endif
    }
}
