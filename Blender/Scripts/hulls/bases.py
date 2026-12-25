# usage: blender -b --python bases.py -- OUT TIER [quick|mask]
# The player base (lander ship) per tier, on top of hk.py. Metres, front (door) -Y, up Z, ground z = 0, legs deployed.
# T1 = plain light hull, T2 = armour plates, T3 = dark armour + neon cyan (same tier language as hulls and turrets).
# Tier N has N attribute sockets on the roof (Base_Slot_1..N) and a lid for each (Base_Cap_1..N, shown only when the
# slot's attribute sits elsewhere on the hull). Attribute models that plug in are built around the slot centre (attrs.py).
# Kept clear for attributes: diagonal faces z 1.5-2.3 beyond r 2.27 (spike walls), front slope at (0, -1.9) (repair crane).
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
from mathutils import Vector, Matrix
import hk
from hk import box, plate, lathe, tube, bolts, group
from attrs import SPEC, ARM, ROOF, UP

SPEC = dict(SPEC, glass=dict(a=(.13, .17, .21), emit=(.012, .018, .024)), inside=dict(a=(.09, .10, .11), edge=.2, chips=0, dust=.2),
            deck=dict(a=(.24, .26, .29), b=(.30, .32, .35), wear=(.55, .56, .58), edge=.7, dust=.12, dust_h=3))
OCT = math.radians(22.5); HALF = 2.2; C = math.cos(OCT); R = HALF / C; FLOOR = .3; TOP = 1.67      # TOP: apothem of the roof platform
DOOR_W, DOOR_H, DOOR_Z = 2.0, 1.5, FLOOR + .05
SLOT_R = 1.2; SLOTS = [(SLOT_R * math.cos(math.radians(a)), SLOT_R * math.sin(math.radians(a))) for a in (90, -30, 210)]
TOOL = (0, -1.2); SIREN = (-.98, .98); ANT = (.98, .98); HINGE_Z = FLOOR + .9


def octo(z, ap): return [(ap / C * math.cos(OCT + k * math.pi / 4), ap / C * math.sin(OCT + k * math.pi / 4), z) for k in range(8)]


def face(deg):
    """Point on a hull side: P(distance from the axis, along the face, height)."""
    a = math.radians(deg); d = Vector((math.cos(a), math.sin(a), 0)); t = Vector((-d.y, d.x, 0))
    return (lambda r, s, z: tuple(d * r + t * s + Vector((0, 0, z)))), tuple(d)


def slab(P, r0, r1, w, z0, z1, kind, b=.015, s0=0, w1=None):
    plate([P(r, s0 + s, z) for r, ww in ((r0, w), (r1, w1 or w)) for s in (-ww, ww) for z in (z0, z1)], kind, b)


def body(kind):
    """Skirt + octagon with the vehicle bay cut out; the bay's faces become their own dark part."""
    n0 = len(hk.PARTS)
    plate(octo(FLOOR, HALF * .82) + octo(FLOOR + .3, HALF) + octo(FLOOR + 1.9, HALF), kind, .02)
    o = hk.PARTS.pop()[2]; assert len(hk.PARTS) == n0
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, -HALF + 1.6, DOOR_Z + DOOR_H / 2)); c = bpy.context.active_object
    c.scale = (DOOR_W, 4.0, DOOR_H); bpy.ops.object.transform_apply(location=True, scale=True)
    m = o.modifiers.new("Cut", "BOOLEAN"); m.operation = "DIFFERENCE"; m.object = c; m.solver = "EXACT"
    bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier="Cut"); bpy.data.objects.remove(c)
    x1, y1, z0, z1 = DOOR_W / 2, -HALF + 3.6, DOOR_Z, DOOR_Z + DOOR_H; e = 1e-3
    def bay(f):
        return all(abs(v.co.x) < x1 + e and v.co.y < y1 + e and z0 - e < v.co.z < z1 + e for v in f.verts) and \
               (abs(abs(f.normal.x)) > .9 or f.normal.y < -.9 and f.calc_center_median().y > 0 or abs(f.normal.z) > .9)
    for k, want in ((kind, False), ("inside", True)):
        bm = bmesh.new(); bm.from_mesh(o.data); bm.normal_update()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if bay(f) != want], context="FACES")
        me = bpy.data.meshes.new(k); bm.to_mesh(me); bm.free()
        q = bpy.data.objects.new(k, me); bpy.context.collection.objects.link(q); hk.PARTS.append(("Hull", k, q))
    bpy.data.objects.remove(o)


