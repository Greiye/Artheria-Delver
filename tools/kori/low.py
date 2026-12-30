# KORI for the game: under 1,000 triangles and one texture, made from the detailed model that build.py leaves behind.
# Run: python3 tools/kori/low.py kori.blend low.blend   (then write.py with low.blend)
# Each part is reduced on its own, then painted by looking at the detailed part from the front and from the back.
import sys,os;sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from lowpoly import *
import tempfile
from PIL import Image
SRC,OUT=(os.path.abspath(a) for a in sys.argv[1:3]);FITTED='fitted' in sys.argv[3:]      # top and leggings are one skin, 'suit', so they can't part at the waist
#       triangles, texture pixels per metre
PARTS={'head':(150,1400),'neck':(0,300),'hair':(214,800),'shirt':(24,400),'legs':(116,300),'boots':(0,300),'coat':(262,340),'handL':(0,500),'handR':(0,500)}      # 0: built here, piece by piece
if FITTED:PARTS={k:v for k,v in PARTS.items() if k not in('shirt','legs','coat')}|{'suit':(490,340)}
SIZE=1024
bpy.ops.wm.open_mainfile(filepath=SRC);arm=bpy.data.objects['KORI'];rest(arm);sc=bpy.context.scene
ob=lambda n:bpy.data.objects[n]
def dup(o,name,keep=None,mats=None):    # a loose copy in world space, only the faces wanted
    dg=bpy.context.evaluated_depsgraph_get()
    for m in o.modifiers:
        if m.type=='ARMATURE':m.show_viewport=False
    bpy.context.view_layer.update();me=bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()),preserve_all_data_layers=True,depsgraph=bpy.context.evaluated_depsgraph_get())
    n=bpy.data.objects.new(name,me);sc.collection.objects.link(n)
    for g in o.vertex_groups:n.vertex_groups.new(name=g.name)
    me.transform(o.matrix_world)
    b=bmesh.new();b.from_mesh(me);b.faces.ensure_lookup_table()
    bad=[f for f in b.faces if (mats and me.materials[f.material_index].name.split('.')[0] not in mats) or (keep and not keep(f.calc_center_median()))]
    bmesh.ops.delete(b,geom=bad,context='FACES');bmesh.ops.delete(b,geom=[v for v in b.verts if not v.link_faces],context='VERTS');b.to_mesh(me);b.free();return n
wrist={d:pos(arm,d+'Hand') for d in('Left','Right')};neck=pos(arm,'Neck').z
handside={'handL':'Left','handR':'Right'}
def isHand(c,d):return (c-wrist[d]).length<.24
hi={}
hi['head']=join([dup(ob('Face'),'f'),dup(ob('body'),'n',lambda c:c.z>neck-.03 and abs(c.x)<.12,{'Skin'})],'hi_head')
hi['hair']=dup(ob('Hair'),'hi_hair')
ankle=pos(arm,'LeftFoot').z;collar=neck-.02;mid=pos(arm,'Spine2').y
hi['shirt']=dup(ob('body'),'hi_shirt',lambda c:abs(c.x)<(.075 if c.z>collar-.12 else .13) and (c.z>collar or c.z>collar-.12 and abs(c.x)<.07 or c.y<mid and abs(c.x)<.11),{'Shirt'})    # only what the open coat shows
hi['legs']=dup(ob('body'),'hi_legs',lambda c:c.z>ankle+.06 and abs(c.x)<.25,{'Pants','Boot'});hi['boots']=dup(ob('body'),'hi_boots',None,{'Boot'})
if FITTED:
    del hi['shirt'],hi['legs'];hi['suit']=dup(ob('body'),'hi_suit',lambda c:c.z>ankle+.06 and c.z<neck+.02,{'Shirt','Pants','Boot'})
    b=bmesh.new();b.from_mesh(hi['suit'].data);cz=pos(arm,'LeftChest').z-.02      # a firm top lies smoothly over the chest
    for _ in range(10):bmesh.ops.smooth_vert(b,verts=[v for v in b.verts if not v.is_boundary and abs(v.co.z-cz)<.11 and v.co.y<mid-.02 and abs(v.co.x)<.15],factor=.5,use_axis_x=True,use_axis_y=True,use_axis_z=True)
    b.to_mesh(hi['suit'].data);b.free();hi['suit'].data.update()
