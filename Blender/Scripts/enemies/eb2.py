# Shared helper v2 for the Planetio enemy models (soft skinning, real eyes, rich procedural materials, 2048 bake).
# Blender metres. Front is -Y, model's left is +X, ground at z = 0.
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree

K = 1.0          # global scale applied by every primitive
D = 1            # 1 = low mesh, 3 = high mesh (more segments + subsurf + displacement)
SEGM = 1.0       # multiplier on segment counts
UVQ = 1.0        # texel density multiplier for the following parts
PARTS = []       # dicts: obj, bone, kind, vw (per-vertex weights or None), closed
DISP = {}
SPEC = {}


def begin(detail=1, scale=1.0, disp=None, spec=None):
    global K, D, PARTS, DISP, SPEC, UVQ
    K, D, PARTS, UVQ = scale, detail, [], 1.0
    if disp is not None: DISP = disp
    if spec is not None: SPEC = spec


def uvq(q):
    global UVQ
    UVQ = q


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


# ---------------------------------------------------------------- primitives
def _mesh(name, rings, top, bot, bone, kind, rw=None, uvs=None):
    """rings: list of rings of Vectors. rw: per ring {bone: weight} (None = rigid on `bone`)."""
    bm = bmesh.new()
    R = [[bm.verts.new(p) for p in ring] for ring in rings]
    n = len(R[0])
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
    def put(face, uv):
        for l, c in zip(face.loops, uv): l[uvl].uv = (c[0] * q, c[1] * q)
    U = lambda i, k: ((k / n) - 0.5) * per[i]
    for i in range(len(R) - 1):
        a, b = R[i], R[i + 1]
        for k in range(n):
            j = (k + 1) % n
            f = bm.faces.new((a[k], a[j], b[j], b[k]))
            put(f, [(U(i, k), vs_r[i]), (U(i, k + 1), vs_r[i]), (U(i + 1, k + 1), vs_r[i + 1]), (U(i + 1, k), vs_r[i + 1])])
    vw = None
    if rw is not None:
        vw = [rw[i] for i in range(len(R)) for _ in range(n)]
    if top is not None:
        t = bm.verts.new(top)
        for k in range(n):
            j = (k + 1) % n
            f = bm.faces.new((t, R[0][j], R[0][k]))
            put(f, [(0, 0.0), (U(0, k + 1), vs_r[0]), (U(0, k), vs_r[0])])
        if vw is not None: vw.append(rw[0])
    if bot is not None:
        t = bm.verts.new(bot)
        for k in range(n):
            j = (k + 1) % n
            f = bm.faces.new((t, R[-1][k], R[-1][j]))
            put(f, [(0, vend), (U(-1, k), vs_r[-1]), (U(-1, k + 1), vs_r[-1])])
        if vw is not None: vw.append(rw[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return _finish_obj(name, bm, bone, kind, vw, top is not None and bot is not None)


def _finish_obj(name, bm, bone, kind, vw, closed):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    PARTS.append(dict(obj=o, bone=bone, kind=kind, vw=vw, closed=closed))
    return o


def blob(c, r, bone, kind, rot=(0, 0, 0), axis=None, segs=10, rings=6, n=2.0, seam=90):
    """Ellipsoid (n=2) or rounded box-like superellipsoid (n=3..5). axis: local Z points along it."""
    S, Rn = max(3, round(segs * D * SEGM)), max(3, round(rings * D * SEGM))
    if axis is not None:
        M = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized()).to_matrix()
    else:
        M = Euler([math.radians(a) for a in rot], "XYZ").to_matrix()
    e = 2.0 / n
    sq = lambda x: math.copysign(abs(x) ** e, x)
    cv = Vector(c)
    th0 = math.radians(seam)
    rg = []
    for i in range(1, Rn):
        ph = math.pi * i / Rn
        z, rr = math.cos(ph), math.sin(ph)
        ring = []
        for k in range(S):
            th = 2 * math.pi * k / S + th0
            p = Vector((sq(rr * math.cos(th)) * r[0], sq(rr * math.sin(th)) * r[1], sq(z) * r[2]))
            ring.append((M @ p + cv) * K)
        rg.append(ring)
    return _mesh("blob", rg, (M @ Vector((0, 0, r[2])) + cv) * K, (M @ Vector((0, 0, -r[2])) + cv) * K, bone, kind)


def _cr(p0, p1, p2, p3, t):
    return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3)


