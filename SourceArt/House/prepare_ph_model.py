# Downloads Poly Haven models (CC0) for Unity: the 1K FBX and its texture maps, converted like the house textures.
# Output per model, in <unity models dir>/<id>/:
#   <id>.fbx
#   <id>[_<set>]_BaseColor.jpg (.png with alpha when the set has an alpha map: glass, cloth cutouts)
#   <id>[_<set>]_Normal.jpg (OpenGL), <id>[_<set>]_MetallicSmoothness.png (R = metal, A = 1 - rough)
# Most models have one texture set (no suffix); some have several (a, b, ...), one per material.
# usage: python -I prepare_ph_model.py <download dir> <unity models dir> <id> <id> ...
import sys
import os
import io
import json
import urllib.request
from PIL import Image

download_dir, out_root, ids = sys.argv[1], sys.argv[2], sys.argv[3:]
HEADERS = {'User-Agent': 'texture-browser'}
# Map kind -> key name without a set prefix
KEYS = {'diff': 'Diffuse', 'nor_gl': 'nor_gl', 'rough': 'Rough', 'metal': 'Metal', 'alpha': 'Alpha'}


def fetch(url, path=None):
    request = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(request, timeout=120) as response:
        data = response.read()
    if path:
        with open(path, 'wb') as f:
            f.write(data)
    return data


def map_url(files, key):
    # 1K JPG (or PNG) of a map, None when the model doesn't have it
    entry = files.get(key, {}).get('1k', {})
    for fmt in ('jpg', 'png'):
        if fmt in entry:
            return entry[fmt]['url']
    return None


def texture_sets(files):
    # '' for the plain keys (Diffuse, nor_gl...), 'a', 'b', 'glass'... for prefixed ones (a_diff, glass_diff...).
    # A model can have both: a main set plus extra ones (a picture frame and its canvas)
    sets = [k[:-len('_diff')] for k in files if k.endswith('_diff')]
    if 'Diffuse' in files:
        sets.insert(0, '')
    return sets


for asset in ids:
    files = json.loads(fetch(f'https://api.polyhaven.com/files/{asset}').decode('utf-8'))
    out_dir = os.path.join(out_root, asset)
    os.makedirs(out_dir, exist_ok=True)
    fetch(files['fbx']['1k']['fbx']['url'], os.path.join(out_dir, f'{asset}.fbx'))

    for s in texture_sets(files):
        def image(kind, mode):
            key = f'{s}_{kind}' if s else KEYS[kind]
            url = map_url(files, key)
            return Image.open(io.BytesIO(fetch(url))).convert(mode) if url else None

        prefix = f'{asset}_{s}' if s else asset
        diffuse = image('diff', 'RGB')
        if diffuse is None:
            print(asset, s or '(main)', 'has no color map, skipped')
            continue
        size = diffuse.size
        alpha = image('alpha', 'L')
        if alpha:
            Image.merge('RGBA', (*diffuse.split(), alpha.resize(size))).save(os.path.join(out_dir, f'{prefix}_BaseColor.png'))
        else:
            diffuse.save(os.path.join(out_dir, f'{prefix}_BaseColor.jpg'), quality=92)
        normal = image('nor_gl', 'RGB')
        if normal:
            normal.save(os.path.join(out_dir, f'{prefix}_Normal.jpg'), quality=95)
        rough = image('rough', 'L')
        metal = image('metal', 'L')
        rough = rough.resize(size) if rough else Image.new('L', size, 160)
        metal = metal.resize(size) if metal else Image.new('L', size, 0)
        zero = Image.new('L', size, 0)
        Image.merge('RGBA', (metal, zero, zero, rough.point(lambda v: 255 - v))).save(
            os.path.join(out_dir, f'{prefix}_MetallicSmoothness.png'))
        print(asset, s or '(main)', 'ok', size, 'alpha' if alpha else '', 'normal' if normal else 'no normal')
