import bpy, bmesh, random, math, sys
from mathutils import Vector, noise
out = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
random.seed(7)
for k in range(4):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=0.5)
    off = Vector((random.random()*50, random.random()*50, random.random()*50))
    sx, sy, sz = random.uniform(0.9, 1.2), random.uniform(0.8, 1.1), random.uniform(0.7, 1.0)
    for v in bm.verts:
        p = v.co
        n = noise.fractal(p * 2.2 + off, 0.6, 2.0, 4)
        d = 1.0 + 0.35 * n
        v.co = Vector((p.x * sx * d, p.y * sy * d, p.z * sz * d))
    # flatten the bottom so it sits on the ground, and chip a few flat facets
    for v in bm.verts:
        if v.co.z < -0.3: v.co.z = -0.3 + (v.co.z + 0.3) * 0.15
    for _ in range(4):
        nrm = Vector((random.uniform(-1,1), random.uniform(-1,1), random.uniform(0.2,1))).normalized()
        cut = random.uniform(0.32, 0.42)
        for v in bm.verts:
            d = v.co.dot(nrm)
            if d > cut: v.co -= nrm * (d - cut) * 0.85
    me = bpy.data.meshes.new(f"Rock{k}")
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(f"Rock{k}", me)
    bpy.context.collection.objects.link(ob)
    # normalise: bounds to unit cube, bottom at z=0, centred in x/y
    xs=[v.co.x for v in me.vertices]; ys=[v.co.y for v in me.vertices]; zs=[v.co.z for v in me.vertices]
    cx, cy = (max(xs)+min(xs))/2, (max(ys)+min(ys))/2
    s = 1.0 / max(max(xs)-min(xs), max(ys)-min(ys), max(zs)-min(zs))
    for v in me.vertices:
        v.co = Vector(((v.co.x-cx)*s, (v.co.y-cy)*s, (v.co.z-min(zs))*s))
    for p in me.polygons: p.use_smooth = False
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.modifier_add(type='DECIMATE'); ob.modifiers[-1].ratio = 0.45
    bpy.ops.object.modifier_apply(modifier=ob.modifiers[-1].name)
    ob.location.x = k * 1.5
    print(ob.name, len(me.polygons), "tris")
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out, use_selection=True, axis_forward="-Z", axis_up="Y", apply_unit_scale=True, bake_space_transform=True, mesh_smooth_type='FACE')