def _smooth(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def sweep(path, rad, bone, kind, segs=8, caps=("round", "round"), ref=(0, 0, 1), sub=1, step=None,
          bones=None, joints=None, width=0.1, seam=-90):
    """Tube along a Catmull-Rom path. rad: per control point a radius or (rx, ry).
    step: ring spacing in metres (else `sub` rings per control segment).
    bones/joints: soft skinning. bones = [b0, b1, ...]; joints = control point indices where bone k -> k+1,
    blended over `width` metres (max 2 bones per vertex)."""
    S = max(3, round(segs * D * SEGM))
    P = [Vector(p) for p in path]
    rr = [tuple(r) if isinstance(r, (tuple, list)) else (r, r) for r in rad]
    dense_n = 12 if step else sub * D
    dense = []
    for i in range(len(P) - 1):
        p0, p1, p2, p3 = P[max(i - 1, 0)], P[i], P[i + 1], P[min(i + 2, len(P) - 1)]
        for j in range(dense_n):
            t = j / dense_n
            dense.append((_cr(p0, p1, p2, p3, t), i + t))
    dense.append((P[-1], len(P) - 1.0))
    arc = [0.0]
    for i in range(1, len(dense)): arc.append(arc[-1] + (dense[i][0] - dense[i - 1][0]).length)
    if step:
        total = arc[-1]
        n = max(2, round(total / (step / (1 if D == 1 else D))))
        samples, sarc, j = [], [], 0
        for k in range(n + 1):
            s = total * k / n
            while j < len(arc) - 2 and arc[j + 1] < s: j += 1
            f = (s - arc[j]) / max(arc[j + 1] - arc[j], 1e-9)
            samples.append((dense[j][0].lerp(dense[j + 1][0], f), dense[j][1] + (dense[j + 1][1] - dense[j][1]) * f))
            sarc.append(s)
    else:
        samples, sarc = dense, arc
    pos = [s[0] for s in samples]

    def radius(u):
        i = min(int(u), len(rr) - 2); t = u - i
        return (rr[i][0] * (1 - t) + rr[i + 1][0] * t, rr[i][1] * (1 - t) + rr[i + 1][1] * t)

    def tang(i):
        return (pos[min(i + 1, len(pos) - 1)] - pos[max(i - 1, 0)]).normalized()

    refv = Vector(ref)
    th0 = math.radians(seam)

    def ring_at(p, T, rx, ry):
        A = T.cross(refv)
        if A.length < 1e-4: A = T.cross(Vector((1, 0, 0)))
        A.normalize(); B = A.cross(T)
        return [(p + A * rx * math.cos(2 * math.pi * k / S + th0) + B * ry * math.sin(2 * math.pi * k / S + th0)) * K for k in range(S)]

    # per-sample weights
    def weights(s):
        if not bones: return None
        jarc = []
        for ji in joints:
            # arc length of control point ji = arc at dense index ji * dense_n
            jarc.append(arc[ji * dense_n] if ji * dense_n < len(arc) else arc[-1])
        base = 0
        for ja in jarc:
            if s >= ja + width / 2: base += 1
        if base < len(jarc) and s > jarc[base] - width / 2:
            t = _smooth((s - (jarc[base] - width / 2)) / width)
            return {bones[base]: 1 - t, bones[base + 1]: t}
        return {bones[base]: 1.0}

    angs = (68, 30) if D == 1 else (78, 60, 40, 20)
    main, mw = [], []
    for i, (p, u) in enumerate(samples):
        rx, ry = radius(u)
        main.append(ring_at(p, tang(i), rx, ry)); mw.append(weights(sarc[i]))
    top = bot = None
    pre, post, pw_, qw = [], [], [], []
    T0, T1 = tang(0), tang(len(pos) - 1)
    r0, r1 = radius(0), radius(len(P) - 1.0)
    if caps[0] == "round":
        ra = (r0[0] + r0[1]) / 2
        for a in angs:
            f = math.radians(a)
            pre.append(ring_at(pos[0] - T0 * ra * math.sin(f), T0, r0[0] * math.cos(f), r0[1] * math.cos(f))); pw_.append(mw[0])
        top = (pos[0] - T0 * ra) * K
    elif caps[0] == "none": top = None
    else: top = pos[0] * K
    if caps[1] == "round":
        ra = (r1[0] + r1[1]) / 2
        for a in reversed(angs):
            f = math.radians(a)
            post.append(ring_at(pos[-1] + T1 * ra * math.sin(f), T1, r1[0] * math.cos(f), r1[1] * math.cos(f))); qw.append(mw[-1])
        bot = (pos[-1] + T1 * ra) * K
    elif caps[1] == "none": bot = None
    else: bot = pos[-1] * K
    rw = (pw_ + mw + qw) if bones else None
    return _mesh("sweep", pre + main + post, top, bot, bone, kind, rw=rw)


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


EYE_UV = 0.16     # uv radius (before K) of every eyeball island: the eye material paints in uv space


def eye(c, axis, r, bone, kind="eye", segs=10, rings=4):
    """Front hemisphere of an eyeball with a flat polar uv, so the eye material can paint pupil/iris."""
    S, Rn = max(4, round(segs * D * SEGM)), max(2, round(rings * D))
    ax = Vector(axis).normalized()
    xa = Vector((0, 0, 1)).cross(ax)
    if xa.length < 1e-4: xa = Vector((1, 0, 0))
    xa.normalize(); ya = ax.cross(xa)
    cv = Vector(c)
    er = EYE_UV * K
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    def pt(ph, th):
        x, y, z = math.sin(ph) * math.cos(th), math.sin(ph) * math.sin(th), math.cos(ph)
        return (cv + (xa * x + ya * y + ax * z) * r) * K, (x * er, y * er)
    rings_v = []
    for i in range(1, Rn + 1):
        ph = (math.pi / 2) * i / Rn
        rings_v.append([bm.verts.new(pt(ph, 2 * math.pi * k / S)[0]) for k in range(S)])
    uvof = {}
    for i, ring in enumerate(rings_v):
        ph = (math.pi / 2) * (i + 1) / Rn
        for k, vtx in enumerate(ring): uvof[vtx] = pt(ph, 2 * math.pi * k / S)[1]
    top = bm.verts.new(cv * K + ax * r * K); uvof[top] = (0.0, 0.0)
    faces = []
    for k in range(S):
        j = (k + 1) % S
        faces.append(bm.faces.new((top, rings_v[0][j], rings_v[0][k])))
    for i in range(Rn - 1):
        for k in range(S):
            j = (k + 1) % S
            faces.append(bm.faces.new((rings_v[i][k], rings_v[i][j], rings_v[i + 1][j], rings_v[i + 1][k])))
    for f in faces:
        f.normal_update()
        if f.normal.dot(f.calc_center_median() - cv * K) < 0: f.normal_flip()
        for l in f.loops: l[uvl].uv = uvof[l.vert]
    return _finish_obj("eye", bm, bone, kind, None, False)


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


def _ramp_col(nt, fac, stops):
    n = _node(nt, "ShaderNodeValToRGB")
    el = n.color_ramp.elements
    while len(el) < len(stops): el.new(0.5)
    for e, (p, c) in zip(el, stops): e.position, e.color = p, tuple(c) + (1,)
    nt.links.new(fac, n.inputs["Fac"])
    return n.outputs["Color"]


def _math(nt, op, a, b=0.0, clamp=False):
    n = _node(nt, "ShaderNodeMath", operation=op)
    n.use_clamp = clamp
    _link(nt, n.inputs[0], a); _link(nt, n.inputs[1], b)
    return n.outputs[0]


def _noise(nt, vec, scale, detail=5, rough=0.5):
    n = _node(nt, "ShaderNodeTexNoise"); n.inputs["Scale"].default_value = scale
    n.inputs["Detail"].default_value = detail; n.inputs["Roughness"].default_value = rough
    nt.links.new(vec, n.inputs["Vector"])
    return n.outputs["Fac"]


def _voro(nt, vec, scale, feature="F1", rand=1.0):
    n = _node(nt, "ShaderNodeTexVoronoi", feature=feature); n.inputs["Scale"].default_value = scale
    n.inputs["Randomness"].default_value = rand
    nt.links.new(vec, n.inputs["Vector"])
    return n


def _band(nt, x, lo, hi):
    """0 below lo, 1 above hi (smooth) for a float socket."""
    return _ramp(nt, x, ((lo, 0.0), (hi, 1.0)))


def lin(c):
    return None if c is None else tuple(x ** 2.2 for x in c[:3])


def simple_mat(name, color):
    color = lin(color)
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = tuple(color) + (1,)
    m.diffuse_color = tuple(color) + (1,)
    return m


def _base(name):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = _node(nt, "ShaderNodeOutputMaterial"); bs = _node(nt, "ShaderNodeBsdfPrincipled")
    nt.links.new(bs.outputs[0], out.inputs[0])
    return m, nt, bs, _node(nt, "ShaderNodeTexCoord")


def _bump(nt, bs, height, strength=1.0, dist=0.01):
    b = _node(nt, "ShaderNodeBump"); b.inputs["Strength"].default_value = strength
    b.inputs["Distance"].default_value = dist * K
    nt.links.new(height, b.inputs["Height"]); nt.links.new(b.outputs[0], bs.inputs["Normal"])


def proc_mat(name, a, b=None, wear=None, wear_amt=0.8, noise=8.0, cells=0.0, scratch=0.0, dirt=0.35, dirt_h=0.5,
             emit=None, rough=0.6, metal=0.0, stripes=None, chips=0.0, pt=1.0):
    """Generic procedural colour (bone, trim, hub, tyre, hazard ...)."""
    a, b, wear, emit = lin(a), lin(b), lin(wear), lin(emit)
    if stripes is not None: stripes = (lin(stripes[0]), stripes[1])
    m, nt, bs, tcn = _base(name)
    tc = tcn.outputs["Object"]
    b = b or a
    f = _ramp(nt, _noise(nt, tc, noise / max(K, 0.01), 6), ((0.38, 0.0), (0.62, 1.0)))
    col = _mix(nt, f, a, b)
    if cells:
        vo = _voro(nt, tc, cells / K)
        vo2 = _voro(nt, tc, cells / K, "DISTANCE_TO_EDGE")
        bw = _node(nt, "ShaderNodeRGBToBW"); nt.links.new(vo.outputs["Color"], bw.inputs[0])
        col = _mix(nt, _math(nt, "MULTIPLY", bw.outputs[0], 0.5), col, b)
        edge = _ramp(nt, vo2.outputs["Distance"], ((0.0, 0.45), (0.12, 1.0)))
        col = _mix(nt, 0.85, col, _mix(nt, 1.0, col, edge, "MULTIPLY"))
    if wear is not None:
        ptr = _node(nt, "ShaderNodeNewGeometry").outputs["Pointiness"]
        mask = _math(nt, "MULTIPLY", _ramp(nt, ptr, ((0.5, 0.0), (0.535, 1.0))), pt)
        mask = _math(nt, "MULTIPLY", mask, _ramp(nt, _noise(nt, tc, 14 / K, 5), ((0.35, 0.2), (0.6, 1.0))))
        if chips:
            mask = _math(nt, "MAXIMUM", mask, _ramp(nt, _noise(nt, tc, 7 / K, 8, 0.7), ((0.57, 0.0), (0.6, chips))))
        if scratch:
            mp = _node(nt, "ShaderNodeMapping"); mp.inputs["Scale"].default_value = (1, 40, 1)
            nt.links.new(tc, mp.inputs["Vector"])
            sc = _ramp(nt, _noise(nt, mp.outputs[0], 18 / K, 2), ((0.62, 0.0), (0.635, scratch)))
            mask = _math(nt, "MAXIMUM", mask, sc)
        col = _mix(nt, _math(nt, "MULTIPLY", mask, wear_amt), col, wear)
    if stripes is not None:
        sc_, fr = stripes
        sep = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sep.inputs[0])
        s = _math(nt, "SINE", _math(nt, "MULTIPLY", _math(nt, "ADD", sep.outputs["Y"], sep.outputs["X"]), fr / K))
        col = _mix(nt, _ramp(nt, s, ((0.0, 0.0), (0.04, 1.0))), col, sc_)
    if dirt:
        sep = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sep.inputs[0])
        mr = _node(nt, "ShaderNodeMapRange"); mr.inputs["From Min"].default_value = 0.0
        mr.inputs["From Max"].default_value = dirt_h * K; mr.inputs["To Min"].default_value = 1.0 - dirt; mr.inputs["To Max"].default_value = 1.0
        nt.links.new(sep.outputs["Z"], mr.inputs["Value"])
        col = _mix(nt, 1.0, col, mr.outputs["Result"], "MULTIPLY")
    nt.links.new(col, bs.inputs["Base Color"])
    bs.inputs["Roughness"].default_value = rough; bs.inputs["Metallic"].default_value = metal
    if emit is not None:
        bs.inputs["Emission Color"].default_value = tuple(emit) + (1,); bs.inputs["Emission Strength"].default_value = 1.0
    return m


