# Shared helper for the Planetio enemy models: primitives, procedural materials, bake, rig, export, preview.
# Blender metres. Front is -Y, model's left is +X, ground at z = 0.
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector, Matrix, Euler

K = 1.0          # global scale applied by every primitive
D = 1            # 1 = low mesh, 2 = high mesh (more segments + subsurf + displacement)
PARTS = []       # (object, bone, kind)
DISP = {}        # kind -> [(texture type, size, strength)] used for the high mesh
SPEC = {}        # kind -> dict of proc_mat arguments


def begin(detail=1, scale=1.0, disp=None, spec=None):
    global K, D, PARTS, DISP, SPEC, UVQ
    K, D, PARTS, UVQ = scale, detail, [], 1.0
    if disp is not None: DISP = disp
    if spec is not None: SPEC = spec


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


# ---------------------------------------------------------------- primitives
SEGM = 1.0   # multiplier on all segment counts (a bigger tri budget for the Boss)
UVQ = 1.0   # texel density multiplier for the following parts (use < 1 for parts that are mostly hidden)


def uvq(q):
    global UVQ
    UVQ = q


def _mesh(name, rings, top, bot, bone, kind):
    bm = bmesh.new()
    R = [[bm.verts.new(p) for p in ring] for ring in rings]
    n = len(R[0])
    # One gore-shaped UV island per part: v = arc length along the rings, u = angle * ring perimeter (true scale).
    dist = lambda a, b: sum((x - y).length for x, y in zip(a, b)) / len(a)
    per = [sum((r[(k + 1) % n] - r[k]).length for k in range(n)) for r in rings]
    v = dist(rings[0], [top] * n) if top is not None else 0.0
    vs_r = []
    for i, r in enumerate(rings):
        if i > 0: v += dist(r, rings[i - 1])
        vs_r.append(v)
    vend = v + (dist(rings[-1], [bot] * n) if bot is not None else 0.0)
    q = UVQ
    uvl = bm.loops.layers.uv.new("UVMap")
    def put(face, uvs):
        for l, c in zip(face.loops, uvs): l[uvl].uv = (c[0] * q, c[1] * q)
    U = lambda i, k: ((k / n) - 0.5) * per[i]
    for i in range(len(R) - 1):
        a, b = R[i], R[i + 1]
        for k in range(n):
            j = (k + 1) % n
            f = bm.faces.new((a[k], a[j], b[j], b[k]))
            put(f, [(U(i, k), vs_r[i]), (U(i, k + 1), vs_r[i]), (U(i + 1, k + 1), vs_r[i + 1]), (U(i + 1, k), vs_r[i + 1])])
    if top is not None:
        t = bm.verts.new(top)
        for k in range(n):
            j = (k + 1) % n
            f = bm.faces.new((t, R[0][j], R[0][k]))
            put(f, [(0, 0.0), (U(0, k + 1), vs_r[0]), (U(0, k), vs_r[0])])
    if bot is not None:
        t = bm.verts.new(bot)
        for k in range(n):
            j = (k + 1) % n
            f = bm.faces.new((t, R[-1][k], R[-1][j]))
            put(f, [(0, vend), (U(-1, k), vs_r[-1]), (U(-1, k + 1), vs_r[-1])])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    PARTS.append((o, bone, kind))
    return o


def blob(c, r, bone, kind, rot=(0, 0, 0), axis=None, segs=10, rings=6, n=2.0):
    """Ellipsoid (n=2) or rounded box-like superellipsoid (n=3..5). axis: local Z points along it."""
    S, Rn = max(3, round(segs * D * SEGM)), max(3, round(rings * D * SEGM))
    if axis is not None:
        M = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized()).to_matrix()
    else:
        M = Euler([math.radians(a) for a in rot], "XYZ").to_matrix()
    e = 2.0 / n
    sq = lambda x: math.copysign(abs(x) ** e, x)
    cv = Vector(c)
    rg = []
    for i in range(1, Rn):
        ph = math.pi * i / Rn
        z, rr = math.cos(ph), math.sin(ph)
        ring = []
        for k in range(S):
            th = 2 * math.pi * k / S
            p = Vector((sq(rr * math.cos(th)) * r[0], sq(rr * math.sin(th)) * r[1], sq(z) * r[2]))
            ring.append((M @ p + cv) * K)
        rg.append(ring)
    return _mesh("blob", rg, (M @ Vector((0, 0, r[2])) + cv) * K, (M @ Vector((0, 0, -r[2])) + cv) * K, bone, kind)


