# Builds the player base as a lander ship and exports it as FBX.
# Front (the door side) is Blender -Y. Units: metres. Ground is z = 0 with the legs deployed.
# Separate objects: Base_Hull, Base_Door (hinged at its bottom edge), Base_Leg_FL/FR/BL/BR (hinged at the hull).
import bpy, sys, os, math

argv = sys.argv[sys.argv.index("--") + 1:]
fbx_path, blend_path = argv[0], argv[1]

bpy.ops.wm.read_factory_settings(use_empty=True)

def mat(name, color, emit=0.0):
    m = bpy.data.materials.new(name)
    m.diffuse_color = color
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = color
        bsdf.inputs["Roughness"].default_value = 0.55
        if emit > 0:
            bsdf.inputs["Emission Color"].default_value = color
            bsdf.inputs["Emission Strength"].default_value = emit
    return m

hull_mat = mat("Base_Hull", (0.78, 0.80, 0.82, 1))
dark_mat = mat("Base_Dark", (0.20, 0.22, 0.25, 1))
amber_mat = mat("Base_Amber", (0.91, 0.71, 0.42, 1))
glass_mat = mat("Base_Glass", (0.50, 0.83, 0.90, 1), emit=0.6)
inside_mat = mat("Base_Inside", (0.07, 0.08, 0.09, 1))

def finish(o, material, bevel=0.0):
    if bevel > 0:
        b = o.modifiers.new("Bevel", "BEVEL"); b.width = bevel; b.segments = 2; b.limit_method = "ANGLE"
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.modifier_apply(modifier="Bevel")
    o.data.materials.append(material)
    return o

def box(name, size, loc, material=hull_mat, bevel=0.03, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object; o.name = name
    o.scale = size
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return finish(o, material, bevel)

def cyl(name, r, depth, loc, material=dark_mat, rot=(0, 0, 0), verts=16, r2=None):
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=depth, location=loc, rotation=rot)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=r2, depth=depth, location=loc, rotation=rot)
    o = bpy.context.active_object; o.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return finish(o, material)

def join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name; o.data.name = name
    return o

def cut(target, cutter):
    m = target.modifiers.new("Cut", "BOOLEAN"); m.operation = "DIFFERENCE"; m.object = cutter; m.solver = "EXACT"
    if hasattr(m, "material_mode"): m.material_mode = "TRANSFER"
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier="Cut")

OCT = math.radians(22.5)        # turns the octagon so its flat sides face the axes
HALF = 2.2                      # flat-to-flat half width of the hull
R = HALF / math.cos(OCT)        # octagon corner radius
FLOOR = 0.3                     # hull bottom above the ground
DOOR_W, DOOR_H, DOOR_BOTTOM = 2.0, 1.5, FLOOR + 0.05

# ---- Hull: skirt, main octagon, sloped roof. The cavity for the vehicle is cut out of skirt and main body.
skirt = cyl("skirt", R * 0.82, 0.3, (0, 0, FLOOR + 0.15), hull_mat, rot=(0, 0, OCT), verts=8, r2=R)
main = cyl("main", R, 1.6, (0, 0, FLOOR + 0.3 + 0.8), hull_mat, rot=(0, 0, OCT), verts=8)

bpy.ops.mesh.primitive_cube_add(size=1, location=(0, -HALF + 1.6, DOOR_BOTTOM + DOOR_H / 2))
cutter = bpy.context.active_object; cutter.name = "cutter"
cutter.scale = (DOOR_W, 4.0, DOOR_H)
bpy.ops.object.transform_apply(scale=True)
cutter.data.materials.append(inside_mat)
cut(skirt, cutter); cut(main, cutter)
bpy.data.objects.remove(cutter)

roof = cyl("roof", R, 0.55, (0, 0, FLOOR + 1.9 + 0.275), hull_mat, rot=(0, 0, OCT), verts=8, r2=R * 0.68)
deck = cyl("deck", R * 0.68, 0.12, (0, 0, FLOOR + 2.45 + 0.06), dark_mat, rot=(0, 0, OCT), verts=8)
bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=0.85, location=(0, 0.3, FLOOR + 2.57))
dome = bpy.context.active_object; dome.name = "dome"
dome.scale = (1, 1, 0.6); bpy.ops.object.transform_apply(scale=True)
finish(dome, glass_mat)
antenna = cyl("antenna", 0.04, 0.9, (1.1, 0.9, FLOOR + 2.95), dark_mat)
tip = cyl("tip", 0.09, 0.09, (1.1, 0.9, FLOOR + 3.42), amber_mat, verts=12)

parts = [skirt, main, roof, deck, dome, antenna, tip]

# Door frame and amber warning blocks either side of the opening.
fy = -HALF - 0.04
parts += [
    box("frameL", (0.18, 0.12, DOOR_H + 0.2), (-DOOR_W / 2 - 0.09, fy, DOOR_BOTTOM + DOOR_H / 2 + 0.05), dark_mat, 0.02),
    box("frameR", (0.18, 0.12, DOOR_H + 0.2), (DOOR_W / 2 + 0.09, fy, DOOR_BOTTOM + DOOR_H / 2 + 0.05), dark_mat, 0.02),
    box("frameT", (DOOR_W + 0.36, 0.12, 0.18), (0, fy, DOOR_BOTTOM + DOOR_H + 0.09), dark_mat, 0.02),
    box("warnL", (0.3, 0.06, 0.9), (-DOOR_W / 2 - 0.42, fy + 0.01, DOOR_BOTTOM + 0.75), amber_mat, 0.01),
    box("warnR", (0.3, 0.06, 0.9), (DOOR_W / 2 + 0.42, fy + 0.01, DOOR_BOTTOM + 0.75), amber_mat, 0.01),
]