def skin_mat(name, dark, mid, belly, stripe, vein, scar, joints=(), rough=0.7, cell=30.0, tooth_gap=0.0):
    """Alien hide: scale plates on top/back/neck/head, smooth light belly and inner limbs, dark stripes on back and
    arms, scars, veins on arms, wrinkles at joints. joints = [(z, xmin, xmax)] in unscaled metres."""
    dark, mid, belly, stripe, vein, scar = map(lin, (dark, mid, belly, stripe, vein, scar))
    m, nt, bs, tcn = _base(name)
    tc, nrm = tcn.outputs["Object"], tcn.outputs["Normal"]
    sp = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sp.inputs[0])
    sn = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(nrm, sn.inputs[0])
    X, Y, Z = sp.outputs["X"], sp.outputs["Y"], sp.outputs["Z"]
    nx, ny, nz = sn.outputs["X"], sn.outputs["Y"], sn.outputs["Z"]
    # topness: 1 on head/neck/back/shoulders and outer limbs, 0 on the belly and inner limbs
    ax = _math(nt, "ABSOLUTE", X)
    limbA = _band(nt, ax, 0.31 * K, 0.36 * K)
    limbL = _math(nt, "MULTIPLY", _band(nt, ax, 0.1 * K, 0.13 * K), _math(nt, "SUBTRACT", 1.0, _band(nt, Z, 0.62 * K, 0.7 * K)))
    limb = _math(nt, "MAXIMUM", limbA, limbL)
    inner = _band(nt, _math(nt, "MULTIPLY", _math(nt, "MULTIPLY", nx, _math(nt, "SIGN", X)), -1.0), 0.0, 0.5)
    top = _band(nt, _math(nt, "ADD", _math(nt, "ADD", _math(nt, "MULTIPLY", nz, 0.7), _math(nt, "MULTIPLY", ny, 0.55)), 0.45), 0.0, 0.45)
    top = _math(nt, "MAXIMUM", top, _band(nt, Z, 1.0 * K, 1.04 * K))
    top = _math(nt, "MAXIMUM", _math(nt, "MULTIPLY", top, _math(nt, "SUBTRACT", 1.0, limb)), _math(nt, "MULTIPLY", limb, _math(nt, "SUBTRACT", 1.0, inner)))
    light = _math(nt, "SUBTRACT", 1.0, top)
    # scale plates
    v1 = _voro(nt, tc, cell / K)
    v2 = _voro(nt, tc, cell / K, "DISTANCE_TO_EDGE")
    cellv = _node(nt, "ShaderNodeRGBToBW"); nt.links.new(v1.outputs["Color"], cellv.inputs[0])
    n1 = _noise(nt, tc, 6 / K, 6)
    col = _mix(nt, _math(nt, "MULTIPLY", _ramp(nt, n1, ((0.3, 0.0), (0.7, 1.0))), 0.6), dark, mid)
    col = _mix(nt, _math(nt, "MULTIPLY", cellv.outputs[0], 0.5), col, mid)
    plate_edge = _ramp(nt, v2.outputs["Distance"], ((0.0, 0.35), (0.09, 1.0)))     # dark gaps between plates
    gap = _math(nt, "ADD", _math(nt, "MULTIPLY", _math(nt, "SUBTRACT", 1.0, light), 1.0), 0.0)
    col = _mix(nt, _math(nt, "MULTIPLY", gap, 0.9), col, _mix(nt, 1.0, col, plate_edge, "MULTIPLY"))
    # light belly / inner limbs, finer and smoother
    col = _mix(nt, _math(nt, "MULTIPLY", light, _ramp(nt, _noise(nt, tc, 30 / K, 3), ((0.3, 0.8), (0.7, 1.0)))), col, belly)
    # dark stripes over back and arms
    warp = _math(nt, "MULTIPLY", _noise(nt, tc, 5 / K, 3), 3.0)
    st = _math(nt, "SINE", _math(nt, "ADD", _math(nt, "ADD", _math(nt, "MULTIPLY", Z, 22.0 / K), _math(nt, "MULTIPLY", Y, 40.0 / K)), warp))
    back = _band(nt, ny, 0.05, 0.35)
    armm = _math(nt, "MULTIPLY", limb, _band(nt, Z, 0.45 * K, 0.5 * K))
    smask = _math(nt, "MULTIPLY", _math(nt, "MAXIMUM", back, limb), top)
    stripe_f = _math(nt, "MULTIPLY", _ramp(nt, st, ((0.55, 0.0), (0.8, 1.0))), smask)
    col = _mix(nt, _math(nt, "MULTIPLY", stripe_f, 0.75), col, stripe)
    # scars
    sc_n = _noise(nt, tc, 4 / K, 3)
    scar_line = _ramp(nt, _math(nt, "ABSOLUTE", _math(nt, "SUBTRACT", sc_n, 0.5)), ((0.012, 1.0), (0.025, 0.0)))
    scar_area = _ramp(nt, _noise(nt, tc, 2.2 / K, 2), ((0.62, 0.0), (0.7, 1.0)))
    scarm = _math(nt, "MULTIPLY", scar_line, scar_area)
    col = _mix(nt, _math(nt, "MULTIPLY", scarm, 0.85), col, scar)
    # veins on arms
    wv = _node(nt, "ShaderNodeMix", data_type="VECTOR"); wv.inputs[0].default_value = 0.0
    vn = _noise(nt, tc, 7 / K, 3)
    vv = _node(nt, "ShaderNodeVectorMath", operation="ADD")
    nt.links.new(tc, vv.inputs[0]); vcomb = _node(nt, "ShaderNodeCombineXYZ")
    nt.links.new(vn, vcomb.inputs[0]); nt.links.new(vn, vcomb.inputs[1]); nt.links.new(vn, vcomb.inputs[2])
    vs_ = _node(nt, "ShaderNodeVectorMath", operation="SCALE"); vs_.inputs["Scale"].default_value = 0.06 * K
    nt.links.new(vcomb.outputs[0], vs_.inputs[0]); nt.links.new(vs_.outputs[0], vv.inputs[1])
    v3 = _voro(nt, vv.outputs[0], 11 / K, "DISTANCE_TO_EDGE")
    vein_line = _ramp(nt, v3.outputs["Distance"], ((0.015, 1.0), (0.05, 0.0)))
    veinm = _math(nt, "MULTIPLY", _math(nt, "MULTIPLY", vein_line, limb), _math(nt, "MULTIPLY", _band(nt, Z, 0.5 * K, 0.95 * K), top))
    col = _mix(nt, _math(nt, "MULTIPLY", veinm, 0.7), col, vein)
    # wrinkles at the joints
    wr = 0.0
    for (z0, x0, x1) in joints:
        g = _math(nt, "EXPONENT", _math(nt, "MULTIPLY", _math(nt, "POWER", _math(nt, "SUBTRACT", Z, z0 * K), 2.0), -1.0 / (0.03 * K) ** 2))
        xm = _math(nt, "MULTIPLY", _band(nt, ax, x0 * K, x0 * K + 0.03), _band(nt, _math(nt, "SUBTRACT", x1 * K, ax), 0.0, 0.03))
        wr = _math(nt, "ADD", wr, _math(nt, "MULTIPLY", g, xm))
    wrink = _math(nt, "MULTIPLY", _math(nt, "ADD", _math(nt, "MULTIPLY", _math(nt, "SINE", _math(nt, "MULTIPLY", Z, 480.0 / K)), 0.5), 0.5), _math(nt, "MINIMUM", wr, 1.0))
    col = _mix(nt, _math(nt, "MULTIPLY", wrink, 0.25), col, _mix(nt, 1.0, col, dark, "MULTIPLY"))
    # bump: raised plates on top, veins and wrinkles
    plates = _math(nt, "MULTIPLY", _ramp(nt, v2.outputs["Distance"], ((0.0, 0.0), (0.12, 1.0))), _math(nt, "SUBTRACT", 1.0, light))
    h = _math(nt, "ADD", plates, _math(nt, "MULTIPLY", wrink, 0.4))
    h = _math(nt, "SUBTRACT", h, _math(nt, "MULTIPLY", veinm, 0.4))
    h = _math(nt, "SUBTRACT", h, _math(nt, "MULTIPLY", scarm, 0.5))
    _bump(nt, bs, h, 1.0, 0.006)
    nt.links.new(col, bs.inputs["Base Color"])
    bs.inputs["Roughness"].default_value = rough
    return m


