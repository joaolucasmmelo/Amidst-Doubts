"""Builds the dismemberable Hollow from the raw Cinema 4D FBX:
  - real scale (meters), no C4D leftovers (Root/Master/foot control empties, baked action)
  - the mesh cut into segments that share the skeleton: Body, Head, ArmL, ArmR, LegL, LegR
  - every cut closed on both sides by a flesh cap (material Hollow_Gore), so a missing piece leaves a stump
  - original normals kept across the cuts: the whole model shows no seams
Saves the .blend and exports the FBX for Unity.

usage: blender -b --factory-startup --python build_hollow.py -- <raw.fbx> <out.blend> <out.fbx> <textures dir>
"""
import bpy
import bmesh
import os
import sys
from mathutils import Matrix, Vector

RAW, OUT_BLEND, OUT_FBX, TEX = sys.argv[sys.argv.index('--') + 1:]

# segment name, bone the cut goes through, its child (sets the direction), fraction along the bone,
# radius around the cut point that the plane may slice
CUTS = [
    ('ArmL', 'L_arm', 'L_elbow', 0.45, 0.15),
    ('ArmR', 'R_arm', 'R_elbow', 0.45, 0.15),
    ('LegL', 'L_leg', 'L_knee', 0.40, 0.22),
    ('LegR', 'R_leg', 'R_knee', 0.40, 0.22),
    ('Head', 'neck', 'head', 0.45, 0.14),
]
SEGMENTS = ['Body'] + [c[0] for c in CUTS]
ON_PLANE = 1e-4

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=RAW)
scene = bpy.context.scene

# ========================================================
# CLEANUP: bake transforms, drop C4D leftovers
# ========================================================

rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
src = next(o for o in bpy.data.objects if o.type == 'MESH')
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)
if rig.animation_data:
    rig.animation_data_clear()
for pb in rig.pose.bones:
    pb.matrix_basis.identity()

mw = src.matrix_world.copy()
src.parent = None
src.matrix_world = Matrix.Identity(4)
src.data.transform(mw)
for o in list(bpy.data.objects):
    if o.type == 'EMPTY':
        bpy.data.objects.remove(o)
with bpy.context.temp_override(selected_editable_objects=[rig], selected_objects=[rig], active_object=rig, object=rig):
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
rig.name = rig.data.name = 'Hollow_Rig'
bpy.context.view_layer.update()

bones = rig.data.bones
group_names = [g.name for g in src.vertex_groups]


def chain(name):
    out = {name}
    for child in bones[name].children_recursive:
        out.add(child.name)
    return out


# ========================================================
# CUTTING (one bmesh, segment id per face)
# ========================================================

me = src.data
corner = me.corner_normals
vert_normal = [Vector() for _ in me.vertices]
for loop, n in zip(me.loops, corner):
    vert_normal[loop.vertex_index] += Vector(n.vector)

bm = bmesh.new()
bm.from_mesh(me)
deform = bm.verts.layers.deform.verify()
nrm = bm.verts.layers.float_vector.new('nrm')
for v in bm.verts:
    v[nrm] = vert_normal[v.index].normalized()
seg = bm.faces.layers.int.new('seg')


def dominant(face):
    totals = {}
    for v in face.verts:
        for gi, w in v[deform].items():
            totals[gi] = totals.get(gi, 0.0) + w
    if not totals:
        return None
    return group_names[max(totals, key=totals.get)]


def side(co, p, n):
    return (co - p).dot(n)


report = []
for index, (name, bone_name, child_name, fraction, radius) in enumerate(CUTS, start=1):
    head = bones[bone_name].head_local
    end = bones[child_name].head_local
    p = head.lerp(end, fraction)
    n = (end - head).normalized()
    limb = chain(bone_name)

    # slice only the limb's cross-section, not everything the infinite plane crosses
    near = [f for f in bm.faces if f[seg] == 0 and any((v.co - p).length < radius for v in f.verts)]
    geom = near + list({e for f in near for e in f.edges}) + list({v for f in near for v in f.verts})
    bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-6, plane_co=p, plane_no=n)

    # the piece: faces of the limb past the plane (faces of bones further down always go with it)
    for f in bm.faces:
        if f[seg] != 0:
            continue
        bone = dominant(f)
        if bone not in limb:
            continue
        if bone != bone_name or side(f.calc_center_median(), p, n) > 0:
            f[seg] = index

    # open both sides along the cut
    border = [e for e in bm.edges if len(e.link_faces) == 2 and e.link_faces[0][seg] != e.link_faces[1][seg]
              and index in (e.link_faces[0][seg], e.link_faces[1][seg])]
    off_plane = sum(1 for e in border if any(abs(side(v.co, p, n)) > ON_PLANE for v in e.verts))
    bmesh.ops.split_edges(bm, edges=border)

    # flesh caps on both rims (boundary edges lying on the plane)
    rims = [e for e in bm.edges if e.is_boundary and all(abs(side(v.co, p, n)) <= ON_PLANE for v in e.verts)
            and (e.verts[0].co - p).length < radius * 1.5]
    caps = bmesh.ops.holes_fill(bm, edges=rims, sides=0)['faces']
    for cap in caps:
        neighbor = next((lf for e in cap.edges for lf in e.link_faces if lf is not cap), None)
        cap[seg] = neighbor[seg] if neighbor else 0
        cap.material_index = 1
        cap.smooth = False
    report.append(f'{name}: border {len(border)} edges, {off_plane} off the plane, {len(caps)} caps')

    # cap UVs: planar around the cut, centered (the gore texture has the bone in the middle)
    uv = bm.loops.layers.uv.active
    axis_u = n.orthogonal().normalized()
    axis_v = n.cross(axis_u)
    for cap in caps:
        center = cap.calc_center_median()
        size = max((v.co - center).length for v in cap.verts) or 1.0
        for loop in cap.loops:
            d = loop.vert.co - center
            loop[uv].uv = (0.5 + d.dot(axis_u) / size * 0.45, 0.5 + d.dot(axis_v) / size * 0.45)

