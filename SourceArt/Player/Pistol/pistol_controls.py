# Gives the Pistol_Rig bones box shapes around their parts (slide, mag, trigger),
# keeps gun_root as the big ring that moves the whole gun. Safe to run again.
# How to run: Scripting tab > Open > this file > Run Script (play button).
import bpy
import bmesh

WGT_COLLECTION = 'WGT'

# bone -> box scale (side, length, height/depth), relative to the bone length
BOXES = {
    'slide': (0.2, 1.0, 0.25),
    'mag': (0.25, 1.0, 0.5),
    'trigger': (0.5, 1.0, 1.0),
}


def find_rig():
    for o in bpy.data.objects:
        if o.type == 'ARMATURE' and 'gun_root' in o.data.bones:
            return o
    raise RuntimeError('No armature with a gun_root bone in this file')


def box_widget():
    name = 'WGT-gun_box'
    old = bpy.data.objects.get(name)
    if old:
        bpy.data.objects.remove(old)
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    s, y0, y1 = 0.45, -0.05, 1.05
    corners = [bm.verts.new(((-s, s)[i >> 2 & 1], (y0, y1)[i >> 1 & 1], (-s, s)[i & 1])) for i in range(8)]
    for a in range(8):
        for bit in (1, 2, 4):
            b = a ^ bit
            if a < b:
                bm.edges.new((corners[a], corners[b]))
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)

    wgt = bpy.data.collections.get(WGT_COLLECTION)
    if wgt is None:
        wgt = bpy.data.collections.new(WGT_COLLECTION)
        bpy.context.scene.collection.children.link(wgt)
    wgt.objects.link(obj)
    for lc in bpy.context.view_layer.layer_collection.children:
        if lc.collection == wgt:
            lc.exclude = True
    return obj


rig = find_rig()
shape = box_widget()
for name, scale in BOXES.items():
    pb = rig.pose.bones.get(name)
    if pb is None:
        continue
    pb.custom_shape = shape
    pb.custom_shape_scale_xyz = scale
    pb.use_custom_shape_bone_size = True
    if hasattr(pb, 'custom_shape_wire_width'):
        pb.custom_shape_wire_width = 2.0
    pb.color.palette = 'THEME04'

rig.data.show_bone_custom_shapes = True
print('pistol controls ready on', rig.name)
