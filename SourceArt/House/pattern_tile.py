# Cuts one seamless repeat out of a photo of a repeating pattern (fabric, wallpaper scan).
# Finds the horizontal and vertical repeat by autocorrelation, crops one repeat from the middle of the photo,
# and cross-fades each edge with the photo's real continuation (one period away) so it tiles without seams.
# usage: python -I pattern_tile.py <photo> <out.jpg> [min period px]
import sys
import numpy as np
from PIL import Image

src, out_path = sys.argv[1], sys.argv[2]
min_period = int(sys.argv[3]) if len(sys.argv) > 3 else 80

photo = Image.open(src).convert('RGB')
rgb = np.asarray(photo).astype(np.float32)
gray = rgb @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
h, w = gray.shape


def period(axis):
    # Mean autocorrelation of the rows (axis=1) or columns (axis=0), first strong peak past min_period
    g = gray - gray.mean(axis=axis, keepdims=True)
    n = g.shape[axis]
    spectrum = np.fft.rfft(g, n=2 * n, axis=axis)
    corr = np.fft.irfft(spectrum * np.conj(spectrum), axis=axis)
    corr = corr.mean(axis=1 - axis)[:n // 2]
    corr /= corr[0]
    best = max(range(min_period, n // 2 - 1), key=lambda i: corr[i])
    return best, corr[best]


px, cx = period(1)
py, cy = period(0)
print(f'period x {px}px (corr {cx:.2f}), y {py}px (corr {cy:.2f})')

# One repeat from the middle, with room for one more period after it on both axes
x0 = max(0, (w - 2 * px) // 2)
y0 = max(0, (h - 2 * py) // 2)
tile = rgb[y0:y0 + py, x0:x0 + px].copy()
margin_x, margin_y = px // 8, py // 8

# Left edge blends toward what comes right after the right edge (the next repeat's start), and so on
after_x = rgb[y0:y0 + py, x0 + px:x0 + px + margin_x]
ramp = np.linspace(0, 1, margin_x, dtype=np.float32)[None, :, None]
tile[:, :margin_x] = tile[:, :margin_x] * ramp + after_x * (1 - ramp)
after_y = np.concatenate([tile[:0], rgb[y0 + py:y0 + py + margin_y, x0:x0 + px]], axis=0)
# (the y blend uses the already x-blended tile for consistency at the corner)
after_y[:, :margin_x] = after_y[:, :margin_x] * ramp + rgb[y0 + py:y0 + py + margin_y, x0 + px:x0 + px + margin_x] * (1 - ramp)
ramp_y = np.linspace(0, 1, margin_y, dtype=np.float32)[:, None, None]
tile[:margin_y] = tile[:margin_y] * ramp_y + after_y * (1 - ramp_y)

out = Image.fromarray(np.clip(tile, 0, 255).astype(np.uint8))
# Square power of two for the GPU; the aspect goes back through the material tiling
out = out.resize((1024, 1024), Image.LANCZOS)
out.save(out_path, quality=92)
print('saved', out_path, 'aspect', round(px / py, 3))
