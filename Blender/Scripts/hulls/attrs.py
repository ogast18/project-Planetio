# usage: blender -b --python attrs.py -- OUT SpikeWall|RegenReactor|RepairBay|RepairBeacon|SalvageScanner TIER [quick|mask]
# Base attribute kit on top of hk.py. Lander base space: metres, front -Y (door), up Z, ground z = 0.
# Hull: octagon, apothem 2.2 (diagonal plates 2.26), walls to z 2.2, roof slope to a flat platform (apothem 1.67, z 2.87), dome r .62.
# Roof attributes plug into the sockets of bases.py; SpikeWall and RepairBay have their own place on the hull.
# T1 = plain kit, T2 = armoured / bigger, T3 = heaviest with neon cyan (same tier language as hulls and turrets).
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from mathutils import Vector
import hk
from hk import box, plate, lathe, tube, bolts, group

UP = (0, 0, 1)
ROOF = 2.87
SPEC = {
    "hullw": dict(a=(.86, .87, .88), b=(.78, .79, .81), dust=.15, dust_h=2.5, grain=7),
    "armor": dict(a=(.58, .62, .64), b=(.47, .51, .54), dust=.15, dust_h=2.5, grain=7),
    "armor2": dict(a=(.24, .27, .32), b=(.31, .34, .39), dust=.15, dust_h=2.5, grain=7),
    "dark": dict(a=(.15, .16, .18), b=(.21, .22, .25), wear=(.55, .56, .58), edge=.7, dust=.15, dust_h=2.5),
    "steel": dict(a=(.60, .62, .65), b=(.44, .46, .49), wear=(.85, .85, .86), dust=.1, dust_h=2.5, rough=.4),
    "amber": dict(a=(.96, .62, .10), b=(.84, .50, .06), dust=.12, dust_h=2.5),
    "hazard": dict(a=(.95, .68, .08), b=(.85, .58, .06), hazard=((.10, .10, .11), 9.0), dust=.1, dust_h=2.5),
    "glow": dict(a=(.25, .9, 1), emit=(.2, .85, 1)),
    "heal": dict(a=(.35, 1, .45), emit=(.25, 1, .4)),
    "lamp": dict(a=(1, .72, .2), emit=(1, .62, .12)),
    "barrel": dict(a=(.20, .21, .24), b=(.27, .28, .31), wear=(.62, .63, .66), edge=.9, dust=.1, dust_h=2.5, rough=.35),
    "bore": dict(a=(.03, .03, .035), edge=0, chips=0, scratch=0, dust=0),
}
ARM = ("armor", "armor", "armor2")


def plug(T, h=.09, r=.345):
    """Connector that fills the base's roof socket (bases.py): every roof attribute has the same one."""
    lathe((0, 0, ROOF), UP, [(.02, r), (h, r), (h + .015, r - .025)], "dark", 20, (False, True))
    lathe((0, 0, ROOF), UP, [(h - .012, r + .004), (h + .004, r - .004)], "amber" if T < 3 else "glow", 20, (False, False))
    if T > 1: bolts([(r * .88 * math.cos(k * math.pi / 3), r * .88 * math.sin(k * math.pi / 3), ROOF + h + .01) for k in range(6)], UP, .014, .012)


# ------------------------------------------------------------------ attributes
def spike_wall(T, faces=(45, 135, 225, 315)):
    """Spiked armour plates on the 4 diagonal hull faces, above the legs."""
    w = (.55, .62, .66)[T - 1]; z0, z1 = (1.62, 1.55, 1.52)[T - 1], 2.24; th = (.06, .09, .11)[T - 1]
    n = (3, 4, 5)[T - 1]; L = (.34, .42, .52)[T - 1]; rr = (.065, .075, .085)[T - 1]
    for deg in faces:
        a = math.radians(deg); d = Vector((math.cos(a), math.sin(a), 0)); t = Vector((-d.y, d.x, 0)); r0 = 2.27
        P = lambda rad, s, z: tuple(d * rad + t * s + Vector((0, 0, z)))
        plate([P(rad, s, z) for rad in (r0, r0 + th) for s in (-w, w) for z in (z0, z1)], ARM[T - 1], .02)
        if T > 1:                                                                            # top lip, bent back over the eave
            plate([P(rad, s, z) for rad, z in ((r0 + th, z1), (r0 - .05, z1 + .09), (r0 + th, z1 - .05), (r0 - .05, z1 + .04)) for s in (-w * .92, w * .92)], "dark", .012)
        for i in range(n):
            s = (i - (n - 1) / 2) * (2 * w - .22) / max(1, n - 1); zc = (z0 + z1) / 2 + (.08 if i % 2 else -.04) * (T > 1)
            c = P(r0 + th, s, zc)
            lathe(c, tuple(d), [(0, rr * 1.35), (.03, rr * 1.35), (.03, rr), (L, .006)], "steel", 8, (False, True))
            if T == 3: lathe(c, tuple(d), [(L * .62, rr * .42), (L * .86, rr * .16)], "glow", 8, (False, False))
        bolts([P(r0 + th, s, z) for s in (-w + .06, w - .06) for z in (z0 + .06, z1 - .06)], tuple(d), .018, .014)
        if T == 3:                                                                           # cyan strip along the bottom edge
            plate([P(rad, s, z) for rad in (r0 + th, r0 + th + .012) for s in (-w + .04, w - .04) for z in (z0 + .03, z0 + .065)], "glow", 0)
    return {}


