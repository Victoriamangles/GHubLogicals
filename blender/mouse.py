"""G502 X Plus nach den Originalfotos. Punkte = Bildpunkte der Draufsicht (bilder\\mouse.png, rechtes Teilbild)."""
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
from mathutils.geometry import delaunay_2d_cdt

bpy.ops.wm.read_factory_settings(use_empty=True)

MM, MX, MY = .219, 537.0, 372.0
BODY, MATTE, TOP, PIANO, DARK = (24, 25, 28), (33, 34, 38), (41, 42, 47), (14, 15, 18), (5, 5, 7)
RUBBER, RIB, CAP, MARK, GREY = (27, 28, 31), (52, 54, 60), (64, 68, 75), (150, 155, 165), (92, 96, 105)


def curve(*pts):
    """Glatte, nicht überschwingende Kurve durch Stützpunkte (wie Curve() im Programm)."""
    def slope(k):
        if k == 0 or k == len(pts) - 1:
            a, b = (pts[0], pts[1]) if k == 0 else (pts[-2], pts[-1])
            return (b[1] - a[1]) / (b[0] - a[0])
        d0 = (pts[k][1] - pts[k - 1][1]) / (pts[k][0] - pts[k - 1][0])
        d1 = (pts[k + 1][1] - pts[k][1]) / (pts[k + 1][0] - pts[k][0])
        return 0 if d0 * d1 <= 0 else 2 * d0 * d1 / (d0 + d1)

    def f(x):
        if x <= pts[0][0]:
            return pts[0][1]
        for i in range(len(pts) - 1):
            (x0, y0), (x1, y1) = pts[i], pts[i + 1]
            if x <= x1:
                h = x1 - x0
                t = (x - x0) / h
                return ((2 * t ** 3 - 3 * t * t + 1) * y0 + (t ** 3 - 2 * t * t + t) * h * slope(i)
                        + (-2 * t ** 3 + 3 * t * t) * y1 + (t ** 3 - t * t) * h * slope(i + 1))
        return pts[-1][1]
    return f


ML = curve((72, 488), (80, 455), (95, 434), (130, 414), (190, 394), (300, 378), (390, 376), (460, 386), (530, 404), (590, 428), (640, 472), (665, 515), (672, 545))
MR = curve((72, 612), (80, 640), (100, 656), (160, 669), (240, 678), (330, 686), (420, 690), (500, 686), (570, 668), (630, 636), (665, 594), (672, 558))
MH = curve((72, 14), (110, 20), (162, 26), (252, 31), (342, 36), (432, 41), (505, 40), (582, 32), (636, 22), (672, 10))
EX, EY = .5, .72


def at(px, py, y):
    return Vector(((MX - px) * MM, y - 18, (MY - py) * MM))


def height(px, py):
    mid, half = (ML(py) + MR(py)) / 2, (MR(py) - ML(py)) / 2
    c = max(0, min(.995, abs(px - mid) / half)) ** (1 / EX)
    return MH(py) * math.sqrt(max(0, 1 - c * c)) ** EY


def on_top(px, py, h):
    py = max(74, min(670, py))
    mid, half = (ML(py) + MR(py)) / 2, (MR(py) - ML(py)) / 2
    px = max(mid - half * .95, min(mid + half * .95, px))
    p = lambda x, y: at(x, y, height(x, y))
    n = (p(px + 2, py) - p(px - 2, py)).cross(p(px, py + 2) - p(px, py - 2)).normalized()
    if n.y < 0:
        n = -n
    return p(px, py) + n * (h + .5)


def on_side(py, y, h, side=1):
    """Seitenwand: side=1 links (im Bild), -1 rechts; h nach außen."""
    mid, half = (ML(py) + MR(py)) / 2, (MR(py) - ML(py)) / 2
    s = max(0, min(.995, y / MH(py))) ** (1 / EY)
    c = math.sqrt(max(0, 1 - s * s)) ** EX
    return at(mid - side * (half * c + h / MM), py, y)


def inside(p, ring):
    n = False
    for i, a in enumerate(ring):
        b = ring[i - 1]
        if (a.y > p.y) != (b.y > p.y) and p.x < a.x + (p.y - a.y) / (b.y - a.y) * (b.x - a.x):
            n = not n
    return n