def armor_mat(name, a, b, wear, rust=(0.4, 0.17, 0.07), groove=(0.03, 0.02, 0.02), rough=0.5, metal=0.5,
              wear_amt=0.9, chips=0.9, scratch=0.7, pt=1.0, rivet=(0.8, 0.7, 0.55), mark=None, glyph=None,
              crack=None, dirt=0.35, engr=1.0):
    """Forged plate: worn rim metal, rivets, engraved lines, scratches, dents (bump), rust in recesses.
    mark = (colour) clan ring in uv space; glyph = gold colour for engraved glyphs; crack = (centre, radius, emit colour)."""
    a, b, wear, rust, groove, rivet = map(lin, (a, b, wear, rust, groove, rivet))
    m, nt, bs, tcn = _base(name)
    tc = tcn.outputs["Object"]
    col = _mix(nt, _ramp(nt, _noise(nt, tc, 5 / K, 6), ((0.35, 0.0), (0.65, 1.0))), a, b)
    # rust gathers in recesses
    ao = _node(nt, "ShaderNodeAmbientOcclusion"); ao.inputs["Distance"].default_value = 0.05 * K
    rmask = _math(nt, "MULTIPLY", _ramp(nt, ao.outputs["AO"], ((0.2, 1.0), (0.7, 0.0))), _ramp(nt, _noise(nt, tc, 10 / K, 6), ((0.4, 0.2), (0.65, 1.0))))
    col = _mix(nt, _math(nt, "MULTIPLY", rmask, 0.8), col, rust)
    # worn edges, chips, scratches
    ptr = _node(nt, "ShaderNodeNewGeometry").outputs["Pointiness"]
    mask = _math(nt, "MULTIPLY", _ramp(nt, ptr, ((0.5, 0.0), (0.535, 1.0))), pt)
    mask = _math(nt, "MULTIPLY", mask, _ramp(nt, _noise(nt, tc, 14 / K, 5), ((0.35, 0.2), (0.6, 1.0))))
    mask = _math(nt, "MAXIMUM", mask, _ramp(nt, _noise(nt, tc, 7 / K, 8, 0.7), ((0.57, 0.0), (0.6, chips))))
    mp = _node(nt, "ShaderNodeMapping"); mp.inputs["Scale"].default_value = (1, 40, 1); nt.links.new(tc, mp.inputs["Vector"])
    scr = _ramp(nt, _noise(nt, mp.outputs[0], 18 / K, 2), ((0.62, 0.0), (0.635, scratch)))
    mp2 = _node(nt, "ShaderNodeMapping"); mp2.inputs["Scale"].default_value = (30, 1, 1); nt.links.new(tc, mp2.inputs["Vector"])
    scr2 = _ramp(nt, _noise(nt, mp2.outputs[0], 18 / K, 2), ((0.63, 0.0), (0.645, scratch * 0.8)))
    mask = _math(nt, "MAXIMUM", mask, _math(nt, "MAXIMUM", scr, scr2))
    col = _mix(nt, _math(nt, "MULTIPLY", mask, wear_amt), col, wear)
    # rivets: sparse raised studs
    vr = _voro(nt, tc, 13 / K, "F1", 0.9)
    rr = _node(nt, "ShaderNodeRGBToBW"); nt.links.new(vr.outputs["Color"], rr.inputs[0])
    dot = _math(nt, "MULTIPLY", _ramp(nt, vr.outputs["Distance"], ((0.07, 1.0), (0.13, 0.0))), _band(nt, rr.outputs[0], 0.5, 0.52))
    col = _mix(nt, _math(nt, "MULTIPLY", dot, 0.9), col, rivet)
    # engraved lines: thin wavy bands
    wv = _node(nt, "ShaderNodeTexWave", wave_type="BANDS", bands_direction="X")
    wv.inputs["Scale"].default_value = 3.5 / K; wv.inputs["Distortion"].default_value = 0.6; wv.inputs["Detail"].default_value = 1
    nt.links.new(tc, wv.inputs["Vector"])
    line = _math(nt, "MULTIPLY", _ramp(nt, wv.outputs["Fac"], ((0.955, 0.0), (0.985, 1.0))), engr)
    col = _mix(nt, _math(nt, "MULTIPLY", line, 0.8), col, groove)
    emit = None
    hmark = 0.0
    if mark is not None:
        uv = _node(nt, "ShaderNodeUVMap", uv_map="UVMap").outputs[0]
        sp = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(uv, sp.inputs[0])
        u, v = sp.outputs["X"], sp.outputs["Y"]
        ring = _math(nt, "MULTIPLY", _ramp(nt, v, ((0.115, 0.0), (0.118, 1.0))), _ramp(nt, v, ((0.14, 1.0), (0.143, 0.0))))
        dotm = _ramp(nt, v, ((0.046, 1.0), (0.05, 0.0)))
        ring2 = _math(nt, "MULTIPLY", _ramp(nt, v, ((0.19, 0.0), (0.193, 1.0))), _ramp(nt, v, ((0.2, 1.0), (0.203, 0.0))))
        mk = _math(nt, "MAXIMUM", _math(nt, "MAXIMUM", ring, dotm), ring2)
        col = _mix(nt, mk, col, lin(mark))
        hmark = _math(nt, "MULTIPLY", mk, 0.6)
    if glyph is not None:
        vg = _voro(nt, tc, 5.5 / K, "DISTANCE_TO_EDGE")
        gl = _ramp(nt, vg.outputs["Distance"], ((0.022, 1.0), (0.04, 0.0)))
        rg = _node(nt, "ShaderNodeRGBToBW"); nt.links.new(_voro(nt, tc, 5.5 / K).outputs["Color"], rg.inputs[0])
        gl = _math(nt, "MULTIPLY", gl, _band(nt, rg.outputs[0], 0.35, 0.37))
        col = _mix(nt, gl, col, lin(glyph))
        hmark = _math(nt, "ADD", hmark, _math(nt, "MULTIPLY", gl, -0.5))
    if crack is not None:
        (cx, cy, cz), rad, ecol = crack
        sp = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sp.inputs[0])
        dx = _math(nt, "SUBTRACT", sp.outputs["X"], cx * K); dy = _math(nt, "SUBTRACT", sp.outputs["Y"], cy * K); dz = _math(nt, "SUBTRACT", sp.outputs["Z"], cz * K)
        d2 = _math(nt, "ADD", _math(nt, "ADD", _math(nt, "MULTIPLY", dx, dx), _math(nt, "MULTIPLY", dy, dy)), _math(nt, "MULTIPLY", dz, dz))
        fall = _ramp(nt, _math(nt, "SQRT", d2), ((0.06 * K, 1.0), (rad * K, 0.0)))
        vc = _voro(nt, _node_vec_warp(nt, tc, 0.05 * K, 9 / K), 17 / K, "DISTANCE_TO_EDGE")
        cl = _math(nt, "MULTIPLY", _ramp(nt, vc.outputs["Distance"], ((0.015, 1.0), (0.04, 0.0))), fall)
        col = _mix(nt, _math(nt, "MULTIPLY", cl, 1.0), col, lin(ecol))
        emit = _mix(nt, cl, (0, 0, 0), lin(ecol))
    h = _math(nt, "ADD", _math(nt, "MULTIPLY", dot, 0.8), hmark)
    h = _math(nt, "SUBTRACT", h, _math(nt, "MULTIPLY", line, 0.5))
    h = _math(nt, "ADD", h, _math(nt, "MULTIPLY", _noise(nt, tc, 9 / K, 4), 0.3))
    _bump(nt, bs, h, 1.0, 0.008)
    if dirt:
        sep = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sep.inputs[0])
        mr = _node(nt, "ShaderNodeMapRange"); mr.inputs["From Min"].default_value = 0.0
        mr.inputs["From Max"].default_value = 0.5 * K; mr.inputs["To Min"].default_value = 1.0 - dirt; mr.inputs["To Max"].default_value = 1.0
        nt.links.new(sep.outputs["Z"], mr.inputs["Value"])
        col = _mix(nt, 1.0, col, mr.outputs["Result"], "MULTIPLY")
    nt.links.new(col, bs.inputs["Base Color"])
    bs.inputs["Roughness"].default_value = rough; bs.inputs["Metallic"].default_value = metal
    if emit is not None:
        nt.links.new(emit, bs.inputs["Emission Color"]); bs.inputs["Emission Strength"].default_value = 1.0
    return m


