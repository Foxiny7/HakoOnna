using System.Collections.Generic;
using HakoOnna.Art;
using UnityEngine;
using UnityEngine.Rendering;

namespace HakoOnna.Multiplayer
{
    // One's own reflection (art: PlanarReflections). The owner's screen draws only the first-person arms, carried by
    // the camera, and an upright body that casts nothing but a shadow. A mirror or still water showing that would show
    // two arms floating in the air, so for the reflection's own render the two are swapped: the whole body is drawn
    // where the pawn stands, lit like everything else, and the first-person arms are left out. The flashlight stays:
    // the body's left hand is on it already (PlaceHands). Picture only.
    public sealed partial class NetworkPlayer
    {
        private struct MirrorPart
        {
            public Renderer part;
            public bool enabled, off;
            public ShadowCastingMode shadows;
            public uint layers;
        }

        private bool mirrorHooked;
        private readonly List<MirrorPart> mirrorBody = new List<MirrorPart>();
        private readonly List<Renderer> mirrorArms = new List<Renderer>();

        // BuildVisual, on the owner.
        private void HookMirror()
        {
            mirrorBody.Clear();
            mirrorArms.Clear();
            if (!IsOwner || !bodyShadow || !visual) return;
            foreach (var part in bodyShadow.GetComponentsInChildren<Renderer>(true))
                mirrorBody.Add(new MirrorPart { part = part });
            foreach (var part in visual.GetComponentsInChildren<Renderer>(true))
                if (!lampModel || !part.transform.IsChildOf(lampModel)) mirrorArms.Add(part);
            if (mirrorHooked) return;
            PlanarReflections.BeforeRender += ShowBodyInMirror;
            PlanarReflections.AfterRender += HideBodyAfterMirror;
            mirrorHooked = true;
        }

        // DestroyVisual.
        private void UnhookMirror()
        {
            mirrorBody.Clear();
            mirrorArms.Clear();
            if (!mirrorHooked) return;
            PlanarReflections.BeforeRender -= ShowBodyInMirror;
            PlanarReflections.AfterRender -= HideBodyAfterMirror;
            mirrorHooked = false;
        }

        private void ShowBodyInMirror(Camera viewer)
        {
            if (viewer != playerCamera) return;
            for (int i = 0; i < mirrorBody.Count; i++)
            {
                var entry = mirrorBody[i];
                if (!entry.part) continue;
                entry.enabled = entry.part.enabled;
                entry.off = entry.part.forceRenderingOff;
                entry.shadows = entry.part.shadowCastingMode;
                entry.layers = entry.part.renderingLayerMask;
                mirrorBody[i] = entry;
                entry.part.enabled = true;
                // The parts of the thing in hand that cast no shadow (glass, the photo) are not drawn on this copy at
                // all (ExplorerHands.Dress); in the reflection they are.
                entry.part.forceRenderingOff = false;
                entry.part.shadowCastingMode = ShadowCastingMode.On;
                entry.part.renderingLayerMask = 1u | OwnBodyLayer;
            }
            foreach (var part in mirrorArms)
                if (part) part.forceRenderingOff = true;
        }

        private void HideBodyAfterMirror(Camera viewer)
        {
            if (viewer != playerCamera) return;
            foreach (var entry in mirrorBody)
            {
                if (!entry.part) continue;
                entry.part.enabled = entry.enabled;
                entry.part.forceRenderingOff = entry.off;
                entry.part.shadowCastingMode = entry.shadows;
                entry.part.renderingLayerMask = entry.layers;
            }
            foreach (var part in mirrorArms)
                if (part) part.forceRenderingOff = false;
        }
    }
}
