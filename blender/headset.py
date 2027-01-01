"""G935 nach dem Originalfoto (2400x2400). Punkte in Ausschnitt-Koordinaten: c0, c1, c2."""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *

bpy.ops.wm.read_factory_settings(use_empty=True)
# Verschiebung, damit die Modellmitte im Ursprung liegt (das Programm dreht um die Mitte); siehe "OUT: Mitte"
OFF = Vector((-0.07,0.40,12.71))
PX = (94.0,18.8)
cam = Cam(math.radians(48 - 180), math.radians(10), 0.1, 1300 + PX[0], 1200 + PX[1])

def c0(*p): return [(x / .625, y / .625) for x, y in zip(p[::2], p[1::2])]
def c1(*p): return [(x / .9375, 700 + y / .9375) for x, y in zip(p[::2], p[1::2])]
def c2(*p): return [(850 + x / 1.154, 900 + y / 1.154) for x, y in zip(p[::2], p[1::2])]

PIANO, MATTE, SOFT, DARK = (13, 14, 16), (27, 28, 31), (36, 37, 41), (6, 6, 8)
LEATHER, STITCH, SILVER, WHITE = (35, 35, 38), (80, 82, 88), (150, 154, 162), (232, 236, 242)
FROST = (98, 101, 107)          # milchiger Lichtleiter wie auf dem Foto (Leuchten aus)

arch = plane((0, 0, -1), OFF)                      # Ebene des Bügels
X = lambda x: plane((1, 0, 0), OFF + Vector((x, 0, 0)))                # Seitenflächen der Muscheln

# ---------- Bügel ----------
band = c0(492, 458, 540, 388, 603, 320, 685, 246, 780, 190, 878, 158, 962, 178, 1044, 235, 1095, 312, 1115, 398, 1120, 452)
sweep(cam, band, arch, 13, 6.6, PIANO, .85, exp=.45, around=32)
sweep(cam, c0(505, 452, 552, 384, 615, 318, 697, 248, 790, 196, 875, 168), lift(arch, 13.2), 1.0, 4.4, MATTE, .25, exp=.35)
sweep(cam, c0(590, 428, 660, 338, 762, 248, 866, 178, 955, 170, 1030, 200), lift(arch, 13.8), .45, .45, SILVER, .9, around=8)
sweep(cam, c0(508, 420, 588, 325, 690, 235, 800, 172, 884, 140), lift(arch, 13.4), .5, .5, SOFT, .8, around=8)
leather = c0(668, 338, 752, 297, 832, 244, 892, 230, 950, 250, 1000, 300, 1032, 372, 1052, 440, 1058, 495)
sweep(cam, leather, arch, 13.5, 6.4, LEATHER, .33, exp=.7, around=32, taper=lambda t: .55 + .45 * min(1, 5 * min(t, 1 - t)))
for d in (13.0, -13.0):
    sweep(cam, leather[1:-1], lift(arch, d), .5, .5, STITCH, .1, around=6)

# linkes Bügelende mit Metallschiene
slab(cam, c0(434, 458, 478, 406, 524, 398, 548, 436, 502, 450, 470, 466, 448, 478), lift(arch, 7), 13, PIANO, .8, bevel=2.5, round_px=12)
slab(cam, c0(498, 486, 528, 432, 556, 442, 530, 494), lift(arch, 2), 5, SILVER, .9, bevel=.8, round_px=5)

# rechtes Gelenk: zwei Platten, Metallstäbe, Schrauben, Dreiecksmuster
upper = c0(978, 383, 1040, 380, 1100, 366, 1112, 420, 1138, 466, 1106, 470, 1060, 455, 1006, 466, 990, 486)
lower = c0(990, 535, 1016, 514, 1070, 504, 1142, 504, 1150, 590, 1166, 662, 978, 662, 986, 590)
for shape in (upper, lower):
    slab(cam, shape, lift(arch, 6), 11, (33, 34, 38), .4, bevel=3.2, round_px=14)
for x, w in ((1032, 13), (1096, 13)):
    sweep(cam, c0(x, 455, x + 2, 520), arch, 3.2, w * .16 * 1.0, SILVER, .9, exp=.6)
hinge = lift(arch, 7.4)
random.seed(5)
for gx in range(996, 1150, 15):
    for gy in list(range(405, 462, 14)) + list(range(520, 650, 14)):
        if random.random() < .6 and gx < 1128:
            x, y, s = gx + random.uniform(-3, 3), gy + random.uniform(-3, 3), random.uniform(3.5, 6)
            up = random.choice((-1, 1))
            slab(cam, c0(x - s, y - s * up * .6, x + s, y - s * up * .6, x, y + s * up * .8), hinge, .6, DARK, .15, bevel=0, round_px=0)
