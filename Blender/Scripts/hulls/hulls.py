# usage: blender -b --python hulls.py -- OUT Wheeled|Tank|Flying TIER [quick|mask]
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import hk
from hk import box, plate, prism, lathe, tube, bolts, group, tyre, rimset, belt, imported

STEEL = dict(a=(.60, .62, .65), b=(.44, .46, .49), wear=(.85, .85, .86), dust=.3, rough=.4)
DARK = dict(a=(.15, .16, .18), b=(.21, .22, .25), wear=(.55, .56, .58), edge=.7, dust=.35)
COMMON = {
    "steel": STEEL, "dark": DARK,
    "tyre": dict(a=(.13, .125, .12), b=(.20, .18, .155), edge=0, chips=0, scratch=0, dust=.55, spin=True, rough=.9),
    "tread": dict(a=(.17, .165, .16), b=(.22, .20, .18), wear=(.36, .33, .28), edge=.6, chips=0, scratch=0, dust=.3, spin=True, rough=.9),
    "rim": dict(a=(.62, .63, .66), b=(.48, .49, .52), wear=(.9, .9, .9), dust=.35, spin=True),
    "hazard": dict(a=(.95, .68, .08), b=(.85, .58, .06), hazard=((.10, .10, .11), 4.0), dust=.25),
    "amber": dict(a=(.96, .62, .10), b=(.84, .50, .06), dust=.25),
    "head": dict(a=(1, .93, .65), emit=(1, .88, .5)), "tail": dict(a=(.9, .08, .06), emit=(.9, .06, .04)),
    "glow": dict(a=(.25, .9, 1), emit=(.2, .85, 1)), "heat": dict(a=(1, .5, .12), emit=(1, .42, .08)),
}


def spec(**kw): d = dict(COMMON); d.update(kw); return d