def regen_reactor(T):
    """Small reactor with a green heal glow."""
    x = y = 0; r = (.24, .28, .31)[T - 1]; h = (.5, .6, .7)[T - 1]
    plug(T)
    z = ROOF + .1
    lathe((x, y, z), UP, [(0, r), (h * .18, r), (h * .2, r * .92), (h * .8, r * .92), (h * .82, r), (h, r), (h + .03, r * .7)], "hullw" if T == 1 else ARM[T - 1], 18, (False, True))
    for k in range((2, 3, 3)[T - 1]):                                                     # heal window bands
        zz = z + h * (.3 + .17 * k)
        lathe((x, y, zz), UP, [(0, r * .95), (h * .08, r * .95)], "heal", 18, (False, False))
    lathe((x, y, z + h + .03), UP, [(0, r * .45), (.08, r * .4), (.1, r * .25)], "dark", 12, (False, True))   # vent cap
    if T > 1:                                                                            # coolant pipes down to the platform
        for s in (1, -1):
            a = math.radians(-42 + 90 * s); dx, dy = math.cos(a) * (r + .05), math.sin(a) * (r + .05)
            tube([(x + dx, y + dy, z + h * .75), (x + dx * 1.2, y + dy * 1.2, z + h * .55), (x + dx * .95, y + dy * .95, z + .01)], .022, "dark", 6)
        for k in range(4):                                                               # armour fins
            a = math.radians(45 + 90 * k)
            box((x + math.cos(a) * r, y + math.sin(a) * r, z + h * .5), (.05, .05, h * .78), "dark", .01, rot=(0, 0, 45 + 90 * k))
    if T == 3:
        for zz in (z + .02, z + h + .01): lathe((x, y, zz), UP, [(0, r + .012), (.022, r + .012)], "glow", 18, (False, False))
        lathe((x, y, z + h + .13), UP, [(0, .04), (.06, .04), (.07, .02)], "heal", 8, (False, True))
    return {}


def repair_bay(T):
    """Repair crane on the front roof slope, reaching out over the door."""
    y0 = -1.9; zb = 2.4; reach = (.75, .95, 1.1)[T - 1]; top = (3.15, 3.3, 3.42)[T - 1]
    lathe((0, y0, zb), UP, [(0, .2), (.1, .2), (.12, .16), (top - zb - .12, .13), (top - zb, .15)], "hullw" if T == 1 else ARM[T - 1], 16, (False, True))
    group("Boom")                                                                          # everything that slews, pivot on the column
    lathe((0, y0, top), UP, [(0, .17), (.05, .17)], "dark", 16, (True, True))           # slewing ring
    tip = Vector((0, y0 - reach, top - .05))
    box(((0 + tip.x) / 2, (y0 + tip.y) / 2, top + .08), (.13, reach + .2, .12), "hazard", .015)   # boom
    if T > 1: box((0, y0 + .18, top + .1), (.18, .2, .16), "dark", .015)                     # counterweight
    hang = (.4, .5, .55)[T - 1]
    tube([(0, tip.y, top + .03), (0, tip.y, top - hang + .1)], .012, "dark", 6)              # cable
    lathe((0, tip.y, top - hang), UP, [(0, .045), (.1, .07), (.14, .07), (.16, .04)], "dark", 10)   # tool head
    for s in (1, -1):                                                                       # clamp fingers
        tube([(s * .05, tip.y, top - hang + .02), (s * .08, tip.y, top - hang - .08), (s * .04, tip.y, top - hang - .15)], .015, "steel", 6)
    if T > 1:                                                                               # hydraulic ram
        tube([(0, y0 - .1, top - .35), (0, y0 - reach * .45, top + .02)], .03, "steel", 8)
    if T == 3:
        lathe((0, tip.y, top - hang - .03), UP, [(0, .025), (-.06, .012)], "glow", 8, (False, True))   # welder tip
        box((0, (y0 + tip.y) / 2, top + .145), (.06, reach * .8, .012), "glow", 0)
    group("Hull")
    return dict(piv={"Boom": (0, y0, top)}, muzzle=(0, tip.y, top - hang - .1), on="Boom")


