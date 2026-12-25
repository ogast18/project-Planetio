# usage: blender -b --python turrets.py -- OUT Cannon|Heavy|Shotgun|Minigun|Flame|Laser TIER [quick|mask]
# Turret kit on top of hk.py. Model metres, front -Y, up Z, the turret turns around (0, 0).
# T1 = the old shape with detail, T2 = armoured and longer barrel, T3 = heavier, longest barrel, neon cyan.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import hk
from hk import box, plate, lathe, tube, bolts, group

FWD = (0, -1, 0)
UP = (0, 0, 1)
SPEC = {
    "paint": dict(a=(.50, .70, .86), b=(.42, .61, .77), dust=.15, dust_h=.5, grain=7),
    "armor": dict(a=(.58, .62, .64), b=(.47, .51, .54), dust=.15, dust_h=.5, grain=7),
    "armor2": dict(a=(.24, .27, .32), b=(.31, .34, .39), dust=.15, dust_h=.5, grain=7),
    "dark": dict(a=(.15, .16, .18), b=(.21, .22, .25), wear=(.55, .56, .58), edge=.7, dust=.15, dust_h=.5),
    "barrel": dict(a=(.20, .21, .24), b=(.27, .28, .31), wear=(.62, .63, .66), edge=.9, dust=.1, dust_h=.5, rough=.35),
    "steel": dict(a=(.60, .62, .65), b=(.44, .46, .49), wear=(.85, .85, .86), dust=.1, dust_h=.5, rough=.4),
    "bore": dict(a=(.03, .03, .035), edge=0, chips=0, scratch=0, dust=0),
    "amber": dict(a=(.96, .62, .10), b=(.84, .50, .06), dust=.12, dust_h=.5),
    "hazard": dict(a=(.95, .68, .08), b=(.85, .58, .06), hazard=((.10, .10, .11), 14.0), dust=.1, dust_h=.5),
    "fuel": dict(a=(.90, .42, .22), b=(.78, .33, .17), dust=.12, dust_h=.5, grain=7),
    "glow": dict(a=(.25, .9, 1), emit=(.2, .85, 1)),
    "heat": dict(a=(1, .5, .12), emit=(1, .42, .08)),
}
ARM = (None, "armor", "armor2")


def shell(T, w, yf, yb, h, z0=.06, ring=None, antenna=True):
    """Turret ring + body with a sloped front + hatch. From T2: cheek armour, rear bustle. T3: cyan strips, antenna."""
    R = ring or w * .5
    lathe((0, 0, 0), UP, [(0, R), (z0, R), (z0 + .012, R - .03)], "dark", 32, (False, True))
    plate([(x, y, z) for x in (-w / 2, w / 2) for y, z in ((yb, z0), (yb, h), (yf + .16, h), (yf, h - .11), (yf, z0))], "paint", .025)
    lathe((w * .2, yb - .2, h), UP, [(0, .085), (.02, .085), (.032, .07)], "dark", 16, (False, True))           # hatch
    if T == 1:
        bolts([(w * .5 - .05, y, h) for y in (yf + .22, yb - .06)], UP, .016, .012, sym=True)
        return
    k = ARM[T - 1]; t = .045 if T == 2 else .075
    plate([(x, y, z) for x, (z0_, z1_) in ((w / 2, (.09, h - .03)), (w / 2 + t, (.11, h - .07))) for y in (yf + .03, yb - .05) for z in (z0_, z1_)], k, .015, sym=True)   # cheeks
    box((0, yb + .07, h * .56), (w * .78, .15, h * .62), k, .02)                                              # bustle
    box((-w * .22, yf + .3, h + .03), (.1, .08, .06), "dark", .01)                                            # periscope
    if T == 2:
        bolts([(w / 2 + t, y, z) for y in (yf + .12, yb - .14) for z in (.14, h - .1)], (1, 0, 0), .016, .012, sym=True)
        box((0, yb + .147, h * .56), (w * .5, .01, .05), "hazard", .004, segs=1)
    else:
        plate([(x, y, z) for x in (-w / 2 - .02, w / 2 + .02) for y, z in ((yf + .1, h + .005), (yf + .32, h + .005), (yf - .02, h - .13), (yf + .08, h + .05), (yf + .3, h + .05))], "armor2", .02)   # brow plate
        box((w / 2 + t + .004, (yf + yb) / 2 + .02, h * .5), (.012, (yb - yf) * .5, .028), "glow", .004, segs=1, sym=True)
        box((0, yb + .147, h * .56), (w * .5, .01, .03), "glow", .004, segs=1)
        if antenna: tube([(w * .38, yb - .02, h), (w * .38, yb - .02, h + .34)], .008, "steel", 6)              # antenna
        if antenna: lathe((w * .38, yb - .02, h + .34), UP, [(0, .016), (.03, .016)], "glow", 8)


