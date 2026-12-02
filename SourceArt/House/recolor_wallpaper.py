# Color variants of a two-tone wallpaper (light pattern on a darker ground): only the ground changes color,
# keeping its stains (its brightness variation); the pattern stays as it is.
# usage: python -I recolor_wallpaper.py <diffuse.jpg> <out dir> <prefix>
import sys
import os
import numpy as np
from PIL import Image

src, out_dir, prefix = sys.argv[1], sys.argv[2], sys.argv[3]
GROUNDS = {
    'Teal': None,                 # original
    'Green': (46, 72, 48),
    'Wine': (96, 30, 36),
    'Mustard': (98, 70, 26),
    'Dusty': (66, 62, 60),
    'Rose': (118, 70, 76),
}

img = np.asarray(Image.open(src).convert('RGB')).astype(np.float32) / 255.0
lum = img @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
# Pattern = the bright parts. Soft edge between ground and pattern
lo, hi = np.percentile(lum, 35), np.percentile(lum, 60)
pattern = np.clip((lum - lo) / (hi - lo), 0.0, 1.0)
pattern = pattern * pattern * (3 - 2 * pattern)
ground_lum = lum[pattern < 0.1].mean()

os.makedirs(out_dir, exist_ok=True)
for name, color in GROUNDS.items():
    if color is None:
        out = img
    else:
        target = np.array(color, dtype=np.float32) / 255.0
        # Ground: target color carrying the original ground's light and dark blotches
        ground = target[None, None, :] * (lum / ground_lum)[..., None]
        out = ground * (1 - pattern[..., None]) + img * pattern[..., None]
    Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).save(
        os.path.join(out_dir, f'{prefix}{name}_BaseColor.jpg'), quality=92)
    print('saved', name)
