"""1.4.0 Attractions, theme Shore: buildings and icons of the Shore attractions (owned by the Shore content agent, wave 3).

Add textures here with @tex("Things/HH/Attractions/<Name>", ...) and @tex("UI/HH/Attractions/<Name>", ...); see tools/art/README.md.
Palette entries for the themes live in style.P (sand, sea, foam, snow, ice, lava, ember, basalt, jungle, moss, canvas_a/canvas_b).
"""
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_
from .city import hline


def _stripes(c, f, x, y, w, h, a, b, n=5):
    for k in range(n):
        c.rect(*f.r(x + k * w / n, y, w / n, h), a if k % 2 == 0 else b, r=0, sw=0, hl=False, sh=False)


# ------------------------------------------------------------------ #7 Beach stand (sample)
@tex("Things/HH/Attractions/BeachStand", "multi", (2, 1), doc="Beach stand core: small kiosk with a striped awning and towels, 2x1")
def beach_stand(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=24, m=None)
    _stripes(c, f, 0, 0, f.w, f.h * .45, P["canvas_a"], P["canvas_b"], n=6)   # awning
    for k, col in enumerate((P["sea_l"], P["gold"], P["red_l"])):            # folded towels on the counter
        c.rect(*f.r(10 + k * f.w * .22, f.h * .58, f.w * .18, f.h * .28), col, r=3, sw=2.2)
    return c


@tex("Things/HH/Attractions/DeckChair", "multi", (1, 2), doc="Beach stand seat: canvas deck chair, 1x2")
def deck_chair(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    from .style import Frame
    f = Frame(view, (24, 14, c.W - 48, c.H - 28))
    c.rect(*f.r(0, 0, f.w, f.h), P["wood"], r=6, sw=3)                       # frame
    _stripes(c, f, 6, 6, f.w - 12, f.h - 12, P["canvas_a"], P["sea_l"], n=5) # canvas
    return c


@tex("Things/HH/Attractions/Parasol", "single", (1, 1), doc="Beach stand decoration: striped parasol seen from above, 1x1")
def parasol(view, cells, masked):
    import math
    c = Canvas(1, 1)
    cx, cy, r = 64, 60, 52
    for k in range(8):
        a0, a1 = math.radians(k * 45), math.radians(k * 45 + 45)
        pts = [(cx, cy), (cx + r * math.cos(a0), cy + r * math.sin(a0)), (cx + r * math.cos(a1), cy + r * math.sin(a1))]
        c.poly(pts, P["canvas_b"] if k % 2 == 0 else P["canvas_a"], sw=2.4)
    c.circle(cx, cy, 7, P["wood_d"], sw=2.4)
    return c


# ------------------------------------------------------------------ #8 Swim area (sample)
@tex("Things/HH/Attractions/LifeguardTower", "multi", (1, 1), doc="Swim area core: tall lifeguard chair with a red cross and a ring buoy, 1x1")
def lifeguard_tower(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    for x in (34, 86):                                                       # legs
        c.rect(x, 50, 10, 66, P["wood_l"], r=3, sw=2.6)
    c.line(38, 112, 90, 62, P["wood_d"], 4); c.line(90, 112, 38, 62, P["wood_d"], 4)
    c.rect(28, 30, 72, 30, P["wood_l"], r=5, sw=3)                           # seat platform
    c.rect(36, 8, 56, 26, P["canvas_a"], r=5, sw=3)                          # backrest
    if view != "north":
        c.rect(58, 12, 12, 18, P["red_l"], r=1, sw=0, hl=False, sh=False)    # red cross
        c.rect(52, 18, 24, 6, P["red_l"], r=1, sw=0, hl=False, sh=False)
    c.circle(104, 92, 13, P["red_l"], sw=2.8); c.circle(104, 92, 6, P["canvas_a"], sw=2)   # ring buoy
    return c


@tex("Things/HH/Attractions/BuoyLine", "single", (1, 1), doc="Swim area add-on: rope with red and white floats on the water, 1x1")
def buoy_line(view, cells, masked):
    c = Canvas(1, 1)
    c.line(4, 64, 124, 64, OUT, 5); c.line(4, 64, 124, 64, P["cream"], 2.4)
    for k, x in enumerate((20, 52, 84, 116)):
        c.circle(x, 64, 12, P["red_l"] if k % 2 == 0 else P["canvas_a"], sw=2.8)
    c.raw('<path d="M8 86 Q32 80 56 86 T104 86" fill="none" stroke="#e8f3ef" stroke-width="3" opacity=".7"/>')
    return c