def mantlet(T, yf, z, rb, wide=0.0):
    """The socket the barrel comes out of. wide > 0: a box mantlet for side-by-side barrels."""
    if T == 1 or wide:
        s = (1.0, 1.15, 1.3)[T - 1]
        box((0, yf - .045 * s, z), ((rb * 4.2 + wide) * s, .1 * s, rb * 4.2 * s), ("paint", "armor", "armor2")[T - 1], .02)
        if T == 3: box((0, yf - .045 * s - .05 * s - .004, z + rb * 1.6 * s), ((rb * 4.2 + wide) * s * .8, .01, .022), "glow", .004, segs=1)
        return
    k = ARM[T - 1]; R = min(rb * (2.6 if T == 2 else 3.0), z - .03); d = .14 if T == 2 else .2
    lathe((0, yf + .02, z), FWD, [(0, R), (d * .6, R), (d * .8, R * .82), (d, R * .6)], k, 20, (True, True))
    bolts([(R * .75 * math.cos(a), yf - d * .6 - .002, z + R * .75 * math.sin(a)) for a in (math.radians(45 + 90 * i) for i in range(4))], FWD, .014, .01)
    if T == 3:
        lathe((0, yf + .02, z), FWD, [(d * .66, R * .96), (d * .74, R * .9)], "glow", 20, (False, False))
        for s in (1, -1): box((s * R * 1.05, yf - .02, z + R * .1), (.05, d * 1.1, R * 1.7), "armor2", .015)


def gun(y0, L, r, T, z, x=0.0, brake=1.0):
    """Barrel from y0 forward. T1 plain, T2 sleeve + muzzle brake, T3 thermal sleeves + cyan ring + double-baffle brake."""
    c = (x, y0, z); P = [(-.03, r * 1.35), (.05, r * 1.35), (.06, r)]
    if T == 1:
        P += [(L - .07, r), (L - .06, r * 1.3), (L, r * 1.3)]
    elif T == 2:
        P += [(L * .35, r), (L * .36, r * 1.18), (L * .6, r * 1.18), (L * .61, r), (L - .13 * brake, r), (L - .12 * brake, r * 1.55), (L, r * 1.55)]
    else:
        P += [(L * .22, r), (L * .23, r * 1.2), (L * .38, r * 1.2), (L * .39, r), (L * .47, r), (L * .48, r * 1.2), (L * .63, r * 1.2), (L * .64, r),
              (L - .2 * brake, r), (L - .19 * brake, r * 1.6), (L - .12 * brake, r * 1.6), (L - .11 * brake, r * 1.1), (L - .08 * brake, r * 1.1), (L - .07 * brake, r * 1.7), (L, r * 1.7)]
        lathe(c, FWD, [(L * .4, r * 1.04), (L * .455, r * 1.04)], "glow", 16, (False, False))
    lathe(c, FWD, P, "barrel", 18, (True, True))
    lathe((x, y0 - L - .002, z), FWD, [(0, r * .62), (.003, r * .62)], "bore", 12, (False, True))
    if T > 1:     # side ports of the muzzle brake
        for e in ((.065,) if T == 2 else (.16, .04)):
            box((x, y0 - L + e * brake, z), (r * (3.4 if T == 2 else 3.7), .03 * brake, r * .9), "bore", .004, segs=1)
    return (x, y0 - L, z)


