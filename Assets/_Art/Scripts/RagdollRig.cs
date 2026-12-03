using System.Collections.Generic;
using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 布娃娃（2026-12-02 用户：被杀的角色不播做好的倒地动作，按物理瘫下去）。运行时在一副人形骨架上现搭：
    /// 胯、腰、胸、头、两臂、两腿各段加刚体、碰撞体，用 CharacterJoint 连起来，从当时的姿势开始。
    /// 膝盖和手肘只能朝当时弯着的那一边弯。探索者的尸体（ExplorerCorpse）和郁子被打倒（HakoOnnaHunter.Die）都用它。
    /// 只是画面：每个客户端各算各的；不挡人（和搭的时候场上所有 CharacterController 互相忽略），不挡准星（Ignore Raycast 层）。
    /// 碰撞体大小是按 1.7 m 的成年人写的【占位】，size 是整体倍数。
    /// </summary>
    public sealed class RagdollRig
    {
        const float Step = .02f, KneeMost = 150f, ElbowMost = 140f;
        const int IgnoreRaycast = 2;

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly List<Collider> shapes = new List<Collider>();
        float size = 1f;

        public IReadOnlyList<Rigidbody> Bodies => bodies;

        /// <summary>arms：左上臂、左前臂、左手、右上臂、右前臂、右手；legs：左大腿、左小腿、左脚、右大腿、右小腿、右脚（没有的给 null）。push：开始时的速度（米每秒）。没有胯骨时返回 null。</summary>
        public static RagdollRig Build(Transform root, Transform hips, Transform spine, Transform chest, Transform head,
            Transform[] arms, Transform[] legs, float size, Vector3 push)
        {
            if (root == null || hips == null) return null;
            var rig = new RagdollRig { size = size };
            Vector3 right = root.right, forward = root.forward, up = root.up;

            var pelvis = rig.Body(hips, 12f);
            rig.Box(hips, hips.position + up * (.02f * size), Quaternion.LookRotation(forward, up), new Vector3(.30f, .18f, .19f) * size);
            var waist = pelvis;
            if (spine != null && chest != null && spine != chest)
            {
                waist = rig.Body(spine, 9f);
                rig.Box(spine, (spine.position + chest.position) * .5f, Facing(forward, chest.position - spine.position, up),
                    new Vector3(.27f * size, Mathf.Max(.1f * size, (chest.position - spine.position).magnitude), .18f * size));
                Ball(waist, pelvis, chest.position - spine.position, 15f, 25f, 15f);
            }
            var ribs = waist;
            if (chest != null)
            {
                ribs = rig.Body(chest, 11f);
                var top = head != null ? head.position : chest.position + up * (.25f * size);
                rig.Box(chest, Vector3.Lerp(chest.position, top, .4f), Facing(forward, top - chest.position, up),
                    new Vector3(.32f * size, Mathf.Max(.14f * size, (top - chest.position).magnitude * .75f), .2f * size));
                Ball(ribs, waist, top - chest.position, 15f, 22f, 15f);
            }
            if (head != null)
            {
                var skull = rig.Body(head, 4.5f);
                var crown = chest != null && (head.position - chest.position).sqrMagnitude > 1e-6f ? (head.position - chest.position).normalized : up;
                Ball(skull, ribs, crown, 30f, 35f, 30f);
                var ball = Shape(head, head.position + crown * (.09f * size), Quaternion.identity).AddComponent<SphereCollider>();
                ball.radius = .1f * size;
                rig.shapes.Add(ball);
            }
            for (int s = 0; s < 2; s++)
            {
                if (arms != null && arms.Length == 6) rig.Limb(arms[s * 3], arms[s * 3 + 1], arms[s * 3 + 2], ribs, 2f, 1.6f, .045f, .04f, ElbowMost, 40f, 75f, right);
                if (legs != null && legs.Length == 6) rig.Limb(legs[s * 3], legs[s * 3 + 1], legs[s * 3 + 2], pelvis, 7f, 4.5f, .075f, .055f, KneeMost, 25f, 60f, right);
            }
            foreach (var controller in Object.FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                foreach (var shape in rig.shapes) Physics.IgnoreCollision(controller, shape);
            foreach (var body in rig.bodies) body.linearVelocity = push;
            return rig;
        }

        /// <summary>躺稳以后不再算。</summary>
        public void Freeze()
        {
            foreach (var body in bodies)
                if (body != null) body.isKinematic = true;
        }

        /// <summary>编辑器里出检查图用（不在运行时）：物理一步一步算这么多秒。运行时什么都不做。</summary>
        public void SimulateInEditor(float seconds)
        {
            if (Application.isPlaying || bodies.Count == 0) return;
            var mode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            for (float t = 0f; t < seconds; t += Step) Physics.Simulate(Step);
            Physics.simulationMode = mode;
        }

        static Quaternion Facing(Vector3 forward, Vector3 along, Vector3 fallback)
        {
            if (along.sqrMagnitude < 1e-6f) along = fallback;
            var ahead = Vector3.ProjectOnPlane(forward, along);
            if (ahead.sqrMagnitude < 1e-6f) ahead = Vector3.ProjectOnPlane(fallback, along);
            if (ahead.sqrMagnitude < 1e-6f) ahead = Vector3.ProjectOnPlane(Vector3.right, along);
            return Quaternion.LookRotation(ahead, along);
        }

        // 上段（上臂 / 大腿）用球关节接在躯干上，下段（前臂 / 小腿）用铰链接在上段上：只能朝本来弯的那一边弯，最多弯到 most 度
        void Limb(Transform upper, Transform lower, Transform end, Rigidbody trunk, float upperMass, float lowerMass,
            float upperRadius, float lowerRadius, float most, float twist, float swing, Vector3 fallbackHinge)
        {
            if (upper == null || lower == null || end == null) return;
            var first = Body(upper, upperMass);
            Capsule(upper, upper.position, lower.position, upperRadius * size, 0f);
            Ball(first, trunk, lower.position - upper.position, twist, swing, swing);
            var second = Body(lower, lowerMass);
            Capsule(lower, lower.position, end.position, lowerRadius * size, .07f * size);
            Vector3 a = (lower.position - upper.position).normalized, b = (end.position - lower.position).normalized;
            var hinge = Vector3.Cross(a, b);
            float bent = Vector3.Angle(a, b);
            if (hinge.sqrMagnitude < 1e-3f)
            {
                hinge = fallbackHinge;
                bent = 0f;
            }
            Joint(second, first, hinge.normalized, a, -Mathf.Min(bent, 170f), Mathf.Clamp(most - bent, 4f, 170f), 4f, 4f);
        }

        Rigidbody Body(Transform bone, float mass)
        {
            bone.gameObject.layer = IgnoreRaycast;
            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.mass = mass;
            body.linearDamping = .05f;
            body.angularDamping = .9f;
            body.maxDepenetrationVelocity = 1.5f;
            body.solverIterations = 12;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            bodies.Add(body);
            return body;
        }

        // 碰撞体放在骨头下面一个自己的节点上：朝向随便定，大小按米算（骨头本身可能带缩放）
        static GameObject Shape(Transform bone, Vector3 at, Quaternion facing)
        {
            var made = new GameObject("Ragdoll");
            made.layer = IgnoreRaycast;
            made.transform.SetParent(bone, false);
            made.transform.SetPositionAndRotation(at, facing);
            float scale = Mathf.Max(1e-4f, Mathf.Abs(bone.lossyScale.x));
            made.transform.localScale = Vector3.one / scale;
            return made;
        }

        void Box(Transform bone, Vector3 at, Quaternion facing, Vector3 extent)
        {
            var box = Shape(bone, at, facing).AddComponent<BoxCollider>();
            box.size = extent;
            shapes.Add(box);
        }

        void Capsule(Transform bone, Vector3 from, Vector3 to, float radius, float extra)
        {
            var along = to - from;
            if (along.sqrMagnitude < 1e-6f) return;
            to += along.normalized * extra;
            var capsule = Shape(bone, (from + to) * .5f, Quaternion.LookRotation(to - from)).AddComponent<CapsuleCollider>();
            capsule.direction = 2;
            capsule.radius = radius;
            capsule.height = (to - from).magnitude + radius;
            shapes.Add(capsule);
        }

        static void Ball(Rigidbody body, Rigidbody to, Vector3 along, float twist, float swing1, float swing2)
        {
            along = along.sqrMagnitude > 1e-6f ? along.normalized : Vector3.up;
            var side = Vector3.Cross(along, Mathf.Abs(Vector3.Dot(along, Vector3.up)) > .9f ? Vector3.forward : Vector3.up).normalized;
            Joint(body, to, along, side, -twist, twist, swing1, swing2);
        }

        static void Joint(Rigidbody body, Rigidbody to, Vector3 axis, Vector3 swingAxis, float low, float high, float swing1, float swing2)
        {
            var joint = body.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = to;
            joint.anchor = Vector3.zero;
            joint.axis = body.transform.InverseTransformDirection(axis);
            joint.swingAxis = body.transform.InverseTransformDirection(swingAxis);
            joint.lowTwistLimit = new SoftJointLimit { limit = low };
            joint.highTwistLimit = new SoftJointLimit { limit = high };
            joint.swing1Limit = new SoftJointLimit { limit = swing1 };
            joint.swing2Limit = new SoftJointLimit { limit = swing2 };
            joint.enableProjection = true;
            joint.enablePreprocessing = false;
        }
    }
}
