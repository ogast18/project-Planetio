# Boss v2: the Warrior v2 build x2 with extras. Run: blender -b --python boss2.py -- OUTDIR [quick]
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import eb2 as eb
import warrior2 as W
from eb2 import blob, sweep

GOLD = (0.96, 0.66, 0.16)
ARMOR = dict(fn="armor", a=(0.08, 0.07, 0.09), b=(0.16, 0.13, 0.15), wear=(0.95, 0.66, 0.2), rust=(0.3, 0.1, 0.05), rough=0.45, metal=0.6,
             wear_amt=0.6, chips=0.35, scratch=0.5, pt=0.3, glyph=GOLD)
SPEC = dict(W.SPEC)
SPEC.update({
    "skin": dict(W.SPEC["skin"], dark=(0.16, 0.04, 0.12), mid=(0.42, 0.1, 0.27), belly=(0.62, 0.38, 0.5), stripe=(0.06, 0.01, 0.05),
                 vein=(0.3, 0.1, 0.42), scar=(0.78, 0.62, 0.56)),
    "armor": ARMOR,
    "chestplate": dict(ARMOR, crack=((0, -0.345, 0.92), 0.4, (1.0, 0.3, 0.05))),
    "pauldron": ARMOR,
    "trim": dict(a=(0.96, 0.66, 0.16), b=(0.78, 0.46, 0.10), wear=(1.0, 0.88, 0.5), wear_amt=0.8, scratch=0.5, chips=0.6, noise=9, dirt=0.25, rough=0.4, metal=0.7),
    "eye": dict(fn="eye", inner=(1.0, 0.6, 0.35), mid=(1.0, 0.1, 0.05), outer=(0.4, 0.02, 0.02), sclera=(0.35, 0.07, 0.05), emit=(1.0, 0.1, 0.05)),
    "glow": dict(a=(1.0, 0.38, 0.06), emit=(1.0, 0.3, 0.05), dirt=0, noise=6),
})
DISP = dict(W.DISP, glow=[("CLOUDS", 0.05, 0.004)])


def build(P):
    W.build(P)
    for i in (-2, -1, 0, 1, 2):                                   # horn crown
        h = 0.28 - 0.05 * abs(i)
        sweep([(i * 0.055, -0.2, 1.17), (i * 0.1, -0.17, 1.17 + h * 0.6), (i * 0.15, -0.12, 1.17 + h)], [0.04, 0.028, 0.004], "Head", "trim", segs=6, caps=("flat", "flat"), seam=-90)
    blob((0, -0.315, 0.92), (0.12, 0.05, 0.12), "Chest", "trim", rot=(-15, 0, 0), segs=10, rings=6)     # core ring
    blob((0, -0.345, 0.92), (0.075, 0.04, 0.075), "Chest", "glow", rot=(-15, 0, 0), segs=8, rings=5)    # glowing core
    for i in range(5):                                            # back spines
        z = 1.18 - 0.1 * i
        sweep([(0, 0.4 - 0.015 * i, z), (0, 0.5 - 0.015 * i, z + 0.1), (0, 0.62 - 0.015 * i, z + 0.16)], [0.05, 0.035, 0.005], "Chest", "bone", segs=6, caps=("flat", "flat"), ref=(1, 0, 0), seam=90)
    for x, z in ((-0.17, 0.62), (0.0, 0.59), (0.17, 0.62)):       # bone trophies on the belt
        blob((x, -0.27, z), (0.055, 0.05, 0.065), "Body", "bone", segs=7, rings=5)
        for s in (1, -1):
            sweep([(x + s * 0.03, -0.29, z + 0.04), (x + s * 0.07, -0.3, z + 0.09)], [0.014, 0.003], "Body", "bone", segs=4, caps=("flat", "flat"))


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    outdir = a[0]; quick = len(a) > 1 and a[1] == "quick"
    os.makedirs(outdir, exist_ok=True)
    eb.pipeline("Boss", build, {"pw": 1.2, "chest": 1.15, "boss": True}, W.bones, 2.0, 1024, outdir, DISP, SPEC, quick, (0, 0, 1.3), 3.0, segm=1.15)