def repair_beacon(T):
    """Repair beacon mast: longer range."""
    x = y = 0; h = (.85, 1.1, 1.3)[T - 1]
    plug(T)
    z = ROOF + .1
    lathe((x, y, z), UP, [(0, .07), (h * .5, .055), (h, .045)], "steel" if T == 1 else ARM[T - 1], 10, (False, True))
    if T > 1:                                                                               # guy struts
        for k in range(3):
            a = math.radians(90 + 120 * k); tube([(x + math.cos(a) * .15, y + math.sin(a) * .15, z + .02), (x, y, z + h * .55)], .012, "dark", 6)
    lamps = (1, 2, 3)[T - 1]
    for i in range(lamps):
        zz = z + h - i * .22
        lathe((x, y, zz - .04), UP, [(0, .075), (.03, .075)], "dark", 12)
        lathe((x, y, zz - .01), UP, [(0, .065), (.09, .06), (.11, .03)], "lamp" if T < 3 or i else "glow", 12, (False, True))
    if T == 3:
        for i in range(2): lathe((x, y, z + h * (.35 + .18 * i)), UP, [(0, .09), (.018, .09)], "glow", 14)
        lathe((x, y, z + h * .2), UP, [(0, .06), (.03, .11), (.05, .06)], "dark", 14)
    return {}


def salvage_scanner(T):
    """Salvage scanner dish: enemies drop loot more often."""
    x = y = 0; R = (.34, .42, .5)[T - 1]; post = (.34, .4, .46)[T - 1]
    plug(T)
    z = ROOF + .1
    lathe((x, y, z), UP, [(0, .075), (post, .06)], "dark", 10, (False, True))
    c = Vector((x, y, z + post + .04)); n = Vector((-.55, -.35, .76)).normalized()          # dish faces out and up
    group("Dish")                                                                          # turns, pivot on the post
    # closed shell (back face out, then the hollow front back in) so it renders from both sides with back-face culling
    lathe(tuple(c), tuple(n), [(-.03, .05), (0, R * .35), (.06, R * .75), (.1, R), (.112, R * .97), (.075, R * .72), (.016, R * .3), (.004, .04)], "hullw" if T == 1 else ARM[T - 1], 20, (True, True))
    feed = c + n * (R * 1.05)
    for k in range(3):
        a = 2 * math.pi * k / 3; u = n.cross(Vector((0, 0, 1))).normalized(); v = n.cross(u)
        tube([tuple(c + n * .09 + (u * math.cos(a) + v * math.sin(a)) * R * .9), tuple(feed)], .008, "steel", 5)
    lathe(tuple(feed), tuple(n), [(-.03, .025), (.02, .02)], "glow" if T == 3 else "amber", 8)
    group("Hull")
    if T > 1:                                                                               # sensor box on the post
        box((x + .06, y + .06, z + .12), (.12, .1, .14), ARM[T - 1], .012)
    if T == 3:
        lathe(tuple(c), tuple(n), [(.1, R + .012), (.1, R + .002), (.11, R + .002)], "glow", 20, (False, False))
        lathe((x, y, z + post * .5), UP, [(0, .058), (.025, .058)], "glow", 10, (False, False))
    return dict(piv={"Dish": (x, y, z + post)})


