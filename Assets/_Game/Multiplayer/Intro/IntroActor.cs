using System.Collections.Generic;
using HakoOnna.Art;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // One explorer in the gate intro (GateIntro): their model where the intro puts them each frame, walking or standing
    // as the match's controller plays it, the head and upper body turned to what they look at, the flashlight in the left
    // hand held as in the match, and, for whoever opens the gate, the right hand on the leaf or the ring. Picture only.
    [DefaultExecutionOrder(50)]   // LateUpdate after ExplorerVisual's (-100), which poses the body first
    internal sealed class IntroActor : MonoBehaviour
    {
        // Held as the match holds a teammate's flashlight: off the left elbow at the ribs, the forearm toward the aim,
        // the hand closed round the barrel from below, thumb on top.
        private static readonly Vector3 LampElbow = new Vector3(-.08f, -.46f, .08f);
        private const float LampForearm = .22f;
        // The hand in the lamp's own frame (+Z along the beam): fingers up over the barrel's right side, and where the
        // barrel lies in the hand (this far along the fingers from the Hand bone and this far under it).
        private static readonly Quaternion LampGrip = Quaternion.LookRotation(new Vector3(.6f, -.3f, .74f), new Vector3(-.5f, -.85f, .06f));
        private const float GripAt = -.02f, GripAlong = .092f, GripUnder = .034f;
        private const float GripCurl = 1.15f, GripThumb = 1f;
        private static Vector3 LampWrist => Vector3.forward * GripAt - LampGrip * new Vector3(0f, -GripUnder, GripAlong);
        // The match's beam (NetworkPlayer.InitializeEquipment).
        private const float BeamIntensity = 60f, BeamRange = 30f, BeamAngle = 70f, BeamInner = 35f;
        private static readonly Color BeamColour = new Color(1f, .95f, .84f);
        // 【建议】 The turn to what they look at, shared from the lower back up (spine, chest, neck, head), and at most this far.
        private static readonly float[] TurnShare = { .15f, .2f, .25f, .4f }, TiltShare = { .05f, .1f, .3f, .55f };
        private const float MaxTurn = 75f, MaxUp = 35f, MaxDown = 45f, LookEase = 6f;
        // 【建议】 The beam a little below the look, never more than this far round from the body; switched off, the
        // flashlight hangs pointing at the ground this far ahead.
        private const float AimBelow = 10f, MaxAimTurn = 55f, OffDown = 50f;
        // Steps as the match spaces them (NetworkPlayer.Footsteps), a little louder.
        private const float StepEvery = 1.12f, StepVolume = .16f;

        internal ExplorerVisual Visual { get; private set; }
        internal int Seat { get; private set; }
        // Set by GateIntro every frame.
        internal Vector3 LookAt;
        internal Vector3 AimAt;
        internal float AimWeight;            // 0 = the beam goes along the look, 1 = at AimAt
        internal bool LampOn;
        internal Vector3 RightWrist, RightElbow;
        internal Quaternion RightTurn = Quaternion.identity;
        internal float RightWeight, RightCurl;

        private Transform lamp;
        private Light beam;
        private readonly Transform[] bones = new Transform[4];
        private Vector3 lookDirection;
        private bool lookSet, placed, hidden;
        private AudioSource steps;
        private HouseFoley foley;
        private float toStep = .2f;
        private bool leftFoot;
        private readonly List<Renderer> shown = new List<Renderer>();

        internal Vector3 LampPosition => lamp ? lamp.position : transform.position + Vector3.up;
        internal Vector3 EyePosition => Visual && Visual.Eyes ? Visual.Eyes.position : transform.position + Vector3.up * ExplorerVisual.CameraHeight;

        internal static IntroActor Spawn(int seat, Transform parent, HouseFoley foley)
        {
            var holder = new GameObject("IntroActor_" + ExplorerVisual.Names[seat]);
            holder.transform.SetParent(parent, false);
            var actor = holder.AddComponent<IntroActor>();
            actor.Build(seat, foley);
            return actor;
        }

        private void Build(int seat, HouseFoley houseFoley)
        {
            Seat = seat;
            foley = houseFoley;
            Visual = ExplorerVisual.Spawn(ExplorerVisual.Names[seat], transform);
            Visual.SetFirstPerson(false);
            var animator = Visual.Animator;
            if (animator)
            {
                bones[0] = animator.GetBoneTransform(HumanBodyBones.Spine);
                bones[1] = animator.GetBoneTransform(HumanBodyBones.Chest);
                bones[2] = animator.GetBoneTransform(HumanBodyBones.Neck);
                bones[3] = animator.GetBoneTransform(HumanBodyBones.Head);
                // Each from its own point in the standing clip, so no two breathe in step.
                if (animator.runtimeAnimatorController) animator.Play(ExplorerVisual.StateStand, 0, Random.value);
            }
            var prefab = Resources.Load<GameObject>("Menu/Flashlight");
            if (prefab)
            {
                lamp = Instantiate(prefab, transform, false).transform;
                lamp.name = "Flashlight";
                beam = lamp.GetComponentInChildren<Light>(true);
                if (beam)
                {
                    beam.intensity = BeamIntensity;
                    beam.range = BeamRange;
                    beam.spotAngle = BeamAngle;
                    beam.innerSpotAngle = BeamInner;
                    beam.color = BeamColour;
                    beam.shadows = LightShadows.Soft;
                    beam.enabled = false;
                }
            }
            else Debug.LogWarning("[GateIntro] No flashlight (Resources/Menu/Flashlight): " + ExplorerVisual.Names[seat] + "'s hand is empty.");
            steps = HouseFoley.Source(gameObject, 1f);
            foreach (var part in GetComponentsInChildren<Renderer>(true))
                if (part.enabled) shown.Add(part);
        }

        // GateIntro, in Update: where they stand and which way they face. `snap`: a jump in the intro's time (a skip),
        // so no walking speed and no easing of the look.
        internal void Place(Vector3 position, float facing, bool snap, float dt)
        {
            var velocity = placed && !snap && dt > 1e-4f ? (position - transform.position) / dt : Vector3.zero;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, facing, 0f));
            placed = true;
            if (snap) lookSet = false;
            Visual.Animate(velocity, false, true, 0f, dt);
            Steps(velocity, dt);
        }

        // Out of sight (the camera flying into this player's own eyes); the beam stays on.
        internal bool Hidden
        {
            get => hidden;
            set
            {
                if (hidden == value) return;
                hidden = value;
                foreach (var part in shown)
                    if (part) part.enabled = !value;
            }
        }

        private void Steps(Vector3 velocity, float dt)
        {
            velocity.y = 0f;
            float moved = velocity.magnitude * dt;
            if (moved < 1e-4f)
            {
                toStep = .2f;
                return;
            }
            toStep -= moved;
            if (toStep > 0f) return;
            toStep += StepEvery;
            leftFoot = !leftFoot;
            if (foley == null || !steps) return;
            steps.pitch = leftFoot ? .96f : 1.04f;
            steps.volume = StepVolume;
            steps.clip = foley.Step(foley.SurfaceAt(transform.position), leftFoot);
            if (steps.clip) steps.Play();
        }

        private void LateUpdate()
        {
            if (!Visual) return;
            float dt = Time.unscaledDeltaTime;
            Look(dt);
            HoldLamp();
            if (RightWeight > 0f)
            {
                Visual.PlaceHand(false, RightWrist, RightTurn, RightElbow, Mathf.Clamp01(RightWeight));
                if (RightCurl > 0f) Visual.GripHand(false, RightCurl * Mathf.Clamp01(RightWeight), .8f * Mathf.Clamp01(RightWeight));
            }
        }

        // The body and head turned to LookAt, eased, on top of the clip.
        private void Look(float dt)
        {
            var head = bones[3];
            if (!head) return;
            var want = LookAt - head.position;
            if (want.sqrMagnitude < 1e-4f) return;
            want.Normalize();
            lookDirection = lookSet ? Vector3.Slerp(lookDirection, want, 1f - Mathf.Exp(-LookEase * dt)) : want;
            lookSet = true;
            var up = Vector3.up;
            var flat = Vector3.ProjectOnPlane(lookDirection, up);
            float turn = flat.sqrMagnitude > 1e-6f
                ? Mathf.Clamp(Vector3.SignedAngle(transform.forward, flat, up), -MaxTurn, MaxTurn) : 0f;
            float lift = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(lookDirection.y, -1f, 1f)) * Mathf.Rad2Deg, -MaxDown, MaxUp);
            var right = Quaternion.AngleAxis(turn, up) * transform.right;
            for (int i = 0; i < bones.Length; i++)
            {
                if (!bones[i]) continue;
                bones[i].rotation = Quaternion.AngleAxis(turn * TurnShare[i], up) *
                                    Quaternion.AngleAxis(-lift * TiltShare[i], right) * bones[i].rotation;
            }
        }

        private void HoldLamp()
        {
            if (!lamp) return;
            var eye = EyePosition;
            Vector3 aim;
            if (!LampOn || !lookSet) aim = Quaternion.AngleAxis(OffDown, transform.right) * transform.forward;
            else
            {
                var side = Vector3.Cross(Vector3.up, lookDirection);
                aim = side.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis(AimBelow, side.normalized) * lookDirection : lookDirection;
                if (AimWeight > 0f)
                {
                    // From the elbow, where the forearm starts, so that the beam itself meets the point: from the eyes it
                    // passed half a metre under a ring he was holding (the first intro shots, 2026-12-01).
                    var turned = Quaternion.Euler(0f, Quaternion.LookRotation(aim).eulerAngles.y, 0f);
                    var to = AimAt - (eye + turned * LampElbow);
                    if (to.sqrMagnitude > 1e-4f) aim = Vector3.Slerp(aim, to.normalized, Mathf.Clamp01(AimWeight));
                }
            }
            var flat = Vector3.ProjectOnPlane(aim, Vector3.up);
            if (flat.sqrMagnitude > 1e-6f)
            {
                float round = Vector3.SignedAngle(transform.forward, flat, Vector3.up);
                if (Mathf.Abs(round) > MaxAimTurn)
                    aim = Quaternion.AngleAxis(Mathf.Sign(round) * MaxAimTurn - round, Vector3.up) * aim;
            }
            var turn = Quaternion.LookRotation(aim);
            var level = Quaternion.Euler(0f, turn.eulerAngles.y, 0f);
            var at = eye + level * LampElbow + turn * (Vector3.forward * LampForearm);
            lamp.SetPositionAndRotation(at, turn);
            if (beam) beam.enabled = LampOn;
            Visual.PlaceHand(true, at + turn * LampWrist, turn * LampGrip, turn * new Vector3(-1f, -1f, -.5f));
            Visual.GripHand(true, GripCurl, GripThumb);
        }
    }
}
