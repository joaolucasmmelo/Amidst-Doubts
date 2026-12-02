"""Draws the paper of the story letters (ReadableNote), two images each:

- T_Letter_<Name>.png: the blank sheet, shown full screen when the note is read (the game writes the text on it,
  in the current language).
- T_Letter_<Name>_World.png: the same sheet covered in unreadable handwriting, used on the quad lying in the house.

Sheets:
- Mike: a page torn out of a child's spiral notebook (ruled lines, red margin, ripped holes on the left).
- Johan: an aged, folded letter (fold creases, a coffee ring, foxing spots).
- Maggie: a crumpled, yellowed sheet with dried blood smudges and a thumbprint.

The torn and rough edges are transparent. Run from the repo root:  python3 SourceArt/House/make_letter_textures.py
Output goes to Assets/_Project/Textures/Props. Same seed = same images.
"""
import math
import os
import random

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "Assets/_Project/Textures/Props")

W, H = 768, 1024

rng = random.Random(1313)


def noise(size, scale, low, high):
    """Soft blotches in [low, high]: a small random image scaled up."""
    w, h = size
    small = Image.new("L", (max(1, w // scale), max(1, h // scale)))
    small.putdata([rng.randint(low, high) for _ in range(small.width * small.height)])
    return small.resize(size, Image.BICUBIC)


def tint(gray, dark, light):
    """Maps a grayscale image onto the gradient dark -> light."""
    r = gray.point(lambda v: int(dark[0] + (light[0] - dark[0]) * v / 255))
    g = gray.point(lambda v: int(dark[1] + (light[1] - dark[1]) * v / 255))
    b = gray.point(lambda v: int(dark[2] + (light[2] - dark[2]) * v / 255))
    return Image.merge("RGB", (r, g, b))


def paper(dark, light):
    """Paper base: large uneven aging + fine fibre grain."""
    big = noise((W, H), 96, 150, 255)
    mid = noise((W, H), 24, 200, 255)
    fine = noise((W, H), 2, 215, 255)
    gray = ImageChops.multiply(ImageChops.multiply(big, mid), fine)
    gray = gray.point(lambda v: min(255, int(v * 1.25)))
    return tint(gray, dark, light)


def darken_edges(img, strength, width):
    """Edges and corners browned by age and fingers."""
    mask = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(mask)
    for i in range(width):
        v = int(255 * (1 - i / width) ** 2)
        d.rectangle([i, i, W - 1 - i, H - 1 - i], outline=v)
    mask = mask.filter(ImageFilter.GaussianBlur(width / 3))
    mask = ImageChops.multiply(mask, noise((W, H), 40, 120, 255))
    brown = Image.new("RGB", (W, H), strength)
    return Image.composite(brown, img, mask.point(lambda v: int(v * 0.85)))


def stain(img, color, center, radius, alpha, ring=False, solid=False):
    """Water/coffee stain: a soft blob, or a ring darker on its rim."""
    layer = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(layer)
    cx, cy = center
    pts = []
    for i in range(48):
        a = i / 48 * math.tau
        r = radius * (1 + rng.uniform(-0.08, 0.08))
        pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
    if ring:
        d.line(pts + [pts[0]], fill=255, width=max(2, int(radius * 0.06)))
        d.polygon(pts, fill=60)
        layer = layer.filter(ImageFilter.GaussianBlur(3))
    else:
        d.polygon(pts, fill=255)
        layer = layer.filter(ImageFilter.GaussianBlur(radius * 0.35))
    layer = ImageChops.multiply(layer, noise((W, H), 24 if solid else 8, 190 if solid else 120, 255))
    return Image.composite(Image.new("RGB", (W, H), color), img, layer.point(lambda v: int(v * alpha)))


def spots(img, color, count, rmin, rmax, alpha):
    """Foxing: small rust spots."""
    for _ in range(count):
        img = stain(img, color, (rng.uniform(0, W), rng.uniform(0, H)), rng.uniform(rmin, rmax), alpha)
    return img


def crease(img, a, b, depth):
    """A fold: a thin dark line with a lighter side, slightly wobbly."""
    shade = Image.new("L", (W, H), 0)
    light = Image.new("L", (W, H), 0)
    ds, dl = ImageDraw.Draw(shade), ImageDraw.Draw(light)
    steps = 40
    prev = None
    nx, ny = b[1] - a[1], a[0] - b[0]
    n = math.hypot(nx, ny) or 1
    nx, ny = nx / n, ny / n
    for i in range(steps + 1):
        t = i / steps
        j = rng.uniform(-1.5, 1.5)
        p = (a[0] + (b[0] - a[0]) * t + nx * j, a[1] + (b[1] - a[1]) * t + ny * j)
        if prev:
            ds.line([prev, p], fill=255, width=2)
            dl.line([(prev[0] + nx * 3, prev[1] + ny * 3), (p[0] + nx * 3, p[1] + ny * 3)], fill=255, width=4)
        prev = p
    shade = shade.filter(ImageFilter.GaussianBlur(1.2))
    light = light.filter(ImageFilter.GaussianBlur(2.5))
    img = Image.composite(Image.new("RGB", (W, H), (255, 250, 235)), img, light.point(lambda v: int(v * depth * 0.5)))
    return Image.composite(Image.new("RGB", (W, H), (70, 55, 35)), img, shade.point(lambda v: int(v * depth)))


def crumple(img, amount):
    """Crumpled paper: random facets lit from the top left."""
    facets = Image.new("L", (W, H), 128)
    d = ImageDraw.Draw(facets)
    for _ in range(260):
        x, y = rng.uniform(-30, W + 30), rng.uniform(-30, H + 30)
        a = rng.uniform(0, math.tau)
        L = rng.uniform(40, 140)
        x2, y2 = x + math.cos(a) * L, y + math.sin(a) * L
        v = 128 + int(math.cos(a - 2.4) * 30)
        d.polygon([(x, y), (x2, y2), (x + rng.uniform(-70, 70), y + rng.uniform(-70, 70))], fill=v)
    facets = facets.filter(ImageFilter.GaussianBlur(10))
    shaded = ImageChops.multiply(img, Image.merge("RGB", [facets.point(lambda v: min(255, int(v * 1.6)))] * 3))
    return Image.blend(img, shaded, amount)


def rough_mask(margin, jag, torn_left=False, holes=False):
    """Sheet outline: slightly irregular edges (a smooth random walk), transparent outside.
    torn_left: ripped out of a spiral binding."""
    mask = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(mask)
    left = margin + (26 if torn_left else 0)

    def walk(count, limit, rough):
        out, v, vel = [], 0.0, 0.0
        for _ in range(count):
            vel = vel * 0.8 + rng.uniform(-rough, rough)
            v = max(-limit, min(limit, v + vel))
            out.append(v + rng.uniform(-rough * 0.3, rough * 0.3))
        return out

    step = 4
    pts = []
    top = range(left, W - margin, step)
    pts += [(x, margin + o) for x, o in zip(top, walk(len(top), jag, jag * 0.35))]
    right = range(margin, H - margin, step)
    pts += [(W - margin + o, y) for y, o in zip(right, walk(len(right), jag, jag * 0.35))]
    bottom = range(W - margin, left, -step)
    pts += [(x, H - margin + o) for x, o in zip(bottom, walk(len(bottom), jag, jag * 0.35))]
    side = range(H - margin, margin, -3 if torn_left else -step)
    if torn_left:
        pts += [(left + o + rng.uniform(-2.5, 2.5), y) for y, o in zip(side, walk(len(side), 12, 2.5))]
    else:
        pts += [(left + o, y) for y, o in zip(side, walk(len(side), jag, jag * 0.35))]
    d.polygon(pts, fill=255)
    if holes:
        # What is left of the spiral holes: half circles bitten out of the torn edge
        for y in range(70, H - 40, 42):
            r = 9
            cx = left + 4 + rng.uniform(-2, 2)
            d.ellipse([cx - r, y - r, cx + r, y + r], fill=0)
            if rng.random() < 0.4:
                d.polygon([(cx + r - 2, y - 3), (cx + r + rng.uniform(6, 16), y + rng.uniform(-6, 6)), (cx + r - 2, y + 3)], fill=0)
    return mask.filter(ImageFilter.GaussianBlur(0.8))


def scribble(img, box, color, line_h, slant, size, wobble, words_per_line=(5, 9), lines=None, alpha=210):
    """Unreadable handwriting: rows of loops and strokes that read as writing from a distance."""
    x0, y0, x1, y1 = box
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    rows = lines or int((y1 - y0) / line_h)
    for row in range(rows):
        y = y0 + row * line_h + rng.uniform(-2, 2)
        x = x0 + (rng.uniform(20, 50) if row == 0 else rng.uniform(0, 8))
        end = x1 if row < rows - 1 else rng.uniform(x0 + (x1 - x0) * 0.3, x1 - 60)
        while x < end:
            word = rng.randint(2, 7)
            prev = None
            for _ in range(word * 3):
                if x > end:
                    break
                h = size * rng.choice([0.6, 0.6, 0.7, 1.0, 1.4, -0.5])
                px = x + slant * abs(h) * 0.3
                pts = [(x, y), (px + size * 0.3, y - h), (x + size * 0.55, y + rng.uniform(-wobble, wobble))]
                if prev:
                    pts.insert(0, prev)
                d.line(pts, fill=color + (alpha,), width=2, joint="curve")
                prev = pts[-1]
                x += size * rng.uniform(0.35, 0.6)
            x += size * rng.uniform(0.7, 1.2)
        if row == rows - 1:
            break
    layer = layer.filter(ImageFilter.GaussianBlur(0.6))
    out = img.convert("RGBA")
    out.alpha_composite(layer)
    return out.convert("RGB")


def finish(img, mask, name, write):
    out = img.convert("RGBA")
    out.putalpha(mask)
    out.save(os.path.join(OUT, f"T_Letter_{name}.png"))
    w = write(img).convert("RGBA")
    w.putalpha(mask)
    w.save(os.path.join(OUT, f"T_Letter_{name}_World.png"))
    print("wrote", f"T_Letter_{name}.png", f"T_Letter_{name}_World.png")


# ---------------------------------------------------------------- sheets

def mike():
    img = paper((205, 198, 178), (246, 243, 232))
    # Ruled lines and the red margin, faded
    lines = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(lines)
    for y in range(150, H - 40, 44):
        d.line([(0, y), (W, y)], fill=(95, 125, 170, 90), width=2)
    d.line([(132, 0), (132, H)], fill=(185, 70, 70, 110), width=2)
    d.line([(0, 104), (W, 104)], fill=(95, 125, 170, 120), width=2)
    out = img.convert("RGBA")
    out.alpha_composite(lines)
    img = out.convert("RGB")
    img = crease(img, (0, H * 0.52), (W, H * 0.49), 0.45)
    img = stain(img, (150, 120, 80), (W * 0.78, H * 0.86), 70, 0.25)
    img = spots(img, (140, 110, 70), 10, 3, 9, 0.35)
    img = darken_edges(img, (150, 125, 90), 40)
    mask = rough_mask(14, 1.5, torn_left=True, holes=True)
    # Pencil, big round letters of a child
    finish(img, mask, "Mike", lambda i: scribble(i, (150, 140, W - 70, 580), (70, 70, 80), 44, 0.2, 28, 5, alpha=200))


def johan():
    img = paper((196, 178, 140), (240, 230, 205))
    img = crease(img, (0, H / 3), (W, H / 3 + 4), 0.7)
    img = crease(img, (0, 2 * H / 3), (W, 2 * H / 3 - 3), 0.7)
    img = crease(img, (W / 2 + 3, 0), (W / 2 - 2, H), 0.35)
    img = stain(img, (120, 85, 45), (W * 0.74, H * 0.18), 85, 0.45, ring=True)
    img = stain(img, (150, 120, 75), (W * 0.2, H * 0.9), 120, 0.25)
    img = spots(img, (135, 95, 55), 26, 2, 10, 0.45)
    img = darken_edges(img, (140, 110, 70), 55)
    mask = rough_mask(12, 2.5)
    # Ink, small and tight, the last lines shakier
    finish(img, mask, "Johan", lambda i: scribble(i, (80, 110, W - 80, H - 150), (35, 40, 70), 36, 0.6, 14, 3, alpha=215))


def maggie():
    img = paper((180, 158, 115), (232, 218, 185))
    img = crumple(img, 0.4)
    img = crease(img, (0, H / 2 + 6), (W, H / 2 - 6), 0.6)
    img = spots(img, (120, 85, 50), 30, 2, 12, 0.5)
    # Dried blood: a smear in a corner, a few drops and a thumbprint on the edge
    img = stain(img, (90, 18, 14), (W * 0.86, H * 0.9), 55, 0.75, solid=True)
    for _ in range(6):
        img = stain(img, (100, 22, 16), (W * 0.86 + rng.uniform(-120, 60), H * 0.9 + rng.uniform(-200, 40)), rng.uniform(4, 11), 0.85, solid=True)
    thumb = Image.new("L", (W, H), 0)
    td = ImageDraw.Draw(thumb)
    cx, cy = 60, H * 0.62
    for r in range(4, 44, 5):
        td.ellipse([cx - r * 0.8, cy - r, cx + r * 0.8, cy + r], outline=255, width=2)
    thumb = thumb.filter(ImageFilter.GaussianBlur(1.2))
    img = Image.composite(Image.new("RGB", (W, H), (110, 30, 22)), img, thumb.point(lambda v: int(v * 0.55)))
    img = darken_edges(img, (125, 95, 55), 60)
    mask = rough_mask(14, 4)
    # Pressed hard, hurried and slanted
    finish(img, mask, "Maggie", lambda i: scribble(i, (80, 100, W - 70, H - 300), (30, 25, 25), 38, 1.2, 15, 5, alpha=220))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    mike()
    johan()
    maggie()
