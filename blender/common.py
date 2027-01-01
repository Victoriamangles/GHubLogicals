"""Gemeinsame Werkzeuge: Bauteile aus Bildpunkten der Originalfotos erzeugen und als .ghm ausgeben.
Koordinaten wie im Programm: x = rechts, y = oben, z = vorne (mm). Kamera wie im Programm (Abstand 900)."""
import bpy, bmesh, math, struct, random
from mathutils import Vector, Matrix

DIST = 900.0
PARTS = []   # (objekt, farbe, glanz, taste, leuchtet)


class Cam:
    def __init__(self, yaw, pitch, mm, cx, cy, centre=(0, 0, 0)):
        ry = Matrix(((math.cos(yaw), 0, math.sin(yaw)), (0, 1, 0), (-math.sin(yaw), 0, math.cos(yaw))))
        rx = Matrix(((1, 0, 0), (0, math.cos(pitch), -math.sin(pitch)), (0, math.sin(pitch), math.cos(pitch))))
        self.R = rx @ ry
        self.Ri = self.R.transposed()
        self.mm, self.cx, self.cy = mm, cx, cy
        self.c = Vector(centre)            # Mittelpunkt des Modells, wie ihn das Programm bestimmt
        self.eye = self.c + self.Ri @ Vector((0, 0, DIST))

    def hit(self, p, plane):
        """Bildpunkt -> Punkt auf der Ebene (Ursprung, Normale)."""
        o, n = plane
        t = self.c + self.Ri @ Vector(((p[0] - self.cx) * self.mm, (self.cy - p[1]) * self.mm, 0))
        d = t - self.eye
        return self.eye + d * ((o - self.eye).dot(n) / d.dot(n))


def plane(normal, point):
    return (Vector(point), Vector(normal).normalized())


def lift(pl, d):
    return (pl[0] + pl[1] * d, pl[1])


def spline(pts, n=8, closed=False):
    p = [Vector(v) for v in pts]
    q = [p[-1]] + p + p[:2] if closed else [p[0] * 2 - p[1]] + p + [p[-1] * 2 - p[-2]]
    out = []
    for i in range(1, len(p) + (1 if closed else 0)):
        a, b, c, d = q[i - 1], q[i], q[i + 1], q[i + 2]
        for k in range(n):
            t = k / n
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    if not closed:
        out.append(p[-1])
    return out


def rounded(pts, r):
    p = [Vector(v) for v in pts]
    out = []
    for i, b in enumerate(p):
        a, c = p[i - 1], p[(i + 1) % len(p)]
        s = b + (a - b).normalized() * min(r, (a - b).length * 0.45)
        e = b + (c - b).normalized() * min(r, (c - b).length * 0.45)
        for k in range(6):
            t = k / 5
            v = s.lerp(b, t).lerp(b.lerp(e, t), t)
            if not out or (out[-1] - v).length > 0.3:
                out.append(v)
    return out


def add(bm, color, gloss, button=-1, glow=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("t")
    bm.to_mesh(me)
    bm.free()
    for f in me.polygons:
        f.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(42))
    ob = bpy.data.objects.new("t", me)
    bpy.context.collection.objects.link(ob)
    PARTS.append((ob, color, gloss, button, glow))
    return ob


def slab(cam, pts, pl, thick, color, gloss, bevel=2.0, round_px=30, button=-1, glow=False, seg=4):
    """Umriss (Bildpunkte) auf der Ebene, nach hinten (gegen die Normale) ausgezogen, Kanten gerundet."""
    ring = [cam.hit(v, pl) for v in rounded(pts, round_px)]
    n = pl[1] if pl[1].dot(cam.eye - pl[0]) > 0 else -pl[1]
    bm = bmesh.new()
    front = bm.faces.new([bm.verts.new(v) for v in ring])
    back = bmesh.ops.extrude_face_region(bm, geom=[front])
    bmesh.ops.translate(bm, verts=[v for v in back["geom"] if isinstance(v, bmesh.types.BMVert)], vec=-n * thick)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if bevel:
        edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(55)]
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=seg, profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    return add(bm, color, gloss, button, glow)


