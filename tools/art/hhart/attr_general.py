"""1.4.0 Attractions, theme General: buildings and icons of the General attractions (owned by the General content agent, wave 3).

Add textures here with @tex("Things/HH/Attractions/<Name>", ...) and @tex("UI/HH/Attractions/<Name>", ...); see tools/art/README.md.
Palette entries for the themes live in style.P (sand, sea, foam, snow, ice, lava, ember, basalt, jungle, moss, canvas_a/canvas_b).
"""
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_
from .city import hline


# ------------------------------------------------------------------ #1 Overlook (sample of the core package)
@tex("Things/HH/Attractions/ViewingDeck", "multi", (2, 2), doc="Overlook core: raised plank deck with a railing on three sides and a bench, 2x2")
def viewing_deck(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=26, m=None)
    n = 7
    for k in range(1, n):                                                   # planks
        hline(c, f, 6, f.w - 6, k * f.h / n, dark(P["wood_l"], .3), 2.4)
    # railing: posts and a top rail at the back and both sides (open towards the viewer = the view)
    rail = P["wood_d"]
    c.pline(f.pts([(6, f.h - 10), (6, 8), (f.w - 6, 8), (f.w - 6, f.h - 10)]), OUT, 10)
    c.pline(f.pts([(6, f.h - 10), (6, 8), (f.w - 6, 8), (f.w - 6, f.h - 10)]), rail, 5)
    for (x, y) in [(6, 8), (f.w / 2, 8), (f.w - 6, 8), (6, f.h / 2), (f.w - 6, f.h / 2), (6, f.h - 10), (f.w - 6, f.h - 10)]:
        px, py = f.pt(x, y)
        c.circle(px, py, 6, rail, sw=2.6, hl=False)
    # a small bench and a pennant
    c.rect(*f.r(f.w * .3, 18, f.w * .4, 16), P["wood_d"], r=3, sw=2.4)
    px, py = f.pt(f.w - 6, 8)
    c.line(px, py, px, py - 34, OUT, 3)
    c.poly([(px, py - 34), (px + 22, py - 28), (px, py - 22)], P["amber"], sw=2.2)
    return c


