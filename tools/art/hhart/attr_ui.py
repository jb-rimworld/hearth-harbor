"""1.4.0 Attractions: module icon and shared UI art of the attractions page (trait chips and tab icons are added by the art package)."""
from .style import *
from .registry import tex
from .inn import _icon


@tex("UI/HH/Core/Module_Attractions", "single", (1, 1), ppc=128, grain=0, doc="Module icon: Attractions (sun over a shore with a striped beach umbrella)")
def mod_attractions(view, cells, masked):
    c = _icon(cells, masked)
    # sky disc with the sun, hills, sea and sand
    c.circle(64, 64, 52, P["sea_l"], sw=4.2)
    c.circle(88, 38, 13, P["gold"], sw=2.8)
    c.path("M14 76 Q40 54 64 70 Q86 58 114 72 L114 84 L14 84 Z", P["jungle"], sw=3)
    c.path("M14 82 H114 Q112 96 104 104 H24 Q16 96 14 82 Z", P["sea"], sw=3)
    c.path("M30 106 Q64 88 100 106 Q86 116 64 116 Q42 116 30 106 Z", P["sand"], sw=3)
    # beach umbrella: pole and a red/white striped canopy
    c.line(56, 58, 66, 106, OUT, 5)
    c.line(56, 58, 66, 106, P["wood_l"], 2.5)
    c.path("M30 64 Q52 30 84 52 Z", P["canvas_a"], sw=3)
    c.path("M44 47 Q56 36 68 41 L57 60 Z", P["canvas_b"], sw=2.2)
    return c


# ------------------------------------------------------------------ map-trait chip icons (28), theme icons, tab and header icons
# Each trait icon is a round badge (flat colour, clipped scenery, warm outline) with one bold glyph: the attractions page draws them at 20 px.
A_DIR = "UI/HH/Attractions/"


def _stroke(c, d, col, w, edge=True):
    if edge:
        c.raw('<path d="%s" fill="none" stroke="%s" stroke-width="%s" stroke-linecap="round" stroke-linejoin="round"/>' % (d, OUT, f2(w + 5)))
    c.raw('<path d="%s" fill="none" stroke="%s" stroke-width="%s" stroke-linecap="round" stroke-linejoin="round"/>' % (d, col, f2(w)))


def _leaf(c, x, y, ang, ln, col, sw=3):
    c.raw('<g transform="translate(%s %s) rotate(%s)"><path d="M0 0 Q%s %s %s 0 Q%s %s 0 0Z" fill="%s" stroke="%s" stroke-width="%s" stroke-linejoin="round"/></g>' % (
        f2(x), f2(y), f2(ang), f2(ln * .5), f2(-ln * .34), f2(ln), f2(ln * .5), f2(ln * .14), col, OUT, f2(sw)))


def _pine(c, x, y, s, col=None):
    col = col or P["jungle_d"]
    c.rect(x - 4 * s, y - 2 * s, 8 * s, 18 * s, P["wood_d"], r=2, sw=2.4, hl=False, sh=False)
    for k, (w, yy) in enumerate(((30, 0), (24, -20), (17, -38))):
        c.poly([(x - w * s / 2 - 3 * s, y + yy), (x, y + yy - 30 * s * (1 if k < 2 else .9)), (x + w * s / 2 + 3 * s, y + yy)], col if k % 2 else mix(col, P["jungle"], .5), sw=2.8)


def _sun(c, x, y, r):
    for i in range(8):
        a = math.radians(i * 45)
        c.line(x + math.cos(a) * (r + 4), y + math.sin(a) * (r + 4), x + math.cos(a) * (r + 12), y + math.sin(a) * (r + 12), OUT, 6)
        c.line(x + math.cos(a) * (r + 4), y + math.sin(a) * (r + 4), x + math.cos(a) * (r + 12), y + math.sin(a) * (r + 12), P["gold"], 3)
    c.circle(x, y, r, P["gold"], sw=3)


