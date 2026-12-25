# The two bullet models: the vehicle's shell and the Thrower's acid glob.
# Same axes as the hull kit (front is -Y, z up) and the same FBX settings, so Unity needs "Bake Axis Conversion".
# blender -b --factory-startup --python-exit-code 1 -P bullets.py -- <out folder>
import bpy, bmesh, math, os, sys
from mathutils import Vector, noise

OUT = sys.argv[sys.argv.index("--") + 1]


def lathe(name, rings, segs, mats, lump=0.0):
    """rings: [(y, radius)] from nose to tail, a point at each radius 0 end. mats: [(name, colour)];
    a ring's optional third number is the material slot of the faces that start at it."""
    bm = bmesh.new()
    loops = []
    for ring in rings:
        y, r = ring[0], ring[1]
        if r == 0:
            loops.append([bm.verts.new((0, y, 0))])
            continue
        loops.append([bm.verts.new((r * math.cos(a), y, r * math.sin(a)))
                      for a in (i * 2 * math.pi / segs for i in range(segs))])
    for k in range(len(loops) - 1):
        a, b = loops[k], loops[k + 1]
        slot = rings[k][2] if len(rings[k]) > 2 else 0
        for i in range(segs):
            j = (i + 1) % segs
            if len(a) == 1: f = bm.faces.new((a[0], b[j], b[i]))
            elif len(b) == 1: f = bm.faces.new((a[i], a[j], b[0]))
            else: f = bm.faces.new((a[i], a[j], b[j], b[i]))
            f.material_index = slot
    if len(loops[-1]) > 1:   # flat tail cap
        f = bm.faces.new(loops[-1])
        f.material_index = rings[-1][2]
    if lump:
        for v in bm.verts:
            v.co *= 1.0 + lump * noise.noise(v.co * 5.0 + Vector((3.1, 1.7, 5.3)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    for f in bm.faces:
        f.smooth = True
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.set_sharp_from_angle(angle=math.radians(35))
    for n, col in mats:
        m = bpy.data.materials.new(n)
        m.diffuse_color = col
        me.materials.append(m)
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    return o


def fit(o, size):
    """Centres the mesh on the origin and scales it to exactly this box (x, y, z)."""
    cs = [v.co for v in o.data.vertices]
    lo = Vector([min(c[i] for c in cs) for i in range(3)])
    hi = Vector([max(c[i] for c in cs) for i in range(3)])
    for v in o.data.vertices:
        v.co = Vector([(v.co[i] - (lo[i] + hi[i]) / 2) * size[i] / (hi[i] - lo[i]) for i in range(3)])


def export(o, path):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                             axis_forward="Y", axis_up="Z", bake_space_transform=False, object_types={"MESH"},
                             bake_anim=False, mesh_smooth_type="OFF", use_mesh_modifiers=False)
    print(o.name, "tris", len(o.data.polygons), "slots", [m.name for m in o.data.materials],
          "size", [round(d, 3) for d in o.dimensions])


bpy.ops.wm.read_factory_settings(use_empty=True)
os.makedirs(OUT, exist_ok=True)

# Slim pointed shell with a raised glowing band and a glowing tail.
shell = lathe("ShellTracer", [
    (-0.50, 0.0), (-0.34, 0.100), (-0.12, 0.168), (0.17, 0.168, 1), (0.20, 0.190, 1),
    (0.31, 0.190, 1), (0.34, 0.165, 1), (0.50, 0.125, 1)],
    8, [("Body", (0.25, 0.22, 0.19, 1)), ("Hot", (1.0, 0.55, 0.08, 1))])
fit(shell, (0.35, 1.0, 0.35))
export(shell, os.path.join(OUT, "ShellTracer.fbx"))

# Lumpy teardrop: round head in front, a tail drawn out behind.
glob = lathe("AcidGlob", [
    (-0.50, 0.0), (-0.45, 0.22), (-0.33, 0.36), (-0.15, 0.40), (0.04, 0.34), (0.20, 0.23), (0.35, 0.12), (0.50, 0.0)],
    10, [("Acid", (0.45, 1.0, 0.15, 1))], lump=0.28)
fit(glob, (0.8, 1.0, 0.8))
export(glob, os.path.join(OUT, "AcidGlob.fbx"))
