"""Logitech G29 nach dem Originalfoto (bilder\\g29.png). Punkte im 4x vergrößerten Ausschnitt: px = 50 + X/4, py = 90 + Y/4."""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
from mathutils import noise

bpy.ops.wm.read_factory_settings(use_empty=True)

LEATHER, HOLE, STITCH = (28, 29, 31), (1, 2, 3), (58, 60, 66)
METAL, PADDLE, POD, GLOSS, DARK, KEY = (98, 102, 109), (122, 126, 134), (36, 37, 41), (13, 14, 17), (6, 6, 8), (46, 49, 55)
WHITE, BLUE, RED = (220, 224, 232), (0, 128, 178), (190, 30, 30)


def P(x, y, z=0.0):            # Bildpunkt des Fotos -> mm (wie im Programm)
    return Vector(((x - 250) * .68, (232 - y) * .68, z))


def G(*p):                     # Punkte aus dem vergrößerten Ausschnitt
    return [(50 + x / 4, 90 + y / 4) for x, y in zip(p[::2], p[1::2])]


def mirror(pts):
    return [(500 - x, y) for x, y in reversed(pts)]


def circle(cx, cy, r, n=48):
    return [(cx + r * math.cos(i * math.tau / n), cy + r * math.sin(i * math.tau / n)) for i in range(n)]


def C(x, y, r, n=48):          # Kreis aus Ausschnitt-Koordinaten
    (cx, cy), = G(x, y)
    return circle(cx, cy, r / 4, n)