@tex("Things/HH/Attractions/CoinTelescope", "multi", (1, 1), doc="Overlook add-on: coin-operated telescope on a post, 1x1")
def coin_telescope(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.ellipse(64, 104, 26, 10, P["stone"], sw=2.6, hl=False)               # foot
    c.rect(58, 52, 12, 52, P["iron"], r=3, sw=2.8)                          # post
    c.rect(44, 58, 40, 18, P["teal"], r=5, sw=2.8)                          # coin box
    c.dot(64, 66, 3, P["gold"])
    if view == "east":
        c.rect(30, 30, 70, 20, P["silver"], r=8, sw=3)                      # tube side view
        c.circle(100, 40, 11, P["glass"], sw=2.6)
    else:
        c.rect(46, 22, 36, 34, P["silver"], r=10, sw=3)                     # tube seen end-on
        c.circle(64, 38, 11, P["glass"] if view == "south" else P["dsteel"], sw=2.6)
    return c


# ------------------------------------------------------------------ helpers
def _bar(cx, cy, length, thick, ang, fill, c, sw=2.8):
    """A rotated rectangle (tube, plank) as a polygon; ang in degrees, 0 = pointing right."""
    import math
    a = math.radians(ang)
    dx, dy = math.cos(a) * length / 2, math.sin(a) * length / 2
    nx, ny = -math.sin(a) * thick / 2, math.cos(a) * thick / 2
    pts = [(cx - dx + nx, cy - dy + ny), (cx + dx + nx, cy + dy + ny), (cx + dx - nx, cy + dy - ny), (cx - dx - nx, cy - dy - ny)]
    c.poly(pts, fill, sw=sw)


def _checks(c, f, x, y, w, h, nx, ny, a, b):
    """A checked cloth: nx x ny squares of alternating colours on the frame f."""
    for i in range(nx):
        for j in range(ny):
            c.rect(*f.r(x + i * w / nx, y + j * h / ny, w / nx, h / ny), a if (i + j) % 2 == 0 else b, r=0, sw=0, hl=False, sh=False)
    c.rect(*f.r(x, y, w, h), None, r=3, sw=2.4, hl=False, sh=False)


# ------------------------------------------------------------------ #2 Picnic grounds
@tex("Things/HH/Attractions/PicnicTable", "multi", (2, 1), doc="Picnic grounds core: plank table with a checked cloth and a bench on each long side, 2x1")
def picnic_table(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=20, m=None)
    for yy in (0, f.h - 16):                                                  # benches along both long sides
        c.rect(*f.r(4, yy, f.w - 8, 16), P["wood"], r=4, sw=2.6)
    _checks(c, f, 14, 20, f.w - 28, f.h - 40, 8, 3, P["canvas_a"], P["canvas_b"])  # cloth
    c.circle(*f.pt(f.w * .3, f.h * .5), 9, P["bread"], sw=2.4)                # a loaf and a bottle
    c.circle(*f.pt(f.w * .6, f.h * .45), 7, P["glass"], sw=2.4)
    c.circle(*f.pt(f.w * .72, f.h * .55), 7, P["tomato"], sw=2.4)
    return c


@tex("Things/HH/Attractions/PicnicBlanket", "single", (1, 1), doc="Picnic grounds add-on: checked blanket with a basket, 1x1")
def picnic_blanket(view, cells, masked):
    c = Canvas(1, 1)
    c.rect(14, 16, 100, 96, P["canvas_b"], r=6, sw=3.2)
    for i in range(5):
        for j in range(5):
            if (i + j) % 2 == 0:
                c.rect(18 + i * 18.4, 20 + j * 17.6, 18.4, 17.6, P["canvas_a"], r=0, sw=0, hl=False, sh=False)
    c.rect(14, 16, 100, 96, None, r=6, sw=3.2, hl=False, sh=False)
    c.ellipse(60, 66, 26, 18, P["wood_l"], sw=3)                               # basket
    c.pline([(40, 62), (60, 36), (80, 62)], OUT, 5); c.pline([(40, 62), (60, 36), (80, 62)], P["wood"], 2.4)
    c.circle(88, 88, 8, P["tomato"], sw=2.4)                                    # an apple
    return c


# ------------------------------------------------------------------ #3 Fire ring
@tex("Things/HH/Attractions/FireRing", "single", (3, 3), doc="Fire ring core: stone circle with crossed logs and embers on a patch of dark ground, 3x3")
def fire_ring(view, cells, masked):
    import math
    c = Canvas(3, 3)
    cx, cy = 192, 192
    c.ellipse(cx, cy + 6, 168, 160, P["sand_d"], sw=0, hl=False, sh=False)    # trodden ground
    c.circle(cx, cy, 104, P["coal"], sw=3.5, hl=False)
    for k in range(14):                                                        # ring of stones
        a = math.radians(k * 360 / 14 + 6)
        x, y = cx + 112 * math.cos(a), cy + 108 * math.sin(a)
        c.ellipse(x, y, 25, 20, P["stone"] if k % 3 else P["steel"], sw=3)
    c.circle(cx, cy, 62, P["basalt"], sw=0, hl=False, sh=False)
    for ang in (30, 100, 160):                                                 # crossed logs
        _bar(cx, cy, 120, 22, ang, P["wood"] if ang != 100 else P["wood_d"], c, sw=3)
    for dx, dy, r in ((-16, 8, 7), (20, -14, 6), (6, 24, 6), (-6, -22, 5)):  # embers
        c.dot(cx + dx, cy + dy, r, P["ember"])
    c.dot(cx + 4, cy + 2, 8, P["flame_l"])
    return c


@tex("Things/HH/Attractions/LogBench", "multi", (2, 1), doc="Fire ring add-on: a halved log bench with a bark side, 2x1")
def log_bench(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=22, m=None)
    for k in range(1, 5):
        hline(c, f, 8, f.w - 8, k * f.h / 5, dark(P["wood_l"], .22), 2.4)
    for xx in (6, f.w - 6):                                                    # end grain with rings
        px, py = f.pt(xx, f.h / 2)
        c.ellipse(px, py, 11, f.h * .46, P["wood"], sw=2.8)
        c.ellipse(px, py, 5, f.h * .24, P["wood_l"], sw=2, hl=False)
    return c


# ------------------------------------------------------------------ #4 Photo spot
@tex("Things/HH/Attractions/PhotoBackdrop", "multi", (2, 1), doc="Photo spot core: painted board with two face cut-outs on posts, 2x1")
def photo_backdrop(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    W, H = c.W, c.H
    if view == "east":                                                         # thin side of the board with its brace
        c.rect(W / 2 - 18, 10, 36, H - 34, P["wood_l"], r=5, sw=3.2)
        c.rect(W / 2 - 9, 10, 18, H - 34, P["canvas_a"], r=3, sw=2.2, hl=False)
        for y in (H * .22, H * .7):
            c.rect(W / 2 - 34, y, 68, 12, P["wood_d"], r=3, sw=2.6)
        return c
    c.rect(18, H - 30, 18, 22, P["wood_d"], r=3, sw=2.6); c.rect(W - 36, H - 30, 18, 22, P["wood_d"], r=3, sw=2.6)   # posts
    if view == "north":                                                        # back: bare planks and two braces
        c.rect(10, 8, W - 20, H - 38, P["wood_l"], r=7, sw=3.5)
        for k in range(1, 6):
            c.line(10 + k * (W - 20) / 6, 12, 10 + k * (W - 20) / 6, H - 34, dark(P["wood_l"], .3), 2.4)
        c.rect(24, 28, W - 48, 12, P["wood_d"], r=3, sw=2.6); c.rect(24, H - 70, W - 48, 12, P["wood_d"], r=3, sw=2.6)
        return c
    c.rect(10, 8, W - 20, H - 38, P["glass"], r=8, sw=3.5)                     # painted board: sky
    c.rect(14, H * .58, W - 28, H * .26, P["sea_l"], r=2, sw=0, hl=False, sh=False)   # sea
    c.rect(14, H * .74, W - 28, H * .15, P["sand"], r=2, sw=0, hl=False, sh=False)    # sand
    c.circle(W * .5, 34, 16, P["gold"], sw=2.6)                                # sun
    for x0, body, hat in ((W * .27, P["red_l"], P["gold"]), (W * .73, P["teal"], P["canvas_a"])):
        c.rect(x0 - 30, H * .52, 60, H * .34, body, r=12, sw=2.8)              # painted torsos
        c.ellipse(x0, H * .38, 20, 24, P["cream"], sw=3)                       # the cut-out for a face
        c.rect(x0 - 24, H * .2, 48, 8, hat, r=3, sw=2.4)
    c.rect(10, 8, W - 20, H - 38, None, r=8, sw=3.5, hl=False, sh=False)
    return c


# ------------------------------------------------------------------ #5 Animal exhibit
@tex("Things/HH/Attractions/ExhibitSign", "multi", (1, 1), doc="Animal exhibit core: signboard on a post with a paw print, 1x1")
def exhibit_sign(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.ellipse(64, 108, 24, 9, P["stone"], sw=2.6, hl=False)
    c.rect(58, 50, 12, 58, P["wood_d"], r=3, sw=2.8)
    w = 22 if view == "east" else 92
    c.rect(64 - w / 2, 16, w, 50, P["wood_l"], r=6, sw=3.2)
    if view == "south":
        c.ellipse(64, 46, 12, 10, P["wood_d"], sw=0, hl=False, sh=False)
        for dx, dy in ((-14, 30), (-5, 24), (6, 24), (15, 30)):
            c.dot(64 + dx, dy + 2, 4.6, P["wood_d"])
    elif view == "north":
        c.rect(40, 28, 48, 7, P["wood_d"], r=2, sw=0, hl=False, sh=False); c.rect(40, 44, 48, 7, P["wood_d"], r=2, sw=0, hl=False, sh=False)
    return c


@tex("Things/HH/Attractions/ViewingRail", "multi", (1, 1), doc="Animal exhibit add-on: a short wooden viewing rail, 1x1")
def viewing_rail(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    if view == "east":
        for y in (22, 56, 90):
            c.rect(46, y - 6, 36, 14, P["wood_d"], r=3, sw=2.4)
        c.rect(56, 12, 16, 104, P["wood_l"], r=4, sw=3)
        return c
    for x in (16, 100):
        c.rect(x, 40, 12, 62, P["wood_d"], r=3, sw=2.6)
    c.rect(8, 50, 112, 14, P["wood_l"], r=4, sw=3)
    c.rect(8, 78, 112, 12, P["wood"], r=4, sw=2.8)
    return c


# ------------------------------------------------------------------ #6 Stargazing
@tex("Things/HH/Attractions/StarPlatform", "multi", (2, 2), doc="Stargazing core: dark plank platform inlaid with a brass star and a low rail, 2x2")
def star_platform(view, cells, masked):
    import math
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["navy"], apron=24, m=None)
    for k in range(1, 8):
        hline(c, f, 6, f.w - 6, k * f.h / 8, dark(P["navy"], .3), 2.2)
    cx, cy = f.pt(f.w / 2, f.h / 2); R = min(f.w, f.h) * .3
    c.circle(cx, cy, R, P["dsteel"], sw=2.8)
    pts = []
    for k in range(10):
        r = R * .86 if k % 2 == 0 else R * .36
        a = math.radians(-90 + k * 36)
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    c.poly(pts, P["gold"], sw=2.6)
    for x, y in ((.12, .14), (.86, .2), (.2, .82), (.82, .78), (.5, .08)):    # little inlaid stars
        c.dot(*f.pt(f.w * x, f.h * y), 3.4, P["flame_l"])
    c.pline(f.pts([(6, f.h - 6), (6, 6), (f.w - 6, 6), (f.w - 6, f.h - 6)]), OUT, 8)   # rail
    c.pline(f.pts([(6, f.h - 6), (6, 6), (f.w - 6, 6), (f.w - 6, f.h - 6)]), P["wood_l"], 4)
    return c


@tex("Things/HH/Attractions/BrassTelescope", "multi", (1, 1), doc="Stargazing add-on: brass telescope on a tripod pointing at the sky, 1x1")
def brass_telescope(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.ellipse(64, 108, 34, 10, P["stone"], sw=0, hl=False, sh=False)
    for x0, x1 in ((64, 36), (64, 92), (64, 64)):                              # tripod
        c.line(x0, 66, x1, 108, OUT, 7); c.line(x0, 66, x1, 108, P["wood"], 3.4)
    ang = {"south": -55, "north": -125, "east": -35}.get(view, -55)
    _bar(66, 52, 78, 22, ang, P["gold"], c, sw=3.2)
    _bar(66, 52, 26, 27, ang, P["copper"], c, sw=2.8)
    c.circle(64, 66, 7, P["iron"], sw=2.6)
    return c
