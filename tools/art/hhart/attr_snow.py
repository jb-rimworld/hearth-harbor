"""1.4.0 Attractions, theme Snow: buildings and icons of the Snow attractions (owned by the Snow content agent, wave 3).

Add textures here with @tex("Things/HH/Attractions/<Name>", ...) and @tex("UI/HH/Attractions/<Name>", ...); see tools/art/README.md.
Palette entries for the themes live in style.P (sand, sea, foam, snow, ice, lava, ember, basalt, jungle, moss, canvas_a/canvas_b).
"""
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_
from .city import hline


# ------------------------------------------------------------------ #15 Snowball field (sample)
@tex("Things/HH/Attractions/SnowFort", "multi", (2, 1), doc="Snowball field core: low curved wall of packed snow blocks, 2x1")
def snow_fort(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["snow"], apron=34, m=None, front=P["snow_d"])
    rows, cols = 2, 5
    for r in range(rows):                                                     # block joints
        y = f.h * (r + 1) / (rows + 1)
        c.line(*f.pt(4, y), *f.pt(f.w - 4, y), P["snow_d"], 2.2)
        for k in range(cols):
            x = (k + (0.5 if r % 2 else 0)) * f.w / cols
            if 4 < x < f.w - 4:
                c.line(*f.pt(x, y - f.h / (rows + 1)), *f.pt(x, y), P["snow_d"], 2.2)
    for k in range(3):                                                        # a few ready snowballs
        px, py = f.pt(f.w * (.25 + k * .08), f.h * .85)
        c.circle(px, py, 7, P["snow"], sw=2.2)
    return c


