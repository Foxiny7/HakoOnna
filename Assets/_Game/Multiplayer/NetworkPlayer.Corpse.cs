using HakoOnna.Localization;
using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Rework 2.5: searching the yamabushi's body in the Genkan. It runs the containers' search (NetworkPlayer.Search.cs)
    // under MatchRules.CorpseId: hold E, the same time and energy, then take what lies on him with F or a click, or put
    // things back with G. While it is open his notes are read on screen; they are only intel. The helpers here stand
    // in for a container's model wherever the search needs one.
    public sealed partial class NetworkPlayer
    {
        private bool aimedCorpse;

        private static bool IsCorpse(int id) => MatchRules.IsCorpse(id);

        // The body is what the aim stops on, within reach.
        private bool AimsAtCorpse(Vector3 direction)
        {
            var corpse = session.Corpse;
            if (corpse == null) return false;
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            return SightRay(eye, direction, out var hit, config.SearchReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider == corpse.Collider;
        }

        // Still at the container or the body: the aim from the eye stops on it.
        private bool AimsAtSearched(int id, Vector3 direction) => IsCorpse(id) ? AimsAtCorpse(direction) : LookTarget(direction) == id;

        private Transform SearchStand(int id) =>
            IsCorpse(id) ? session.Corpse.Stand : session.Containers[id].transform.parent.Find("InteractPoint");

        private Collider SearchCollider(int id) =>
            IsCorpse(id) ? session.Corpse.Collider : session.Containers[id].GetComponentInChildren<Collider>();

        private Transform[] SearchPlaces(int id) => IsCorpse(id) ? session.Corpse.Places : session.Containers[id].ItemSlots;

        // The hand reaches for his lap, and the view settles between his three places (UpdateInspectionPose).
        private void PrepareCorpseInspection()
        {
            gripPart = session.Corpse.Places[0];
            gripLocal = Vector3.zero;
            itemAnchor = session.Corpse.Focus;
            openTime = 0;
        }

        // Owner, E on the body.
        private void BeginCorpseSearch(Vector3 direction)
        {
            requested = MatchRules.CorpseId;
            PrepareCorpseInspection();
            feedback = "";
            BeginSearchRpc(requested, direction);
        }

        // His notes, on the left while the body is open: how the talismans bind her (rework 2.1). Intel only.
        private void DrawCorpseNotes()
        {
            string title = GameText.Get("corpse.notesTitle"), words = GameText.Get("corpse.notes");
            const float size = 19f;
            var lines = HudSkin.Size(words, size);
            float left = HudSkin.Px(64), top = HudSkin.Px(150);
            float width = Mathf.Min(Mathf.Max(lines.x, HudSkin.Size(title, 24f).x) + HudSkin.Px(56), Screen.width - left * 2);
            float height = HudSkin.Px(58) + lines.y + HudSkin.Px(28);
            HudSkin.Panel(new Rect(left, top, width, height));
            HudSkin.Text(new Rect(left + HudSkin.Px(28), top + HudSkin.Px(16), width - HudSkin.Px(56), HudSkin.Px(34)), title, 24f,
                HudSkin.Paper, TextAnchor.MiddleLeft);
            HudSkin.Line(left + HudSkin.Px(28), top + HudSkin.Px(54), width - HudSkin.Px(56), HudSkin.Faded(HudSkin.Paper, .42f));
            HudSkin.Text(new Rect(left + HudSkin.Px(28), top + HudSkin.Px(66), width - HudSkin.Px(56), lines.y), words, size,
                HudSkin.Faded(HudSkin.Paper, .92f), TextAnchor.UpperLeft);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool TestAimedCorpse => aimedCorpse;
        internal int TestBoxItem(int place) => BoxItemAt(place);

        // Same entry as E on the body, kept open by the smoke flag instead of a held key (ItemShots).
        internal bool TestBeginCorpseSearch()
        {
            var corpse = session.Corpse;
            if (corpse == null) return false;
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            var direction = (corpse.Collider.bounds.center - eye).normalized;
            if (!AimsAtCorpse(direction)) return false;
            var look = Quaternion.LookRotation(direction).eulerAngles;
            TestLook(Mathf.DeltaAngle(0, look.x), look.y);
            smokeHoldingSearch = true;
            BeginCorpseSearch(direction);
            return true;
        }

        internal void TestTakeFromSearched(int place) => ExchangeRpc(requested, true, place);
#endif
    }
}
