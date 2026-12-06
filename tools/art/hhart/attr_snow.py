"""1.4.0 Attractions, theme Snow: buildings and icons of the Snow attractions (owned by the Snow content agent, wave 3).

Add textures here with @tex("Things/HH/Attractions/<Name>", ...) and @tex("UI/HH/Attractions/<Name>", ...); see tools/art/README.md.
Palette entries for the themes live in style.P (sand, sea, foam, snow, ice, lava, ember, basalt, jungle, moss, canvas_a/canvas_b).
"""
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_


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
