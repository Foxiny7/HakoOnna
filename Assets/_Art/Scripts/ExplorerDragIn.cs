using UnityEngine;

namespace HakoOnna.Art
{
    /// <summary>
    /// 被抓的探索者在旁人眼里怎么被拖进容器（2026-11-30，用户：旁边的人看到她抓住受害者的头，把人拖进容器，然后门或盖关上）。
    /// 不用动作片段：从被抓那一刻的姿势出发，每帧把骨头重新摆一遍——
    /// 头被她扯到脸前（两眼离她的脸 HeadGap），腰、胸、脖子跟着弯，整个人以脚为支点往她那边倒，倒不够的整个人挪过去（不往地板下沉）；
    /// 两只手抓住她的手腕往外掰，腿乱蹬；她缩回容器时人跟着头进去，越缩越小，缩到她脸上为止。
    /// 带盖的箱子：跪着翻箱子的人先被扯得站起来（她扑到站着的人眼睛的高度）；箱子和箪笥的下层抽屉开口朝上，
    /// 人是头朝下、腿翻过箱沿栽进去的（不然腿会从箱子正面穿出来，2026-11-30 检查图）。
    ///
    /// 程序这样用（NetworkPlayer.Spectate.cs、OccupiedOpening.cs）：
    ///   var drag = new ExplorerDragIn(visual, ghost, lungeEyes, opening, standUp);   // 她扑出来之前
    ///   drag.Apply(pull, swallow, time);    // 每帧 LateUpdate 里、手电和手都摆完之后
    ///   drag.End();                         // 拖完（人已经藏起来）
    /// lungeEyes = 她扑到终点时脸的位置；opening = 开口朝外的方向（箱子、下层抽屉是朝上；门 = Vector3.zero，人直接被拽进去）；
    /// standUp = 先被扯得站起来（带盖的箱子）。
    /// pull：0 = 原来的姿势，1 = 头被扯到她脸前；swallow：0 = 原来的大小，1 = 缩没了（这时把人藏起来）；time 只给抖动用（秒）。
    /// </summary>
    public sealed class ExplorerDragIn
    {
        /// <summary>扯到以后，受害者两眼离她的脸多远（米）：和被抓的人自己镜头的终点一样（NetworkPlayer.TrackGrab）。</summary>
        public const float HeadGap = .2f;

        // 头、脖子、胸、腰：一起弯向她，每节最多弯这么多度（相对被抓那一刻的姿势）
        static readonly HumanBodyBones[] ChainBones = { HumanBodyBones.Head, HumanBodyBones.Neck, HumanBodyBones.Chest, HumanBodyBones.Spine };
        static readonly float[] ChainLimits = { 30f, 25f, 25f, 35f };
        static readonly HumanBodyBones[] LegBones =
            { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg };
        const int Iterations = 5;
        const float Tip = 80f, TipSwallowed = 40f;   // 整个人以脚为支点最多倒多少度；缩进去时再多 40°
        const float FloorGive = 2f;                  // 缩进去时脚可以低于原来的地面多少（米）：缩到一半就不再拦着
        const float ShakeAmount = .02f, ShakeRate = 9f;              // 头被扯着晃（米、每秒几下）
        const float HipKick = 18f, KneeKick = 30f, KickRate = 3.2f;  // 腿乱蹬（度）
        const float WristUp = .07f, GripShort = .08f, ClutchJitter = .025f, ClutchRate = 7f;   // 抓她手腕：腕上多远、手骨停在前面多远、手扯着抖
        const float DiveBy = .5f;   // 缩进去一半时已经头朝下了
        const float LetGoBy = .4f;  // 缩进去四成时手已经松开

        readonly ExplorerVisual model;
        readonly Transform root, eyes, face, herLeft, herRight;
        readonly Transform[] bones, chain, legs;
        readonly Vector3[] restPosition, standPosition;
        readonly Quaternion[] restRotation, standRotation, chainRest;
        readonly float[] limits;
        readonly Vector3 feet, startEyes, outward, opening, startScale, startLocalPosition;
        readonly Quaternion startRotation, startLocalRotation;
        // 受害者的左手抓她哪只手：0 = 她的左手、1 = 右手；扯过一半时定下来，免得两只手换来换去
        int leftTakes = -1;