def _cr(p0, p1, p2, p3, t):
    return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3)


def sweep(path, rad, bone, kind, segs=8, caps=("round", "round"), ref=(0, 0, 1), sub=1):
    """Tube along a Catmull-Rom path. rad: per control point a radius or (rx, ry). caps: round | flat."""
    S = max(3, round(segs * D * SEGM))
    P = [Vector(p) for p in path]
    rr = [tuple(r) if isinstance(r, (tuple, list)) else (r, r) for r in rad]
    nsub = sub * D
    samples = []
    for i in range(len(P) - 1):
        p0, p1, p2, p3 = P[max(i - 1, 0)], P[i], P[i + 1], P[min(i + 2, len(P) - 1)]
        for j in range(nsub):
            t = j / nsub
            samples.append((_cr(p0, p1, p2, p3, t), i + t))
    samples.append((P[-1], len(P) - 1.0))
    pos = [s[0] for s in samples]

    def radius(u):
        i = min(int(u), len(rr) - 2); t = u - i
        return (rr[i][0] * (1 - t) + rr[i + 1][0] * t, rr[i][1] * (1 - t) + rr[i + 1][1] * t)

    def tang(i):
        return (pos[min(i + 1, len(pos) - 1)] - pos[max(i - 1, 0)]).normalized()

    refv = Vector(ref)

    def ring_at(p, T, rx, ry):
        A = T.cross(refv)
        if A.length < 1e-4: A = T.cross(Vector((1, 0, 0)))
        A.normalize(); B = A.cross(T)
        return [(p + A * rx * math.cos(2 * math.pi * k / S) + B * ry * math.sin(2 * math.pi * k / S)) * K for k in range(S)]

    angs = (68, 30) if D == 1 else (78, 60, 40, 20)
    main = []
    for i, (p, u) in enumerate(samples):
        rx, ry = radius(u)
        main.append(ring_at(p, tang(i), rx, ry))
    top = bot = None
    pre, post = [], []
    T0, T1 = tang(0), tang(len(pos) - 1)
    r0, r1 = radius(0), radius(len(P) - 1.0)
    if caps[0] == "round":
        ra = (r0[0] + r0[1]) / 2
        for a in angs:
            f = math.radians(a)
            pre.append(ring_at(pos[0] - T0 * ra * math.sin(f), T0, r0[0] * math.cos(f), r0[1] * math.cos(f)))
        top = (pos[0] - T0 * ra) * K
    elif caps[0] == "none":
        top = None
    else:
        top = pos[0] * K
    if caps[1] == "round":
        ra = (r1[0] + r1[1]) / 2
        for a in reversed(angs):
            f = math.radians(a)
            post.append(ring_at(pos[-1] + T1 * ra * math.sin(f), T1, r1[0] * math.cos(f), r1[1] * math.cos(f)))
        bot = (pos[-1] + T1 * ra) * K
    elif caps[1] == "none":
        bot = None
    else:
        bot = pos[-1] * K
    return _mesh("sweep", pre + main + post, top, bot, bone, kind)


def lathe(c, axis, prof, bone, kind, segs=12, lugs=0, pat=(1, 1, 0), ref=(0, 0, 1)):
    """Solid of revolution. prof: [(t along axis, radius, lug amplitude)]; ends are closed flat."""
    S = segs * D
    ax = Vector(axis).normalized()
    u = ax.cross(Vector(ref))
    if u.length < 1e-4: u = ax.cross(Vector((1, 0, 0)))
    u.normalize(); v = ax.cross(u)
    cv = Vector(c)
    rg = []
    for t, r, amp in prof:
        ring = []
        for k in range(S):
            th = 2 * math.pi * k / S
            f = 1.0
            if lugs and amp:
                q = k * lugs / S
                f += amp * 0.09 * pat[int((q - math.floor(q)) * len(pat))]
            ring.append((cv + ax * t + (u * math.cos(th) + v * math.sin(th)) * r * f) * K)
        rg.append(ring)
    return _mesh("lathe", rg, (cv + ax * prof[0][0]) * K, (cv + ax * prof[-1][0]) * K, bone, kind)


