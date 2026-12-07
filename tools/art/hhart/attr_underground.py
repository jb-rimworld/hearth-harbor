"""1.4.0 Attractions, theme Underground: buildings of the ruin tour and the cave tour (owned by the Wild/Underground content agent, wave 3).

Lantern light on old stone, timber and iron. Fixed colours (costList defs). Helpers come from attr_wild.py.
"""
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_
from .attr_wild import _leaf, _tuft, _lantern, _rope, ROPE, ROPE_D


# ------------------------------------------------------------------ #26 Ruin tour
@tex("Things/HH/Attractions/GuideLectern", "multi", (1, 1), doc="Ruin tour core: slanted guide's lectern with a worn map, a brass bell and a hat, 1x1")
def guide_lectern(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood_l"], apron=40, margin=10, r=8, front=P["wood"], m=None)
    c.rect(*f.r(f.w * .1, f.h * .1, f.w * .8, f.h * .62), P["paper"], r=3, sw=2.6)             # the map
    pts = [f.pt(f.w * .22, f.h * .58), f.pt(f.w * .4, f.h * .38), f.pt(f.w * .58, f.h * .5), f.pt(f.w * .74, f.h * .24)]
    c.pline(pts, P["red_l"], 2.2)
    x, y = pts[-1]
    c.line(x - 5, y - 5, x + 5, y + 5, P["red_d"], 2.6); c.line(x - 5, y + 5, x + 5, y - 5, P["red_d"], 2.6)
    bx, by = f.pt(f.w * .8, f.h * .86)
    c.circle(bx, by, 7, P["gold"], sw=2.4)                                                       # bell
    fy = c.H - 10 - 40
    c.rect(c.W * .5 - 14, fy + 10, 28, 20, P["wood_d"], r=3, sw=2.6, hl=False)
    c.line(24, fy + 6, c.W - 24, fy + 6, P["wood_d"], 2.4)
    return c


@tex("Things/HH/Attractions/RuinPlaque", "multi", (1, 1), doc="Ruin tour add-on: weathered stone plaque with carved lines on a wooden post, 1x1")
def ruin_plaque(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    c.ellipse(64, 114, 30, 8, mix(P["stone"], P["moss"], .3), sw=0, hl=False, sh=False)
    c.rect(56, 56, 16, 60, P["wood_d"], r=4, sw=3.2)
    if view == "east":
        c.rect(52, 18, 24, 56, P["stone"], r=5, sw=3.4)
        c.rect(58, 24, 6, 44, light(P["stone"], .2), r=2, sw=0, hl=False, sh=False)
    else:
        face = P["stone"] if view == "south" else mix(P["stone"], P["wood_d"], .4)
        c.rect(20, 16, 88, 60, face, r=7, sw=3.6)
        if view == "south":
            for k in range(4):
                c.line(34, 30 + k * 11, 94 - (k % 2) * 16, 30 + k * 11, dark(P["stone"], .4), 2.6)
            c.circle(34, 62, 3.4, dark(P["stone"], .4), sw=0, hl=False, sh=False)
            _tuft(c, 30, 76, .8, P["moss"]); _tuft(c, 100, 76, .7, P["moss"])
    return c


# ------------------------------------------------------------------ #27 Cave tour
@tex("Things/HH/Attractions/LanternRack", "multi", (2, 1), doc="Cave tour core: rack of hooded lanterns and clay helmets by the cave mouth, 2x1")
def lantern_rack(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    f = slab(c, view, P["wood"], apron=30, margin=9, r=8, front=P["wood_d"], m=None)
    n = 3
    for k in range(n):
        x, y = f.pt(f.w * (.17 + k * .33), f.h * .5)
        c.glow(x, y, 34, "#ffd37a", .5)
        c.rect(x - 9, y - 9, 18, 22, P["iron"], r=4, sw=2.8)                                     # hooded lantern
        c.rect(x - 5, y - 4, 10, 12, P["flame_l"], r=3, sw=0, hl=False, sh=False)
        c.pline([(x - 9, y - 9), (x, y - 20), (x + 9, y - 9)], OUT, 2.8)
    for k in range(2):                                                                           # clay helmets between them
        x, y = f.pt(f.w * (.34 + k * .33), f.h * .78)
        c.ellipse(x, y, 15, 10, P["copper"], sw=3)
        c.rect(x - 4, y - 12, 8, 6, P["iron"], r=2, sw=2, hl=False)
    fy = c.H - 9 - 30
    c.line(20, fy + 10, c.W - 20, fy + 10, P["wood"], 3)
    for k in range(5 if view != "east" else 3):
        c.dot(24 + k * (c.W - 48) / (4 if view != "east" else 2), fy + 18, 2.6, P["dsteel"])
    return c


@tex("Things/HH/Attractions/CaveLantern", "single", (1, 1), doc="Cave tour add-on: post with an iron arm and a hooded lantern, 1x1")
def cave_lantern(view, cells, masked):
    c = Canvas(1, 1)
    c.ellipse(64, 114, 26, 8, P["basalt"], sw=0, hl=False, sh=False)
    c.glow(78, 56, 60, "#ffcf7a", .7)
    c.rect(54, 24, 14, 92, P["wood_d"], r=4, sw=3.2)
    c.rect(54, 24, 40, 8, P["iron"], r=3, sw=2.8)
    c.line(90, 30, 90, 40, OUT, 3)
    c.rect(78, 40, 24, 30, P["iron"], r=5, sw=3)
    c.rect(83, 46, 14, 18, P["flame_l"], r=4, sw=0, hl=False, sh=False)
    c.path("M80 40 L90 28 L100 40 Z", P["iron"], sw=2.8)
    c.rect(50, 108, 22, 8, P["stone"], r=3, sw=2.4)
    return c