# ====================================================================== WHEELED
def wheeled(T):
    lift = (0, .05, .12)[T - 1]
    R, W, WX, RIM = ((.42, .34, 1.32, .25), (.50, .44, 1.36, .28), (.60, .56, 1.46, .32))[T - 1]
    Y = 1.15
    n0 = len(hk.PARTS)
    imported("Assets/Models/WheeledHull/BasicHull.fbx", {"Basic_Hull"},
             {"Hull_Main": "paint", "Hull_Dark": "trim" if T == 1 else None, "Headlight": "head", "Taillight": "tail"}, .035 if T == 1 else .03)
    if T > 1: lathe((0, .1, 1.1), (0, 0, 1), [(0, .62), (.06, .62), (.08, .59)], "dark", 32, (False, True))
    # shared small detail on the chassis
    for s in (1, -1):
        box((s * .6, -1.585, .80), (.40, .10, .24), "dark", .02)                                    # lamp housings
        box((s * .6, 1.69, .75), (.40, .06, .2), "dark", .015)
    box((0, 1.0, 1.105), (.95, .62, .05), "dark", .015)                                              # engine deck
    for i in range(5): box((0, .78 + i * .11, 1.14), (.8, .045, .03), "steel" if T > 2 else "trim", .008, segs=1)
    lathe((.52, -.95, 1.09), (0, 0, 1), [(0, .2), (.03, .2), (.045, .18)], "trim" if T == 1 else "steel", 20, (False, True))   # driver hatch
    tube([(-.8, 1.45, 1.08), (-.8, 1.45, 1.13), (-.8, .95, 1.13), (-.8, .95, 1.08)], .018, "steel", 6, sym=True)                # grab rails
    if T == 1:
        box((0, -1.70, .5), (1.7, .12, .13), "trim", .03)                                             # bumper
        bolts([(1.12, -1.6, 1.0), (1.54, -1.6, 1.0), (1.12, -.7, 1.0), (1.54, -.7, 1.0), (1.12, .7, 1.0), (1.54, .7, 1.0), (1.12, 1.6, 1.0), (1.54, 1.6, 1.0)], (0, 0, 1), sym=True)
        tube([(.8, 1.65, .5), (.8, 1.82, .5)], .05, "dark", 10, sym=True)
    else:
        ft = 2 * R + (.04 if T == 2 else .06) - lift          # fender underside, in chassis coordinates (the chassis is lifted below)
        th = .07 if T == 2 else .12; fx = WX + W / 2 + .05
        k = "armor"
        for y in (-Y, Y):                                        # three-sided fenders: slope, top, slope
            L = R * .62
            plate([(x, y + e * L, z) for x in (.98, fx) for e in (-1, 1) for z in (ft, ft + th)], k, .02, sym=True)
            for e in (-1, 1):
                if T == 2 and y * e < 0: continue                # tier 2: only the outer ends slope down
                d = R * (.52 if T == 2 else .56); z = ft - R * .5
                plate([(x, y + e * (L + q), zz) for x in (.98, fx) for q, zz in ((-.02, ft), (-.02, ft + th), (d, z), (d + th * .8, z + th * .5))], k, .02, sym=True)
            bolts([(fx - .1, y + q * L * .75, ft + th) for q in (-1, 0, 1)], (0, 0, 1), .035, .025, sym=True)
        # side armour between the wheels
        w = .10 if T == 2 else .26; y1 = Y - R - .05
        plate([(x, y, z) for x, (z0, z1) in ((.98, (.36, 1.0)), (1.0 + w, (.46, .86))) for y in (-y1, y1) for z in (z0, z1)], k, .025, sym=True)
        bolts([(1.0 + w, y, z) for y in (-y1 * .75, y1 * .75) for z in (.54, .78)], (1, 0, 0), .032, .025, sym=True)
        # bonnet and nose
        plate([(x, y, z) for x in (-.86, .86) for y, z in ((-1.28, 1.09), (-1.28, 1.15), (-.62, 1.09), (-.62, 1.15))], k, .02)
        plate([(x, y, z) for x in (-.34, .34) for y, z in ((-1.34, 1.04), (-1.36, 1.12), (-1.74, .64), (-1.80, .69))], k, .02)
        bolts([(x, -1.2, 1.15) for x in (-.76, .76)] + [(x, -.72, 1.15) for x in (-.76, .76)], (0, 0, 1), .032, .025)
        box((0, 1.74, .86), (.62, .1, .34), "dark", .02)
        for i in range(4): box((0, 1.80, .74 + i * .08), (.54, .03, .035), "steel", .008, segs=1)
        if T == 2:
            for s in (1, -1): box((s * .5, -1.84, .58), (.09, .24, .34), "dark", .02)                  # bull bar
            tube([(-.95, -1.78, .44), (-.82, -1.94, .44), (.82, -1.94, .44), (.95, -1.78, .44)], .055, "steel", 10)
            tube([(-.82, -1.94, .70), (.82, -1.94, .70)], .045, "steel", 10)
            tube([(.82, -1.94, .42), (.82, -1.94, .72)], .045, "steel", 10, sym=True)
            box((.0, -1.995, .57), (.5, .03, .16), "hazard", .01)
            tube([(.78, 1.66, .5), (.78, 1.86, .52), (.78, 1.9, .62)], .06, "dark", 10, sym=True)
        else:
            plate([(x, y, z) for x in (-1.05, 1.05) for y, z in ((-1.72, .2), (-1.98, .2), (-1.72, .74), (-1.84, .74))], "armor2", .03)   # ram plough
            plate([(x * s, y, z) for s in (1,) for x, y in ((1.03, -1.72), (1.03, -1.95), (1.42, -1.72), (1.42, -1.80)) for z in (.24, .52)], "armor2", .025, sym=True)
            for x in (-.84, -.5, -.17, .17, .5, .84): plate([(x + e, y, z) for e in (-.06, .06) for y, z in ((-1.94, .2), (-1.94, .46), (-2.14, .2), (-2.1, .25))], "steel", .015, 1)
            plate([(x, y, z) for x in (-.9, .9) for y, z in ((-1.79, .62), (-1.85, .62), (-1.75, .72), (-1.83, .72))], "hazard", .008, 1)
            # thick shoulder blocks around the turret ring, kept low so every barrel clears them
            plate([(x, y, z) for x, z1 in ((.70, 1.20), (.97, 1.12)) for y in (-.42, .62) for z in (1.06, z1)], "armor2", .025, sym=True)
            box((1.13, 0, .98), (.12, .7, .03), "glow", .006, rot=(0, 20, 0), sym=True, segs=1)
            tube([(.78, 1.62, .6), (.78, 1.86, .62), (.78, 1.9, .95), (.78, 1.96, 1.2)], .07, "dark", 12, sym=True)     # exhaust stacks
            lathe((.78, 1.955, 1.17), (0, .19, 1), [(0, .09), (.1, .09)], "steel", 12, sym=True)
            lathe((.78, 1.975, 1.272), (0, .19, 1), [(0, .06), (.005, .06)], "heat", 12, (False, True), sym=True)
            box((0, 1.83, .50), (1.3, .14, .2), "armor2", .03)
            for y in (-Y, Y): box((fx + .005, y, ft + th * .5), (.03, R * 1.05, .05), "amber", .008, sym=True, segs=1)
    for g, kd, o in hk.PARTS[n0:]:
        for v in o.data.vertices: v.co.z += lift
    # axles and wheels
    lathe((0, -Y, R), (1, 0, 0), [(-WX, .07), (WX, .07)], "dark", 10); lathe((0, Y, R), (1, 0, 0), [(-WX, .07), (WX, .07)], "dark", 10)
    group("Wheel_FL"); c = (WX, -Y, R)
    tyre(c, 1, R, W, RIM, lugs=(0, 13, 11)[T - 1], depth=(.022, .05, .095)[T - 1], sweep=(.10, .20, .26)[T - 1], lug_w=(.17, .19, .22)[T - 1])
    rimset(c, 1, W, RIM, "rim" if T < 3 else "armor2", dish=(.05, .07, .1)[T - 1], hub=(.08, .1, .13)[T - 1], nb=(5, 6, 8)[T - 1], hubk=("dark", "steel", "amber")[T - 1], cap=(.02, .03, .05)[T - 1])
    group("Hull")
    piv = {"Wheel_FL": c, "Wheel_FR": (-WX, -Y, R), "Wheel_RL": (WX, Y, R), "Wheel_RR": (-WX, Y, R)}
    sp = spec(paint=dict(a=(.17, .40, .68), b=(.13, .31, .55), seams=(("Y", -.58 + 0), ("Y", .68), ("X", .88))), trim=dict(a=(.10, .18, .30), b=(.14, .23, .37)),
              armor=dict(a=(.50, .56, .63), b=(.40, .46, .53)), armor2=dict(a=(.24, .27, .32), b=(.31, .34, .39)))
    def rig(Rr, root):
        hk.empty("Turret_Mount", (0, .1, 1.1 + lift), root)
        for n in ("FL", "FR"):
            p = hk.empty("SteerPivot_" + n, piv["Wheel_" + n], root); hk.parent_to(Rr["Wheel_" + n], p)
        for n in ("RL", "RR"): hk.parent_to(Rr["Wheel_" + n], root)
    return dict(spec=sp, pivots=piv, mirror={"Wheel_FR": "Wheel_FL", "Wheel_RR": "Wheel_FL"}, share={"Wheel_RL": "Wheel_FL"}, rig=rig, root="Wheeled_Root", treads={}, hull="Wheeled_Hull")


