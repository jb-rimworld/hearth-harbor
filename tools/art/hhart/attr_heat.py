"""1.4.0 Attractions, theme Heat: buildings and icons of the Heat attractions (owned by the Heat content agent, wave 3).

Add textures here with @tex("Things/HH/Attractions/<Name>", ...) and @tex("UI/HH/Attractions/<Name>", ...); see tools/art/README.md.
Palette entries for the themes live in style.P (sand, sea, foam, snow, ice, lava, ember, basalt, jungle, moss, canvas_a/canvas_b).
"""
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_
from .city import hline


# palette of the Heat theme: sand and canvas for the desert, mud brown, tile teal, basalt and ember for the lava
MUD = "#6b4a33"
MUD_L = "#8a6445"


def _stripes(c, f, x, y, w, h, a, b, n=6):
    for k in range(n):
        c.rect(*f.r(x + k * w / n, y, w / n, h), a if k % 2 == 0 else b, r=0, sw=0, hl=False, sh=False)


def _scallops(c, f, x, y, w, n, fill, r=None):
    """round lobes hanging below a front edge (local coordinates), drawn as a valance"""
    rr = r or w / (2 * n)
    for k in range(n):
        px, py = f.pt(x + w * (k + .5) / n, y)
        c.circle(px, py, rr, fill, sw=2.6, hl=False, sh=False)


# ------------------------------------------------------------------ #19 Dune boarding
@tex("Things/HH/Attractions/BoardRack", "multi", (2, 1), doc="Dune boarding core: wooden rack with three sand boards, 2x1")
def board_rack(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=24, front=P["wood"], m=None)
    cols = (P["amber"], P["sea_l"], P["red_l"])
    for k in range(3):                                                      # three boards lying side by side, wax stripes
        x = 8 + k * (f.w - 16) / 3
        w = (f.w - 16) / 3 - 6
        c.rect(*f.r(x, 6, w, f.h - 14), cols[k], r=10, sw=2.8)
        c.rect(*f.r(x + w * .35, 14, w * .3, f.h - 30), P["cream"], r=4, sw=0, hl=False, sh=False)
    hline(c, f, 0, f.w, 4, P["wood_d"], 5)                                   # rail at the back
    hline(c, f, 0, f.w, f.h - 6, P["wood_d"], 5)
    return c


# ------------------------------------------------------------------ #20 Oasis shade
@tex("Things/HH/Attractions/ShadePavilion", "multi", (3, 3), doc="Oasis shade core: striped canvas pavilion on four posts with a scalloped valance, 3x3")
def shade_pavilion(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["cream"], apron=38, front=P["amber"], m=None, r=14)
    _stripes(c, f, 0, 0, f.w, f.h, P["cream"], P["amber"], n=9)
    # ridge lines from the centre pole to the corners
    cx, cy = f.pt(f.w / 2, f.h / 2)
    for (x, y) in ((0, 0), (f.w, 0), (f.w, f.h), (0, f.h)):
        px, py = f.pt(x, y)
        c.line(cx, cy, px, py, dark(P["amber"], .3), 3)
    c.circle(cx, cy, 12, P["wood_d"], sw=2.8)
    c.dot(cx, cy - 2, 4, P["gold"])
    for (x, y) in ((6, 6), (f.w - 6, 6), (6, f.h - 4), (f.w - 6, f.h - 4)):
        px, py = f.pt(x, y)
        c.circle(px, py, 8, P["wood_d"], sw=2.6, hl=False)
    if view == "south":
        _scallops(c, f, 8, f.h + 2, f.w - 16, 7, P["amber"], r=14)
    return c


