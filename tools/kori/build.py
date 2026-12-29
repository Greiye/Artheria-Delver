# Builds KORI in Blender: a MakeHuman body fitted to the skeleton already in kori.glb, a lab coat grown from MakeHuman's own
# suit as one joined piece, and the head and strip hair of VRoid's CC0 hair sample. Adds finger, coat, hair and chest bones.
# Run: MPFB=<mpfb2 clone> python3 tools/kori/build.py demo/models/kori.glb HairSample_Male.vrm kori.blend   (then write.py)
import sys,os;sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from makehuman import *
import bmesh,json,shutil
KORI,VRM,BLEND=(os.path.abspath(a) for a in sys.argv[1:4])
if VRM.endswith('.vrm'):shutil.copy(VRM,VRM[:-4]+'.glb');VRM=VRM[:-4]+'.glb'
from mathutils.bvhtree import BVHTree
def mat(name,col,rough=.7):
    m=bpy.data.materials.new(name);m.use_nodes=True;b=next(x for x in m.node_tree.nodes if x.type=='BSDF_PRINCIPLED');b.inputs['Base Color'].default_value=(*col,1);b.inputs['Roughness'].default_value=rough;return m
reset()
D_='macrodetails/';F_='universal-female-young-averagemuscle-';I_=D_+'proportions/female-young-averagemuscle-'
arm,o=mh([(D_+'caucasian-female-young.target.gz',1),(D_+F_+'averageweight.target.gz',.45),(D_+F_+'minweight.target.gz',.55),(I_+'averageweight-idealproportions.target.gz',.45),(I_+'minweight-idealproportions.target.gz',.55)])
arm.name='KORI';bpy.context.view_layer.update()
from glb import load as gl,acc,styled,restyle
gj,gd=gl(KORI);U=.62
_ib=acc(gj,gd,gj['skins'][0]['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1)
JO={gj['nodes'][n]['name'].split(':')[-1]:np.linalg.inv(_ib[k].astype(float))[:3,3]*U for k,n in enumerate(gj['skins'][0]['joints'])}
JO={k:Vector((p[0],-p[2],p[1])) for k,p in JO.items()}
if not styled(gj):JO={k:Vector(p) for k,p in restyle(JO,2)[0].items()}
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
hip,neck,head=pos(arm,'Hips'),pos(arm,'Neck'),pos(arm,'Head');wr=pos(arm,'LeftHand');kn=pos(arm,'LeftLeg');an=pos(arm,'LeftFoot')
print('hip',hip,'neck',neck,'head',head,'knee',kn)
M={'skin':mat('Skin',(.86,.72,.66)),'shirt':mat('Shirt',(.22,.24,.28)),'pants':mat('Pants',(.035,.037,.045)),'boot':mat('Boot',(.02,.02,.022),.45),'coat':mat('Coat',(.80,.80,.78),.8)}
me=o.data
gi={g.index:g.name.split(':')[-1] for g in o.vertex_groups}
# ---- coat source: copy of the tights before edits
coat=o.copy();coat.data=me.copy();coat.name='Coat';bpy.context.scene.collection.objects.link(coat)
def setm(ob,ms):
    ix=[p.material_index for p in ob.data.polygons];ob.data.materials.clear()
    for m in ms:ob.data.materials.append(m)
    ob.data.polygons.foreach_set('material_index',ix)
# body: tights -> shirt / pants, feet -> boots, no head
bm=bmesh.new();bm.from_mesh(me);dl=bm.verts.layers.deform.active;kill=[];nn={g.name.split(':')[-1]:g.index for g in o.vertex_groups}
isT=[f.material_index==1 for f in bm.faces]
for f,t in zip(list(bm.faces),isT):
    c=f.calc_center_median();aw=sum(v[dl].get(nn[d+k],0) for v in f.verts for d in('Left','Right') for k in('Arm','ForeArm'))/len(f.verts)
    if aw>.3 and (c-JO['LeftHand']).length>.09 and (c-JO['RightHand']).length>.09:kill.append(f);continue
    hw=sum(v[dl].get(nn['Head'],0) for v in f.verts)/len(f.verts)
    if (hw>.5 or (c.z>JO['Neck'].z+.045 and c.y<JO['Head'].y-.052) or (c.z>JO['Neck'].z+.02 and c.z>JO['Head'].z+.02)) and not t:kill.append(f);continue
    if t:f.material_index=1 if c.z>hip.z+.03 else 2
    else:f.material_index=0
    if c.z<an.z+.09:f.material_index=3
bmesh.ops.delete(bm,geom=kill,context='FACES')
# boots: push out a little
for v in bm.verts:
    if v.link_faces and v.co.z<an.z+.10:v.co+=v.normal*.007
bm.to_mesh(me);setm(o,[M['skin'],M['shirt'],M['pants'],M['boot']])
# trousers and shirt sit a little inside the coat
bm=bmesh.new();bm.from_mesh(me);bm.normal_update()
for v in bm.verts:
    if v.link_faces and v.link_faces[0].material_index in(1,2) and JO['Neck'].z-.12>v.co.z and abs(v.co.x)<.25:
        k_=max(0,min(1,(v.co.z-(JO['LeftLeg'].z+.12))/.2));v.co-=v.normal*.014*k_
bm.to_mesh(me);bm.free()
# ---- coat: tights torso + sleeves pushed out, opened in front, tails extruded from its own hem
Zc=hip.z+.06;Zk=kn.z-.06;OPEN=.045
bm=bmesh.new();bm.from_mesh(coat.data);dl=bm.verts.layers.deform.active
bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.material_index!=1],context='FACES')
bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
def cut(co,no):
    bmesh.ops.bisect_plane(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:],plane_co=co,plane_no=no,clear_inner=True)