def edge_dist(p, ring):
    best = 1e9
    for i, a in enumerate(ring):
        b = ring[i - 1]
        d = b - a
        t = max(0, min(1, (p - a).dot(d) / max(d.length_squared, 1e-9)))
        best = min(best, (a + d * t - p).length)
    return best


def panel(pts, fn, color, gloss, h=.5, r=1.0, drop=.8, base=-.9, button=-1, glow=False, corner=2.0, step=1.0):
    """Gewölbte Schale: Umriss in mm, fn(u, v, h) legt sie auf die Oberfläche; Rand mit Viertelkreis gerundet."""
    ring = rounded(pts, corner)
    dense = []
    for i, a in enumerate(ring):
        b = ring[(i + 1) % len(ring)]
        n = max(1, int((b - a).length / .6))
        dense += [a.lerp(b, k / n) for k in range(n)]
    pts2 = list(dense)
    n_ring = len(dense)
    lo = Vector((min(p.x for p in dense), min(p.y for p in dense)))
    hi = Vector((max(p.x for p in dense), max(p.y for p in dense)))
    y = lo.y + step / 2
    row = 0
    while y < hi.y:
        x = lo.x + (step / 2 if row % 2 else 0)
        while x < hi.x:
            p = Vector((x, y))
            if inside(p, dense) and edge_dist(p, dense) > step * .45:
                pts2.append(p)
            x += step
        y += step * .87
        row += 1
    # zusätzliche Ringe am Rand, damit die Rundung sauber wird
    for frac in (.12, .35, .65):
        for i in range(0, n_ring):
            a, p, b = dense[i - 1], dense[i], dense[(i + 1) % n_ring]
            t = (b - a).normalized()
            q = p + Vector((-t.y, t.x)) * (r * frac)
            if not inside(q, dense):
                q = p - Vector((-t.y, t.x)) * (r * frac)
            if inside(q, dense) and edge_dist(q, dense) > r * frac * .8:
                pts2.append(q)
    edges = [(i, (i + 1) % n_ring) for i in range(n_ring)]
    v2, _, f2, *_ = delaunay_2d_cdt(pts2, edges, [list(range(n_ring))], 1, 1e-5)
    bm = bmesh.new()
    top, bot = [], []
    for p in v2:
        t = min(1, edge_dist(p, dense) / r)
        top.append(bm.verts.new(fn(p.x, p.y, h - drop * (1 - math.sqrt(max(0, 1 - (1 - t) ** 2))))))
        bot.append(bm.verts.new(fn(p.x, p.y, base)))
    use = {}
    for f in f2:
        bm.faces.new([top[i] for i in f])
        bm.faces.new([bot[i] for i in reversed(f)])
        for k in range(len(f)):
            e = (f[k], f[(k + 1) % len(f)])
            use[tuple(sorted(e))] = None if tuple(sorted(e)) in use else e
    for e in use.values():
        if e:
            a, b = e
            bm.faces.new((top[b], top[a], bot[a], bot[b]))
    bmesh.ops.triangulate(bm, faces=bm.faces)
    return add(bm, color, gloss, button, glow)


def T(*p):        # Bildpunkte der Draufsicht -> mm-Umriss
    return [(x * MM, y * MM) for x, y in zip(p[::2], p[1::2])]


def S(*p):        # Seite: (Bildzeile, Höhe mm) -> mm-Umriss
    return [(x * MM, y) for x, y in zip(p[::2], p[1::2])]


top_fn = lambda u, v, h: on_top(u / MM, v / MM, h)
side_fn = lambda u, v, h: on_side(u / MM, v, h)


def top(pts, color, gloss, h=.5, **kw):
    return panel(pts, top_fn, color, gloss, h, **kw)


def line(pts, h, w, color, gloss, fn=top_fn, n=10, button=-1, glow=False, closed=False):
    path = [fn(p.x, p.y, h) for p in spline(pts, n, closed)]
    return sweep3(path, Vector((0, 1, 0)), w, w, color, gloss, around=8, button=button, glow=glow, closed=closed)


def label(body, px, py, size, h, color, button=-1, fn=top_fn, flip=(1, -1)):
    cu = bpy.data.curves.new("f", "FONT")
    cu.body, cu.size, cu.align_x, cu.align_y, cu.offset = body, size, "CENTER", "CENTER", size * .02
    ob = bpy.data.objects.new("f", cu)
    bpy.context.collection.objects.link(ob)
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    for v in bm.verts:
        v.co = fn(px + flip[0] * v.co.x, py + flip[1] * v.co.y, h)
    return add(bm, color, .1, button)


