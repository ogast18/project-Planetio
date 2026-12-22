# Thrower: small alien rider in a mustard buggy with a mortar. Run: blender -b --python thrower.py -- OUTDIR [quick]
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import eb2 as eb
from eb2 import blob, sweep, lathe
from warrior2 import eye_set

SPEC = {
    "paint": dict(a=(0.96, 0.74, 0.18), b=(0.80, 0.54, 0.12), wear=(0.42, 0.36, 0.30), wear_amt=0.85, scratch=0.7, chips=0.8, noise=6, dirt=0.25, rough=0.55, metal=0.3),
    "frame": dict(a=(0.19, 0.19, 0.21), b=(0.30, 0.30, 0.32), wear=(0.68, 0.68, 0.70), wear_amt=0.8, scratch=0.6, chips=0.5, noise=8, dirt=0.3, rough=0.5, metal=0.7),
    "tire": dict(a=(0.17, 0.16, 0.15), b=(0.30, 0.27, 0.22), noise=20, dirt=0.0, rough=0.9),
    "hub": dict(a=(0.62, 0.62, 0.64), b=(0.4, 0.4, 0.42), wear=(0.9, 0.9, 0.9), wear_amt=0.6, scratch=0.5, noise=10, dirt=0.0, rough=0.4, metal=0.8),
    "skin": dict(a=(0.34, 0.28, 0.42), b=(0.56, 0.50, 0.60), cells=70, noise=9, dirt=0.2, rough=0.7),
    "armor": dict(a=(0.36, 0.26, 0.17), b=(0.50, 0.36, 0.22), wear=(0.85, 0.72, 0.5), wear_amt=0.8, scratch=0.6, chips=0.6, noise=6, dirt=0.3, rough=0.5, metal=0.5),
    "lamp": dict(a=(1.0, 0.62, 0.08), emit=(1.0, 0.62, 0.08), dirt=0, noise=3),
    "eye": dict(fn="eye", inner=(1.0, 0.95, 0.4), mid=(1.0, 0.75, 0.1), outer=(0.5, 0.3, 0.02), sclera=(0.45, 0.35, 0.15), emit=(1.0, 0.8, 0.15)),
    "glow": dict(a=(0.3, 1.0, 0.25), emit=(0.3, 1.0, 0.25), dirt=0, noise=3),
}
DISP = {
    "paint": [("CLOUDS", 0.07, 0.008), ("CLOUDS", 0.02, 0.003)],
    "frame": [("CLOUDS", 0.05, 0.004)],
    "tire": [("VORONOI", 0.03, -0.006)],
    "hub": [("CLOUDS", 0.04, 0.003)],
    "skin": [("VORONOI", 0.04, -0.01), ("CLOUDS", 0.12, 0.01)],
    "armor": [("CLOUDS", 0.05, 0.006)],
}
WR = 0.24                       # wheel radius
WY = (-0.34, 0.36)              # front / rear axle y
WX = 0.37                        # wheel centre x
CD = (0, -math.cos(math.radians(20)), math.sin(math.radians(20)))   # barrel direction
MOUNT = (0, -0.3, 0.55)