else:hi['coat']=join([dup(ob(n),'c_'+n) for n in('Coat','Lapel','Lapel.001','PenPocket','Pocket','Pocket.001')],'hi_coat')
for h,d in handside.items():hi[h]=dup(ob('body'),'hi_'+h,lambda c,d=d:isHand(c,d),{'Skin'})
low={}
def copy(o,name):
    n=o.copy();n.data=o.data.copy();n.name=name;sc.collection.objects.link(n);return n
low['head']=dup(ob('Face'),'lo_head',None,{'M00_000_00_Face_00_SKIN'});weld(low['head'])
b=bmesh.new();b.from_mesh(low['head'].data);bmesh.ops.holes_fill(b,edges=[e for e in b.edges if e.is_boundary],sides=0);bmesh.ops.triangulate(b,faces=b.faces);b.to_mesh(low['head'].data);b.free()    # the eyes are painted on
mirrored(low['head'],PARTS['head'][0],hi['head'])
h=copy(hi['hair'],'lo_hair');h.vertex_groups.clear();apply(h,type='REMESH',mode='VOXEL',voxel_size=.006,use_smooth_shade=True)
b=bmesh.new();b.from_mesh(h.data)    # only the outside of the shell
seen=set();isl=[]
for v in b.verts:
    if v in seen:continue
    st=[v];seen.add(v);c=[]
    while st:
        x=st.pop();c.append(x)
        for e in x.link_edges:
            y=e.other_vert(x)
            if y not in seen:seen.add(y);st.append(y)
    isl.append(c)
big=max(isl,key=len);bmesh.ops.delete(b,geom=[v for c in isl if c is not big for v in c],context='VERTS');b.to_mesh(h.data);b.free()
shell=copy(h,'shell');reduce(h,PARTS['hair'][0]-4);near_weights(h,hi['hair'])
for v in h.data.vertices:      # longer at the back, down to the collar
    k=max(0,min(1,(v.co.y-.06)/.06))*max(0,min(1,(1.64-v.co.z)/.08));v.co+=Vector((0,-.022,-.035))*k
# the tuft on top stays a flat strip
av={g.index for g in hi['hair'].vertex_groups if 'ahoge' in g.name};A=[v.co.copy() for v in hi['hair'].data.vertices if sum(g.weight for g in v.groups if g.group in av)>.5]
root=pos(arm,'Hair_ahoge_0');A.sort(key=lambda p:(p-root).length);n=len(A)//5 or 1;C=[sum(A[i*n:(i+1)*n],Vector())/n for i in(0,2,4)];C[2]=C[2]+(C[2]-C[1])*.8;C[0]=C[0]-Vector((0,0,.035))
w=(C[2]-C[0]).cross(Vector((0,1,0))).normalized()*2;me=bpy.data.meshes.new('t')
me.from_pydata([C[0]-w*.008,C[0]+w*.008,C[1]-w*.009,C[1]+w*.009,C[2]],[],[(0,1,3),(0,3,2),(2,3,4)]);tuft=bpy.data.objects.new('t',me);sc.collection.objects.link(tuft)
for k_,ids in(('Hair_ahoge_0',(2,3)),('Hair_ahoge_1',(4,)),('mixamorig:Head',(0,1))):tuft.vertex_groups.new(name=k_).add(ids,1,'REPLACE')
low['hair']=join([h,tuft],'lo_hair')
CLOTH=('suit',) if FITTED else('shirt','legs')
for k in CLOTH:low[k]=copy(hi[k],'lo_'+k)
if not FITTED:
  b=bmesh.new();b.from_mesh(low['shirt'].data);bmesh.ops.delete(b,geom=[f for f in b.faces if f.calc_center_median().z>collar+.045 or f.calc_center_median().y>mid],context='FACES');b.to_mesh(low['shirt'].data);b.free()
for k in CLOTH:mirrored(low[k],PARTS[k][0],hi[k],*([lambda v:.06 if ankle+.2<v.co.z<neck-.05 else .022] if FITTED else[]))      # no gap down the middle
if not FITTED:
  for v in low['shirt'].data.vertices:v.co-=v.normal*.014      # well inside the coat
