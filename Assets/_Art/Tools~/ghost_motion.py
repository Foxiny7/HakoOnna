"""The lunge of the HakoOnna ghost as an animation: from the hiding pose (A) to the grab (B) in FRAMES steps.
Used by ghost_pose_lib.py.

Both ends are solved poses; in between every bone turns from its A rotation to its B rotation in its parent's
frame, but not all at once: the head whips out first and overshoots, the trunk follows, the arms start late and
arrive last, the fingers close at the very end, the mouth tears open on the way (ghost_face.expression). The hips
dip back for a moment before they go (anticipation). Hair and cloth are carried along with a small delay; their
swing comes from HakoOnnaGhost at run time. The last frame is exactly B.
The game drives it with one number (HakoOnnaGhost.Lunge 0..1 = time through this clip), so nothing changes there.
fit() then keeps her inside the container between the two ends (see there).
"""
import math

from mathutils import Quaternion, Vector

import ghost_face as FACE
import ghost_soft as SOFT

FRAMES = 24   # steps; the clip has FRAMES + 1 keys
FINGERS = ("Thumb", "Index", "Middle", "Ring", "Pinky")
FACE_BONES = ("Jaw", "MouthCorner_L", "MouthCorner_R", "LipUpper", "Lid_L", "Lid_R", "TeethUpper", "TeethLower")


def timing(b):
    """(start, end, overshoot) of a bone's move, as fractions of the lunge."""
    if b in FACE_BONES:
        return 0.12, 0.80, 0.18
    if b.startswith("Hair_"):
        return 0.06, 0.86, 0.0
    if b.startswith(("Sleeve_", "SleeveBag_")):
        return 0.22, 1.0, 0.0
    if b.startswith("Hem_"):
        return 0.05, 0.95, 0.0
    if any(f in b for f in FINGERS):
        return 0.50, 1.0, 0.0
    if b.endswith("_Hand"):
        return 0.30, 1.0, 0.10
    if b.endswith("_LowerArm"):
        return 0.22, 0.96, 0.12
    if b.endswith(("_UpperArm", "_Shoulder")):
        return 0.14, 0.92, 0.10
    if b.startswith(("Neck", "Head")) or b.endswith("_Eye"):
        return 0.0, 0.68, 0.24
    if b in ("Spine", "Chest", "UpperChest"):
        return 0.03, 0.82, 0.12
    return 0.0, 0.86, 0.06   # legs, feet


def progress(t, start, end, over):
    x = max(0.0, min(1.0, (t - start) / (end - start)))
    return x * x * (3 - 2 * x) + over * math.sin(math.pi * x) * x * x


def slerp(a, b, w):
    """From a to b the short way, also past either end (w outside 0..1); mathutils' own slerp clamps."""
    d = a.inverted() @ b
    if d.w < 0.0:
        d = -d
    axis, angle = d.to_axis_angle()
    return a @ Quaternion(axis, angle * w) if abs(angle) > 1e-7 else a.copy()


def locals_of(rig, G, P):
    q, o = {}, {}
    for b in rig.order:
        p = rig.parent[b]
        if p is not None:
            q[b] = G[p].inverted() @ G[b]
            o[b] = G[p].inverted() @ (P[b] - P[p]) - (rig.head0[b] - rig.head0[p])
    return q, o


def frames(rig, A, B, n=FRAMES):
    """[(t, G, P)] for t = 0 .. 1; A and B are the (G, P) of the two solved poses."""
    (GA, PA), (GB, PB) = A, B
    qA, oA = locals_of(rig, GA, PA)
    qB, oB = locals_of(rig, GB, PB)
    out = []
    for k in range(n + 1):
        t = k / n
        if k == n:
            out.append((t, dict(GB), dict(PB)))
            break
        G, P = {}, {}
        for b in rig.order:
            p = rig.parent[b]
            if p is None:   # the hips: a short dip back first, then out
                w = progress(t, 0.0, 0.80, 0.10) - 0.06 * math.sin(math.pi * min(1.0, t / 0.16))
                G[b] = slerp(GA[b], GB[b], w)
                P[b] = PA[b] + (PB[b] - PA[b]) * w
                continue
            w = progress(t, *timing(b))
            G[b] = G[p] @ slerp(qA[b], qB[b], w)
            P[b] = P[p] + G[p] @ (rig.head0[b] - rig.head0[p] + oA[b] + (oB[b] - oA[b]) * w)
        # the teeth come out early, and the lower row rides on the lip wherever the jaw and the corners put it
        face = FACE.expression(min(1.25, max(0.0, progress(t, *timing("Jaw")))))
        P["TeethUpper"] = P["Head"] + G["Head"] @ (rig.head0["TeethUpper"] - rig.head0["Head"] + FACE.Vector(face["TeethUpper"]["move"]))
        FACE.follow_lip(rig, face, G, P)
        out.append((t, G, P))
    return out


