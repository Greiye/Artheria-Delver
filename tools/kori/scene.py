import bpy,sys,math,numpy as np
from mathutils import Matrix,Vector,Quaternion
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.samples=12;s.cycles.use_denoising=False;s.cycles.device='CPU'
    w=bpy.data.worlds.new('w');s.world=w;w.use_nodes=True;w.node_tree.nodes['Background'].inputs[0].default_value=(.55,.6,.68,1);w.node_tree.nodes['Background'].inputs[1].default_value=.7
    l=bpy.data.lights.new('s','SUN');l.energy=3;o=bpy.data.objects.new('s',l);o.rotation_euler=(.9,.2,.5);s.collection.objects.link(o)
    c=bpy.data.cameras.new('c');o=bpy.data.objects.new('c',c);s.collection.objects.link(o);s.camera=o;c.type='ORTHO'
def load(p):
    bpy.ops.import_scene.gltf(filepath=p)
    arm=next(o for o in bpy.data.objects if o.type=='ARMATURE')
    ms=[o for o in bpy.data.objects if o.type=='MESH' and any(m.type=='ARMATURE' for m in o.modifiers)]
    for o in bpy.data.objects:
        if o.type=='MESH' and 'Icosphere' in o.name:o.hide_render=True
    return arm,[o for o in bpy.data.objects if o.type=='MESH' and not o.hide_render]
def rest(arm):
    if arm.animation_data: arm.animation_data.action=None
    for t in (arm.animation_data.nla_tracks if arm.animation_data else []): t.mute=True
    for b in arm.pose.bones:b.matrix_basis.identity()
    bpy.context.view_layer.update()
def B(arm,n): return next(b for b in arm.pose.bones if b.name.split(':')[-1]==n)
def rot(arm,n,axis,deg):  # rotate about world axis through the joint
    b=B(arm,n);M=arm.matrix_world;w=M@b.matrix;p=w.translation.copy()
    w=Matrix.Translation(p)@Matrix.Rotation(math.radians(deg),4,Vector(axis))@Matrix.Translation(-p)@w
    b.matrix=M.inverted()@w;bpy.context.view_layer.update()
def pos(arm,n): return (arm.matrix_world@B(arm,n).matrix).translation.copy()
