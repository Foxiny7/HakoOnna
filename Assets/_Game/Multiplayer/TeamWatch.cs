using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // Rework 7.11, the teammate column's eyes (LocalSession.Team.cs): on the server it runs the team's bookkeeping; on
    // every screen it draws the blood that seeps out from under the container someone was dragged into, and on a living
    // explorer's screen it watches for the dead. 【建议】 “Seeing” a body or its blood: in the picture, within 15 m, nothing
    // in between, for half a second; no light is needed (the user: the flashlight left there is not wanted).
    internal sealed class TeamWatch : MonoBehaviour
    {
        internal const float SeeRange = 15f, SeeSeconds = .5f;
        private const float AskAgain = 2f;

        private LocalSession session;
        private NetworkManager manager;
        private readonly Dictionary<ulong, float> looked = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, float> asked = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, BloodPool> pools = new Dictionary<ulong, BloodPool>();
        private readonly List<ulong> gone = new List<ulong>();

        internal void Begin(LocalSession owner, NetworkManager network)
        {
            session = owner;
            manager = network;
        }

        private void Update()
        {
            if (!manager || !manager.IsListening || session == null)
            {
                if (session != null) session.ClearMates();
                Clear();
                return;
            }
            if (manager.IsServer) session.TickTeamServer(Time.unscaledDeltaTime);
            UpdatePools();
            Look();
        }

        private void OnDestroy() => Clear();

        private void Clear()
        {
            foreach (var pool in pools.Values)
                if (pool) Destroy(pool.gameObject);
            pools.Clear();
            looked.Clear();
            asked.Clear();
        }

        // ---------------------------------------------------------------- the blood

        private void UpdatePools()
        {
            gone.Clear();
            foreach (var pair in pools) gone.Add(pair.Key);
            foreach (var mate in session.Mates)
            {
                if (!mate.HasBody || mate.Box < 0) continue;
                gone.Remove(mate.Client);
                if (pools.TryGetValue(mate.Client, out var pool) && pool) continue;
                if (!session.BloodSpot(mate.Box, out var near, out var front, out var size)) continue;
                // A second one taken into the same container: its blood a little beside the first.
                int under = 0;
                foreach (var other in pools.Values)
                    if (other && other.Box == mate.Box) under++;
                pool = BloodPool.Create(mate.Box, near, front, size, under, mate.DiedAt);
                if (pool) pools[mate.Client] = pool;
            }
            foreach (ulong client in gone)
            {
                if (pools.TryGetValue(client, out var pool) && pool) Destroy(pool.gameObject);
                pools.Remove(client);
            }
        }

        // ---------------------------------------------------------------- seeing the dead

        private void Look()
        {
            var mine = manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            if (!mine || !mine.TryGetComponent<NetworkPlayer>(out var pawn) || !pawn.VoiceMayTalk || !pawn.ViewCamera)
            {
                looked.Clear();
                return;
            }
            var view = pawn.ViewCamera;
            foreach (var mate in session.Mates)
            {
                if (mate.State != LocalSession.MateState.Alive || !mate.HasBody) continue;
                var target = Target(mate);
                if (!InSight(view, target))
                {
                    looked[mate.Client] = 0f;
                    continue;
                }
                looked.TryGetValue(mate.Client, out float seconds);
                seconds += Time.deltaTime;
                looked[mate.Client] = seconds;
                if (seconds < SeeSeconds) continue;
                if (asked.TryGetValue(mate.Client, out float at) && Time.unscaledTime - at < AskAgain) continue;
                asked[mate.Client] = Time.unscaledTime;
                session.ReportSeen(mate.Client);
            }
        }

        // The point that has to be seen: the middle of the blood out in front of the container, or the body on the floor.
        private Vector3 Target(LocalSession.Mate mate)
        {
            if (mate.Box >= 0 && pools.TryGetValue(mate.Client, out var pool) && pool) return pool.Seen;
            return mate.At + Vector3.up * .3f;
        }

        internal static bool InSight(Camera view, Vector3 target)
        {
            var eye = view.transform.position;
            var way = target - eye;
            float distance = way.magnitude;
            if (distance > SeeRange || distance < .05f) return false;
            var onScreen = view.WorldToViewportPoint(target);
            if (onScreen.z <= 0f || onScreen.x < .02f || onScreen.x > .98f || onScreen.y < .02f || onScreen.y > .98f) return false;
            // Something in the way, unless it is right at the point (the container's own foot, the floor under it).
            return !Physics.Raycast(eye, way / distance, out var hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                Vector3.Distance(hit.point, target) < .45f;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool TestLooking(ulong client, out float seconds) => looked.TryGetValue(client, out seconds) && seconds > 0f;
        internal bool TestAsked(ulong client) => asked.ContainsKey(client);
        internal BloodPool TestPool(ulong client) => pools.TryGetValue(client, out var pool) ? pool : null;
#endif
    }

    // The blood that seeps out from under a container someone was dragged into (rework 7.11, the user 2026-12-03:
    // “箱子底下渗到地上就好了”): a flat, wet decal on the floor, its top edge under the container's front. It starts once
    // she has pulled them in and spreads out over a few seconds. Only a picture: no collider, nothing aims at it.
    internal sealed class BloodPool : MonoBehaviour
    {
        private const string MaterialResource = "Team/M_BloodPool";
        // OccupiedOpening.HandOverSeconds: the lid is shut by then. Then it seeps out.
        private const float StartAfter = 2.4f, SpreadSeconds = 6f, Lift = .008f;

        private static Material material;
        private static Mesh quad;

        private float diedAt;
        private Vector2 size;
        private MeshRenderer shown;

        internal int Box { get; private set; }
        // Where TeamWatch looks: the middle of what lies out in front of the container.
        internal Vector3 Seen => transform.position + transform.forward * (size.y * (UnderShare + 1f) / 2f) + Vector3.up * .03f;

        // How much of its depth lies under the container (LocalSession.BloodSpot).
        internal const float UnderShare = .35f;

        // `near`: the middle of its edge under the container, on the floor; `front`: out of the container's front.
        internal static BloodPool Create(int box, Vector3 near, Vector3 front, Vector2 size, int beside, float diedAt)
        {
            if (!material) material = Resources.Load<Material>(MaterialResource);
            if (!material)
            {
                Debug.LogWarning("[HakoOnna] No " + MaterialResource + " (Hako/Art/队友栏 makes it): the blood under the box is not drawn.");
                return null;
            }
            if (!quad) quad = MakeQuad();
            var holder = new GameObject("BloodPool_" + box);
            holder.layer = 2;   // Ignore Raycast
            float turn = beside == 0 ? 0f : (beside % 2 == 1 ? 14f : -14f);
            var across = Vector3.Cross(Vector3.up, front);
            holder.transform.SetPositionAndRotation(near + Vector3.up * Lift + across * (beside == 0 ? 0f : (beside % 2 == 1 ? .12f : -.12f)),
                Quaternion.LookRotation(Quaternion.Euler(0f, turn, 0f) * front, Vector3.up));
            var pool = holder.AddComponent<BloodPool>();
            pool.Box = box;
            pool.size = size;
            pool.diedAt = diedAt;
            holder.AddComponent<MeshFilter>().sharedMesh = quad;
            pool.shown = holder.AddComponent<MeshRenderer>();
            pool.shown.sharedMaterial = material;
            pool.shown.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pool.shown.receiveShadows = true;
            pool.Spread();
            return pool;
        }

        // One wide and one deep on the floor, from its near edge (z 0, uv v = 1, under the container) to its far edge
        // (z 1, v = 0, out in front), so that it grows outward from under the container.
        private static Mesh MakeQuad()
        {
            var mesh = new Mesh { name = "BloodPool" };
            mesh.vertices = new[] { new Vector3(-.5f, 0f, 0f), new Vector3(.5f, 0f, 0f), new Vector3(-.5f, 0f, 1f), new Vector3(.5f, 0f, 1f) };
            mesh.uv = new[] { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Update() => Spread();

        // Out from under the container: it grows from its near edge, quickly at first.
        private void Spread()
        {
            float k = Mathf.Clamp01((Time.unscaledTime - diedAt - StartAfter) / SpreadSeconds);
            k = 1f - (1f - k) * (1f - k);
            // Under the container from the start, out in front as it spreads.
            float deep = Mathf.Lerp(UnderShare + .04f, 1f, k);
            transform.localScale = new Vector3(size.x * Mathf.Lerp(.55f, 1f, k), 1f, size.y * deep);
            shown.enabled = k > 0f;
            if (k >= 1f) enabled = false;
        }
    }
}
