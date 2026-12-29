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
def fit(arm,o,JO):    # moves the MakeHuman body and its bones onto the joints of another skeleton, JO: joint -> rest place
    MJ={b.name.split(':')[-1]:(arm.matrix_world@b.head_local).copy() for b in arm.data.bones}
    zmin=min(v.co.z for v in o.data.vertices)
    S0=(JO['Head'].z-JO['Hips'].z)/(MJ['Head'].z-MJ['Hips'].z);print('body scale',S0)
    for k in ('Hips','Spine2','Neck','Head','LeftShoulder','LeftArm','LeftForeArm','LeftHand','LeftUpLeg','LeftLeg','LeftFoot','LeftToeBase'):
        print(k,'moves',[round(x*100,1) for x in (JO[k]-JO['Hips']-(MJ[k]-MJ['Hips'])*S0)],'cm')
    nxt={}
    for d in('Left','Right'):nxt.update({d+'Arm':d+'ForeArm',d+'ForeArm':d+'Hand',d+'UpLeg':d+'Leg',d+'Leg':d+'Foot'})
    FM={}
    def fitm(k):
        if k in FM:return FM[k]
        b=arm.data.bones['mixamorig:'+k];q=k
        if k in nxt:
            a=(MJ[nxt[k]]-MJ[k]);n=(JO[nxt[k]]-JO[k]);R=a.rotation_difference(n).to_matrix().to_4x4();d=a.normalized();st=n.length/(a.length*S0)
            St=Matrix.Identity(4)
            for i in range(3):
                for j in range(3):St[i][j]+=(st-1)*d[i]*d[j]
            M_=Matrix.Translation(JO[k])@R@St@Matrix.Scale(S0,4)@Matrix.Translation(-MJ[k])
        elif k.endswith('Hand'):
            f=k.replace('Hand','ForeArm');a=MJ[k]-MJ[f];n=JO[k]-JO[f];M_=Matrix.Translation(JO[k])@a.rotation_difference(n).to_matrix().to_4x4()@Matrix.Scale(S0,4)@Matrix.Translation(-MJ[k])
        elif 'Hand' in k:M_=fitm(b.parent.name.split(':')[-1]).copy()
        elif k.endswith('ToeBase'):M_=fitm(k.replace('ToeBase','Foot')).copy()
        elif k.endswith('Foot'):
            M_=Matrix.Translation(Vector((JO[k].x,JO[k].y,0))-Vector((MJ[k].x*S0,MJ[k].y*S0,zmin*S0)))@Matrix.Scale(S0,4)
        else:M_=Matrix.Translation(JO[k])@Matrix.Scale(S0,4)@Matrix.Translation(-MJ[k])
        FM[k]=M_;return M_
    vgn={g.index:g.name.split(':')[-1] for g in o.vertex_groups}
    nc=[]
    for v in o.data.vertices:
        t=sum(g.weight for g in v.groups) or 1;p=Vector((0,0,0))
        if not v.groups:p=fitm('Hips')@v.co
        for g in v.groups:p+=(fitm(vgn[g.group])@v.co)*(g.weight/t)
        nc.append(p)
    for v,p in zip(o.data.vertices,nc):v.co=p
    o.data.update()
    bpy.context.view_layer.objects.active=arm;bpy.ops.object.mode_set(mode='EDIT')
    FE={}
    for e in arm.data.edit_bones:
        k=e.name.split(':')[-1];M_=fitm(k);h_,t_=M_@e.head,M_@e.tail
        if k in JO:h_=JO[k].copy()
        FE[e.name]=(h_,t_)
    for e in arm.data.edit_bones:e.use_connect=False
    for e in arm.data.edit_bones:e.head,e.tail=FE[e.name]
    # relaxed fingers: a light curl in the rest shape
    bpy.ops.object.mode_set(mode='POSE');bpy.context.view_layer.update()
    for d,sg in(('Left',1),('Right',-1)):
        wrp,mid,ix,pk=(pos(arm,d+n) for n in('Hand','HandMiddle1','HandIndex1','HandPinky1'))
        ax=(ix-pk).normalized();palm=(mid-wrp).normalized().cross(ax)*1
        inn=Vector((-sg,0,-.3));s_=1 if (Matrix.Rotation(.5,3,ax)@(mid-wrp)-(mid-wrp)).dot(inn)>0 else -1
        for f_,am in(('Index',16),('Middle',20),('Ring',23),('Pinky',26)):
            for i,kk in((1,.8),(2,1.2),(3,.9)):rot(arm,f'{d}Hand{f_}{i}',ax,s_*am*kk)
        rot(arm,d+'HandThumb2',ax,s_*10)
    dg=bpy.context.evaluated_depsgraph_get();ev=o.evaluated_get(dg).data;nc=[v.co.copy() for v in ev.vertices]
    for v,p in zip(o.data.vertices,nc):v.co=p
    o.data.update();bpy.ops.pose.armature_apply();bpy.ops.object.mode_set(mode='OBJECT');bpy.context.view_layer.update()
