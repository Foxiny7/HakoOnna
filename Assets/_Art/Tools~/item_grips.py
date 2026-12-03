"""Where a hand holds each item (2026-11-29, art bible 5.2). Blender 5.3, headless, nothing is written:

  blender -b --factory-startup --python-exit-code 1 --python item_grips.py -- <project root>

Builds each held item again with item_build.py's builders (no bake, no export), puts it in the same rest pose
as the exported FBX and prints its grip points and directions in the Unity prefab's root space, as JSON lines
starting with "GRIP ". ItemArtSetup.Holds.cs carries the numbers.

A grip is the middle of the closed fist on a handle:
  point = where the handle crosses the fist,
  axis  = along the handle, toward the thumb side (a sword's blade, a bottle's neck, a mirror's disc),
  face  = where the knuckles look (a blade's edge, a muzzle, the front of an amulet).
Build space is each builder's own frame (see the comments in item_build_r3.py); the rest rotation and the
bottom-centre offset are applied as in item_build.run(), then Blender -> Unity: (x, y, z) -> (x, z, y), what
Bake Axis Conversion does (ItemArtSetup imports the items with it; see ghost_pose_lib.export_fbx).
"""
import json
import math
import os
import sys

from mathutils import Matrix, Vector

ROOT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
# optional model names after the root: only those (2026-12-01; without names, every item below)
ONLY = [a for a in sys.argv[sys.argv.index("--") + 2:] if not a.startswith("-")]
BUILD = os.path.join(ROOT, "Assets", "_Art", "Tools~", "item_build.py")

# item_build.py builds whatever its command line names when it is run; load it without its last line (main())
src = open(BUILD, encoding="utf-8").read().rstrip()
assert src.endswith("main()"), "item_build.py no longer ends with main()"
sys.argv = [sys.argv[0], "--", ROOT, "--build-only"]
NS = {"__file__": BUILD, "__name__": "item_build_for_grips"}
exec(compile(src[:-len("main()")], BUILD, "exec"), NS)

# model -> named points and directions in build space; "grip_r" / "grip_l" are (point, axis, face)
GRIPS = {
    # bottle along +Y (cap at the top, 9.2 cm), the label's front on +Z
    "Item_Tonic": {"grip_r": ((0.0, 0.036, 0.0), (0, 1, 0), (0, 0, 1)), "top": (0.0, 0.092, 0.0)},
    # flat bag in XY (bottom y 0, top 7 cm, the loop above it), embroidered front up (+Z)
    "Item_Omamori": {"grip_r": ((0.0, 0.024, 0.003), (0, 1, 0), (0, 0, 1))},
    # case lying dial up (+Z), the crown and its bow at +Y: held by the crown, the dial toward the eyes
    "Item_DipNeedle": {"grip_r": ((0.0, 0.040, 0.009), (0, 1, 0), (0, 0, -1)), "dial": (0.0, 0.0, 0.0064)},
    # disc face up (+Z), the handle along -Y: held by the handle, the face toward the eyes
    "Item_BloodMirror": {"grip_r": ((0.0, -0.105, 0.0025), (0, 1, 0), (0, 0, -1)), "face": (0.0, 0.0, 0.0054)},
    # blade +X, handle along -X (x -0.004 .. -0.151), spine +Y, edge -Y
    "Item_Nata": {"grip_r": ((-0.085, -0.002, 0.0), (1, 0, 0), (0, -1, 0)), "tip": (0.185, -0.01, 0.0)},
    # handle along +Y (0 .. 0.33), the blade off the top along +X, its edge on -Y (inside the curve)
    "Item_Kama": {"grip_r": ((0.0, 0.11, 0.0), (0, 1, 0), (1, 0, 0)), "tip": (0.176, 0.32, 0.0)},
    # blade along +Y from the butt (0) to the tip (1.02), tsuba at 0.255, the edge on -X (outside of the curve)
    "Item_Bokken": {"grip_r": ((-0.012, 0.19, 0.0), (0, 1, 0), (-1, 0, 0)), "tip": (0.0, 1.02, 0.0)},
    # Y forward (breech face y 0, muzzles 0.66), Z up, X the right side; the pistol grip slopes back
    "Item_Shotgun": {"grip_r": ((0.0, -0.152, -0.032), (0, 0.426, 0.905), (0, 1, 0)),
                     "grip_l": ((0.0, 0.170, -0.014), (0, 1, 0), (1, 0, 0)),
                     "butt": (0.0, -0.452, -0.085), "breech": (0.0, 0.0, 0.012), "muzzle": (0.0, 0.66, 0.012),
                     "bore": ("dir", (0, 1, 0)), "up": ("dir", (0, 0, 1))},
    # lying face up (+Z), the print's top at +Y, the back of the moulding at z 0 (strut and turn buttons below it);
    # held by the right side bar at mid-height (x 0.087 .. 0.107, z 0 .. 0.0134), palm on the outer edge,
    # the knuckles to the back: held up, the print faces the eyes (as the mirror's disc does) (2026-12-01)
    "Item_PhotoFrame": {"grip_r": ((0.0967, 0.0, 0.0067), (0, 1, 0), (0, 0, -1)), "photo": (0.0, 0.0, 0.0037)},
}