# ---------------------------------------------------------------------------- staying inside the container
# Turning every bone in its parent's frame swings whole limbs through the boards on the way (found 2026-11-30, when
# onlookers first saw her pull back: the 葛籠 legs came out through the front panel, the 押入れ right knee dipped
# through the shelf, the 長持 hair through the walls).

# Kinds whose feet go their own way: straight from where they are in the hiding pose to where they are at the grab,
# in the container's frame (not the hips'), the knees bending out of the way. bump: where the knees point halfway
# (x outward, away from the other leg; y; z up), strength 0..1 at halfway; in: the legs first turn as before and
# have taken the straight way by this time (0: from the start).
LEG_PATH = {"Tsuzura": {"bump": (1.0, 0.0, 0.0), "strength": 1.0, "in": 0.0},   # knees splayed out to the sides
            "Oshiire": {"bump": (0.0, 0.0, 1.0), "strength": 1.0, "in": 0.2}}   # knees over the top, not under the shelf
FOOTPRINT = 0.05   # a sole is kept above the floor this far out of the safe zone too (the front rail under a door)
SIDES = ("Left", "Right")


def fit(rig, ctx, out, kind, apply=None):
    """Between the two ends nothing goes through a board of the container (ctx["bvh"], ctx["zone"]): the legs of the
    LEG_PATH kinds take their own way, every sole stays above the container's floor, a hair or cloth chain that would
    cross a board slides along it, and where the skin itself still crosses one (cloth is wider than its chain) the
    chain is pushed back by as much (needs `apply`, ghost_pose_lib.apply, to pose the mesh). The two ends (the hiding
    pose, the grab) stay exactly as they were."""
    (_, GA, PA), (_, GB, PB) = out[0], out[-1]
    path = LEG_PATH.get(kind)
    bvh, zone = ctx.get("bvh"), ctx.get("zone")
    feet = foot_points(rig)
    floor = None
    if zone is not None:   # never ask for more room under the feet than the two ends have
        floor = min([zone[0].z] + [sole(rig, G, P, side, feet) for G, P in ((GA, PA), (GB, PB)) for side in SIDES])
    skin = skin_map(rig) if apply is not None and bvh is not None else None
    stats = {"legs": 0, "slid": 0, "pushed": 0, "left": 0}
    for k in range(1, len(out) - 1):
        t, G, P = out[k]
        G0, P0 = dict(G), dict(P)
        moved = set()
        for side in SIDES:
            if legs(rig, t, G, P, (GA, PA), (GB, PB), side, path, zone, floor, feet):
                moved |= {side + "_UpperLeg", side + "_LowerLeg", side + "_Foot"}
        if moved:
            carry(rig, G0, P0, G, P, moved)
            stats["legs"] += 1
        if bvh is not None:
            stats["slid"] += chains(rig, G, P, bvh)
        if skin is not None:
            pushed, left = push_skin(rig, G, P, bvh, apply, skin)
            stats["pushed"] += pushed
            stats["left"] += left
    return stats


def perp(v, axis):
    """The part of v square to axis."""
    a = axis.normalized() if axis.length > 1e-9 else Vector((0, 0, 1))
    return v - a * v.dot(a)


def two_bone(S, T, l1, l2, hint):
    """Knee and ankle for a hip at S reaching for T, the knee toward hint (as ghost_pose_lib.two_bone)."""
    d_vec = T - S
    d = d_vec.length
    u = d_vec.normalized() if d > 1e-6 else Vector((0, 0, -1))
    d = min(max(d, abs(l1 - l2) + 1e-4), (l1 + l2) * 0.9995)
    a = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
    r = math.sqrt(max(l1 * l1 - a * a, 0.0))
    h = perp(hint, u)
    if h.length < 1e-6:
        h = u.orthogonal()
    h.normalize()
    return S + u * a + h * r, S + u * d


