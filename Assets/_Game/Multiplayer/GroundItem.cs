using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    public sealed class GroundItem : NetworkBehaviour
    {
        public readonly NetworkVariable<ItemKind> Kind = new();

        internal ItemKind DroppedKind;

        // The art's model of each kind (Resources/Items, lying on the floor with the origin under its middle). Until
        // 2026-12-01 everything on the ground was one grey box and the flashlight a plain cylinder (the user: every
        // item without textures gets them). The doll has no model of its own: it lies in a cloth bag.
        internal static string Model(ItemKind kind) => kind switch
        {
            ItemKind.Gasoline => "Item_Gasoline",
            ItemKind.WhiteWoodenStake => "Item_WhiteWoodenStake",
            ItemKind.RustyChain => "Item_RustyChain",
            ItemKind.Diary => "Item_Diary_Notebook",
            ItemKind.GateKey => "Item_GateKey",
            ItemKind.MaryDoll => "Item_Bag_Zuda",
            ItemKind.Remains => "Item_Remains",
            ItemKind.Pliers => "Item_Pliers",
            ItemKind.Flashlight => "Item_Flashlight",
            // The two notes about the well are letters (the batch-1 envelope with its letter half out).
            ItemKind.WellClue => "Item_Diary_Letter",
            ItemKind.Bag => "Item_Bag_Shingen",
            ItemKind.CalendarPage => "Item_Diary_Calendar",
            // The rest are named after their kind (ItemArtCatalog).
            _ => "Item_" + kind,
        };

        // The pawn drops things this far above the floor (NetworkPlayer.Ground).
        internal const float DropHeight = .05f;

        public override void OnNetworkSpawn()
        {
            if (IsServer) Kind.Value = DroppedKind;
            string model = Model(Kind.Value);
            var art = model == null ? null : Resources.Load<GameObject>("Items/" + model);
            bool flashlight = Kind.Value == ItemKind.Flashlight;
            // The plain shapes stand in only when the model is missing.
            transform.Find("Flashlight").gameObject.SetActive(!art && flashlight);
            transform.Find("Parcel").gameObject.SetActive(!art && !flashlight);
            if (!art) return;
            var shown = Instantiate(art, transform, false).transform;
            shown.name = "Art";
            shown.localPosition = Vector3.down * DropHeight;
        }
    }
}