def build(P):
    # ---- chassis (Body)
    blob((0, 0.0, 0.3), (0.27, 0.54, 0.07), "Body", "frame", n=4, segs=10, rings=5)
    blob((0, -0.56, 0.3), (0.3, 0.06, 0.07), "Body", "frame", n=4, segs=8, rings=4)                    # bumper
    for y in WY:
        lathe((0, y, WR), (1, 0, 0), [(-WX, 0.035, 0), (WX, 0.035, 0)], "Body", "frame", segs=8)        # axles
    blob((0, -0.3, 0.42), (0.34, 0.3, 0.13), "Body", "paint", n=3.5, segs=12, rings=6)                  # hood
    blob((0, 0.08, 0.44), (0.31, 0.34, 0.14), "Body", "paint", n=3.5, segs=12, rings=6)                 # seat tub
    for s in (1, -1):
        blob((s * 0.3, 0.02, 0.42), (0.09, 0.3, 0.12), "Body", "paint", n=3.5, segs=8, rings=5)         # side panels
        blob((s * 0.22, -0.57, 0.4), (0.055, 0.04, 0.055), "Body", "lamp", segs=6, rings=4)             # lamps
    # engine and exhausts at the back
    blob((0, 0.44, 0.52), (0.3, 0.2, 0.15), "Body", "paint", n=3.5, segs=10, rings=6)
    blob((0, 0.46, 0.67), (0.19, 0.15, 0.07), "Body", "frame", n=3, segs=8, rings=5)
    for s in (1, -1):
        sweep([(s * 0.14, 0.52, 0.58), (s * 0.15, 0.6, 0.72), (s * 0.15, 0.62, 0.86)], [0.04, 0.04, 0.05], "Body", "frame", segs=8, caps=("flat", "flat"))
    # roll bar behind the rider
    sweep([(-0.29, 0.34, 0.45), (-0.29, 0.28, 0.9), (0, 0.24, 1.04), (0.29, 0.28, 0.9), (0.29, 0.34, 0.45)], [0.032] * 5, "Body", "frame", segs=6, caps=("flat", "flat"), sub=3)
    # ---- rider (small skinny alien)
    eb.uvq(0.8)
    blob((0, 0.1, 0.7), (0.14, 0.11, 0.2), "Body", "skin", rot=(-8, 0, 0), segs=8, rings=6)
    blob((0, 0.03, 0.72), (0.15, 0.06, 0.15), "Body", "armor", rot=(-8, 0, 0), n=3, segs=8, rings=5)
    eb.uvq(1)
    for s in (1, -1):
        blob((s * 0.18, 0.1, 0.83), (0.075, 0.07, 0.05), "Body", "armor", segs=7, rings=5)             # shoulder pads
        sweep([(s * 0.16, 0.1, 0.78), (s * 0.19, -0.02, 0.66), (s * 0.12, -0.12, 0.62)], [0.04, 0.035, 0.03], "Body", "skin", segs=6, caps=("round", "round"))
        sweep([(s * 0.08, 0.14, 0.52), (s * 0.1, -0.04, 0.58), (s * 0.1, -0.16, 0.42)], [0.055, 0.045, 0.035], "Body", "skin", segs=6, caps=("round", "round"))
    sweep([(0, 0.09, 0.84), (0, 0.07, 0.92)], [0.045, 0.04], "Body", "skin", segs=6, caps=("flat", "flat"))
    # head
    blob((0, 0.05, 1.04), (0.14, 0.17, 0.16), "Head", "skin", segs=12, rings=8)
    for s in (1, -1):
        eye_set((s * 0.07, -0.12, 1.07), (s * 0.4, -0.9, 0.25), 0.052, "Head")
        blob((s * 0.15, 0.08, 1.04), (0.02, 0.05, 0.04), "Head", "skin", segs=5, rings=4)           # ear nub
    sweep([(0, -0.06, 1.17), (0, 0.04, 1.2)], [(0.02, 0.03), (0.015, 0.03)], "Head", "armor", segs=5, caps=("round", "round"))
    # ---- cannon: breech block, barrel, muzzle ring, glowing mouth. Local origin = MOUNT.
    blob((0, -0.3, 0.49), (0.12, 0.1, 0.06), "Body", "frame", n=3.5, segs=8, rings=4)               # mount bracket on the hood
    lathe(MOUNT, CD, [(-0.1, 0.09, 0), (-0.06, 0.13, 0), (0.05, 0.13, 0), (0.1, 0.1, 0), (0.26, 0.1, 0), (0.29, 0.13, 0), (0.34, 0.13, 0)], "Cannon", "frame", segs=12)
    lathe(MOUNT, CD, [(0.0, 0.135, 0), (0.1, 0.135, 0)], "Cannon", "paint", segs=12)                  # painted sleeve
    lathe(MOUNT, CD, [(0.335, 0.09, 0), (0.352, 0.09, 0)], "Cannon", "glow", segs=12)
    # ---- wheels
    for s, L in ((1, "L"), (-1, "R")):
        for i, y in enumerate(WY):
            n = f"Wheel_{L}{i}"
            c = (s * WX, y, WR)
            lathe(c, (s, 0, 0), [(-0.08, 0.12, 0), (-0.08, 0.19, 0), (-0.068, 0.212, 0.5), (-0.05, 0.222, 1), (0.05, 0.222, 1), (0.068, 0.212, 0.5), (0.08, 0.19, 0), (0.08, 0.12, 0)], n, "tire", segs=30, lugs=10)
            lathe(c, (s, 0, 0), [(0.075, 0.12, 0), (0.095, 0.1, 0), (0.115, 0.05, 0)], n, "hub", segs=10)


def bones(k):
    B = []
    up = lambda p, h=0.1: (p[0], p[1], p[2] + h)
    def add(n, par, head, tail=None): B.append((n, par, head, tail or up(head)))
    add("Root", None, (0, 0, 0))
    add("Body", "Root", (0, 0, 0.25))
    add("Head", "Body", (0, 0.07, 0.9))
    add("Cannon", "Body", MOUNT, (MOUNT[0] + CD[0] * 0.2, MOUNT[1] + CD[1] * 0.2, MOUNT[2] + CD[2] * 0.2))
    for s, L in ((1, "L"), (-1, "R")):
        for i, y in enumerate(WY):
            add(f"Wheel_{L}{i}", "Root", (s * WX, y, WR))
    return B


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    outdir = a[0]; quick = len(a) > 1 and a[1] == "quick"
    os.makedirs(outdir, exist_ok=True)
    eb.pipeline("Thrower", build, {}, bones, 1.0, 1024, outdir, DISP, SPEC, quick, (0, 0, 0.55), 1.7, ao_dist=0.2, extr=0.02)