def _star(c, x, y, r, col="#fff3c0"):
    pts = []
    for i in range(10):
        a = math.radians(-90 + i * 36)
        rr = r if i % 2 == 0 else r * .45
        pts.append((x + math.cos(a) * rr, y + math.sin(a) * rr))
    c.poly(pts, col, sw=2, hl=False, sh=False)


def _waves(c, y, col, x0=-10, n=7, amp=16, seg=22):
    _stroke(c, "M%s %s q%s %s %s 0 %s" % (x0, y, f2(seg / 2), -amp, seg, " ".join(["t%s 0" % seg] * (n - 1))), col, 6)


def _flake(c, x, y, R, col):
    for i in range(6):
        a = math.radians(i * 60 - 90)
        ex, ey = x + math.cos(a) * R, y + math.sin(a) * R
        _stroke(c, "M%s %s L%s %s" % (f2(x), f2(y), f2(ex), f2(ey)), col, 6, edge=False)
        for sgn in (-1, 1):
            b = a + sgn * math.radians(48)
            mx, my = x + math.cos(a) * R * .62, y + math.sin(a) * R * .62
            _stroke(c, "M%s %s L%s %s" % (f2(mx), f2(my), f2(mx + math.cos(b) * R * .34), f2(my + math.sin(b) * R * .34)), col, 5, edge=False)


