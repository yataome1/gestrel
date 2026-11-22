"""Generates Gestrel's icon files (design 02 "origami kestrel") with no dependencies.

Outputs (in assets/):
  gestrel.ico            application / desktop icon (16..256 px)
  gestrel-256.png        same at 256 px (settings window, README)
  gestrel-config.ico     configuration-file icon (page + mark), for future file association
  tray-running.png, tray-paused.png, tray-disabled.png
                         previews (32 px) of the tray states drawn at runtime by
                         src/Gestrel.Platform.Windows/Tray/TrayIcons.cs — keep the geometry in sync.
Usage: python3 tools/scripts/make_icon.py
"""
import math
import os
import struct
import zlib

# ---------------------------------------------------------------- shapes

def poly(color, pts):
    def contains(x, y):
        inside = False
        j = len(pts) - 1
        for i in range(len(pts)):
            xi, yi = pts[i]
            xj, yj = pts[j]
            if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
                inside = not inside
            j = i
        return inside
    return color, contains, bbox(pts)


def circle(color, cx, cy, r):
    return color, (lambda x, y: (x - cx) ** 2 + (y - cy) ** 2 <= r * r), (cx - r, cy - r, cx + r, cy + r)


def capsule(color, x0, y0, x1, y1, r):
    def contains(x, y):
        dx, dy = x1 - x0, y1 - y0
        l2 = dx * dx + dy * dy
        t = 0 if l2 == 0 else max(0.0, min(1.0, ((x - x0) * dx + (y - y0) * dy) / l2))
        ex, ey = x - (x0 + t * dx), y - (y0 + t * dy)
        return ex * ex + ey * ey <= r * r
    return color, contains, (min(x0, x1) - r, min(y0, y1) - r, max(x0, x1) + r, max(y0, y1) + r)


def rrect(color, x, y, w, h, r):
    def contains(px, py):
        if not (x <= px <= x + w and y <= py <= y + h):
            return False
        cx = min(max(px, x + r), x + w - r)
        cy = min(max(py, y + r), y + h - r)
        return (px - cx) ** 2 + (py - cy) ** 2 <= r * r
    return color, contains, (x, y, x + w, y + h)


def bbox(pts):
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    return min(xs), min(ys), max(xs), max(ys)