def plate(pts, z0, z1, color, gloss, bevel=1.2, corner=3.0, button=-1, glow=False, seg=4):
    ring = rounded(pts, corner) if corner else [Vector(v) for v in pts]
    bm = bmesh.new()
    face = bm.faces.new([bm.verts.new(P(v[0], v[1], z1)) for v in ring])
    ext = bmesh.ops.extrude_face_region(bm, geom=[face])
    bmesh.ops.translate(bm, verts=[v for v in ext["geom"] if isinstance(v, bmesh.types.BMVert)], vec=Vector((0, 0, z0 - z1)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if bevel:
        edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(55)]
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=seg, profile=.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    return add(bm, color, gloss, button, glow)


def line(pts, z, w, color, gloss, closed=False, button=-1, glow=False, n=1):
    path = [P(x, y, z) for x, y in (spline(pts, n, closed) if n > 1 else pts)]
    return sweep3(path, Vector((0, 0, 1)), w, w, color, gloss, around=8, closed=closed, button=button, glow=glow)


def text(body, x, y, z, size, color, button=-1):
    cu = bpy.data.curves.new("f", "FONT")
    cu.body, cu.size, cu.align_x, cu.align_y, cu.offset = body, size, "CENTER", "CENTER", size * .025
    ob = bpy.data.objects.new("f", cu)
    bpy.context.collection.objects.link(ob)
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    bm = bmesh.new()
    bm.from_mesh(me)
    c = P(x, y, z)
    for v in bm.verts:
        v.co = c + Vector((v.co.x, v.co.y, 0))
    bmesh.ops.triangulate(bm, faces=bm.faces)
    return add(bm, color, .1, button)


# ---------- Lenkradkranz ----------
def curve(pts, x):
    """Monotone Kurve durch gemessene Stützpunkte (kein Überschwingen)."""
    n = len(pts)
    d = [(pts[i + 1][1] - pts[i][1]) / (pts[i + 1][0] - pts[i][0]) for i in range(n - 1)]
    m = [0] + [0 if a * b <= 0 else 2 * a * b / (a + b) for a, b in zip(d, d[1:])] + [0]
    for i in range(n - 1):
        if x <= pts[i + 1][0]:
            h = pts[i + 1][0] - pts[i][0]
            t = (x - pts[i][0]) / h
            return ((1 + 2 * t) * (1 - t) ** 2 * pts[i][1] + t * (1 - t) ** 2 * h * m[i]
                    + t * t * (3 - 2 * t) * pts[i + 1][1] + t * t * (t - 1) * h * m[i + 1])
    return pts[-1][1]


# aus dem abgerollten Foto gemessen: Winkel von oben -> Radius in Bildpunkten um (250, 235)
OUTER = [(0, 232), (10, 232.5), (26, 234.5), (50, 239.5), (70, 244.5), (90, 250), (110, 254), (128, 256), (140, 258), (150, 259), (155, 258),
         (160, 254), (165, 249), (172, 245), (180, 243)]
INNER = [(0, 183), (25, 185), (33, 183), (38, 179), (45, 172), (50, 173.5), (55, 180), (60, 188), (66, 194), (72, 196), (77, 193), (80, 187),
         (82, 176), (84, 152), (86, 139), (95, 141), (104, 146), (108, 154), (110, 175), (112, 192), (115, 200), (119, 204), (130, 204), (145, 207),
         (155, 205), (160, 201), (163.5, 190), (165.5, 172), (168, 154), (172, 150), (180, 149)]


def section(phi):
    """phi = Winkel von oben in Grad. Liefert Mittelradius, halbe Breite (px) und halbe Tiefe (mm)."""
    phi %= 360
    a = phi if phi <= 180 else 360 - phi
    ro, ri = curve(OUTER, a), curve(INNER, a)
    return (ro + ri) / 2, (ro - ri) / 2, 17.5


K = .86


def rim_point(phi, t, lift_=0.0):
    """t = Winkel im Querschnitt: 0 = außen, pi/2 = vorne, pi = innen."""
    rc, a, b = section(phi)
    cs, sn = math.cos(t), math.sin(t)
    r = rc + (a + lift_ / .68) * math.copysign(abs(cs) ** K, cs)
    s = math.radians(phi)
    return P(250 + r * math.sin(s), 235 - r * math.cos(s), (b + lift_) * math.copysign(abs(sn) ** K, sn))


def rim_at(phi, r, lift_=0.0):
    """Punkt auf der Vorderseite des Kranzes beim Radius r."""
    rc, a, _ = section(phi)
    q = max(-1, min(1, (r - rc) / a))
    return rim_point(phi, math.acos(math.copysign(abs(q) ** (1 / K), q)), lift_)


def leather(p):
    """Ledernarbung: feine Körnung plus quer zum Kranz laufende Falten (mm)."""
    q = Vector((p.x * .42, p.y * .42, p.z * .42))
    return noise.noise(q) * .65 + noise.noise(q * .37 + Vector((9, 4, 2))) * .8


def rim(phi0, phi1, color, gloss, steps, grow=0.0, around=40, grain=0.0):
    closed = phi1 - phi0 >= 360
    bm = bmesh.new()
    def at(phi, t):
        return rim_point(phi, t, grow + (grain * leather(rim_point(phi, t)) if grain else 0))

    rings = [[bm.verts.new(at(phi0 + (phi1 - phi0) * i / steps, j * math.tau / around)) for j in range(around)]
             for i in range(steps if closed else steps + 1)]
    for i in range(len(rings) if closed else len(rings) - 1):
        a, b = rings[i], rings[(i + 1) % len(rings)]
        for j in range(around):
            bm.faces.new((a[j], a[(j + 1) % around], b[(j + 1) % around], b[j]))
    if not closed:
        bm.faces.new(rings[0])
        bm.faces.new(rings[-1])
    bmesh.ops.triangulate(bm, faces=bm.faces)
    return add(bm, color, gloss)


rim(0, 360, LEATHER, .4, 900, around=48, grain=.3)
rim(-4, 4, BLUE, .45, 10, .25)

# Lochleder an den Seiten: kleine dunkle Punkte
for side in (1, -1):
    for i in range(50):
        phi = 34 + i * 1.88
        rc, a, _ = section(phi)
        for row in range(20):
            rad = 249 - row * 6.5 - (i % 2) * 3.25
            if not rc - a * .86 < rad < rc + a * .9:
                continue
            g = side * phi
            p, q, top_ = rim_at(g, rad - 1.0, .2), rim_at(g, rad + 1.0, .2), rim_at(g, rad, 1)
            sweep3([p, q], (top_ - rim_at(g, rad, 0)).normalized(), 1.25, .24, HOLE, .05, around=6)
# Naht an der Innenkante
for side in (1, -1):
    for k in range(88):
        phi = 5 + k * 1.85
        if 79 < phi < 114 or phi > 161:
            continue
        sweep3([rim_point(side * (phi + .25 * d), 2.72 + .16 * d, .3) for d in (-1, 0, 1)], Vector((0, 0, 1)), .55, .55, STITCH, .15, around=6)
# Nähte an den Übergängen der Lederstücke
for side in (1, -1):
    for a0, a1 in ((27, 33), (128, 128)):
        pts = [rim_point(side * (a0 + (a1 - a0) * (1 - math.cos(t)) / 2), t, .2) for t in (i / 24 * math.tau for i in range(25))]
        sweep3(pts, Vector((0, 0, 1)), .5, .5, DARK, .05, around=6)

# ---------- Lenksäule, Motorgehäuse, Klemmfüße (hinter den Speichen) ----------
def back(pts, k=1.05):          # liegt weiter hinten: gegen die Perspektive vergrößert
    return [(250 + (x - 250) * k, 235 + (y - 235) * k) for x, y in pts]


plate(back([(40, 292), (460, 292), (480, 345), (480, 372), (470, 424), (30, 424), (20, 372), (20, 345)]), -105, -46, (24, 25, 29), .25, bevel=6, corner=10)
plate(back([(22, 362), (478, 362), (468, 420), (32, 420)]), -52, -43, (17, 18, 21), .35, bevel=2)
plate(circle(250, 268, 62), -70, -14, (28, 29, 33), .3, bevel=5, corner=0)
for m in (1, -1):
    plate(back([(250 + m * (x - 250), y) for x, y in ((61, 410), (105, 410), (98, 499), (62, 499))], 1.06), -92, -50, (17, 18, 21), .35, bevel=3, corner=5)

# ---------- Schaltwippen ----------
pad = G(95, 500, 130, 390, 200, 280, 270, 200, 335, 215, 325, 262, 295, 335, 268, 420, 255, 500, 300, 700, 285, 850, 232, 920, 160, 945, 118, 900, 98, 820)
plate(pad, -30, -23, PADDLE, .75, bevel=2.2, corner=9, button=5)
plate(mirror(pad), -30, -23, PADDLE, .75, bevel=2.2, corner=9, button=4)
# Bürstung mit Helligkeitsverlauf: am Foto gemessen (Zeile -> Helligkeit von außen nach innen)
SHADE = [(143, (79, 95, 109, 120, 136)), (155, (97, 117, 140, 159, 166)), (167, (110, 131, 163, 178, 192)), (179, (94, 143, 180, 193, 195)),
         (197, (95, 142, 184, 193, 198)), (215, (70, 140, 195, 206, 208)), (290, (21, 20, 30, 90, 144)), (298, (30, 45, 72, 120, 145)),
         (306, (53, 66, 89, 140, 166)), (314, (62, 68, 114, 138, 180)), (322, (76, 108, 146, 176, 190))]


def shade(y, f):
    rows = [SHADE[0]] + SHADE + [SHADE[-1]]
    i = next((i for i in range(1, len(rows)) if rows[i][0] >= y), len(rows) - 1)
    (y0, a), (y1, b) = rows[i - 1], rows[i]
    t = max(0, min(1, (y - y0) / max(1, y1 - y0)))
    x = max(0, min(3.999, f * 4))
    k = int(x)
    mix = lambda r: r[k] + (r[k + 1] - r[k]) * (x - k)
    return mix(a) + (mix(b) - mix(a)) * t


PADDLE_LIT = 1.0               # Verhältnis Anzeige zu Grundfarbe, am Programmbild gemessen
random.seed(5)
tones = {}
y = min(p[1] for p in pad) + 1.2
while y < max(p[1] for p in pad) - 1.2:
    xs = sorted(a[0] + (y - a[1]) / (b[1] - a[1]) * (b[0] - a[0]) for a, b in zip(pad, pad[1:] + pad[:1]) if (a[1] > y) != (b[1] > y))
    for x0, x1 in zip(xs[::2], xs[1::2]):
        lo, hi, streak = x0 + 2.6, x1 - 2.6, random.uniform(-9, 9)
        n = max(1, int((hi - lo) / 2.2))
        for i in range(n if hi > lo else 0):
            u, v = lo + (hi - lo) * i / n, lo + (hi - lo) * (i + 1) / n
            tone = round((shade(y, ((u + v) / 2 - x0) / (x1 - x0)) + streak) / PADDLE_LIT / 5) * 5
            for b, m in ((5, lambda x: x), (4, lambda x: 500 - x)):
                if (tone, b) not in tones:
                    tones[tone, b] = bmesh.new()
                bm = tones[tone, b]
                bm.faces.new([bm.verts.new(P(m(p), q, -22.9)) for p, q in ((u, y + .6), (v, y + .6), (v, y), (u, y))])
    y += .6
for (tone, b), bm in tones.items():
    bmesh.ops.triangulate(bm, faces=bm.faces)
    add(bm, (max(8, tone - 1), max(8, tone), min(255, max(8, tone + 3))), .75, b)

# ---------- Metallspeichen ----------
metal = G(170, 500, 330, 498, 420, 545, 600, 470, 800, 425, 1000, 470, 1180, 545, 1270, 498, 1430, 500, 1445, 780, 1062, 786, 945, 860,
          926, 902, 920, 1180, 920, 1240, 690, 1240, 688, 1180, 674, 902, 655, 860, 540, 780, 165, 786)
plate(metal, -12, -2, METAL, .72, bevel=1.6, corner=5)
random.seed(3)
tones = {-5: bmesh.new(), -3: bmesh.new(), 3: bmesh.new(), 5: bmesh.new()}   # Bürstung: flache feine Streifen
y = min(p[1] for p in metal) + 2
while y < max(p[1] for p in metal) - 2:
    xs = sorted(a[0] + (y - a[1]) / (b[1] - a[1]) * (b[0] - a[0]) for a, b in zip(metal, metal[1:] + metal[:1]) if (a[1] > y) != (b[1] > y))
    for x0, x1 in zip(xs[::2], xs[1::2]):
        x = x0 + 3
        while x < x1 - 8:
            end = min(x1 - 3, x + random.uniform(12, 45))
            bm = tones[random.choice(list(tones))]
            bm.faces.new([bm.verts.new(P(u, v, -1.93)) for u, v in ((x, y + .5), (end, y + .5), (end, y), (x, y))])
            x = end + random.uniform(1, 5)
    y += 1.1
for d, bm in tones.items():
    bmesh.ops.triangulate(bm, faces=bm.faces)
    add(bm, tuple(v + d for v in METAL), .72)

# ---------- schwarze Flügel mit Steuerkreuz und Aktionstasten ----------
pod = G(250, 500, 272, 390, 368, 280, 420, 258, 485, 266, 565, 300, 665, 326, 705, 340, 700, 430, 585, 470, 420, 550, 322, 500)
plate(pod, -6, 6, POD, .42, bevel=3.5, corner=7)
plate(mirror(pod), -6, 6, POD, .42, bevel=3.5, corner=7)

plate(C(422, 412, 100), 2, 6.6, DARK, .35, bevel=1, corner=0)
plate(C(422, 412, 90), 2, 7.2, (26, 27, 31), .3, bevel=1.4, corner=0)
dpad = {32: (394, 338, 450, 338, 450, 388, 422, 410, 394, 388), 33: (497, 384, 497, 440, 447, 440, 425, 412, 447, 384),
        34: (450, 487, 394, 487, 394, 437, 422, 415, 450, 437), 35: (347, 440, 347, 384, 397, 384, 419, 412, 397, 440)}
for b, s in dpad.items():
    plate(G(*s), 4, 10.6, KEY, .6, bevel=1.1, corner=2.5, button=b)
for b, s in ((32, (422, 351, 413, 367, 431, 367)), (33, (484, 412, 468, 403, 468, 421)), (34, (422, 474, 413, 458, 431, 458)), (35, (360, 412, 376, 403, 376, 421))):
    plate(G(*s), 10.4, 10.9, (130, 136, 146), .2, bevel=0, corner=0, button=b)

for b, (x, y) in {3: (1183, 343), 2: (1256, 408), 0: (1185, 485), 1: (1110, 416)}.items():
    plate(C(x, y, 40), 3, 6.8, DARK, .4, bevel=.9, corner=0)
    plate(C(x, y, 33), 4, 10.5, KEY, .75, bevel=2.2, corner=0, button=b)
sig = lambda pts, b, closed=True: line(G(*pts), 10.8, .65, WHITE, .1, closed=closed, button=b)
sig((1183, 325, 1201, 354, 1165, 354), 3)
line(C(1256, 408, 15, 24), 10.8, .65, WHITE, .1, closed=True, button=2)
sig((1172, 472, 1198, 498), 0, False)
sig((1198, 472, 1172, 498), 0, False)
sig((1096, 402, 1124, 402, 1124, 430, 1096, 430), 1)

# ---------- Drehzahlanzeige ----------
plate(G(684, 326, 745, 306, 800, 300, 855, 306, 916, 326, 945, 378, 880, 368, 800, 358, 720, 368, 655, 378), -2, 4, (150, 155, 164), .85, bevel=1.5, corner=4)
plate(G(668, 345, 730, 326, 800, 320, 870, 326, 932, 345, 945, 378, 870, 362, 800, 356, 730, 362, 655, 378), -1, 5, GLOSS, .6, bevel=.8, corner=2)
for x, y in ((667, 364), (696, 353), (725, 346), (754, 341), (783, 338), (817, 338), (846, 341), (875, 346), (904, 353), (933, 364)):
    plate(C(x, y, 9.5, 16), 3, 5.9, (190, 198, 196), .5, bevel=.5, corner=0)

# ---------- Nabe ----------
plate(C(800, 620, 252, 96), -2, 8, (28, 29, 33), .45, bevel=3, corner=0)
line(C(800, 620, 232, 96), 8.2, 2.2, (52, 55, 62), .7, closed=True)
plate(C(800, 620, 214, 96), 4, 9.6, (62, 66, 73), .55, bevel=1.2, corner=0)
for x, y in ((800, 420), (627, 517), (973, 517), (627, 712), (973, 712), (800, 814)):
    plate(C(x, y, 42, 32), 7, 11.4, (24, 25, 29), .6, bevel=1.4, corner=0)
    plate(C(x, y, 24, 6), 9, 11.7, (92, 97, 106), .9, bevel=.5, corner=0)
    plate(C(x, y, 15, 6), 10, 11.9, DARK, .3, bevel=0, corner=0)
plate(C(800, 620, 158, 96), 6, 12, (50, 53, 60), .8, bevel=1.5, corner=0)
plate(C(800, 620, 147, 96), 8, 14.5, GLOSS, .9, bevel=3.5, corner=0, seg=6)


def playstation(x, y, k, z, color, h=1.4, button=-1):
    for pts in ((776, 548, 800, 553, 830, 564, 848, 584, 848, 614, 836, 626, 822, 620, 822, 592, 815, 581, 805, 579, 805, 681, 776, 671),
                (716, 652, 728, 641, 772, 625, 772, 643, 746, 653, 756, 658, 772, 653, 772, 672, 745, 673, 722, 664),
                (809, 625, 848, 613, 876, 624, 884, 637, 878, 647, 840, 664, 809, 675, 809, 657, 850, 642, 838, 637, 809, 646)):
        g = [(x + (u - 799) * k, y + (v - 614) * k) for u, v in zip(pts[::2], pts[1::2])]
        plate(G(*[c for q in g for c in q]), z, z + h, color, .7, bevel=.3 if k == 1 else 0, corner=1.2 * k, button=button)


playstation(799, 614, 1, 14, (174, 178, 188))

# ---------- blaue Tasten ----------
for b, s, z in ((7, (430, 616, 450, 598, 486, 588, 492, 672, 434, 668), 4.5), (6, (1110, 588, 1148, 598, 1170, 616, 1168, 668, 1114, 676), 4.5),
                (11, (286, 748, 372, 744, 388, 800, 325, 815, 292, 800), 6), (10, (1230, 748, 1314, 742, 1322, 762, 1300, 800, 1218, 806), 6)):
    pts = G(*s)
    cx, cy = sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts)
    plate([(cx + (x - cx) * 1.16, cy + (y - cy) * 1.14) for x, y in pts], -5, -1.4, DARK, .3, bevel=.8, corner=3)
    plate(pts, -4, z, BLUE, .65, bevel=2, corner=3, button=b)
