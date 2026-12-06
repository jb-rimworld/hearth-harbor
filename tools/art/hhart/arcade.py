"""1.4.0 Arcade (P5): cabinets, prize counter and icons (owned by the arcade package / its art agent).

Add textures here with @tex("Things/HH/City/Arcade<Name>", ...); see tools/art/README.md.
"""
from .style import *  # noqa: F401,F403
from .parts import *  # noqa: F401,F403
from .registry import tex  # noqa: F401
from .casino import canvas_for_
from .inn import _icon

# one neon accent family for the arcade (pink marquee, cyan screen glow); kept local, not in the shared palette
NEON = "#ff4fa8"
NEON_D = "#b02a72"
CYAN = "#46e2e6"
CYAN_D = "#2a9aa6"
CAB = "#3a3f63"     # arcade cabinet body: dusk blue-violet, darker than the casino red so the two never read alike
CAB_D = "#262a47"


def _screen(c, x, y, w, h, r=4):
    """glowing CRT: dark bezel, cyan face with a tiny invader and a score bar"""
    c.rect(x, y, w, h, P["dsteel"], r=r + 2, sw=3, hl=False)
    ix, iy, iw, ih = x + 5, y + 5, w - 10, h - 10
    c.rect(ix, iy, iw, ih, "#12303a", r=r, sw=0, hl=False, sh=False)
    c.rect(ix + 1, iy + 1, iw - 2, ih - 2, CYAN_D, r=r, sw=0, hl=False, sh=False, extra='fill-opacity="0.35"')
    cx, cy = ix + iw / 2, iy + ih * .46
    s = min(iw, ih) / 9.0
    # 5x4 invader from squares
    rows = ["01110", "11011", "11111", "10101"]
    for j, row in enumerate(rows):
        for i, ch in enumerate(row):
            if ch == "1":
                c.raw('<rect x="%s" y="%s" width="%s" height="%s" fill="%s"/>' % (f2(cx + (i - 2.5) * s), f2(cy + (j - 2) * s), f2(s + .4), f2(s + .4), CYAN))
    c.raw('<rect x="%s" y="%s" width="%s" height="%s" fill="%s"/>' % (f2(ix + 4), f2(iy + ih - 7), f2(iw * .4), f2(3), NEON))
    c.line(ix + 3, iy + 3, ix + iw * .4, iy + 3, "#d9fbfc", w=1.6)


def _stick(c, x, y, s=1.0):
    c.circle(x, y + 6 * s, 7 * s, P["dsteel"], sw=2.2, hl=False, sh=False)      # boot
    c.line(x, y + 4 * s, x, y - 10 * s, OUT, 6 * s)
    c.line(x, y + 4 * s, x, y - 10 * s, P["silver"], 2.6 * s)
    c.circle(x, y - 13 * s, 7.5 * s, P["red_l"], sw=2.6)