def base_turret(T):
    """Defence gun, tall enough to shoot over the cockpit dome: a fixed pedestal and a head that turns (group Head, pivot on the axis)."""
    from turrets import gun
    x = y = 0.0; pr = (.2, .23, .26)[T - 1]; top = 3.3; h = top - ROOF - .1
    plug(T)
    lathe((x, y, ROOF + .1), UP, [(0, pr + .05), (.05, pr + .05), (.08, pr), (h - .04, pr * .85), (h, pr * .95)], "hullw" if T == 1 else ARM[T - 1], 18, (False, True))
    if T > 1: bolts([(pr * 1.05 * math.cos(a), y + pr * 1.05 * math.sin(a), ROOF + .16) for a in (k * math.pi / 3 for k in range(6))], UP, .016, .012)
    if T == 3: lathe((x, y, top - .1), UP, [(0, pr * .87), (.025, pr * .87)], "glow", 18, (False, False))
    group("Head")
    zc = top + (.11, .12, .13)[T - 1]; w = (.40, .48, .54)[T - 1]
    lathe((x, y, top), UP, [(0, pr * .9), (.03, pr * .9)], "dark", 18, (True, True))                        # turret ring
    box((x, y + .03, zc), (w, .46, (.2, .22, .24)[T - 1]), "hullw" if T == 1 else ARM[T - 1], .03, top=(.86, .82), shift=(0, .03))
    L = (.55, .66, .76)[T - 1]; r = (.034, .03, .028)[T - 1]; y0 = y - .2
    xs = (0,) if T == 1 else (-.085, .085)
    for bx in xs: gun(y0, L, r, T, zc, bx)
    box((x, y0 - .02, zc), (w * (.55 if T == 1 else .8), .08, .16), "dark", .015)                          # mantlet
    if T > 1:
        for s_ in (1, -1): box((s_ * (w / 2 + .02), y + .02, zc), (.04, .38, .16), "dark", .012)            # cheek armour
        box((x + w * .3, y + .2, zc + .14), (.09, .1, .08), "dark", .01)                                  # sensor
    if T == 3:
        box((x, y + .03 - .23, zc + .07), (w * .7, .012, .018), "glow", .003, segs=1)
        lathe((x + w * .3, y + .2 - .051, zc + .14), (0, -1, 0), [(0, .025), (.005, .025)], "glow", 10, (False, True))
    group("Hull")
    return dict(piv={"Head": (x, y, top)}, muzzle=(x, y0 - L, zc), on="Head")


KINDS = {"BaseTurret": base_turret, "SpikeWall": spike_wall, "SpikeWallIcon": lambda T: spike_wall(T, (45,)), "RegenReactor": regen_reactor, "RepairBay": repair_bay, "RepairBeacon": repair_beacon,
         "SalvageScanner": salvage_scanner}
ROOFTOP = ("RegenReactor", "RepairBeacon", "SalvageScanner", "BaseTurret")      # plug into a socket: origin = the socket centre at roof level
LANDER = "D:/gitlab_projects/PP/project-Planetio/Blender/LanderBase_T3.blend"

if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]; out, kind, T = a[0], a[1], int(a[2]); quick = "quick" in a
    os.makedirs(out, exist_ok=True); name = f"{kind}_T{T}"
    hk.reset(); group("Hull"); B = KINDS[kind](T) or {}
    o, groups = hk.assemble(SPEC, name); base = os.path.join(out, name)
    if "mask" in a: hk.bake_mask(o, groups, 256, os.path.join(out, name), f"Blender/{name}.blend"); sys.exit()
    paths = None if quick else hk.bake(o, 256, base)
    R = hk.split(o, groups, B.get("piv", {}), {}, {}); bpy.data.objects.remove(o)
    if not quick:
        m = hk.final_mat(name, paths)
        for q in R.values():
            q.data.materials.clear(); q.data.materials.append(m); q.data.polygons.foreach_set("material_index", [0] * len(q.data.polygons))
    for q in R.values():
        if "grp" in q.data.attributes: q.data.attributes.remove(q.data.attributes["grp"])
    dz = ROOF if kind in ROOFTOP else 0                                                    # built (and painted) at roof height, exported from the socket
    for q in R.values(): q.location.z -= dz
    root = hk.empty(name, (0, 0, 0))
    for g, q in R.items():
        q.name = q.data.name = name + ("_Mesh" if g == "Hull" else "_" + g); hk.parent_to(q, root)
    if "muzzle" in B: hk.empty(name + "_Muzzle", Vector(B["muzzle"]) - Vector((0, 0, dz)), R[B["on"]])
    bpy.context.view_layer.update()
    cs = [q.matrix_world @ v.co for q in R.values() for v in q.data.vertices]
    print("INFO", name, "tris", sum(hk._tris(q.data) for q in R.values()), "min", [round(min(p[i] for p in cs), 2) for i in range(3)], "max", [round(max(p[i] for p in cs), 2) for i in range(3)], flush=True)
    if not quick:
        hk.export(base + ".fbx", root); bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=base + ".blend", compress=True)
    if dz: root.location = (0, 1.2, dz)                                                    # preview in slot 1
    with bpy.data.libraries.load(LANDER) as (src, dst): dst.objects = [n for n in src.objects]   # context only, after export
    for ob in dst.objects:
        if ob: bpy.context.collection.objects.link(ob)
    hk.shots(base + ("_q" if quick else "_p") + ".png", (0, 0, 2.2), 8.5, ((.8, -1, .7), (-.9, .9, .6), (.02, -.3, 1)), res=(560, 460), samples=12)
