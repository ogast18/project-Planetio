# Hull kit for Planetio: hard-surface parts, procedural paint, atlas bake, FBX export.
# Model metres, front is -Y, model's left is +X, ground z = 0.
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "enemies"))
import eb2
from eb2 import _node, _link, _mix, _ramp, _math, _noise, _base, _bump, lin

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..")) + "/"
PARTS = []        # (group, kind, object)
GROUP = "Hull"


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True); PARTS.clear()


def group(g):
    global GROUP
    GROUP = g


def _add(bm, kind, flip_ok=True):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(kind); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(kind, me); bpy.context.collection.objects.link(o)
    PARTS.append((GROUP, kind, o))
    return o


def _bevel(bm, b, segs):
    if b <= 0: return
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=bm.verts, edges=bm.edges)
    ed = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(20)]
    bmesh.ops.bevel(bm, geom=ed, offset=b, segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True)


def plate(pts, kind, b=0.02, segs=1, sym=False):
    """Convex plate from any corner points. sym: also the copy mirrored over x."""
    for s in ((1, -1) if sym else (1,)):
        bm = bmesh.new()
        vs = [bm.verts.new((p[0] * s, p[1], p[2])) for p in pts]
        r = bmesh.ops.convex_hull(bm, input=vs)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        _bevel(bm, b, segs)
        _add(bm, kind)


def box(c, size, kind, b=0.02, rot=(0, 0, 0), top=(1, 1), shift=(0, 0), sym=False, segs=1):
    """Box by centre and full size; top = scale of the top face in x, y; shift moves the top face."""
    M = Euler([math.radians(a) for a in rot], "XYZ").to_matrix()
    pts = []
    for z in (-1, 1):
        for x in (-1, 1):
            for y in (-1, 1):
                sx, sy = (top if z > 0 else (1, 1)); dx, dy = (shift if z > 0 else (0, 0))
                p = Vector((x * size[0] / 2 * sx + dx, y * size[1] / 2 * sy + dy, z * size[2] / 2))
                pts.append(tuple(M @ p + Vector(c)))
    plate(pts, kind, b, segs, sym)


def prism(prof, x0, x1, kind, b=0.02, sym=False, segs=2, x1s=None):
    """Extrudes a convex (y, z) profile along x."""
    plate([(x, y, z) for x in (x0, x1) for (y, z) in prof], kind, b, segs, sym)


def lathe(c, axis, prof, kind, segs=24, caps=(True, True), sym=False):
    """prof: [(t along axis, radius)]."""
    for s in ((1, -1) if sym else (1,)):
        cc = Vector((c[0] * s, c[1], c[2])); ax = Vector((axis[0] * s, axis[1], axis[2])).normalized()
        u = ax.cross(Vector((0, 0, 1)));
        if u.length < 1e-4: u = ax.cross(Vector((0, 1, 0)))
        u.normalize(); v = ax.cross(u)
        bm = bmesh.new(); R = []
        for t, r in prof:
            R.append([bm.verts.new(cc + ax * t + (u * math.cos(2 * math.pi * k / segs) + v * math.sin(2 * math.pi * k / segs)) * r) for k in range(segs)])
        for a, b in zip(R, R[1:]):
            for k in range(segs):
                j = (k + 1) % segs; bm.faces.new((a[k], a[j], b[j], b[k]))
        if caps[0]: bm.faces.new(R[0])
        if caps[1]: bm.faces.new(R[-1][::-1])
        _add(bm, kind)


def tube(path, r, kind, segs=8, sym=False):
    for s in ((1, -1) if sym else (1,)):
        P = [Vector((p[0] * s, p[1], p[2])) for p in path]
        bm = bmesh.new(); R = []
        for i, p in enumerate(P):
            t = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized()
            u = t.cross(Vector((0, 0, 1)))
            if u.length < 1e-3: u = t.cross(Vector((0, 1, 0)))
            u.normalize(); v = t.cross(u)
            R.append([bm.verts.new(p + (u * math.cos(2 * math.pi * k / segs) + v * math.sin(2 * math.pi * k / segs)) * r) for k in range(segs)])
        for a, b in zip(R, R[1:]):
            for k in range(segs):
                j = (k + 1) % segs; bm.faces.new((a[k], a[j], b[j], b[k]))
        bm.faces.new(R[0]); bm.faces.new(R[-1][::-1])
        _add(bm, kind)