# ---------------------------------------------------------------- materials
def _link(nt, sock, v):
    if isinstance(v, bpy.types.NodeSocket): nt.links.new(v, sock)
    elif isinstance(v, (tuple, list)): sock.default_value = tuple(v) + (1.0,) * (len(sock.default_value) - len(v))
    else: sock.default_value = v


def _node(nt, t, **kw):
    n = nt.nodes.new(t)
    for k, v in kw.items(): setattr(n, k, v)
    return n


def _mix(nt, fac, a, b, blend="MIX"):
    n = _node(nt, "ShaderNodeMix", data_type="RGBA", blend_type=blend)
    _link(nt, n.inputs[0], fac); _link(nt, n.inputs[6], a); _link(nt, n.inputs[7], b)
    return n.outputs[2]


def _ramp(nt, fac, stops):
    n = _node(nt, "ShaderNodeValToRGB")
    el = n.color_ramp.elements
    el[0].position, el[0].color = stops[0][0], (stops[0][1],) * 3 + (1,)
    el[1].position, el[1].color = stops[1][0], (stops[1][1],) * 3 + (1,)
    nt.links.new(fac, n.inputs["Fac"])
    return n.outputs["Color"]


def _math(nt, op, a, b=0.0):
    n = _node(nt, "ShaderNodeMath", operation=op)
    _link(nt, n.inputs[0], a); _link(nt, n.inputs[1], b)
    return n.outputs[0]


def lin(c):
    """Spec colours are written as sRGB (what you see in the PNG); nodes need linear."""
    return None if c is None else tuple(x ** 2.2 for x in c[:3])


def simple_mat(name, color):
    color = lin(color)
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = tuple(color) + (1,)
    m.diffuse_color = tuple(color) + (1,)
    return m