def socket(x, y, T):
    """Open attribute socket: raised ring, sunk floor with plug pins, clamps around it."""
    z = ROOF
    lathe((x, y, z), UP, [(0, .46), (.055, .455), (.075, .43), (.075, .375), (.015, .365)], "steel" if T < 3 else "armor2", 24, (False, False))
    lathe((x, y, z + .004), UP, [(0, .37), (.012, .366)], "inside", 24, (False, True))
    lathe((x, y, z + .012), UP, [(0, .27), (.02, .265), (.02, .23), (0, .225)], "lamp" if T < 3 else "glow", 24, (False, False))
    lathe((x, y, z + .012), UP, [(0, .12), (.035, .11)], "steel", 12, (False, True))
    for k in range(6):
        a = k * math.pi / 3; lathe((x + .175 * math.cos(a), y + .175 * math.sin(a), z + .012), UP, [(0, .025), (.045, .02)], "amber" if T < 3 else "steel", 6, (False, True))
    for k in range(4):
        a = math.radians(45 + 90 * k); box((x + .43 * math.cos(a), y + .43 * math.sin(a), z + .06), (.13, .12, .09), "hazard" if T < 3 else "dark", .012, rot=(0, 0, 45 + 90 * k))


def cap(T):
    """Lid over an unused socket, built around the slot centre."""
    group("Cap")
    lathe((0, 0, ROOF), UP, [(.02, .36), (.09, .36), (.11, .335)], ARM[T - 1] if T > 1 else "hullw", 24, (False, True))
    box((0, 0, ROOF + .12), (.5, .1, .03), "hazard", .008); box((0, 0, ROOF + .145), (.2, .035, .03), "dark", .008)
    bolts([(.28 * math.cos(a), .28 * math.sin(a), ROOF + .108) for a in (math.radians(45 + 90 * k) for k in range(4))], UP, .022, .014)
    if T == 3: lathe((0, 0, ROOF + .106), UP, [(0, .325), (.008, .32), (.008, .305), (0, .30)], "glow", 24, (False, False))


def leg(T):
    """One leg in its own frame: hinge at the origin, reaches out along -Y and down to the ground."""
    group("Leg"); D = HINGE_Z; out = 1.1; w = (.2, .24, .27)[T - 1]; L = math.hypot(out, D); tilt = -math.degrees(math.atan2(out, D))
    A = "hullw" if T == 1 else ARM[T - 1]
    box((0, -out / 2, -D / 2), (w, w, L), "dark", .025, rot=(tilt, 0, 0))
    tube([(0, -.05, .1), (0, -out * .72, -D * .55)], .065, "steel", 10)
    lathe((-w * .5 - .09, 0, 0), (1, 0, 0), [(0, .15), (.02, .17), (w + .16, .17), (w + .18, .15)], "amber" if T < 3 else "dark", 16)
    lathe((0, -out, -D), UP, [(0, .3), (.05, .31), (.1, .25), (.16, .12)], "dark", 16, (True, True))
    if T > 1:
        box((0, -out * .62 - .06, -D * .5), (w + .1, .07, L * .48), A, .02, rot=(tilt, 0, 0))                    # shin guard
        for k in range(4): a = math.radians(45 + 90 * k); box((.24 * math.cos(a), -out + .24 * math.sin(a), -D + .05), (.16, .12, .08), "steel", .015, rot=(0, 0, 45 + 90 * k))
    if T == 3: box((0, -out * .62 - .1, -D * .5), (.05, .02, L * .38), "glow", 0, rot=(tilt, 0, 0))