def _node_vec_warp(nt, tc, amp, scale):
    n = _node(nt, "ShaderNodeTexNoise", noise_dimensions="3D"); n.inputs["Scale"].default_value = scale
    nt.links.new(tc, n.inputs["Vector"])
    s = _node(nt, "ShaderNodeVectorMath", operation="SCALE"); s.inputs["Scale"].default_value = amp
    nt.links.new(n.outputs["Color"], s.inputs[0])
    a = _node(nt, "ShaderNodeVectorMath", operation="ADD")
    nt.links.new(tc, a.inputs[0]); nt.links.new(s.outputs[0], a.inputs[1])
    return a.outputs[0]


def eye_mat(name, inner, mid, outer, sclera, emit, rough=0.25):
    """Eyeball painted in uv space (uv disc radius = 1): slit pupil, radial iris gradient with fibres, dark rim,
    highlight. Emission only on the iris, strongest at the inner ring."""
    inner, mid, outer, sclera, emit = map(lin, (inner, mid, outer, sclera, emit))
    m, nt, bs, tcn = _base(name)
    uv = _node(nt, "ShaderNodeUVMap", uv_map="UVMap").outputs[0]
    mp = _node(nt, "ShaderNodeMapping"); mp.inputs["Scale"].default_value = (1 / (EYE_UV * K),) * 3
    nt.links.new(uv, mp.inputs["Vector"])
    sp = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(mp.outputs[0], sp.inputs[0])
    x, y = sp.outputs["X"], sp.outputs["Y"]
    sq = lambda v: _math(nt, "MULTIPLY", v, v)
    r = _math(nt, "SQRT", _math(nt, "ADD", sq(x), sq(y)))
    th = _math(nt, "ARCTAN2", y, x)
    pupil_d = _math(nt, "SQRT", _math(nt, "ADD", sq(_math(nt, "DIVIDE", x, 0.13)), sq(_math(nt, "DIVIDE", y, 0.62))))
    pupil = _ramp(nt, pupil_d, ((0.85, 1.0), (1.0, 0.0)))
    irism = _ramp(nt, r, ((0.72, 1.0), (0.77, 0.0)))
    comb = _node(nt, "ShaderNodeCombineXYZ"); nt.links.new(_math(nt, "MULTIPLY", th, 1.2), comb.inputs[0]); nt.links.new(_math(nt, "MULTIPLY", r, 2.0), comb.inputs[1])
    fib = _ramp(nt, _noise(nt, comb.outputs[0], 7, 4, 0.6), ((0.35, 0.0), (0.7, 1.0)))
    iris = _ramp_col(nt, r, ((0.15, inner), (0.4, mid), (0.74, outer)))
    iris = _mix(nt, _math(nt, "MULTIPLY", fib, 0.6), iris, _mix(nt, 1.0, iris, (1.5, 1.5, 1.5), "MULTIPLY"))
    rim = _ramp(nt, r, ((0.6, 0.0), (0.74, 1.0)))
    iris = _mix(nt, _math(nt, "MULTIPLY", rim, 0.8), iris, (0.01, 0.005, 0.003))
    col = _mix(nt, irism, sclera, iris)
    col = _mix(nt, pupil, col, (0.0, 0.0, 0.0))
    hd = _math(nt, "SQRT", _math(nt, "ADD", sq(_math(nt, "ADD", x, 0.34)), sq(_math(nt, "SUBTRACT", y, 0.36))))
    hl = _ramp(nt, hd, ((0.06, 1.0), (0.12, 0.0)))
    col = _mix(nt, hl, col, (0.95, 0.95, 0.9))
    glow = _ramp(nt, r, ((0.18, 1.0), (0.74, 0.08)))
    g = _math(nt, "MULTIPLY", _math(nt, "MULTIPLY", glow, irism), _math(nt, "MULTIPLY", _math(nt, "SUBTRACT", 1.0, pupil), _math(nt, "SUBTRACT", 1.0, hl)))
    g = _math(nt, "MULTIPLY", g, _math(nt, "ADD", 0.55, _math(nt, "MULTIPLY", fib, 0.6)))
    nt.links.new(col, bs.inputs["Base Color"])
    nt.links.new(_mix(nt, 1.0, emit, g, "MULTIPLY"), bs.inputs["Emission Color"]); bs.inputs["Emission Strength"].default_value = 1.0
    bs.inputs["Roughness"].default_value = rough
    return m


