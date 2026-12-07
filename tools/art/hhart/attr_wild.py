"""1.4.0 Attractions, theme Wild: buildings, the kite fleck and the treehouse bed (owned by the Wild/Underground content agent, wave 3).

Jungle green, timber and rope, lanterns. Fixed colours (the defs use costList, not stuff), so nothing here is masked.
Shared helpers (_leaf, _rope, _lantern, _planks, _tuft) are also used by attr_underground.py.
"""
import math
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_

ROPE = "#cfae72"
ROPE_D = "#9c7c46"
TRUNK = "#6a4a2e"


# ------------------------------------------------------------------ shared helpers
def _leaf(c, x, y, ang, s, col=None, sw=2.4):
    """one pointed leaf, tip pointing along `ang` degrees (0 = up)"""
    col = col or P["jungle"]
    d = "M0 0 Q%s %s 0 %s Q%s %s 0 0Z" % (f2(11), f2(-15), f2(-34), f2(-11), f2(-15))
    c.raw('<g transform="translate(%s %s) rotate(%s) scale(%s)"><path d="%s" fill="%s" stroke="%s" stroke-width="%s" stroke-linejoin="round"/>'
          '<path d="M0 -3 L0 -28" stroke="%s" stroke-width="%s" stroke-linecap="round" fill="none"/></g>'
          % (f2(x), f2(y), f2(ang), f2(s), d, col, OUT, f2(sw / s), dark(col, .3), f2(1.6 / s)))


def _tuft(c, x, y, s=1.0, col=None):
    col = col or P["moss"]
    for a in (-28, 0, 26):
        _leaf(c, x, y, a, 0.55 * s, col, sw=2)


def _rope(c, pts, w=4.2):
    c.pline(pts, OUT, w + 3)
    c.pline(pts, ROPE, w)
    c.pline(pts, light(ROPE, .35), w * .3)


def _lantern(c, x, y, s=1.0, halo=True):
    """small hooded lantern hanging from (x, y) (the ring); the body is below"""
    if halo:
        c.glow(x, y + 22 * s, 38 * s, "#ffd37a", .55)
    c.line(x, y - 8 * s, x, y + 4 * s, OUT, 3 * s)
    c.rect(x - 9 * s, y + 3 * s, 18 * s, 6 * s, P["iron"], r=2, sw=2)
    c.rect(x - 8 * s, y + 9 * s, 16 * s, 22 * s, P["glass"], r=3, sw=2.6, hl=False)
    c.path("M%s %s C%s %s %s %s %s %s C%s %s %s %s %s %s Z" % (
        f2(x), f2(y + 12 * s), f2(x + 5 * s), f2(y + 17 * s), f2(x + 5 * s), f2(y + 25 * s), f2(x), f2(y + 28 * s),
        f2(x - 5 * s), f2(y + 25 * s), f2(x - 5 * s), f2(y + 17 * s), f2(x), f2(y + 12 * s)), P["flame"], sw=0)
    c.path("M%s %s C%s %s %s %s %s %s C%s %s %s %s %s %s Z" % (
        f2(x), f2(y + 17 * s), f2(x + 2.5 * s), f2(y + 20 * s), f2(x + 2.5 * s), f2(y + 24 * s), f2(x), f2(y + 26 * s),
        f2(x - 2.5 * s), f2(y + 24 * s), f2(x - 2.5 * s), f2(y + 20 * s), f2(x), f2(y + 17 * s)), P["flame_l"], sw=0)
    c.rect(x - 9 * s, y + 29 * s, 18 * s, 5 * s, P["iron"], r=2, sw=2)


def _planks(c, f, x, y, w, h, n, base=None, along_y=True, sw=2.4):
    """n boards filling the local rect; boards run along local y (separated across x) or along x"""
    base = base or P["wood_l"]
    for k in range(n):
        col = base if k % 2 == 0 else mix(base, P["wood"], .45)
        if along_y:
            c.rect(*f.r(x + k * w / n, y, w / n, h), col, r=2, sw=sw, hl=k == 0, sh=k == n - 1)
        else:
            c.rect(*f.r(x, y + k * h / n, w, h / n), col, r=2, sw=sw, hl=k == 0, sh=k == n - 1)