for body, x, y, z, b in (("L2", 461, 633, 4.7, 7), ("R2", 1141, 631, 4.7, 6), ("L3", 335, 771, 6.2, 11), ("R3", 1271, 770, 6.2, 10)):
    (px, py), = G(x, y)
    text(body, px, py, z, 6.4, (245, 248, 252), b)

# ---------- Plus / Minus ----------
plate(G(430, 830, 480, 792, 560, 784, 620, 815, 668, 890, 655, 960, 600, 1000, 480, 1005, 425, 950), -14, -3, (22, 23, 26), .45, bevel=2.5, corner=8)
line(C(530, 893, 106, 64), -2.5, 1.6, (48, 51, 58), .7, closed=True)
plate(C(530, 893, 98, 64), -8, -1, DARK, .4, bevel=1, corner=0)
half = lambda a0, a1: [(530 + 90 * math.cos(math.radians(a)), 893 + 90 * math.sin(math.radians(a))) for a in range(a0, a1 + 1, 10)]
for b, arc in ((19, half(186, 354)), (20, half(6, 174))):
    plate(G(*[v for p in arc for v in p]), -5, 3.4, KEY, .6, bevel=1.8, corner=2, button=b)
for b, s in ((19, (515, 855, 543, 855)), (19, (529, 841, 529, 869)), (20, (515, 936, 543, 936))):
    line(G(*s), 3.7, .85, WHITE, .1, button=b)