def make_mat(name, spec):
    s = dict(spec); fn = s.pop("fn", "std")
    return {"std": proc_mat, "skin": skin_mat, "armor": armor_mat, "eye": eye_mat}[fn](name, **s)


# ---------------------------------------------------------------- build / finish
def _displace(o, kind):
    specs = DISP.get(kind, [])
    if not specs and SPEC[kind].get("fn") == "eye": return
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


def _inside(bvh, p, d=Vector((0.31, 0.52, 0.79)).normalized()):
    n, o = 0, p
    for _ in range(10):
        h = bvh.ray_cast(o, d)
        if h[0] is None: break
        n += 1; o = h[0] + d * 1e-4
    return n % 2 == 1


def strip_hidden():
    """Delete low-mesh faces of rigid parts that lie fully inside another closed rigid part on the SAME bone
    (they can never show, and moving together means they never will)."""
    removed = 0
    for P in PARTS:
        if P["vw"] is not None: continue
        others = []
        for Q in PARTS:
            if Q is P or Q["vw"] is not None or Q["bone"] != P["bone"] or not Q["closed"]: continue
            me = Q["obj"].data
            others.append(BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(p.vertices) for p in me.polygons]))
        if not others: continue
        bm = bmesh.new(); bm.from_mesh(P["obj"].data)
        dele = [f for f in bm.faces if all(any(_inside(b, v.co) for b in others) for v in f.verts)]
        removed += len(dele)
        bmesh.ops.delete(bm, geom=dele, context="FACES")
        bm.to_mesh(P["obj"].data); bm.free()
    print("STRIPPED faces", removed)