def bolts(pts, n, r=0.03, h=0.02, kind="steel", sym=False):
    for p in pts:
        lathe(p, n, [(0, r), (h * .6, r), (h, r * .6)], kind, 6, (False, True), sym)


def imported(fbx, names, kinds, bevel=0.02, smooth=(), keep=lambda nv: True):
    """The original chassis: every loose part of the named meshes, bevelled (or subdivided when its name is in `smooth`).
    kinds: material name -> paint kind, None drops the part."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=REPO + fbx)
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        if o.name.split(".")[0] not in names: continue
        me = o.data
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.transform(bm, matrix=o.matrix_world, verts=bm.verts)
        left = set(bm.faces)
        while left:
            stack = [left.pop()]; isl = [stack[0]]
            while stack:
                f = stack.pop()
                for v in f.verts:
                    for g in v.link_faces:
                        if g in left: left.remove(g); stack.append(g); isl.append(g)
            kind = kinds.get(me.materials[isl[0].material_index].name.split(".")[0])
            if kind is None: continue
            b2 = bmesh.new(); mp = {}
            for f in isl:
                for v in f.verts:
                    if v not in mp: mp[v] = b2.verts.new(v.co)
                b2.faces.new([mp[v] for v in f.verts])
            bmesh.ops.remove_doubles(b2, verts=b2.verts, dist=1e-4)
            if not keep(len(b2.verts)): b2.free(); continue
            bmesh.ops.recalc_face_normals(b2, faces=b2.faces)
            if o.name.split(".")[0] in smooth and len(b2.verts) > 60:
                q = _add(b2, kind); m = q.modifiers.new("s", "SUBSURF"); m.levels = 1
                dg = bpy.context.evaluated_depsgraph_get(); nm = bpy.data.meshes.new_from_object(q.evaluated_get(dg)); q.modifiers.clear(); q.data = nm
            else:
                _bevel(b2, bevel, 1); _add(b2, kind)
        bm.free()
    for o in new: bpy.data.objects.remove(o, do_unlink=True)


# ------------------------------------------------------------------ wheels, tracks
def tyre(c, s, R, w, rim, kind="tyre", lugs=0, depth=0.05, sweep=0.22, lug_w=0.16, segs=28):
    """Tyre around x at centre c. s = +1 when the outer face looks to +x. lugs = chevron bars per side (0 = road tyre)."""
    h = w / 2; r = R - (depth if lugs else 0.0)
    lathe(c, (s, 0, 0), [(-h * .86, rim), (-h, rim + (r - rim) * .35), (-h * .97, r - .05), (-h * .8, r), *([] if lugs else [(x * h, r - d) for x, d in ((-.5, 0), (-.46, .028), (-.36, .028), (-.32, 0), (.32, 0), (.36, .028), (.46, .028), (.5, 0))]), (h * .8, r), (h * .97, r - .05), (h, rim + (r - rim) * .35), (h * .86, rim)], kind, segs, (False, False))
    cx, cy, cz = c
    P = lambda x, a, q: (cx + x, cy + q * -math.cos(a), cz + q * math.sin(a))
    for side in (1, -1):
        for i in range(lugs):
            a0 = 2 * math.pi * (i + (0.5 if side < 0 else 0)) / lugs
            bm = bmesh.new(); V = []
            for (x, da) in ((0.02 * w, sweep), (h * .98, 0.0)):
                for e in (-.5, .5):
                    for q, k in ((r - .03, 1.15), (R if x < h * .9 else R - .025, .8)):
                        V.append(bm.verts.new(P(side * x, a0 + da + e * lug_w * k, q)))
            # V: inner(e-: lo,hi; e+: lo,hi), outer(...)
            q = lambda *i_: bm.faces.new([V[j] for j in i_])
            q(1, 3, 7, 5); q(0, 1, 5, 4); q(2, 3, 7, 6); q(0, 1, 3, 2); q(4, 5, 7, 6)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            ctr = Vector(P(side * h * .5, a0 + sweep / 2, r - .05))
            if sum((f.calc_center_median() - ctr).dot(f.normal) for f in bm.faces) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
            me = bpy.data.meshes.new("lug"); bm.to_mesh(me); bm.free()
            o = bpy.data.objects.new("lug", me); bpy.context.collection.objects.link(o); PARTS.append((GROUP, "tread", o))


def rimset(c, s, w, rim, kind="rim", dish=0.06, hub=0.09, nb=6, hubk="dark", cap=0.03, segs=20):
    h = w / 2; X = (s, 0, 0)
    lathe(c, X, [(h * .86 + .01, rim + .012), (h * .86 + .025, rim - .02), (h * .86 - dish, rim - .07), (h * .86 - dish - .01, hub + .02)], kind, segs, (False, False))
    lathe(c, X, [(h * .86 - dish - .015, hub + .03), (h * .86 + cap * .6, hub), (h * .86 + cap, hub * .65)], hubk, 12, (False, True))
    lathe(c, X, [(-h * .86, rim + .012), (-h * .7, rim * .5)], "dark", segs, (False, True))
    rr = (hub + rim - .04) / 2
    bolts([(c[0] + s * (h * .86 - dish - .012), c[1] + rr * math.cos(a), c[2] + rr * math.sin(a)) for a in (2 * math.pi * k / nb for k in range(nb))], X, .026, .035, "steel")


def belt(cx, width, ay=1.55, rad=0.55, thick=0.06, links=48, arc=12):
    """Track belt: outer face = tiled tread (own material), edges and inside = atlas. Returns the tread object."""
    path = []
    for k in range(arc + 1): a = math.pi / 2 + math.pi * k / arc; path.append((-ay + rad * math.cos(a), rad + rad * math.sin(a), math.cos(a), math.sin(a)))
    for k in range(arc + 1): a = -math.pi / 2 + math.pi * k / arc; path.append((ay + rad * math.cos(a), rad + rad * math.sin(a), math.cos(a), math.sin(a)))
    n = len(path); L = [0.0]
    for i in range(n): p, q = path[i], path[(i + 1) % n]; L.append(L[-1] + math.hypot(q[0] - p[0], q[1] - p[1]))
    x0, x1 = cx - width / 2, cx + width / 2; e = .03
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new("UVMap")
    ring = lambda x, d: [bm.verts.new((x, p[0] - p[2] * d, p[1] - p[3] * d)) for p in path]
    A, B = ring(x0 + e, 0), ring(x1 - e, 0)
    for i in range(n):
        j = (i + 1) % n
        f = bm.faces.new((A[i], A[j], B[j], B[i])); f.normal_update()
        uv = {A[i]: (0, L[i]), A[j]: (0, L[i + 1]), B[j]: (1, L[i + 1]), B[i]: (1, L[i])}
        for l in f.loops: u, v = uv[l.vert]; l[uvl].uv = (u, v / L[-1] * links)
        out = Vector((0, path[i][2] + path[j][2], path[i][3] + path[j][3]))
        if f.normal.dot(out) < 0: f.normal_flip()
    me = bpy.data.meshes.new("TreadBand"); bm.to_mesh(me); bm.free()
    tread = bpy.data.objects.new("TreadBand", me); bpy.context.collection.objects.link(tread)
    for p in me.polygons: p.use_smooth = True
    for s in (0, 1):      # shoulder + side wall + inner lip
        bm = bmesh.new(); xo, xi = (x0, x0 + e) if s == 0 else (x1, x1 - e); xin = x0 + .09 if s == 0 else x1 - .09
        rs = [ring(xi, 0), ring(xo, e), ring(xo, thick), ring(xin, thick)]
        for a, b in zip(rs, rs[1:]):
            for i in range(n):
                j = (i + 1) % n; f = bm.faces.new((a[i], a[j], b[j], b[i])); f.normal_update()
        me = bpy.data.meshes.new("belt"); 
        for f in bm.faces:      # out = away from the belt's solid middle line
            c = f.calc_center_median(); i = min(range(n), key=lambda q: (path[q][0] - c.y) ** 2 + (path[q][1] - c.z) ** 2)
            core = Vector(((x0 + .06) if s == 0 else (x1 - .06), path[i][0] - path[i][2] * thick * .6, path[i][1] - path[i][3] * thick * .6))
            if f.normal.dot(c - core) < 0: f.normal_flip()
        bm.to_mesh(me); bm.free()
        o = bpy.data.objects.new("belt", me); bpy.context.collection.objects.link(o); PARTS.append((GROUP, "tyre", o))
    return tread


def tread_texture(path, style, size=128):
    """One link: colour and normal, tiled along v."""
    v, u = np.mgrid[0:size, 0:size] / size
    rng = np.random.default_rng(3); sm = lambda a: np.clip(a, 0, 1)
    bar = lambda x, lo, hi, e=.05: sm((x - lo) / e) * sm((hi - x) / e)
    U = np.abs(u - .5) * 2
    if style == 1: h = .35 * bar(v, .06, .94) + .55 * bar(v, .3, .7) * bar(u, .04, .96)
    elif style == 2:
        c = (v + .28 * U) % 1.0
        h = .3 * bar(v, .03, .97) + .7 * bar(c, .22, .68, .06) * bar(u, .03, .97) * (1 - bar(U, -.1, .07, .03))
    else:
        h = .25 * bar(v, .03, .97) + .75 * bar(v, .12, .36, .05) * bar(u, .02, .98) + .75 * bar(v, .6, .84, .05) * bar(u, .02, .98)
        h = np.maximum(h, .9 * bar(U, -.2, .12, .04) * bar(v, .2, .76)); h = np.maximum(h, .6 * bar(U, .8, .98, .04) * bar(v, .3, .66))
    f = np.fft.fft2(rng.random((size, size))); k = np.hypot(np.fft.fftfreq(size)[:, None], np.fft.fftfreq(size)[None]) * size
    nz = np.real(np.fft.ifft2(f * np.exp(-(k / 18) ** 2))); nz = (nz - nz.min()) / (nz.max() - nz.min())
    lo, hi, edge, dust = [np.array(x) for x in ((.10, .10, .105), {1: (.30, .30, .31), 2: (.27, .27, .28), 3: (.40, .40, .42)}[style], (.66, .66, .68), (.42, .34, .24))]
    t = sm(h)[..., None]; col = lo * (1 - t) + hi * t
    top = sm((h - .8) / .15)[..., None] * (nz > .52)[..., None] * .3; col = col * (1 - top) + edge * top
    d = (sm(1 - h * 1.6) * .55 * (.4 + nz))[..., None]; col = col * (1 - d) + dust * d
    col *= (.85 + .3 * nz)[..., None]
    g = lambda a, ax: (np.roll(a, -1, ax) - np.roll(a, 1, ax))
    n = np.dstack((-g(h, 1) * 2.2, -g(h, 0) * 2.2, np.ones_like(h))); n /= np.linalg.norm(n, axis=2, keepdims=True)
    for suffix, a in (("Color", sm(col)), ("Normal", n * .5 + .5)):
        im = bpy.data.images.new(suffix, size, size, alpha=False)
        if suffix == "Normal": im.colorspace_settings.name = "Non-Color"
        im.pixels = np.dstack((a, np.ones_like(h))).ravel(); im.filepath_raw = path + "_" + suffix + ".png"; im.file_format = "PNG"; im.save()


# ------------------------------------------------------------------ paint
# (metallic, smoothness) of the parts that are not painted armour; everything else is slightly shiny paint
SHINE = {"steel": (1, .7), "rim": (1, .7), "barrel": (1, .7), "dark": (.7, .5), "armor2": (.7, .5), "deck": (.7, .5),
         "tyre": (0, .2), "tread": (0, .2), "bore": (0, .15), "inside": (0, .15), "glass": (.9, .95)}


def paint(name, a, b=None, wear=(0.62, 0.63, 0.65), edge=0.9, chips=0.5, scratch=0.5, dust=0.35, dust_h=0.9, spin=False,
          rough=0.5, seams=(), hazard=None, emit=None, grain=3.0, metal=None, gloss=None):
    sm, sg = SHINE.get(name, (0, .6) if emit else (.55, .62))
    metal, gloss = sm if metal is None else metal, sg if gloss is None else gloss
    m, nt, bs, tcn = _base(name); tc = tcn.outputs["Object"]
    a, b, wear = lin(a), lin(b or tuple(x * .82 for x in a)), lin(wear)
    gr = _ramp(nt, _noise(nt, tc, grain, 6), ((.35, 0), (.65, 1)))
    col = _mix(nt, gr, a, b)
    # mask (R metallic, G smoothness) follows the colour's own node masks; the grain keeps clean parts from looking flat
    v = 0 if emit else .08; mk = _mix(nt, gr, (metal, gloss - v, 1), (metal, gloss + v, 1))
    sp = _node(nt, "ShaderNodeSeparateXYZ"); nt.links.new(tc, sp.inputs[0]); ax = {c: sp.outputs[c] for c in "XYZ"}
    if hazard:
        s = _math(nt, "FRACT", _math(nt, "MULTIPLY", _math(nt, "ADD", _math(nt, "ADD", ax["X"], ax["Y"]), ax["Z"]), hazard[1]))
        col = _mix(nt, _ramp(nt, s, ((.48, 0), (.52, 1))), col, lin(hazard[0]))
    h = 0.0
    for c, v in seams:
        x = _math(nt, "ABSOLUTE", ax[c]) if c == "X" else ax[c]
        g = _ramp(nt, _math(nt, "ABSOLUTE", _math(nt, "SUBTRACT", x, v)), ((.007, 1), (.013, 0)))
        col = _mix(nt, _math(nt, "MULTIPLY", g, .75), col, (.01, .01, .012)); h = _math(nt, "SUBTRACT", h, g)
    if emit is None:
        bv = _node(nt, "ShaderNodeBevel", samples=6); bv.inputs["Radius"].default_value = .028
        ge = _node(nt, "ShaderNodeNewGeometry"); dt = _node(nt, "ShaderNodeVectorMath", operation="DOT_PRODUCT")
        nt.links.new(bv.outputs[0], dt.inputs[0]); nt.links.new(ge.outputs["True Normal"], dt.inputs[1])
        em = _ramp(nt, _math(nt, "SUBTRACT", 1.0, dt.outputs["Value"]), ((.012, 0), (.09, 1)))
        em = _math(nt, "MULTIPLY", em, _ramp(nt, _noise(nt, tc, 9, 6, .65), ((.36, .1), (.56, 1))))
        mask = _math(nt, "MULTIPLY", em, edge)
        if chips: mask = _math(nt, "MAXIMUM", mask, _ramp(nt, _noise(nt, tc, 6, 8, .72), ((.645, 0), (.665, chips))))
        if scratch:
            for sc in ((1.5, 30, 30), (30, 1.5, 30)):
                mp = _node(nt, "ShaderNodeMapping"); mp.inputs["Scale"].default_value = sc; nt.links.new(tc, mp.inputs["Vector"])
                mask = _math(nt, "MAXIMUM", mask, _ramp(nt, _noise(nt, mp.outputs[0], 1.6, 2), ((.71, 0), (.725, scratch))))
        col = _mix(nt, mask, col, wear)
        if metal: mk = _mix(nt, mask, mk, (1.0, .75, 1))     # bare metal shows through; worn rubber stays rubber
        if dust:
            n = _ramp(nt, _noise(nt, tc, 5, 7, .62), ((.4, .25), (.65, 1)))
            if not spin:
                mr = _node(nt, "ShaderNodeMapRange"); mr.inputs["From Max"].default_value = dust_h; mr.inputs["To Min"].default_value = 1.0; mr.inputs["To Max"].default_value = .12
                nt.links.new(ax["Z"], mr.inputs["Value"]); n = _math(nt, "MULTIPLY", n, mr.outputs["Result"])
            col = _mix(nt, _math(nt, "MULTIPLY", n, dust), col, lin((.60, .49, .35)))
            # doubled: the colour's dust is faint, but even a thin layer must kill the shine (glass keeps its mirror look)
            if name != "glass": mk = _mix(nt, _math(nt, "MULTIPLY", n, dust * 2, clamp=True), mk, (0, .12, 1))
        h = _math(nt, "ADD", h, _math(nt, "MULTIPLY", _noise(nt, tc, 16, 3), .12))
        _bump(nt, bs, h, .8, .012)
    else:
        bs.inputs["Emission Color"].default_value = lin(emit) + (1,); bs.inputs["Emission Strength"].default_value = 1.0
    mk.node.name = "MASK"      # unlinked, so the normal bake ignores it
    _link(nt, bs.inputs["Base Color"], col); bs.inputs["Roughness"].default_value = rough
    return m


# ------------------------------------------------------------------ assemble, bake, export
def _tris(me): return sum(len(p.vertices) - 2 for p in me.polygons)


def assemble(spec, name):
    """Joins every group; wheels and other moving groups are pushed apart in x so their AO does not see the hull.
    Hidden faces (inside another closed part of the same group) are removed."""
    T = {}
    for g, k, o in PARTS:
        me = o.data; T[o] = (BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(p.vertices) for p in me.polygons]),
                             Vector([min(v.co[i] for v in me.vertices) for i in range(3)]), Vector([max(v.co[i] for v in me.vertices) for i in range(3)]))
    closed = {}
    for g, k, o in PARTS:
        bm = bmesh.new(); bm.from_mesh(o.data); closed[o] = all(len(e.link_faces) == 2 for e in bm.edges); bm.free()
    for g, k, o in PARTS:
        oth = [T[q] for g2, k2, q in PARTS if q is not o and g2 == g and closed[q]]
        bm = bmesh.new(); bm.from_mesh(o.data); dele = []
        def inside(p): return any(all(lo[i] < p[i] < hi[i] for i in range(3)) and eb2._inside(t, p) for t, lo, hi in oth)
        for f in bm.faces:
            c = f.calc_center_median(); n = f.normal * 1e-3
            if inside(c + n) and all(inside(v.co + (c - v.co) * .02 + n) for v in f.verts): dele.append(f)
        bmesh.ops.delete(bm, geom=dele, context="FACES"); bm.to_mesh(o.data); bm.free()
    mats = {k: paint(k, **spec[k]) for k in {k for _, k, _ in PARTS}}
    groups = []
    for g, _, _ in PARTS:
        if g not in groups: groups.append(g)
    for g, k, o in PARTS:
        at = o.data.attributes.new("grp", "INT", "FACE"); at.data.foreach_set("value", [groups.index(g)] * len(o.data.polygons))
        o.data.materials.clear(); o.data.materials.append(mats[k])
        for p in o.data.polygons: p.material_index = 0; p.use_smooth = True
        off = 0 if g == "Hull" else 12 * groups.index(g)
        for v in o.data.vertices: v.co.x += off
        for l in list(o.data.uv_layers): o.data.uv_layers.remove(l)
    bpy.ops.object.select_all(action="DESELECT")
    for _, _, o in PARTS: o.select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0][2]; bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name; PARTS.clear()
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(40))
    m = o.modifiers.new("wn", "WEIGHTED_NORMAL"); m.keep_sharp = True
    for m in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=m.name)
    return o, groups


def unwrap(o):
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=0.0, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.select_all(action="SELECT"); bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(margin=0.006, rotate=True, shape_method="AABB")
    bpy.ops.object.mode_set(mode="OBJECT"); o.data.uv_layers[0].name = "UVMap"


def bake(o, size, out, hi=2, shipped=None):
    """shipped: (groups, .blend) of a model already in the game: only its colours change, so its UVs, normals and mesh stay."""
    if shipped: shipped_uvs(o, *shipped); bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    else: unwrap(o)
    sc = bpy.context.scene; sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 12; sc.cycles.use_denoising = False
    sc.world = sc.world or bpy.data.worlds.new("W"); sc.world.light_settings.distance = .35
    b = sc.render.bake; b.use_selected_to_active = False; b.margin = 10; b.margin_type = "EXTEND"; b.use_clear = True; b.normal_space = "TANGENT"
    b.use_pass_direct = False; b.use_pass_indirect = False; b.use_pass_color = True
    R = {}
    for key, typ in (("Normal", "NORMAL"), ("Color", "DIFFUSE"), ("AO", "AO"), ("Emission", "EMIT")):
        img = bpy.data.images.new(key, size * hi, size * hi, alpha=False)
        if key == "Normal": img.colorspace_settings.name = "Non-Color"
        for ms in o.material_slots:
            nt = ms.material.node_tree; nd = nt.nodes.get("BAKE") or nt.nodes.new("ShaderNodeTexImage"); nd.name = "BAKE"; nd.image = img; nt.nodes.active = nd
        bpy.ops.object.bake(type=typ); R[key] = np.array(img.pixels[:]).reshape(-1, 4); bpy.data.images.remove(img); print("BAKED", key, flush=True)
    R["Color"][:, :3] *= (.4 + .6 * R["AO"][:, :1]); paths = {}
    for key, s in (("Normal", size), ("Color", size), ("Emission", size // 4)):
        if shipped and key == "Normal": continue
        a = eb2._down(R[key].copy(), s, key == "Normal"); a[:, 3] = 1
        img = bpy.data.images.new(key + "f", s, s, alpha=False)
        if key == "Normal": img.colorspace_settings.name = "Non-Color"
        img.pixels = a.ravel(); paths[key] = img.filepath_raw = out + "_" + key + ".png"; img.file_format = "PNG"; img.save()
    return paths


def shipped_uvs(o, groups, blend):
    """Copies the atlas UVs of the shipped model onto the rebuilt one. Unwrapping again does not repeat them:
    the face order changes between runs, so the islands get packed differently."""
    me = o.data; grp = np.zeros(len(me.polygons), np.int32); me.attributes["grp"].data.foreach_get("value", grp)
    with bpy.data.libraries.load(REPO + blend) as (src, dst): dst.objects = list(src.objects)
    objs = sorted((q for q in dst.objects if q and q.type == "MESH"), key=lambda q: q.name); used = set()
    uv = me.uv_layers.new(name="UVMap").data
    centre = lambda m, faces: sum((m.vertices[i].co for i in {i for p in faces for i in p.vertices}), Vector()) / len({i for p in faces for i in p.vertices})
    def match(mine, m):
        faces = [p for p in m.polygons if not m.materials[p.material_index].name.endswith("_Tread")]   # tiled, not in the atlas
        if len(faces) != len(mine): return None
        off = centre(me, mine) - centre(m, faces)      # groups are pushed apart in x for the bake
        t = KDTree(len(faces))
        for k, q in enumerate(faces): t.insert(q.center + off, k)
        t.balance(); R = {}
        for p in mine:
            for _, k, _ in t.find_range(p.center, 2e-3):
                q = faces[k]
                if len(q.vertices) != len(p.vertices) or q.normal.dot(p.normal) < .99: continue
                qv = [m.vertices[i].co + off for i in q.vertices]
                near = [min(range(len(qv)), key=lambda j: (qv[j] - me.vertices[i].co).length_squared) for i in p.vertices]
                if all((qv[j] - me.vertices[i].co).length < 2e-3 for i, j in zip(p.vertices, near)):
                    for li, j in zip(p.loop_indices, near): R[li] = m.uv_layers["UVMap"].data[q.loop_start + j].uv.copy()
                    break
            else: return None
        return R
    for g in np.unique(grp):
        mine = [p for p in me.polygons if grp[p.index] == g]
        # identical twins (tracks, fuel capsules) have their own islands: try the object named after the group first
        cand = sorted(objs, key=lambda q: not q.name.endswith(groups[g]))
        m, found = next(((q.data, r) for q in cand if q.data not in used for r in [match(mine, q.data)] if r), (None, None))
        assert found, f"{blend}: group {g} does not match the rebuilt geometry"
        used.add(m)
        for li, v in found.items(): uv[li].uv = v


def bake_mask(o, groups, size, out, blend):
    """Unity metallic-smoothness map (RGB metallic, A smoothness) in the shipped UV layout, at half the colour's size."""
    shipped_uvs(o, groups, blend); s = size // 2
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    img = bpy.data.images.new("Mask", s * 2, s * 2, alpha=False); img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(np.tile(np.array((0, .3, 0, 1), np.float32), (s * 2) ** 2))      # outside the islands
    for ms in o.material_slots:
        nt = ms.material.node_tree; nd = nt.nodes.new("ShaderNodeTexImage"); nd.image = img; nt.nodes.active = nd
        em = nt.nodes.new("ShaderNodeEmission"); nt.links.new(nt.nodes["MASK"].outputs[2], em.inputs["Color"])
        nt.links.new(em.outputs[0], next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL").inputs[0])
    sc = bpy.context.scene; sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 8; sc.cycles.use_denoising = False
    b = sc.render.bake; b.use_selected_to_active = False; b.margin = 10; b.margin_type = "EXTEND"; b.use_clear = False
    bpy.ops.object.bake(type="EMIT")
    a = eb2._down(np.array(img.pixels[:]).reshape(-1, 4), s)[:, [0, 0, 0, 1]]
    t = np.clip((a - .08) / .64, 0, 1); a = a * .3 + t * t * (3 - 2 * t) * .7      # more contrast: paint shinier, dust duller (the baked values alone look matt from the game's camera)
    img = bpy.data.images.new("Maskf", s, s, alpha=True); img.colorspace_settings.name = "Non-Color"
    img.alpha_mode = "CHANNEL_PACKED"      # alpha is data: RGB must survive where it is low
    img.pixels = a.ravel(); img.filepath_raw = out + "_Mask.png"; img.file_format = "PNG"; img.save()


def split(o, groups, pivots, mirror, share):
    """One object per group with its origin at pivots[group]. mirror: new -> source (flipped over x).
    share: new -> source (same mesh, other pivot)."""
    R = {}
    for i, g in enumerate(groups):
        bm = bmesh.new(); bm.from_mesh(o.data); lay = bm.faces.layers.int["grp"]
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[lay] != i], context="FACES")
        off = Vector((0 if g == "Hull" else 12 * i, 0, 0)) + Vector(pivots.get(g, (0, 0, 0)))
        bmesh.ops.translate(bm, vec=-off, verts=bm.verts)
        me = o.data.copy(); me.name = g; bm.to_mesh(me); bm.free()
        q = bpy.data.objects.new(g, me); bpy.context.collection.objects.link(q); q.location = pivots.get(g, (0, 0, 0)); R[g] = q
    for new, src in mirror.items():
        me = R[src].data.copy(); me.name = new
        me.transform(Matrix.Scale(-1, 4, (1, 0, 0))); me.flip_normals()
        q = bpy.data.objects.new(new, me); bpy.context.collection.objects.link(q); q.location = pivots[new]; R[new] = q
    for new, src in share.items():
        q = bpy.data.objects.new(new, R[src].data); bpy.context.collection.objects.link(q); q.location = pivots[new]; R[new] = q
    return R


