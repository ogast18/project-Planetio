# Warrior v2: humanlike rig, soft skinned hide, real eyes. Run: blender -b --python warrior2.py -- OUTDIR [quick]
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import eb2 as eb
from eb2 import blob, sweep, eye
from mathutils import Vector

ARMOR = dict(fn="armor", a=(0.34, 0.12, 0.09), b=(0.47, 0.18, 0.12), wear=(0.84, 0.68, 0.52), rust=(0.34, 0.14, 0.06), rough=0.5, metal=0.5,
             wear_amt=0.9, chips=0.8, scratch=0.7, pt=0.8)
SPEC = {
    "skin": dict(fn="skin", dark=(0.05, 0.2, 0.18), mid=(0.15, 0.4, 0.31), belly=(0.56, 0.68, 0.48), stripe=(0.02, 0.09, 0.1),
                 vein=(0.1, 0.2, 0.32), scar=(0.68, 0.64, 0.5),
                 joints=[(0.76, 0.36, 0.6), (0.5, 0.36, 0.6), (0.375, 0.06, 0.34), (0.09, 0.06, 0.34), (0.98, 0.3, 0.6)]),
    "armor": ARMOR,
    "chestplate": ARMOR,
    "pauldron": dict(ARMOR, mark=(0.93, 0.83, 0.55)),
    "trim": dict(a=(0.62, 0.46, 0.32), b=(0.48, 0.34, 0.24), wear=(0.9, 0.82, 0.68), wear_amt=0.8, scratch=0.5, chips=0.7, noise=9, dirt=0.3, rough=0.5, metal=0.5),
    "bone": dict(a=(0.86, 0.80, 0.64), b=(0.60, 0.54, 0.42), noise=14, dirt=0.25, rough=0.6),
    "gum": dict(a=(0.42, 0.1, 0.14), b=(0.3, 0.06, 0.1), noise=12, dirt=0, rough=0.4),
    "eye": dict(fn="eye", inner=(1.0, 0.9, 0.3), mid=(1.0, 0.55, 0.04), outer=(0.5, 0.17, 0.02), sclera=(0.42, 0.24, 0.08), emit=(1.0, 0.6, 0.08)),
}
DISP = {
    "skin": [("CLOUDS", 0.16, 0.012)],
    "armor": [("CLOUDS", 0.06, 0.008), ("CLOUDS", 0.02, 0.003)],
    "chestplate": [("CLOUDS", 0.06, 0.008), ("CLOUDS", 0.02, 0.003)],
    "pauldron": [("CLOUDS", 0.06, 0.008), ("CLOUDS", 0.02, 0.003)],
    "trim": [("CLOUDS", 0.04, 0.004)],
    "bone": [("CLOUDS", 0.05, 0.004)],
}


def eye_set(c, axis, r, bone, big=True):
    """Eyeball + upper/lower lid arcs + brow ridge, all around the given outward axis."""
    ax = Vector(axis).normalized(); cv = Vector(c)
    eye(c, axis, r, bone, "eye", segs=8 if big else 6, rings=3 if big else 2)
    if not big: return
    xa = Vector((0, 0, 1)).cross(ax); xa.normalize(); ya = ax.cross(xa)
    def arc(a0, a1, rad, off, n=5):
        pts = []
        for i in range(n):
            a = math.radians(a0 + (a1 - a0) * i / (n - 1))
            pts.append(tuple(cv + ax * off * r + (xa * math.sin(a) + ya * math.cos(a)) * rad * r))
        return pts
    sweep(arc(-85, 85, 1.12, 0.1), [0.3 * r] * 5, bone, "skin", segs=4, caps=("flat", "flat"), ref=tuple(ax))        # upper lid
    sweep(arc(100, 260, 1.1, 0.1), [0.26 * r] * 5, bone, "skin", segs=4, caps=("flat", "flat"), ref=tuple(ax))       # lower lid
    sweep(arc(-75, 75, 1.65, 0.0, 4), [0.42 * r, 0.5 * r, 0.5 * r, 0.42 * r], bone, "skin", segs=5, caps=("round", "round"), ref=tuple(ax))   # brow ridge