        public ExplorerDragIn(ExplorerVisual model, HakoOnnaGhost ghost, Vector3 lungeEyes, Vector3 opening, bool standUp)
        {
            this.opening = opening.sqrMagnitude > 1e-6f ? opening.normalized : Vector3.zero;
            this.model = model;
            root = model.transform;
            eyes = model.Eyes != null ? model.Eyes : root;
            face = ghost.Face != null ? ghost.Face : ghost.transform;
            feet = root.position;
            startRotation = root.rotation;
            startScale = root.localScale;
            startLocalPosition = root.localPosition;
            startLocalRotation = root.localRotation;
            startEyes = eyes.position;
            var away = startEyes - lungeEyes;
            outward = away.sqrMagnitude > 1e-6f ? away.normalized : -root.forward;

            var animator = model.Animator;
            var hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            bones = hips != null ? hips.GetComponentsInChildren<Transform>(true) : new Transform[0];
            restPosition = new Vector3[bones.Length];
            restRotation = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                restPosition[i] = bones[i].localPosition;
                restRotation[i] = bones[i].localRotation;
            }
            // 站起来以后的姿势：控制器的站姿（站着不动）第一帧。之后控制器怎么放都无所谓，每帧都从记下的姿势重新摆
            if (standUp && bones.Length > 0 && animator.runtimeAnimatorController != null)
            {
                animator.Play(ExplorerVisual.StateStand, 0, 0f);
                animator.Update(0f);
                standPosition = new Vector3[bones.Length];
                standRotation = new Quaternion[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    standPosition[i] = bones[i].localPosition;
                    standRotation[i] = bones[i].localRotation;
                    bones[i].SetLocalPositionAndRotation(restPosition[i], restRotation[i]);
                }
            }

            var found = new System.Collections.Generic.List<(Transform bone, float limit)>();
            for (int i = 0; i < ChainBones.Length; i++)
            {
                var b = hips != null ? animator.GetBoneTransform(ChainBones[i]) : null;
                if (b != null) found.Add((b, ChainLimits[i]));
            }
            chain = new Transform[found.Count];
            limits = new float[found.Count];
            chainRest = new Quaternion[found.Count];
            for (int i = 0; i < found.Count; i++)
            {
                chain[i] = found[i].bone;
                limits[i] = found[i].limit;
                chainRest[i] = found[i].bone.localRotation;
            }
            legs = new Transform[LegBones.Length];
            for (int i = 0; i < legs.Length; i++) legs[i] = hips != null ? animator.GetBoneTransform(LegBones[i]) : null;