def _nails(c, pts, r=2.2):
    for x, y in pts:
        c.dot(x, y, r, P["dsteel"])


# ------------------------------------------------------------------ #9 Wildlife hide
@tex("Things/HH/Attractions/ObservationHide", "multi", (2, 2), doc="Wildlife hide core: low timber hut with a turf roof and a viewing slit, 2x2")
def observation_hide(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["moss"], apron=62, margin=10, r=12, front=P["wood"], m=None)
    # turf roof: darker patches, ridge beam, tufts
    for fx, fy, r in ((.22, .3, 15), (.7, .22, 13), (.5, .62, 16), (.85, .66, 11), (.14, .78, 10)):
        x, y = f.pt(f.w * fx, f.h * fy)
        c.ellipse(x, y, r * 1.3, r, mix(P["moss"], P["jungle"], .5), sw=0, hl=False, sh=False)
    c.rect(*f.r(6, f.h * .46, f.w - 12, 13), P["wood_d"], r=5, sw=3)
    for fx, fy in ((.2, .15), (.62, .12), (.35, .78), (.78, .8), (.9, .35)):
        _tuft(c, *f.pt(f.w * fx, f.h * fy), 0.95)
    # timber wall (front face): boards, a viewing slit, a door on the south face
    fy0 = c.H - 10 - 62 - 12 - 2
    for k in range(6):
        x = 14 + k * (c.W - 28) / 6
        c.line(x, fy0 + 10, x, c.H - 14, P["wood_d"], 2.2)
    if view == "south":
        c.rect(c.W * .5 - 20, fy0 + 14, 40, 36, P["wood_d"], r=3, sw=2.8, hl=False)
        c.rect(c.W * .5 - 12, fy0 + 20, 24, 24, mix(P["wood_d"], P["wood"], .3), r=2, sw=0, hl=False, sh=False)
        c.rect(c.W * .14, fy0 + 20, c.W * .3, 9, "#1a1310", r=3, sw=2.6, hl=False, sh=False)
        c.rect(c.W * .56, fy0 + 20, c.W * .3, 9, "#1a1310", r=3, sw=2.6, hl=False, sh=False)
    elif view == "east":
        c.rect(c.W * .3, fy0 + 20, c.W * .4, 9, "#1a1310", r=3, sw=2.6, hl=False, sh=False)
    else:
        c.rect(c.W * .3, fy0 + 22, c.W * .4, 28, P["wood_d"], r=3, sw=2.6, hl=False)
    return c


@tex("Things/HH/Attractions/BirdFeeder", "single", (1, 1), doc="Wildlife hide add-on: bird feeder house on a post with a seed dish and a visitor, 1x1")
def bird_feeder(view, cells, masked):
    c = Canvas(1, 1)
    c.ellipse(64, 114, 28, 8, mix(P["moss"], P["jungle"], .4), sw=0, hl=False, sh=False)
    c.rect(57, 66, 14, 50, P["wood_d"], r=3, sw=3)
    c.rect(34, 36, 60, 38, P["wood_l"], r=4, sw=3.2)
    c.circle(64, 56, 9, "#241811", sw=2.4, hl=False, sh=False)
    c.poly([(26, 40), (64, 8), (102, 40)], P["red"], sw=3.4)
    c.line(64, 10, 64, 38, dark(P["red"], .3), 2)
    c.ellipse(64, 90, 24, 8, P["cream"], sw=2.8)
    for dx in (-12, -2, 9, 16):
        c.dot(64 + dx, 90 + (dx % 3) - 1, 2.2, P["yolk"])
    c.ellipse(86, 78, 8, 6, P["blue"], sw=2.2, hl=False, sh=False)
    c.poly([(93, 77), (99, 79), (93, 81)], P["amber"], sw=1.6)
    c.dot(88, 76, 1.4, OUT)
    return c


