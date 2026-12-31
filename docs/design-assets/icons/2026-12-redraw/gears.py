"""Tooth outlines for the gear icons in Shared/ModuleIcon.razor (24-unit grid).

Real outlines, never stroke-dasharray: dashes on a ring are what a bearing is made of, and the
first internal gear read as one. Change the numbers here and paste the output; do not edit
the paths by hand.
"""
from math import cos, sin, pi

def teeth(cx, cy, z, base, crest, phase, wide=0.29, narrow=0.16):
    """Closed polygon. base = radius the teeth stand on, crest = radius they reach."""
    p, pts = 2 * pi / z, []
    for i in range(z):
        for off, r in ((-wide, base), (-narrow, crest), (narrow, crest), (wide, base)):
            a = phase + (i + off) * p
            pts.append(f"{cx + r * cos(a):.2f} {cy + r * sin(a):.2f}")
    return "M" + " L".join(pts) + " Z"

def disc(cx, cy, r):
    return f"M{cx - r:.2f} {cy:.2f} a{r} {r} 0 1 0 {2 * r:.2f} 0 a{r} {r} 0 1 0 {-2 * r:.2f} 0 Z"

def single():
    return teeth(12, 12, 9, 7.9, 10.9, -pi / 2) + " " + disc(12, 12, 4.3)

def pair():
    m, z1, z2 = 1.38, 10, 7
    r1, r2 = m * z1 / 2, m * z2 / 2
    line = -pi / 4                                   # wheel bottom left, pinion top right
    a = r1 + r2 + 0.35                               # a hair apart, so the two never merge
    x1, y1 = 8.7, 15.3
    x2, y2 = x1 + a * cos(line), y1 + a * sin(line)
    # a tooth of one stands in a space of the other on the line of centres
    big = teeth(x1, y1, z1, r1 - 1.05, r1 + 0.95, line) + " " + disc(x1, y1, 2.5)
    small = teeth(x2, y2, z2, r2 - 1.05, r2 + 0.95, line + pi + pi / z2) + " " + disc(x2, y2, 1.35)
    return big, small

def internal():
    m, z1, z2 = 1.35, 6, 12
    r1, r2 = m * z1 / 2, m * z2 / 2
    # the annulus: a plain rim outside, teeth standing inwards; a space at the bottom
    ring = disc(12, 12, 11.2) + " " + teeth(12, 12, z2, r2 + 0.95, r2 - 0.85, pi / 2 + pi / z2)
    pin = teeth(12, 12 + r2 - r1 - 0.1, z1, r1 - 1.0, r1 + 0.8, pi / 2, 0.24, 0.12) + " " + disc(12, 12 + r2 - r1 - 0.1, 1.2)
    return ring, pin

def hexagon(cx, cy, r):
    return "M" + " L".join(f"{cx + r * cos(pi / 3 * k):.2f} {cy + r * sin(pi / 3 * k):.2f}" for k in range(6)) + " Z"

def bolt_circle():
    # five hexagon heads: round ones on a ring are the balls of a bearing
    at = [(12 + 7.5 * cos(-pi / 2 + 2 * pi * k / 5), 12 + 7.5 * sin(-pi / 2 + 2 * pi * k / 5)) for k in range(5)]
    flange = " ".join([disc(12, 12, 11.2), disc(12, 12, 2.6)] + [hexagon(x, y, 3.3) for x, y in at])
    return flange, " ".join(hexagon(x, y, 2.3) for x, y in at)

def spline():
    # straight-sided teeth: the shaft in the second tone, the hub around it with its slots
    def profile(root, tip, half, z=6):
        pts = []
        for k in range(z):
            a = -pi / 2 + 2 * pi * k / z
            for side, r in ((-1, root), (-1, tip), (1, tip), (1, root)):
                x, y = (r * r - half * half) ** 0.5, side * half
                pts.append(f"{12 + x * cos(a) - y * sin(a):.2f} {12 + x * sin(a) + y * cos(a):.2f}")
        return "M" + " L".join(pts) + " Z"
    return disc(12, 12, 11.2) + " " + profile(6.1, 8.8, 2.05), profile(5.0, 7.7, 1.25)

def train():
    # folded, so that the teeth stay large; the idler in the second tone
    m, (z1, z2, z3) = 1.42, (7, 6, 7)
    def wheel(cx, cy, z, phase, hole):
        r = m * z / 2
        return teeth(cx, cy, z, r - 0.95, r + 0.9, phase) + " " + disc(cx, cy, hole)
    r1, r2, r3 = m * z1 / 2, m * z2 / 2, m * z3 / 2
    up, down = -0.9, 0.9
    x1, y1 = 5.9, 17.0
    x2, y2 = x1 + (r1 + r2 + 0.3) * cos(up), y1 + (r1 + r2 + 0.3) * sin(up)
    x3, y3 = x2 + (r2 + r3 + 0.3) * cos(down), y2 + (r2 + r3 + 0.3) * sin(down)
    idler_phase = up + pi                               # a tooth of the idler points at gear 1
    towards3 = (down - idler_phase) / (2 * pi / z2)     # where gear 3 looks into the idler, in pitches
    ends = wheel(x1, y1, z1, up + pi / z1, 1.8) + " " + wheel(x3, y3, z3, down + pi + (0.5 + towards3) * 2 * pi / z3, 1.8)
    return ends, wheel(x2, y2, z2, idler_phase, 1.5)

def planetary():
    # sun in the second tone, three planets, and a ring with few, large teeth
    m, zs, zp, zr = 0.95, 6, 6, 18
    rs, rp, rr = m * zs / 2, m * zp / 2, m * zr / 2
    ring = disc(12, 12, 11.3) + " " + teeth(12, 12, zr, rr + 0.75, rr - 0.55, -pi / 2 + pi / zr)
    planets = " ".join(teeth(12 + (rs + rp) * cos(a), 12 + (rs + rp) * sin(a), zp, rp - 0.85, rp + 0.6, a, 0.27, 0.13)
                       for a in (-pi / 2, pi / 6, 5 * pi / 6))
    return ring + " " + planets, teeth(12, 12, zs, rs - 0.8, rs + 0.6, -pi / 2 + pi / zs, 0.27, 0.13)

if __name__ == "__main__":
    print("gear\n", single())
    for name, (a, b) in (("gear-pair", pair()), ("internal-gear", internal()), ("bolt-circle", bolt_circle()), ("spline", spline()), ("gear-train", train()), ("planetary-gear", planetary())):
        print(name, "\n body  ", a, "\n accent", b)