# ====================================================================== TANK
def tank(T):
    CX, TW, LINKS = ((1.30, .60, 48), (1.34, .70, 36), (1.37, .76, 28))[T - 1]
    imported("Assets/Models/TankHull/TankHull.fbx", {"Tank_Hull"}, {"Tank_Hull": "paint", "Tank_Plate": "plate", "Tank_Dark": "dark"}, .03)
    X1 = CX + TW / 2
    for i in range(5): box((0, .74 + i * .15, 1.265), (1.1, .06, .04), "dark", .01, segs=1)               # engine grille
    for s in (1, -1):
        lx, ly, lz = (.62, -1.86, .98) if T < 3 else (1.40, -2.10, 1.17)                                   # lamps
        box((s * lx, ly, lz), (.26, .16, .18), "dark", .025)
        box((s * lx, ly - .09, lz), (.18, .03, .11), "head", .01, segs=1)
        box((s * .62, 2.10, .78), (.2, .03, .08), "tail", .008, segs=1)
        tube([(s * .45, -2.17, .50), (s * .45, -2.27, .52), (s * .45, -2.27, .60), (s * .45, -2.17, .62)], .028, "steel", 6)   # tow hooks
    lathe((-.42, -1.05, 1.245), (0, 0, 1), [(0, .22), (.03, .22), (.05, .19)], "dark", 20, (False, True))
    bolts([(.68, y, 1.25) for y in (-1.32, -.75, .7, 1.5)], (0, 0, 1), .03, .02, sym=True)
    if T == 1:
        bolts([(x, y, 1.19) for x in (1.0, 1.6) for y in (-1.8, -.9, 0, .9, 1.8)], (0, 0, 1), .03, .02, sym=True)
        box((1.3, .9, 1.25), (.4, .7, .13), "paint", .03); box((-1.3, 1.1, 1.25), (.36, .5, .13), "plate", .03)
        tube([(.62, 2.05, .6), (.62, 2.2, .6)], .06, "dark", 10, sym=True)
    else:
        out = X1 + (.06 if T == 2 else .08); th = .07 if T == 2 else .14
        plate([(x, y, z) for x in (.9, out + th) for y in (-2.0, 2.02) for z in (1.14, 1.22)], "plate", .02, sym=True)          # wide track guards
        plate([(x, y, z) for x in (.95, out + th) for y, z in ((-1.98, 1.14), (-1.98, 1.22), (-2.26, .94), (-2.30, 1.0))], "plate", .02, sym=True)   # front mudguards
        n = 5 if T == 2 else 4; a, b = -1.92, 1.96; L = (b - a) / n
        for i in range(n):                                                                                  # side skirts
            y0, y1 = a + i * L + .015, a + (i + 1) * L - .015; low = .52 if T == 2 else .40
            if T == 2: plate([(x, y, z) for x in (out, out + th) for y in (y0, y1) for z in (low, 1.17)], "armor", .018, sym=True)
            else: plate([(x, y, z) for x, z in ((out, low), (out, 1.17), (out + th, low + .16), (out + th, 1.17), (out + .05, low)) for y in (y0, y1)], "armor", .025, sym=True)
            bolts([(out + th, (y0 + y1) / 2 + q * L * .34, z) for q in (-1, 1) for z in ((.62, 1.08) if T == 2 else (.66, 1.09))], (1, 0, 0), .034, .025, sym=True)
        # applique glacis and rear
        plate([(x, y, z) for x in (-.88, .88) for y, z in ((-1.58, 1.14), (-1.62, 1.22), (-2.04, .74), (-2.12, .80))], "armor", .025)
        bolts([(x, -1.70, 1.145) for x in (-.76, .76)] + [(x, -2.02, .885) for x in (-.76, .76)], (0, -.62, .78), .034, .03)
        box((0, 2.10, .72), (1.6, .14, .42), "armor", .03)
        tube([(.66, 2.1, .95), (.66, 2.26, .97), (.66, 2.3, 1.1)], .07, "dark", 12, sym=True)
        if T == 2:
            for s in (1, -1): box((s * 1.36, .95, 1.29), (.5, .9, .14), "paint", .03); box((s * 1.36, 1.0, 1.375), (.3, .5, .04), "dark", .01, segs=1)
            box((1.30, -.55, 1.27), (.34, .7, .1), "armor", .025, sym=True)
            box((0, -2.2, .55), (1.96, .1, .4), "armor", .03); box((0, -2.256, .55), (1.1, .02, .14), "hazard", .006, segs=1)
        else:
            for r, (y, z) in enumerate(((-1.755, 1.14), (-2.0, .935))):                                  # reactive bricks on the glacis
                for c in range(5): box((-.68 + c * .34, y - .02, z), (.29, .25, .12), "armor2", .02, rot=(40, 0, 0))
            for i in range(6): box((out - .12, -1.6 + i * .62, 1.285), (.42, .5, .14), "armor2", .03, top=(.86, .9), sym=True)   # bricks over the tracks
            for i in range(4):
                y = a + (i + .5) * L; box((out + th + .02, y, .90), (.08, L * .62, .28), "armor2", .022, sym=True)
                box((out + th + .064, y, .90), (.02, L * .34, .045), "glow" if i in (0, 3) else "amber", .005, sym=True, segs=1)
            plate([(x, y, z) for x in (-1.0, 1.0) for y, z in ((-2.16, .26), (-2.42, .24), (-2.16, .82), (-2.28, .82))], "armor2", .035)            # ram
            plate([(x, y, z) for x in (-.8, .8) for y, z in ((-2.28, .66), (-2.335, .66), (-2.26, .77), (-2.30, .77))], "hazard", .006, 1)
            for x in (-.8, -.48, -.16, .16, .48, .8): plate([(x + e, y, z) for e in (-.07, .07) for y, z in ((-2.38, .24), (-2.32, .5), (-2.58, .24), (-2.54, .3))], "steel", .015, 1)
            for s in (1, -1):
                plate([(s * x, y, z) for x, y in ((.60, -.78), (.84, -.60), (.84, -.30), (.74, -.30), (.52, -.66)) for z in (1.22, 1.40)], "armor2", .025)   # ring guards
                plate([(s * x, y, z) for x, y in ((.60, .98), (.84, .80), (.84, .50), (.74, .50), (.52, .86)) for z in (1.22, 1.40)], "armor2", .025)
                box((s * .5, 2.2, .72), (.34, .1, .3), "armor2", .025); box((s * .5, 2.255, .72), (.2, .02, .16), "heat", .006, segs=1)
            tube([(.66, 2.28, 1.0), (.66, 2.32, 1.2)], .085, "steel", 12, sym=True)
    tr = {}
    for s, n in ((1, "Track_L"), (-1, "Track_R")):
        group(n); tr[n] = belt(s * CX, TW, links=LINKS)
    piv = {"Track_L": (CX, 0, 0), "Track_R": (-CX, 0, 0)}
    Yw = (1.55, .80, .27, -.27, -.80, -1.55); ww = TW + (.06 if T < 3 else .0)
    group("Wheel_L1"); c = (CX, .80, .55)                                                                       # road wheel
    lathe(c, (1, 0, 0), [(-ww / 2, .20), (-ww / 2, .36), (-ww / 2 + .03, .385), (ww / 2 - .03, .385), (ww / 2, .36), (ww / 2, .29)], "tyre", 24, (True, False))
    lathe(c, (1, 0, 0), [(ww / 2 - .005, .30), (ww / 2 + .01, .27), (ww / 2 - .05, .22), (ww / 2 - .05, .12)], "rim" if T < 3 else "armor2", 24, (False, False))
    lathe(c, (1, 0, 0), [(ww / 2 - .055, .13), (ww / 2 + .02, .10), (ww / 2 + .03, .07)], ("dark", "steel", "amber")[T - 1], 12, (False, True))
    bolts([(CX + ww / 2 - .052, .8 + .17 * math.cos(q), .55 + .17 * math.sin(q)) for q in (2 * math.pi * k / 5 for k in range(5))], (1, 0, 0), .022, .03)
    group("Wheel_L0"); c = (CX, 1.55, .55)                                                                      # toothed end wheels
    NT = 10
    lathe(c, (1, 0, 0), [(-ww / 2, .25), (-ww / 2, .40), (ww / 2 - .0, .40), (ww / 2 + .01, .37), (ww / 2 + .01, .30), (ww / 2 - .05, .26), (ww / 2 - .05, .14)], "dark", 24, (True, False))
    lathe(c, (1, 0, 0), [(ww / 2 - .055, .15), (ww / 2 + .03, .12), (ww / 2 + .045, .08)], ("steel", "steel", "amber")[T - 1], 12, (False, True))
    for k in range(NT):
        q = 2 * math.pi * k / NT; r_ = lambda x, r, e: (CX + x, 1.55 + r * math.cos(q + e), .55 + r * math.sin(q + e))
        plate([r_(x, r, e * w) for x in (ww / 2 - .05, ww / 2 + .012) for r, w in ((.27, .10), (.46, .05)) for e in (-1, 1)], "steel", 0)
    group("Hull")
    for i, y in enumerate(Yw): piv[f"Wheel_L{i}"] = (CX, y, .55); piv[f"Wheel_R{i}"] = (-CX, y, .55)
    sh = {f"Wheel_L{i}": "Wheel_L1" for i in (2, 3, 4)}; sh["Wheel_L5"] = "Wheel_L0"
    mi = {f"Wheel_R{i}": ("Wheel_L0" if i in (0, 5) else "Wheel_L1") for i in range(6)}
    sp = spec(paint=dict(a=(.30, .42, .56), b=(.23, .33, .45), seams=(("Y", .25), ("X", .82))), plate=dict(a=(.46, .56, .66), b=(.37, .46, .56), seams=(("Y", -1.0), ("Y", 1.0))),
              armor=dict(a=(.58, .62, .64), b=(.47, .51, .54)), armor2=dict(a=(.25, .28, .33), b=(.32, .35, .40)))
    def rig(Rr, root):
        hk.empty("Tank_TurretMount", (0, .1, 1.3), root)
        for n, o in Rr.items():
            if n != "Hull": hk.parent_to(o, root)
    return dict(spec=sp, pivots=piv, mirror=mi, share=sh, rig=rig, root="Tank_Root", treads=tr, hull="Tank_Hull")


