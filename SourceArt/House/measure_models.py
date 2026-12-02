"""Prints the size of FBX models as Unity will see them: width (X), height (Y), depth (Z, the front axis), in meters.
usage: blender -b --factory-startup --python measure_models.py -- <fbx> <fbx> ...
"""
import sys
import bpy
from mathutils import Vector

for path in sys.argv[sys.argv.index('--') + 1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for obj in bpy.context.scene.objects:
        if obj.type != 'MESH':
            continue
        for corner in obj.bound_box:
            p = obj.matrix_world @ Vector(corner)
            lo = Vector(map(min, lo, p))
            hi = Vector(map(max, hi, p))
    size = hi - lo
    # Blender Z up / -Y forward -> Unity Y up / Z forward
    name = path.replace('\\', '/').split('/')[-1]
    print(f'SIZE {name}: width {size.x:.2f} height {size.z:.2f} depth {size.y:.2f}')