def to_unity(v):
    return [round(v.x, 5), round(v.z, 5), round(v.y, 5)]


def detector():
    """The Poly Haven detector keeps its own frame (X along the shaft, Y up, Z across): find its ends here."""
    NS["reset_scene"]()
    info = NS["ITEMS"]["Item_MetalDetector"][0]()
    ob = info["parts"][0]
    pts = [v.co.copy() for v in ob.data.vertices]
    x0, x1 = min(p.x for p in pts), max(p.x for p in pts)
    prof = []
    for k in range(int((x1 - x0) / 0.02) + 1):
        s = [p for p in pts if x0 + 0.02 * k <= p.x < x0 + 0.02 * (k + 1)]
        if s:
            prof.append((round(x0 + 0.02 * k, 3), len(s), round(min(p.y for p in s), 3), round(max(p.y for p in s), 3),
                         round(min(p.z for p in s), 3), round(max(p.z for p in s), 3)))
    print("DETECTOR profile x0 n ymin ymax zmin zmax:")
    for row in prof:
        print("  ", row)

    def zspan(a, b):
        s = [p for p in pts if a <= p.x <= b]
        return max(p.z for p in s) - min(p.z for p in s) if s else 0.0
    coil_low = zspan(x0, x0 + 0.25) > zspan(x1 - 0.25, x1)
    hand_end = x1 if coil_low else x0
    toward = 1.0 if coil_low else -1.0                  # from the coil toward the handle
    # behind the control box a pistol grip runs down from it (the last 8.5 cm, 4 cm thick): held like a pistol,
    # thumb up, the knuckles toward the coil
    a, b = sorted((hand_end - toward * 0.085, hand_end))
    s = [p for p in pts if a <= p.x <= b]
    grip = sum(s, Vector()) / len(s)
    import numpy as np
    m = np.array([tuple(p - grip) for p in s])
    w, v = np.linalg.eigh(m.T @ m)
    ax = Vector(v[:, int(np.argmax(w))].tolist())
    if ax.y < 0:
        ax = -ax
    print("DETECTOR coil at", "x0" if coil_low else "x1", "grip from", round(a, 3), "to", round(b, 3), "->",
          tuple(round(c, 3) for c in grip), "axis", tuple(round(c, 3) for c in ax), "n", len(s))
    return info, {"grip_r": (tuple(grip), tuple(ax), (-toward, 0, 0))}


def main():
    jobs = [(m, None, g) for m, g in GRIPS.items()] + [("Item_MetalDetector", "detector", None)]
    if ONLY:
        jobs = [j for j in jobs if j[0] in ONLY]
    out = []
    for model, pre, spec in jobs:
        if pre == "detector":
            info, spec = detector()
        else:
            NS["reset_scene"]()
            info = NS["ITEMS"][model][0]()
        objs = info["parts"] + info.get("glass", [])
        rot = info["rest"](objs) if info.get("rest") else None
        off = None
        if info.get("place", True):
            _size, off = NS["place_rest"](objs, rot)
        R3 = rot.to_3x3() if rot is not None else Matrix.Identity(3)

        def point(p):
            q = Vector(p)
            if rot is not None:
                q = rot @ q
            if off is not None:
                q = off @ q
            return to_unity(q)

        def direction(d):
            return to_unity((R3 @ Vector(d)).normalized())

        row = {"model": model}
        for key, val in spec.items():
            if key.startswith("grip_"):
                p, a, f = val
                row[key] = {"point": point(p), "axis": direction(a), "face": direction(f)}
            elif isinstance(val[0], str):
                row[key] = direction(val[1])
            else:
                row[key] = point(val)
        pts = [ob.matrix_world @ v.co for ob in objs for v in ob.data.vertices]
        row["bounds_min"] = to_unity(Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))))
        row["bounds_max"] = to_unity(Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))))
        out.append(row)
        print("GRIP " + json.dumps(row, ensure_ascii=False))


main()