def hexc(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


def transform(shapes, s, ox, oy):
    """Scales/translates polygon and circle shapes defined by (kind, args)."""
    out = []
    for kind, args in shapes:
        if kind == "poly":
            c, pts = args
            out.append(("poly", (c, [(ox + px * s, oy + py * s) for px, py in pts])))
        elif kind == "circle":
            c, cx, cy, r = args
            out.append(("circle", (c, ox + cx * s, oy + cy * s, r * s)))
    return out


def build(spec):
    make = {"poly": lambda a: poly(*a), "circle": lambda a: circle(*a), "capsule": lambda a: capsule(*a), "rrect": lambda a: rrect(*a)}
    return [make[k](a) for k, a in spec]

# ---------------------------------------------------------------- designs (64-unit grid unless noted)

MARK = [
    ("poly", (hexc("#D85A30"), [(12, 40), (32, 14), (34, 36)])),
    ("poly", (hexc("#993C1D"), [(32, 14), (52, 30), (34, 36)])),
    ("poly", (hexc("#F0997B"), [(12, 40), (34, 36), (26, 52)])),
    ("poly", (hexc("#712B13"), [(34, 36), (52, 30), (44, 48)])),
    ("circle", (hexc("#FFFFFF"), 38, 25, 2.4)),
]
DESKTOP = [("rrect", (hexc("#FBEFE6"), 2, 2, 60, 60, 14))] + MARK

CONFIG = [
    ("poly", (hexc("#B4B2A9"), [(13, 3), (40.5, 3), (53, 15.5), (53, 61), (13, 61)])),
    ("poly", (hexc("#FFFFFF"), [(14.2, 4.2), (40, 4.2), (51.8, 16), (51.8, 59.8), (14.2, 59.8)])),
    ("poly", (hexc("#F1EFE8"), [(40, 4.2), (40, 16), (51.8, 16)])),
    ("rrect", (hexc("#C9C7BE"), 19, 10, 15, 2.4, 1.2)),
    ("rrect", (hexc("#C9C7BE"), 19, 15, 10, 2.4, 1.2)),
] + transform(MARK, 0.62, 13, 17)

# Tray: 16-unit grid, identical to TrayIcons.cs
FACETS = [
    ("#D85A30", [(2, 11), (8, 2), (9, 9)]),
    ("#993C1D", [(8, 2), (14, 7), (9, 9)]),
    ("#F0997B", [(2, 11), (9, 9), (7, 14)]),
    ("#8F3517", [(9, 9), (14, 7), (12, 13)]),  # a shade lighter than the desktop facet so it shows on dark taskbars
]


def grey(rgba):
    r, g, b, a = rgba
    l = int(max(0, min(255, 0.299 * r + 0.587 * g + 0.114 * b + 40)))
    return (l, l, l, a)


def tray(state):
    spec = [("poly", (grey(hexc(c)) if state == "paused" else hexc(c), pts)) for c, pts in FACETS]
    if state == "disabled":
        spec.append(("circle", (hexc("#FFFFFF"), 12, 12, 4)))
        spec.append(("circle", (hexc("#C62828"), 12, 12, 3.2)))
        spec.append(("capsule", (hexc("#FFFFFF"), 10.2, 12, 13.8, 12, 0.75)))
    return spec

# ---------------------------------------------------------------- rendering

def render(spec, size, design, bg=None, n=4):
    shapes = build(spec)
    k = design / size
    rows = []
    for py in range(size):
        row = bytearray()
        for px in range(size):
            acc = [0.0, 0.0, 0.0, 0.0]
            for sy in range(n):
                for sx in range(n):
                    x = (px + (sx + 0.5) / n) * k
                    y = (py + (sy + 0.5) / n) * k
                    hit = bg
                    for color, contains, (x0, y0, x1, y1) in reversed(shapes):
                        if x0 <= x <= x1 and y0 <= y <= y1 and contains(x, y):
                            hit = color
                            break
                    if hit:
                        a = hit[3] / 255
                        acc[0] += hit[0] * a
                        acc[1] += hit[1] * a
                        acc[2] += hit[2] * a
                        acc[3] += a
            s = n * n
            a = acc[3] / s
            if a > 0:
                row += bytes((round(acc[0] / s / a), round(acc[1] / s / a), round(acc[2] / s / a), round(a * 255)))
            else:
                row += b"\0\0\0\0"
        rows.append(bytes(row))
    return rows


def png(rows, size):
    raw = b"".join(b"\x00" + r for r in rows)

    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")


def ico(spec, path, sizes=(16, 20, 24, 32, 48, 64, 256)):
    pngs = [png(render(spec, s, 64), s) for s in sizes]
    header = struct.pack("<HHH", 0, 1, len(sizes))
    offset = 6 + 16 * len(sizes)
    entries = b""
    for s, p in zip(sizes, pngs):
        entries += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(p), offset)
        offset += len(p)
    with open(path, "wb") as f:
        f.write(header + entries + b"".join(pngs))
    return pngs[-1]


def main():
    root = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "assets"))
    big = ico(DESKTOP, os.path.join(root, "gestrel.ico"))
    with open(os.path.join(root, "gestrel-256.png"), "wb") as f:
        f.write(big)
    ico(CONFIG, os.path.join(root, "gestrel-config.ico"))
    for state in ("running", "paused", "disabled"):
        with open(os.path.join(root, f"tray-{state}.png"), "wb") as f:
            f.write(png(render(tray(state), 32, 16), 32))
    print("icons written to", root)


if __name__ == "__main__":
    main()
