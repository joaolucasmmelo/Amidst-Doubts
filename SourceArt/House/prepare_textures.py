# Extracts only the image maps from ambientCG zips and converts them for URP Lit:
#   <Id>_BaseColor.jpg, <Id>_Normal.jpg (OpenGL = Unity convention), <Id>_MetallicSmoothness.png
#   (R = metallic 0, A = smoothness = 1 - roughness)
# usage: python -I prepare_textures.py <zip dir> <extract dir> <unity textures dir> <id> <id> ...
import sys
import os
import io
import zipfile
from PIL import Image

zip_dir, extract_dir, out_root, ids = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4:]
WANTED = {'_Color.jpg': 'BaseColor', '_NormalGL.jpg': 'Normal', '_Roughness.jpg': 'Roughness'}

for asset in ids:
    archive = zipfile.ZipFile(os.path.join(zip_dir, asset + '.zip'))
    maps = {}
    for name in archive.namelist():
        # Only plain image files, no folders or other file types
        if '/' in name or '\\' in name:
            continue
        for suffix, kind in WANTED.items():
            if name.endswith(suffix):
                data = archive.read(name)
                os.makedirs(os.path.join(extract_dir, asset), exist_ok=True)
                with open(os.path.join(extract_dir, asset, os.path.basename(name)), 'wb') as f:
                    f.write(data)
                maps[kind] = Image.open(io.BytesIO(data))
    missing = [k for k in WANTED.values() if k not in maps]
    if missing:
        print(asset, 'missing', missing)
        continue

    out_dir = os.path.join(out_root, asset)
    os.makedirs(out_dir, exist_ok=True)
    maps['BaseColor'].convert('RGB').save(os.path.join(out_dir, f'{asset}_BaseColor.jpg'), quality=92)
    maps['Normal'].convert('RGB').save(os.path.join(out_dir, f'{asset}_Normal.jpg'), quality=95)
    rough = maps['Roughness'].convert('L')
    smooth = rough.point(lambda v: 255 - v)
    black = Image.new('L', rough.size, 0)
    Image.merge('RGBA', (black, black, black, smooth)).save(os.path.join(out_dir, f'{asset}_MetallicSmoothness.png'))
    print(asset, 'ok', maps['BaseColor'].size)