cut((0,0,Zc),(0,0,1));cut((0,0,neck.z+.03),(0,0,-1))
bmesh.ops.bisect_plane(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:],plane_co=(OPEN,0,0),plane_no=(1,0,0));bmesh.ops.bisect_plane(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:],plane_co=(-OPEN,0,0),plane_no=(1,0,0))
cy=hip.y
bmesh.ops.delete(bm,geom=[f for f in bm.faces if abs(f.calc_center_median().x)<OPEN and f.calc_center_median().y<cy-.02 and f.calc_center_median().z<neck.z+.02],context='FACES')
bmesh.ops.smooth_vert(bm,verts=[v for v in bm.verts if not v.is_boundary],factor=.5,use_axis_x=True,use_axis_y=True,use_axis_z=True)
bm.normal_update()
def wsum(v,ks):return sum(v[dl].get(nn[k],0) for k in ks)
for v in bm.verts:
    a=wsum(v,('LeftArm','RightArm','LeftForeArm','RightForeArm','LeftHand','RightHand'));lo=max(0,min(1,(neck.z-.1-v.co.z)/.3))
    # fitted: close at the waist, slim sleeves (the arm under them is left out, so they can sit inside its shape), room at the cuff
    fa=wsum(v,('LeftForeArm','RightForeArm','LeftHand','RightHand'));v.co+=v.normal*((.009-.006*math.exp(-((v.co.z-JO['Spine1'].z)/.09)**2))*(1-a)+a*(-.009+.011*fa))
# straighten the waist: a lab coat hangs from the chest
hem=[e for e in bm.edges if e.is_boundary and all(abs(v.co.z-Zc)<.03 for v in e.verts) and all(abs(v.co.x)<.3 for v in e.verts)]
NCH=10;NB=4;ang=lambda p:math.atan2(p.x,-(p.y-cy))   # 0 front, +-pi back
A0=.28;CA=[A0+(2*math.pi-2*A0)*i/(NCH-1) for i in range(NCH)]
th=lambda p:(ang(p)%(2*math.pi))
hv={v for e in hem for v in e.verts};R0={v:Vector((v.co.x,v.co.y-cy)) for v in hv}
print('hem verts',len(hv),'edges',len(hem))
body=[v.co.copy() for v in o.data.vertices if Zc-.26<v.co.z<Zc and abs(v.co.x)<.24]
def need(t):
    d=[math.hypot(p.x,p.y-cy) for p in body if abs((th(p)-t+math.pi)%(2*math.pi)-math.pi)<.16];return max(d)+.013 if d else 0
ex={v:max(0,need(th(v.co))-R0[v].length) for v in hv};EX=lambda k:min(1,k*3)
ROW=14;tail=[] # (vert,row,theta)
prev={v:v for v in hv};L=Zc-Zk
for r in range(1,ROW+1):
    k=r/ROW;cur={}
    for v in hv:
        q=R0[v];n=q.normalized();f=1+.0*k;p=q*(1+.03*k)+n*(.012*k+ex[v]*EX(k))
        p=p+n*.004*math.sin(th(v.co)*9)*k
        w=bm.verts.new((p.x,p.y+cy,Zc-L*k));cur[v]=w;tail.append((w,k,th(v.co)))
    for e in hem:
        a,b=e.verts;f=e.link_faces[0]
        ls=[l for l in f.loops if l.edge==e][0]
        a,b=ls.vert,ls.link_loop_next.vert   # the upper face runs a->b, so the lower one runs b->a
        bm.faces.new((prev[a],prev[b],cur[b],cur[a]))
    prev=cur
