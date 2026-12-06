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
