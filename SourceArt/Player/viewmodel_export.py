"""Exports one rig of the baked viewmodel file, with only its own actions.

usage: blender -b <FP_Pistol_Viewmodel_Baked.blend> --python export_viewmodel.py -- <arms|gun> <out.fbx>
"""
import bpy
import sys

which, out = sys.argv[sys.argv.index('--') + 1:]
rig_name, mesh_name, prefix = {
    'arms': ('FP_Arms_Rig', 'FP_Arms', 'Arms_Pistol_'),
    'gun': ('Pistol_Rig', 'Pistol', 'Pistol_'),
}[which]

for a in list(bpy.data.actions):
    if not a.name.startswith(prefix) or (prefix == 'Pistol_' and a.name.startswith('Arms_')):
        bpy.data.actions.remove(a)
# the other rig loses its action: clear it so nothing dangles
for o in bpy.data.objects:
    if o.type == 'ARMATURE' and o.name != rig_name and o.animation_data:
        o.animation_data.action = None

rig, mesh = bpy.data.objects[rig_name], bpy.data.objects[mesh_name]
for o in bpy.context.view_layer.objects:
    o.select_set(False)
for o in (rig, mesh):
    o.hide_select = False   # meshes are often unselectable while animating; the export needs them selected
    o.hide_set(False)
    o.select_set(True)
bpy.context.view_layer.objects.active = rig

bpy.ops.export_scene.fbx(
    filepath=out,
    use_selection=True,
    object_types={'ARMATURE', 'MESH'},
    apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y',
    mesh_smooth_type='FACE',
    add_leaf_bones=False,
    use_armature_deform_only=False,
    bake_anim=True,
    bake_anim_use_all_bones=True,
    bake_anim_use_nla_strips=False,
    bake_anim_use_all_actions=True,
    bake_anim_force_startend_keying=True,
    bake_anim_step=1.0,
    bake_anim_simplify_factor=0.0,
)
print('exported', out, sorted(a.name for a in bpy.data.actions))