# neck and collar: tubes round the line from the neck joint to the head joint
N0,N1=pos(arm,'Neck'),pos(arm,'Head');SP,NK,HE=('mixamorig:'+n for n in('Spine2','Neck','Head'))
def ring(z,rx,ry,tilt=0,n=8):
    c=N0.lerp(N1,(z-N0.z)/(N1.z-N0.z));return[Vector((math.sin(a)*rx,c.y-math.cos(a)*ry,z-math.cos(a)*tilt)) for a in(2*math.pi*i/n for i in range(n))]
low['neck']=loft('lo_neck',[ring(N0.z,.047,.048),ring(N1.z+.075,.043,.046)],(False,False));by_height(low['neck'],[(N0.z-.02,NK),(N0.z+.04,NK),(N1.z,HE)])
tube=loft('lo_collar',[ring(N0.z-.05,.062,.064,.04),ring(N0.z,*((.064,.062) if FITTED else(.058,.056)),.006),ring(N0.z+.046,*((.055,.056) if FITTED else(.053,.054)),.012)],(False,False));by_height(tube,[(N0.z-.05,SP),(N0.z-.01,SP),(N0.z+.04,NK)])
for v in tube.data.vertices:
    if not FITTED and v.co.y>N0.y and v.co.z<N0.z+.025:v.co.y=N0.y+(v.co.y-N0.y)*.7      # under the coat at the back
if FITTED:       # painted with its collar on, and the cuffs a little wider than the wrists
    t=copy(tube,'t');t.data.materials.append(next(m for m in hi['suit'].data.materials if m.name.split('.')[0]=='Shirt'));hi['suit']=join([hi['suit'],t],'hi_suit')
    for v in low['suit'].data.vertices:
        d='Left' if v.co.x>0 else 'Right';ax=(wrist[d]-pos(arm,d+'ForeArm')).normalized();q=v.co-wrist[d]
        if abs(v.co.x)>.25 and q.dot(ax)>-.07:v.co+=(q-ax*q.dot(ax)).normalized()*.004
low[CLOTH[0]]=join([low[CLOTH[0]],tube],'lo_'+CLOTH[0])
# boots: sole, upper, ankle and shaft
shoes=[]
for d in('Left','Right'):
    A=pos(arm,d+'Foot');f_=pos(arm,d+'ToeBase')-A;f_.z=0;f_.normalize();s_=Vector((-f_.y,f_.x,0));P=[v.co-A for v in hi['boots'].data.vertices if (v.co.x>0)==(A.x>0)]
    F=np.array([(p.dot(f_),p.dot(s_),p.z) for p in P]);z0=F[:,2].min();foot=F[F[:,2]<z0+.07];a0,a1=foot[:,0].min(),foot[:,0].max();L=a1-a0
    def wide(t):q=foot[abs(foot[:,0]-a0-L*t)<L*.12];return q[:,1].min(),q[:,1].max()
    hl,bl,tl=wide(.12),wide(.66),wide(.86)
    at=lambda a,b_,z:A+f_*a+s_*b_+Vector((0,0,z))
    def flat(m,zs):c=lambda w,i:(w[0]+w[1])/2+(w[i]-w[0]/2-w[1]/2)*m;return[at(a0+L*(1-m)*.3,c(hl,0),zs[0]),at(a0+L*(1-m)*.3,c(hl,1),zs[0]),at(a0+L*.66,c(bl,1),zs[1]),at(a0+L*(.97+.03*m)-L*(1-m)*.3,c(tl,1)*.8,zs[2]),at(a0+L*(.97+.03*m)-L*(1-m)*.3,c(tl,0)*.8,zs[2]),at(a0+L*.66,c(bl,0),zs[1])]
    def leg(z,r):
        q=F[abs(F[:,2]-z)<.02];m0,m1=q.min(0)[:2]-r,q.max(0)[:2]+r;c=(m0+m1)/2;h=(m1-m0)/2
        return[at(c[0]-h[0]*.9,c[1]-h[1]*.5,z),at(c[0]-h[0]*.9,c[1]+h[1]*.5,z),at(c[0],c[1]+h[1],z),at(c[0]+h[0]*.9,c[1]+h[1]*.5,z),at(c[0]+h[0]*.9,c[1]-h[1]*.5,z),at(c[0],c[1]-h[1],z)]
    top=F[:,2].max();shoes.append(loft('b'+d,[flat(1,(z0,z0,z0+.004)),flat(.9,(z0+.05,z0+.05,z0+.035)),leg(z0+.105,.002),leg(top-.015,.007)],(True,False)))
