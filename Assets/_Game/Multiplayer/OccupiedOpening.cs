using System.Collections;
using System.Linq;
using HakoOnna.Art;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    internal static class OccupiedOpening
    {
        // When the server removes the taken explorer's pawn, counted from the grab (NetworkPlayer.RemoveWhenTaken):
        // after the lid has shut (1.7 s) and while the victim's screen is still black (1.1 s to 2.9 s), so that their
        // camera passes to SpectatorView unseen. V1.3 5.2 called this grabPresentationSeconds.
        internal const float HandOverSeconds = 2.4f;

        // Capture the authored hinge/slide endpoints, then animate locally without exposing inventory.
        internal static IEnumerator Play(ContainerVisual box, NetworkPlayer victim, bool hiderInside)
        {
            box.PlayGrab();
            var parts = box.GetComponentsInChildren<Transform>();
            box.SetOpenImmediate(false);
            var closedPos = parts.Select(t => t.localPosition).ToArray();
            var closedRot = parts.Select(t => t.localRotation).ToArray();
            box.SetOpenImmediate(true);
            var openPos = parts.Select(t => t.localPosition).ToArray();
            var openRot = parts.Select(t => t.localRotation).ToArray();
            var ghost = HakoOnnaGhost.Spawn(box);
            var bottom = box.transform.Find("Drawer_2");
            bool lowerDrawer = ghost.Kind == "Tansu" && bottom;
            Transform hips = null, spine = null;
            Vector3 tuckedHip = default, raisedHip = default;
            (Transform leg, Quaternion rotation)[] foldedLegs = null;
            if (lowerDrawer)
            {
                var bones = ghost.GetComponentsInChildren<Transform>();
                hips = bones.First(b => b.name == "Hips");
                spine = bones.First(b => b.name == "Spine");
                // Keep the drawer pose's folded legs while the torso uses the upright reach.
                foldedLegs = bones.Where(b => b.name.EndsWith("_UpperLeg") ||
                    b.name.EndsWith("_LowerLeg") || b.name.EndsWith("_Foot"))
                    .Select(b => (b, Quaternion.Inverse(bottom.rotation) * b.rotation)).ToArray();
                var floor = bottom.Find("ItemAnchor").localPosition;
                var handle = bottom.Find("Handle").localPosition;
                float height = (handle.y - floor.y) * 2f;
                tuckedHip = new Vector3(floor.x, floor.y + height * .29f, floor.z - .08f);
                raisedHip = new Vector3(floor.x, floor.y + height * .57f, floor.z + .02f);
                ghost.AttachTo(bottom, System.Array.IndexOf(HakoOnnaGhost.Kinds, "ChaTansu"));
            }
            void Pose(float reach)
            {
                ghost.Lunge = reach;
                if (!lowerDrawer) return;
                hips.position = bottom.TransformPoint(Vector3.Lerp(tuckedHip, raisedHip, reach));
                foreach (var (leg, rotation) in foldedLegs) leg.rotation = bottom.rotation * rotation;
                // Uncurl from behind the drawer front before reaching across its lip.
                spine.rotation = Quaternion.AngleAxis(-65f * (1f - reach), bottom.right) * spine.rotation;
            }
            Pose(1f);
            var face = ghost.Face;
            var lungeEyes = face.position;
            var root = box.transform.parent;
            // These poses were composed from the open drawer, the open lid, or the wardrobe shelf.
            // The explorer is still leaning toward the closed handle when the grab starts.
            Vector3? referenceEye = null;
            if (lowerDrawer)
                referenceEye = lungeEyes + root.forward + root.up * .14f;
            else if (ghost.Kind == "YofukuTansu")
            {
                var standingEye = root.Find("InteractPoint").position + root.up * 1.58f;
                var shelf = root.position + root.up * .13f;
                referenceEye = Vector3.MoveTowards(standingEye, shelf, .48f) - root.up * .14f;
            }
            else if (ghost.Kind is "Nagamochi" or "Tsuzura" or "Komebitsu")
                referenceEye = root.position + root.up * 1.58f + root.forward * .17f;
            Pose(0f);
            box.SetOpenImmediate(false);
            if (hiderInside)
                foreach (var renderer in ghost.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = false;

            var faceLight = new GameObject("Face light").AddComponent<Light>();
            faceLight.transform.SetParent(face, false);
            faceLight.transform.localPosition = new Vector3(0, -.12f, .45f);
            faceLight.transform.localRotation = Quaternion.LookRotation(new Vector3(0, .12f, -.45f));
            faceLight.type = LightType.Spot;
            faceLight.spotAngle = 70;
            faceLight.innerSpotAngle = 35;
            faceLight.range = 2;
            faceLight.color = new Color(.82f, .88f, 1);
            faceLight.shadows = LightShadows.None;
            faceLight.intensity = 0;
            victim.TrackGrab(face, lungeEyes, referenceEye, root.forward, lowerDrawer);
            // Everyone else who sees it (onlookers, the dead watching nearby): she pulls the explorer in by the head,
            // through the top of a chest or the bottom drawer head first, a kneeling explorer at a chest yanked up first
            // (her lunge there ends at a standing explorer's eyes). The hider inside keeps the plain vanish at 1.1 s;
            // what she should see of it is still open (待定).
            bool chest = ghost.Kind is "Nagamochi" or "Tsuzura" or "Komebitsu";
            bool dragging = !hiderInside &&
                victim.BeginDragIn(ghost, lungeEyes, chest || lowerDrawer ? root.up : Vector3.zero, chest);
            var foley = box.GetComponent<ContainerFoley>();
            Transform shriek = null;
            bool lunged = false, blackedOut = false, closing = false;
            try
            {
                for (float t = 0; t < 1.7f && box && victim && victim.IsSpawned && !box.IsOpen; t += Time.deltaTime)
                {
                    if (!lunged && t >= .12f)
                    {
                        lunged = true;
                        shriek = foley?.Shriek(face);
                    }
                    if (!blackedOut && t >= 1.1f)
                    {
                        blackedOut = true;
                        victim.BlackOut(1.8f);
                        if (!dragging) victim.HideTaken();
                    }
                    if (!closing && t >= 1.25f)
                    {
                        closing = true;
                        foley?.Close();
                    }
                    float open = Mathf.SmoothStep(0, 1, t / .22f) * (1 - Mathf.SmoothStep(0, 1, (t - 1.25f) / .45f));
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (closedPos[i] != openPos[i]) parts[i].localPosition = Vector3.Lerp(closedPos[i], openPos[i], open);
                        if (closedRot[i] != openRot[i]) parts[i].localRotation = Quaternion.Slerp(closedRot[i], openRot[i], open);
                    }
                    float rise = Mathf.SmoothStep(0, 1, (t - .12f) / .24f);
                    Pose(rise * (1 - Mathf.SmoothStep(0, 1, (t - 1.1f) / .3f)));
                    victim.SetGrabPull(rise, Mathf.SmoothStep(0, 1, t / .12f));
                    // The head goes with her face as she lunges; the body follows it in as she pulls back (1.15–1.45 s).
                    if (dragging) victim.DragIn(rise, Mathf.SmoothStep(0, 1, (t - 1.15f) / .3f));
                    faceLight.intensity = 3f * open;
                    yield return null;
                }
            }
            finally
            {
                if (box && !box.IsOpen) box.SetOpenImmediate(false);
                if (victim) victim.ReleaseGrabFace(face);
                if (victim && dragging) victim.EndDragIn();
                if (shriek) shriek.SetParent(null, true);
                Object.Destroy(ghost.gameObject);
            }
        }
    }
}