for x, y in ((995, 444), (1105, 429), (1019, 556), (1087, 540), (1011, 598), (1100, 590)):
    c = cam.hit(c0(x, y)[0], lift(arch, 8.2))
    ring = [c + Vector((math.cos(a), math.sin(a), 0)) * 1.9 for a in (i * math.tau / 20 for i in range(20))]
    sweep3(ring, arch[1], .7, .7, (52, 54, 60), .8, around=8, closed=True)
    for a in (0, math.pi / 2):
        v = Vector((math.cos(a + .5), math.sin(a + .5), 0)) * 1.3
        sweep3([c - v, c + v], arch[1], .35, .35, SILVER, .7, around=6)
text(cam, "R", c0(1044, 566)[0], lift(arch, 8.5), 5.5, (110, 114, 122))
sweep(cam, c0(1122, 515, 1136, 600, 1160, 668, 1170, 720), arch, 8, 2.6, PIANO, .85, exp=.5)

# ---------- linke (nahe) Muschel ----------
slab(cam, c1(505, 400, 560, 332, 660, 298, 780, 320, 850, 450, 970, 650, 1072, 830, 1112, 900, 1100, 965, 1040, 1030,
             1036, 1380, 1000, 1406, 938, 1402, 850, 1372, 750, 1282, 660, 1142, 606, 1040, 558, 900, 522, 700, 505, 520),
     X(80), 20, SOFT, .35, bevel=7, round_px=50, seg=6)
slab(cam, c1(505, 390, 522, 290, 546, 205, 576, 138, 640, 60, 722, 40, 752, 52, 762, 86, 816, 92, 848, 112, 812, 222, 806, 330,
             802, 418, 850, 500, 962, 640, 1062, 760, 1108, 832, 1100, 905, 1052, 992, 1008, 1018, 990, 872, 930, 788,
             800, 622, 748, 600, 660, 600, 570, 622, 556, 680, 540, 762, 512, 600),
     X(83.5), 9, PIANO, .95, bevel=4, round_px=16, seg=6)
sweep(cam, c1(774, 332, 776, 400, 800, 450, 862, 535, 960, 665, 1045, 760, 1085, 832), X(84.2), .6, .6, SILVER, 1, around=8)
slab(cam, c1(1002, 760, 1062, 780, 1096, 832, 1046, 822), X(84.4), 1.2, (96, 100, 110), 1, bevel=.5, round_px=20)
slab(cam, c1(712, 44, 748, 46, 762, 84, 815, 92, 844, 112, 812, 222, 804, 322, 708, 330, 686, 318, 662, 300, 668, 200),
     X(84.4), 2, MATTE, .45, bevel=1, round_px=10)
sweep(cam, c1(516, 386, 546, 372, 558, 326, 600, 312, 660, 298, 690, 330, 712, 338, 772, 330, 806, 326), X(85), .5, .5, DARK, .1, around=6)
slab(cam, c1(566, 650, 620, 622, 740, 600, 800, 625, 880, 722, 962, 822, 986, 862, 1000, 1010, 1006, 1100, 1032, 1378,
             1000, 1400, 940, 1390, 870, 1360, 780, 1290, 702, 1180, 650, 1080, 600, 900, 576, 760),
     X(85), 4, MATTE, .24, bevel=2, round_px=30)
groove = c1(626, 626, 640, 722, 668, 806, 722, 872, 828, 962, 902, 1032, 932, 1100, 942, 1180, 946, 1256)
sweep(cam, groove, X(85.4), .9, 1.5, DARK, .9, around=10)
sweep(cam, [(x + 18, y - 4) for x, y in groove], X(85.9), .45, .45, (96, 100, 108), .9, around=6)
sweep(cam, c1(566, 640, 640, 616, 742, 596, 806, 622, 890, 722, 975, 845, 988, 870), X(85.6), .5, .5, (80, 84, 92), .9, around=6)
text(cam, "G935", c1(603, 346)[0], X(85.3), 4.4, (120, 124, 132))
# G-Zeichen
sweep(cam, c1(927, 1276, 900, 1272, 882, 1290, 884, 1318, 900, 1345, 920, 1362, 940, 1368), X(86.2), 1.0, 1.9, FROST, .25, exp=.4)
slab(cam, c1(936, 1316, 984, 1330, 999, 1378, 974, 1372, 966, 1345, 940, 1338), X(86.4), 1.4, FROST, .25, bevel=.3, round_px=3)

# Bedienfläche hinten an der Muschel
ctrl = plane((.72, 0, -.69), cam.hit(c1(1160, 900)[0], X(77)))
slab(cam, c1(968, 458, 1060, 482, 1172, 532, 1262, 632, 1292, 762, 1308, 900, 1310, 1240, 1272, 1292, 1200, 1336,
             1182, 1200, 1188, 900, 1100, 732, 1000, 602, 958, 520), ctrl, 14, MATTE, .45, bevel=4, round_px=40)