# ---------- rotes Drehrad ----------
plate(C(1065, 882, 138, 64), -15, -2, DARK, .35, bevel=1.5, corner=0)


def gear(a0, a1, r_in, r_out, teeth=16):
    pts = []
    for i in range(a0, a1 + 1, 2):
        a = math.radians(i)
        r = r_out - (4 if math.sin(a * teeth) < -.75 else 0)
        pts.append((1065 + r * math.cos(a), 882 + r * math.sin(a)))
    pts += [(1065 + r_in * math.cos(math.radians(i)), 882 + r_in * math.sin(math.radians(i))) for i in range(a1, a0 - 1, -6)]
    return G(*[v for p in pts for v in p])


plate(gear(-88, 88, 84, 128), -4, 8, RED, .6, bevel=1.1, corner=0, button=21, seg=3)
plate(gear(92, 268, 84, 128), -4, 8, RED, .6, bevel=1.1, corner=0, button=22, seg=3)
plate(C(1065, 882, 80, 64), -2, 11, (62, 65, 72), .75, bevel=3.5, corner=0, button=23, seg=6)
line(G(1083, 866, 1083, 880, 1051, 880), 11.3, .7, WHITE, .1, button=23)
line(G(1061, 871, 1050, 880, 1061, 889), 11.3, .7, WHITE, .1, button=23)

