"""Bakes every Pistol_X + Arms_Pistol_X pair (hands follow the gun through constraints) into plain
keyframes, removes the constraints and saves a new baked file. The source file is never saved.

usage: blender -b --disable-autoexec <FP_Arms_Gloved.blend> --python bake_viewmodel.py -- <out.blend>
"""
import bpy
import sys

OUT = sys.argv[sys.argv.index('--') + 1]
ARMS_PREFIX, GUN_PREFIX = 'Arms_Pistol_', 'Pistol_'
SKIP = {'Base'}

scene = bpy.context.scene
arms = bpy.data.objects['FP_Arms_Rig']
gun = bpy.data.objects['Pistol_Rig']


def assign(obj, act):
    ad = obj.animation_data or obj.animation_data_create()
    ad.action = act
    ident = 'OB' + obj.name
    slot = next((s for s in act.slots if s.identifier == ident), None)
    if slot is None:
        raise RuntimeError(f'{act.name} has no slot for {obj.name}')
    ad.action_slot = slot


def reset_pose():
    # unkeyed channels keep whatever the last action left: start every bake from the base pose
    for rig in (arms, gun):
        for pb in rig.pose.bones:
            for c in pb.constraints:
                c.influence = 1.0
    assign(gun, bpy.data.actions[GUN_PREFIX + 'Base'])
    assign(arms, bpy.data.actions[ARMS_PREFIX + 'Base'])
    scene.frame_set(1)


def bake_bones(rig):
    return [pb for pb in rig.pose.bones if rig.data.bones[pb.name].use_deform or pb.name == 'root']


def new_action(name, rig, samples, start, end):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    act.use_frame_range = True
    act.frame_start, act.frame_end = start, end
    slot = act.slots.new(id_type='OBJECT', name=rig.name)
    strip = act.layers.new('Layer').strips.new(type='KEYFRAME')
    bag = strip.channelbag(slot, ensure=True)
    frames = list(range(start, end + 1))
    for bone, mats in samples.items():
        locs, quats, scales = [], [], []
        prev = None
        for m in mats:
            l, q, s = m.decompose()
            if prev is not None and prev.dot(q) < 0:
                q.negate()
            prev = q
            locs.append(l); quats.append(q); scales.append(s)
        for prop, values, size in (('location', locs, 3), ('rotation_quaternion', quats, 4), ('scale', scales, 3)):
            for i in range(size):
                fc = bag.fcurves.new(f'pose.bones["{bone}"].{prop}', index=i, group_name=bone)
                fc.keyframe_points.add(len(frames))
                co = []
                for f, v in zip(frames, values):
                    co += [f, v[i]]
                fc.keyframe_points.foreach_set('co', co)
                for kp in fc.keyframe_points:
                    kp.interpolation = 'LINEAR'
                fc.update()
    return act


names = sorted(a.name[len(GUN_PREFIX):] for a in bpy.data.actions
               if a.name.startswith(GUN_PREFIX) and a.name[len(GUN_PREFIX):] not in SKIP)
baked = []
for n in names:
    gun_act = bpy.data.actions[GUN_PREFIX + n]
    arms_act = bpy.data.actions.get(ARMS_PREFIX + n)
    if arms_act is None:
        print('SKIP', n, '(no arms action)')
        continue
    reset_pose()
    assign(gun, gun_act)
    assign(arms, arms_act)
    start, end = (int(round(v)) for v in gun_act.frame_range)   # the gun sets the clip length
    a_start, a_end = (int(round(v)) for v in arms_act.frame_range)
    if (a_start, a_end) != (start, end):
        print(f'NOTE {n}: arms range {a_start}-{a_end}, gun range {start}-{end}; using the gun range')
    samples = {rig: {pb.name: [] for pb in bake_bones(rig)} for rig in (arms, gun)}
    for f in range(start, end + 1):
        scene.frame_set(f)
        for rig in (arms, gun):
            for pb in bake_bones(rig):
                samples[rig][pb.name].append(
                    rig.convert_space(pose_bone=pb, matrix=pb.matrix, from_space='POSE', to_space='LOCAL'))
    baked.append((n, start, end, samples))
    print(f'baked {n}: frames {start}-{end}')

# swap the sources for the baked actions (same names, so the clips keep them)
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)
for rig in (arms, gun):
    rig.animation_data.action = None
    for pb in rig.pose.bones:
        for c in list(pb.constraints):
            pb.constraints.remove(c)
        pb.rotation_mode = 'QUATERNION'
        pb.matrix_basis.identity()
for n, start, end, samples in baked:
    new_action(ARMS_PREFIX + n, arms, samples[arms], start, end)
    new_action(GUN_PREFIX + n, gun, samples[gun], start, end)

assign(arms, bpy.data.actions[ARMS_PREFIX + 'Idle'])
assign(gun, bpy.data.actions[GUN_PREFIX + 'Idle'])
scene.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=OUT, relative_remap=True)
print('saved', OUT, [b[0] for b in baked])