def door(T):
    group("Door"); y = -HALF - .02; z = DOOR_Z; A = "hullw" if T == 1 else ARM[T - 1]; H = DOOR_H + .05
    box((0, y, z + H / 2), (DOOR_W + .1, .12, H), A, .02)
    for i in range(4 if T < 3 else 3):
        zz = z + .25 + i * (.3 if T < 3 else .42)
        if T < 3: box((0, y - .07, zz), (DOOR_W * .8, .04, .07), "hazard" if T == 2 else "amber", .008)
        else: box((0, y - .065, zz), (DOOR_W * .8, .03, .035), "glow", .004)
    if T > 1:
        for s in (1, -1): box((s * .78, y - .075, z + H / 2), (.3, .06, H * .86), "dark" if T == 3 else "armor", .02)
        bolts([(s * .78 + q * .1, y - .105, z + zz) for s in (1, -1) for q in (1, -1) for zz in (.2, H - .2)], (0, -1, 0), .022, .016)
    for s in (1, -1): lathe((s * .8, y, z), (s, 0, 0), [(-.12, .06), (.12, .06)], "steel", 10)


def tool(T):
    """Repair emitter in the front hatch, built raised; the game lowers it into the roof."""
    x, y = TOOL; group("Tool")
    lathe((x, y, ROOF - .06), UP, [(0, .09), (.3, .075)], "steel", 12, (False, True))
    box((x, y, ROOF + .32), (.2, .26, .16), "hullw" if T == 1 else ARM[T - 1], .02)
    lathe((x, y - .12, ROOF + .32), (0, -1, 0), [(0, .065), (.08, .06), (.1, .045)], "dark", 12, (False, True))
    lathe((x, y - .222, ROOF + .32), (0, -1, 0), [(0, .035), (.015, .03)], "heal", 10, (False, True))
    lathe((x, y, ROOF + .4), UP, [(0, .13), (.02, .13), (.03, .11)], "dark", 14, (True, True))


def siren(T):
    x, y = SIREN; group("Siren"); z = ROOF + (.36, .44, .5)[T - 1]
    lathe((x, y, z), UP, [(0, .1), (.13, .095), (.17, .06), (.185, .02)], "lamp", 14, (True, True))
    for s in (1, -1): box((x + s * .1, y, z + .07), (.03, .07, .15), "dark", .006)          # shades, so the turning shows


