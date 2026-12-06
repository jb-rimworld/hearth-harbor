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
