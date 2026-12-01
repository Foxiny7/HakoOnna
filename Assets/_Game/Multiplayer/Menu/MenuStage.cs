using HakoOnna.Art;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HakoOnna.Multiplayer
{
    // The main menu and the room are filmed live outside the front gate (UI proposal 3.1, 3.3 and 10.7): a fixed camera
    // on the village road with a slight handheld drift, the five explorers spread out in front of the gate, each busy
    // with something of their own (MenuActor), lit from the side by the head lamps of their car, which is part of the
    // house scene, parked on the road east of the gate (CarVisual), and from the other side by a cool fill, as if the
    // moon were out. The room has a framing of its own, so the five stand
    // between its texts on the left and its seat list on the right; the camera glides over when the room opens. In the
    // room, the one on the card looks at the camera and gets a rim light, and whoever's seat is taken nods. When the
    // match begins, all of it goes, the car's lamps go dark and the fog closes in again.
    internal sealed class MenuStage : MonoBehaviour
    {
        // 【建议】 Placed from the front gate (Gate_Main) in world axes; the gate opens south (-Z) onto the road, which
        // runs east-west from 0.5 m to 4.1 m out, then a 1.5 m verge. Planned on paper so nobody hides anybody and the
        // car's beams light them from the side, then tuned on the menu shots (GameMenu.Shots). The main menu looks up
        // the road from the south-east, the menu on the left; the room looks from further east, so the five fall
        // between its texts and its seat list.
        private static readonly Vector3 MainFromGate = new Vector3(2.5f, 1.6f, -9f), RoomFromGate = new Vector3(5f, 1.6f, -7.5f);
        // Pitch as Unity counts it: positive looks down.
        private const float MainYaw = -24f, RoomYaw = -44f, CameraPitch = 4f, FieldOfView = 40f;
        private const float GlideTime = 1.8f;
        // The five in ExplorerVisual.Names order (= seats): where each is, which way they face (0 = north, toward the gate),
        // and what they are doing.
        private static readonly Vector3[] Spots =
        {
            new Vector3(.41f, 0f, -1.36f),  // Daisuke, at the gate with the flashlight, his back to the camera
            new Vector3(-1.25f, 0f, -.66f), // Miho, kneeling in front of the left leaf with her camera, side-on
            new Vector3(.48f, 0f, -3.3f),   // Kenta, the car side of Yuka, half turned away from her
            new Vector3(-.49f, 0f, -3.37f), // Yuka, in the middle of the road, telling him about the house
            new Vector3(2.58f, 0f, -3.37f), // Naoki, leaning on the car's front corner, out of the beams
        };
        // Kenta at 205: half turned away from Yuka (she is 65° to his right), so the cameras see his front, not his back.
        private static readonly float[] Facing = { 15f, 70f, 205f, 86f, 260f };
        private static readonly MenuActor.Role[] Roles =
            { MenuActor.Role.Torch, MenuActor.Role.Photographer, MenuActor.Role.Doubter, MenuActor.Role.Talker, MenuActor.Role.Leaner };
        internal const int DaisukeSeat = 0, MihoSeat = 1, KentaSeat = 2, YukaSeat = 3;
        // Without the menu controller (ExplorerMenuPoses not built): the match's standing clip on all five, each from
        // its own point and at its own pace.
        private static readonly float[] IdlePhase = { 0f, .37f, .71f, .18f, .54f };
        private static readonly float[] IdlePace = { 1f, .93f, 1.06f, .97f, 1.04f };
        // 【建议】 Lighter fog while the menu is up: at the match's density the car, 7 m and more from the camera, is all but
        // black, and at .1 the gate (9 m) still lost half its light. Put back when the last stage goes.
        private const float MenuFog = .06f;
        // 【建议】 A cool fill from high on the camera's left, as if the moon were out: without it only what the car's lamps
        // reach can be seen, and Miho at the gate not at all. No shadows; it lights the five and the gate, little beyond.
        private static readonly Vector3 FillFromGate = new Vector3(-5f, 5.5f, -9f), FillAtGate = new Vector3(.3f, .8f, -1.8f);
        private static readonly Color FillColour = new Color(.55f, .65f, 1f);
        private const float FillIntensity = 40f, FillRange = 22f, FillAngle = 60f;
        // 【建议】 The menu's exposure (post exposure; the match's is .6, AtmosphereBuilder). More fill rather than more
        // exposure: the fill brightens the five and the gate, the exposure everything, the car's lamps too.
        private const float MenuExposure = .7f;
        private static int live;
        private static float fogBefore;
        // 【建议】 A glow round the brightest pixels, the car's lit head lamps, for the menu only. The cameras render
        // without HDR, so the game's own bloom (threshold 1) never fires.
        private const float GlowThreshold = .8f, GlowIntensity = 1.6f, GlowScatter = .7f, GlowPriority = 50f;
        private static readonly Color RimColour = new Color(.72f, .8f, 1f);
        private const float RimIntensity = 14f;

        private Camera view;
        private Vector3 gate;
        private readonly Transform[] holders = new Transform[ExplorerVisual.Names.Length];
        private readonly ExplorerVisual[] people = new ExplorerVisual[ExplorerVisual.Names.Length];
        private readonly MenuActor[] actors = new MenuActor[ExplorerVisual.Names.Length];
        private readonly sbyte[] seated = { -1, -1, -1, -1, -1 };
        private Light rim;
        private CarVisual car;
        private VolumeProfile glow;
        private bool counted;
        private int highlighted = -1;
        private bool roomFraming;
        private float glide;

        internal Camera View => view;
        internal Vector3 Gate => gate;

        internal static MenuStage Create(LocalSession session)
        {
            var gateObject = GameObject.Find("Gate_Main");
            if (!gateObject)
            {
                Debug.LogWarning("[MenuStage] No Gate_Main in the house: the menu has no picture behind it.");
                return null;
            }
            var stage = new GameObject("MenuStage").AddComponent<MenuStage>();
            stage.Build(gateObject.transform.position, session);
            return stage;
        }

        private void Build(Vector3 gatePosition, LocalSession session)
        {
            gate = new Vector3(gatePosition.x, 0f, gatePosition.z);
            var cameraObject = new GameObject("MenuCamera", typeof(Camera), typeof(AudioListener));
            cameraObject.transform.SetParent(transform, false);
            view = cameraObject.GetComponent<Camera>();
            view.allowHDR = false;
            view.nearClipPlane = .05f;
            view.farClipPlane = 600f;
            view.fieldOfView = FieldOfView;
            view.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            PlaceCamera(Quaternion.identity);
            if (session && session.Foley != null) cameraObject.AddComponent<HouseAmbience>().Begin(session.Foley);

            if (live++ == 0) fogBefore = RenderSettings.fogDensity;
            counted = true;
            RenderSettings.fogDensity = MenuFog;
            car = CarVisual.Find();
            if (car) car.SetLights(true);
            else Debug.LogWarning("[MenuStage] No car (CarVisual) outside the gate: nothing lights the group.");
            glow = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = glow.Add<Bloom>();
            bloom.threshold.Override(GlowThreshold);
            bloom.intensity.Override(GlowIntensity);
            bloom.scatter.Override(GlowScatter);
            glow.Add<ColorAdjustments>().postExposure.Override(MenuExposure);
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = GlowPriority;
            volume.sharedProfile = glow;
            rim = Spot("RimLight", gate, gate, RimColour, RimIntensity, 6f, 38f);
            rim.enabled = false;
            Spot("FillLight", gate + FillFromGate, gate + FillAtGate, FillColour, FillIntensity, FillRange, FillAngle);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            inspect = Spot("InspectLight", gate, gate, new Color(1f, .97f, .92f), InspectIntensity, 10f, 50f);
            inspect.enabled = false;
#endif

            var poses = ExplorerMenuPoses.Load();
            if (!poses) Debug.LogWarning("[MenuStage] No menu poses (" + ExplorerMenuPoses.ControllerResource + "): the five just stand.");
            for (int i = 0; i < people.Length; i++)
            {
                var holder = new GameObject("Explorer_" + ExplorerVisual.Names[i]).transform;
                holder.SetParent(transform, false);
                holder.position = gate + Spots[i];
                holder.rotation = Quaternion.Euler(0f, Facing[i], 0f);
                holders[i] = holder;
                people[i] = ExplorerVisual.Spawn(ExplorerVisual.Names[i], holder);
            }
            // After all five are there: each actor looks at the others from its first frame.
            for (int i = 0; i < people.Length; i++)
            {
                actors[i] = MenuActor.Add(people[i], poses, Roles[i], this);
                var animator = people[i] ? people[i].Animator : null;
                if (actors[i] || !animator || !animator.runtimeAnimatorController) continue;
                animator.Play(ExplorerVisual.StateStand, 0, IdlePhase[i]);
                animator.speed = IdlePace[i];
            }
        }

        private Light Spot(string name, Vector3 at, Vector3 target, Color colour, float intensity, float range, float angle)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.position = at;
            if (target != at) light.transform.rotation = Quaternion.LookRotation(target - at);
            light.type = LightType.Spot;
            light.color = colour;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * .55f;
            light.shadows = LightShadows.None;
            return light;
        }

        // The explorer the player is looking at in the room (a seat, or -1 for none).
        internal void Highlight(int seat) => highlighted = seat >= 0 && seat < people.Length ? seat : -1;

        // Whether someone sits in an explorer's seat. When a seat is taken, that explorer nods; the first call for a
        // seat only notes how it stands, so opening the room does not set off everyone already seated.
        internal void Taken(int seat, bool taken)
        {
            if (seat < 0 || seat >= seated.Length) return;
            bool wasFree = seated[seat] == 0;
            seated[seat] = (sbyte)(taken ? 1 : 0);
            if (wasFree && taken && actors[seat]) actors[seat].Nod();
        }

        // The room's framing (true) or the main menu's; the camera glides between them.
        internal void Frame(bool room) => roomFraming = room;

        // Just above an explorer's head, for the name of whoever took them.
        internal bool Head(int seat, out Vector3 position)
        {
            position = default;
            if (seat < 0 || seat >= people.Length || !people[seat] || !people[seat].Head) return false;
            position = people[seat].Head.position + Vector3.up * .32f;
            return true;
        }

        // Where an explorer's head is (standing height if the model is missing).
        internal Vector3 HeadPoint(int seat)
        {
            if (seat >= 0 && seat < people.Length && people[seat] && people[seat].Head) return people[seat].Head.position;
            return seat >= 0 && seat < holders.Length && holders[seat] ? holders[seat].position + Vector3.up * 1.55f : gate + Vector3.up * 1.5f;
        }

        // Between Yuka and Kenta, at head height: where the others look when they look at the group.
        internal Vector3 TalkPoint => (HeadPoint(KentaSeat) + HeadPoint(YukaSeat)) * .5f;

        // What Daisuke's flashlight is on (the middle of the gate if he has none): Miho photographs it.
        internal Vector3 TorchSpot => actors[DaisukeSeat] ? actors[DaisukeSeat].Spot : gate + new Vector3(.4f, 1.4f, -.05f);

        private void PlaceCamera(Quaternion drift)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // (The first call comes from Build, before the lights are made.)
            bool close = closeUp >= 0 && holders[closeUp];
            if (inspect) inspect.enabled = close;
            if (close && inspect)
            {
                // Development: one of the five from the main camera's side, close, with a light from beside the
                // camera so the pose can be judged.
                var person = holders[closeUp].position;
                var chest = new Vector3(person.x, HeadPoint(closeUp).y - .45f, person.z);
                var away = gate + MainFromGate - person;
                away.y = 0f;
                away = Quaternion.Euler(0f, closeOrbit, 0f) * away;
                var at = chest + away.normalized * 2.6f + Vector3.up * .15f;
                view.transform.SetPositionAndRotation(at, Quaternion.LookRotation(chest - at));
                view.fieldOfView = 30f;
                var lamp = at + Vector3.up * .5f - view.transform.right * .6f;
                inspect.transform.SetPositionAndRotation(lamp, Quaternion.LookRotation(chest - lamp));
                return;
            }
#endif
            float s = Mathf.SmoothStep(0f, 1f, glide);
            view.transform.position = gate + Vector3.Lerp(MainFromGate, RoomFromGate, s);
            view.transform.rotation = Quaternion.Euler(CameraPitch, Mathf.LerpAngle(MainYaw, RoomYaw, s), 0f) * drift;
            view.fieldOfView = FieldOfView;
        }

        private void Update()
        {
            glide = Mathf.MoveTowards(glide, roomFraming ? 1f : 0f, Time.unscaledDeltaTime / GlideTime);
            // A hand-held camera that stays put: a drift of a few tenths of a degree.
            float t = Time.unscaledTime;
            var drift = new Vector3((Mathf.PerlinNoise(t * .21f, 3.7f) - .5f) * .5f, (Mathf.PerlinNoise(9.2f, t * .17f) - .5f) * .7f, 0f);
            PlaceCamera(Quaternion.Euler(drift));

            for (int i = 0; i < people.Length; i++)
            {
                if (!people[i]) continue;
                if (actors[i]) actors[i].Highlighted = i == highlighted;
                else people[i].Animate(Vector3.zero, false, true, 0f);
            }

            rim.enabled = highlighted >= 0 && holders[highlighted];
            if (rim.enabled)
            {
                // Behind and above them as the camera sees it, so their outline lights up.
                var person = holders[highlighted].position;
                var away = person - view.transform.position;
                away.y = 0f;
                away = away.sqrMagnitude > .01f ? away.normalized : Vector3.forward;
                rim.transform.position = person + away * 1.3f + Vector3.up * 2.5f;
                rim.transform.rotation = Quaternion.LookRotation(HeadPoint(highlighted) - Vector3.up * .35f - rim.transform.position);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const float InspectIntensity = 4f;
        private Light inspect;
        private int closeUp = -1;
        private float closeOrbit;
        private readonly System.Collections.Generic.List<Renderer> hidden = new System.Collections.Generic.List<Renderer>();

        // Development (GameMenu.Shots): the camera close on one of the five (-1 back to the framing), turned this many
        // degrees about them from the main camera's side (positive clockwise from above), the other four hidden meanwhile;
        // a picture now.
        internal void CloseUp(int seat, float orbit = 0f)
        {
            foreach (var r in hidden)
                if (r) r.enabled = true;
            hidden.Clear();
            closeUp = seat >= 0 && seat < holders.Length ? seat : -1;
            closeOrbit = orbit;
            if (closeUp < 0) return;
            for (int i = 0; i < holders.Length; i++)
            {
                if (i == closeUp || !holders[i]) continue;
                foreach (var r in holders[i].GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled) continue;
                    r.enabled = false;
                    hidden.Add(r);
                }
            }
        }
        internal void TakePhoto()
        {
            if (actors[MihoSeat]) actors[MihoSeat].TakePhoto();
        }
        internal bool Flashing => actors[MihoSeat] && actors[MihoSeat].Flashing;
        internal bool Photographing => actors[MihoSeat] && actors[MihoSeat].Photographing;
        internal bool HasPhotographer => actors[MihoSeat];
#endif

        internal void End() => Destroy(gameObject);

        // The gate intro (GateIntro) takes over at black: this stage goes, but the car's lamps stay lit (the intro puts
        // them out when the gate slams) and the intro brings the fog back itself, ending on `matchFog`.
        internal void EndForIntro(out float matchFog)
        {
            matchFog = counted && live == 1 ? fogBefore : RenderSettings.fogDensity;
            car = null;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (glow) Destroy(glow);
            if (!counted || --live > 0) return;
            RenderSettings.fogDensity = fogBefore;
            if (car) car.SetLights(false);
        }
    }
}
