# Downloads the 1K diffuse / normal (GL) / roughness JPGs of Poly Haven textures and converts them like
# prepare_textures.py: <Id>_BaseColor.jpg, <Id>_Normal.jpg, <Id>_MetallicSmoothness.png
# usage: python -I prepare_polyhaven.py <download dir> <unity textures dir> <id> <id> ...
import sys
import os
import urllib.request
from PIL import Image

download_dir, out_root, ids = sys.argv[1], sys.argv[2], sys.argv[3:]
BASE = 'https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/{id}/{id}_{map}_1k.jpg'

for asset in ids:
    folder = os.path.join(download_dir, asset)
    os.makedirs(folder, exist_ok=True)
    images = {}
    for kind, map_name in (('BaseColor', 'diff'), ('Normal', 'nor_gl'), ('Roughness', 'rough')):
        path = os.path.join(folder, f'{asset}_{map_name}_1k.jpg')
        if not os.path.exists(path):
            request = urllib.request.Request(BASE.format(id=asset, map=map_name), headers={'User-Agent': 'texture-browser'})
            with urllib.request.urlopen(request, timeout=60) as response, open(path, 'wb') as f:
                f.write(response.read())
        images[kind] = Image.open(path)

    out_dir = os.path.join(out_root, asset)
    os.makedirs(out_dir, exist_ok=True)
    images['BaseColor'].convert('RGB').save(os.path.join(out_dir, f'{asset}_BaseColor.jpg'), quality=92)
    images['Normal'].convert('RGB').save(os.path.join(out_dir, f'{asset}_Normal.jpg'), quality=95)
    rough = images['Roughness'].convert('L')
    black = Image.new('L', rough.size, 0)
    Image.merge('RGBA', (black, black, black, rough.point(lambda v: 255 - v))).save(
        os.path.join(out_dir, f'{asset}_MetallicSmoothness.png'))
    print(asset, 'ok', images['BaseColor'].size)
