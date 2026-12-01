# Adds Limit Rotation constraints to the FP_Arms_Rig fingers so joints only bend like real ones:
#   X = curl (positive closes the hand), Z = spread sideways, Y = twist (locked)
# The rotate tool (R) stops at the limits. Safe to run again.
# How to run: Scripting tab > Open > this file > Run Script (play button).
import bpy
from math import radians

RIG_NAME = 'FP_Arms_Rig'
CONSTRAINT_NAME = 'Finger Limit'

# (x min, x max), (y min, y max), (z min, z max) in degrees, for the right hand
LIMITS = {
    'f_.01': ((-15, 90), (0, 0), (-20, 20)),
    'f_.02': ((0, 105), (0, 0), (0, 0)),
    'f_.03': ((0, 80), (0, 0), (0, 0)),
    'thumb.01': ((-30, 60), (-30, 30), (-40, 30)),
    'thumb.02': ((-10, 70), (0, 0), (-15, 15)),
    'thumb.03': ((0, 80), (0, 0), (0, 0)),
}


def limits_for(name):
    if name.startswith('thumb.'):
        return LIMITS.get(name[:8])
    if name.startswith('f_'):
        segment = name.split('.')[1]
        return LIMITS.get(f'f_.{segment}')
    return None


rig = bpy.data.objects[RIG_NAME]
for pb in rig.pose.bones:
    lim = limits_for(pb.name)
    old = pb.constraints.get(CONSTRAINT_NAME)
    if old:
        pb.constraints.remove(old)
    if lim is None:
        continue
    (x0, x1), (y0, y1), (z0, z1) = lim
    if pb.name.endswith('.L'):
        # the left hand is a mirror: twist and spread go the other way
        y0, y1 = -y1, -y0
        z0, z1 = -z1, -z0
    c = pb.constraints.new('LIMIT_ROTATION')
    c.name = CONSTRAINT_NAME
    c.owner_space = 'LOCAL'
    c.use_transform_limit = True
    c.use_limit_x = c.use_limit_y = c.use_limit_z = True
    c.min_x, c.max_x = radians(x0), radians(x1)
    c.min_y, c.max_y = radians(y0), radians(y1)
    c.min_z, c.max_z = radians(z0), radians(z1)

print('finger limits ready')