# ---------- Share, Options, PS ----------
plate(G(748, 912, 858, 912, 860, 1122, 746, 1122), -4, 1.5, (20, 21, 24), .5, bevel=1.4, corner=6)
for b, y0, y1 in ((8, 924, 966), (9, 986, 1028), (24, 1048, 1106)):
    plate(G(764, y0, 844, y0, 844, y1, 764, y1), -2, 5, KEY, .65, bevel=1.4, corner=2.5, button=b)
for body, y, size, b in (("SHARE", 945, 3.6, 8), ("OPTION", 1007, 3.3, 9)):
    (px, py), = G(804, y)
    text(body, px, py, 5.2, size, WHITE, b)

playstation(804, 1076, .27, 4.9, WHITE, .4, 24)

# ---------- Schalthebel „Driving Force Shifter“ daneben ----------
box = lambda x, y, w, h: [(x, y), (x + w, y), (x + w, y + h), (x, y + h)]
plate(box(540, 108, 160, 300), -36, -4, (30, 32, 36), .4, bevel=6, corner=16)
plate(circle(620, 146, 24), -6, 0, (20, 21, 24), .2, bevel=2, corner=0)
plate(circle(620, 146, 11), -2, 26, (90, 95, 104), .85, bevel=5, corner=0)
for n in range(7):
    x, y = 555 + n % 2 * 70, 185 + n // 2 * 52
    plate(box(x, y, 60, 40), -8, 4, (70, 75, 84), .6, bevel=2, corner=5, button=12 + n)
    text("R" if n == 6 else str(n + 1), x + 30, y + 20, 4.3, 12, WHITE, 12 + n)

export(sys.argv[sys.argv.index("--") + 1])
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(os.path.abspath(__file__)), "wheel.blend"))