low['boots']=join(shoes,'lo_boots');near_weights(low['boots'],hi['boots']);bpy.data.objects.remove(hi['boots']);hi['boots']=copy(low['boots'],'hi_boots')
if not FITTED:
    sheet_=ob('Coat').copy();sheet_.data=ob('Coat').data.copy();sheet_.name='sheet';sc.collection.objects.link(sheet_);n=len(sheet_.data.vertices)//2     # the cloth has two sides; the first half of the points is one of them
    b=bmesh.new();b.from_mesh(sheet_.data);b.verts.index_update();bmesh.ops.delete(b,geom=[v for v in b.verts if v.index>=n],context='VERTS');b.to_mesh(sheet_.data);b.free()
    low['coat']=dup(sheet_,'lo_coat',lambda c:abs(c.x)>.044 or c.y>mid);bpy.data.objects.remove(sheet_)
    mirrored(low['coat'],PARTS['coat'][0],hi['coat'])
    # the skirt of the coat goes along with the thigh under it, and the springs do the rest
    HZ=pos(arm,'Hips').z;ease=lambda t:(lambda x:x*x*(3-2*x))(max(0,min(1,t)))
    for v in low['coat'].data.vertices:
        if abs(v.co.x)>.3 or v.co.z>HZ:continue
        w=ease((HZ-v.co.z)/.16)*ease((abs(v.co.x)-.01)/.07)*(.75-.35*ease((v.co.y-mid+.05)/.1))
        for g in v.groups:g.weight*=1-w
        low['coat'].vertex_groups['mixamorig:'+('Left' if v.co.x>0 else 'Right')+'UpLeg'].add([v.index],w,'ADD')
for h_,d in handside.items():
    src=hi[h_];gn={g.index:g.name.split(':')[-1] for g in src.vertex_groups}
    dom=lambda v:gn[max(v.groups,key=lambda g:g.weight).group] if v.groups else ''
    thumb=[v.co.copy() for v in src.data.vertices if 'Thumb' in dom(v)];palm=[v.co.copy() for v in src.data.vertices if 'Thumb' not in dom(v)]
    w0=wrist[d];ax=(pos(arm,d+'HandMiddle1')-w0).normalized();ac=pos(arm,d+'HandPinky1')-pos(arm,d+'HandIndex1');ac=(ac-ax*ac.dot(ax)).normalized();up=ax.cross(ac)
    Q=np.array([((p-w0).dot(ax),(p-w0).dot(ac),(p-w0).dot(up)) for p in palm]);end=Q[:,0].max()
    def slab(t,m=1.,to=None):
        q=Q[abs(Q[:,0]-t)<.009];a,b_=q.min(0),q.max(0);c=(a+b_)/2;h=(b_-a)/2*m;t=t if to is None else to
        return[w0+ax*t+ac*(c[1]+h[1]*x)+up*(c[2]+h[2]*y) for x,y in((-1,0),(-.6,1),(.6,1),(1,0),(.6,-1),(-.6,-1))]
    mitt=loft('m',[slab(.0,.6,-.035) if FITTED else slab(.0,.92,-.055),slab(.004),slab(pos(arm,d+'HandMiddle1').__sub__(w0).dot(ax)),slab(end-.012,.95,end-.003)],(False,True))
    T=[pos(arm,f'{d}HandThumb{i}') for i in(1,2,3)];ta=(T[2]-T[0]).normalized();T=[T[0]-ta*.004,T[1]+ta*.006,max(thumb,key=lambda p:p.dot(ta))];tb=ta.cross(up).normalized();tc=ta.cross(tb)
    tri=lambda c,r:[c+tb*(r*math.cos(a))+tc*(r*math.sin(a)) for a in(.5,2.6,4.7)]
    o=join([mitt,loft('t',[tri(T[0],.016),tri(T[1],.013),tri(T[2],.005)],(False,True))],'lo_'+h_);near_weights(o,src)
    # one finger bone chain and a thumb: the other fingers go with the middle one
    for g in list(o.vertex_groups):
        for f in('Index','Ring','Pinky'):
            if f in g.name:
                to=o.vertex_groups.get(g.name.replace(f,'Middle')) or o.vertex_groups.new(name=g.name.replace(f,'Middle'))
                for v in o.data.vertices:
                    for x in v.groups:
                        if x.group==g.index and x.weight>0:to.add([v.index],x.weight,'ADD')
                o.vertex_groups.remove(g);break
    low[h_]=o
