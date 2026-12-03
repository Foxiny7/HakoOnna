using System.Linq;
using HakoOnna.Art;
using HakoOnna.Rules;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Kill (rework 2.6 and 7.17): where she was beaten down. She staggers back screaming, drops to her knees and falls
    // on her face (the hunt form's own death, HakoOnnaHunter); the living stand over her with their lights on her,
    // whoever struck the last blow nearest; she thins out to nothing and the lights are left on the bare floor.
    // Without a place where she fell (the development keys end a match with nobody out): in front of her container.
    internal sealed partial class EndingCinematic
    {
        private const float KillFall = .9f, KillThin = 4.8f, KillGone = 7.4f;
        // Along the open side of the room (x across, y away from her): the one who ended her first, then the others.
        private static readonly Vector2[] KillSpots =
        {
            new Vector2(-.6f, 1.55f), new Vector2(.95f, 1.8f), new Vector2(-1.5f, 2.15f), new Vector2(1.85f, 2.35f), new Vector2(-2.35f, 2.7f),
        };

        private HakoOnnaHunter fallen;
        private Vector3 fell;
        private float killFar, killNear;
        private bool dying;

        private void BuildKill()
        {
            length = 9.5f;
            Vector3 toward;
            if (info.HasFell)
            {
                fell = info.Fell;
                toward = Quaternion.Euler(0f, info.FellYaw, 0f) * Vector3.forward;
            }
            else
            {
                int id = info.Box >= 0 && info.Box < session.Containers.Length ? info.Box
                    : Mathf.Max(0, System.Array.FindIndex(session.Containers, container => !container.IsLocked));
                var marker = session.Containers[id].transform.parent.Find("InteractPoint");
                toward = marker ? Vector3.ProjectOnPlane(marker.forward, Vector3.up).normalized : Vector3.forward;
                fell = (marker ? marker.position : session.Containers[id].transform.position + toward) + toward * .25f;
            }
            if (Physics.Raycast(fell + Vector3.up * .6f, Vector3.down, out var floor, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                fell = floor.point;

            // The open side of the room, the way she faced if that is as good as any: the living stand there and the
            // camera behind them.
            float best = -1f;
            north = toward;
            for (int i = 0; i < 16; i++)
            {
                var way = Quaternion.Euler(0f, i * 22.5f, 0f) * toward;
                float room = Free(fell + Vector3.up * 1.2f, way, 4.4f) + .5f * (Free(fell + Vector3.up * 1.2f, Quaternion.Euler(0f, 22.5f, 0f) * way, 4.4f) +
                    Free(fell + Vector3.up * 1.2f, Quaternion.Euler(0f, -22.5f, 0f) * way, 4.4f)) + .8f * Mathf.Max(0f, Vector3.Dot(way, toward));
                if (room <= best) continue;
                best = room;
                north = way;
            }
            side = Vector3.Cross(Vector3.up, north).normalized;
            stand = fell;
            focus = fell + Vector3.up * (.9f * HakoOnnaHunter.Stature);

            fallen = HakoOnnaHunter.Spawn();
            fallen.transform.SetParent(transform, true);
            fallen.transform.SetPositionAndRotation(fell, Quaternion.LookRotation(north));
            fallen.Gait = HuntGait.Upright;
            fallen.Speed = 0f;

            var living = Seats(Fate.Alive).OrderBy(seat => seat == info.Finisher ? 0 : 1).Take(KillSpots.Length).ToList();
            for (int i = 0; i < living.Count; i++)
            {
                var offset = north * KillSpots[i].y + side * KillSpots[i].x;
                float reach = Mathf.Min(offset.magnitude, Free(fell + Vector3.up * 1f, offset.normalized, offset.magnitude + .45f) - .45f);
                var at = fell + offset.normalized * Mathf.Max(.9f, reach);
                if (Physics.Raycast(at + Vector3.up * .6f, Vector3.down, out var under, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    at = under.point;
                Add(living[i], new IntroWalk(0f, 1f, at, at), focus, true).AimWeight = 1f;
            }
            float back = Free(fell + Vector3.up * 1.5f, (north + side * .07f).normalized, 4.2f) - .35f;
            killFar = Mathf.Clamp(back, 1.6f, 3.8f);
            killNear = Mathf.Clamp(back - .6f, 1.4f, 3.1f);
        }

        // How far it is clear from `from` along `way`, up to `most`. The pawns still standing in the house (hidden for
        // the picture) do not count.
        private static float Free(Vector3 from, Vector3 way, float most)
        {
            float clear = most;
            foreach (var hit in Physics.RaycastAll(from, way, most, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.distance < clear && !hit.collider.GetComponentInParent<NetworkPlayer>()) clear = hit.distance;
            return clear;
        }

        private void DriveKill(float t)
        {
            if (fallen)
            {
                if (t >= KillFall && !dying)
                {
                    dying = true;
                    fallen.Die();
                    // The scream she falls with (Tools~/sfx_hunt.py: cut to this clip's knees and floor).
                    var cry = Resources.Load<AudioClip>("Foley/Hunt_Death");
                    if (cry) AudioSource.PlayClipAtPoint(cry, fell + Vector3.up * .8f, 1f);
                }
                // Down on her face, then she thins out to nothing.
                fallen.Alpha = 1f - Ramp(t, KillThin, KillGone);
                if (t >= KillGone)
                {
                    Destroy(fallen.gameObject);
                    fallen = null;
                }
            }
            // The lights and the camera follow her down to the floor.
            float down = Ramp(t, KillFall + .3f, KillFall + 1.9f);
            focus = fell + north * (.35f * down) + Vector3.up * Mathf.Lerp(.9f * HakoOnnaHunter.Stature, .2f, down);
            for (int i = 0; i < looks.Count; i++) looks[i] = focus;
            var eye = fell + north * Mathf.Lerp(killFar, killNear, Ramp(t, 0f, length)) + side * .25f + Vector3.up * 1.6f;
            Look(eye, fell + north * (.3f * down) + Vector3.up * Mathf.Lerp(.85f * HakoOnnaHunter.Stature, .35f, down), 44f);
        }
    }
}