def stripes(cam, path, pl, width, count):
    pts = spline(path, 12)
    length = [0]
    for a, b in zip(pts, pts[1:]):
        length.append(length[-1] + (b - a).length)
    def at(s):
        s = max(0, min(length[-1], s))
        i = next(i for i in range(1, len(length)) if length[i] >= s)
        return pts[i - 1].lerp(pts[i], (s - length[i - 1]) / max(1e-6, length[i] - length[i - 1]))
    sweep(cam, [tuple(p) for p in path], lift(pl, .2), 1.0, width * .1, (30, 31, 35), .4, exp=.5)
    step = length[-1] / count
    for i in range(count):
        s = (i + .5) * step
        p = at(s)
        d = (at(s + 3) - at(s - 3)).normalized()
        n = Vector((-d.y, d.x))
        quad = [p - d * step * .45 - n * width / 2 - d * 5, p + d * step * .45 - n * width / 2 - d * 5,
                p + d * step * .45 + n * width / 2 + d * 5, p - d * step * .45 + n * width / 2 + d * 5]
        slab(cam, [tuple(v) for v in quad], lift(pl, 1.9), 1.2, FROST, .25, bevel=0, round_px=1)

stripes(cam, c1(966, 462, 958, 535, 998, 618, 1062, 685, 1130, 760, 1178, 858, 1200, 962, 1206, 1100, 1204, 1240, 1182, 1330),
        lift(ctrl, .5), 44, 30)

def key(button, shape, label=None, at=None):
    slab(cam, shape, lift(ctrl, 3), 4, (44, 46, 51), .7, bevel=1.2, round_px=12, button=button)
    sweep(cam, [shape[0], shape[1]], lift(ctrl, 3.2), .55, .55, (170, 176, 188), 1, around=8, button=button)
    if label:
        text(cam, label, at, lift(ctrl, 5.5), 4.2, (150, 154, 164), button=button)

key(2, c1(1138, 702, 1216, 679, 1253, 745, 1200, 797, 1172, 790), "G3", c1(1211, 730)[0])
key(1, c1(1214, 808, 1259, 785, 1273, 915, 1244, 924, 1214, 912), "G2", c1(1243, 872)[0])
key(0, c1(1213, 938, 1283, 976, 1280, 1016, 1224, 1052), "G1", c1(1245, 1001)[0])
key(-1, c1(1222, 1074, 1281, 1050, 1288, 1126, 1230, 1162), "ψ", c1(1254, 1106)[0])
slab(cam, c1(1044, 570, 1094, 547, 1166, 600, 1160, 624, 1122, 642, 1062, 604), lift(ctrl, 3.5), 4.5, PIANO, .95, bevel=1.6, round_px=22)
text(cam, "⏻", c1(1105, 592)[0], lift(ctrl, 3.9), 5, (180, 184, 192))
sweep(cam, c1(1116, 652, 1145, 645, 1170, 624), lift(ctrl, 2.4), 1.0, 1.0, (40, 160, 255), 0, glow=True)
for i in range(5):                                        # Lautstärkerad
    y = 1182 + i * 20
    sweep(cam, c1(1248, y + 20, 1270, y + 2, 1298, y - 6), lift(ctrl, 2.5), 2.6, 1.0, (120, 124, 134), .9, around=10)
text(cam, "+", c1(1291, 1137)[0], lift(ctrl, 1), 4, (120, 124, 132))

# ---------- Polster ----------
def pad(ring, x, depth, radius, lean):
    pl = plane((1, 0, lean), cam.hit(ring[0], X(x)))
    sweep(cam, ring, pl, depth, radius, LEATHER, .42, n=10, closed=True, around=40, exp=.75)
    mid = sum((Vector(p) for p in ring), Vector((0, 0))) / len(ring)
    # Nähte: kurze Stiche auf der sichtbaren Seite des Polsters
    path = [cam.hit(v, pl) for v in spline(ring, 40, True)]
    m3 = sum(path, Vector()) / len(path)
    n = pl[1] if pl[1].dot(cam.eye - m3) > 0 else -pl[1]
    for side in (1, -1):
        line = []
        for i, c in enumerate(path):
            t = (path[(i + 1) % len(path)] - path[i - 1]).normalized()
            r = n.cross(t).normalized()
            if r.dot(c - m3) < 0:
                r = -r
            line.append(c + r * (side * radius * .80) + n * (depth * .80))
        run = []
        dist = 0
        for a, b in zip(line, line[1:]):
            dist += (b - a).length
            run.append(a)
            if dist > 2.6:
                if len(run) > 1:
                    sweep3([run[0], run[-1]], n, .42, .42, STITCH, .2, around=6)
                run, dist = [], -1.3
    return pl, mid

