# Turns the boulder-pile cave mouths into one eroded rock mass with a rough tunnel behind it.
#
#   blender -b --factory-startup -P cave_mouth.py -- <dir with the ORIGINAL CaveMouth*.fbx> <output dir>
#
# The input must be the original boulder-pile FBX files (git history), not this script's own output:
# the new shape is grown from them, and the _col_ objects are copied over unchanged.
# Blender space: z up, the threshold is at the origin, enemies walk out towards -y.
import bpy, bmesh, math, sys
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree

IN, OUT = sys.argv[sys.argv.index("--") + 1:][:2]

# a, b: half width and height of the tunnel arch. lip: where the roof starts in the middle (it curves
# forward by `bite` towards the walls). side: height the side walls are cut down to beside the mouth.
# end: back of the lining. cx, cz, cy: the walking corridor no rock may enter. tris: (normal, _Low).
CAVES = {
    "CaveMouth": dict(a=1.80, b=3.15, lip=3.9, bite=0.8, side=1.6, end=6.4, cx=1.5, cz=2.6, cy=5.0, tris=(3450, 990), seed=3.1),
    "CaveMouthBig": dict(a=2.65, b=4.95, lip=4.3, bite=0.9, side=2.3, end=7.4, cx=2.2, cz=4.2, cy=6.0, tris=(4450, 1390), seed=11.7),
}