def build(P):
    pw = P.get("pw", 1.0)
    boss = P.get("boss", False)
    cp = P.get("chest", 1.0)
    px = 0.42 + 0.2 * (pw - 1)
    # ---- torso: one skin surface pelvis -> chest, soft at the waist; neck blends Chest -> Head
    sweep([(0, 0.07, 0.55), (0, 0.06, 0.70), (0, 0.02, 0.84), (0, -0.03, 0.97), (0, -0.07, 1.07)],
          [(0.19, 0.25), (0.2, 0.25), (0.22, 0.27), (0.27, 0.33), (0.21, 0.27)], "Chest", "skin", segs=10, ref=(1, 0, 0), step=0.07,
          bones=["Body", "Chest"], joints=[2], width=0.14)
    sweep([(0, -0.04, 1.03), (0, -0.09, 1.1), (0, -0.17, 1.14)], [(0.12, 0.12), (0.1, 0.11), (0.09, 0.1)], "Chest", "skin", segs=8, ref=(1, 0, 0), step=0.045,
          caps=("flat", "flat"), bones=["Chest", "Head"], joints=[1], width=0.08)
    blob((0, 0.14, 1.0), (0.28, 0.26, 0.26), "Chest", "skin", segs=10, rings=6)                                   # hump
    # ---- chest, back, ridge, collar, belt
    blob((0, -0.21, 0.93), (0.3 * cp, 0.12, 0.25 * cp), "Chest", "chestplate", rot=(-15, 0, 0), n=3, segs=12, rings=7)
    blob((0, 0.31, 0.99), (0.26, 0.1, 0.24), "Chest", "armor", rot=(10, 0, 0), n=3, segs=10, rings=6)
    for i in range(4):
        blob((0, 0.39 - 0.015 * i, 1.2 - 0.12 * i), (0.045, 0.07, 0.065), "Chest", "trim", rot=(-35 - 4 * i, 0, 0), segs=6, rings=4)
    blob((0, -0.02, 1.11), (0.3, 0.2, 0.07), "Chest", "armor", segs=8, rings=5)
    blob((0, -0.12, 0.66), (0.2, 0.17, 0.08), "Body", "armor", rot=(-10, 0, 0), n=3, segs=7, rings=5)
    # ---- head (rigid skull), jaw, mouth, eyes, horns
    sweep([(0, -0.12, 1.12), (0, -0.28, 1.15), (0, -0.42, 1.12), (0, -0.56, 1.06)], [(0.14, 0.13), (0.15, 0.14), (0.11, 0.095), (0.06, 0.055)], "Head", "skin", segs=12)
    sweep([(0, -0.24, 0.99), (0, -0.4, 0.95), (0, -0.57, 0.93)], [(0.09, 0.05), (0.075, 0.04), (0.05, 0.03)], "Jaw", "skin", segs=8, caps=("flat", "round"))
    blob((0, -0.42, 0.985), (0.06, 0.13, 0.02), "Jaw", "gum", segs=6, rings=3)
    for s in (1, -1):
        for y in (-0.36, -0.42, -0.48, -0.54):
            sweep([(s * 0.045, y, 0.97), (s * 0.045, y, 1.0)], [0.013, 0.002], "Jaw", "bone", segs=4, caps=("flat", "flat"))
            sweep([(s * 0.05, y - 0.02, 1.04), (s * 0.05, y - 0.02, 1.005)], [0.013, 0.002], "Head", "bone", segs=4, caps=("flat", "flat"))
        sweep([(s * 0.05, -0.55, 0.95), (s * 0.11, -0.62, 0.91), (s * 0.07, -0.67, 0.87)], [0.03, 0.022, 0.004], "Jaw", "bone", segs=5, caps=("flat", "flat"), seam=-90 * s)
        eye_set((s * 0.08, -0.36, 1.2), (s * 0.55, -0.6, 0.55), 0.056, "Head")
        eye_set((s * 0.05, -0.47, 1.13), (s * 0.5, -0.7, 0.4), 0.022, "Head", big=False)
        eye_set((s * 0.125, -0.27, 1.22), (s * 0.8, -0.2, 0.55), 0.022, "Head", big=False)
        sweep([(s * 0.09, -0.2, 1.2), (s * 0.14, -0.12, 1.3), (s * 0.18, 0.0, 1.35), (s * 0.17, 0.1, 1.32)], [0.04, 0.032, 0.02, 0.004], "Head", "bone", segs=7, caps=("flat", "flat"), seam=-90 * s)
    sweep([(0, -0.26, 1.23), (0, -0.05, 1.31), (0, 0.1, 1.27)], [(0.02, 0.05), (0.03, 0.07), (0.02, 0.03)], "Head", "trim", segs=6, caps=("flat", "round"))
    # ---- arms: shoulder -> elbow -> wrist -> fist as one surface, soft at each joint
    for s in (1, -1):
        L = "L" if s > 0 else "R"
        sweep([(s * 0.38, -0.02, 1.07), (s * 0.4, -0.03, 1.02), (s * 0.46, -0.10, 0.76), (s * 0.47, -0.26, 0.50), (s * 0.47, -0.31, 0.40)],
              [(0.09, 0.1), (0.1, 0.105), (0.085, 0.09), (0.075, 0.095), (0.065, 0.08)], "Arm_" + L, "skin", segs=8, ref=(1, 0, 0), step=0.045,
              bones=["Chest", "Arm_" + L, "Fore_" + L, "Hand_" + L], joints=[1, 2, 3], width=0.1, seam=-90 * s)
        blob((s * 0.465, -0.18, 0.63), (0.115, 0.115, 0.17), "Fore_" + L, "armor", axis=(0, -0.16, -0.26), segs=8, rings=6, n=2.6)
        blob((s * 0.47, -0.345, 0.4), (0.06, 0.05, 0.05), "Hand_" + L, "armor", segs=6, rings=4)
        for dx in (-0.04, 0.0, 0.04):
            sweep([(s * 0.47 + dx, -0.34, 0.36), (s * 0.47 + dx * 1.2, -0.41, 0.19)], [0.035, 0.006], "Hand_" + L, "bone", segs=4, caps=("flat", "flat"), seam=-90 * s)
        # pauldron: lighter rim metal under a darker marked dome
        blob((s * px, -0.02, 1.09), (0.22 * pw, 0.21 * pw, 0.14 * pw), "Chest", "trim", rot=(0, s * 18, 0), segs=11, rings=6)
        blob((s * px, -0.02, 1.115), (0.2 * pw, 0.19 * pw, 0.135 * pw), "Chest", "pauldron", rot=(0, s * 18, 0), segs=12, rings=7)
        blob((s * (0.46 + 0.25 * (pw - 1)), -0.02, 0.97), (0.15 * pw, 0.15 * pw, 0.07 * pw), "Chest", "trim", rot=(0, s * 30, 0), segs=8, rings=5)
        if boss:
            for dx, dy, h in ((0, 0, 0.3), (-0.09, -0.07, 0.2), (0.09, 0.07, 0.2)):
                sweep([(s * px + s * dx, -0.02 + dy, 1.2), (s * px + s * dx * 1.3, -0.02 + dy, 1.2 + h)], [0.05, 0.004], "Chest", "trim", segs=6, caps=("flat", "flat"))
    # ---- legs: hip -> knee -> ankle -> toes as one surface (plantigrade, knee bent forward)
    for s in (1, -1):
        L = "L" if s > 0 else "R"
        x = s * 0.2
        sweep([(x, 0.07, 0.74), (x, 0.06, 0.66), (x, -0.034, 0.375), (x, 0.06, 0.09), (x, 0.0, 0.05), (x, -0.1, 0.04), (x, -0.19, 0.035)],
              [(0.15, 0.15), (0.145, 0.14), (0.1, 0.1), (0.06, 0.06), (0.045, 0.065), (0.04, 0.07), (0.032, 0.06)], "Leg_" + L, "skin", segs=7, ref=(1, 0, 0),
              step=0.045, bones=["Body", "Leg_" + L, "Shin_" + L, "Foot_" + L], joints=[1, 2, 3], width=0.1, seam=-90 * s)
        blob((x, 0.085, 0.055), (0.05, 0.06, 0.05), "Foot_" + L, "skin", segs=6, rings=4)
        for dx in (-0.04, 0.0, 0.04):
            sweep([(x + dx, -0.2, 0.04), (x + dx * 1.3, -0.29, 0.02)], [0.03, 0.005], "Foot_" + L, "bone", segs=4, caps=("flat", "flat"), seam=-90 * s)
        blob((x, -0.07, 0.375), (0.1, 0.085, 0.085), "Shin_" + L, "armor", segs=8, rings=5)
        blob((x, -0.035, 0.24), (0.085, 0.075, 0.15), "Shin_" + L, "armor", axis=(0, 0.094, -0.285), segs=8, rings=6)
    if boss: pass