def foot_points(rig):
    """About 200 points of each foot's skin (vertices mostly on Foot or Toes) in the rest pose: (on the toes, where)."""
    names = {g.index: g.name for g in rig.mesh.vertex_groups}
    pts = {side: [] for side in SIDES}
    for v in rig.mesh.data.vertices:
        if not len(v.groups):
            continue
        g = max(v.groups, key=lambda g: g.weight)
        nm = names[g.group]
        for side in SIDES:
            if g.weight > 0.6 and nm in (side + "_Foot", side + "_Toes"):
                pts[side].append((nm == side + "_Toes", v.co.copy()))
    return {side: p[::max(1, len(p) // 200)] for side, p in pts.items()}


def sole(rig, G, P, side, feet, foot_at=None, foot_rot=None):
    """Lowest point of the foot's skin; the foot may be put somewhere else first (the toes keep their turn)."""
    F, T = side + "_Foot", side + "_Toes"
    h0 = rig.head0
    at = P[F] if foot_at is None else foot_at
    rot = G[F] if foot_rot is None else foot_rot
    toes = rot @ (G[F].inverted() @ G[T])
    toe = at + rot @ (h0[T] - h0[F])
    low = min(at.z, toe.z)
    for on_toes, co in feet[side]:
        low = min(low, (toe + toes @ (co - h0[T]) if on_toes else at + rot @ (co - h0[F])).z)
    return low


def legs(rig, t, G, P, A, B, side, path, zone, floor, feet):
    """Two-bone IK for one leg where it has to go elsewhere: the LEG_PATH way, or lifted so the sole stays above the
    container's floor. False when the leg is left as it was."""
    (GA, PA), (GB, PB) = A, B
    U, K, F = side + "_UpperLeg", side + "_LowerLeg", side + "_Foot"
    h0 = rig.head0
    target, hint, foot = P[F].copy(), perp(P[K] - P[U], P[F] - P[U]).normalized(), G[F]
    ref_u, ref_k = G[U], G[K]
    if path:   # e: from the leg as it was (turned in the hips' frame) into the straight way
        w = progress(t, 0.0, 0.86, 0.0)
        e = progress(t, 0.0, path["in"], 0.0) if path.get("in", 0.0) > 0 else 1.0
        way = perp(PA[K] - PA[U], PA[F] - PA[U]).normalized().lerp(perp(PB[K] - PB[U], PB[F] - PB[U]).normalized(), w)
        bx, by, bz = path["bump"]
        bump = Vector((bx * (1.0 if (P[U] - P["Hips"]).x > 0 else -1.0), by, bz)).normalized()
        way = way.normalized().lerp(bump, path.get("strength", 1.0) * math.sin(math.pi * w))
        target = target.lerp(PA[F].lerp(PB[F], w), e)
        hint = hint.lerp(way.normalized(), e)
        foot = slerp(foot, slerp(GA[F], GB[F], w), e)
        ref_u, ref_k = slerp(ref_u, slerp(GA[U], GB[U], w), e), slerp(ref_k, slerp(GA[K], GB[K], w), e)
    lift = 0.0
    if floor is not None:
        lo, hi = zone
        if lo.x - FOOTPRINT < target.x < hi.x + FOOTPRINT and lo.y - FOOTPRINT < target.y < hi.y + FOOTPRINT:
            lift = max(0.0, floor - sole(rig, G, P, side, feet, target, foot))
    if not path and lift <= 1e-5:
        return False
    target = target + Vector((0.0, 0.0, lift))
    S = P[U]
    knee, ankle = two_bone(S, target, (h0[K] - h0[U]).length, (h0[F] - h0[K]).length, hint)
    G[U] = (ref_u @ (h0[K] - h0[U])).rotation_difference(knee - S) @ ref_u
    P[K] = knee
    G[K] = (ref_k @ (h0[F] - h0[K])).rotation_difference(ankle - knee) @ ref_k
    P[F] = ankle
    G[F] = foot
    return True


def carry(rig, G0, P0, G, P, moved):
    """The children of the bones in `moved` (and theirs) go along, attached as they were in G0, P0."""
    changed = set(moved)
    for b in rig.order:
        p = rig.parent[b]
        if b in moved or p is None or p not in changed:
            continue
        G[b] = G[p] @ (G0[p].inverted() @ G0[b])
        P[b] = P[p] + G[p] @ (G0[p].inverted() @ (P0[b] - P0[p]))
        changed.add(b)


def chains(rig, G, P, bvh):
    """Hair and cloth chains, root to tip: a bone that would go through a board turns to run along it instead (its
    tip kept off the board by half the chain's wall margin, ghost_soft.KIND). Returns how many chains moved."""
    moved = 0
    for ch in rig.soft["chains"]:
        names, x0 = ch["bones"], ch["x0"]
        m = SOFT.KIND[ch["kind"]][1] * 0.5
        x = [P[names[0]].copy()] + [P[b] + G[b] @ (x0[i + 1] - x0[i]) for i, b in enumerate(names)]
        new = [x[0]]
        changed = False
        for i in range(1, len(x)):
            L = (x0[i] - x0[i - 1]).length
            d = x[i] - new[-1]
            p = new[-1] + (d.normalized() if d.length > 1e-9 else Vector((0, 0, -1))) * L
            q = slide(bvh, new[-1], p, L, m)
            if (q - x[i]).length > 1e-6:
                changed = True
            new.append(q)
        if not changed:
            continue
        moved += 1
        for i, b in enumerate(names):
            P[b] = new[i]
            G[b] = (G[b] @ (x0[i + 1] - x0[i])).rotation_difference(new[i + 1] - new[i]) @ G[b]
    return moved


def slide(bvh, a, p, L, m):
    """p is L from a. If a -> p goes through a board, turn it along the board on a's side, m off it."""
    for _ in range(3):
        d = p - a
        dist = d.length
        if dist < 1e-9:
            return p
        u = d / dist
        hit, n, _, _ = bvh.ray_cast(a, u, dist + 1e-3)
        if hit is None:
            return p
        if n.dot(u) > 0:
            n = -n
        v = u - n * u.dot(n)
        if v.length < 1e-6:
            v = n.orthogonal()
        q = a + v.normalized() * L
        gap = (a - hit).dot(n)   # how far a itself is off the board
        if gap < m:
            q = q + n * (m - gap)
        p = a + (q - a).normalized() * L
    return p


def skin_map(rig):
    """For the skin test: the mesh's edges, and for each vertex the chain particle it hangs on (the tail of its main
    hair / cloth bone, when that bone carries more than half of it), as (chain index, particle index)."""
    names = {g.index: g.name for g in rig.mesh.vertex_groups}
    where = {b: (ci, i + 1) for ci, ch in enumerate(rig.soft["chains"]) for i, b in enumerate(ch["bones"])}
    owner = []
    for v in rig.mesh.data.vertices:
        o = None
        if len(v.groups):
            g = max(v.groups, key=lambda g: g.weight)
            if g.weight > 0.5:
                o = where.get(names[g.group])
        owner.append(o)
    return {"owner": owner, "edges": [tuple(e.vertices) for e in rig.mesh.data.edges]}


def push_skin(rig, G, P, bvh, apply, skin, rounds=4, eps=0.003):
    """Pose the mesh and find its edges that cross a board. A crossing vertex on the other side of the board from its
    chain's root pushes the particle it hangs on back across, by as far as it is through plus half the chain's wall
    margin; again until nothing crosses or `rounds` is used up. Returns (chains pushed, crossing edges left)."""
    import bpy
    owner, edges = skin["owner"], skin["edges"]
    soft = rig.soft["chains"]
    pushed, left = set(), 0
    for r in range(rounds + 1):
        apply(rig, G, P)
        ev = rig.mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
        me = ev.to_mesh()
        mw = rig.mesh.matrix_world
        W = [mw @ v.co for v in me.vertices]
        ev.to_mesh_clear()
        if len(W) != len(owner):
            return len(pushed), -1
        want, left = {}, 0
        for a, b in edges:
            d = W[b] - W[a]
            L = d.length
            if L < 2 * eps:
                continue
            hit, n, _, _ = bvh.ray_cast(W[a], d / L, L)
            if hit is None:
                continue
            s = (hit - W[a]).length
            if s < eps or L - s < eps:
                continue
            left += 1
            for v in (a, b):
                o = owner[v]
                if o is None:
                    continue
                ci = o[0]
                rs, vs = (P[soft[ci]["bones"][0]] - hit).dot(n), (W[v] - hit).dot(n)
                if rs * vs >= 0:
                    continue
                push = n * ((abs(vs) + SOFT.KIND[soft[ci]["kind"]][1] * 0.5) * (1.0 if rs > 0 else -1.0))
                if o not in want or push.length > want[o].length:
                    want[o] = push
        if not want or r == rounds:
            break
        for (ci, j), push in sorted(want.items()):
            names, x0 = soft[ci]["bones"], soft[ci]["x0"]
            x = [P[names[0]].copy()] + [P[b] + G[b] @ (x0[i + 1] - x0[i]) for i, b in enumerate(names)]
            x[j] = x[j] + push
            for i in range(j, len(x)):
                d = x[i] - x[i - 1]
                x[i] = x[i - 1] + (d.normalized() if d.length > 1e-9 else Vector((0, 0, -1))) * (x0[i] - x0[i - 1]).length
            for i in range(j - 1, len(names)):
                b = names[i]
                P[b] = x[i]
                G[b] = (G[b] @ (x0[i + 1] - x0[i])).rotation_difference(x[i + 1] - x[i]) @ G[b]
            pushed.add(ci)
    return len(pushed), left