@tex("Things/HH/City/ArcadeCabinet", "multi", (1, 1), doc="Upright arcade cabinet: neon marquee, glowing screen, joystick, 1x1")
def arcade_cabinet(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    if view == "south":
        c.rect(20, 8, 88, 114, CAB, r=12)
        c.rect(26, 13, 76, 20, NEON, r=7, sw=2.6)                                    # marquee
        c.line(32, 19, 94, 19, light(NEON, .5), w=2)
        for i in range(4):
            c.raw('<rect x="%s" y="24" width="8" height="4" fill="%s"/>' % (36 + i * 15, light(NEON, .6)))
        _screen(c, 28, 38, 72, 42)
        c.poly([(26, 86), (102, 86), (108, 102), (20, 102)], CAB_D, sw=3, hl=False)  # control deck
        _stick(c, 46, 94, .9)
        c.circle(72, 94, 5, P["gold"], sw=2.2, hl=False, sh=False)
        c.circle(86, 92, 5, CYAN, sw=2.2, hl=False, sh=False)
        c.rect(48, 106, 32, 12, P["dsteel"], r=3, sw=2.4, hl=False)                  # coin door
        c.rect(56, 109, 4, 6, P["gold"], r=1, sw=0, hl=False, sh=False)
        c.rect(66, 109, 4, 6, P["gold"], r=1, sw=0, hl=False, sh=False)
        c.line(23, 40, 23, 118, NEON, w=2.4)                                         # neon edge strips
        c.line(105, 40, 105, 118, CYAN, w=2.4)
    elif view == "north":
        c.rect(20, 8, 88, 114, dark(CAB, .12), r=12)
        c.rect(26, 13, 76, 16, mix(NEON, CAB, .4), r=7, sw=2.6)
        for i in range(6):
            c.line(36, 44 + i * 9, 92, 44 + i * 9, dark(CAB, .55), w=3)
        c.rect(44, 98, 40, 18, CAB_D, r=3, sw=2.4, hl=False)                         # back door
        c.circle(78, 107, 2.6, P["steel"], sw=0, hl=False, sh=False)
        c.line(23, 40, 23, 118, NEON_D, w=2.4)
        c.line(105, 40, 105, 118, CYAN_D, w=2.4)
    else:  # east: profile, front toward the right
        c.poly([(34, 8), (88, 8), (100, 8), (100, 40), (94, 82), (94, 122), (34, 122)], CAB, sw=3.5, r=0)
        c.rect(32, 8, 72, 26, NEON, r=8, sw=2.8)                                     # marquee hood
        c.line(40, 14, 96, 14, light(NEON, .5), w=2)
        c.poly([(88, 40), (98, 40), (92, 80), (82, 80)], CYAN_D, sw=2.6, hl=False)    # sloped screen
        c.poly([(80, 84), (112, 84), (112, 94), (82, 98)], CAB_D, sw=3, hl=False)     # control deck shelf
        _stick(c, 100, 80, .8)
        c.rect(84, 100, 10, 16, P["dsteel"], r=3, sw=2.4, hl=False)
        for i in range(3):
            c.line(44, 52 + i * 10, 66, 52 + i * 10, dark(CAB, .5), w=2.4)
    return c


def _rim(c, x, y, w, h, fill, r=10):
    c.rect(x, y, w, h, fill, r=r, sw=3.5)


def _playfield(c, f):
    """pinball playfield in a local south frame (x right, y toward the player): dark blue board, bumpers, lanes, flippers, ball"""
    c.rect(*f.r(0, 0, f.w, f.h), "#27395c", r=6, sw=3, hl=False)
    for (px, py, col) in ((.3, .22, NEON), (.62, .2, CYAN), (.46, .38, P["gold"])):
        x, y = f.pt(f.w * px, f.h * py)
        c.circle(x, y, 9, col, sw=2.6)
        c.circle(x, y, 3.2, light(col, .6), sw=0, hl=False, sh=False)
    c.pline(f.pts([(f.w * .12, f.h * .62), (f.w * .12, f.h * .78), (f.w * .3, f.h * .88)]), OUT, 6)
    c.pline(f.pts([(f.w * .12, f.h * .62), (f.w * .12, f.h * .78), (f.w * .3, f.h * .88)]), NEON, 2.6)
    c.pline(f.pts([(f.w * .72, f.h * .62), (f.w * .72, f.h * .78), (f.w * .54, f.h * .88)]), OUT, 6)
    c.pline(f.pts([(f.w * .72, f.h * .62), (f.w * .72, f.h * .78), (f.w * .54, f.h * .88)]), CYAN, 2.6)
    for (x0, x1) in ((.3, .44), (.56, .42)):
        a, b = f.pt(f.w * x0, f.h * .88), f.pt(f.w * x1, f.h * .93)
        c.line(*a, *b, OUT, 9)
        c.line(*a, *b, P["silver"], 5)
    c.line(*f.pt(f.w * .86, f.h * .1), *f.pt(f.w * .86, f.h * .95), OUT, 4)         # plunger lane
    x, y = f.pt(f.w * .5, f.h * .62)
    c.circle(x, y, 5, P["silver"], sw=2, hl=False)
    x, y = f.pt(f.w * .93, f.h * .93)
    c.circle(x, y, 4, P["red_l"], sw=2, hl=False, sh=False)


def _backbox(c, x, y, w, h, back=False):
    c.rect(x, y, w, h, CAB, r=8, sw=3.5)
    if back:
        for i in range(5):
            c.line(x + 12, y + 14 + i * 10, x + w - 12, y + 14 + i * 10, dark(CAB, .55), w=3)
        return
    c.rect(x + 7, y + 7, w - 14, h * .58, "#12303a", r=4, sw=2.6, hl=False)
    c.raw('<rect x="%s" y="%s" width="%s" height="%s" fill="%s" fill-opacity="0.4"/>' % (f2(x + 9), f2(y + 9), f2(w - 18), f2(h * .58 - 4), CYAN_D))
    c.raw('<rect x="%s" y="%s" width="%s" height="5" fill="%s"/>' % (f2(x + 12), f2(y + 14), f2((w - 24) * .55), NEON))
    c.raw('<rect x="%s" y="%s" width="%s" height="9" fill="%s"/>' % (f2(x + 12), f2(y + 24), f2(w - 24), CYAN))
    for i in range(5):
        c.raw('<rect x="%s" y="%s" width="9" height="3" fill="%s"/>' % (f2(x + 14 + i * 12), f2(y + 28), "#12303a"))
    for i in range(4):
        c.line(x + 12, y + h * .7 + i * 5, x + w - 12, y + h * .7 + i * 5, dark(CAB, .5), w=2.4)


@tex("Things/HH/City/PinballTable", "multi", (1, 2), doc="Pinball table with backbox, 1x2")
def pinball_table(view, cells, masked):
    c = canvas_for_(cells, view, masked)
    if view == "south":
        _backbox(c, 14, 6, 100, 74)
        c.rect(10, 60, 108, 150, P["wood_d"], r=10, sw=3.5)                         # table body, top rim
        c.rect(10, 190, 108, 58, P["wood_d"], r=10, sw=3.5, hl=False, dk=.3)         # front apron
        c.rect(14, 64, 100, 134, P["wood_l"], r=8, sw=2.6, hl=False, sh=False)
        f = Frame(view, (20, 72, 88, 122))
        _playfield(c, f)
        c.line(14, 205, 114, 205, NEON, w=2.6)
        c.rect(52, 214, 24, 22, P["dsteel"], r=4, sw=2.6, hl=False)                  # coin door
        c.rect(60, 219, 8, 9, P["gold"], r=1, sw=0, hl=False, sh=False)
        c.rect(14, 150, 8, 22, P["red_l"], r=3, sw=2.2)                              # flipper buttons
        c.rect(106, 150, 8, 22, P["red_l"], r=3, sw=2.2)
    elif view == "north":
        c.rect(10, 8, 108, 170, P["wood_d"], r=10, sw=3.5)
        c.rect(14, 12, 100, 152, P["wood_l"], r=8, sw=2.6, hl=False, sh=False)
        f = Frame(view, (20, 20, 88, 138))
        _playfield(c, f)
        _backbox(c, 14, 150, 100, 98, back=True)
        c.line(18, 238, 110, 238, NEON_D, w=2.6)
    else:  # east: lying on its side of the canvas, backbox at the left, apron at the screen bottom
        _backbox(c, 6, 10, 62, 92)
        c.rect(58, 10, 190, 84, P["wood_d"], r=10, sw=3.5)
        c.rect(58, 84, 190, 36, P["wood_d"], r=10, sw=3.5, hl=False, dk=.3)
        c.rect(62, 14, 182, 72, P["wood_l"], r=8, sw=2.6, hl=False, sh=False)
        f = Frame(view, (70, 20, 168, 62))
        _playfield(c, f)
        c.line(62, 100, 246, 100, NEON, w=2.6)
        c.rect(140, 100, 30, 14, P["dsteel"], r=4, sw=2.4, hl=False)
    return c


@tex("UI/HH/City/Type_Arcade", "single", (1, 1), ppc=128, grain=0, doc="Venue type icon: arcade (cabinet with screen and joystick)")
def t_arcade(view, cells, masked):
    c = _icon(cells, masked)
    c.rect(24, 8, 80, 112, CAB, r=12, sw=4.2)
    c.rect(30, 13, 68, 18, NEON, r=6, sw=3)
    _screen(c, 30, 36, 68, 44)
    c.poly([(28, 84), (100, 84), (106, 106), (22, 106)], CAB_D, sw=3.4, hl=False)
    _stick(c, 48, 94, .9)
    c.circle(78, 94, 5.5, P["gold"], sw=2.4, hl=False, sh=False)
    c.circle(92, 92, 5.5, CYAN, sw=2.4, hl=False, sh=False)
    return c
