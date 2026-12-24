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

if __name__ == "__main__":
    print("gear\n", single())
    for name, (a, b) in (("gear-pair", pair()), ("internal-gear", internal())):
        print(name, "\n body  ", a, "\n accent", b)