# ---------- Rumpf ----------
def body():
    bm = bmesh.new()
    rings = []
    low = curve((72, 6), (120, 0), (200, -3), (640, -3), (672, 1))
    for i in range(141):
        py = 73 + 598 * (.5 - .5 * math.cos(math.pi * i / 140))
        mid, half, high = (ML(py) + MR(py)) / 2, (MR(py) - ML(py)) / 2, MH(py)
        r = []
        for k in range(65):
            t = math.pi * k / 64
            c = math.cos(t)
            r.append(bm.verts.new(at(mid - half * math.copysign(abs(c) ** EX, c), py, max(low(py), high * max(0, math.sin(t)) ** EY))))
        r.append(bm.verts.new(at(mid + half * .86, py, low(py) - 1)))
        r.append(bm.verts.new(at(mid - half * .86, py, low(py) - 1)))
        rings.append(r)
    for a, b in zip(rings, rings[1:]):
        for j in range(len(a)):
            bm.faces.new((a[j], a[(j + 1) % len(a)], b[(j + 1) % len(b)], b[j]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    bmesh.ops.triangulate(bm, faces=bm.faces)
    add(bm, BODY, .22)


body()

# ---------- Daumenauflage mit gerillter Gummierung ----------
OUT_ = curve((318, 376), (345, 353), (420, 330), (505, 322), (538, 340), (562, 390), (590, 428))
RISE = curve((318, 8), (360, 13), (420, 15), (470, 16), (540, 13), (590, 7))


def wing(v, t, up=0.0):
    inner = ML(v) + 14
    x = inner + (min(OUT_(v), ML(v)) - inner) * t
    return at(x, v, -3 + (RISE(v) + 3) * (1 - t ** 1.7) + 2.2 * (1 - t ** 4) + up)


def wing_mesh():
    bm = bmesh.new()
    rings = []
    for i in range(91):
        v = 319 + 270 * i / 90
        r = [bm.verts.new(wing(v, k / 20)) for k in range(21)]
        r.append(bm.verts.new(at(min(OUT_(v), ML(v)) + 5, v, -4.5)))
        r.append(bm.verts.new(at(ML(v) + 14, v, -4.5)))
        rings.append(r)
    for a, b in zip(rings, rings[1:]):
        for j in range(len(a)):
            bm.faces.new((a[j], a[(j + 1) % len(a)], b[(j + 1) % len(b)], b[j]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    bmesh.ops.triangulate(bm, faces=bm.faces)
    add(bm, RUBBER, .16)


wing_mesh()
for k in range(30):
    v0 = 318 + k * 8.6
    path = [wing(min(586, v0 + 58 * t), .2 + .74 * t, .05) for t in (i / 12 for i in range(13)) if v0 + 58 * t <= 590]
    if len(path) > 2:
        sweep3(path, Vector((0, 1, 0)), .42, .42, RIB, .3, around=6, taper=lambda t: .35 + .65 * min(1, 6 * min(t, 1 - t)))
sweep3([wing(320 + 266 * i / 60, .985, .1) for i in range(61)], Vector((0, 1, 0)), .6, .6, PIANO, .8, around=8)

# ---------- Griffrillen rechts ----------
for k in range(22):
    v0 = 352 + k * 11
    path = [on_side(v0 + 42 * t, 2 + 17 * t, .15, -1) for t in (i / 10 for i in range(11))]
    sweep3(path, Vector((0, 1, 0)), .4, .4, RIB, .3, around=6, taper=lambda t: .35 + .65 * min(1, 6 * min(t, 1 - t)))

# ---------- Oberschalen ----------
# G1 / G2
top(T(459, 79, 500, 76, 500, 384, 470, 392, 440, 402, 398, 418, 408, 372, 436, 304, 442, 232, 446, 132), TOP, .3, .55, button=0, r=1.4, drop=1.0)
top(T(575, 76, 636, 81, 656, 108, 669, 170, 679, 250, 686, 328, 640, 348, 606, 364, 575, 384), TOP, .3, .55, button=1, r=1.4, drop=1.0)
# Handballen und Heck
top(T(396, 426, 440, 408, 503, 397, 520, 418, 557, 418, 574, 396, 608, 370, 684, 337, 689, 420, 684, 494, 662, 534,
      628, 524, 592, 552, 515, 558, 450, 536, 416, 506, 392, 466), MATTE, .22, .55, r=2.2, drop=1.3, corner=3)
top(T(414, 528, 452, 558, 516, 580, 590, 574, 624, 558, 606, 604, 594, 646, 560, 666, 505, 668, 456, 644, 424, 596), MATTE, .22, .4, r=2, drop=1.2, corner=3)
# Flanken neben den Haupttasten
top(T(416, 140, 437, 122, 435, 230, 428, 300, 398, 398, 388, 420, 384, 340, 390, 250, 400, 190), BODY, .3, .15, r=.8, drop=.6)

# G8 / G7: Klavierlack auf der linken Schulter
top(T(441, 119, 439, 214, 401, 240, 405, 192, 420, 147), PIANO, .95, 1.4, button=9, r=1.2, drop=1.0, corner=1.4)
top(T(438, 224, 435, 297, 412, 350, 393, 357, 392, 300, 399, 250), PIANO, .95, 1.4, button=10, r=1.2, drop=1.0, corner=1.4)
label("G8", 420 * MM, 198 * MM, 2.5, 1.55, MARK, 9)
label("G7", 413 * MM, 270 * MM, 2.5, 1.55, MARK, 10)

# Mittelsteg, vordere Blende, Akku-Anzeige
top(T(503, 74, 572, 74, 572, 396, 556, 412, 521, 412, 503, 396), PIANO, .55, .35, r=.8, drop=.5, corner=1.6)
top(T(505, 76, 570, 76, 569, 101, 506, 101), (18, 20, 24), .95, .9, r=.8, drop=.5, corner=1.2)
line(T(522, 139, 546, 133), .6, .75, (70, 235, 110), 0, glow=True)

# Fugen
for seam in (T(501, 76, 501, 392), T(574, 76, 574, 390),
             T(396, 422, 440, 405, 503, 394), T(575, 392, 610, 367, 686, 333),
             T(412, 524, 450, 555, 516, 576, 590, 570, 628, 552)):
    line(seam, .15, .28, DARK, .05)

# Rad links / rechts
top(T(505, 225, 518, 204, 518, 246), CAP, .6, 1.3, button=6, r=.6, drop=.5, corner=.6, step=.6)
top(T(569, 225, 556, 204, 556, 246), CAP, .6, 1.3, button=7, r=.6, drop=.5, corner=.6, step=.6)
line(T(490, 218, 481, 225, 490, 232), .75, .3, GREY, .2, n=3)
line(T(584, 218, 593, 225, 584, 232), .75, .3, GREY, .2, n=3)

# ---------- Mausrad ----------
top(T(517, 167, 557, 167, 557, 285, 517, 285), DARK, .08, .45, r=1, drop=.6, corner=3.2)
WC = at(537, 226, height(537, 226) - 6.4)


def lathe(profile, color, gloss, button, tread=0.0, around=180):
    bm = bmesh.new()
    rings = []
    for x, r in profile:
        ring = []
        for j in range(around):
            a = j * math.tau / around
            # Reifenprofil: schräge Rillen, in der Mitte gespiegelt
            g = tread * max(0, math.sin(36 * (a + .055 * abs(x)))) ** .4
            ring.append(bm.verts.new(WC + Vector((x, (r - g) * math.sin(a), (r - g) * math.cos(a)))))
        rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        for j in range(around):
            bm.faces.new((a[j], a[(j + 1) % around], b[(j + 1) % around], b[j]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    bmesh.ops.triangulate(bm, faces=bm.faces)
    add(bm, color, gloss, button)


lathe([(x / 4, 11.6 - .5 * (1 - (x / 12) ** 2)) for x in range(-12, 13)], (30, 31, 35), .4, 2, tread=.65)
for s in (-1, 1):
    lathe([(s * 3.0, 11.0), (s * 3.2, 12.1), (s * 4.1, 12.1), (s * 4.6, 10.6), (s * 4.6, 6)], (46, 49, 56), .85, 2)

# ---------- Radmodus-Taste und G9 ----------
top(T(518, 292, 557, 292, 557, 388, 518, 388), DARK, .25, .6, r=.7, drop=.5, corner=1.8)
top(T(523, 297, 551, 297, 551, 331, 523, 331), CAP, .75, 2.2, r=1, drop=.9, corner=1.1, step=.6)
top(T(523, 348, 551, 348, 551, 382, 523, 382), CAP, .75, 2.2, button=4, r=1, drop=.9, corner=1.1, step=.6)
ring = [(537 * MM + 1.75 * math.cos(i * math.tau / 24), 314 * MM + 1.75 * math.sin(i * math.tau / 24)) for i in range(24)]
for i in range(0, 24, 3):
    line(ring[i:i + 3], 2.3, .18, (190, 195, 205), .2, n=3)
label("G9", 537 * MM, 365 * MM, 2.6, 2.35, (190, 195, 205), 4)

# ---------- G-Zeichen ----------
top(T(479, 435, 468, 425, 450, 425, 434, 438, 431, 456, 440, 471, 456, 478, 472, 472, 481, 464, 481, 448, 457, 449, 457, 458,
      470, 458, 469, 464, 456, 468, 446, 463, 441, 455, 443, 443, 453, 435, 465, 434, 471, 440), (78, 81, 88), .45, .8, r=.35, drop=.25, corner=.5, step=.7)

# ---------- linke Seite: Klavierlack, G4, G5, DPI-Shift ----------
panel(S(150, 7, 300, 12, 500, 13, 524, 25, 420, 28.5, 250, 24.5, 150, 14.5), side_fn, PIANO, .85, .3, r=1.2, drop=.6, corner=2.5)
thumb = (44, 46, 53)
panel(S(266, 16.5, 384, 17, 390, 23.5, 280, 22.5, 260, 19.5), side_fn, thumb, .85, 1.0, button=5, r=1.2, drop=.8, corner=1.8)
panel(S(396, 17, 488, 16.5, 503, 20, 488, 24, 398, 23.5), side_fn, thumb, .85, 1.0, button=3, r=1.2, drop=.8, corner=1.8)
label("G5", 322 * MM, 19.7, 2.4, 1.15, MARK, 5, side_fn, (1, 1))
label("G4", 444 * MM, 20.3, 2.4, 1.15, MARK, 3, side_fn, (1, 1))
panel(S(200, 10.2, 316, 11.3, 336, 15, 218, 14.8), side_fn, thumb, .8, 1.0, button=8, base=-.5, r=.9, drop=.6, corner=1.2)
panel(S(222, 3, 306, 3.3, 317, 11.2, 208, 10.8), side_fn, thumb, .8, 1.5, button=8, base=-.5, r=1.3, drop=1.0, corner=1.8)
dot = [(264 * MM + 2.2 * math.cos(i * math.tau / 24), 7.2 + 2.1 * math.sin(i * math.tau / 24)) for i in range(24)]
for i in range(0, 24, 3):
    line(dot[i:i + 3], 1.65, .2, MARK, .2, side_fn, 3, 8)

# ---------- Lichtleiste ----------
VIOLET, BLUE = Vector((196, 70, 225)), Vector((70, 190, 255))


def strip(path, a0, a1, w0, w1, seg=24):
    for i in range(seg):
        a, b = i / seg, (i + 1) / seg
        c = VIOLET.lerp(BLUE, a0 + (a1 - a0) * a)
        pts = [path(a + (b - a) * k / 6) for k in range(7)]
        sweep3(pts, Vector((0, 1, 0)), w0 + (w1 - w0) * a, w0 + (w1 - w0) * a, tuple(int(v) for v in c), 0, around=10, glow=True)


def along(pts, fn=top_fn, h=.55):
    s = spline(pts, 60)
    def f(t):
        x = t * (len(s) - 1)
        i = min(int(x), len(s) - 2)
        p = s[i].lerp(s[i + 1], x - i)
        return fn(p.x, p.y, h)
    return f


side = along(S(385, 26, 430, 27, 470, 27.8), side_fn, .6)
strip(side, 0, .05, .45, 1.0, 8)
back = along(T(412, 512, 448, 545, 515, 567, 590, 561, 632, 532, 652, 492))
join, first = side(1), back(0)
strip(lambda t: join.lerp(first, t) + Vector((-1.2, 1.2, 0)) * math.sin(math.pi * t), .05, .1, 1.0, 1.15, 4)
strip(back, .1, 1, 1.15, .55)
strip(along(T(628, 537, 610, 590, 596, 642)), .95, 1, .85, .3, 10)

export(sys.argv[sys.argv.index("--") + 1])
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(os.path.abspath(__file__)), "mouse.blend"))