bm.verts.index_update();ti=[(w.index,k,t) for w,k,t in tail];bm.faces.ensure_lookup_table()
bm.normal_update();tf_=[f for f in bm.faces if f.calc_center_median().z<Zc-1e-4];out_=sum((f.normal.x*f.calc_center_median().x+f.normal.y*(f.calc_center_median().y-cy))>0 for f in tf_)/len(tf_);print('avg out',out_)
if out_<.5:bmesh.ops.reverse_faces(bm,faces=tf_)
bm.normal_update();bm.to_mesh(coat.data);setm(coat,[M['coat']])
for p in coat.data.polygons:p.use_smooth=True;p.material_index=0
# collar: stand strip along the neck edge comes from thickness below
# ---- bones
bpy.context.view_layer.objects.active=arm;bpy.ops.object.mode_set(mode='EDIT');eb=arm.data.edit_bones
rad=lambda t:min((abs((th(v.co)-t+math.pi)%(2*math.pi)-math.pi),R0[v].length) for v in hv0)[1]
class S:pass
hv0=[type('X',(),{'co':Vector((q.x,q.y+cy,0))})() for q in R0.values()];R0b={id(h):q for h,q in zip(hv0,R0.values())}
rad=lambda t:min((abs((th(h.co)-t+math.pi)%(2*math.pi)-math.pi),R0b[id(h)].length) for h in hv0)[1]
pt=lambda t,k:Vector((math.sin(t)*(rad(t)*(1+.03*k)+.012+.012*k),cy-math.cos(t)*(rad(t)*(1+.03*k)+.012+.012*k),Zc-L*k))
for i,t in enumerate(CA):
    pr=eb['mixamorig:Hips']
    for k in range(NB):
        e=eb.new(f'Coat_{i}_{k}');e.head=pt(t,k/NB);e.tail=pt(t,(k+1)/NB);e.parent=pr;pr=e
o.data.update();zs=[(v.co.y,v) for v in o.data.vertices if hip.z+.22<v.co.z<neck.z-.1 and .04<v.co.x<.14]
ap=min(zs,key=lambda q:q[0])[1].co.copy();print('chest apex',ap)
for sd,sg in(('Left',1),('Right',-1)):
    e=eb.new(sd+'Chest');e.head=Vector((sg*ap.x,ap.y+.075,ap.z+.02));e.tail=Vector((sg*ap.x,ap.y,ap.z));e.parent=eb['mixamorig:Spine2']
# ---- head and hair from the CC0 VRoid sample
bpy.ops.object.mode_set(mode='OBJECT')
before=set(bpy.data.objects);bpy.ops.import_scene.gltf(filepath=VRM);new=[x for x in bpy.data.objects if x not in before]
va=next(x for x in new if x.type=='ARMATURE');bpy.context.view_layer.update()
vh=(va.matrix_world@next(b for b in va.pose.bones if b.name.endswith('_Head')).matrix).translation.copy()
SC=1.0;HD=head+Vector((0,.004,.012))
X=Matrix.Translation(HD)@Matrix.Scale(SC,4)@Matrix.Rotation(math.pi,4,'Z')@Matrix.Translation(-vh)
dg=bpy.context.evaluated_depsgraph_get();out={}
for n in('Face','Hair001'):
    s=next(x for x in new if x.type=='MESH' and x.name.startswith(n));m=bpy.data.meshes.new_from_object(s.evaluated_get(dg));m.transform(X@s.matrix_world)
    q=bpy.data.objects.new({'Face':'Face','Hair001':'Hair'}[n],m);bpy.context.scene.collection.objects.link(q);q.vertex_groups.clear();out[{'Face':'Face','Hair001':'Hair'}[n]]=q
for x in new:bpy.data.objects.remove(x)
f=out['Face'];f.name='Face';out['Hair'].name='Hair';f.vertex_groups.new(name='mixamorig:Head').add(range(len(f.data.vertices)),1,'REPLACE')
if f.data.shape_keys:f.shape_key_clear()
h=out['Hair']
for m in h.data.materials:
    for nd in m.node_tree.nodes:
        if nd.type=='TEX_IMAGE' and nd.image:
            im=nd.image;a=np.array(im.pixels[:]).reshape(-1,4);l=a[:,:3]@np.array([.3,.6,.1]);lo,hi=np.percentile(l,2),np.percentile(l,99.5);l=np.clip((l-lo)/(hi-lo),0,1)
            a[:,:3]=(.56+.40*l)[:,None]*np.array([.97,.99,1.03]);a=np.clip(a,0,1);im.pixels=a.ravel().tolist();im.pack()