# ------------------------------------------------------------------ #10 Nature trail
@tex("Things/HH/Attractions/TrailPost", "multi", (1, 1), doc="Nature trail core: signpost with an arrow board and a leaf badge, 1x1")
def trail_post(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.ellipse(64, 112, 30, 9, mix(P["moss"], P["jungle"], .4), sw=0, hl=False, sh=False)
    c.rect(55, 22, 18, 94, P["wood_d"], r=5, sw=3.4)
    if view == "south":
        c.poly([(18, 34), (84, 34), (108, 52), (84, 70), (18, 70)], P["wood_l"], sw=3.4)
        for x in (28, 32):
            pass
        c.line(26, 44, 78, 44, P["wood_d"], 2); c.line(26, 60, 78, 60, P["wood_d"], 2)
        _leaf(c, 50, 64, 20, 1.15, P["jungle"], sw=2)
        c.rect(26, 78, 46, 22, P["canvas_a"], r=3, sw=2.8)
        c.line(32, 85, 66, 85, P["wood_d"], 2); c.line(32, 93, 58, 93, P["wood_d"], 2)
    elif view == "north":
        c.poly([(110, 34), (44, 34), (20, 52), (44, 70), (110, 70)], mix(P["wood_l"], P["wood"], .5), sw=3.4)
        c.line(52, 44, 102, 44, P["wood_d"], 2); c.line(52, 60, 102, 60, P["wood_d"], 2)
    else:
        c.rect(52, 32, 24, 40, P["wood_l"], r=4, sw=3.2)
        c.poly([(52, 34), (76, 34), (64, 20)], P["wood_d"], sw=2.4)
        c.rect(70, 82, 8, 22, P["canvas_a"], r=2, sw=2.4)
    c.circle(64, 118, 5, P["stone"], sw=2.2)
    return c


@tex("Things/HH/Attractions/TrailMarker", "single", (1, 1), doc="Nature trail add-on: small cairn with a painted blaze, 1x1")
def trail_marker(view, cells, masked):
    c = Canvas(1, 1)
    c.ellipse(64, 112, 36, 10, mix(P["moss"], P["jungle"], .4), sw=0, hl=False, sh=False)
    c.ellipse(64, 100, 34, 16, P["stone"], sw=3.2)
    c.ellipse(60, 76, 26, 14, mix(P["stone"], P["steel"], .3), sw=3)
    c.ellipse(66, 54, 18, 11, P["stone"], sw=3)
    c.ellipse(63, 36, 11, 8, mix(P["stone"], P["pale"], .3), sw=2.8)
    c.rect(58, 30, 10, 9, P["canvas_b"], r=2, sw=0, hl=False, sh=False)
    _tuft(c, 28, 104, 1.1)
    _tuft(c, 100, 108, 1.0)
    return c


# ------------------------------------------------------------------ #11 Research station
@tex("Things/HH/Attractions/FieldStation", "multi", (3, 2), doc="Research station core: canvas-roofed field station with a counter, jars and a clipboard, 3x2")
def field_station(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["canvas_a"], apron=54, margin=10, r=11, front=P["wood"], m=None)
    n = 7 if view != "east" else 5
    for k in range(n):                                                       # striped canvas roof, stripes along the long side
        if view == "east":
            c.rect(*f.r(0, k * f.h / n, f.w, f.h / n), P["jungle"] if k % 2 == 0 else P["canvas_a"], r=0, sw=0, hl=False, sh=False)
        else:
            c.rect(*f.r(k * f.w / n, 0, f.w / n, f.h), P["jungle"] if k % 2 == 0 else P["canvas_a"], r=0, sw=0, hl=False, sh=False)
    c.rect(*f.r(0, 0, f.w, f.h), None, r=6, sw=3, hl=False, sh=False)
    x, y = f.pt(f.w * .5, f.h * .5)
    c.circle(x, y, 12, P["wood_d"], sw=2.6)                                  # roof pole cap
    fy0 = c.H - 10 - 54 - 11
    c.rect(14, fy0 + 8, c.W - 28, 10, P["wood_l"], r=3, sw=2.6)             # counter board
    jars = 5 if view != "east" else 3
    for k in range(jars):
        jx = 26 + k * (c.W - 52) / max(1, jars - 1) if jars > 1 else c.W / 2
        col = (P["emerald"], P["amber"], P["violet"], P["teal"], P["red_l"])[k % 5]
        c.rect(jx - 8, fy0 - 6, 16, 22, P["glass"], r=3, sw=2.4, hl=False)
        c.rect(jx - 5, fy0 + 3, 10, 10, col, r=2, sw=0, hl=False, sh=False)
        c.rect(jx - 6, fy0 - 9, 12, 5, P["wood_d"], r=2, sw=2)
    if view == "south":
        c.rect(c.W * .43, fy0 + 26, 34, 22, P["paper"], r=2, sw=2.4)        # clipboard
        for k in range(3):
            c.line(c.W * .43 + 5, fy0 + 32 + k * 5, c.W * .43 + 28, fy0 + 32 + k * 5, P["wood_d"], 1.4)
    return c


@tex("Things/HH/Attractions/SpecimenTable", "multi", (2, 1), doc="Research station add-on: table with pinned butterflies, a pressed leaf and a jar, 2x1")
def specimen_table(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=22, margin=9, r=8, m=None)
    c.rect(*f.r(f.w * .05, f.h * .12, f.w * .4, f.h * .76), P["paper"], r=3, sw=2.4)    # specimen board
    for k, col in enumerate((P["blue"], P["amber"], P["red_l"])):
        x, y = f.pt(f.w * (.12 + k * .11), f.h * (.3 + (k % 2) * .28))
        c.poly([(x - 8, y - 5), (x, y), (x - 8, y + 5)], col, sw=1.6)
        c.poly([(x + 8, y - 5), (x, y), (x + 8, y + 5)], light(col, .2), sw=1.6)
        c.dot(x, y, 1.8, OUT)
    _leaf(c, *f.pt(f.w * .62, f.h * .6), 70, 1.1, P["jungle"], sw=2)
    c.rect(*f.r(f.w * .76, f.h * .2, f.w * .14, f.h * .5), P["glass"], r=4, sw=2.6, hl=False)
    x, y = f.pt(f.w * .83, f.h * .5)
    c.circle(x, y, 7, P["leaf"], sw=0, hl=False, sh=False)
    return c


# ------------------------------------------------------------------ #12 Canopy walk
@tex("Things/HH/Attractions/BridgeTower", "multi", (2, 2), doc="Canopy walk core: timber platform with a winch drum, rope railing and a hanging lantern, 2x2")
def bridge_tower(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=56, margin=10, r=10, front=P["wood"], m=None)
    for k in range(5):                                                       # deck boards
        if view == "east":
            c.line(*f.pt(0, f.h * (k + 1) / 6), *f.pt(f.w, f.h * (k + 1) / 6), P["wood_d"], 2.4)
        else:
            c.line(*f.pt(f.w * (k + 1) / 6, 0), *f.pt(f.w * (k + 1) / 6, f.h), P["wood_d"], 2.4)
    fy0 = c.H - 10 - 56 - 10
    for k in (0.1, 0.9):                                                     # cross braces on the front face
        pass
    c.line(22, fy0 + 12, c.W / 2 - 6, c.H - 14, P["wood_d"], 4.5); c.line(c.W / 2 - 6, fy0 + 12, 22, c.H - 14, P["wood_d"], 4.5)
    c.line(c.W / 2 + 6, fy0 + 12, c.W - 22, c.H - 14, P["wood_d"], 4.5); c.line(c.W - 22, fy0 + 12, c.W / 2 + 6, c.H - 14, P["wood_d"], 4.5)
    # rope railing around the deck
    pts = [f.pt(8, f.h - 6), f.pt(8, 8), f.pt(f.w - 8, 8), f.pt(f.w - 8, f.h - 6)]
    _rope(c, pts, 3.6)
    for p in pts:
        c.rect(p[0] - 5, p[1] - 5, 10, 10, P["wood_d"], r=3, sw=2.4, hl=False)
    # winch drum with a coil of rope
    x, y = f.pt(f.w * .3, f.h * .5)
    c.circle(x, y, 20, P["wood_d"], sw=3.2)
    c.circle(x, y, 13, ROPE, sw=2.4)
    c.circle(x, y, 6, P["wood_d"], sw=2.2)
    _rope(c, [(x + 14, y + 4), f.pt(f.w * .75, f.h * .6), f.pt(f.w - 4, f.h * .6)], 3.4)
    lx, ly = f.pt(f.w * .78, f.h * .22)
    if view != "north":
        _lantern(c, lx, ly - 6, 0.8)
    return c


@tex("Things/HH/Attractions/RopeBridge", "multi", (1, 2), doc="Canopy walk add-on: planks between two ropes, 1x2")
def rope_bridge(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = Frame(view, (6, 6, c.W - 12, c.H - 12))
    rows = 9
    for k in range(rows):
        c.rect(*f.r(10, k * f.h / rows + 3, f.w - 20, f.h / rows - 4), P["wood_l"] if k % 2 else mix(P["wood_l"], P["wood"], .5), r=3, sw=2.6)
    for x in (6, f.w - 6):                                                   # side ropes and posts
        _rope(c, [f.pt(x, 2), f.pt(x, f.h - 2)], 4)
    for y in (4, f.h - 4):
        for x in (6, f.w - 6):
            px, py = f.pt(x, y)
            c.rect(px - 7, py - 7, 14, 14, P["wood_d"], r=4, sw=2.6, hl=False)
    return c


# ------------------------------------------------------------------ #13 Treehouse suite
@tex("Things/HH/Attractions/TreehouseBed", "multi", (2, 2), doc="Treehouse suite: double bed on a leafy plank platform with a green quilt, pillows, rope rail and a lantern, 2x2 (head at local y=0)")
def treehouse_bed(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = Frame(view, (8, 8, c.W - 16, c.H - 16))
    W, H = f.w, f.h
    # platform: rounded planks with a darker underside showing along the screen bottom
    c.rect(8, c.H - 34, c.W - 16, 26, P["wood_d"], r=10, sw=3.2, hl=False)
    c.rect(8, 8, c.W - 16, c.H - 30, P["wood_l"], r=12, sw=3.6)
    for k in range(1, 7):
        x1, y1 = f.pt(k * W / 7, 4)
        x2, y2 = f.pt(k * W / 7, H - 4)
        c.line(x1, y1, x2, y2, mix(P["wood_l"], P["wood_d"], .55), 2.2)
    # mattress (cream) with pillows at the head and the quilt below
    c.rect(*f.r(24, 20, W - 48, H - 50), P["cream"], r=10, sw=3.2)
    pw = (W - 48 - 18) / 2
    for k in range(2):
        c.rect(*f.r(30 + k * (pw + 6), 26, pw, 38), P["paper"], r=9, sw=2.8)
        px, py = f.pt(30 + k * (pw + 6) + pw / 2, 45)
        c.line(*f.pt(34 + k * (pw + 6), 38), *f.pt(26 + k * (pw + 6) + pw, 38), light(P["paper"], .4), 1.6)
    c.rect(*f.r(24, H * .43, W - 48, H * .52 - 30), P["jungle"], r=9, sw=3.2)
    c.rect(*f.r(24, H * .43, W - 48, 16), P["cream"], r=7, sw=2.6)           # folded sheet at the top of the quilt
    for k in range(5):                                                       # leaf-pattern stitching on the quilt
        for j in range(2):
            x, y = f.pt(44 + k * (W - 88) / 4, H * .43 + 38 + j * 28)
            _leaf(c, x, y, 35 + (k + j) % 2 * 40, .62, P["moss"], sw=1.6)
    # rope rail and corner posts
    pts = [f.pt(10, H - 12), f.pt(10, 10), f.pt(W - 10, 10), f.pt(W - 10, H - 12)]
    _rope(c, pts, 3.4)
    for px, py in pts:
        c.rect(px - 6, py - 6, 12, 12, P["wood_d"], r=4, sw=2.4, hl=False)
    # trailing leaves at the corners (jungle)
    for (fx, fy, a) in ((6, 6, 130), (W - 8, 4, -140), (W - 6, H - 8, -40), (4, H - 6, 50)):
        x, y = f.pt(fx, fy)
        _leaf(c, x, y, a, 1.15, P["jungle"], sw=2.4)
        _leaf(c, x, y, a + 28, .95, P["moss"], sw=2.2)
    if view != "north":
        lx, ly = f.pt(W - 22, 22)
        c.glow(lx, ly, 26, "#ffd37a", .5)
        c.circle(lx, ly, 6.5, P["flame_l"], sw=2.2, hl=False, sh=False)
    return c


@tex("Things/HH/Attractions/RopeLadder", "multi", (1, 1), doc="Treehouse suite add-on: rope ladder with wooden rungs hanging from a bracket, 1x1")
def rope_ladder(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    if view == "east":
        c.rect(10, 8, 18, 112, P["wood_d"], r=5, sw=3.2)                      # trunk edge
        c.line(34, 22, 62, 118, OUT, 7); c.line(34, 22, 62, 118, ROPE, 4)
        c.line(52, 20, 80, 116, OUT, 7); c.line(52, 20, 80, 116, ROPE, 4)
        for k in range(6):
            t = (k + .5) / 6
            x1, y1 = 34 + 28 * t, 22 + 96 * t
            c.line(x1, y1, x1 + 18, y1 - 2, P["wood_l"], 6); c.line(x1, y1, x1 + 18, y1 - 2, OUT, 1.2)
        return c
    c.rect(24, 6, 80, 14, P["wood_d"], r=4, sw=3)                           # bracket
    for x in (38, 90):
        _rope(c, [(x, 18), (x, 120)], 4)
    for k in range(6):
        y = 30 + k * 16
        c.rect(36, y, 56, 9, P["wood_l"] if view == "south" else mix(P["wood_l"], P["wood"], .5), r=3, sw=2.4)
    c.ellipse(64, 122, 24, 5, mix(P["moss"], P["jungle"], .4), sw=0, hl=False, sh=False)
    return c


# ------------------------------------------------------------------ #14 Kite meadow
@tex("Things/HH/Attractions/KiteStall", "multi", (1, 1), doc="Kite meadow core: little stall with a striped awning, a kite rack and spools, 1x1")
def kite_stall(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=34, margin=10, r=8, m=None)
    for k in range(6):                                                       # striped awning over the counter
        c.rect(*f.r(k * f.w / 6, 0, f.w / 6, f.h * .5), P["canvas_b"] if k % 2 == 0 else P["canvas_a"], r=0, sw=0, hl=False, sh=False)
    c.rect(*f.r(0, 0, f.w, f.h * .5), None, r=4, sw=2.6, hl=False, sh=False)
    for k, col in enumerate((P["blue"], P["amber"], P["emerald"])):          # rented kites lying on the counter
        x, y = f.pt(f.w * (.2 + k * .3), f.h * .78)
        c.poly([(x, y - 12), (x + 9, y), (x, y + 12), (x - 9, y)], col, sw=2.2)
        c.line(x, y - 12, x, y + 12, OUT, 1.2); c.line(x - 9, y, x + 9, y, OUT, 1.2)
    fy = c.H - 10 - 34
    c.rect(14, fy + 6, c.W - 28, 8, P["wood_d"], r=3, sw=2.4)
    for k in range(3):
        c.circle(28 + k * 36, fy + 22, 7, (P["red_l"], P["gold"], P["teal"])[k], sw=2.4)
    return c


@tex("Things/HH/Attractions/KitePole", "single", (1, 1), doc="Kite meadow add-on: pole with a red and white windsock, 1x1")
def kite_pole(view, cells, masked):
    c = Canvas(1, 1)
    c.ellipse(46, 114, 26, 8, mix(P["moss"], P["jungle"], .4), sw=0, hl=False, sh=False)
    c.rect(40, 16, 12, 100, P["wood_l"], r=4, sw=3)
    c.circle(46, 16, 7, P["steel"], sw=2.4)
    xs = [52, 64, 76, 88, 100]
    for k in range(4):
        h0, h1 = 28 - k * 3.5, 28 - (k + 1) * 3.5
        c.poly([(xs[k], 14 + k * 2 - h0 / 2 + 4), (xs[k + 1], 14 + (k + 1) * 2 - h1 / 2 + 4), (xs[k + 1], 14 + (k + 1) * 2 + h1 / 2 + 4), (xs[k], 14 + k * 2 + h0 / 2 + 4)],
               P["canvas_b"] if k % 2 == 0 else P["canvas_a"], sw=2.6)
    return c


@tex("Things/HH/Attractions/Kite", "single", (1, 1), doc="Fleck: a diamond kite with a bow tail, drawn above visitors of the kite meadow")
def kite_fleck(view, cells, masked):
    c = Canvas(1, 1)
    cx, cy = 64, 42
    c.pline([(cx, cy + 34), (cx - 6, cy + 54), (cx + 8, cy + 70), (cx - 8, cy + 86), (cx - 28, cy + 96)], OUT, 4.2)
    c.pline([(cx, cy + 34), (cx - 6, cy + 54), (cx + 8, cy + 70), (cx - 8, cy + 86), (cx - 28, cy + 96)], "#f1e7c9", 2)
    for i, col in enumerate((P["red_l"], P["blue"], P["gold"])):
        x, y = (cx - 6, cy + 54) if i == 0 else ((cx + 8, cy + 70) if i == 1 else (cx - 8, cy + 86))
        c.poly([(x, y), (x - 8, y - 6), (x - 8, y + 6)], col, sw=1.8); c.poly([(x, y), (x + 8, y - 6), (x + 8, y + 6)], col, sw=1.8)
    c.poly([(cx, cy - 34), (cx + 28, cy), (cx, cy + 34), (cx - 28, cy)], P["canvas_b"], sw=3.6)
    c.poly([(cx, cy - 34), (cx + 28, cy), (cx, cy), (cx - 28, cy)], P["gold"], sw=0)
    c.poly([(cx, cy), (cx + 28, cy), (cx, cy + 34)], P["blue"], sw=0)
    c.poly([(cx, cy - 34), (cx + 28, cy), (cx, cy + 34), (cx - 28, cy)], None, sw=3.6)
    c.line(cx, cy - 34, cx, cy + 34, OUT, 2.2); c.line(cx - 28, cy, cx + 28, cy, OUT, 2.2)
    return c


# ------------------------------------------------------------------ #21 Bog boardwalk
@tex("Things/HH/Attractions/BoardwalkPost", "single", (1, 1), doc="Bog boardwalk core: tarred piling with a rope loop and a red flag, 1x1")
def boardwalk_post(view, cells, masked):
    c = Canvas(1, 1)
    c.ellipse(64, 112, 34, 10, "#5b6b3a", sw=0, hl=False, sh=False)
    c.ellipse(64, 112, 24, 6, P["foam"], sw=0, hl=False, sh=False)
    c.rect(52, 30, 24, 84, "#3f2c1e", r=8, sw=3.4)
    c.ellipse(64, 30, 12, 6, "#5a3f2a", sw=2.6, hl=False, sh=False)
    for y in (58, 66, 74):
        c.line(52, y, 76, y + 4, ROPE_D, 2.6)
    c.line(64, 30, 64, 8, OUT, 4.4); c.line(64, 30, 64, 8, P["wood_l"], 2)
    c.poly([(64, 8), (96, 16), (64, 26)], P["canvas_b"], sw=2.8)
    return c


@tex("Things/HH/Attractions/BoardwalkPlank", "multi", (1, 1), doc="Bog boardwalk add-on: a section of planks on tarred stringers, 1x1")
def boardwalk_plank(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = Frame(view, (4, 4, c.W - 8, c.H - 8))
    for y in (10, f.h - 18):                                                 # stringers peek out at both ends
        c.rect(*f.r(0, y, f.w, 8), "#3f2c1e", r=3, sw=2.4, hl=False)
    rows = 5
    for k in range(rows):
        c.rect(*f.r(6, k * (f.h - 8) / rows + 4, f.w - 12, (f.h - 8) / rows - 3), P["wood_l"] if k % 2 else mix(P["wood_l"], P["wood"], .5), r=3, sw=2.6)
    return c


# ------------------------------------------------------------------ #25 Glow walk
def _glow_color():
    return "#9ff0c2"


@tex("Things/HH/Attractions/GlowPost", "multi", (1, 1), doc="Glow walk core: wooden post with an arm and a glass lantern that burns green-gold, 1x1")
def glow_post(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.ellipse(64, 114, 28, 8, mix(P["moss"], P["jungle"], .4), sw=0, hl=False, sh=False)
    c.rect(55, 30, 16, 86, P["wood_d"], r=5, sw=3.4)
    c.glow(86, 52, 52, _glow_color(), .6)
    if view != "east":
        sx = 1 if view == "south" else -1
        c.line(63, 36, 63 + 22 * sx, 36, OUT, 6); c.line(63, 36, 63 + 22 * sx, 36, P["wood_l"], 3)
        x = 63 + 22 * sx
        c.line(x, 36, x, 42, OUT, 3)
        c.rect(x - 11, 42, 22, 28, P["glass"], r=4, sw=3, hl=False)
        c.circle(x, 56, 7, "#d6ffb0", sw=0, hl=False, sh=False)
        c.circle(x, 56, 3.5, "#fff6c2", sw=0, hl=False, sh=False)
        c.rect(x - 12, 38, 24, 6, P["iron"], r=2, sw=2.2); c.rect(x - 12, 68, 24, 5, P["iron"], r=2, sw=2.2)
    else:
        c.rect(52, 36, 22, 30, P["glass"], r=4, sw=3, hl=False)
        c.circle(63, 51, 7, "#d6ffb0", sw=0, hl=False, sh=False)
    return c


@tex("Things/HH/Attractions/GlowLantern", "single", (1, 1), doc="Glow walk add-on: glass jar on a low stand with something luminous inside, 1x1")
def glow_lantern(view, cells, masked):
    c = Canvas(1, 1)
    c.ellipse(64, 112, 28, 8, mix(P["moss"], P["jungle"], .4), sw=0, hl=False, sh=False)
    c.glow(64, 70, 54, _glow_color(), .65)
    c.rect(44, 96, 40, 14, P["wood_d"], r=5, sw=3)
    c.rect(46, 52, 36, 46, P["glass"], r=12, sw=3.2, hl=False)
    c.circle(64, 76, 11, "#d6ffb0", sw=0, hl=False, sh=False)
    c.circle(64, 76, 5, "#fff6c2", sw=0, hl=False, sh=False)
    for (x, y) in ((54, 66), (74, 84), (56, 88)):
        c.dot(x, y, 2, "#fff6c2")
    c.rect(48, 44, 32, 10, P["iron"], r=4, sw=2.6)
    c.pline([(52, 44), (64, 28), (76, 44)], OUT, 3)
    return c
