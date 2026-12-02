"""Draws the textures of the house clues that have no source art:

- T_Clue_ChildDrawing.jpg: a child's crayon drawing (mom, a birthday cake, "MAMAE" and "ABRIL 04") on paper,
  laid out on the canvas of fancy_picture_frame_01 so the frame model shows it instead of its landscape
  (the thin gilded rim of the original canvas texture is kept).
- T_Clue_TornPhoto.png: NOT made by default. The game uses a real photo (an old portrait of a couple, torn down
  the middle, the torn part transparent) put there by hand. `--photo` draws the old placeholder over it.

Run from the repo root:  python3 SourceArt/House/make_clue_textures.py
Output goes to Assets/_Project/Textures/Props. Same seed = same images.
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "Assets/_Project/Textures/Props")
FRAME_CANVAS = os.path.join(ROOT, "Assets/_Project/Models/Furniture/fancy_picture_frame_01/"
                                  "fancy_picture_frame_01_canvas_BaseColor.jpg")
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"

# Area of the frame's canvas texture (1024 px) inside its gilded rim
CANVAS_BOX = (24, 124, 1000, 850)

rng = random.Random(1987)


def noise_layer(size, scale, low, high):
    """Grain in [low, high], made from a small random image scaled up (soft blotches)."""
    w, h = size
    small = Image.new("L", (max(1, w // scale), max(1, h // scale)))
    small.putdata([rng.randint(low, high) for _ in range(small.width * small.height)])
    return small.resize(size, Image.BILINEAR)


# ---------------------------------------------------------------- crayon drawing

class Crayon:
    """Wax crayon on paper: every stroke is several thin, jittered passes, then the paper grain eats into it."""

    def __init__(self, size):
        self.size = size
        self.ink = Image.new("RGBA", size, (0, 0, 0, 0))

    def _layer(self):
        return Image.new("RGBA", self.size, (0, 0, 0, 0))

    def _merge(self, layer):
        grain = noise_layer(self.size, 2, 120, 255)
        alpha = Image.composite(layer.getchannel("A"), Image.new("L", self.size, 0), grain.point(lambda v: 255 if v > 150 else 0))
        layer.putalpha(alpha)
        self.ink.alpha_composite(layer)

    def line(self, points, color, width):
        layer = self._layer()
        draw = ImageDraw.Draw(layer)
        for _ in range(4):
            jittered = [(x + rng.uniform(-width * 0.35, width * 0.35), y + rng.uniform(-width * 0.35, width * 0.35))
                        for x, y in points]
            draw.line(jittered, fill=color + (200,), width=max(2, int(width * rng.uniform(0.5, 0.9))), joint="curve")
        self._merge(layer)

    def scribble_fill(self, polygon, color, spacing=9, width=7, angle=None):
        """Back-and-forth strokes clipped to the polygon (how kids color in)."""
        mask = Image.new("L", self.size, 0)
        ImageDraw.Draw(mask).polygon(polygon, fill=255)
        layer = self._layer()
        draw = ImageDraw.Draw(layer)
        xs = [p[0] for p in polygon]
        ys = [p[1] for p in polygon]
        cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
        reach = math.hypot(max(xs) - min(xs), max(ys) - min(ys))
        a = math.radians(angle if angle is not None else rng.uniform(20, 70))
        d = (math.cos(a), math.sin(a))
        n = (-d[1], d[0])
        offset = -reach / 2
        while offset < reach / 2:
            o = offset + rng.uniform(-2, 2)
            p0 = (cx + n[0] * o - d[0] * reach / 2, cy + n[1] * o - d[1] * reach / 2)
            p1 = (cx + n[0] * o + d[0] * reach / 2, cy + n[1] * o + d[1] * reach / 2)
            draw.line([p0, p1], fill=color + (170,), width=width)
            offset += spacing * rng.uniform(0.8, 1.3)
        clipped = self._layer()
        clipped.paste(layer, (0, 0), mask)
        self._merge(clipped)

    def circle(self, center, radius, color, width, wobble=0.06):
        steps = 40
        start = rng.uniform(0, math.tau)
        pts = []
        for i in range(steps + 3):  # overshoots the start a little, like a hand-drawn circle
            t = start + math.tau * i / steps
            r = radius * (1 + rng.uniform(-wobble, wobble))
            pts.append((center[0] + math.cos(t) * r, center[1] + math.sin(t) * r))
        self.line(pts, color, width)

    def text(self, position, text, color, size):
        font = ImageFont.truetype(FONT, size)
        x, y = position
        for ch in text:
            mask = Image.new("L", self.size, 0)
            ImageDraw.Draw(mask).text((x, y + rng.uniform(-size * 0.12, size * 0.12)), ch, font=font, fill=255)
            mask = mask.rotate(rng.uniform(-9, 9), center=(x + size / 3, y + size / 2))
            layer = self._layer()
            layer.paste(Image.new("RGBA", self.size, color + (215,)), (0, 0), mask)
            self._merge(layer)
            x += font.getlength(ch) * rng.uniform(1.0, 1.25)


def child_drawing():
    w, h = CANVAS_BOX[2] - CANVAS_BOX[0], CANVAS_BOX[3] - CANVAS_BOX[1]
    paper = Image.new("RGB", (w, h), (236, 228, 205))
    # Yellowed, stained paper
    stains = noise_layer((w, h), 60, 0, 40)
    paper = Image.composite(Image.new("RGB", (w, h), (214, 196, 160)), paper, stains.point(lambda v: v * 3))
    paper = Image.blend(paper, Image.merge("RGB", [noise_layer((w, h), 1, 200, 255)] * 3), 0.08)

    c = Crayon((w, h))
    red, pink, yellow, brown = (205, 40, 45), (230, 110, 150), (240, 190, 30), (110, 65, 30)
    green, blue, black, orange = (60, 150, 60), (50, 90, 200), (35, 30, 30), (235, 120, 30)

    # Sky line, sun and grass
    c.line([(0, 70), (w, 60)], blue, 10)
    c.circle((95, 120), 52, yellow, 12)
    c.scribble_fill([(55, 80), (135, 80), (140, 160), (52, 160)], yellow)
    for i in range(8):
        a = math.tau * i / 8 + 0.2
        c.line([(95 + math.cos(a) * 68, 120 + math.sin(a) * 68), (95 + math.cos(a) * 100, 120 + math.sin(a) * 100)], orange, 8)
    c.scribble_fill([(0, h - 90), (w, h - 110), (w, h), (0, h)], green, spacing=12, width=9, angle=80)

    # Mom: hair, head, smile, triangle dress, arms, legs
    mx, my = 300, 300
    c.scribble_fill([(mx - 70, my - 80), (mx + 70, my - 80), (mx + 85, my + 40), (mx - 85, my + 40)], brown, angle=95)
    c.circle((mx, my), 55, black, 7)
    c.scribble_fill([(mx - 40, my - 35), (mx + 40, my - 35), (mx + 40, my + 40), (mx - 40, my + 40)], (240, 200, 170))
    c.circle((mx - 18, my - 8), 6, black, 6)
    c.circle((mx + 18, my - 8), 6, black, 6)
    c.line([(mx - 22, my + 18), (mx, my + 30), (mx + 22, my + 18)], red, 6)
    dress = [(mx, my + 60), (mx - 110, my + 300), (mx + 110, my + 300)]
    c.scribble_fill(dress, pink, angle=30)
    c.line(dress + [dress[0]], red, 8)
    c.line([(mx - 50, my + 120), (mx - 150, my + 70)], black, 7)
    c.line([(mx + 50, my + 120), (mx + 175, my + 150)], black, 7)
    c.line([(mx - 40, my + 300), (mx - 45, my + 390)], black, 7)
    c.line([(mx + 40, my + 300), (mx + 45, my + 390)], black, 7)

    # Cake on a table, held out by mom's arm, with 4 candles
    cx, cy = 600, 430
    c.line([(cx - 150, cy + 130), (cx + 160, cy + 130)], brown, 10)
    c.line([(cx - 120, cy + 130), (cx - 120, cy + 260)], brown, 9)
    c.line([(cx + 130, cy + 130), (cx + 130, cy + 260)], brown, 9)
    body = [(cx - 100, cy), (cx + 105, cy), (cx + 110, cy + 125), (cx - 105, cy + 125)]
    c.scribble_fill(body, (160, 95, 50), angle=10)
    c.line(body + [body[0]], brown, 7)
    c.scribble_fill([(cx - 105, cy - 25), (cx + 110, cy - 25), (cx + 105, cy + 20), (cx - 100, cy + 20)], pink, angle=0)
    for i in range(4):
        x = cx - 70 + i * 47
        c.line([(x, cy - 25), (x, cy - 85)], blue if i % 2 else red, 9)
        c.scribble_fill([(x - 9, cy - 95), (x, cy - 120), (x + 9, cy - 95), (x, cy - 85)], orange)

    # Words, the way a kid writes them
    c.text((470, 95), "MAMÃE", red, 92)
    c.text((520, 205), "ABRIL 04!", blue, 70)
    for i in range(3):  # hearts
        hx, hy = 200 + i * 60 + rng.uniform(-8, 8), 60 + rng.uniform(-10, 10)
        c.scribble_fill([(hx, hy + 22), (hx - 22, hy), (hx - 12, hy - 12), (hx, hy - 4), (hx + 12, hy - 12), (hx + 22, hy)], red)

    paper = paper.convert("RGBA")
    paper.alpha_composite(c.ink)

    canvas = Image.open(FRAME_CANVAS).convert("RGB")
    canvas.paste(paper.convert("RGB"), CANVAS_BOX[:2])
    canvas.save(os.path.join(OUT, "T_Clue_ChildDrawing.jpg"), quality=90)


# ---------------------------------------------------------------- torn photo

def torn_photo():
    w, h = 768, 540
    border = 26
    tear_x = int(w * 0.6)

    # Sepia studio portrait: soft backdrop, a woman in front and a man beside her (mostly torn away)
    img = Image.new("L", (w, h), 0)
    draw = ImageDraw.Draw(img)
    for y in range(h):
        draw.line([(0, y), (w, y)], fill=int(175 - 55 * y / h))
    draw.ellipse([180, 120, 320, 290], fill=70)          # her hair
    draw.ellipse([200, 150, 300, 280], fill=150)         # her face
    draw.ellipse([226, 196, 244, 208], fill=110)          # eyes and mouth: just shadows at this blur
    draw.ellipse([256, 196, 274, 208], fill=110)
    draw.ellipse([238, 236, 262, 244], fill=120)
    draw.polygon([(150, h), (180, 330), (250, 300), (320, 330), (350, h)], fill=55)  # her dress
    draw.rectangle([225, 280, 275, 315], fill=140)       # neck
    draw.ellipse([400, 90, 540, 250], fill=60)           # his head (the torn edge cuts through it)
    draw.ellipse([420, 120, 520, 245], fill=130)
    draw.polygon([(340, h), (380, 300), (470, 275), (560, 300), (600, h)], fill=40)  # his suit
    draw.polygon([(455, 300), (470, 380), (485, 300)], fill=150)  # shirt
    img = img.filter(ImageFilter.GaussianBlur(5))

    # Grain, vignette, fading
    img = Image.blend(img, noise_layer((w, h), 1, 60, 200), 0.12)
    vignette = Image.new("L", (w, h), 0)
    ImageDraw.Draw(vignette).ellipse([-w * 0.2, -h * 0.25, w * 1.2, h * 1.25], fill=255)
    vignette = vignette.filter(ImageFilter.GaussianBlur(90))
    img = Image.composite(img, Image.new("L", (w, h), 25), vignette)

    sepia = Image.merge("RGB", [img.point(lambda v: min(255, int(v * 1.07 + 20))),
                                img.point(lambda v: int(v * 0.86 + 12)),
                                img.point(lambda v: int(v * 0.62 + 5))])
    photo = Image.new("RGB", (w, h), (226, 214, 188))   # yellowed paper border
    photo.paste(sepia.crop((border, border, w - border, h - border)), (border, border))
    stains = noise_layer((w, h), 90, 0, 255).filter(ImageFilter.GaussianBlur(25))
    photo = Image.composite(Image.new("RGB", (w, h), (170, 130, 80)), photo, stains.point(lambda v: max(0, v - 170)))

    # Torn edge: a jagged line down the photo; past it, nothing. A thin pale fringe where the paper tore
    edge = []
    x = tear_x
    for y in range(0, h + 1, 6):
        x += rng.uniform(-9, 9)
        x = max(tear_x - 60, min(tear_x + 60, x))
        edge.append((x, y))
    alpha = Image.new("L", (w, h), 0)
    ImageDraw.Draw(alpha).polygon([(0, 0)] + edge + [(0, h)], fill=255)
    fringe = Image.new("L", (w, h), 0)
    ImageDraw.Draw(fringe).line(edge, fill=255, width=7)
    photo = Image.composite(Image.new("RGB", (w, h), (238, 230, 212)), photo, fringe)

    # Rounded, worn corners on the kept side
    corners = Image.new("L", (w, h), 255)
    cd = ImageDraw.Draw(corners)
    for cx, cy in ((0, 0), (0, h)):
        cd.pieslice([cx - 14, cy - 14, cx + 14, cy + 14], 0, 360, fill=0)
    alpha = Image.composite(alpha, Image.new("L", (w, h), 0), corners)

    out = photo.convert("RGBA")
    out.putalpha(alpha)
    out.save(os.path.join(OUT, "T_Clue_TornPhoto.png"))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    child_drawing()
    if "--photo" in sys.argv:
        torn_photo()
    print("Written to", OUT)