def finish(name):
    """Joins PARTS into one object. Low: vertex groups (1 bone, or 2 for soft skin). High: displaced, materials per kind."""
    if D == 1: strip_hidden()
    kinds = {}
    for P in PARTS:
        o, kind = P["obj"], P["kind"]
        if kind not in kinds:
            kinds[kind] = make_mat(name + "_" + kind, SPEC[kind]) if D > 1 else simple_mat(name + "_" + kind, SPEC[kind].get("a") or SPEC[kind].get("dark") or SPEC[kind].get("inner"))
        if D > 1: _displace(o, kind)
        o.data.materials.append(kinds[kind])
        if D == 1:
            nv = len(o.data.vertices)
            if P["vw"] is None:
                vg = o.vertex_groups.new(name=P["bone"]); vg.add(list(range(nv)), 1.0, "REPLACE")
            else:
                groups = {}
                for i, w in enumerate(P["vw"]):
                    for b, wt in w.items():
                        if wt < 1e-4: continue
                        groups.setdefault(b, []).append((i, wt))
                for b, lst in groups.items():
                    vg = o.vertex_groups.new(name=b)
                    for i, wt in lst: vg.add([i], wt, "REPLACE")
    bpy.ops.object.select_all(action="DESELECT")
    for P in PARTS: P["obj"].select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0]["obj"]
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
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(margin=margin, rotate=True, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")


def _img(name, size, noncolor=False):
    img = bpy.data.images.new(name, size, size, alpha=False)
    if noncolor: img.colorspace_settings.name = "Non-Color"
    return img


def _down(a, size, normal=False):
    """a: (N*N, 4) float array of an N x N image; returns size x size by 2x2 box averaging."""
    n = int(round(math.sqrt(a.shape[0]))); f = n // size
    a = a.reshape(size, f, size, f, 4).mean(axis=(1, 3))
    if normal:
        v = a[..., :3] * 2 - 1
        v /= np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-6)
        a[..., :3] = v * 0.5 + 0.5
    return a.reshape(-1, 4)


