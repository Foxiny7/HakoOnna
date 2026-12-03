using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // The front gate during a match (the safe route: safe -> gate key -> gate). Locked, it only rattles when someone
    // tries it, like the garden's glass doors. The gate key unlocks it once and for all: the two leaves swing in to
    // the forecourt and stay open, and whoever walks out through them has left the house (NetworkPlayer.Gate.cs).
    // Picture and sound only; the server decides (LocalSession.Tell). The leaves are the scene's two scaled boxes,
    // turned about their outer edges the way the gate intro turns them (GateIntro.Hinge).
    internal sealed class HouseGate : MonoBehaviour
    {
        // 【占位】 How far the leaves stand open (degrees, inward), how long they take, and the rattle of a locked gate.
        private const float OpenAngle = 96f, OpenSeconds = 2.2f, RattleSeconds = .45f, RattleAngle = 1.6f;

        private Transform left, right;
        private Vector3 leftClosed, rightClosed, leftHinge, rightHinge;
        private Quaternion leftRest, rightRest;
        private float opened, rattle = -1f;
        private AudioSource voice;

        internal bool Unlocked { get; private set; }
        // Wide enough to walk through.
        internal bool Passable => Unlocked && opened > .8f;
        // The middle of the gateway on the ground, and the way out of it (to the road).
        internal Vector3 Threshold => transform.position;
        internal Vector3 Outward => -transform.forward;
        internal float HalfWidth { get; private set; } = 1.2f;

        private void Awake()
        {
            left = transform.Find("GateDoor_L");
            right = transform.Find("GateDoor_R");
            if (left) Hinge(left, -1f, out leftClosed, out leftRest, out leftHinge);
            if (right) Hinge(right, 1f, out rightClosed, out rightRest, out rightHinge);
            if (left && right) HalfWidth = (left.localScale.x + right.localScale.x) * .5f;
            // The sound comes from the middle of the leaves, not from the ground under them.
            var mouth = new GameObject("GateSound");
            mouth.transform.SetParent(transform, false);
            mouth.transform.localPosition = Vector3.up * 1.5f;
            voice = HouseFoley.Source(mouth, 1f);
            voice.maxDistance = 30f;
        }

        private static void Hinge(Transform leaf, float side, out Vector3 closed, out Quaternion rest, out Vector3 hinge)
        {
            closed = leaf.localPosition;
            rest = leaf.localRotation;
            var size = leaf.localScale;
            hinge = closed + new Vector3(side * size.x * .5f, 0f, size.z * .5f);
        }

        internal bool Holds(Transform hit) => hit && hit.IsChildOf(transform);

        internal void ResetMatch() => SetUnlockedImmediate(false);

        internal void SetUnlockedImmediate(bool unlocked)
        {
            Unlocked = unlocked;
            opened = unlocked ? 1f : 0f;
            rattle = -1f;
            Pose();
        }

        internal void Unlock()
        {
            if (Unlocked) return;
            Unlocked = true;
            Play("GateCreak", .8f);
        }

        internal void Rattle()
        {
            if (Unlocked) return;
            rattle = 0f;
            Play("GateRattle", .8f);
        }

        // The endings swing the gate themselves (EndingCinematic): 0 shut, 1 as far as it opens.
        internal void Show(float amount)
        {
            opened = Mathf.Clamp01(amount);
            rattle = -1f;
            Pose();
        }

        private void Play(string clip, float volume)
        {
            var sound = Resources.Load<AudioClip>("Intro/" + clip);
            if (sound && voice) voice.PlayOneShot(sound, volume);
        }

        private void Update()
        {
            float target = Unlocked ? 1f : 0f;
            bool moved = !Mathf.Approximately(opened, target) || rattle >= 0f;
            if (!moved) return;
            opened = Mathf.MoveTowards(opened, target, Time.deltaTime / OpenSeconds);
            if (rattle >= 0f && (rattle += Time.deltaTime) > RattleSeconds) rattle = -1f;
            Pose();
        }

        private void Pose()
        {
            float shake = rattle < 0f ? 0f
                : RattleAngle * Mathf.Sin(rattle * 60f) * (1f - rattle / RattleSeconds);
            float angle = OpenAngle * Mathf.SmoothStep(0f, 1f, opened);
            if (right) Turn(right, rightClosed, rightRest, rightHinge, angle + shake);
            if (left) Turn(left, leftClosed, leftRest, leftHinge, -angle + shake * .6f);
        }

        private static void Turn(Transform leaf, Vector3 closed, Quaternion rest, Vector3 hinge, float degrees)
        {
            var turn = Quaternion.Euler(0f, degrees, 0f);
            leaf.localPosition = hinge + turn * (closed - hinge);
            leaf.localRotation = turn * rest;
        }
    }
}