# ---- glyphs; each draws on the 128 box (bg already filled, clipped to the badge)
def g_coast(c):
    _sun(c, 86, 40, 12)
    _stroke(c, "M-6 76 q11 -16 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["foam"], 7)
    c.rect(-10, 88, 150, 50, P["sea"], r=0, sw=0, hl=False, sh=False)
    _stroke(c, "M-6 94 q11 -16 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["sea_l"], 7, edge=False)
    _stroke(c, "M-6 112 q11 -16 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["foam"], 6, edge=False)


def g_beach(c):
    c.rect(-10, 70, 150, 40, P["sea"], r=0, sw=0, hl=False, sh=False)
    _stroke(c, "M-6 74 q11 -8 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["foam"], 5, edge=False)
    c.path("M-10 92 Q40 80 138 96 V140 H-10Z", P["sand"], sw=3.5)
    c.line(60, 52, 68, 106, OUT, 7)
    c.line(60, 52, 68, 106, P["wood_l"], 3.4)
    c.path("M26 62 Q50 20 98 44 Z", P["canvas_a"], sw=3.4)
    c.path("M44 40 Q60 28 76 33 L63 56 Z", P["canvas_b"], sw=2.6)
    c.path("M76 33 Q88 34 98 44 L84 52 Z", P["canvas_b"], sw=2.6)


def g_lake(c):
    c.ellipse(64, 68, 46, 30, P["sea_l"], sw=4)
    _stroke(c, "M36 62 Q50 50 70 54", P["foam"], 5, edge=False)
    _stroke(c, "M40 80 Q64 90 90 76", P["sea"], 4, edge=False)
    for x in (22, 108):
        _stroke(c, "M%s 112 L%s 82" % (x, x + (4 if x < 64 else -4)), P["jungle_d"], 4)
        c.ellipse(x + (4 if x < 64 else -4), 80, 4.4, 9, P["wood"], sw=2.4, hl=False, sh=False)


def g_river(c):
    _stroke(c, "M92 -10 C92 30 28 36 48 66 S92 96 54 138", P["sea_l"], 26)
    _stroke(c, "M92 -10 C92 30 28 36 48 66 S92 96 54 138", P["foam"], 4, edge=False)
    for (x, y) in ((22, 100), (104, 32), (100, 100)):
        c.circle(x, y, 7, P["jungle"], sw=2.6, hl=False)


def g_swim(c):
    c.rect(-10, 78, 150, 60, P["sea"], r=0, sw=0, hl=False, sh=False)
    _stroke(c, "M-6 82 q11 -14 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["foam"], 7)
    _stroke(c, "M46 70 Q64 12 100 38", P["cream"], 12)
    c.circle(104, 42, 8, P["cream"], sw=3)
    c.circle(36, 62, 14, P["cream"], sw=3.6)
    c.circle(31, 59, 3, OUT, sw=0, hl=False, sh=False)
    _stroke(c, "M-6 104 q11 -14 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["foam"], 6, edge=False)


def g_hotspring(c):
    c.ellipse(64, 96, 50, 20, P["stone"], sw=4)
    c.ellipse(64, 96, 40, 14, P["sea_l"], sw=3, hl=False, sh=False)
    for i, x in enumerate((44, 64, 84)):
        _stroke(c, "M%s 80 q-10 -12 0 -22 t0 -22" % x, P["foam"], 7)


def g_lava(c):
    c.path("M-4 40 L40 62 L30 84 L76 98 L70 140", None, sw=0)
    _stroke(c, "M8 34 L44 58 L34 80 L78 96 L68 126", P["lava"], 15)
    _stroke(c, "M8 34 L44 58 L34 80 L78 96 L68 126", P["ember"], 6, edge=False)
    _stroke(c, "M96 20 L88 50 L112 70", P["lava"], 10)
    _stroke(c, "M96 20 L88 50 L112 70", P["ember"], 4, edge=False)
    for (x, y, r) in ((96, 100, 8), (30, 40, 6)):
        c.circle(x, y, r, P["ember"], sw=2.6, hl=False, sh=False)


def g_volcanic(c):
    c.poly([(8, 124), (46, 50), (82, 50), (122, 124)], P["basalt"], sw=4)
    c.poly([(46, 50), (82, 50), (74, 62), (66, 56), (54, 64)], P["lava"], sw=2.6, hl=False)
    _stroke(c, "M62 62 L58 90 L66 124", P["ember"], 8, edge=False)
    for (x, y, r) in ((58, 34, 11), (74, 24, 9), (92, 18, 7)):
        c.circle(x, y, r, P["stone"], sw=3, hl=False)
    for (x, y) in ((92, 40), (36, 38)):
        c.dot(x, y, 4, P["ember"])


def g_hot(c):
    c.rect(54, 14, 20, 76, P["paper"], r=10, sw=4)
    c.rect(60, 40, 8, 52, P["red_l"], r=4, sw=0, hl=False, sh=False)
    c.circle(64, 98, 19, P["red_l"], sw=4)
    for i in range(3):
        c.line(80, 26 + i * 16, 94, 26 + i * 16, OUT, 6)
        c.line(80, 26 + i * 16, 94, 26 + i * 16, P["paper"], 3)
    c.dot(58, 94, 4, light(P["red_l"], .6))


def g_desert(c):
    _sun(c, 96, 32, 11)
    c.path("M-10 98 Q30 74 70 96 Q100 108 140 90 V140 H-10Z", P["sand_d"], sw=3.5)
    c.rect(52, 40, 22, 74, P["jungle"], r=11, sw=3.6)
    c.path("M52 78 H38 Q30 78 30 70 V54", None, sw=0)
    _stroke(c, "M54 80 H42 Q34 80 34 72 V56", P["jungle"], 12)
    _stroke(c, "M72 70 H84 Q92 70 92 62 V46", P["jungle"], 12)
    c.line(63, 50, 63, 106, light(P["jungle"], .35), 2.2)


def g_shrub(c):
    c.rect(-10, 96, 150, 50, P["sand_d"], r=0, sw=0, hl=False, sh=False)
    for (x, y, r, col) in ((40, 80, 24, P["moss"]), (88, 78, 26, P["moss"]), (64, 58, 26, P["jungle"])):
        c.circle(x, y, r, col, sw=3.6)
    for (x, y) in ((54, 52), (74, 64), (36, 82), (92, 80), (66, 84)):
        c.circle(x, y, 4.2, P["red_l"], sw=2, hl=False, sh=False)


def g_ice(c):
    pts = [(64, 12), (102, 40), (102, 86), (64, 116), (26, 86), (26, 40)]
    c.poly(pts, P["ice_d"], sw=4.2)
    c.poly([(64, 12), (102, 40), (64, 58), (26, 40)], P["ice"], sw=2.8, hl=False)
    _stroke(c, "M64 58 L64 116", P["snow"], 3, edge=False)
    c.line(40, 38, 62, 24, P["snow"], 3)


def g_winter(c):
    _flake(c, 64, 64, 44, OUT)
    _flake(c, 64, 64, 44, P["snow"])
    c.circle(64, 64, 7, P["snow"], sw=3, hl=False, sh=False)


def g_snownow(c):
    c.rect(-10, 104, 150, 40, P["snow"], r=0, sw=0, hl=False, sh=False)
    c.circle(64, 88, 26, P["snow"], sw=3.8)
    c.circle(64, 50, 19, P["snow"], sw=3.8)
    c.dot(57, 46, 3.2, OUT); c.dot(71, 46, 3.2, OUT)
    c.poly([(64, 52), (82, 56), (64, 58)], P["amber"], sw=2.2, hl=False)
    c.rect(44, 63, 40, 9, P["red_l"], r=4, sw=2.6, hl=False)
    for (x, y) in ((24, 30), (100, 26), (106, 66), (22, 72)):
        c.circle(x, y, 4.2, P["snow"], sw=0, hl=False, sh=False)


def g_mountain(c):
    c.poly([(0, 112), (42, 38), (88, 112)], P["stone"], sw=4)
    c.poly([(48, 112), (88, 48), (132, 112)], P["iron"], sw=4)
    c.poly([(42, 38), (52, 58), (44, 54), (38, 62), (30, 54)], P["snow"], sw=2.4, hl=False)
    c.poly([(88, 48), (98, 66), (90, 62), (84, 70), (76, 62)], P["snow"], sw=2.4, hl=False)


def g_hills(c):
    _sun(c, 94, 34, 10)
    c.path("M-10 100 Q30 44 74 88 T140 78 V140 H-10Z", P["moss"], sw=3.8)
    c.path("M-10 124 Q44 78 96 110 T140 104 V140 H-10Z", P["jungle"], sw=3.8)


def g_cave(c):
    c.path("M18 124 V70 Q18 20 64 20 Q110 20 110 70 V124 Z", P["stone"], sw=4.4)
    c.path("M36 124 V76 Q36 42 64 42 Q92 42 92 76 V124 Z", "#17110f", sw=3)
    for (x, w, h) in ((48, 12, 14), (64, 10, 20), (78, 12, 12)):
        c.poly([(x - w / 2, 44), (x + w / 2, 44), (x, 44 + h)], P["stone"], sw=2, hl=False)
    c.circle(64, 100, 12, P["gold"], sw=3, hl=False)
    c.circle(64, 100, 5, "#fff3c0", sw=0, hl=False, sh=False)


def g_forest(c):
    c.rect(-10, 108, 150, 40, P["jungle"], r=0, sw=0, hl=False, sh=False)
    _pine(c, 90, 92, .8)
    _pine(c, 42, 98, 1.0)


def g_jungle(c):
    _stroke(c, "M56 128 Q70 90 62 62", P["wood"], 10)
    for ang, ln in ((-170, 52), (-140, 56), (-100, 50), (-60, 56), (-20, 54), (10, 46)):
        _leaf(c, 62, 62, ang, ln, P["jungle_d"] if ang % 40 else P["jungle"])
    c.circle(66, 70, 5, P["wood_d"], sw=2.4, hl=False, sh=False)


def g_grass(c):
    c.rect(-10, 100, 150, 50, P["moss"], r=0, sw=0, hl=False, sh=False)
    for x, hgt in ((30, 60), (50, 76), (66, 54), (84, 78), (100, 58)):
        c.path("M%s 116 Q%s %s %s %s Q%s %s %s 116 Z" % (x - 9, x - 4, 116 - hgt * .6, x - 8, 116 - hgt, x + 5, 116 - hgt * .6, x + 9), P["jungle"], sw=3.2)
    _sun(c, 98, 28, 9)


def g_wetland(c):
    c.rect(-10, 90, 150, 50, P["sea"], r=0, sw=0, hl=False, sh=False)
    for x, h in ((36, 80), (62, 66), (88, 76)):
        _stroke(c, "M%s 106 L%s %s" % (x, x, 106 - h), P["jungle_d"], 5)
        c.rect(x - 6, 106 - h - 6, 12, 28, P["wood"], r=6, sw=3, hl=False)
    _stroke(c, "M-6 100 q11 -10 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["foam"], 5, edge=False)
    _stroke(c, "M-6 118 q11 -10 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["sea_l"], 5, edge=False)


def g_glow(c):
    c.circle(64, 62, 52, "#3a4a78", sw=0, hl=False, sh=False)
    c.circle(64, 62, 38, "#58708f", sw=0, hl=False, sh=False)
    c.path("M26 78 Q64 6 102 78 Z", P["violet"], sw=4)
    c.rect(52, 74, 24, 40, P["cream"], r=7, sw=3.6)
    for (x, y, r) in ((50, 56, 6), (76, 48, 5), (64, 66, 4)):
        c.circle(x, y, r, "#7fe6e0", sw=2, hl=False, sh=False)
    for (x, y) in ((20, 40), (108, 34), (104, 96)):
        _star(c, x, y, 7, "#7fe6e0")


def g_wildlife(c):
    c.path("M64 124 C36 124 32 98 44 86 C54 76 58 70 64 70 C70 70 74 76 84 86 C96 98 92 124 64 124Z", P["wood_d"], sw=4)
    for (x, y, r) in ((30, 66, 10), (50, 42, 11), (78, 42, 11), (98, 66, 10)):
        c.circle(x, y, r, P["wood_d"], sw=3.6)


def g_clearsky(c):
    c.path("M76 18 A42 42 0 1 0 112 84 A32 32 0 1 1 76 18 Z", "#f3dfa0", sw=4)
    for (x, y, r) in ((98, 30, 8), (34, 30, 6), (108, 64, 5), (20, 80, 5)):
        _star(c, x, y, r)


def g_ruins(c):
    c.rect(-10, 106, 150, 40, P["sand_d"], r=0, sw=0, hl=False, sh=False)
    c.poly([(26, 108), (26, 52), (36, 44), (44, 56), (52, 40), (56, 108)], P["stone"], sw=4)
    for x in (34, 44):
        c.line(x, 62, x, 104, dark(P["stone"], .3), 2.6)
    c.rect(76, 82, 34, 24, P["stone"], r=4, sw=3.6)
    c.rect(66, 100, 52, 12, P["stone"], r=4, sw=3.6)
    c.rect(86, 72, 24, 12, light(P["stone"], .12), r=3, sw=3, hl=False)


def g_landmark(c):
    c.ellipse(64, 114, 24, 7, dark(P["sand"], .3), sw=0, hl=False, sh=False)
    c.path("M64 116 C28 74 26 62 26 50 A38 38 0 0 1 102 50 C102 62 100 74 64 116Z", P["red_l"], sw=4.4)
    c.circle(64, 50, 15, P["cream"], sw=3.4)
    _star(c, 64, 50, 9, P["gold"])


def g_pen(c):
    c.rect(-10, 100, 150, 40, P["moss"], r=0, sw=0, hl=False, sh=False)
    c.ellipse(60, 70, 30, 20, P["cream"], sw=3.8)
    for (x, y) in ((44, 60), (60, 56), (76, 62)):
        c.circle(x, y, 11, P["cream"], sw=0, hl=False, sh=False)
    c.circle(92, 70, 10, P["dsteel"], sw=3.4)
    for x in (44, 76):
        c.line(x, 86, x, 98, OUT, 6)
    for y in (88, 108):
        c.rect(-4, y, 136, 8, P["wood_l"], r=3, sw=3)
    for x in (14, 56, 100):
        c.rect(x - 5, 78, 10, 44, P["wood"], r=3, sw=3)


def g_space(c):
    for (x, y, r) in ((24, 28, 6), (102, 24, 5), (22, 100, 5), (104, 98, 6), (94, 54, 4)):
        _star(c, x, y, r)
    c.raw('<g transform="rotate(-24 64 64)"><ellipse cx="64" cy="66" rx="48" ry="12" fill="none" stroke="%s" stroke-width="12"/><ellipse cx="64" cy="66" rx="48" ry="12" fill="none" stroke="%s" stroke-width="6"/></g>' % (OUT, P["cream"]))
    c.circle(64, 64, 26, P["amber"], sw=4)


def g_compass(c):
    c.circle(64, 64, 40, P["cream"], sw=4)
    c.poly([(64, 24), (74, 64), (64, 104), (54, 64)], P["red_l"], sw=0, hl=False)
    c.poly([(64, 24), (74, 64), (54, 64)], P["red_l"], sw=3, hl=False)
    c.poly([(64, 104), (74, 64), (54, 64)], P["silver"], sw=3, hl=False)
    c.dot(64, 64, 5, OUT)


def g_binoc(c):
    c.rect(34, 24, 24, 56, P["iron"], r=8, sw=4)
    c.rect(70, 24, 24, 56, P["iron"], r=8, sw=4)
    c.rect(54, 52, 20, 12, P["dsteel"], r=4, sw=3, hl=False)
    for x in (46, 82):
        c.circle(x, 86, 20, P["iron"], sw=4)
        c.circle(x, 86, 13, P["glass"], sw=3, hl=False)
        c.dot(x - 4, 82, 3.4, "#e9f7fa")


def g_scene(c):
    _sun(c, 92, 36, 10)
    c.poly([(-10, 92), (38, 36), (84, 92)], P["stone"], sw=3.6)
    c.poly([(38, 36), (46, 52), (38, 48), (32, 54), (28, 46)], P["snow"], sw=2.2, hl=False)
    c.path("M-10 92 Q40 78 80 94 T140 88 V140 H-10Z", P["moss"], sw=3.6)
    c.rect(-10, 100, 150, 20, P["sea"], r=0, sw=0, hl=False, sh=False)
    _stroke(c, "M-6 106 q11 -8 22 0 t22 0 t22 0 t22 0 t22 0 t22 0", P["foam"], 4, edge=False)
    c.path("M-10 118 Q40 108 140 120 V140 H-10Z", P["sand"], sw=3.6)
    c.line(52, 84, 58, 118, OUT, 6)
    c.line(52, 84, 58, 118, P["wood_l"], 3)
    c.path("M30 90 Q48 56 82 76 Z", P["canvas_a"], sw=3)
    c.path("M42 72 Q54 62 66 66 L56 86 Z", P["canvas_b"], sw=2.4)


_RING = "M64 6 a58 58 0 1 0 0.01 0Z"


def _badge(c, bg, glyph, shape="circle"):
    """flat disc (or rounded tile) + clipped scenery + outline ring"""
    if shape == "circle":
        clip = '<circle cx="64" cy="64" r="56"/>'
        c.circle(64, 64, 58, bg, sw=0, hl=False, sh=False)
    else:
        clip = '<rect x="8" y="8" width="112" height="112" rx="18"/>'
        c.rect(6, 6, 116, 116, bg, r=20, sw=0, hl=False, sh=False)
    c.raw('<defs><clipPath id="bclip">%s</clipPath></defs><g clip-path="url(#bclip)">' % clip)
    glyph(c)
    c.raw('</g>')
    if shape == "circle":
        c.raw('<circle cx="64" cy="64" r="58" fill="none" stroke="%s" stroke-width="4.6"/>' % OUT)
        c.raw('<path d="M18 40 A52 52 0 0 1 52 14" fill="none" stroke="%s" stroke-opacity="0.55" stroke-width="2.4" stroke-linecap="round"/>' % light(bg, .5))
    else:
        c.raw('<rect x="6" y="6" width="116" height="116" rx="20" fill="none" stroke="%s" stroke-width="4.6"/>' % OUT)
        c.raw('<path d="M18 34 V26 Q18 18 26 18 H40" fill="none" stroke="%s" stroke-opacity="0.55" stroke-width="2.4" stroke-linecap="round"/>' % light(bg, .5))
    return c


TRAITS = [
    ("Space", "#14182c", g_space), ("Coast", P["sea_l"], g_coast), ("Beach", P["sea_l"], g_beach), ("Lake", P["moss"], g_lake),
    ("River", P["moss"], g_river), ("SwimWater", P["sea_l"], g_swim), ("HotSpring", "#9aa7a8", g_hotspring), ("Lava", P["basalt"], g_lava),
    ("Volcanic", "#d9a98a", g_volcanic), ("Hot", P["amber"], g_hot), ("Desert", P["sand"], g_desert), ("Shrubland", "#c7bd86", g_shrub),
    ("Ice", P["ice"], g_ice), ("WinterSnow", "#6f94b8", g_winter), ("SnowNow", "#8fb4cf", g_snownow), ("Mountain", P["glass"], g_mountain),
    ("Hills", P["glass"], g_hills), ("Cave", "#5d544c", g_cave), ("Forest", "#a9c78b", g_forest), ("Jungle", "#8dc06b", g_jungle),
    ("Grassland", P["glass"], g_grass), ("Wetland", "#8fc0bd", g_wetland), ("Glow", "#2a2f4a", g_glow), ("Wildlife", "#9db866", g_wildlife),
    ("ClearSky", "#1d2a4a", g_clearsky), ("Ruins", "#cdbf98", g_ruins), ("Landmark", "#e4d7b0", g_landmark), ("Pen", "#a9c78b", g_pen),
]


def _reg_trait(name, bg, fn):
    @tex(A_DIR + "Trait_" + name, "single", (1, 1), ppc=128, grain=0, doc="Map-trait chip icon: " + name)
    def _t(view, cells, masked):
        return _badge(_icon(cells, masked), bg, fn)


for _n, _bg, _fn in TRAITS:
    _reg_trait(_n, _bg, _fn)


def _reg_tile(name, bg, fn, doc):
    @tex(A_DIR + name, "single", (1, 1), ppc=128, grain=0, doc=doc)
    def _t(view, cells, masked):
        return _badge(_icon(cells, masked), bg, fn, "tile")


_reg_tile("Theme_Shore", P["sea_l"], g_coast, "Theme dropdown icon: shore")
_reg_tile("Theme_Snow", "#6f94b8", g_winter, "Theme dropdown icon: snow")
_reg_tile("Theme_Wild", "#a9c78b", g_forest, "Theme dropdown icon: wild")
_reg_tile("Theme_Heat", P["sand"], g_desert, "Theme dropdown icon: heat")
_reg_tile("Theme_Underground", "#5d544c", g_cave, "Theme dropdown icon: underground")
_reg_tile("Theme_Everywhere", P["glass"], g_compass, "Theme dropdown icon: everywhere")
_reg_tile("Tab_Attractions", "#f0c96a", g_binoc, "Architect tab icon: attractions (binoculars)")
_reg_tile("Page_Header", P["glass"], g_scene, "Attractions page header icon: a postcard scene")