def cannon(T):
    z, y0 = .2, -.30
    shell(T, .60, -.37, .35, .34); mantlet(T, -.37, z, .05)
    if T > 1: box((.0, .18, .40), (.22, .18, .1), ARM[T - 1], .015)                 # shell locker on top
    group("Barrel"); tip = gun(y0, .6 * (1, 1.25, 1.5)[T - 1], .05 * (1, .9, .82)[T - 1], T, z)
    return dict(pre="Cannon", piv={"Barrel": (0, y0, z)}, muzzle=tip, mp="Barrel")


def heavy(T):
    z, y0 = .19, -.42
    shell(T, .78, -.44, .55, .41); mantlet(T, -.44, z, .085)
    if T > 1:
        for s in (1, -1): box((s * .27, .3, .47), (.16, .3, .1), ARM[T - 1], .02)       # ammo lockers
    group("Barrel"); tip = gun(y0, .8 * (1, 1.2, 1.4)[T - 1], .1 * (1, .9, .84)[T - 1], T, z, brake=1.4)
    if T > 1: lathe((0, y0 - .8 * (1, 1.2, 1.4)[T - 1] * .5, z), FWD, [(0, .1 * 1.35), (.12, .1 * 1.35), (.15, .1 * .95)], "barrel", 18)   # bore evacuator
    return dict(pre="HeavyCannon", piv={"Barrel": (0, y0, z)}, muzzle=tip, mp="Barrel")