def proc_mat(name, a, b=None, wear=None, wear_amt=0.8, noise=8.0, cells=0.0, scratch=0.0, dirt=0.35, dirt_h=0.5,
             emit=None, rough=0.6, metal=0.0, stripes=None, chips=0.0, pt=1.0):
    """Procedural colour for baking. a/b: colours to mottle, wear: edge/scratch colour, cells: voronoi scale size,
    dirt darkens low z, emit: emission colour, stripes: (colour, frequency) hazard stripes along world y."""
    a, b, wear, emit = lin(a), lin(b), lin(wear), lin(emit)
    if stripes is not None: stripes = (lin(stripes[0]), stripes[1])
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = _node(nt, "ShaderNodeOutputMaterial"); bs = _node(nt, "ShaderNodeBsdfPrincipled")
    nt.links.new(bs.outputs[0], out.inputs[0])
    tc = _node(nt, "ShaderNodeTexCoord").outputs["Object"]
    b = b or a
    nz = _node(nt, "ShaderNodeTexNoise", noise_dimensions="3D"); nz.inputs["Scale"].default_value = noise / max(K, 0.01)
    nz.inputs["Detail"].default_value = 6
    nt.links.new(tc, nz.inputs["Vector"])
    f = _ramp(nt, nz.outputs["Fac"], ((0.38, 0.0), (0.62, 1.0)))
    col = _mix(nt, f, a, b)
    if cells:
        vo = _node(nt, "ShaderNodeTexVoronoi"); vo.inputs["Scale"].default_value = cells / max(K, 0.01)
        nt.links.new(tc, vo.inputs["Vector"])
        vo2 = _node(nt, "ShaderNodeTexVoronoi", feature="DISTANCE_TO_EDGE"); vo2.inputs["Scale"].default_value = cells / max(K, 0.01)
        nt.links.new(tc, vo2.inputs["Vector"])
        bw = _node(nt, "ShaderNodeRGBToBW"); nt.links.new(vo.outputs["Color"], bw.inputs[0])
        col = _mix(nt, _math(nt, "MULTIPLY", bw.outputs[0], 0.5), col, b)
        edge = _ramp(nt, vo2.outputs["Distance"], ((0.0, 0.45), (0.12, 1.0)))
        col = _mix(nt, 0.85, col, _mix(nt, 1.0, col, edge, "MULTIPLY"))
    if wear is not None:
        ptr = _node(nt, "ShaderNodeNewGeometry").outputs["Pointiness"]
        mask = _math(nt, "MULTIPLY", _ramp(nt, ptr, ((0.5, 0.0), (0.535, 1.0))), pt)
        n2 = _node(nt, "ShaderNodeTexNoise"); n2.inputs["Scale"].default_value = 14 / max(K, 0.01); n2.inputs["Detail"].default_value = 5
        nt.links.new(tc, n2.inputs["Vector"])
        mask = _math(nt, "MULTIPLY", mask, _ramp(nt, n2.outputs["Fac"], ((0.35, 0.2), (0.6, 1.0))))
        if chips:
            n4 = _node(nt, "ShaderNodeTexNoise"); n4.inputs["Scale"].default_value = 7 / max(K, 0.01); n4.inputs["Detail"].default_value = 8
            n4.inputs["Roughness"].default_value = 0.7
            nt.links.new(tc, n4.inputs["Vector"])
            mask = _math(nt, "MAXIMUM", mask, _ramp(nt, n4.outputs["Fac"], ((0.57, 0.0), (0.6, chips))))
        if scratch:
            mp = _node(nt, "ShaderNodeMapping"); mp.inputs["Scale"].default_value = (1, 40, 1)
            nt.links.new(tc, mp.inputs["Vector"])
            n3 = _node(nt, "ShaderNodeTexNoise"); n3.inputs["Scale"].default_value = 18 / max(K, 0.01); n3.inputs["Detail"].default_value = 2
            nt.links.new(mp.outputs[0], n3.inputs["Vector"])
            sc = _ramp(nt, n3.outputs["Fac"], ((0.62, 0.0), (0.635, scratch)))
            mask = _math(nt, "MAXIMUM", mask, sc)
        col = _mix(nt, _math(nt, "MULTIPLY", mask, wear_amt), col, wear)
    if stripes is not None:
        sc_, fr = stripes
        sep = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sep.inputs[0])
        s = _math(nt, "SINE", _math(nt, "MULTIPLY", _math(nt, "ADD", sep.outputs["Y"], sep.outputs["X"]), fr / max(K, 0.01)))
        s = _ramp(nt, s, ((0.0, 0.0), (0.04, 1.0)))
        col = _mix(nt, s, col, sc_)
    if dirt:
        sep = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sep.inputs[0])
        mr = _node(nt, "ShaderNodeMapRange"); mr.inputs["From Min"].default_value = 0.0
        mr.inputs["From Max"].default_value = dirt_h * K; mr.inputs["To Min"].default_value = 1.0 - dirt; mr.inputs["To Max"].default_value = 1.0
        nt.links.new(sep.outputs["Z"], mr.inputs["Value"])
        col = _mix(nt, 1.0, col, mr.outputs["Result"], "MULTIPLY")
    nt.links.new(col, bs.inputs["Base Color"])
    bs.inputs["Roughness"].default_value = rough
    bs.inputs["Metallic"].default_value = metal
    if emit is not None:
        bs.inputs["Emission Color"].default_value = tuple(emit) + (1,)
        bs.inputs["Emission Strength"].default_value = 1.0
    return m


# ---------------------------------------------------------------- build / finish
def _displace(o, kind):
    specs = DISP.get(kind, [])
    ss = o.modifiers.new("ss", "SUBSURF"); ss.levels = 1; ss.render_levels = 1
    for typ, size, strength in specs:
        tex = bpy.data.textures.new("t", typ)
        tex.noise_scale = size * K
        if typ == "VORONOI": tex.distance_metric = "DISTANCE_SQUARED"
        m = o.modifiers.new("d", "DISPLACE"); m.texture = tex; m.texture_coords = "LOCAL"
        m.strength = strength * K; m.mid_level = 0.5
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear()
    old = o.data; o.data = me; bpy.data.meshes.remove(old)
    for p in me.polygons: p.use_smooth = True


