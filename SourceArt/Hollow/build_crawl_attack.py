"""Builds the crawling Hollow's attack clip from the lying pose of the Mixamo crawl (no crawl attack on Mixamo).
Same phases as the standing attack, timed to EnemyData's defaults (30 fps):
  wind-up   frames 1-25  (0.8 s): rears up on its arms, head raised at the player (the warning)
  lunge     frames 25-52 (0.9 s): throws itself forward, arms reaching for the ankles, head darts down to bite
                                  (the bite lands in the hit window, the lunge's second half)
  recover   frames 52-76 (0.8 s): sinks back into the crawl pose
Poses are rotations around the body's sideways axis (degrees, negative = tips up) on top of the crawl pose,
plus a small forward shift of the hips (the code moves the body for the lunge itself).

usage: blender -b --factory-startup --python build_crawl_attack.py -- <Hollow Crawl.fbx> <out.fbx>
"""
import bpy
import sys
from math import radians
from mathutils import Matrix, Vector

CRAWL, OUT = sys.argv[sys.argv.index('--') + 1:]
P = 'mixamorig:'

# frame -> {bone: degrees around the sideways axis}, plus hips shift in meters (forward, up)
KEYS = {
    1: ({}, (0.0, 0.0)),
    25: ({'Spine': -8, 'Spine1': -10, 'Spine2': -12, 'Neck': -4, 'Head': -6,
          'LeftArm': -35, 'RightArm': -35, 'LeftForeArm': -20, 'RightForeArm': -20}, (-0.04, 0.06)),
    37: ({'Spine': 2, 'Spine1': 0, 'Spine2': -4, 'Neck': 0, 'Head': -6,
          'LeftArm': -75, 'RightArm': -75, 'LeftForeArm': 15, 'RightForeArm': 15}, (0.08, 0.02)),
    45: ({'Spine': 4, 'Spine1': 4, 'Spine2': 6, 'Neck': 12, 'Head': 24,
          'LeftArm': -45, 'RightArm': -45, 'LeftForeArm': 5, 'RightForeArm': 5}, (0.1, 0.0)),
    52: ({'Spine': 4, 'Spine1': 4, 'Spine2': 6, 'Neck': 10, 'Head': 18,
          'LeftArm': -45, 'RightArm': -45, 'LeftForeArm': 5, 'RightForeArm': 5}, (0.1, 0.0)),
    76: ({}, (0.0, 0.0)),
}
ORDER = ['Spine', 'Spine1', 'Spine2', 'Neck', 'Head', 'LeftArm', 'LeftForeArm', 'RightArm', 'RightForeArm']

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=CRAWL)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
scene = bpy.context.scene
scene.render.fps = 30
scene.frame_set(1)
base = {pb.name: pb.matrix_basis.copy() for pb in arm.pose.bones}
arm.animation_data_clear()

to_local = arm.matrix_world.inverted().to_3x3()
# The body faces -Y, its left is +X: the sideways axis is X, forward is -Y, up is +Z (world)
side = (to_local @ Vector((1, 0, 0))).normalized()


def update():
    bpy.context.view_layer.update()


def tip(name, degrees):
    pb = arm.pose.bones[P + name]
    pivot = pb.head.copy()
    turn = Matrix.Translation(pivot) @ Matrix.Rotation(radians(degrees), 4, side) @ Matrix.Translation(-pivot)
    pb.matrix = turn @ pb.matrix
    update()


action = bpy.data.actions.new('Hollow Crawl Attack')
arm.animation_data_create().action = action
for frame, (angles, (forward, up)) in KEYS.items():
    for pb in arm.pose.bones:
        pb.matrix_basis = base[pb.name].copy()
    update()
    hips = arm.pose.bones[P + 'Hips']
    shift = to_local @ Vector((0.0, -forward, up))
    m = hips.matrix.copy()
    m.translation += shift
    hips.matrix = m
    update()
    for name in ORDER:
        if name in angles:
            tip(name, angles[name])
    for pb in arm.pose.bones:
        pb.keyframe_insert('location', frame=frame)
        pb.keyframe_insert('rotation_quaternion', frame=frame)
action.frame_range = (1, max(KEYS))

# Report: head height and reach at each key (sanity check that "negative tips up")
for frame in KEYS:
    scene.frame_set(frame)
    head = arm.matrix_world @ arm.pose.bones[P + 'Head'].head
    hand = arm.matrix_world @ arm.pose.bones[P + 'LeftHand'].head
    print(f'KEY {frame:3d}: head z {head.z:.2f} y {head.y:.2f} | left hand z {hand.z:.2f} y {hand.y:.2f}')

for o in bpy.context.view_layer.objects:
    o.select_set(o == arm)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_selection=True,
    object_types={'ARMATURE'},
    add_leaf_bones=False,
    bake_anim=True,
    bake_anim_use_all_actions=False,
    bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True,
    bake_anim_simplify_factor=0.0,
)
print('saved', OUT)