# strands = connected strips; each follows one of the spring chains, more towards its tip
co=np.array([v.co for v in h.data.vertices]);par=list(range(len(co)))
_,inv=np.unique(np.round(co,5),axis=0,return_inverse=True);inv=inv.ravel();par=list(range(inv.max()+1))
def fd(x):
    while par[x]!=x:par[x]=par[par[x]];x=par[x]
    return x
for e in h.data.edges:par[fd(inv[e.vertices[0]])]=fd(inv[e.vertices[1]])
lab=np.array([fd(x) for x in inv]);C=HD+Vector((0,0,.10));strands=[np.where(lab==u)[0] for u in np.unique(lab)]
top=co[:,2].max();print('strands',len(strands),'hair z',co[:,2].min(),top)
info=[]
for s in strands:
    p=co[s];root=p[np.argmax(p[:,2]-.3*np.hypot(p[:,0]-C.x,p[:,1]-C.y))];d=np.linalg.norm(p-root,axis=1);tip=p[np.argmax(d)];info.append((s,root,tip,d/d.max(),d.max()))
HN=14;th2=lambda p:math.atan2(p[0]-C.x,-(p[1]-C.y))%(2*math.pi)
groups={}
for q in info:
    if q[4]<.04:g='stay'
    elif q[2][2]>top-.03 and q[1][2]>top-.07 and q[4]<.12:g='ahoge'
    else:g=int(round(th2(q[2])/(2*math.pi)*HN))%HN
    groups.setdefault(g,[]).append(q)
print({k:len(v) for k,v in groups.items()})
bpy.context.view_layer.objects.active=arm;bpy.ops.object.mode_set(mode='EDIT');eb=arm.data.edit_bones;chains=[]
for g,qs in groups.items():
    if g=='stay':continue
    r=np.mean([q[1] for q in qs],0);t=np.mean([q[2] for q in qs],0);mid=np.concatenate([co[q[0]][(q[3]>.35)&(q[3]<.55)] for q in qs]);mid=mid.mean(0) if len(mid) else (r+t)/2
    mid2=np.concatenate([co[q[0]][(q[3]>.65)&(q[3]<.85)] for q in qs]);mid2=mid2.mean(0) if len(mid2) else (mid+t)/2
    P=[mid if g!='ahoge' else r,mid2 if g!='ahoge' else mid,t];b0=eb.new(f'Hair_{g}_0');b0.head=P[0];b0.tail=P[1];b0.parent=eb['mixamorig:Head'];b1=eb.new(f'Hair_{g}_1');b1.head=P[1];b1.tail=P[2];b1.parent=b0;chains.append(g)
bpy.ops.object.mode_set(mode='OBJECT')
vg={n:h.vertex_groups.new(name=n) for n in ['mixamorig:Head']+[f'Hair_{g}_{k}' for g in chains for k in(0,1)]}
ss=lambda a,b,x:(lambda t:t*t*(3-2*t))(np.clip((x-a)/(b-a),0,1))
for g,qs in groups.items():
    for s,r,t,d,l in qs:
        for i,x in zip(s,d):
            i=int(i)
            if g=='stay':vg['mixamorig:Head'].add([i],1,'REPLACE');continue
            a=float(ss(.25,.6,x)) if g!='ahoge' else float(ss(0,.3,x));b=float(ss(.55,.95,x))
            for n,w in(('mixamorig:Head',1-a),(f'Hair_{g}_0',a*(1-b)),(f'Hair_{g}_1',a*b)):
                if w>.005:vg[n].add([i],w,'REPLACE')
for q in(f,h):
    q.parent=arm;m=q.modifiers.new('a','ARMATURE');m.object=arm
for ob,am in((o,.55),(coat,.35)):
    sg={sd:ob.vertex_groups.new(name=sd+'Chest') for sd in('Left','Right')}
    for v in ob.data.vertices:
        sd='Left' if v.co.x>0 else 'Right';d=(Vector((abs(v.co.x),v.co.y,v.co.z))-Vector((ap.x,ap.y+.02,ap.z))).length
        if v.co.y<0 and d<.095:
            w=am*float(1-(3*(d/.095)**2-2*(d/.095)**3))
            for g in v.groups:g.weight*=1-w
            sg[sd].add([v.index],w,'REPLACE')