@tex("Things/HH/Attractions/Scoreboard", "multi", (1, 1), doc="Snowball field add-on: chalk scoreboard on a post, 1x1")
def scoreboard(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.rect(58, 60, 12, 56, P["wood_d"], r=3, sw=2.6)
    c.rect(20, 14, 88, 54, P["wood"], r=6, sw=3.2)
    if view == "south":
        c.rect(28, 22, 72, 38, "#2f3a33", r=3, sw=2.2, hl=False)
        for k in range(4): c.line(34 + k * 7, 30, 34 + k * 7, 46, P["paper"], 2.2)
        c.line(30, 38, 60, 38, P["paper"], 2)
        for k in range(2): c.line(72 + k * 7, 30, 72 + k * 7, 46, P["paper"], 2.2)
    c.ellipse(64, 114, 26, 8, P["snow"], sw=2, hl=False)
    return c


@tex("Things/HH/Attractions/Snowball", "single", (1, 1), doc="Fleck: a thrown snowball")
def snowball(view, cells, masked):
    c = Canvas(1, 1)
    c.circle(64, 64, 26, P["snow"], sw=4)
    c.circle(56, 56, 8, "#ffffff", sw=0, hl=False, sh=False)
    return c


# ------------------------------------------------------------------ shared bits of the Snow buildings
def _snow_cap(c, f, x, y, w, h, n=5, lift=0):
    """a blanket of snow with a round-lobed lower edge on a roof (local frame coordinates)"""
    pts = [(x + 8, y), (x + w - 8, y), (x + w, y + 8), (x + w, y + h)]
    rr = w / (2 * n)
    for k in range(n - 1, -1, -1):
        cx = x + w * (k + .5) / n
        for px, py in arc_pts(cx, y + h, rr, rr * .8, 0, 180, 8):
            pts.append((px, py))
    pts += [(x, y + 8)]
    c.poly(f.pts(pts), P["snow"], sw=3)
    c.line(*f.pt(x + 10, y + 5), *f.pt(x + w - 10, y + 5), "#ffffff", 2)
    c.line(*f.pt(x + 12, y + h * .6), *f.pt(x + w * .5, y + h * .6), P["snow_d"], 2)


def _icicles(c, f, x0, x1, y, n=6):
    for k in range(n):
        px = x0 + (x1 - x0) * (k + .5) / n
        a = f.pt(px - 4, y); b = f.pt(px + 4, y); t = f.pt(px, y + 10 + (k % 3) * 4)
        c.poly([a, b, t], P["ice"], sw=1.8, hl=False, sh=False)


# ------------------------------------------------------------------ #16 Polar plunge
@tex("Things/HH/Attractions/WarmUpHut", "multi", (2, 2), doc="Polar plunge core: little timber hut with a snowy roof, chimney smoke and a blanket on a hook, 2x2")
def warmup_hut(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=46, front=P["wood"], m=None)
    for k in range(1, 8):                                                   # roof boards
        hline(c, f, 4, f.w - 4, k * f.h / 8, dark(P["wood_l"], .3), 2)
    hline(c, f, 0, f.w, f.h / 2, P["wood_d"], 5)                            # ridge
    _snow_cap(c, f, 8, 6, f.w - 16, f.h * .34, n=5)
    c.rect(*f.r(f.w * .66, f.h * .56, 26, 26), P["stone"], r=4, sw=2.8)     # chimney
    c.rect(*f.r(f.w * .66 + 5, f.h * .56 + 5, 16, 16), P["coal"], r=2, sw=0, hl=False, sh=False)
    cx, cy = f.pt(f.w * .66 + 13, f.h * .56 + 6)
    c.steam(cx, cy, h=46, n=2)
    if view == "south":                                                     # door and a red blanket on a peg
        y1 = c.H - 8
        c.rect(c.W / 2 - 22, y1 - 44, 44, 40, P["wood_d"], r=4, sw=2.8)
        c.circle(c.W / 2 + 12, y1 - 24, 3, P["gold"], sw=1.4, hl=False, sh=False)
        c.rect(c.W / 2 - 78, y1 - 40, 26, 32, P["red_l"], r=4, sw=2.6)
        c.line(c.W / 2 - 73, y1 - 30, c.W / 2 - 57, y1 - 30, P["cream"], 2.2)
    return c


@tex("Things/HH/Attractions/PlungeHole", "single", (1, 1), doc="Polar plunge add-on: a hole in the ice with a ladder, 1x1")
def plunge_hole(view, cells, masked):
    c = Canvas(1, 1)
    c.rect(10, 12, 108, 104, P["ice"], r=14, sw=3.2)
    c.line(20, 26, 44, 40, P["ice_d"], 2); c.line(98, 100, 82, 84, P["ice_d"], 2); c.line(100, 24, 88, 36, P["ice_d"], 2)
    c.ellipse(64, 68, 40, 32, P["snow"], sw=3)                              # snow rim
    c.ellipse(64, 68, 31, 24, "#2f5f78", sw=3, hl=False)                    # black-blue water
    c.ellipse(60, 64, 17, 11, "#4a86a0", sw=0, hl=False, sh=False)
    c.line(90, 56, 90, 100, OUT, 7); c.line(104, 58, 104, 102, OUT, 7)      # ladder rails
    c.line(90, 56, 90, 100, P["steel"], 3.4); c.line(104, 58, 104, 102, P["steel"], 3.4)
    for y in (66, 78, 90):
        c.line(90, y, 104, y, OUT, 5); c.line(90, y, 104, y, P["silver"], 2.4)
    return c


# ------------------------------------------------------------------ #17 Guest igloo (a bed: head at the north end of the south view)
@tex("Things/HH/Attractions/GuestIgloo", "multi", (2, 2), doc="Guest igloo bed: cut-away snow dome, fur bed with pillows inside and a short entrance tunnel, 2x2")
def guest_igloo(view, cells, masked):
    import math
    c = canvas_for_(cells, view, masked)
    cx, cy, R = c.W / 2, c.H / 2, 104
    d = {"south": (0, 1), "north": (0, -1), "east": (1, 0)}[view]            # the tunnel side; the pillows lie opposite
    perp = (-d[1], d[0])

    def at(u, v):                                                           # u across the bed, v along it (toward the tunnel)
        return (cx + d[0] * v + perp[0] * u, cy + d[1] * v + perp[1] * u)
    # entrance tunnel (behind the wall ring)
    if d[0] == 0:
        y0 = cy + R - 28 if d[1] > 0 else cy - R - 18
        c.rect(cx - 30, y0, 60, 46, P["snow"], r=20, sw=3.2, hl=False, dk=.15)
        c.ellipse(cx, cy + d[1] * (R + 8), 18, 12, "#2a3c4a", sw=2.4, hl=False, sh=False)
    else:
        c.rect(cx + R - 30, cy - 30, 46, 60, P["snow"], r=18, sw=3.2, hl=False, dk=.15)
        c.ellipse(cx + R + 8, cy, 12, 18, "#2a3c4a", sw=2.4, hl=False, sh=False)
    c.circle(cx, cy, R, P["snow"], sw=4)                                    # the wall ring of snow blocks
    for k in range(16):
        a = math.radians(k * 22.5)
        c.line(cx + math.cos(a) * 80, cy + math.sin(a) * 80, cx + math.cos(a) * (R - 3), cy + math.sin(a) * (R - 3), P["snow_d"], 2.4)
    c.circle(cx, cy, 82, P["snow_d"], sw=3, hl=False, sh=False)
    c.circle(cx, cy, 72, P["ice"], sw=2.6, hl=False)                        # ice floor, roof cut away
    c.ellipse(cx, cy, 62, 58, P["wood_d"], sw=2.6, hl=False)                # fur bed on a plank base
    c.ellipse(cx, cy, 56, 52, P["cream"], sw=2.2, hl=False, sh=False)
    pts = [at(-50, -2), at(50, -2), at(46, 48), at(-46, 48)]               # red blanket over the foot half
    c.poly(pts, P["red_l"], sw=2.6)
    for k in range(-2, 3):
        a = at(k * 20, 6); b = at(k * 20 + 10, 36)
        c.line(a[0], a[1], b[0], b[1], P["cream"], 3)
    for u in (-24, 24):                                                     # two pillows at the head end
        px, py = at(u, -34)
        c.ellipse(px, py, 20, 14, P["paper"], sw=2.4)
    return c


# ------------------------------------------------------------------ #18 Ski slope
@tex("Things/HH/Attractions/SkiHut", "multi", (2, 2), doc="Ski slope core: red-roofed hut with a snow cap, skis leaning at the door, pennant, 2x2")
def ski_hut(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["red"], apron=46, front=P["wood_l"], m=None)
    for k in range(1, 9):
        hline(c, f, 4, f.w - 4, k * f.h / 9, dark(P["red"], .3), 2)
    hline(c, f, 0, f.w, f.h / 2, P["red_d"], 5)
    _snow_cap(c, f, 8, 6, f.w - 16, f.h * .3, n=5)
    px, py = f.pt(f.w * .8, f.h * .5)                                       # pennant on the ridge
    c.line(px, py, px, py - 34, OUT, 3.2)
    c.poly([(px, py - 34), (px + 22, py - 27), (px, py - 20)], P["gold"], sw=2.2)
    if view == "south":
        y1 = c.H - 8
        c.rect(c.W / 2 + 4, y1 - 44, 40, 40, P["wood_d"], r=4, sw=2.8)
        c.rect(c.W / 2 - 58, y1 - 40, 38, 14, P["cream"], r=3, sw=2.2, hl=False)   # window
        for k, col in enumerate((P["blue"], P["red_l"])):                    # skis leaning on the wall
            x = c.W / 2 - 80 + k * 12
            c.rect(x, y1 - 56, 8, 54, col, r=3, sw=2.4)
    return c


@tex("Things/HH/Attractions/LiftPylon", "multi", (1, 1), doc="Ski slope add-on: steel pylon with a cable wheel arm and a hanging chair, 1x1")
def lift_pylon(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.ellipse(64, 108, 30, 9, P["stone"], sw=2.6, hl=False)
    if view == "east":                                                       # the cable runs toward the viewer: arm seen end-on
        c.rect(52, 24, 24, 80, P["iron"], r=4, sw=3)
        c.rect(46, 14, 36, 16, P["steel"], r=4, sw=2.8)
        c.circle(64, 22, 8, P["dsteel"], sw=2.4)
        return c
    c.poly([(40, 108), (54, 30), (74, 30), (88, 108)], None, sw=0)
    c.line(44, 106, 56, 34, OUT, 8); c.line(84, 106, 72, 34, OUT, 8)
    c.line(44, 106, 56, 34, P["steel"], 4); c.line(84, 106, 72, 34, P["steel"], 4)
    for y, hw in ((50, 10), (70, 14), (90, 18)):
        c.line(64 - hw, y, 64 + hw, y, OUT, 5); c.line(64 - hw, y, 64 + hw, y, P["iron"], 2.4)
    c.rect(10, 18, 108, 16, P["iron"], r=5, sw=3)                            # cross arm
    for x in (22, 106):
        c.circle(x, 26, 9, P["dsteel"], sw=2.6); c.dot(x, 26, 3, P["silver"])
    c.line(2, 26, 126, 26, OUT, 3)
    if view == "south":                                                      # a chair hanging from the cable
        c.line(96, 28, 96, 56, OUT, 3)
        c.rect(84, 54, 24, 10, P["red_l"], r=3, sw=2.4)
        c.rect(84, 44, 4, 12, P["iron"], r=1, sw=1.6, hl=False, sh=False)
    return c