def finish(name):
    """Joins PARTS into one object. Low: vertex group per bone. High: displaced, materials per kind."""
    kinds = {}
    for o, bone, kind in PARTS:
        if kind not in kinds:
            kinds[kind] = proc_mat(name + "_" + kind, **SPEC[kind]) if D > 1 else simple_mat(name + "_" + kind, SPEC[kind]["a"])
        if D > 1: _displace(o, kind)
        o.data.materials.append(kinds[kind])
        if D == 1:
            vg = o.vertex_groups.new(name=bone)
            vg.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
    bpy.ops.object.select_all(action="DESELECT")
    for o, _, _ in PARTS: o.select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0][0]
    bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name; o.data.name = name
    PARTS.clear()
    return o


def smooth_low(o, angle=50):
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(angle))


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


# ---------------------------------------------------------------- UV + bake
def uv(o, margin):
    """Parts already carry one island each; pack them into the atlas."""
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(margin=margin, rotate=True, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")


def _img(name, size, noncolor=False):
    img = bpy.data.images.new(name, size, size, alpha=False)
    if noncolor: img.colorspace_settings.name = "Non-Color"
    return img


def bake(low, hi, name, size, outdir, ao_dist, extr, samples=16, margin=8):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = samples; sc.cycles.use_denoising = False
    sc.view_settings.view_transform = "Standard"
    if sc.world is None: sc.world = bpy.data.worlds.new("W")
    sc.world.light_settings.distance = ao_dist * K
    b = sc.render.bake
    b.use_selected_to_active = True; b.cage_extrusion = extr * K; b.max_ray_distance = extr * 2.5 * K
    b.margin = margin; b.margin_type = "EXTEND"; b.use_clear = True; b.target = "IMAGE_TEXTURES"
    b.normal_space = "TANGENT"
    b.use_pass_direct = False; b.use_pass_indirect = False; b.use_pass_color = True
    m = bpy.data.materials.new("BAKE"); m.use_nodes = True
    node = m.node_tree.nodes.new("ShaderNodeTexImage")
    m.node_tree.nodes.active = node
    low.data.materials.clear(); low.data.materials.append(m)
    for p in low.data.polygons: p.material_index = 0
    bpy.ops.object.select_all(action="DESELECT")
    hi.select_set(True); low.select_set(True); bpy.context.view_layer.objects.active = low
    res = {}
    for key, typ, nc in (("Normal", "NORMAL", True), ("Color", "DIFFUSE", False), ("AO", "AO", False), ("Emission", "EMIT", False)):
        img = _img(name + "_" + key, size, nc)
        node.image = img
        bpy.ops.object.bake(type=typ)
        res[key] = img
        print("BAKED", key)
    c = np.array(res["Color"].pixels[:]).reshape(-1, 4)
    ao = np.array(res["AO"].pixels[:]).reshape(-1, 4)
    c[:, :3] *= (0.45 + 0.55 * ao[:, :1])
    c[:, 3] = 1.0
    res["Color"].pixels = c.ravel()
    for key, img in res.items():
        if key == "AO": continue
        img.filepath_raw = os.path.join(outdir, "%s_%s.png" % (name, key))
        img.file_format = "PNG"
        img.save()
    for key in ("Normal", "Color", "Emission"):
        res[key] = os.path.join(outdir, "%s_%s.png" % (name, key))
    return res


def final_material(low, name, paths):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree
    bs = nt.nodes["Principled BSDF"]
    def tex(path, nc=False):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(path)
        if nc: n.image.colorspace_settings.name = "Non-Color"
        return n
    nt.links.new(tex(paths["Color"]).outputs["Color"], bs.inputs["Base Color"])
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tex(paths["Normal"], True).outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], bs.inputs["Normal"])
    nt.links.new(tex(paths["Emission"]).outputs["Color"], bs.inputs["Emission Color"])
    bs.inputs["Emission Strength"].default_value = 1.0
    bs.inputs["Roughness"].default_value = 0.65
    low.data.materials.clear(); low.data.materials.append(m)
    for p in low.data.polygons: p.material_index = 0