# Side and back panels with a window strip, and an amber band near the top of each.
for name, ang in (("L", 180), ("R", 0), ("B", 90)):
    a = math.radians(ang)
    cx, cy = math.cos(a) * (HALF + 0.03), math.sin(a) * (HALF + 0.03)
    rot = (0, 0, a + math.pi / 2)
    parts += [
        box("panel" + name, (1.5, 0.08, 1.0), (cx, cy, FLOOR + 1.05), dark_mat, 0.03, rot),
        box("win" + name, (1.1, 0.1, 0.2), (cx * 1.005, cy * 1.005, FLOOR + 1.25), glass_mat, 0.02, rot),
        box("band" + name, (1.7, 0.06, 0.12), (cx, cy, FLOOR + 1.75), amber_mat, 0.01, rot),
    ]

# Thruster nozzles under the hull.
for sx in (-1, 1):
    for sy in (-1, 1):
        parts.append(cyl("nozzle", 0.32, 0.25, (sx * 1.0, sy * 1.0 + 0.3, FLOOR - 0.05), dark_mat, verts=16, r2=0.22))

hull = join(parts, "Base_Hull")

# ---- Door: a ramp hinged at its bottom edge (origin there). Closed = upright in the opening.
door = box("Base_Door", (DOOR_W + 0.1, 0.12, DOOR_H + 0.05), (0, 0, (DOOR_H + 0.05) / 2), hull_mat, 0.02)
stripes = [box("s%d" % i, (DOOR_W * 0.8, 0.05, 0.08), (0, -0.07, 0.25 + i * 0.3), amber_mat, 0.0) for i in range(4)]
door = join([door] + stripes, "Base_Door")
door.location = (0, -HALF - 0.02, DOOR_BOTTOM)

# ---- Legs: built deployed, in a local frame where X is the hinge axis and the leg reaches out along -Y and down.
HINGE_Z = FLOOR + 0.9
REACH, DROP = 1.1, HINGE_Z            # foot ends at z = 0
L = math.hypot(REACH, DROP)
tilt = -math.atan2(REACH, DROP)        # rotates -Z towards -Y
leg_names = {225: "Base_Leg_FL", 315: "Base_Leg_FR", 135: "Base_Leg_BL", 45: "Base_Leg_BR"}
for phi_deg, name in leg_names.items():
    strut = box("strut", (0.2, 0.2, L), (0, -REACH / 2, -DROP / 2), dark_mat, 0.03, (tilt, 0, 0))
    piston = cyl("piston", 0.07, L * 0.7, (0, -REACH * 0.45, -DROP * 0.35 + 0.15), hull_mat, (tilt * 0.7, 0, 0), 10)
    hinge = cyl("hinge", 0.16, 0.34, (0, 0, 0), amber_mat, (0, math.pi / 2, 0), 12)
    foot = cyl("foot", 0.3, 0.1, (0, -REACH, 0.05 - DROP), dark_mat, verts=16, r2=0.24)
    leg = join([strut, piston, hinge, foot], name)
    phi = math.radians(phi_deg)
    leg.location = (math.cos(phi) * HALF, math.sin(phi) * HALF, HINGE_Z)
    leg.rotation_euler = (0, 0, phi + math.pi / 2)

root = bpy.data.objects.new("LanderBase", None)
bpy.context.collection.objects.link(root)
for o in [hull, door] + [bpy.data.objects[n] for n in leg_names.values()]:
    o.parent = root
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
bpy.ops.object.shade_flat()
bpy.ops.object.select_all(action="DESELECT")

os.makedirs(os.path.dirname(blend_path), exist_ok=True)
os.makedirs(os.path.dirname(fbx_path), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=blend_path)
bpy.ops.export_scene.fbx(filepath=fbx_path, use_selection=False, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                         axis_forward="-Z", axis_up="Y", bake_space_transform=False, object_types={"EMPTY", "MESH"},
                         add_leaf_bones=False)
print("EXPORTED", fbx_path)

# Optional preview render: lander_base.py -- fbx blend preview.png [fold]
if len(argv) > 2:
    if len(argv) > 3:   # show the flight pose: legs folded up, door closed is the default
        for n in leg_names.values():
            bpy.data.objects[n].rotation_euler.rotate_axis("X", math.radians(-100))
    else:               # landed pose: door down as a ramp
        door.rotation_euler = (math.radians(103), 0, 0)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else sc.render.engine
    sc.render.resolution_x, sc.render.resolution_y = 1000, 700
    sc.render.filepath = argv[2]
    bpy.ops.object.camera_add(location=(-8.5, -11.5, 7.5))
    cam = bpy.context.active_object
    d = cam.constraints.new("TRACK_TO"); d.target = root; d.track_axis = "TRACK_NEGATIVE_Z"; d.up_axis = "UP_Y"
    sc.camera = cam
    bpy.ops.object.light_add(type="SUN", rotation=(math.radians(50), 0, math.radians(-30)))
    bpy.context.active_object.data.energy = 4
    bpy.ops.mesh.primitive_plane_add(size=20)
    g = bpy.context.active_object; g.data.materials.append(mat("Ground", (0.7, 0.59, 0.45, 1)))
    w = bpy.data.worlds.new("W"); sc.world = w; w.color = (0.3, 0.35, 0.45)
    bpy.ops.render.render(write_still=True)
    print("RENDERED", argv[2])