def bake(low, hi, name, size, outdir, ao_dist, extr, samples=16, margin=16, hires=2048):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = samples; sc.cycles.use_denoising = False
    sc.view_settings.view_transform = "Standard"
    if sc.world is None: sc.world = bpy.data.worlds.new("W")
    sc.world.light_settings.distance = ao_dist * K
    # cage: the low mesh pushed out along its smooth vertex normals, so rays start the same distance everywhere
    cage = low.copy(); cage.data = low.data.copy(); cage.name = "CAGE"
    bpy.context.collection.objects.link(cage)
    for v in cage.data.vertices: v.co = v.co + v.normal * extr * K
    cage.modifiers.clear()
    b = sc.render.bake
    b.use_selected_to_active = True; b.use_cage = True; b.cage_object = cage; b.max_ray_distance = 0.0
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
        img = _img(name + "_" + key, hires, nc)
        node.image = img
        bpy.ops.object.bake(type=typ)
        res[key] = np.array(img.pixels[:]).reshape(-1, 4)
        bpy.data.images.remove(img)
        print("BAKED", key)
    bpy.data.objects.remove(cage)
    c = res["Color"]; ao = res["AO"]
    c[:, :3] *= (0.45 + 0.55 * ao[:, :1]); c[:, 3] = 1.0
    out = {}
    for key in ("Normal", "Color", "Emission"):
        a = _down(res[key], size, normal=(key == "Normal")); a[:, 3] = 1.0
        img = _img(name + "_" + key + "_f", size, key == "Normal")
        img.pixels = a.ravel()
        p = os.path.join(outdir, "%s_%s.png" % (name, key))
        img.filepath_raw = p; img.file_format = "PNG"; img.save()
        out[key] = p
    return out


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


def scene_setup(extent, res):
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
    return cam


def shoot(cam, ctr, d, dist, path):
    cam.location = Vector(ctr) + Vector(d).normalized() * dist
    _look(cam, ctr)
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


def combine(paths, out_png, cols):
    ims = [np.array(bpy.data.images.load(t).pixels[:]) for t in paths]
    res = bpy.context.scene.render
    h, w = res.resolution_y, res.resolution_x
    ims = [i.reshape(h, w, 4) for i in ims]
    rows = [np.concatenate(ims[i:i + cols], axis=1) for i in range(0, len(ims), cols)]
    both = np.concatenate(rows[::-1], axis=0)       # image rows are bottom-up
    img = bpy.data.images.new("PV", w * cols, h * len(rows), alpha=False)
    img.pixels = both.ravel(); img.filepath_raw = out_png; img.file_format = "PNG"; img.save()
    for t in paths: os.remove(t)
    print("PREVIEW", out_png)


def preview(out_png, center, extent, views=None, res=(800, 800), dist_k=1.75):
    """Two views side by side: 3/4 front and game view (50 deg down from the front)."""
    cam = scene_setup(extent, res)
    if views is None:
        a = math.radians(50)
        views = [Vector((0.6, -1.0, 0.45)), Vector((0, -math.cos(a), math.sin(a)))]
    tmp = [shoot(cam, center, d, extent * dist_k, out_png.replace(".png", "_v%d.png" % i)) for i, d in enumerate(views)]
    combine(tmp, out_png, len(views))


def pipeline(name, build, P, bones, scale, size, outdir, disp, spec, quick, center, extent, ao_dist=0.25, extr=0.025, segm=1.0):
    clear()
    global SEGM
    SEGM = segm
    begin(1, scale, disp, spec); build(P)
    low = finish(name)
    smooth_low(low)
    print("TRIS", name, tris(low))
    if not quick:
        begin(3, scale, disp, spec); build(P)
        hi = finish(name + "_high")
        print("HIGH tris", tris(hi))
        uv(low, 0.009)
        paths = bake(low, hi, name, size, outdir, ao_dist, extr)
        bpy.data.objects.remove(hi)
        final_material(low, name, paths)
    arm = rig(low, bones(scale))
    if not quick:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(outdir, name + ".blend"))
        export(os.path.join(outdir, name + ".fbx"), low, arm)
    preview(os.path.join(outdir, name + ("_quick.png" if quick else "_preview.png")), center, extent)
