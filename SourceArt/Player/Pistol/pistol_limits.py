# Limits the Pistol_Rig parts to the way they really move:
#   slide   -> only slides back, up to 4 cm (G Y, negative)
#   trigger -> only rotates back, up to 25 degrees (R X, negative)
#   mag     -> only slides out along the grip, up to 25 cm (G Y, positive)
#              The mag limits are constraints named "Mag Limit": during a reload, when the mag
#              leaves the gun, turn them off (or key their Influence to 0) so it can move freely.
#   gun_root stays free: it moves the whole gun.
# The move/rotate tools stop at the limits. Safe to run again.
# How to run: Scripting tab > Open > this file > Run Script (play button).
import bpy
from math import radians

PREFIX = 'Gun Limit'
MAG_PREFIX = 'Mag Limit'


def find_rig():
    for o in bpy.data.objects:
        if o.type == 'ARMATURE' and 'gun_root' in o.data.bones:
            return o
    raise RuntimeError('No armature with a gun_root bone in this file')


def clear(pb):
    for c in list(pb.constraints):
        if c.name.startswith((PREFIX, MAG_PREFIX)):
            pb.constraints.remove(c)
    pb.lock_location = (False, False, False)
    pb.lock_rotation = (False, False, False)
    pb.lock_rotation_w = False


def limit_location(pb, name, y_min, y_max):
    c = pb.constraints.new('LIMIT_LOCATION')
    c.name = name
    c.owner_space = 'LOCAL'
    c.use_transform_limit = True
    c.use_min_x = c.use_max_x = c.use_min_z = c.use_max_z = True
    c.use_min_y = c.use_max_y = True
    c.min_y, c.max_y = y_min, y_max
    return c


def limit_rotation(pb, name, x_min=0.0, x_max=0.0):
    c = pb.constraints.new('LIMIT_ROTATION')
    c.name = name
    c.owner_space = 'LOCAL'
    c.use_transform_limit = True
    c.use_limit_x = c.use_limit_y = c.use_limit_z = True
    c.min_x, c.max_x = radians(x_min), radians(x_max)
    return c


rig = find_rig()
pb = rig.pose.bones

slide = pb['slide']
clear(slide)
limit_location(slide, PREFIX + ' Location', -0.04, 0.0)
slide.lock_rotation = (True, True, True)
slide.lock_rotation_w = True

trigger = pb['trigger']
clear(trigger)
trigger.rotation_mode = 'XYZ'
limit_rotation(trigger, PREFIX + ' Rotation', -25.0, 0.0)
trigger.lock_location = (True, True, True)

mag = pb['mag']
clear(mag)
limit_location(mag, MAG_PREFIX + ' Location', 0.0, 0.25)
limit_rotation(mag, MAG_PREFIX + ' Rotation')

print('pistol limits ready on', rig.name)
