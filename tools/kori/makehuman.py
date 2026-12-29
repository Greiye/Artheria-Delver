import sys,os,json,gzip;sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from scene import *
D=os.path.join(os.environ['MPFB'],'src/mpfb/data/')   # a clone of github.com/makehumancommunity/mpfb2
def mh(targets=()):
    v=[];f=[];g='';jt={};tf=[]
    for l in open(D+'3dobjs/base.obj'):
        if l.startswith('v '):v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('g '):g=l.split()[1]
        elif l.startswith('f ') and g.startswith('joint'):jt.setdefault(g,set()).update(int(x.split('/')[0])-1 for x in l.split()[1:])
        elif l.startswith('f ') and g in('body','helper-tights'):(f if g=='body' else tf).append([int(x.split('/')[0])-1 for x in l.split()[1:]])
    v=np.array(v)
    for t,k in targets:
        for l in gzip.open(D+'targets/'+t,'rt'):
            if l[0] in '#\n':continue
            a=l.split();v[int(a[0])]+=k*np.array([float(x) for x in a[1:4]])
    v=np.c_[v[:,0],-v[:,2],v[:,1]]*.1
    n=max(max(q) for q in f)+1;nb=len(f);f=f+tf;N=len(v)
    R=json.load(open(D+'rigs/standard/rig.mixamo.json'))['bones'];Wt=json.load(open(D+'rigs/standard/weights.mixamo.json'))['weights']
    def p(s):
        if s['strategy']=='CUBE':return Vector(v[sorted(jt[s['cube_name']])].mean(0))
        return Vector(v[s['vertex_indices']].mean(0)) if s.get('vertex_indices') else Vector(v[s['vertex_index']]) if 'vertex_index' in s else Vector(s['default_position'])
    ad=bpy.data.armatures.new('mh');arm=bpy.data.objects.new('mh',ad);s=bpy.context.scene;s.collection.objects.link(arm);bpy.context.view_layer.objects.active=arm;bpy.ops.object.mode_set(mode='EDIT')
    for k,b in R.items():
        e=ad.edit_bones.new(k);e.head=p(b['head']);e.tail=p(b['tail']);e.roll=b['roll']
    for k,b in R.items():
        if b['parent']:ad.edit_bones[k].parent=ad.edit_bones[b['parent']]
    bpy.ops.object.mode_set(mode='OBJECT')
    me=bpy.data.meshes.new('b');me.from_pydata(v.tolist(),[],f);o=bpy.data.objects.new('body',me);s.collection.objects.link(o)
    for k in Wt:
        vg=o.vertex_groups.new(name=k)
        for i,w in Wt[k]:
            if i<N:vg.add([i],w,'REPLACE')
    o.parent=arm;m=o.modifiers.new('a','ARMATURE');m.object=arm
    for q in me.polygons:q.use_smooth=True
    mt=bpy.data.materials.new('m');mt.use_nodes=True;bs=next(x for x in mt.node_tree.nodes if x.type=='BSDF_PRINCIPLED');bs.inputs['Base Color'].default_value=(.42,.45,.5,1);bs.inputs['Roughness'].default_value=.7;me.materials.append(mt)
    m2=mt.copy();me.materials.append(m2);next(x for x in m2.node_tree.nodes if x.type=='BSDF_PRINCIPLED').inputs['Base Color'].default_value=(.09,.13,.2,1)
    bs.inputs['Base Color'].default_value=(.6,.42,.33,1)
    ex={o.vertex_groups[k].index for k in Wt if any(t in k for t in('Hand','Head','Neck','Foot','Toe'))};fw=[0]*len(me.vertices)
    for q in me.vertices:fw[q.index]=sum(x.weight for x in q.groups if x.group in ex)
    W=np.array([len([x for x in q.groups if x.weight>.01]) for q in me.vertices][:n]);print('influences',np.bincount(W))
    import bmesh;bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table();kill=[]
    for q in bm.faces:
        if q.index>=nb:q.material_index=1
        elif np.mean([fw[x.index] for x in q.verts])<.02:kill.append(q)
    bmesh.ops.delete(bm,geom=kill,context='FACES');bm.to_mesh(me)
    print('MH verts',n,'tris',sum(len(q)-2 for q in f),'bones',len(R))
    return arm,o