def final_mat(name, paths):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; bs = nt.nodes["Principled BSDF"]
    def tx(p, nc=False):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(p)
        if nc: n.image.colorspace_settings.name = "Non-Color"
        return n.outputs["Color"]
    nt.links.new(tx(paths["Color"]), bs.inputs["Base Color"]); nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tx(paths["Normal"], True), nm.inputs["Color"]); nt.links.new(nm.outputs[0], bs.inputs["Normal"])
    if "Emission" in paths: nt.links.new(tx(paths["Emission"]), bs.inputs["Emission Color"]); bs.inputs["Emission Strength"].default_value = 1.5
    bs.inputs["Roughness"].default_value = .6
    return m


def empty(n, loc, parent=None):
    e = bpy.data.objects.new(n, None); bpy.context.collection.objects.link(e); e.empty_display_size = .2
    e.location = loc
    if parent: parent_to(e, parent)
    return e


def parent_to(c, p):
    bpy.context.view_layer.update(); w = c.matrix_world.copy(); c.parent = p; c.matrix_parent_inverse = Matrix(); c.matrix_local = p.matrix_world.inverted() @ w


def export(fbx, root):
    bpy.ops.object.select_all(action="DESELECT"); root.select_set(True)
    for c in root.children_recursive: c.select_set(True)
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="Y", axis_up="Z",
                             bake_space_transform=False, object_types={"EMPTY", "MESH"}, bake_anim=False, mesh_smooth_type="OFF", use_mesh_modifiers=False)


def shots(png, ctr, ext, dirs, res=(760, 560), samples=24):
    sc = bpy.context.scene; sc.render.engine = "CYCLES"; sc.cycles.samples = samples; sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = res; sc.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("PW"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.55, .62, .72, 1); w.node_tree.nodes["Background"].inputs[1].default_value = .7
    bpy.ops.mesh.primitive_plane_add(size=400); g = bpy.data.materials.new("G"); g.use_nodes = True
    g.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.45, .33, .2, 1); bpy.context.active_object.data.materials.append(g); gp = bpy.context.active_object
    bpy.ops.object.light_add(type="SUN", rotation=(math.radians(45), 0, math.radians(-35))); sun = bpy.context.active_object; sun.data.energy = 3.2; sun.data.angle = .05
    bpy.ops.object.camera_add(); cam = bpy.context.active_object; cam.data.lens = 50; sc.camera = cam
    P = []
    for i, d in enumerate(dirs):
        cam.location = Vector(ctr) + Vector(d).normalized() * ext; eb2._look(cam, ctr)
        sc.render.filepath = png[:-4] + f"_{i}.png"; bpy.ops.render.render(write_still=True); P.append(sc.render.filepath)
    for q in (gp, sun, cam): bpy.data.objects.remove(q)
    return P
