# Builds the mermaid: KORI's head and skeleton, a MakeHuman body from the waist up, a new tail on a chain of eight bones.
# Under 1,000 triangles. tools/retarget.py then adds the clips for the arms; the tail and the hair are moved in code (SpineWave.cs).
# Run: MPFB=<mpfb2 clone> python3 tools/underwater/mermaid.py demo/models/kori.glb mermaid.glb
import sys,os;sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'../kori'))
from makehuman import *
from glb import load as gl,acc
from PIL import Image
import bmesh
KORI,OUT=(os.path.abspath(a) for a in sys.argv[1:3]);U=.62
reset()
D_='macrodetails/';F_='universal-female-young-averagemuscle-';I_=D_+'proportions/female-young-averagemuscle-'
mharm,o=mh([(D_+'caucasian-female-young.target.gz',1),(D_+F_+'averageweight.target.gz',.45),(D_+F_+'minweight.target.gz',.55),(I_+'averageweight-idealproportions.target.gz',.45),(I_+'minweight-idealproportions.target.gz',.55)])
gj,gd=gl(KORI);ib=acc(gj,gd,gj['skins'][0]['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1)
JO={gj['nodes'][n]['name'].split(':')[-1]:np.linalg.inv(ib[k].astype(float))[:3,3]*U for k,n in enumerate(gj['skins'][0]['joints'])}
JO={k:Vector((p[0],-p[2],p[1])) for k,p in JO.items()}
fit(mharm,o,JO)
hip,neck,head=JO['Hips'],JO['Neck'],JO['Head']
WAIST=hip.z+.03
# ---- body: waist to neck, with arms and hands
me=o.data;nn={g.name.split(':')[-1]:g.index for g in o.vertex_groups}
bm=bmesh.new();bm.from_mesh(me);dl=bm.verts.layers.deform.active
arms=[nn[d+k] for d in('Left','Right') for k in('Arm','ForeArm','Hand')]
isarm=lambda v:sum(w for g,w in v[dl].items() if o.vertex_groups[g].name.split(':')[-1].startswith(('LeftArm','RightArm','LeftFore','RightFore','LeftHand','RightHand')))>.3
kill=[]
for f in bm.faces:
    c=f.calc_center_median();a=all(isarm(v) for v in f.verts)
    if (c.z<WAIST-.05 and not a) or (c.z>neck.z+.035 and abs(c.x)<.12):kill.append(f)
bmesh.ops.delete(bm,geom=kill,context='FACES');bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.004)
TOP=JO['Spine2'].z+.085;SIDE=.128
bm.to_mesh(me);bm.free();me.update()
m=o.modifiers.new('d','DECIMATE');m.use_symmetry=True;m.symmetry_axis='X'
n=sum(len(p.vertices)-2 for p in me.polygons);m.ratio=308/n
while o.modifiers[0].name!='d':
    with bpy.context.temp_override(object=o):bpy.ops.object.modifier_move_up(modifier='d')
bpy.context.view_layer.objects.active=o
with bpy.context.temp_override(object=o,active_object=o):bpy.ops.object.modifier_apply(modifier='d')
# the bodice ends in clean lines, so the body is cut along them once it is low
bm=bmesh.new();bm.from_mesh(me)
def slit(co,no,ok):
    bmesh.ops.bisect_plane(bm,geom=list({q for f in bm.faces if ok(f.calc_center_median()) for q in(f,*f.edges,*f.verts)}),plane_co=co,plane_no=no,dist=.004)
slit((0,0,TOP),(0,0,1),lambda c:abs(c.x)<.17)
bmesh.ops.triangulate(bm,faces=bm.faces[:]);bm.to_mesh(me);bm.free();me.update()
# ---- KORI's own armature, head and hair
bpy.ops.import_scene.gltf(filepath=KORI)
arm=next(x for x in bpy.data.objects if x.type=='ARMATURE' and x is not mharm);rest(arm)
arm.animation_data_clear()
for a in list(bpy.data.actions):bpy.data.actions.remove(a)
k=next(x for x in arm.children_recursive if x.type=='MESH')
kn={g.index:g.name.split(':')[-1] for g in k.vertex_groups}
bm=bmesh.new();bm.from_mesh(k.data);dl=bm.verts.layers.deform.active
def up(v):return sum(w for g,w in v[dl].items() if kn[g]=='Head' or kn[g].startswith('Hair') or kn[g]=='Neck')
mw=k.matrix_world;nz=neck.z/U
bmesh.ops.delete(bm,geom=[f for f in bm.faces if min(up(v) for v in f.verts)<.35 or (mw@f.calc_center_median()).z<nz+.03],context='FACES')
bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS');bm.to_mesh(k.data);bm.free()
print('head tris',sum(len(p.vertices)-2 for p in k.data.polygons),'body',sum(len(p.vertices)-2 for p in me.polygons))
def mat(name,img=None,col=(1,1,1),rough=.6):
    m=bpy.data.materials.new(name);m.use_nodes=True;b=next(x for x in m.node_tree.nodes if x.type=='BSDF_PRINCIPLED');b.inputs['Roughness'].default_value=rough;b.inputs['Base Color'].default_value=(*col,1)
    if img is not None:
        i=bpy.data.images.new(name,img.shape[1],img.shape[0]);i.pixels=np.c_[img.reshape(-1,3),np.ones(img.shape[0]*img.shape[1])].reshape(img.shape[0],img.shape[1],4)[::-1].ravel().tolist();i.pack()
        t=m.node_tree.nodes.new('ShaderNodeTexImage');t.image=i;m.node_tree.links.new(t.outputs['Color'],b.inputs['Base Color'])
    return m
# hair dyed: what is grey and belongs to a hair triangle
src=next(x.image for x in k.data.materials[0].node_tree.nodes if x.type=='TEX_IMAGE' and x.image);W,H=src.size
px=np.array(src.pixels[:]).reshape(H,W,4)[::-1,:,:3].copy();mask=np.zeros((H,W),bool)
uv=k.data.uv_layers.active.data
from PIL import ImageDraw
im=Image.new('L',(W,H));dr=ImageDraw.Draw(im)
for p in k.data.polygons:
    dr.polygon([(uv[l].uv[0]*W,(1-uv[l].uv[1])*H) for l in p.loop_indices],fill=255,outline=255)
mask=np.asarray(im)>0;sat=px.max(2)-px.min(2);lum=px.mean(2)
grey=(px[...,2]>=px[...,0]-.01)&(sat<.2)&(lum<.86)
face=np.zeros((H,W),bool)
g=mask&grey;t=np.clip((lum-.2)/.55,0,1)[...,None]
hair=np.array([.03,.20,.24])*(1-t)+np.array([.25,.78,.72])*t
px[g]=hair[g]
k.data.materials.clear();k.data.materials.append(mat('MermaidHead',px,rough=.8))
# scales: overlapping round ones, teal to violet down the tail
S=256;yy,xx=np.mgrid[0:S,0:S]/S;N=12;img=np.zeros((S,S,3));best=np.full((S,S),-1.)
for r in range(-1,N+1):
    for c in range(-1,N+1):
        cx=(c+.5*(r%2)+.5)/N;cy=(r+.2)/N;d=np.hypot((xx-cx),(yy-cy)*.8)*N;inn=(d<.62)&(yy>=cy-.2/N);z=r
        sh=1-.55*(d/.62)**3;up_=inn&(best<0)
        img[up_]=sh[up_][:,None];best[up_]=z
img[best<0]=.45
grad=yy[...,None];tone=np.array([.10,.62,.60])*(1-grad)+np.array([.36,.24,.62])*grad
scales=np.clip(img*tone*1.25,0,1)
MS=mat('MermaidScales',scales,rough=.35);sk=mat('MermaidSkin',col=(.88,.67,.565),rough=.7)
# ---- body into raw units; a top of scales
me.transform(Matrix.Scale(1/U,4));me.materials.clear();me.materials.append(sk);me.materials.append(MS)
ul=me.uv_layers.new(name='UVMap').data
top=0,TOP/U
torso={v.index for v in me.vertices if sum(w.weight for w in v.groups if any(t in o.vertex_groups[w.group].name for t in('Arm','Hand')))<.42}
for p in me.polygons:
    c=p.center;p.use_smooth=True
    if c.z<top[1] and sum(v in torso for v in p.vertices)>=2:p.material_index=1
    for l in p.loop_indices:
        q=me.vertices[me.loops[l].vertex_index].co;ul[l].uv=(q.x*1.2+.5,1-((top[1]-q.z)*.35))
o.name='Body'
# ---- tail
NB,LEN=8,1.32/U;hz=WAIST/U;cy=hip.y/U
ring=[v.co for v in me.vertices if abs(v.co.z-(hz-.02))<.06 and abs(v.co.x)<.3]
rx=max(abs(q.x) for q in ring);y0=min(q.y for q in ring);y1=max(q.y for q in ring);ry=(y1-y0)/2;cy=(y0+y1)/2;print('waist',rx,ry,cy)
V=[];Fc=[];uvs=[];SD=10;ZS=[(-.05,1.05),(.0,1.10),(.10,1.22),(.22,1.22),(.36,1.05),(.5,.82),(.63,.60),(.75,.41),(.86,.26),(.95,.17),(1.0,.13)]
for t,s in ZS:
    for a in range(SD):
        th=2*math.pi*a/SD;f=s;V.append((math.sin(th)*rx*f,cy*(1-max(t,0))+hip.y/U*max(t,0)-math.cos(th)*ry*f*(1-.12*max(t,0)),hz-LEN*t))
        uvs.append((a/SD*1.0,1-max(0,t)))
for r in range(len(ZS)-1):
    for a in range(SD):
        b=(a+1)%SD;Fc.append((r*SD+a,(r+1)*SD+a,(r+1)*SD+b,r*SD+b))
base=len(V);ez=hz-LEN;ty=hip.y/U
def tri(P,uvq):
    i=len(V)
    for p,q in zip(P,uvq):V.append(p);uvs.append(q)
    return i
# fluke: two lobes, flat side to the front and back as a dolphin's is, each with a little sweep
FL=[(0,.10),(.13,.02),(.30,-.10),(.44,-.30),(.47,-.46),(.33,-.40),(.16,-.30),(0,-.16)]
for sg in(1,-1):
    i=tri([(sg*x,ty+.02*math.sin(x*7),ez+z+.04) for x,z in FL]+[(sg*.2,ty+.015,ez-.12)],[(.5+sg*x,.02+max(0,-z)*.1) for x,z in FL]+[(.6,.05)])
    for q in range(len(FL)-1):
        a,b,c=(i+q,i+q+1,i+len(FL));Fc.append((a,b,c) if sg>0 else (b,a,c))
    a,b,c=i+len(FL)-1,i,i+len(FL);Fc.append((a,b,c) if sg>0 else (b,a,c))
# a pair of small fins on the hips
for sg in(1,-1):
    x=rx*1.18*sg;z=hz-LEN*.17
    i=tri([(x*.95,ty-.02,z+.07),(x+sg*.23,ty+.10,z-.12),(x+sg*.13,ty+.10,z-.24),(x*.93,ty+.03,z-.10)],[(.1,.4),(.3,.2),(.4,.15),(.2,.35)]);Fc.append((i,i+1,i+2,i+3) if sg>0 else (i+3,i+2,i+1,i))
tm=bpy.data.meshes.new('Tail');tm.from_pydata(V,[],Fc);tail=bpy.data.objects.new('Tail',tm);bpy.context.scene.collection.objects.link(tail);tm.materials.append(MS)
ul=tm.uv_layers.new(name='UVMap').data
for p in tm.polygons:
    p.use_smooth=True;us=[uvs[me_] for me_ in p.vertices]
    for l,vi in zip(p.loop_indices,p.vertices):
        u,v=uvs[vi]
        if max(a[0] for a in us)-min(a[0] for a in us)>.6 and u<.5:u+=1
        ul[l].uv=(u,v)
# ---- long hair at the back: four strips on one chain
hb=[v.co for v in k.data.vertices];hy=max((mw@q).y for q in hb);hzt=(head.z+.12)/U
hv=[];hf=[];HL=.62/U
for s,x in enumerate((-.085,-.028,.028,.085)):
    x/=U;w=.036/U;y=hy-.13-abs(x)*.55
    for r in range(5):
        t=r/4;ww=w*(1-.75*t**2);yy_=y+.03*math.sin(t*3)
        hv+=[(x*(1+.35*t)-ww,yy_,hzt-HL*t*(1-.12*(s%2))),(x*(1+.35*t)+ww,yy_+.015,hzt-HL*t*(1-.12*(s%2)))]
        if r:i=s*10+r*2;hf.append((i-2,i-1,i+1,i))
hm=bpy.data.meshes.new('LongHair');hm.from_pydata(hv,[],hf);lh=bpy.data.objects.new('LongHair',hm);bpy.context.scene.collection.objects.link(lh)
hm.materials.append(mat('MermaidHair',col=(.05,.36,.36),rough=.8));[setattr(p,'use_smooth',True) for p in hm.polygons]
# a collar of shells over the seam between KORI's neck and the body
cv=[];cf=[];n8=10;cz=(neck.z+.028)/U
nr=[v.co for v in me.vertices if abs(v.co.z-cz)<.05 and abs(v.co.x)<.16];nx=max(abs(q.x) for q in nr)+.004;ny0=min(q.y for q in nr)-.004;ny1=max(q.y for q in nr)+.004
for z,g in((-.012,1.03),(.012,1.0)):
    for a in range(n8):
        th=2*math.pi*a/n8;cv.append((math.sin(th)*nx*g,(ny0+ny1)/2-math.cos(th)*(ny1-ny0)/2*g,cz+z-.012*math.cos(th)))
for a in range(n8):b=(a+1)%n8;cf.append((a,b,n8+b,n8+a))
cm=bpy.data.meshes.new('Collar');cm.from_pydata(cv,[],cf);co=bpy.data.objects.new('Collar',cm);bpy.context.scene.collection.objects.link(co);cm.materials.append(mat('MermaidShell',col=(.93,.80,.55),rough=.35))
# ---- bones: the tail and the hair. What moved the coat and the legs' weights is not needed
bpy.context.view_layer.objects.active=arm;arm.select_set(True);bpy.ops.object.mode_set(mode='EDIT');eb=arm.data.edit_bones
nm=lambda s:next((e.name for e in eb if e.name.split(':')[-1]==s))
for e in [e for e in eb if e.name.startswith('Coat_')]:eb.remove(e)
im4=arm.matrix_world.inverted();pr=eb[nm('Hips')]
for i in range(NB):
    e=eb.new(f'Tail_{i}');e.head=im4@Vector((0,ty,hz-LEN*i/NB));e.tail=im4@Vector((0,ty,hz-LEN*(i+1)/NB));e.roll=0;e.parent=pr;pr=e
pr=eb[nm('Head')]
for i in range(3):
    e=eb.new(f'Long_{i}');e.head=im4@Vector((0,hy,hzt-HL*i/3));e.tail=im4@Vector((0,hy,hzt-HL*(i+1)/3));e.parent=pr;pr=e
names={b.name.split(':')[-1]:b.name for b in eb};bpy.ops.object.mode_set(mode='OBJECT')
def weigh(ob,fn):
    gs={}
    for v in ob.data.vertices:
        for n,w in fn(v).items():
            if n not in gs:gs[n]=ob.vertex_groups.new(name=names[n])
            gs[n].add([v.index],w,'REPLACE')
def chain(pre,cnt,t):
    t=min(max(t*cnt-.5,0),cnt-1);i=int(t);f=t-i;r={f'{pre}{i}':1-f}
    if f>.01:r[f'{pre}{i+1}']=f
    return r
def tw(v):
    t=(hz-v.co.z)/LEN
    if t<=.02:return {'Hips':1}
    c=chain('Tail_',NB,t);h=max(0,1-t/.12)
    return {**{q:w*(1-h) for q,w in c.items()},**({'Hips':h} if h>0 else {})}
weigh(tail,tw);weigh(lh,lambda v:chain('Long_',3,(hzt-v.co.z)/HL));weigh(co,lambda v:{'Neck':1})
for g in o.vertex_groups:
    s=g.name.split(':')[-1];g.name=names.get(s,g.name)
# fingers KORI hasn't got go with the ones she has
for g in list(o.vertex_groups):
    s=g.name.split(':')[-1]
    if s in names:continue
    side='Left' if s.startswith('Left') else 'Right'
    to=(side+'HandMiddle'+('1' if s.endswith('1') else '2')) if 'Hand' in s and 'Thumb' not in s else side+'HandThumb2' if 'Thumb' in s else 'Hips'
    if names[to] not in o.vertex_groups:o.vertex_groups.new(name=names[to])
    d=o.vertex_groups[names[to]]
    for v in o.data.vertices:
        w=next((q.weight for q in v.groups if q.group==g.index),0)
        if w:d.add([v.index],w,'ADD')
    o.vertex_groups.remove(g)
bpy.data.objects.remove(mharm)
for q in(o,tail,lh,co):
    q.modifiers.clear();q.parent=arm;q.matrix_parent_inverse=arm.matrix_world.inverted();q.matrix_world=Matrix.Identity(4);md=q.modifiers.new('a','ARMATURE');md.object=arm
# one mesh, as few draws as materials
bpy.ops.object.select_all(action='DESELECT')
for q in(k,o,tail,lh,co):q.select_set(True)
bpy.context.view_layer.objects.active=k
for q in(o,tail,lh,co):
    if not q.data.uv_layers:q.data.uv_layers.new()
    q.data.uv_layers[0].name=k.data.uv_layers[0].name
bpy.ops.object.join();k.name=k.data.name='Mermaid'
print('TRIANGLES',sum(len(p.vertices)-2 for p in k.data.polygons))
for x in list(bpy.data.objects):
    if x not in(arm,k):bpy.data.objects.remove(x)
bpy.ops.export_scene.gltf(filepath=OUT,export_animations=False,export_yup=True,export_image_format='AUTO')