            foreach (var t in ghost.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.EndsWith("Left_Hand", System.StringComparison.Ordinal)) herLeft = t;
                else if (t.name.EndsWith("Right_Hand", System.StringComparison.Ordinal)) herRight = t;
            }
        }

        /// <summary>每帧调一次（LateUpdate 里，别的摆手、摆灯之后）。模型或她已经被删掉时什么都不做。</summary>
        public void Apply(float pull, float swallow, float time)
        {
            if (root == null || face == null) return;
            pull = Mathf.Clamp01(pull);
            swallow = Mathf.Clamp01(swallow);
            // 每帧从被抓那一刻的姿势重新摆（要站起来的往站姿过渡）：动作还在底下放，不让它带进来
            root.SetPositionAndRotation(feet, startRotation);
            root.localScale = startScale;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                if (standRotation == null) bones[i].SetLocalPositionAndRotation(restPosition[i], restRotation[i]);
                else bones[i].SetLocalPositionAndRotation(Vector3.Lerp(restPosition[i], standPosition[i], pull),
                    Quaternion.Slerp(restRotation[i], standRotation[i], pull));
            }
            if (standRotation != null)
                for (int i = 0; i < chain.Length; i++) chainRest[i] = chain[i].localRotation;

            float struggle = pull * (1f - swallow);
            var hold = face.position + outward * (HeadGap * (1f - swallow));
            var target = Vector3.Lerp(startEyes, hold, pull) + Noise(time * ShakeRate, 0f) * (ShakeAmount * struggle);
            Reach(target, swallow);
            Dive(swallow);
            Kick(time, struggle);
            // 被拖进去时手松开，跟着身体进去（抓着她手腕的话，胳膊会从箱子侧面穿出来，2026-11-30 检查图）
            Clutch(pull * (1f - Mathf.SmoothStep(0f, 1f, swallow / LetGoBy)), time);
            if (swallow <= 0f) return;
            // 缩进去：以她的脸为中心整个人缩小
            float k = Mathf.Max(1f - swallow * swallow, 1e-3f);
            var p = face.position;
            root.position = p + (root.position - p) * k;
            root.localScale = startScale * k;
        }

        /// <summary>拖完：根节点放回原处（人这时已经藏起来了）。</summary>
        public void End()
        {
            if (root == null) return;
            root.localPosition = startLocalPosition;
            root.localRotation = startLocalRotation;
            root.localScale = startScale;
        }

        // 两眼往 target 去：先弯头、脖子、胸、腰（各有上限），再整个人以脚为支点倒过去，剩下的差距整个人挪过去
        void Reach(Vector3 target, float swallow)
        {
            float tip = Tip + TipSwallowed * swallow;
            for (int it = 0; it < Iterations; it++)
            {
                for (int i = 0; i < chain.Length; i++)
                {
                    var b = chain[i];
                    b.rotation = Turn(b.position, target) * b.rotation;
                    float a = Quaternion.Angle(chainRest[i], b.localRotation);
                    if (a > limits[i]) b.localRotation = Quaternion.Slerp(chainRest[i], b.localRotation, limits[i] / a);
                }
                var wanted = Turn(root.position, target) * root.rotation;
                float r = Quaternion.Angle(startRotation, wanted);
                root.rotation = r > tip ? Quaternion.Slerp(startRotation, wanted, tip / r) : wanted;
            }
            var pos = root.position + (target - eyes.position);
            pos.y = Mathf.Max(pos.y, feet.y - FloorGive * swallow);
            root.position = pos;
        }

        // 开口朝上的（箱子、下层抽屉）：缩进去时整个人以两眼为支点翻成头朝下、脚朝上，从开口栽进去
        void Dive(float swallow)
        {
            if (opening == Vector3.zero || swallow <= 0f) return;
            var pivot = eyes.position;
            var body = pivot - root.position;   // 脚 → 眼睛
            if (body.sqrMagnitude < 1e-6f) return;
            var turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(body, -opening),
                Mathf.SmoothStep(0f, 1f, swallow / DiveBy));
            root.rotation = turn * root.rotation;
            root.position = pivot + turn * (root.position - pivot);
        }

        // 绕 pivot 转多少，两眼才落在 pivot → target 的方向上
        Quaternion Turn(Vector3 pivot, Vector3 target)
        {
            Vector3 from = eyes.position - pivot, to = target - pivot;
            if (from.sqrMagnitude < 1e-6f || to.sqrMagnitude < 1e-6f) return Quaternion.identity;
            return Quaternion.FromToRotation(from, to);
        }

        // 腿乱蹬：大腿前后甩，膝盖只往后弯；左右腿不同步
        void Kick(float time, float struggle)
        {
            if (struggle <= 0f) return;
            var right = root.right;
            for (int i = 0; i < legs.Length; i++)
            {
                var b = legs[i];
                if (b == null) continue;
                float n = Mathf.PerlinNoise(time * KickRate + i * 1.7f, 3.1f + i) * 2f - 1f;
                float angle = (i & 1) == 1 ? Mathf.Abs(n) * KneeKick : n * HipKick;
                b.rotation = Quaternion.AngleAxis(angle * struggle, right) * b.rotation;
            }
        }

        // 两只手抓住她的手腕（她抓着头的那两只手），手指握紧，跟着扯动抖
        void Clutch(float pull, float time)
        {
            if (pull <= 0f || herLeft == null || herRight == null) return;
            int takes = Vector3.Dot(herLeft.position - herRight.position, root.right) <= 0f ? 0 : 1;
            if (leftTakes < 0 && pull > .5f) leftTakes = takes;
            if (leftTakes >= 0) takes = leftTakes;
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                var hers = (takes == 0) == left ? herLeft : herRight;
                var hand = left ? model.LeftHand : model.RightHand;
                if (hand == null || hand.parent == null || hand.parent.parent == null) continue;
                var up = hers.parent != null ? hers.parent.position - hers.position : Vector3.zero;
                var grip = hers.position + (up.sqrMagnitude > 1e-6f ? up.normalized * WristUp : Vector3.zero) +
                           Noise(time * ClutchRate, 11f + s * 7f) * ClutchJitter;
                var toGrip = grip - hand.parent.parent.position;
                if (toGrip.sqrMagnitude < 1e-6f) continue;
                var fingers = toGrip.normalized;
                var back = Vector3.ProjectOnPlane(Vector3.up, fingers);
                if (back.sqrMagnitude < 1e-6f) back = Vector3.ProjectOnPlane(-root.forward, fingers);
                model.PlaceHand(left, grip - fingers * GripShort, Quaternion.LookRotation(fingers, back),
                    Vector3.down + root.right * (left ? -.5f : .5f), pull);
                model.GripHand(left, .9f * pull, .8f * pull);
            }
        }

        static Vector3 Noise(float t, float seed) => new Vector3(
            Mathf.PerlinNoise(t, seed + .3f) - .5f,
            Mathf.PerlinNoise(t + 31.7f, seed + 5.1f) - .5f,
            Mathf.PerlinNoise(t + 63.1f, seed + 9.7f) - .5f) * 2f;
    }
}