def smoothstep(a, b, x):
    t = min(max((x - a) / (b - a), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def nz(p, scale, seed):
    return noise.noise(p * scale + Vector((seed, seed * 1.7, seed * 2.3)))


def lip_y(c, x):
    """Where the roof starts above x: furthest back in the middle, like a bite."""
    return max(c["lip"] - c["bite"] * (x / c["a"]) ** 2, 2.2)


def front_y(c, x):
    """Where the lining starts above x: just behind the lip, so its edge is buried in the roof."""
    return lip_y(c, x) + 0.55


def new_object(name, verts, faces):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    return ob


def apply_modifier(ob, kind, **settings):
    mod = ob.modifiers.new(kind, kind)
    for key, value in settings.items():
        setattr(mod, key, value)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=mod.name)


def remesh(ob, size):
    apply_modifier(ob, 'REMESH', mode='VOXEL', voxel_size=size, adaptivity=0.0)


def keep_big_parts(ob, smallest):
    """Drops inner cavities (negative volume) and crumbs left over by remeshing and carving."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    seen, doomed = set(), []
    for start in bm.verts:
        if start in seen:
            continue
        part, stack = [], [start]
        seen.add(start)
        while stack:
            v = stack.pop()
            part.append(v)
            for e in v.link_edges:
                o = e.other_vert(v)
                if o not in seen:
                    seen.add(o)
                    stack.append(o)
        faces = {f for v in part for f in v.link_faces}
        volume = sum(f.verts[0].co.dot(f.verts[i].co.cross(f.verts[i + 1].co))
                     for f in faces for i in range(1, len(f.verts) - 1)) / 6
        if volume < smallest:
            doomed += part
    bmesh.ops.delete(bm, geom=doomed, context='VERTS')
    bm.to_mesh(ob.data)
    bm.free()


def move_along_normals(ob, amount):
    normals = [n.vector.copy() for n in ob.data.vertex_normals]
    for v, n in zip(ob.data.vertices, normals):
        v.co += n * amount


def blob(verts, faces, centre, radii, seed):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
    base = len(verts)
    bm.verts.index_update()
    for v in bm.verts:
        d = 1 + 0.3 * nz(v.co, 1.7, seed)
        verts.append(Vector(centre) + Vector((v.co.x * radii[0], v.co.y * radii[1], v.co.z * radii[2])) * d)
    faces += [[base + v.index for v in f.verts] for f in bm.faces]
    bm.free()


def arch(t, a, b):
    """Point on the tunnel section, t = 0 (right foot) .. pi (left foot). A squarish arch."""
    c, s = math.cos(t), max(math.sin(t), 0.0)
    return math.copysign(abs(c) ** 0.5, c) * a, s ** 0.5 * b


def skirt(ob, seed, carve_x):
    """A talus foot around the mass: a low solid that falls from 0.55 m at the rock to under the sand."""
    me = ob.data
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
    xs = [v.co.x for v in me.vertices]
    ys = [v.co.y for v in me.vertices]
    step = 0.12
    gx = np.arange(min(xs) - 1.2, max(xs) + 1.2, step)
    gy = np.arange(min(ys) - 1.2, max(ys) + 1.2, step)
    inside = np.zeros((len(gx), len(gy)), bool)
    for i, x in enumerate(gx):
        for j, y in enumerate(gy):
            hit = tree.ray_cast(Vector((x, y, 30)), Vector((0, 0, -1)))[0]
            inside[i, j] = hit is not None and hit.z > 0.2
    edge = inside & ~(np.roll(inside, 1, 0) & np.roll(inside, -1, 0) & np.roll(inside, 1, 1) & np.roll(inside, -1, 1))
    ei, ej = np.nonzero(edge)
    points = np.stack([gx[ei], gy[ej]], 1)
    height = np.full(inside.shape, -1.0)
    for i, x in enumerate(gx):
        d = np.sqrt(((points[None] - np.stack([np.full(len(gy), x), gy], 1)[:, None]) ** 2).sum(2).min(1))
        for j, y in enumerate(gy):
            p = Vector((x, y, 0))
            front = 1 - smoothstep(0.5, 1.5, y)  # behind that the mouth stands in a rock slope, not on sand
            width = (0.7 + 0.4 * nz(p, 0.9, seed) + 0.2 * nz(p, 2.3, seed)) * front
            dist = 0.0 if inside[i, j] else d[j]
            if front > 0.05 and dist <= width:
                height[i, j] = -0.2 + 0.75 * (1 - dist / width) ** 1.4 + 0.08 * nz(p, 2.8, seed)

    verts, faces, index = [], [], {}

    def vert(i, j, top):
        if (i, j, top) not in index:
            index[i, j, top] = len(verts)
            around = [h for h in height[max(i - 1, 0):i + 1, max(j - 1, 0):j + 1].flat if h > -1]
            z = sum(around) / len(around) if top else -0.4
            verts.append((gx[i] - step / 2, gy[j] - step / 2, z))
        return index[i, j, top]

    cells = height > -1
    for i, j in zip(*np.nonzero(cells)):
        corners = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
        faces.append([vert(*c, True) for c in corners])
        faces.append([vert(*c, False) for c in corners[::-1]])
        for k, (di, dj) in enumerate(((0, -1), (1, 0), (0, 1), (-1, 0))):
            ni, nj = i + di, j + dj
            if 0 <= ni < len(gx) and 0 <= nj < len(gy) and cells[ni, nj]:
                continue
            p, q = corners[k], corners[(k + 1) % 4]
            faces.append([vert(*p, False), vert(*q, False), vert(*q, True), vert(*p, True)])

    # Lumps half buried in the foot.
    for k in range(0, len(points), 9):
        x, y = points[k]
        p = Vector((x, y, 0))
        out = Vector((x, y - 3, 0)).normalized() * (0.15 + 0.25 * abs(nz(p, 4.1, seed)))
        if (abs(x + out.x) < carve_x + 0.5 and y < 3) or y > 0.8:
            continue
        r = 0.2 + 0.2 * abs(nz(p, 3.3, seed))
        blob(verts, faces, p + out + Vector((0, 0, 0.08)), (r, r, r * 0.75), seed + k)
    return verts, faces


def build_rock(source, c):
    a, b, end, seed = c["a"], c["b"], c["end"], c["seed"]
    verts = [source.matrix_world @ v.co for v in source.data.vertices]
    faces = [list(p.vertices) for p in source.data.polygons if p.material_index == 0]
    # A thick collar around the tunnel, so the lining is buried in solid rock on every side.
    for k in range(15):
        x, z = arch(math.pi * k / 14, a + 0.65, b + 0.65)
        y = lip_y(c, x) + 0.25
        while y < end + 0.9:
            blob(verts, faces, (x, y, z), (0.8, 0.75, 0.75), seed + k + y)
            y += 0.65
    # Rock feet along both sides of the floor shadow, to hide its side edges.
    for k, y in enumerate(np.arange(-1.0, 3.0, 0.55)):
        for side in (-1, 1):
            p = Vector((side, y, 0))
            r = 0.55 + 0.2 * nz(p, 1.3, seed + 80)
            blob(verts, faces, (side * (a + 0.75 + 0.25 * nz(p, 0.9, seed + 81)), y, 0.05),
                 (r, r, r * (0.9 + 0.7 * smoothstep(-0.5, 1.5, y))), seed + 90 + k + side)
    # A plug behind the tunnel, so no gap between the old boulders opens onto its back.
    for x in (-0.6, 0.6):
        blob(verts, faces, (x * a, end + 1.0, b * 0.4), (a * 0.8, 1.0, b * 0.75), seed + x)
    ob = new_object("work", verts, faces)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    bmesh.ops.holes_fill(bm, edges=bm.edges, sides=0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()

    # Fuse the boulders: grow, remesh, shrink. Crevices narrower than twice the growth close up.
    remesh(ob, 0.12)
    move_along_normals(ob, 0.22)
    remesh(ob, 0.12)
    keep_big_parts(ob, 0.3)
    move_along_normals(ob, -0.2)

    v2, f2 = skirt(ob, seed, a)
    mass = [v.co.copy() for v in ob.data.vertices]
    mass_faces = [list(p.vertices) for p in ob.data.polygons]
    n = len(mass)
    # A second copy lower down, so the rock walls go on into the ground.
    ob2 = new_object("fused", mass + [v - Vector((0, 0, 0.3)) for v in mass] + v2,
                     mass_faces + [[n + i for i in f] for f in mass_faces] + [[2 * n + i for i in f] for f in f2])
    bpy.data.objects.remove(ob)
    ob = ob2
    remesh(ob, 0.11)
    keep_big_parts(ob, 0.02)
    apply_modifier(ob, 'SMOOTH', factor=0.6, iterations=14)

    # Erosion: bulges, ledges of harder layers, broken blocks with grooves between them, small chips.
    normals = [n.vector.copy() for n in ob.data.vertex_normals]
    for v, n in zip(ob.data.vertices, normals):
        p = v.co.copy()
        foot = 0.3 + 0.7 * smoothstep(0.0, 1.0, p.z)
        bulge = 0.30 * nz(p, 0.6, seed) + 0.17 * nz(p, 1.25, seed + 5)
        warp = Vector((nz(p, 0.8, seed + 1), nz(p, 0.8, seed + 2), nz(p, 0.8, seed + 3))) * 0.45
        q = p + warp
        d = noise.voronoi(Vector((q.x * 0.85, q.y * 0.85, q.z * 1.25)) + Vector((seed, 0, 0)))[0]
        groove = 0.34 * (min(d[1] - d[0], 0.3) - 0.2)
        chips = 0.07 * (0.5 - abs(nz(p, 2.4, seed + 7)) * 2) + 0.025 * nz(p, 5.0, seed)
        offset = n * (bulge + groove + chips) * foot
        layer = math.sin(p.z * 5.0 + 0.35 * p.x + 2.5 * nz(p, 0.35, seed + 9))
        side = Vector((n.x, n.y, 0))
        offset += side * (0.14 * math.tanh(2.5 * layer) * foot * smoothstep(-0.3, 0.3, nz(p, 0.5, seed + 4) + 0.25))
        v.co += offset
    remesh(ob, 0.09)
    keep_big_parts(ob, 0.05)
    apply_modifier(ob, 'SMOOTH', factor=0.5, iterations=2)

    carve(ob, c)
    open_mouth(ob, c)
    # Round off the sharp edges of the cut and break up its smooth walls.
    remesh(ob, 0.09)
    keep_big_parts(ob, 0.05)
    apply_modifier(ob, 'SMOOTH', factor=0.5, iterations=4)
    normals = [n.vector.copy() for n in ob.data.vertex_normals]
    for v, n in zip(ob.data.vertices, normals):
        p = v.co.copy()
        if p.y < c["lip"] + 1.2 and abs(p.x) < a + 3 and p.z > 0.2:
            d = noise.voronoi(p * 1.1 + Vector((seed, 3, 0)))[0]
            v.co += n * (0.22 * (min(d[1] - d[0], 0.3) - 0.18) + 0.12 * nz(p, 1.4, seed + 70) + 0.05 * nz(p, 4.0, seed + 71))

    # Faces nobody can see: under the ground, and the tunnel wall that the lining covers.
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    doomed = []
    for f in bm.faces:
        m = f.calc_center_median()
        buried = all(v.co.z < -0.3 for v in f.verts)
        inward = f.normal.dot(Vector((0, min(m.y, end) - 0.5, b * 0.35)) - m) > 0
        covered = (inward and front_y(c, m.x) + 1.0 < m.y < end + 0.6 and m.z < b + 0.6
                   and (m.x / (a + 0.45)) ** 4 + (max(m.z, 0) / (b + 0.45)) ** 4 < 1)
        if buried or covered:
            doomed.append(f)
    bmesh.ops.delete(bm, geom=doomed, context='FACES')
    bm.to_mesh(ob.data)
    bm.free()
    return ob


def carve(ob, c):
    """Cuts the porch and tunnel out. The cut is never smaller than the arch, so the corridor stays clear."""
    a, b, end, seed = c["a"], c["b"], c["end"], c["seed"]
    n = 40
    ys = list(np.arange(-5.0, end + 0.4, 0.15))
    verts, faces = [], []
    for y in ys:
        ring = []
        for k in range(n + 1):
            x, z = arch(math.pi * k / n, 1, 1)
            p = Vector((x * a, y, z * b))
            front = front_y(c, x * a)
            rough = max(nz(p, 1.1, seed + 20) + 0.5 * nz(p, 2.6, seed + 21), 0)
            extra = 0.1 + (0.5 * rough + 0.22 * max(nz(p, 2.2, seed + 22), 0)) * (1 - smoothstep(front - 0.4, front, y))
            # The cut opens out at its foot and towards the front, so the talus ends in a slope, not a wall.
            extra += 0.3 * (1 - smoothstep(0.0, 1.1, p.z)) * (1 - smoothstep(0.0, 2.0, y))
            extra += 0.32 * smoothstep(front + 0.2, front + 0.6, y)
            ring.append((x * (a + extra), y, z * (b + extra)))
        ring += [(-ring[-1][0] * -1, y, -1.2), (ring[0][0], y, -1.2)]
        verts += ring
    m = n + 3
    for i in range(len(ys) - 1):
        for k in range(m):
            p, q = i * m + k, i * m + (k + 1) % m
            faces.append([p, q, q + m, p + m])
    faces.append([k for k in range(m)][::-1])
    faces.append([(len(ys) - 1) * m + k for k in range(m)])
    void = new_object("void", verts, faces)
    bm = bmesh.new()
    bm.from_mesh(void.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(void.data)
    bm.free()
    apply_modifier(ob, 'BOOLEAN', operation='DIFFERENCE', solver='EXACT', object=void)
    bpy.data.objects.remove(void)


def open_mouth(ob, c):
    """Cuts away the front of the roof and the top of the walls beside it, so a camera looking down from
    any side sees past them into the dark."""
    a, b, seed = c["a"], c["b"], c["seed"]
    xs = np.arange(-9.0, 9.01, 0.2)
    ys = np.arange(-6.0, c["lip"] + 3.0, 0.2)
    nx, ny = len(xs), len(ys)
    verts = []
    for x in xs:
        for y in ys:
            p = Vector((x, y, 0))
            side = c["side"] + 0.6 * max(abs(x) - a, 0)
            cap = max(side, b + 0.15 + 1.5 * (y - lip_y(c, x)))
            verts.append((x, y, min(cap + 0.4 * nz(p, 1.1, seed + 75) + 0.2 * nz(p, 2.6, seed + 76), 14)))
    verts += [(x, y, 15.0) for x in xs for y in ys]
    top = nx * ny
    faces = []
    for i in range(nx - 1):
        for j in range(ny - 1):
            q = [i * ny + j, (i + 1) * ny + j, (i + 1) * ny + j + 1, i * ny + j + 1]
            faces += [q[::-1], [top + k for k in q]]
    rim = ([i * ny for i in range(nx)] + [(nx - 1) * ny + j for j in range(1, ny)]
           + [i * ny + ny - 1 for i in range(nx - 2, -1, -1)] + [j for j in range(ny - 2, 0, -1)])
    for p, q in zip(rim, rim[1:] + rim[:1]):
        faces.append([p, q, top + q, top + p])
    cut = new_object("cut", verts, faces)
    bm = bmesh.new()
    bm.from_mesh(cut.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(cut.data)
    bm.free()
    apply_modifier(ob, 'BOOLEAN', operation='DIFFERENCE', solver='EXACT', object=cut)
    bpy.data.objects.remove(cut)


def decimate(ob, tris, c):
    now = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    apply_modifier(ob, 'TRIANGULATE')
    apply_modifier(ob, 'DECIMATE', ratio=min(tris / now, 1.0))
    clear_corridor(ob, c)


def clear_corridor(ob, c):
    """Decimation can cut a corner into the corridor: push anything that did back out."""
    cx, cz, cy = c["cx"] + 0.04, c["cz"] + 0.04, c["cy"] + 0.04
    for _ in range(6):
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        moved = 0
        for f in bm.faces:
            pts = [v.co for v in f.verts]
            samples = [(pts[0] * i + pts[1] * j + pts[2] * (6 - i - j)) / 6 for i in range(7) for j in range(7 - i)]
            bad = [s for s in samples if abs(s.x) < cx - 0.02 and -3 < s.y < cy and 0.05 < s.z < cz - 0.02]
            if not bad:
                continue
            m = sum(bad, Vector()) / len(bad)
            side = cx - abs(m.x) < cz - m.z
            for v in f.verts:
                p = v.co
                if side and abs(p.x) < cx + 0.1:
                    p.x = math.copysign(cx + 0.1, m.x)
                    moved += 1
                elif not side and p.z < cz + 0.1:
                    p.z = cz + 0.1
                    moved += 1
        bm.to_mesh(ob.data)
        bm.free()
        if not moved:
            break


def build_lining(c, around, depths, rock=None):
    """The tunnel seen from inside. Returns verts, faces, one colour per face corner, front ring indices."""
    a, b, end, seed = c["a"], c["b"], c["end"], c["seed"]
    verts, shade, faces = [], [], []

    def add(p, value):
        verts.append(Vector(p))
        shade.append(value)
        return len(verts) - 1

    def brightness(y, hollow, p):
        front = front_y(c, p.x)
        d = smoothstep(0.0, 1.0, (y - front - 0.2) / (end - front - 0.2))
        value = 0.03 + 0.34 * (1 - d) ** 1.5
        return value * (1.3 - 1.8 * hollow) * (1 + 0.45 * nz(p, 2.1, seed + 33))

    rings = []
    for i in range(depths):
        ring = []
        for k in range(around):
            x, z = arch(math.pi * k / (around - 1), 1, 1)
            front = front_y(c, x * a)
            y = front + 0.3 * i if i < 3 else front + 0.6 + (end - front - 0.6) * (i - 2) / (depths - 3)
            p = Vector((x * a, y, z * b))
            hollow = min(max(0.15 + 0.4 * nz(p, 1.0, seed + 30) + 0.25 * nz(p, 2.3, seed + 31), 0.0), 0.34)
            extra = 0.55 if i == 0 else 0.15 + hollow * 0.5 if i == 1 else hollow
            foot = k in (0, around - 1)
            yy = y if i in (0, depths - 1) else y + 0.25 * nz(p, 1.9, seed + 32)
            ring.append(add((x * (a + extra), yy, -0.05 if foot else z * (b + extra)), brightness(yy, hollow, p) * (0.35 if i == 0 else 1)))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(around - 1):
            faces += [[r0[k], r1[k], r1[k + 1]], [r0[k], r1[k + 1], r0[k + 1]]]

    # Rounded, lumpy back wall.
    last = rings[-1]
    inner = []
    for k, i in enumerate(last):
        p = verts[i]
        inner.append(add((p.x * 0.55, end + 0.1 + 0.15 * nz(p, 1.5, seed + 40), -0.05 if k in (0, around - 1) else p.z * 0.6),
                         0.03 * (1 + nz(p, 2.0, seed))))
    centre = add((0, end + 0.25, b * 0.3), 0.02)
    bottom = add((0, end + 0.15, -0.05), 0.025)
    for k in range(around - 1):
        faces += [[last[k], inner[k], inner[k + 1]], [last[k], inner[k + 1], last[k + 1]], [inner[k], centre, inner[k + 1]]]
    faces += [[inner[0], bottom, centre], [inner[-1], centre, bottom]]
    faces = [f[::-1] for f in faces]  # seen from inside
    wall_faces = len(faces)

    # Floor shadow, from y = -1.6 (where the shader's alpha is 0) to the back. Its sides run just inside the
    # rock beside it, so no edge shows.
    prev = None
    for y in list(np.arange(-1.6, end, 0.4)) + [end + 0.3]:
        row = []
        for side in (-1, 1):
            hit = rock.ray_cast(Vector((0, y, 0.04)), Vector((side, 0, 0)))[0] if rock else None
            half = abs(hit.x) + 0.3 if hit and abs(hit.x) < a + 1.8 else a + 0.6
            row.append(add((side * half, y, 0.02), 0.05))
        if prev:
            faces += [[prev[0], prev[1], row[1]], [prev[0], row[1], row[0]]]
        prev = row

    # Fake relief: the shader is unlit, so facets that face up and out are painted lighter.
    light = Vector((0.25, -0.5, 0.83)).normalized()
    colours = []
    for n, f in enumerate(faces):
        normal = (verts[f[1]] - verts[f[0]]).cross(verts[f[2]] - verts[f[0]]).normalized()
        centre_of = (verts[f[0]] + verts[f[1]] + verts[f[2]]) / 3
        facet = 0.82 + 0.35 * normal.dot(light) + 0.4 * nz(centre_of, 1.6, seed + 34) if n < wall_faces else 1.0
        for i in f:
            value = min(max(shade[i] * facet, 0.012), 0.42)
            colours.append((value * 1.1, value * 0.97, value * 0.84, 1.0))
    return verts, faces, colours, rings[0]


def rock_colours(ob, c):
    """r: rock amount (0 = the ground's own sand), g: baked shade, b: colour variation."""
    a, b, seed = c["a"], c["b"], c["seed"]
    me = ob.data
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
    golden = math.pi * (3 - math.sqrt(5))
    rays = []
    for i in range(64):
        z = 1 - (i + 0.5) / 32
        r = math.sqrt(1 - z * z)
        rays.append(Vector((r * math.cos(golden * i), r * math.sin(golden * i), z)))
    out = []
    for v, vn in zip(me.vertices, me.vertex_normals):
        p, n = v.co, vn.vector
        start = p + n * 0.06
        hits, total = 0.0, 0.0
        for d in rays:
            w = d.dot(n)
            if w <= 0.1:
                continue
            total += w
            h = tree.ray_cast(start, d, 2.5)
            if h[0] is not None:
                hits += w * (1 - 0.5 * h[3] / 2.5)
        occluded = hits / total if total else 0.0
        rock = smoothstep(-0.08, 0.5, p.z + 0.2 * nz(p, 1.7, seed + 50) + 0.1 * nz(p, 4.5, seed + 51))
        # Sand-blended foot at the front only; behind, rock all the way down.
        rock += (1 - rock) * smoothstep(0.5, 1.5, p.y)
        shade = 1 - 0.85 * min(occluded * 1.3, 1.0)
        # Into the mouth the rock fades to dark, to meet the lining.
        in_mouth = ((1 - smoothstep(a + 0.3, a + 1.0, abs(p.x))) * (1 - smoothstep(b + 0.2, b + 1.0, p.z))
                    * smoothstep(-0.3, 2.3, p.y) * (1 - smoothstep(c["end"], c["end"] + 1, p.y))
                    * (1 - smoothstep(0.3, 0.8, n.z)))
        shade *= 1 - 0.85 * in_mouth
        shade = 1 + (shade - 1) * rock
        variation = 0.5 + 0.3 * nz(p, 0.45, seed + 60) + 0.15 * nz(p, 1.1, seed + 61)
        variation *= 1 - 0.8 * in_mouth
        out.append((rock, min(max(shade, 0.0), 1.0), min(max(variation, 0.0), 1.0), 1.0))
    return out


def assemble(name, rock, c, materials, around, depths):
    """Joins the rock and the lining into the final object with material slots, colours, UVs and normals."""
    rc = rock_colours(rock, c)
    verts = [v.co.copy() for v in rock.data.vertices]
    faces = [list(p.vertices) for p in rock.data.polygons]
    n_rock = len(faces)
    colours = [rc[i] for f in faces for i in f]
    tree = BVHTree.FromPolygons(verts, faces)
    lv, lf, lc, ring = build_lining(c, around, depths, tree)
    base = len(verts)
    verts += lv
    faces += [[base + i for i in f] for f in lf]
    colours += lc
    bpy.data.objects.remove(rock)
    ob = new_object(name, verts, faces)
    me = ob.data
    for m in materials:
        me.materials.append(m)
    for i, p in enumerate(me.polygons):
        p.material_index = 0 if i < n_rock else 1
        p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(50))
    col = me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
    # color_srgb is the stored byte itself, which is what the FBX carries and Unity reads.
    for d, value in zip(col.data, colours):
        d.color_srgb = value
    me.color_attributes.active_color = col
    uv = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        axis = max(range(3), key=lambda i: abs(p.normal[i]))
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = [co[i] / 4 for i in range(3) if i != axis]
    return ob


def duplicate(ob, name):
    copy = ob.copy()
    copy.data = ob.data.copy()
    copy.name = name
    bpy.context.collection.objects.link(copy)
    return copy


def make(name, c):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{IN}/{name}.fbx", colors_type='SRGB')
    source = bpy.data.objects[name]
    materials = [bpy.data.materials["cave_rock"], bpy.data.materials["cave_lining"]]
    keep = [bpy.data.objects[f"{name}_col_N"], bpy.data.objects[f"{name}_col_S"]]
    for o in keep:  # bake the import rotation back into the vertices; the exporter adds it again
        o.data.transform(o.matrix_world)
        o.matrix_world.identity()
    old = [source, bpy.data.objects[f"{name}_Low"]]

    mass = build_rock(source, c)
    for o in old:
        o.data.name += "_old"
        bpy.data.objects.remove(o)

    lining_tris = len(build_lining(c, 18, 7)[1])
    low_tris = len(build_lining(c, 12, 5)[1])
    low = duplicate(mass, "low_rock")
    decimate(mass, c["tris"][0] - lining_tris, c)
    decimate(low, c["tris"][1] - low_tris, c)
    normal = assemble(name, mass, c, materials, 18, 7)
    small = assemble(name + "_Low", low, c, materials, 12, 5)
    for o in (normal, small):
        o.data.name = o.name

    bpy.ops.object.select_all(action='DESELECT')
    for o in [normal, small] + keep:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=f"{OUT}/{name}.fbx", use_selection=True, object_types={'MESH'},
        axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_UNITS', colors_type='SRGB', mesh_smooth_type='OFF',
        use_mesh_modifiers=False, add_leaf_bones=False, bake_anim=False)
    print("MADE", name, "lining front y", round(front_y(c, c["a"]), 2), "at the sides,", front_y(c, 0), "in the middle")


for name, c in CAVES.items():
    make(name, c)