# ---------------------------------------------------------------- rig + export
def rig(low, bones, name="Armature"):
    """bones: [(name, parent, head, tail)] in final metres. All verts already have their single vertex group."""
    ad = bpy.data.armatures.new(name); arm = bpy.data.objects.new(name, ad)
    bpy.context.collection.objects.link(arm)
    bpy.ops.object.select_all(action="DESELECT"); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    for bn, parent, head, tail in bones:
        eb = ad.edit_bones.new(bn); eb.head = head; eb.tail = tail
        if parent: eb.parent = ad.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    low.parent = arm
    md = low.modifiers.new("Armature", "ARMATURE"); md.object = arm
    return arm


def export(fbx, low, arm):
    bpy.ops.object.select_all(action="DESELECT")
    low.select_set(True); arm.select_set(True)
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                             axis_forward="-Z", axis_up="Y", bake_space_transform=False, object_types={"ARMATURE", "MESH"},
                             add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE", use_tspace=False, use_mesh_modifiers=True)
    print("EXPORTED", fbx)


# ---------------------------------------------------------------- preview
def _look(cam, target):
    d = Vector(target) - cam.location
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()


def preview(out_png, center, extent, views=None, res=(800, 800)):
    """Two views side by side: 3/4 front and game view (50 deg down from the front)."""
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x, sc.render.resolution_y = res
    sc.view_settings.view_transform = "Standard"
    sc.eevee.taa_render_samples = 32
    w = bpy.data.worlds.new("PW"); sc.world = w; w.color = (0.55, 0.62, 0.72)
    g = bpy.data.materials.new("Ground"); g.use_nodes = True
    g.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.72, 0.6, 0.42, 1)
    g.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 1.0
    bpy.ops.mesh.primitive_plane_add(size=extent * 400); bpy.context.active_object.data.materials.append(g)
    bpy.ops.object.light_add(type="SUN", rotation=(math.radians(55), 0, math.radians(-35)))
    bpy.context.active_object.data.energy = 4.0
    bpy.ops.object.camera_add(); cam = bpy.context.active_object; cam.data.lens = 50; sc.camera = cam
    ctr = Vector(center)
    if views is None:
        a = math.radians(50)
        views = [Vector((0.6, -1.0, 0.45)).normalized(), Vector((0, -math.cos(a), math.sin(a)))]
    tmp = []
    for i, d in enumerate(views):
        cam.location = ctr + d * extent * 1.75
        _look(cam, ctr)
        sc.render.filepath = out_png.replace(".png", "_v%d.png" % i)
        bpy.ops.render.render(write_still=True)
        tmp.append(sc.render.filepath)
    ims = [np.array(bpy.data.images.load(t).pixels[:]).reshape(res[1], res[0], 4) for t in tmp]
    both = np.concatenate(ims, axis=1)
    img = bpy.data.images.new("PV", res[0] * len(ims), res[1], alpha=False)
    img.pixels = both.ravel(); img.filepath_raw = out_png; img.file_format = "PNG"; img.save()
    for t in tmp: os.remove(t)
    print("PREVIEW", out_png)


# ---------------------------------------------------------------- whole pipeline
def pipeline(name, build, P, bones, scale, size, outdir, disp, spec, quick, center, extent, ao_dist=0.25, extr=0.03):
    """build(P) adds parts via the primitives. bones(scale) returns the bone list in metres."""
    import sys
    clear()
    begin(1, scale, disp, spec); build(P)
    low = finish(name)
    smooth_low(low)
    print("TRIS", name, tris(low))
    if not quick:
        begin(3, scale, disp, spec); build(P)
        hi = finish(name + "_high")
        print("HIGH tris", tris(hi))
        uv(low, 0.008 if size >= 1024 else 0.014)
        paths = bake(low, hi, name, size, outdir, ao_dist, extr, margin=8 if size >= 1024 else 5)
        bpy.data.objects.remove(hi)
        final_material(low, name, paths)
    arm = rig(low, bones(scale))
    if not quick:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(outdir, name + ".blend"))
        export(os.path.join(outdir, name + ".fbx"), low, arm)
    preview(os.path.join(outdir, name + ("_quick.png" if quick else "_preview.png")), center, extent)