@tex("Things/HH/Attractions/ShadeLounger", "multi", (1, 1), doc="Oasis shade add-on: low lounger with a striped cushion, 1x1")
def shade_lounger(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    from .style import Frame
    f = Frame(view, (22, 12, c.W - 44, c.H - 24))
    c.rect(*f.r(0, 0, f.w, f.h), P["wood"], r=8, sw=3)
    _stripes(c, f, 6, 8, f.w - 12, f.h - 16, P["cream"], P["sea_l"], n=5)
    c.rect(*f.r(6, 6, f.w - 12, 16), P["paper"], r=6, sw=2.4)               # pillow
    return c


# ------------------------------------------------------------------ #22 Mud bath
@tex("Things/HH/Attractions/MudPit", "multi", (2, 2), doc="Mud bath core: timber-rimmed pit of warm mud with bubbles and steam, 2x2")
def mud_pit(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=30, front=P["wood_d"], m=None)
    c.rect(*f.r(14, 14, f.w - 28, f.h - 28), MUD, r=22, sw=3.2)             # mud
    c.rect(*f.r(24, 22, f.w - 62, 18), MUD_L, r=9, sw=0, hl=False, sh=False)
    for (x, y, r) in ((.3, .45, 11), (.6, .62, 8), (.5, .3, 6), (.72, .38, 9)):   # bubbles
        px, py = f.pt(f.w * x, f.h * y)
        c.circle(px, py, r, MUD_L, sw=2.2, hl=True)
    for k in range(3):                                                      # rim planks
        px, py = f.pt(7 + k * (f.w - 14) / 3, 7)
        c.line(px, py, *f.pt(7 + (k + 1) * (f.w - 14) / 3 - 4, 7), P["wood_d"], 2.4)
    px, py = f.pt(f.w * .5, f.h * .3)
    c.steam(px, py, h=44, n=2)
    c.rect(*f.r(f.w - 44, f.h - 30, 30, 20), P["paper"], r=4, sw=2.4)       # folded towel on the rim
    c.line(*f.pt(f.w - 38, f.h - 20), *f.pt(f.w - 20, f.h - 20), P["sea_l"], 2.6)
    return c


# ------------------------------------------------------------------ #23 Hot spring bath
@tex("Things/HH/Attractions/BathHouse", "multi", (3, 3), doc="Hot spring bath core: tiled bath house with steam vents and a blue door curtain, 3x3")
def bath_house(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["teal"], apron=52, front=P["wood_l"], m=None, r=12)
    rows = 8                                                                # roof tiles in offset rows
    for r in range(rows):
        y = r * f.h / rows
        hline(c, f, 6, f.w - 6, y, dark(P["teal"], .32), 2.2)
        for k in range(10):
            x = (k + (0.5 if r % 2 else 0)) * f.w / 10
            if 6 < x < f.w - 6:
                c.line(*f.pt(x, y), *f.pt(x, y + f.h / rows), dark(P["teal"], .32), 2)
    hline(c, f, 0, f.w, f.h / 2, P["wood_d"], 6)                            # ridge
    for fx in (.22, .78):                                                   # steam vents
        px, py = f.pt(f.w * fx, f.h * .3)
        c.rect(px - 11, py - 11, 22, 22, P["stone"], r=4, sw=2.8)
        c.steam(px, py - 8, h=48, n=2)
    if view == "south":
        y1 = c.H - 8
        c.rect(c.W / 2 - 50, y1 - 52, 100, 48, P["wood_d"], r=5, sw=2.8)   # doorway with a noren curtain
        for k in range(4):
            c.rect(c.W / 2 - 46 + k * 24, y1 - 52, 22, 34, P["navy"], r=3, sw=2.2, hl=False)
        c.rect(c.W / 2 - 54, y1 - 56, 108, 8, P["wood"], r=3, sw=2.4)
    return c


@tex("Things/HH/Attractions/HotSpringPool", "single", (1, 1), doc="Terrain: warm spring water laid by the bath house, one tile")
def hot_spring_pool(view, cells, masked):
    c = Canvas(1, 1)
    c.raw('<rect width="128" height="128" fill="#4aa39c"/>')
    for (x, y, w) in ((14, 24, 40), (70, 14, 36), (30, 62, 46), (84, 74, 34), (10, 104, 38), (66, 108, 44)):
        c.raw('<path d="M%d %d q%d -9 %d 0" fill="none" stroke="#9fd9cf" stroke-width="4" stroke-linecap="round"/>' % (x, y, w / 2, w))
    for (x, y) in ((26, 44), (100, 52), (60, 90)):
        c.raw('<circle cx="%d" cy="%d" r="5" fill="none" stroke="#d7f1ea" stroke-width="2.4" opacity=".8"/>' % (x, y))
    return c


# ------------------------------------------------------------------ #24 Lava deck
@tex("Things/HH/Attractions/LavaBunker", "multi", (3, 2), doc="Lava deck core: low basalt viewing bunker with a glowing slit window and steel hatches, 3x2")
def lava_bunker(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["basalt"], apron=44, front=P["iron"], m=None, r=12)
    for k in range(1, 4):                                                   # steel roof plates
        hline(c, f, 8, f.w - 8, k * f.h / 4, "#544a48", 2.4)
    for k in range(1, 6):
        c.line(*f.pt(k * f.w / 6, 8), *f.pt(k * f.w / 6, f.h - 8), "#544a48", 2.4)
    for fx, fy in ((.17, .2), (.83, .2), (.17, .8), (.83, .8)):             # rivets
        px, py = f.pt(f.w * fx, f.h * fy)
        c.dot(px, py, 4.5, P["steel"])
    for (x0, y0, x1, y1) in ((.3, .3, .42, .48), (.5, .55, .66, .72), (.7, .25, .8, .4)):   # glowing cracks in the rock roof
        c.line(*f.pt(f.w * x0, f.h * y0), *f.pt(f.w * x1, f.h * y1), P["lava"], 3.4)
        c.line(*f.pt(f.w * x0, f.h * y0), *f.pt(f.w * x1, f.h * y1), P["ember"], 1.6)
    if view == "south":
        y1 = c.H - 8
        c.rect(c.W / 2 - 84, y1 - 36, 168, 18, "#241b18", r=6, sw=2.8, hl=False)          # viewing slit
        c.rect(c.W / 2 - 78, y1 - 31, 156, 8, P["ember"], r=3, sw=0, hl=False, sh=False)
        c.glow(c.W / 2, y1 - 28, 70, P["ember"], op=.35)
        c.rect(c.W - 64, y1 - 40, 36, 34, P["dsteel"], r=4, sw=2.8)                       # hatch
        c.circle(c.W - 46, y1 - 23, 4, P["steel"], sw=1.6, hl=False, sh=False)
    return c