def bones(k):
    def v(x, y, z): return (x * k, y * k, z * k)
    up = lambda p, h=0.1: (p[0], p[1], p[2] + h * k)
    B = []
    def add(n, par, head): B.append((n, par, head, up(head)))
    add("Root", None, v(0, 0, 0))
    add("Body", "Root", v(0, 0.06, 0.66))
    add("Chest", "Body", v(0, 0.02, 0.84))
    add("Head", "Chest", v(0, -0.08, 1.06))
    add("Jaw", "Head", v(0, -0.2, 1.03))
    for s, L in ((1, "L"), (-1, "R")):
        add("Arm_" + L, "Chest", v(s * 0.4, -0.03, 1.02))
        add("Fore_" + L, "Arm_" + L, v(s * 0.46, -0.10, 0.76))
        add("Hand_" + L, "Fore_" + L, v(s * 0.47, -0.26, 0.50))
        add("Leg_" + L, "Body", v(s * 0.2, 0.06, 0.66))
        add("Shin_" + L, "Leg_" + L, v(s * 0.2, -0.034, 0.375))
        add("Foot_" + L, "Shin_" + L, v(s * 0.2, 0.06, 0.09))
    return B


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    outdir = a[0]; quick = len(a) > 1 and a[1] == "quick"
    os.makedirs(outdir, exist_ok=True)
    eb.pipeline("Warrior", build, {}, bones, 1.0, 1024, outdir, DISP, SPEC, quick, (0, 0, 0.65), 1.5, segm=1.0)