def sweep3(path, side, w, h, color, gloss, exp=1.0, around=24, button=-1, glow=False, closed=False, taper=None):
    """Querschnitt (w entlang 'side', h quer dazu) entlang eines 3D-Pfads."""
    bm = bmesh.new()
    rings = []
    m = len(path)
    for i, c in enumerate(path):
        a = path[(i - 1) % m] if closed or i else c
        b = path[(i + 1) % m] if closed or i < m - 1 else c
        d = (b - a).normalized()
        u = (side - d * side.dot(d)).normalized()
        v = d.cross(u)
        k = taper(i / (m - 1)) if taper else 1
        ring = []
        for j in range(around):
            t = j * math.tau / around
            cs, sn = math.cos(t), math.sin(t)
            ring.append(bm.verts.new(c + u * (w * k * math.copysign(abs(cs) ** exp, cs)) + v * (h * k * math.copysign(abs(sn) ** exp, sn))))
        rings.append(ring)
    for i in range(m if closed else m - 1):
        a, b = rings[i], rings[(i + 1) % m]
        for j in range(around):
            bm.faces.new((a[j], a[(j + 1) % around], b[(j + 1) % around], b[j]))
    if not closed:
        bm.faces.new(rings[0])
        bm.faces.new(rings[-1])
    bmesh.ops.triangulate(bm, faces=bm.faces)
    return add(bm, color, gloss, button, glow)


def sweep(cam, pts, pl, w, h, color, gloss, n=8, closed=False, **kw):
    path = [cam.hit(v, pl) for v in spline(pts, n, closed)]
    return sweep3(path, pl[1], w, h, color, gloss, closed=closed, **kw)


def text(cam, body, px, pl, size, color, gloss=.1, button=-1, glow=False):
    cu = bpy.data.curves.new("f", "FONT")
    cu.body, cu.size, cu.align_x, cu.align_y = body, size, "CENTER", "CENTER"
    cu.offset = size * 0.018
    ob = bpy.data.objects.new("f", cu)
    bpy.context.collection.objects.link(ob)
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    c = cam.hit(px, pl)
    right = (cam.hit((px[0] + 10, px[1]), pl) - c).normalized()
    up = (cam.hit((px[0], px[1] - 10), pl) - c).normalized()
    bm = bmesh.new()
    bm.from_mesh(me)
    for v in bm.verts:
        v.co = c + right * v.co.x + up * v.co.y
    bmesh.ops.triangulate(bm, faces=bm.faces)
    return add(bm, color, gloss, button, glow)


def centre():
    v = [x.co for ob, *_ in PARTS for x in ob.data.vertices]
    return tuple((min(p[i] for p in v) + max(p[i] for p in v)) / 2 for i in range(3))


def export(path):
    verts, norms, tris, parts, index = [], [], [], [], {}
    for i, (ob, color, gloss, button, glow) in enumerate(PARTS):
        me = ob.data
        me.calc_loop_triangles()
        cn = me.corner_normals
        for lt in me.loop_triangles:
            ids = []
            for loop, vi in zip(lt.loops, lt.vertices):
                co, no = me.vertices[vi].co, cn[loop].vector
                key = (i, vi, round(no.x, 2), round(no.y, 2), round(no.z, 2))
                k = index.get(key)
                if k is None:
                    k = index[key] = len(verts)
                    verts.append(tuple(co))
                    norms.append(tuple(no))
                ids.append(k)
            tris.append((ids, i))
        parts.append((color, gloss, button, glow))
    with open(path, "wb") as f:
        f.write(b"GHM1" + struct.pack("<i", len(parts)))
        for color, gloss, button, glow in parts:
            f.write(struct.pack("<4Bfi?", color[2], color[1], color[0], 255, gloss, button, glow))
        f.write(struct.pack("<i", len(verts)))
        for v, n in zip(verts, norms):
            f.write(struct.pack("<6f", *v, *n))
        f.write(struct.pack("<i", len(tris)))
        for ids, i in tris:
            f.write(struct.pack("<3iH", *ids, i))
    print(f"OUT: {path}: {len(verts)} Punkte, {len(tris)} Dreiecke, {len(parts)} Teile")
