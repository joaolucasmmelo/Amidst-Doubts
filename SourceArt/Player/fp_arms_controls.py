# Gives the FP_Arms_Rig controls easy-to-click shapes:
#   hand_ik      -> box around the hand
#   elbow_pole   -> small sphere
#   fingers      -> ring around each finger segment
#   root/weapon  -> flat circle / diamond
# and hides the Deform bones. Safe to run again (rebuilds the shapes).
# How to run: Scripting tab > Open > this file > Run Script (play button).
import bpy
import bmesh
from math import cos, sin, pi

RIG_NAME = 'FP_Arms_Rig'
WGT_COLLECTION = 'WGT'


def circle(bm, radius, center_y, axis='Y', segments=16):
    verts = []
    for i in range(segments):
        a = 2 * pi * i / segments
        x, z = cos(a) * radius, sin(a) * radius
        if axis == 'Y':
            co = (x, center_y, z)
        elif axis == 'Z':
            co = (x, z + center_y, 0)
        else:
            co = (0, x + center_y, z)
        verts.append(bm.verts.new(co))
    for i in range(segments):
        bm.edges.new((verts[i], verts[(i + 1) % segments]))


def make_widget(name, build):
    old = bpy.data.objects.get(name)
    if old:
        bpy.data.objects.remove(old)
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    build(bm)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    wgt.objects.link(obj)
    return obj


def box(bm):
    # around the hand: centered on the bone, a bit longer than it
    s, y0, y1 = 0.45, -0.1, 1.1
    corners = [bm.verts.new(((-s, s)[i >> 2 & 1], (y0, y1)[i >> 1 & 1], (-s, s)[i & 1])) for i in range(8)]
    for a in range(8):
        for bit in (1, 2, 4):
            b = a ^ bit
            if a < b:
                bm.edges.new((corners[a], corners[b]))


def sphere(bm):
    circle(bm, 0.5, 0.0, 'Y', 12)
    circle(bm, 0.5, 0.0, 'Z', 12)
    circle(bm, 0.5, 0.0, 'X', 12)


def ring(bm):
    circle(bm, 0.6, 0.5, 'Y', 12)


def flat_circle(bm):
    circle(bm, 1.0, 0.0, 'Z', 24)


def diamond(bm):
    pts = [(0, 0, 0), (0.25, 0.5, 0), (0, 1, 0), (-0.25, 0.5, 0), (0, 0.5, 0.25), (0, 0.5, -0.25)]
    v = [bm.verts.new(p) for p in pts]
    for a, b in ((0, 1), (1, 2), (2, 3), (3, 0), (0, 4), (4, 2), (2, 5), (5, 0), (1, 4), (4, 3), (3, 5), (5, 1)):
        bm.edges.new((v[a], v[b]))


rig = bpy.data.objects[RIG_NAME]

# widget objects live in a collection that is excluded from the scene (never rendered or exported)
wgt = bpy.data.collections.get(WGT_COLLECTION)
if wgt is None:
    wgt = bpy.data.collections.new(WGT_COLLECTION)
    bpy.context.scene.collection.children.link(wgt)

shapes = {
    'box': make_widget('WGT-box', box),
    'sphere': make_widget('WGT-sphere', sphere),
    'ring': make_widget('WGT-ring', ring),
    'circle': make_widget('WGT-circle', flat_circle),
    'diamond': make_widget('WGT-diamond', diamond),
}

for lc in bpy.context.view_layer.layer_collection.children:
    if lc.collection == wgt:
        lc.exclude = True

FINGERS = ('thumb', 'f_index', 'f_middle', 'f_ring', 'f_pinky')
for pb in rig.pose.bones:
    name = pb.name
    shape, scale = None, 1.0
    if name.startswith('hand_ik.'):
        shape = 'box'
    elif name.startswith('elbow_pole.'):
        shape, scale = 'sphere', 1.5
    elif name.startswith(FINGERS):
        shape = 'ring'
    elif name == 'root':
        shape = 'circle'
    elif name == 'weapon':
        shape = 'diamond'
    if shape:
        pb.custom_shape = shapes[shape]
        pb.custom_shape_scale_xyz = (scale, scale, scale)
        pb.use_custom_shape_bone_size = True
        if hasattr(pb, 'custom_shape_wire_width'):
            pb.custom_shape_wire_width = 2.0

# fingers get one color per side, like the IK controls
for pb in rig.pose.bones:
    if pb.name.startswith(FINGERS):
        pb.color.palette = 'THEME01' if pb.name.endswith('.R') else 'THEME03'

arm = rig.data
arm.show_bone_custom_shapes = True
deform = arm.collections.get('Deform')
if deform:
    deform.is_visible = False

print('FP arms controls ready')
