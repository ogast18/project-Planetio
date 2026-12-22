# Detonator: small remote-controlled tank packed with explosives. Run: blender -b --python detonator.py -- OUTDIR [quick]
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import eb
from eb import blob, sweep, lathe

SPEC = {
    "hull": dict(a=(0.24, 0.28, 0.21), b=(0.36, 0.38, 0.29), wear=(0.72, 0.70, 0.58), wear_amt=0.85, scratch=0.7, chips=0.7, noise=7, dirt=0.3, dirt_h=0.3, rough=0.5, metal=0.6),
    "track": dict(a=(0.17, 0.17, 0.16), b=(0.32, 0.29, 0.24), noise=18, dirt=0.0, rough=0.9),
    "hub": dict(a=(0.55, 0.55, 0.52), b=(0.36, 0.36, 0.34), wear=(0.85, 0.85, 0.8), wear_amt=0.7, scratch=0.5, noise=10, dirt=0.0, rough=0.4, metal=0.8),
    "red": dict(a=(0.90, 0.10, 0.06), b=(0.66, 0.05, 0.04), wear=(0.95, 0.55, 0.4), wear_amt=0.5, scratch=0.4, chips=0.25, noise=8, dirt=0.3, dirt_h=0.3, rough=0.45, metal=0.3),
    "hazard": dict(a=(0.97, 0.80, 0.10), stripes=((0.07, 0.07, 0.07), 120), wear=(0.5, 0.45, 0.3), wear_amt=0.5, scratch=0.3, chips=0.3, noise=8, dirt=0.2, dirt_h=0.3, rough=0.5),
    "cable": dict(a=(0.10, 0.10, 0.11), b=(0.2, 0.2, 0.2), noise=10, dirt=0.0, rough=0.6),
    "glow": dict(a=(1.0, 0.12, 0.06), emit=(1.0, 0.1, 0.05), dirt=0, noise=3),
}
DISP = {
    "hull": [("CLOUDS", 0.06, 0.005), ("CLOUDS", 0.02, 0.002)],
    "track": [("VORONOI", 0.03, -0.004)],
    "hub": [("CLOUDS", 0.04, 0.002)],
    "red": [("CLOUDS", 0.05, 0.003)],
    "hazard": [("CLOUDS", 0.05, 0.002)],
}
TX, WYS, WZ, WRAD = 0.25, (-0.2, 0.0, 0.2), 0.18, 0.098
HL = 0.2
BEACON = (0, -0.05, 0.33)


def build(P):
    # ---- tracks: closed stadium loop of cleats (belongs to Body)
    pts, rad = [], []
    r = 0.14
    N = 26
    n_arc, n_line = 7, 6                        # points per half circle / per straight
    for i in range(n_line):                     # top straight, back to front
        pts.append((HL - 2 * HL * i / n_line, WZ + r)); 
    for i in range(n_arc):                      # front arc
        a = math.pi / 2 + math.pi * i / n_arc
        pts.append((-HL + r * math.cos(a), WZ + r * math.sin(a)))
    for i in range(n_line):                     # bottom straight, front to back
        pts.append((-HL + 2 * HL * i / n_line, WZ - r))
    for i in range(n_arc):                      # back arc
        a = -math.pi / 2 + math.pi * i / n_arc
        pts.append((HL + r * math.cos(a), WZ + r * math.sin(a)))
    for s in (1, -1):
        path = [(s * TX, -y, z) for y, z in pts] if False else [(s * TX, y, z) for y, z in pts]
        path.append(path[0])
        rr = [((0.04 if i % 2 == 0 else 0.016), 0.07) for i in range(len(pts))]
        rr.append(rr[0])
        sweep(path, rr, "Body", "track", segs=6, caps=("none", "none"), ref=(1, 0, 0))
        for i, y in enumerate(WYS):
            n = f"Wheel_{'L' if s > 0 else 'R'}{i}"
            c = (s * TX, y, WZ)
            lathe(c, (s, 0, 0), [(-0.05, 0.05, 0), (-0.05, WRAD - 0.012, 0), (-0.03, WRAD, 0), (0.03, WRAD, 0), (0.05, WRAD - 0.012, 0), (0.05, 0.05, 0)], n, "hub", segs=8)
            lathe(c, (s, 0, 0), [(0.045, 0.06, 0), (0.07, 0.05, 0), (0.085, 0.02, 0)], n, "hub", segs=8)
    # ---- hull
    blob((0, 0.0, 0.22), (0.19, 0.31, 0.1), "Body", "hull", n=3.5, segs=12, rings=6)
    blob((0, -0.24, 0.22), (0.17, 0.1, 0.07), "Body", "hazard", rot=(-14, 0, 0), n=3.5, segs=10, rings=5)   # sloped hazard-striped nose
    blob((0, 0.26, 0.25), (0.17, 0.1, 0.09), "Body", "hull", n=3.5, segs=8, rings=5)                         # rear motor block
    # ---- explosive canisters strapped on top
    for s in (1, -1):
        c = (s * 0.1, 0.0, 0.365)
        lathe(c, (0, 1, 0), [(-0.19, 0.045, 0), (-0.18, 0.062, 0), (-0.16, 0.068, 0), (0.16, 0.068, 0), (0.18, 0.062, 0), (0.19, 0.045, 0)], "Body", "red", segs=10)
        for y in (-0.1, 0.1):
            lathe((c[0], y, c[2]), (0, 1, 0), [(-0.02, 0.075, 0), (0.02, 0.075, 0)], "Body", "hazard", segs=10)
        sweep([(s * 0.1, 0.19, 0.37), (s * 0.12, 0.3, 0.38), (s * 0.04, 0.34, 0.3)], [0.011, 0.011, 0.011], "Body", "cable", segs=4, caps=("flat", "flat"))
    sweep([(0.02, -0.19, 0.38), (0.0, -0.22, 0.42), (-0.05, -0.2, 0.34)], [0.01] * 3, "Body", "cable", segs=4, caps=("flat", "flat"))
    sweep([(0.2, 0.25, 0.33), (0.19, 0.28, 0.42), (0.18, 0.3, 0.53)], [0.012, 0.008, 0.005], "Body", "cable", segs=4, caps=("flat", "round"))   # antenna
    # ---- beacon
    lathe(BEACON, (0, 0, 1), [(0.0, 0.055, 0), (0.06, 0.055, 0)], "Beacon", "hull", segs=10)
    blob((BEACON[0], BEACON[1], BEACON[2] + 0.08), (0.056, 0.056, 0.07), "Beacon", "glow", segs=10, rings=6)


def bones(k):
    B = []
    up = lambda p, h=0.1: (p[0], p[1], p[2] + h)
    def add(n, par, head, tail=None): B.append((n, par, head, tail or up(head)))
    add("Root", None, (0, 0, 0))
    add("Body", "Root", (0, 0, 0.18))
    add("Beacon", "Body", BEACON)
    for s, L in ((1, "L"), (-1, "R")):
        for i, y in enumerate(WYS):
            add(f"Wheel_{L}{i}", "Root", (s * TX, y, WZ))
    return B


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    outdir = a[0]; quick = len(a) > 1 and a[1] == "quick"
    os.makedirs(outdir, exist_ok=True)
    eb.pipeline("Detonator", build, {}, bones, 1.0, 512, outdir, DISP, SPEC, quick, (0, 0, 0.2), 0.8, ao_dist=0.1, extr=0.012)