# coat tail weights
cg={n:coat.vertex_groups.new(name=n) for n in [f'Coat_{i}_{k}' for i in range(NCH) for k in range(NB)]}
hipg=coat.vertex_groups['mixamorig:Hips']
for vi,k,t in ti:
    x=(t-CA[0])/(CA[-1]-CA[0])*(NCH-1);x=max(0,min(NCH-1,x));i=min(int(x),NCH-2);fx=x-i
    y=max(0,k*NB-.5);j=min(int(y),NB-1);fy=y-j;j2=min(j+1,NB-1);hp=max(0,1-k*NB*1.2)
    for ii,wi in((i,1-fx),(i+1,fx)):
        for jj,wj in((j,1-fy),(j2,fy)):
            w=wi*wj*(1-hp)
            if w>.004:cg[f'Coat_{ii}_{jj}'].add([vi],w,'ADD')
    if hp>0:hipg.add([vi],hp,'ADD')
sm=coat.modifiers.new('sol','SOLIDIFY');sm.thickness=.006;sm.offset=1
with bpy.context.temp_override(object=coat,active_object=coat):
    bpy.ops.object.modifier_move_to_index(modifier='sol',index=0);bpy.ops.object.modifier_apply(modifier='sol')
bpy.context.view_layer.update();armg={coat.vertex_groups['mixamorig:'+d+n].index for d in('Left','Right') for n in('Arm','ForeArm','Hand')}
onarm=[sum(g.weight for g in v.groups if g.group in armg)>.3 for v in coat.data.vertices]   # pockets go on the coat, not on a sleeve in front of it
tr_=BVHTree.FromPolygons([v.co for v in coat.data.vertices],[tuple(q.vertices) for q in coat.data.polygons if not any(onarm[x] for x in q.vertices)])
cw=[{g.group:g.weight for g in v.groups} for v in coat.data.vertices]
from mathutils.kdtree import KDTree
kd=KDTree(len(coat.data.vertices))
for v in coat.data.vertices:
    if not onarm[v.index]:kd.insert(v.co,v.index)
kd.balance()
def patch(name,poly,n,m,up=.004):
    # poly: four corners (x,z), bilinear grid pressed on the front of the coat
    vs=[];fs=[]
    for i in range(n+1):
        for j in range(n+1):
            u,w=i/n,j/n;x=(1-u)*((1-w)*poly[0][0]+w*poly[3][0])+u*((1-w)*poly[1][0]+w*poly[2][0]);z=(1-u)*((1-w)*poly[0][1]+w*poly[3][1])+u*((1-w)*poly[1][1]+w*poly[2][1])
            r=tr_.ray_cast(Vector((x,-1,z)),Vector((0,1,0)))[0] or Vector((x,-.12,z));vs.append(r+Vector((0,-up,0)))
    for i in range(n):
        for j in range(n):a=i*(n+1)+j;fs.append((a,a+1,a+n+2,a+n+1))
    q=bpy.data.meshes.new(name);q.from_pydata([tuple(v) for v in vs],[],fs);ob=bpy.data.objects.new(name,q);bpy.context.scene.collection.objects.link(ob);q.materials.append(m)
    for g in coat.vertex_groups:ob.vertex_groups.new(name=g.name)
    for i,v in enumerate(vs):
        for g,w in cw[kd.find(v)[1]].items():ob.vertex_groups[g].add([i],w,'REPLACE')
    md=ob.modifiers.new('s','SOLIDIFY');md.thickness=.005;md.offset=0
    ob.parent=arm;mm=ob.modifiers.new('a','ARMATURE');mm.object=arm
    return ob
trim=mat('Trim',(.62,.63,.63));N=neck.z
for sg in(1,-1):
    patch('Lapel',[(sg*.052,N-.02),(sg*.100,N-.06),(sg*.080,N-.135),(sg*.049,N-.24)],6,trim,.010)
    patch('Pocket',[(sg*.075,Zc-.06),(sg*.135,Zc-.06),(sg*.135,Zc-.17),(sg*.075,Zc-.17)],6,trim,.009)
patch('PenPocket',[(.075,N-.155),(.115,N-.155),(.115,N-.21),(.075,N-.21)],4,trim,.009)
rest(arm);bpy.ops.wm.save_as_mainfile(filepath=BLEND)
