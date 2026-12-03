using HakoOnna.Rules;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HakoOnna.Tests.EditMode")]

namespace HakoOnna.Multiplayer
{
    public sealed partial class NetworkPlayer
    {
        private NetworkList<int> slots;
        // How many lie in each place (V1.4 3.8: keys and batteries stack); 0 for an empty one.
        private NetworkList<int> counts;
        private readonly NetworkVariable<int> selected = new(0, NetworkVariableReadPermission.Owner);
        private readonly NetworkVariable<bool> lampOn = new();
        private readonly NetworkVariable<Vector2> lampAngles = new();
        private Transform itemAnchor, gripPart, rightArm;
        private Vector3 gripLocal, restArmPosition;
        private Quaternion restArmRotation;
        private float approach, openTime;
        private Transform lampModel;
        private Light beam;
        private float beamDrop = .19f;

        private void Awake()
        {
            slots = new NetworkList<int>(null, NetworkVariableReadPermission.Owner);
            counts = new NetworkList<int>(null, NetworkVariableReadPermission.Owner);
        }

        // Server: the bag as the rules have it, to its owner. A bag picked up adds two places (rework 7.3).
        private void SyncBag()
        {
            while (slots.Count < explorer.Capacity) slots.Add(-1);
            while (counts.Count < slots.Count) counts.Add(0);
            for (int i = 0; i < slots.Count; i++)
            {
                int kind = (int?)explorer.Inventory[i] ?? -1, count = explorer.Count(i);
                if (slots[i] != kind) slots[i] = kind;
                if (counts[i] != count) counts[i] = count;
            }
            if (selected.Value >= slots.Count) selected.Value = 0;
            heldItem.Value = slots[selected.Value];
            if (!LampFree) lampOn.Value = false;
        }

        // The flashlight is in the left hand whatever the right one holds (the user, 2026-12-03: F switches it, and a
        // one-handed thing goes in the right hand beside it); it only has to be in the bag. A two-handed thing in hand
        // (the shotgun: ExplorerHands' HoldStyle.Gun, the left hand on the forend) puts it out.
        internal static bool TwoHanded(int kind) => kind == (int)ItemKind.Shotgun;

        // Server.
        private bool LampFree => explorer != null && explorer.Has(ItemKind.Flashlight) && !TwoHanded(heldItem.Value);

        private Transform Primitive(PrimitiveType type, string name, Transform parent, Vector3 scale)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.GetComponent<Renderer>().sharedMaterial = body.sharedMaterial;
            var collider = part.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            part.transform.SetParent(parent, false);
            part.transform.localScale = scale;
            return part.transform;
        }

        internal const string HeldLampResource = "Items/Flashlight_Held";

        private void InitializeEquipment()
        {
            rightArm = arms.transform.Find("RightArm");
            restArmPosition = rightArm.localPosition;
            restArmRotation = rightArm.localRotation;
            var palm = Primitive(PrimitiveType.Sphere, "Hand", rightArm, new Vector3(1.18f, .33f, .92f));
            palm.localPosition = Vector3.up * .93f;
            lampModel = new GameObject("Flashlight").transform;
            lampModel.SetParent(transform, false);
            // The art's flashlight (the user, 2026-12-01: no plain shapes without textures): the origin in the middle of
            // the straight barrel, +Z along the beam, the switch on +Y; the barrel is 4.1 cm across there (LampRadius)
            // and the head's rim is 15 cm ahead. Two plain cylinders stand in when the prefab is missing.
            var held = Resources.Load<GameObject>(HeldLampResource);
            if (held) Instantiate(held, lampModel, false).name = "Model";
            else
            {
                var barrel = Primitive(PrimitiveType.Cylinder, "Barrel", lampModel, new Vector3(LampRadius * 2f, .075f, LampRadius * 2f));
                barrel.localRotation = Quaternion.Euler(90, 0, 0);
                var finish = new MaterialPropertyBlock();
                finish.SetColor("_BaseColor", new Color(.12f, .14f, .16f));
                barrel.GetComponent<Renderer>().SetPropertyBlock(finish);
                var lens = Primitive(PrimitiveType.Cylinder, "Lens", lampModel, new Vector3(.065f, .018f, .065f));
                lens.localRotation = barrel.localRotation;
                lens.localPosition = Vector3.forward * .13f;
                finish.SetColor("_BaseColor", new Color(.72f, .79f, .83f));
                lens.GetComponent<Renderer>().SetPropertyBlock(finish);
            }
            var emitter = new GameObject("Beam").transform;
            emitter.SetParent(lampModel, false);
            emitter.localPosition = Vector3.forward * .155f;
            beam = emitter.gameObject.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.range = 30;
            beam.spotAngle = 70;
            beam.innerSpotAngle = 35;
            beam.intensity = 60;
            beam.color = new Color(1f, .95f, .84f);
            beam.shadows = LightShadows.Soft;
            beam.enabled = false;
            // A teammate's beam casts the local player's body shadow; one's own never does (OwnBodyLayer).
            if (!IsOwner) CastOwnBody(beam);
            // From the menu the match begins after the gate intro, where everyone switched their flashlight on.
            if (IsServer && session.LampsOnAtStart && heldItem.Value == (int)ItemKind.Flashlight) lampOn.Value = true;
        }