# ====================================================================== FLYING
def flying(T):
    q = (1.0, 1.35, 1.75)[T - 1]; TX, TY = ((1.25, .85), (1.28, .88), (1.36, .95))[T - 1]
    F = "Assets/Models/FlyingHull/FlyingHull.fbx"
    imported(F, {"Fly_Hull", "Fly_Canopy"}, {"Fly_Hull": "paint", "Fly_Glass": "glass"}, 0, keep=(lambda nv: T == 1 or nv > 60), smooth=("Fly_Hull", "Fly_Canopy"))
    imported(F, {"Fly_Details"}, {"Fly_Dark": "dark", "Fly_Accent": "accent"} if T == 1 else {"Fly_Dark": None, "Fly_Accent": "accent" if T == 2 else None}, .015)
    if T > 1:
        lathe((0, .15, 1.04), (0, 0, 1), [(0, .40), (.07, .40), (.085, .37)], "dark", 28, (False, True))
        for y in (-TY, TY):                                                                                       # armoured arms
            h, d = ((.16, .24) if T == 2 else (.24, .36))
            plate([(x, y + e * dd, .85 + zz) for x, dd, hh in ((.30, d * .62, h * .62), (TX, d * .42, h * .42)) for e in (-1, 1) for zz in (-hh, hh)], "dark", .02, sym=True)
            plate([(x, y + e * dd, z) for x, dd, z0 in ((.42, d * .55, .85 + h * .55), (TX - .24 * q * .8, d * .42, .85 + h * .42)) for e in (-1, 1) for z in (z0, z0 + .05)], "armor", .012, sym=True)
    else:
        tube([(.3, -.85, .90), (1.2, -.85, .88)], .022, "steel", 6, sym=True); tube([(.3, .85, .90), (1.2, .85, .88)], .022, "steel", 6, sym=True)
        bolts([(.32, y, 1.0) for y in (-.1, .4)], (.5, 0, 1), .02, .015, sym=True)
    box((0, 1.17, .85), (.34, .12, .16), "dark", .03); box((0, 1.235, .85), (.22, .02, .08), "tail", .006, segs=1)         # tail light
    if T == 2:
        plate([(x, y, z) for x, y0, y1, z0, z1 in ((.36, -.62, .62, .66, 1.06), (.66, -.44, .44, .72, .98)) for y in (y0, y1) for z in (z0, z1)], "armor", .03, sym=True)   # side pods
        plate([(x, y, z) for x, y, z in [(s * a, yy, zz) for s in (1, -1) for a, yy, zz in ((.30, -1.12, 1.0), (.36, -1.12, .74), (.34, -1.16, .90), (.16, -1.78, .92), (.18, -1.78, .78))]], "armor", .03)  # nose cap
        plate([(s * a, y, z) for s in (1, -1) for a, y, z in ((.30, .62, 1.06), (.24, 1.16, 1.0), (.34, .62, 1.0), (.28, 1.18, .92))], "armor", .02)
        bolts([(.66, y, z) for y in (-.32, .32) for z in (.79, .91)], (1, 0, 0), .025, .02, sym=True)
        box((.5, .0, 1.035), (.14, .5, .03), "dark", .008, rot=(0, 14, 0), sym=True, segs=1)
        box((.0, -1.80, .85), (.2, .03, .08), "head", .008, segs=1)
        box((.36, .0, .60), (.10, 1.5, .08), "dark", .02, sym=True)
    if T == 3:
        plate([(x, y, z) for x, y0, y1, z0, z1 in ((.30, -.98, .98, .58, 1.10), (.62, -.80, .80, .62, 1.06), (.78, -.40, .40, .70, .96)) for y in (y0, y1) for z in (z0, z1)], "armor", .035, sym=True)
        for i in range(3): box((.68, -.5 + i * .5, 1.04), (.24, .40, .10), "armor2", .022, rot=(0, 26, 0), sym=True)                  # bricks
        plate([(s * a, y, z) for s in (1, -1) for a, y, z in ((.44, -.98, 1.06), (.50, -.98, .62), (.34, -1.70, 1.0), (.40, -1.70, .66))], "armor", .035)       # blunt nose
        plate([(s * a, y, z) for s in (1, -1) for a, y, z in ((.40, -1.66, .98), (.46, -1.66, .62), (.26, -2.0, .86), (.32, -2.0, .60))], "armor2", .035)            # ram
        box((.17, -2.0, .75), (.17, .05, .09), "head", .008, sym=True, segs=1)
        plate([(x, y, z) for x in (-.30, .30) for y, z in ((-1.0, 1.06), (-1.0, 1.12), (-1.6, 1.01), (-1.6, 1.07))], "armor2", .018)
        plate([(s * a, y, z) for s in (1, -1) for a, y, z in ((.44, .96, 1.08), (.50, .96, .62), (.34, 1.40, 1.04), (.38, 1.40, .68))], "armor2", .035)         # engine block
        for s in (1, -1): box((s * .17, 1.42, .86), (.22, .04, .2), "heat", .01, segs=1)
        plate([(x, y, z) for x in (.36, .47) for y, z in ((.72, 1.04), (1.42, 1.04), (1.02, 1.30), (1.50, 1.30))], "accent", .02, sym=True)                     # fins (under barrel height)
        box((.44, 0, .56), (.14, 1.9, .10), "dark", .025, sym=True)
        bolts([(.782, y, z) for y in (-.3, .3) for z in (.76, .90)], (1, 0, 0), .028, .022, sym=True)
        box((.788, 0, .83), (.02, .36, .04), "glow", .005, sym=True, segs=1)
    # thruster: built at the front-left pivot, shared by all four
    group("Nacelle_FL"); c = (TX, -TY, .85); A = (0, 1, 0)
    L = lambda prof, k, seg=20, caps=(True, True): lathe(c, A, [(t * q, r * q) for t, r in prof], k, seg, caps)
    body = "dark" if T == 1 else "armor"
    L([(-.31, .11), (-.27, .135), (.22, .135), (.31, .105)], body)
    L([(-.38, .145), (-.36, .17), (-.31, .17), (-.29, .145)], "accent", 24, (False, True)); L([(-.375, .15), (-.33, .05), (-.40, .0001)], "dark", 20, (False, False))   # intake
    L([(.29, .10), (.33, .085), (.42, .10), (.42, .08), (.34, .06)], "steel", 20, (False, True)); L([(.345, .055), (.35, .055)], "heat", 16, (False, True))
    lathe((c[0], c[1], .85 + .10 * q), (0, 0, 1), [(0, .155 * q), (.07 * q, .17 * q), (.085 * q, .155 * q), (.06 * q, .145 * q)], "dark", 24, (False, True))     # lift fan housing
    if T > 1:
        for e in (0, 60, 120, 180, 240, 300) if T == 3 else (0, 90, 180, 270):                                        # armour ribs
            a = math.radians(e + (30 if T == 3 else 45)); nx, nz = math.cos(a), math.sin(a)
            if nz > .8: continue
            M = lambda t, r, w: [(c[0] + (nx * r - nz * w * sg) * q, c[1] + t * q, c[2] + (nz * r + nx * w * sg) * q) for sg in (1, -1)]
            plate(sum([M(t, r, w) for t, r, w in ((-.24, .12, .05), (-.18, .165 + .012 * T, .045), (.14, .165 + .012 * T, .045), (.24, .12, .04))], []), "armor2" if T == 3 else "dark", .012, 1)
    if T == 3: L([(.10, .15), (.12, .185), (.18, .185), (.20, .15)], "accent", 24)
    group("Fan_FL"); fc = (TX, -TY, .85 + .2 * q if T == 1 else .85 + .175 * q)
    lathe(fc, (0, 0, 1), [(-.02 * q, .045 * q), (.02 * q, .045 * q), (.035 * q, .02 * q)], "accent", 12)
    nb = 5 + T
    for k in range(nb):
        a = 2 * math.pi * k / nb; ca, sa = math.cos(a), math.sin(a); Lr = .138 * q
        pts = [(fc[0] + ca * r - sa * w, fc[1] + sa * r + ca * w, fc[2] + w * .35 + dz) for r in (.03 * q, Lr) for w in (-.03 * q, .03 * q) for dz in (-.004, .004)]
        plate(pts, "steel", 0)
    group("Hull")
    piv, sh = {}, {}
    for n, sx, sy in (("FL", 1, -1), ("FR", -1, -1), ("RL", 1, 1), ("RR", -1, 1)):
        piv["Nacelle_" + n] = (sx * TX, sy * TY, .85); piv["Fan_" + n] = (sx * TX, sy * TY, fc[2])
        if n != "FL": sh["Nacelle_" + n] = "Nacelle_FL"; sh["Fan_" + n] = "Fan_FL"
    sp = spec(paint=dict(a=(.68, .17, .18), b=(.55, .12, .14), dust=.2, seams=(("Y", -.45), ("Y", .60))), accent=dict(a=(.96, .62, .10), b=(.84, .50, .06), dust=.15),
              glass=dict(a=(.10, .42, .58), b=(.06, .28, .42), edge=0, chips=0, scratch=.2, dust=.1, rough=.1),
              armor=dict(a=(.52, .54, .58), b=(.42, .44, .48), dust=.25), armor2=dict(a=(.26, .25, .29), b=(.34, .32, .36), dust=.25))
    def rig(Rr, root):
        hk.empty("Fly_TurretMount", (0, .15, 1.1), root)
        for n in ("FL", "FR", "RL", "RR"):
            p = hk.empty("Thruster_" + n, piv["Nacelle_" + n], root); x, y, z = piv["Nacelle_" + n]
            hk.empty("Exhaust_" + n, (x, y + .44 * q, z), p)
            hk.parent_to(Rr["Nacelle_" + n], p); hk.parent_to(Rr["Fan_" + n], p)
    return dict(spec=sp, pivots=piv, mirror={}, share=sh, rig=rig, root="Fly_Root", treads={}, hull="Fly_Hull")


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]; out, kind, T = a[0], a[1], int(a[2]); quick = "quick" in a
    os.makedirs(out, exist_ok=True); name = f"{kind}_T{T}"
    hk.reset(); hk.group("Hull"); B = {"Wheeled": wheeled, "Tank": tank, "Flying": flying}[kind](T)
    o, groups = hk.assemble(B["spec"], name); base = os.path.join(out, name)
    if "mask" in a: hk.bake_mask(o, groups, 1024, os.path.join(out, name), f"Blender/Hull_{name}.blend"); sys.exit()
    paths = None if quick else hk.bake(o, 1024, base)
    Rr = hk.split(o, groups, B["pivots"], B["mirror"], B["share"]); bpy.data.objects.remove(o)
    if not quick:
        m = hk.final_mat(name, paths)
        for q in Rr.values():
            q.data.materials.clear(); q.data.materials.append(m); q.data.polygons.foreach_set("material_index", [0] * len(q.data.polygons))
    if B["treads"]:
        hk.tread_texture(base + "_Tread", T); tm = hk.final_mat(name + "_Tread", {"Color": base + "_Tread_Color.png", "Normal": base + "_Tread_Normal.png"})
        for n, t in B["treads"].items():      # joined into the track with the tiled material in slot 0, where the scroll script looks for it
            t.data.transform(hk.Matrix.Translation(-hk.Vector(B["pivots"][n]))); t.location = B["pivots"][n]; t.data.materials.clear(); t.data.materials.append(tm)
            side = Rr[n]; side.data.uv_layers or side.data.uv_layers.new(name="UVMap")
            bpy.ops.object.select_all(action="DESELECT"); side.select_set(True); t.select_set(True); bpy.context.view_layer.objects.active = t; bpy.ops.object.join()
            t.name = t.data.name = n; Rr[n] = t
    for q in Rr.values():      # the bake's own data is not needed in the game
        for an in ("grp",):
            if an in q.data.attributes: q.data.attributes.remove(q.data.attributes[an])
    root = hk.empty(B["root"], (0, 0, 0)); B["rig"](Rr, root); Rr["Hull"].name = Rr["Hull"].data.name = B["hull"]; hk.parent_to(Rr["Hull"], root)
    bpy.context.view_layer.update()
    ob = list(Rr.values()); cs = [q.matrix_world @ v.co for q in ob for v in q.data.vertices]
    lo = [round(min(p[i] for p in cs), 2) for i in range(3)]; hi = [round(max(p[i] for p in cs), 2) for i in range(3)]
    print("INFO", name, "tris", sum(hk._tris(q.data) for q in ob), "min", lo, "max", hi, flush=True)
    if not quick:
        hk.export(base + ".fbx", root); bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=base + ".blend", compress=True)
    hk.shots(base + ("_q" if quick else "_p") + ".png", (0, 0, .6), 8.2, ((.75, -1, .55), (.9, .9, .6), (0, -math.cos(math.radians(55)), math.sin(math.radians(55)))), samples=16)