# the colours write.py paints the detailed clothes in
for n,c in {'Coat':(.78,.785,.78),'Trim':(.68,.69,.69),'Shirt':(.36,.39,.45),'Pants':(.17,.175,.20),'Boot':(.12,.115,.115),'Skin':(.945,.835,.775)}.items():
    if FITTED and n in('Shirt','Pants'):c=(.95,)*3      # white, for the game to dye (Outfits.cs)
    for m in bpy.data.materials:
        if m.name.split('.')[0]==n:
            q=next(x for x in m.node_tree.nodes if x.type=='BSDF_PRINCIPLED');q.inputs['Base Color'].default_value=(*[((v+.055)/1.055)**2.4 for v in c],1);q.inputs['Specular IOR Level'].default_value=0
# shaded as smoothly as the detailed parts
for k,o in low.items():
    if k not in('neck','boots') and 'hand' not in k:soften(o,shell if k=='hair' else hi[k])
hi['neck']=copy(low['neck'],'hi_neck')
for k,m in(('neck','Skin'),('boots','Boot')):
    for o in(hi[k],):o.data.materials.clear();o.data.materials.append(next(x for x in bpy.data.materials if x.name.split('.')[0]==m));[setattr(p,'material_index',0) for p in o.data.polygons]
bpy.data.objects.remove(shell)
# paint: soft light from everywhere, seen square on
bg=sc.world.node_tree.nodes['Background'];bg.inputs[0].default_value=(1,1,1,1);bg.inputs[1].default_value=1.
for o in bpy.data.objects:
    if o.type=='LIGHT':o.hide_render=True
sc.render.engine='CYCLES';sc.cycles.samples=64;sc.render.film_transparent=True;sc.view_settings.view_transform='Standard';sc.cycles.transparent_max_bounces=16
sc.render.image_settings.file_format='PNG';sc.render.image_settings.color_mode='RGBA';cam=sc.camera;cam.data.type='ORTHO';cam.data.clip_end=100
sheet=np.zeros((SIZE,SIZE,3));cells={};x=y=row=0;tmp=tempfile.mkdtemp()
jobs=[]
for k in PARTS:
    vs=np.array([v.co for v in low[k].data.vertices]);lo_,hi_=vs.min(0),vs.max(0);s=PARTS[k][1];w,h_=int((hi_[0]-lo_[0])*s)+8,int((hi_[2]-lo_[2])*s)+8;jobs+=[(h_,w,k,side,lo_,hi_,s) for side in(0,1)]
for h_,w,k,side,lo_,hi_,s in sorted(jobs,key=lambda a:(a[2]!='head',-a[0],a[2],a[3])):
    if x+w>SIZE:x=0;y+=row;row=0
    assert y+h_<=SIZE,'the texture is full'
    for o in bpy.data.objects:
        if o.type=='MESH':o.hide_render=o is not hi[k]
    c=(lo_+hi_)/2;d=-1 if side==0 else 1;cam.location=(c[0],d*20,c[2]);cam.rotation_euler=Vector((0,-d,0)).to_track_quat('-Z','Y').to_euler()
    cam.data.ortho_scale=max(w,h_)/s;sc.render.resolution_x,sc.render.resolution_y=w,h_;sc.render.resolution_percentage=100;f=f'{tmp}/{k}{side}.png';sc.render.filepath=f;bpy.ops.render.render(write_still=True)
    im=np.asarray(Image.open(f).convert('RGBA')).astype(float)/255;px=spread(im[...,:3].copy(),im[...,3]>.9)
    if (k,side)==('head',1):px[:]=TONE      # from behind, the face would show through the open skull
    if k=='neck':px[:]=TONE*.95
    if (k,side)==('head',0):       # the sample's ears are a lot redder than its cheeks
        TONE=np.median(px[int(h_*.6):int(h_*.75),int(w*.4):int(w*.6)].reshape(-1,3),0);e=np.clip((abs((np.arange(w)-w/2)/s)-.080)/.012,0,1)[None,:,None]*.75;l=px.mean(2,keepdims=True)/TONE.mean();px[:]=px*(1-e)+TONE*np.clip(l,.7,1.05)*e
    sheet[y:y+h_,x:x+w]=px;cells[k,side]=(x,y,w,h_,c,s);x+=w;row=max(row,h_)
