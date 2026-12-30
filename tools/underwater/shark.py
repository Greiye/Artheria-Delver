# Mesh2Motion's shark brought down to under 1,000 triangles, texture and bones kept.
# Run: python3 tools/underwater/shark.py model.glb low.glb   then: node merge_clips.mjs low.glb shark.glb name=clip.glb ...
import bpy,sys
from os.path import abspath
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.gltf(filepath=abspath(sys.argv[1]))
for o in [o for o in bpy.data.objects if o.type=='MESH' and any(m.type=='ARMATURE' for m in o.modifiers)]:
    n=sum(len(p.vertices)-2 for p in o.data.polygons);bpy.context.view_layer.objects.active=o
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.remove_doubles(threshold=.0005);bpy.ops.object.mode_set(mode='OBJECT')
    m=o.modifiers.new('d','DECIMATE');m.ratio=970/6576;m.use_symmetry=True
    bpy.ops.object.modifier_move_to_index(modifier='d',index=0);bpy.ops.object.modifier_apply(modifier='d')
    print(o.name,n,'TRIANGLES',sum(len(p.vertices)-2 for p in o.data.polygons))
for i in bpy.data.images:
    if i.size[0]>512:i.scale(512,512)
for o in list(bpy.data.objects):
    if 'Icosphere' in o.name:bpy.data.objects.remove(o)
bpy.ops.export_scene.gltf(filepath=abspath(sys.argv[2]),export_animations=False)