def hull(T):
    A = "hullw" if T == 1 else ARM[T - 1]; B = "hullw" if T < 3 else "armor2"; group("Hull")
    body(B)
    plate(octo(FLOOR + 1.9, HALF) + octo(FLOOR + 2.45, TOP), B, .02)
    plate(octo(FLOOR + 2.45, TOP - .02) + octo(ROOF, TOP - .02), "deck", .015)
    # platform rim
    for k in range(8):
        P, d = face(45 * k); w = TOP * math.tan(OCT)
        plate([P(r, s * (r / TOP) * w, z) for r, z in ((TOP - .06, ROOF - .02), (TOP + .02, ROOF - .02), (TOP - .06, ROOF + .035), (TOP, ROOF + .035)) for s in (-1, 1)], "dark" if T < 3 else "armor2", .008)
        if T == 3: slab(P, TOP, TOP + .03, w * .8, ROOF - .03, ROOF, "glow", 0)
    # cockpit dome
    dr = .62; lathe((0, 0, ROOF - .01), UP, [(0, dr + .09), (.05, dr + .08), (.07, dr)], "dark", 24, (False, False))
    lathe((0, 0, ROOF), UP, [(.05, dr)] + [(.05 + .36 * math.sin(a), dr * math.cos(a)) for a in (math.radians(q) for q in (15, 32, 50, 68, 82))], "glass", 24, (False, True))
    for k in range((2, 3, 4)[T - 1]):
        a = math.pi * k / (2, 3, 4)[T - 1] + .3
        tube([(math.cos(a) * math.cos(q) * (dr + .01), math.sin(a) * math.cos(q) * (dr + .01), ROOF + .055 + .365 * math.sin(q)) for q in (math.radians(v) for v in range(0, 181, 20))], .016 + .004 * T, "dark" if T > 1 else "steel", 5)
    for x, y in SLOTS[:T]: socket(x, y, T)
    # hatch of the repair tool
    lathe((*TOOL, ROOF), UP, [(0, .24), (.03, .235), (.03, .17), (.006, .165)], "hazard" if T < 3 else "dark", 20, (False, False)); lathe((*TOOL, ROOF), UP, [(0, .17), (.006, .168)], "inside", 20, (False, True))
    # siren post and antennas
    zs = (.36, .44, .5)[T - 1]; lathe((*SIREN, ROOF), UP, [(0, .13), (.04, .13), (.05, .06), (zs - .02, .055), (zs - .02, .11), (zs, .11)], "dark", 12, (False, True))
    for i in range(T):
        ax, ay = ANT[0] - .16 * i, ANT[1] + .1 * (i % 2); h = (.9, .65, .5)[i]
        lathe((ax, ay, ROOF), UP, [(0, .08), (.05, .07), (.06, .025), (h, .014)], "steel" if T < 3 else "dark", 8, (False, True)); lathe((ax, ay, ROOF + h), UP, [(0, .04), (.06, .03)], "amber" if T < 3 else "glow", 8, (True, True))
    # vents on the roof slope
    for deg in (0, 180, 90):
        P, d = face(deg)
        for i in range(3):
            r = 2.09 - .13 * i; z = FLOOR + 1.9 + (HALF - r) / (HALF - TOP) * .55
            plate([P(r + a, s, z + b) for a, b in ((-.035, .0), (.035, -.02), (-.035, .06), (.035, .04)) for s in (-.42, .42)], "dark", .006)
    # sides: panel, window strip, band
    for deg in (180, 0, 90):
        P, d = face(deg)
        slab(P, 2.15, 2.25, .78, .82, 1.88, "dark", .02); slab(P, 2.2, 2.275, .56, 1.42, 1.66, "glass", .01)
        slab(P, 2.2, 2.265, .84, 1.98, 2.1, "amber" if T < 3 else "glow", .008)
        if T == 1:
            for s in (-.4, 0, .4): slab(P, 2.2, 2.28, .15, .92, 1.28, "steel", .015, s)
        else:
            t = (.12, .17)[T - 2]
            for s in (-1, 1): slab(P, 2.2, 2.25 + t, .2, .72, 1.92, A, .03, s * .68)                              # side pillars
            slab(P, 2.2, 2.22 + t, .44, .72, 1.3, A, .03); slab(P, 2.2, 2.24 + t, .5, 1.72, 1.9, A, .02)               # lower plate, brow over the window
            bolts([P(2.25 + t, s * .68 + q, z) for s in (-1, 1) for q in (-.12, .12) for z in (.8, 1.84)], d, .022, .016)
            if T == 3:
                slab(P, 2.3, 2.235 + t, .36, .98, 1.02, "glow", 0)
                for s in (-1, 1): slab(P, 2.3, 2.265 + t, .02, .86, 1.78, "glow", 0, s * .68)
    # diagonal faces: flat plates only, the spike walls sit over them
    for deg in (45, 135, 225, 315):
        P, d = face(deg)
        slab(P, 2.15, 2.262, .72, 1.5, 2.12, A, .02)
        if T > 1: slab(P, 2.15, 2.255, .3, .66, .98, "dark", .02)
        bolts([P(2.262, s, z) for s in (-.62, .62) for z in (1.58, 2.04)], d, .02, .008)
        if T > 1:                                                                                             # armoured eaves between the sides
            plate([P(r, s, z) for r, z, w in ((2.18, 2.19, .8), (1.84, 2.54, .62)) for s in (-w, w) for z in (z, z + .08)], A, .015)
        for s in (-1, 1): box(P(2.2, s * .2, HINGE_Z), (.24, .07, .36), "dark", .015, rot=(0, 0, deg))              # leg hinge brackets
    # door frame
    fy = -HALF - .05; fw = (.18, .24, .28)[T - 1]
    for s in (1, -1):
        box((s * (DOOR_W / 2 + fw / 2), fy, DOOR_Z + DOOR_H / 2 + .05), (fw, .14, DOOR_H + .2), "dark" if T < 3 else "armor2", .02)
        if T < 3: box((s * (DOOR_W / 2 + fw / 2), fy - .075, DOOR_Z + .75), (fw * .6, .02, .9), "hazard", .004)
        else: box((s * (DOOR_W / 2 + fw / 2), fy - .075, DOOR_Z + .75), (.04, .02, 1.2), "glow", 0)
    box((0, fy - .01, DOOR_Z + DOOR_H + .1), (DOOR_W + fw * 2 + .06, .17, .2), "dark" if T < 3 else "armor2", .02)
    for s in (1, -1): box((s * .6, fy - .09, DOOR_Z + DOOR_H + .1), (.22, .06, .07), "lamp" if T < 3 else "glow", .01)   # door lamps
    if T > 1: plate([(s * x, y, z) for s in (1, -1) for x, y, z in ((1.0, -2.2, 2.08), (.9, -2.42, 2.06), (1.0, -2.2, 2.2), (.9, -2.42, 2.12))], A, .015)   # canopy
    # thrusters
    for sx in (-1, 1):
        for sy in (-.7, 1.3): lathe((sx, sy, FLOOR + .02), (0, 0, -1), [(0, .2), (.06, .2), (.08, .24), (.2, .33), (.2, .29), (.06, .17)], "dark", 16, (False, True))


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]; out, T = a[0], int(a[1]); quick = "quick" in a; name = f"LanderBase_T{T}"
    os.makedirs(out, exist_ok=True); base = os.path.join(out, name)
    hk.reset(); hull(T); door(T); leg(T); cap(T); tool(T); siren(T)
    o, groups = hk.assemble(SPEC, name)
    if "mask" in a: hk.bake_mask(o, groups, 1024, os.path.join(out, name), f"Blender/{name}.blend"); sys.exit()
    if "colour" in a: hk.bake(o, 1024, os.path.join(out, name), 1, (groups, f"Blender/{name}.blend")); sys.exit()
    paths = None if quick else hk.bake(o, 1024, base, 1)
    D = (0, -HALF - .02, DOOR_Z); P0 = (0, 0, 0); cp = lambda i: (*SLOTS[i], ROOF)
    legs = {"Leg_FL": 225, "Leg_FR": 315, "Leg_BL": 135, "Leg_BR": 45}
    lp = {n: (math.cos(math.radians(p)) * HALF, math.sin(math.radians(p)) * HALF, HINGE_Z) for n, p in legs.items()}
    # The lid is built at (0, 0, ROOF): its origin goes to the socket floor level.
    R_ = hk.split(o, groups, {"Door": D, "Cap": (0, 0, ROOF), "Tool": (*TOOL, ROOF), "Siren": (*SIREN, ROOF)}, {}, {}); bpy.data.objects.remove(o)
    if not quick:
        m = hk.final_mat(name, paths)
        for q in R_.values():
            q.data.materials.clear(); q.data.materials.append(m); q.data.polygons.foreach_set("material_index", [0] * len(q.data.polygons))
    for q in R_.values():
        if "grp" in q.data.attributes: q.data.attributes.remove(q.data.attributes["grp"])
    for new, src in [(n, "Leg") for n in legs] + [(f"Cap_{i + 1}", "Cap") for i in range(T)]:      # shared meshes
        q = bpy.data.objects.new(new, R_[src].data); bpy.context.collection.objects.link(q); R_[new] = q
        if src == "Leg": q.location = lp[new]; q.rotation_euler = (0, 0, math.radians(legs[new] + 90))
        else: q.location = cp(int(new[-1]) - 1)
    for s in ("Leg", "Cap"): bpy.data.objects.remove(R_.pop(s))
    root = hk.empty(name, P0)
    for g, q in R_.items(): q.name = "Base_" + g; hk.parent_to(q, root)
    for i in range(T): hk.empty(f"Base_Slot_{i + 1}", cp(i), root)
    hk.empty("Base_Tool_Muzzle", (TOOL[0], TOOL[1] - .24, ROOF + .32), R_["Tool"])
    bpy.context.view_layer.update()
    print("INFO", name, "tris", sum(hk._tris(q.data) for q in R_.values()), "objects", len(R_), flush=True)
    if not quick:
        hk.export(base + ".fbx", root); bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=base + ".blend", compress=True)
    R_["Cap_1"].hide_render = True; R_["Door"].rotation_euler.x = 0
    hk.shots(base + ("_q" if quick else "_p") + ".png", (0, 0, 1.5), 9.5, ((.8, -1, .7), (-.9, .9, .6), (.02, -.35, 1)), res=(760, 600), samples=12)