png=f'{tmp}/kori.png';Image.fromarray((np.clip(sheet,0,1)*255).astype('u1')).save(png)
mat=bpy.data.materials.new('KORI_low');mat.use_nodes=True;t=mat.node_tree.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(png);t.image.pack();bs=next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED');mat.node_tree.links.new(t.outputs[0],bs.inputs['Base Color']);bs.inputs['Roughness'].default_value=.8
if FITTED:
    X0=lambda i:cells['suit',i];waist=pos(arm,'Hips').z+.03
    for i in(0,1):x_,y_,w_,h2,c_,s_=X0(i);print('suit, side',i,(x_,y_,w_,h2),'waist at',round(y_+h2/2-(waist-c_[2])*s_),'middle',x_+w_/2,'pixels a metre',s_,'wrist',round(y_+h2/2-(wrist['Left'].z-c_[2])*s_),round(wrist['Left'].x*s_))
else:print('coat and shirt in the texture, for ClothCells in CombatDummy.cs:',[cells[k,i][:4] for k in('coat','shirt') for i in(0,1)])
total=0
for k,o in low.items():
    me=o.data;print(k,tris(o));total+=tris(o)
    for u in list(me.uv_layers):me.uv_layers.remove(u)
    uv=me.uv_layers.new(name='UVMap').data;me.materials.clear();me.materials.append(mat)
    for p in me.polygons:
        p.material_index=0;p.use_smooth=True;side=0 if p.normal.y<(.25 if k in('head','hair') else 0) else 1;X,Y,W,H,c,s=cells[k,side]
        for li in p.loop_indices:
            v=me.vertices[me.loops[li].vertex_index].co;px=X+W/2+(v.x-c[0])*s*(1 if side==0 else -1);py=Y+H/2-(v.z-c[2])*s;uv[li].uv=(px/SIZE,1-py/SIZE)
print('total',total);assert total<=1000
one=join(list(low.values()),'Low')
for o in list(bpy.data.objects):
    if o.type=='MESH' and o is not one:bpy.data.objects.remove(o)
# fewer bones: a mitten and a thumb
bpy.context.view_layer.objects.active=arm;arm.hide_set(False);bpy.ops.object.mode_set(mode='EDIT')
for b in list(arm.data.edit_bones):
    if any(f in b.name for f in('Index','Ring','Pinky')) or b.name.endswith('HandThumb3') or b.name.endswith('HandMiddle3'):arm.data.edit_bones.remove(b)
bpy.ops.object.mode_set(mode='OBJECT')
for d in('Left','Right'):
    for f in('Thumb','Middle'):
        a=one.vertex_groups.get(f'mixamorig:{d}Hand{f}3');b2=one.vertex_groups.get(f'mixamorig:{d}Hand{f}2')
        if a and b2:
            for v in one.data.vertices:
                for x in list(v.groups):
                    if x.group==a.index and x.weight>0:b2.add([v.index],x.weight,'ADD')
            one.vertex_groups.remove(a)
one.hide_render=False;one.parent=arm;one.matrix_parent_inverse=arm.matrix_world.inverted();m=one.modifiers.new('a','ARMATURE');m.object=arm
bpy.context.view_layer.update();Image.open(png).save(OUT[:-6]+'.png');bpy.ops.wm.save_as_mainfile(filepath=OUT)