def shotgun(T):
    z, y0 = .2, -.25
    shell(T, .62, -.33, .31, .34); mantlet(T, -.33, z, .045, wide=.16)
    for i in range(T):                                                                   # shell racks: 1, 2, 3 rows
        s = 1 if i % 2 == 0 else -1; zz = .13 + (i // 2) * .12 + (.0 if T < 3 else .02)
        box((s * .33, -.05, zz), (.03, .36, .09), "dark", .01)
        for j in range(5): lathe((s * .335, -.19 + j * .07, zz), (s, 0, 0), [(0, .022), (.03, .022), (.04, .018)], "fuel" if j % 2 else "amber", 10, (False, True))
    group("Barrel"); L = .46 * (1, 1.25, 1.5)[T - 1]; r = .055 * (1, .9, .84)[T - 1]
    for s in (1, -1): gun(y0, L, r, T, z, s * .075, brake=.8)
    box((0, y0 - L * .5, z - r * 1.4), (.11, L * .55, .05), ("amber", "armor", "armor2")[T - 1], .012)   # rib under the barrels
    if T == 3: box((0, y0 - L * .5, z + r * 1.25), (.02, L * .5, .012), "glow", .003, segs=1)
    return dict(pre="Shotgun", piv={"Barrel": (0, y0, z)}, muzzle=(0, y0 - L, z), mp="Barrel")


def minigun(T):
    z, y0 = .2, -.38
    shell(T, .56, -.39, .31, .32); mantlet(T, -.39, z, .045)
    n = 1 if T == 1 else 2
    for i in range(n):                                                                   # ammo boxes: 1, then 2
        s = 1 if i == 0 else -1; sz = (.15, .30, .2) if T < 3 else (.17, .34, .23)
        box((s * (.28 + sz[0] / 2), .0, .17), sz, ("amber", "armor", "armor2")[T - 1], .015)
        box((s * (.28 + sz[0] / 2), .0, .17 + sz[2] / 2 + .01), (sz[0] * .8, sz[1] * .8, .02), "dark", .006, segs=1)
        if T == 2: box((s * (.28 + sz[0] + .001), .0, .17), (.005, sz[1] * .7, .05), "hazard", .002, segs=1)
        if T == 3: box((s * (.28 + sz[0] + .003), .0, .2), (.008, sz[1] * .8, .02), "glow", .003, segs=1)
        tube([(s * .30, -.15, .24), (s * .22, -.3, .26), (s * .09, -.38, .24)], .03, "dark", 8)   # feed chute
    L = .6 * (1, 1.2, 1.4)[T - 1]
    if T == 3:      # fixed cooling shroud the barrels spin inside
        lathe((0, y0 - L * .55, z), FWD, [(0, .11), (L * .3, .11), (L * .3 + .01, .1)], "armor2", 20, (False, False))
        lathe((0, y0 - L * .55, z), FWD, [(L * .12, .113), (L * .18, .113)], "glow", 20, (False, False))
    group("Barrels")
    lathe((0, y0, z), FWD, [(-.02, .028), (L, .028)], "barrel", 10)
    for k in range(6):
        a = 2 * math.pi * k / 6; x, zz = .058 * math.cos(a), z + .058 * math.sin(a)
        lathe((x, y0, zz), FWD, [(0, .021), (L - .03, .021), (L - .028, .025), (L, .025)], "barrel", 8)
        lathe((x, y0 - L - .002, zz), FWD, [(0, .013), (.003, .013)], "bore", 8, (False, True))
    for t, w in ((.03, .03), (L * .5, .025 if T == 1 else .04), (L - .1, .03)):
        lathe((0, y0 - t, z), FWD, [(0, .092), (w, .092)], "dark" if T < 3 else "armor2", 16)
    return dict(pre="Minigun", piv={"Barrels": (0, y0, z)}, muzzle=(0, y0 - L - .02, z), mp=None)


def flame(T):
    z, y0 = .2, -.28
    shell(T, .60, -.36, .31, .30, antenna=False); mantlet(T, -.36, z, .05)
    L = (.4, .52, .64)[T - 1]
    lathe((0, y0, z), FWD, [(-.05, .075), (.06, .075), (.08, .052), (L - .1, .052), (L - .085, .085), (L - .02, .085), (L, .07)], "barrel", 18)
    lathe((0, y0 - L - .002, z), FWD, [(0, .045), (.003, .045)], "bore", 12, (False, True))
    if T > 1: lathe((0, y0, z), FWD, [(L * .3, .062), (L * .55, .062)], "dark", 14, (False, False))
    lathe((0, y0 - L + .06, z - .07), FWD, [(0, .018), (.06, .018)], "heat" if T == 3 else "steel", 8)     # pilot light
    xs = ((0,), (-.14, .14), (-.19, 0, .19))[T - 1]; r = (.11, .095, .085)[T - 1]
    for x in xs:                                                                         # valves and hoses stay on the turret
        lathe((x, -.27, .30 + r), FWD, [(0, .018), (.04, .018), (.05, .028)], "steel", 8)
        tube([(x, -.3, .30 + r), (x * .5, -.36, .28), (x * .3, y0 - .02, z + .06)], .016, "dark", 6)
    for s in (1, -1): box((s * .2, .02, .31), (.04, .5, .02), "dark", .005, segs=1)                    # tank cradle
    piv = {}
    for i, x in enumerate(xs):                                                           # fuel capsules: 1, 2, 3, own objects (ejected on reload)
        g = f"Capsule{i + 1}"; group(g); piv[g] = (x, 0, .30 + r)
        lathe((x, .27, .30 + r), FWD, [(0, r * .55), (.04, r * .92), (.07, r), (.47, r), (.5, r * .92), (.54, r * .55)], "fuel", 16, (True, True))
        for t in (.12, .42): lathe((x, .27 - t, .30 + r), FWD, [(0, r + .006), (.025, r + .006)], "dark" if T < 3 else "armor2", 16, (False, False))
        if T == 3: lathe((x, .27 - .27, .30 + r), FWD, [(0, r + .004), (.02, r + .004)], "glow", 16, (False, False))
    return dict(pre="Flame", piv=piv, muzzle=(0, y0 - L, z), mp=None)


def laser(T):
    z, y0 = .19, -.33
    shell(T, .60, -.36, .31, .32); mantlet(T, -.36, z, .045)
    L = (.5, .65, .79)[T - 1]
    lathe((0, y0, z), FWD, [(-.05, .06), (.08, .06), (.1, .035), (L - .08, .035), (L - .07, .05), (L - .01, .05), (L, .04)], "barrel", 16)
    for i in range(2 + T):                                                               # cooling fins
        lathe((0, y0 - .14 - i * (L - .26) / (1 + T), z), FWD, [(0, .068 + .006 * T), (.014, .068 + .006 * T)], "dark" if T < 3 else "armor2", 16)
    lathe((0, y0 - L - .002, z), FWD, [(0, .03), (.004, .03)], "glow", 12, (False, True))         # lens
    if T > 1: lathe((0, y0, z), FWD, [(L * .62, .039), (L * .8, .039)], "glow", 12, (False, False))   # charge coil
    spots = (((-.24, .14),), ((-.24, .14), (.24, .14)), ((-.24, .08), (.24, .08), (0, .27)))[T - 1]
    for x, y in spots:                                                                   # batteries: 1, 2, 3
        lathe((x, y, .16), UP, [(0, .062), (.3, .062), (.32, .05)], "dark" if T == 1 else ARM[T - 1], 14)
        lathe((x, y, .16), UP, [(.1, .064), (.24, .064)], "glow", 14, (False, False))
        lathe((x, y, .48), UP, [(0, .02), (.03, .02)], "steel", 8)
        tube([(x, y, .4), (x * .6, (y - .3) * .5, .36), (0, y0 + .02, z + .05)], .012, "dark", 6)
    return dict(pre="Laser", piv={}, muzzle=(0, y0 - L, z), mp=None)


KINDS = {"Cannon": cannon, "Heavy": heavy, "Shotgun": shotgun, "Minigun": minigun, "Flame": flame, "Laser": laser}

if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]; out, kind, T = a[0], a[1], int(a[2]); quick = "quick" in a
    os.makedirs(out, exist_ok=True); name = f"{kind}Turret_T{T}"
    hk.reset(); group("Hull"); B = KINDS[kind](T); pre = B["pre"]
    o, groups = hk.assemble(SPEC, name); base = os.path.join(out, name)
    if "mask" in a: hk.bake_mask(o, groups, 512, os.path.join(out, name), f"Blender/{name}.blend"); sys.exit()
    paths = None if quick else hk.bake(o, 512, base)
    Rr = hk.split(o, groups, B["piv"], {}, {}); bpy.data.objects.remove(o)
    if not quick:
        m = hk.final_mat(name, paths)
        for q in Rr.values():
            q.data.materials.clear(); q.data.materials.append(m); q.data.polygons.foreach_set("material_index", [0] * len(q.data.polygons))
    for q in Rr.values():
        if "grp" in q.data.attributes: q.data.attributes.remove(q.data.attributes["grp"])
    root = hk.empty(pre + "Turret", (0, 0, 0))
    body = Rr["Hull"]; body.name = body.data.name = pre + "_Body"; hk.parent_to(body, root)
    mover = None
    for g in groups[1:]:
        mover = Rr[g]; mover.name = mover.data.name = pre + "_" + g; hk.parent_to(mover, root)
    hk.empty(pre + "_Muzzle", B["muzzle"], mover if B["mp"] else root)
    bpy.context.view_layer.update()
    ob = list(Rr.values()); cs = [q.matrix_world @ v.co for q in ob for v in q.data.vertices]
    lo = [round(min(p[i] for p in cs), 2) for i in range(3)]; hi = [round(max(p[i] for p in cs), 2) for i in range(3)]
    print("INFO", name, "tris", sum(hk._tris(q.data) for q in ob), "min", lo, "max", hi, flush=True)
    if not quick:
        hk.export(base + ".fbx", root); bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=base + ".blend", compress=True)
    hk.shots(base + ("_q" if quick else "_p") + ".png", (0, -.25, .22), 2.5, ((.75, -1, .55), (.9, .9, .6), (1, 0, .25)), samples=16)