caps_all = [f for f in bm.faces if f.material_index == 1]
bmesh.ops.triangulate(bm, faces=caps_all)

# ========================================================
# MATERIALS
# ========================================================


def image(file, non_color):
    img = bpy.data.images.load(os.path.join(TEX, file), check_existing=True)
    img.colorspace_settings.name = 'Non-Color' if non_color else 'sRGB'
    return img


def material(name, color_file, normal_file=None):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    nt = mat.node_tree
    bsdf = nt.nodes.get('Principled BSDF')
    tex = nt.nodes.new('ShaderNodeTexImage')
    tex.image = image(color_file, False)
    nt.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 0.6
    if normal_file:
        ntex = nt.nodes.new('ShaderNodeTexImage')
        ntex.image = image(normal_file, True)
        nmap = nt.nodes.new('ShaderNodeNormalMap')
        nt.links.new(ntex.outputs['Color'], nmap.inputs['Color'])
        nt.links.new(nmap.outputs['Normal'], bsdf.inputs['Normal'])
    return mat


skin = material('Hollow', 'zombie1Color.png', 'zombie1Normal.png')
gore = material('Hollow_Gore', 'Hollow_Gore.png')

# ========================================================
# ONE OBJECT PER SEGMENT
# ========================================================

objects = []
for index, name in enumerate(SEGMENTS):
    part = bm.copy()
    part_seg = part.faces.layers.int['seg']
    bmesh.ops.delete(part, geom=[f for f in part.faces if f[part_seg] != index], context='FACES')
    bmesh.ops.delete(part, geom=[v for v in part.verts if not v.link_faces], context='VERTS')
    part_nrm = part.verts.layers.float_vector['nrm']
    loop_normals = []
    part.faces.index_update()
    part.normal_update()
    faces_sorted = sorted(part.faces, key=lambda f: f.index)
    for f in faces_sorted:
        for loop in f.loops:
            if f.material_index == 1:
                loop_normals.append(f.normal.copy())
            else:
                stored = Vector(loop.vert[part_nrm])
                loop_normals.append(stored if stored.length > 0.5 else loop.vert.normal.copy())
    mesh = bpy.data.meshes.new(f'Hollow_{name}')
    part.to_mesh(mesh)
    part.free()
    mesh.normals_split_custom_set(loop_normals)
    if 'nrm' in mesh.attributes:
        mesh.attributes.remove(mesh.attributes['nrm'])
    if 'seg' in mesh.attributes:
        mesh.attributes.remove(mesh.attributes['seg'])
    mesh.materials.append(skin)
    mesh.materials.append(gore)
    obj = bpy.data.objects.new(f'Hollow_{name}', mesh)
    scene.collection.objects.link(obj)
    for g in group_names:
        obj.vertex_groups.new(name=g)
    obj.parent = rig
    obj.modifiers.new('Armature', 'ARMATURE').object = rig
    objects.append(obj)
    print(f'segment {name}: {len(mesh.vertices)} verts, {len(mesh.polygons)} faces')

bm.free()
bpy.data.objects.remove(src)

coll = bpy.data.collections.new('Hollow')
scene.collection.children.link(coll)
for o in [rig] + objects:
    for c in o.users_collection:
        c.objects.unlink(o)
    coll.objects.link(o)

scene.render.fps = 30
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_mainfile()

# ========================================================
# EXPORT (same settings as the viewmodel)
# ========================================================

for o in bpy.context.view_layer.objects:
    o.select_set(o in objects or o == rig)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX,
    use_selection=True,
    object_types={'ARMATURE', 'MESH'},
    apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y',
    mesh_smooth_type='FACE',
    use_custom_props=False,
    add_leaf_bones=False,
    use_armature_deform_only=False,
    bake_anim=False,
    path_mode='STRIP',
)
for line in report:
    print('CUT', line)
print('saved', OUT_BLEND, OUT_FBX)