near = c2(40, 262, 170, 228, 310, 232, 450, 292, 565, 372, 640, 470, 670, 620, 680, 800, 682, 1000, 640, 1180, 545, 1265,
          340, 1245, 150, 1080, 20, 800, -10, 500)
pad(near, 60, 12, 10.5, 0)
far = c2(650, 300, 760, 190, 900, 165, 1045, 185, 1150, 252, 1200, 340, 1195, 480, 1135, 625, 1065, 785, 975, 930, 870, 1050,
         765, 1095, 660, 1020, 590, 860, 565, 600, 585, 420)
fpl, mid = pad(far, -54, 13, 10.5, 0)
inner = [tuple(mid + (Vector(p) - mid) * .82) for p in far]
cloth = lift(fpl, -5)
slab(cam, inner, cloth, 2, (17, 17, 19), .12, bevel=0, round_px=10)
def inside(p, poly):
    hit = False
    for a, b in zip(poly, poly[1:] + poly[:1]):
        if (a[1] > p[1]) != (b[1] > p[1]) and p[0] < (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]) + a[0]:
            hit = not hit
    return hit
random.seed(11)
for row in range(0, 60):
    for col in range(0, 40):
        x = 1420 + col * 17 + (8.5 if row % 2 else 0)
        y = 1130 + row * 12.5
        if inside((x, y), inner):
            big = random.random() < .06 or (y > 1560 and random.random() < .25)
            s = 8.5 if big else 4.2
            slab(cam, [(x - s, y + s * .6), (x + s, y + s * .6), (x, y - s * .8)], lift(cloth, .45), .4,
                 (6, 6, 7) if big else (40, 41, 45), .15, bevel=0, round_px=0)

# ---------- rechte (ferne) Muschel ----------
shell = c2(800, 210, 1000, 190, 1150, 220, 1300, 345, 1380, 470, 1450, 570, 1465, 660, 1420, 790, 1330, 840, 1230, 990,
           1120, 1150, 1020, 1272, 880, 1285, 720, 1240, 600, 1000, 590, 600, 660, 320)
slab(cam, shell, X(-70), 20, PIANO, .9, bevel=7, round_px=30, seg=6)
slab(cam, c2(1365, 480, 1400, 500, 1440, 570, 1458, 650, 1420, 770, 1350, 815, 1300, 760, 1370, 600), X(-66), 3, PIANO, .95, bevel=1.5, round_px=15)
sweep(cam, c2(1290, 345, 1345, 430, 1352, 560, 1300, 690, 1190, 860, 1080, 1040, 990, 1160, 880, 1210), X(-65), 1.2, 2.2, (70, 74, 82), .8, around=10)
stripes(cam, c2(1374, 555, 1386, 640, 1345, 752, 1265, 885, 1155, 1055, 1065, 1185, 992, 1250, 880, 1240), X(-66), 30, 28)

# ---------- Mikrofonarm ----------
boom = X(86)
sweep(cam, c1(742, 1228, 660, 1172, 590, 1138, 520, 1104, 466, 1090), boom, 5.5, 4.8, MATTE, .3, exp=.5)
sweep(cam, c1(566, 1132, 520, 1105, 466, 1082), lift(boom, 5.8), .6, .9, SOFT, .5, around=8)
flex = [cam.hit(v, boom) for v in spline(c1(480, 1078, 432, 1052, 402, 1024, 378, 992), 14)]
sweep3(flex, boom[1], 2.3, 2.3, (88, 78, 68), .35, around=16)
for i in range(2, len(flex) - 2, 3):
    sweep3([flex[i - 1], flex[i], flex[i + 1]], boom[1], 2.65, 2.65, (112, 100, 86), .3, around=16)
sweep(cam, c1(383, 1000, 358, 972, 322, 920, 298, 872, 292, 845), boom, 5.6, 5.4, MATTE, .3, exp=.8,
      taper=lambda t: .72 + .28 * min(1, 4 * min(t, 1 - t)))
sweep(cam, c1(286, 888, 300, 920, 320, 948), lift(boom, 5.6), .8, 1.0, DARK, .3, around=8)

out = sys.argv[sys.argv.index("--") + 1]
export(out)
g = Vector(centre())
q = cam.R @ g
print("OUT: Mitte %.1f, %.1f, %.1f" % tuple(g))
print("OUT: NEU OFF=%.2f,%.2f,%.2f PX=%.1f,%.1f" % (*(OFF - g), PX[0] + q.x / cam.mm, PX[1] - q.y / cam.mm))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(os.path.abspath(__file__)), "headset.blend"))