        private void ReadEquipmentKeys(Keyboard keyboard)
        {
            // 1–6, and 7 8 9 0 for the places a bag adds (Digit0 follows Digit9).
            for (var i = 0; i < slots.Count && i < 10; i++)
                if (keyboard[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame)
                    SelectSlotRpc(i, false);
            var scroll = Mouse.current?.scroll.ReadValue().y ?? 0;
            if (!Mapping && scroll != 0)
                SelectSlotRpc(scroll > 0 ? -1 : 1, true);
            // The flashlight is on F (the user, 2026-12-03; it was the right mouse button, and T before that). Not while
            // a container is open: there F takes the thing pointed at (NetworkPlayer.Search.cs).
            if (requested < 0 && keyboard.fKey.wasPressedThisFrame)
                ToggleLampRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SelectSlotRpc(int value, bool relative)
        {
            int size = slots.Count;
            if (size == 0) return;
            int slot = relative ? (selected.Value + Mathf.Clamp(value, -1, 1) + size) % size : value;
            if (slot < 0 || slot >= size || slot == selected.Value) return;
            selected.Value = slot;
            heldItem.Value = slots[slot];
            if (!LampFree) lampOn.Value = false;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ToggleLampRpc()
        {
            if (!LampFree) return;
            lampOn.Value = !lampOn.Value && LampHasCharge;
            // The switch clicks for everyone near, also on a flat battery (NetworkPlayer.ItemSounds.cs).
            ItemSoundRpc(ItemCue.LampClick);
        }

        // The flashlight shows in the left hand while it is on, and on one's own screen also while it is the thing in
        // hand (switched off, the right hand empty). Off and something else in hand, it is put away.
        private void UpdateEquipmentPose()
        {
            bool equipped = lampOn.Value || IsOwner && heldItem.Value == (int)ItemKind.Flashlight;
            lampModel.gameObject.SetActive(equipped);
            if (!equipped) return;
            var rotation = IsOwner ? playerCamera.transform.rotation :
                Quaternion.Euler(lampAngles.Value.x, lampAngles.Value.y, 0);
            var eye = IsOwner ? playerCamera.transform.position :
                ActingEye(transform.position + Vector3.up * CurrentEyeHeight);
            PlaceLamp(eye, rotation);
            PlaceBeam(eye, rotation);
            beam.enabled = lampOn.Value;
        }

        // The light source sits straight below the eye so that objects cast visible shadows (2026-11-26, after the
        // Source engine flashlight): 45 cm down when looking level at something far, back up to 19 cm when looking
        // down, when the thing in view is close, or when waist-high furniture is in the way. The model does not move.
        private void PlaceBeam(Vector3 eye, Quaternion rotation)
        {
            const float lowDrop = .45f, nearDrop = .19f, ahead = .30f, aim = 6f;
            const int mask = Physics.DefaultRaycastLayers;
            Vector3 forward = rotation * Vector3.forward, up = rotation * Vector3.up;
            float drop = Mathf.Lerp(lowDrop, nearDrop, Mathf.Clamp01(-forward.y));
            float seen = SightSphere(eye, .08f, forward, out var hit, 30f, mask, QueryTriggerInteraction.Ignore)
                ? hit.distance : 30f;
            var low = eye - up * drop + forward * ahead;
            var toAim = (eye + forward * aim - low).normalized;
            if (SightSphere(low - toAim * .2f, .2f, toAim, out var block, 2.7f, mask, QueryTriggerInteraction.Ignore))
                seen = Mathf.Min(seen, block.distance - .2f + ahead);
            drop = Mathf.Lerp(nearDrop, drop, Mathf.InverseLerp(.8f, 2f, seen));
            beamDrop = Mathf.Lerp(beamDrop, drop, 1f - Mathf.Exp(-10f * Time.deltaTime));
            var origin = eye - up * beamDrop + forward * ahead;
            if (SightRay(eye, (origin - eye).normalized, out _, Vector3.Distance(eye, origin), mask, QueryTriggerInteraction.Ignore))
                origin = eye - up * nearDrop + forward * ahead;
            beam.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(eye + forward * aim - origin, up));
        }

        private void PrepareInspection(Transform visual)
        {
            var root = visual.parent;
            var drawer = visual.Find("Drawer_2/ItemAnchor")?.parent;
            var grip = drawer ? drawer.Find("Handle") : root.Find("GrabAnchor");
            gripPart = drawer ?? visual.Find("Lid_Pivot") ?? visual.Find("Door_R_Pivot")
                ?? visual.Find("Door_Pivot") ?? visual.Find("Fusuma_R") ?? grip;
            gripLocal = gripPart.InverseTransformPoint(grip.position);
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == "ItemAnchor") { itemAnchor = child; break; }
            openTime = 0;
        }

        private void UpdateInspectionPose()
        {
            var camera = playerCamera.transform;
            var eye = transform.position + Vector3.up * CurrentEyeHeight;
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            approach = Mathf.MoveTowards(approach, requested >= 0 ? 1 : 0, Time.deltaTime * 3.5f);
            float weight = Mathf.SmoothStep(0, 1, approach);
            if (weight <= 0 || !gripPart)
            {
                camera.SetPositionAndRotation(eye, rotation);
                rightArm.localPosition = restArmPosition;
                rightArm.localRotation = restArmRotation;
                return;
            }
            if (Observing) openTime += Time.deltaTime;
            var grip = gripPart.TransformPoint(gripLocal);
            var focus = Vector3.Lerp(grip, itemAnchor.position + Vector3.up * .08f, Mathf.Clamp01(openTime * 2));
            // Over the yamabushi the view stays at standing height (NetworkPlayer.Corpse.cs): leaning in, the
            // flashlight burns the floor white.
            camera.position = IsCorpse(requested) ? eye : Vector3.Lerp(eye, InspectionPosition(eye, focus, itemAnchor, gripPart,
                Mathf.Clamp01(openTime * 2), gameObject.scene.GetPhysicsScene()), weight);
            var look = Quaternion.LookRotation(focus - camera.position);
            if (Observing && Mouse.current != null)
            {
                var pointer = Mouse.current.position.ReadValue();
                float x = Mathf.Clamp(pointer.x / Screen.width * 2 - 1, -1, 1);
                float y = Mathf.Clamp(pointer.y / Screen.height * 2 - 1, -1, 1);
                look *= Quaternion.Euler(-10 * y, 15 * x, 0);
            }
            camera.rotation = Quaternion.Slerp(rotation, look, weight);
            var rest = rightArm.parent.TransformPoint(restArmPosition);
            if (requested >= 0 && duration == 0)
            {
                // Let the arms swing on the approach, then reach once the feet are planted.
                float stride = Mathf.Sin(Time.time * 11) * .035f;
                rightArm.position = rest + camera.forward * stride;
                rightArm.localRotation = restArmRotation;
                return;
            }
            var shoulder = camera.TransformPoint(new Vector3(.19f, -.26f, .08f));
            var reach = Vector3.ClampMagnitude(grip - shoulder, .83f);
            float handWeight = weight * (1 - Mathf.SmoothStep(0, .85f, Mathf.Clamp01((openTime - .35f) * 3)));
            // The explorer model's right hand follows the same reach (NetworkPlayer.Explorer.cs).
            reachWeight = handWeight;
            reachGrip = grip;
            rightArm.position = Vector3.Lerp(rest, shoulder + reach - reach.normalized * .15f, handWeight);
            rightArm.rotation = Quaternion.Slerp(rightArm.parent.rotation * restArmRotation,
                Quaternion.FromToRotation(Vector3.up, reach.normalized), handWeight);
        }

        internal static Vector3 InspectionPosition(Vector3 eye, Vector3 focus, Transform anchor, Transform movingPart,
            float opened, PhysicsScene physics)
        {
            var offset = focus - eye;
            var destination = eye + offset.normalized * Mathf.Clamp(offset.magnitude - .5f, 0, .48f);
            bool drawer = anchor.parent == movingPart;
            if (drawer || movingPart.name == "Lid_Pivot")
            {
                // Look over the front edge as the tray extends or the lid lifts.
                var cabinet = movingPart.parent;
                var above = anchor.position + cabinet.forward * .17f;
                above.y = drawer ? Mathf.Max(eye.y - .25f, anchor.position.y + .72f)
                    : Mathf.Max(eye.y, movingPart.position.y + .45f);
                destination = Vector3.Lerp(destination, above, Mathf.SmoothStep(0, 1, opened));
            }
            var direction = (destination - eye).normalized;
            float lean = Vector3.Distance(eye, destination);
            if (physics.SphereCast(eye, .10f, direction, out var hit, lean,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                lean = Mathf.Max(0, hit.distance - .03f);
            return eye + direction * lean;
        }

        private int hotbarSeen, hotbarHand = -1;
        private float hotbarLit;

        // The bag along the bottom: a small picture of each thing with its name under it, the one in hand on a stain
        // of blood. The others stand back a few seconds after the bag last changed.
        private void DrawHotbar()
        {
            int places = Mathf.Max(1, slots.Count);
            float width = Mathf.Min(HudSkin.Px(104), (Screen.width - 12f) / places);
            float left = (Screen.width - width * places) / 2, top = Screen.height - HudSkin.Px(116);
            int seen = selected.Value;
            for (int i = 0; i < slots.Count; i++) seen = seen * 31 + slots[i] * 16 + (i < counts.Count ? counts[i] : 0);
            if (seen != hotbarSeen)
            {
                hotbarSeen = seen;
                hotbarLit = Time.unscaledTime + 4f;
            }
            if (selected.Value != hotbarHand)
            {
                if (hotbarHand >= 0) UiSound.Play(UiSound.Cue.Slot);
                hotbarHand = selected.Value;
            }
            float rest = Mathf.Lerp(.55f, 1f, Mathf.Clamp01(hotbarLit - Time.unscaledTime));
            for (int i = 0; i < slots.Count; i++)
            {
                var place = new Rect(left + i * width, top, width, HudSkin.Px(98));
                HudSkin.Slot(place, i + 1,
                    slots[i] < 0 ? null : i < counts.Count && counts[i] > 1
                        ? UiText.Item((ItemKind)slots[i]) + " \u00d7" + counts[i] : UiText.Item((ItemKind)slots[i]),
                    slots[i] < 0 ? null : HudSkin.Icon((ItemKind)slots[i]), i == selected.Value, rest);
                // The flashlight's charge, and a thing's wait (NetworkPlayer.ItemWaits.cs).
                if (slots[i] >= 0) DrawSlotState(place, (ItemKind)slots[i], i == selected.Value, rest);
            }
        }
    }
}
