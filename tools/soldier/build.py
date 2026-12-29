# The soldier for the game: a jointed MakeHuman body in place of rigid jacket and trouser pieces, under 1,000 triangles.
# The look is the old one: its clothes are painted onto the new body from the front and the back, and the head, fists and
# boots stay as they were, on the same skeleton with every clip untouched.
# Run: MPFB=<mpfb2 clone> python3 tools/soldier/build.py old-soldier.glb soldier.glb   (old-soldier.glb: git show d929420:demo/models/soldier.glb)
import sys,os;sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'../kori'))
from makehuman import *
from lowpoly import *
from glb import load as gl,acc
import struct,io,tempfile
from PIL import Image
OLD,OUT=(os.path.abspath(a) for a in sys.argv[1:3]);U=.62;K=100*U      # metres here for one unit of the file
JACKET,PANTS=430,230;SIZE=512
j,raw=gl(OLD);skin=j['skins'][0];jn=[j['nodes'][n]['name'].split(':')[-1] for n in skin['joints']];idx={n:k for k,n in enumerate(jn)}
b3=lambda p:Vector((p[0]*K,-p[2]*K,p[1]*K));ib=acc(j,raw,skin['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1).astype(float)
JO={n:b3(np.linalg.inv(ib[k])[:3,3]) for k,n in enumerate(jn)}
reset();sc=bpy.context.scene
D_='macrodetails/';F_=D_+'universal-male-young-averagemuscle-'
arm,o=mh([(D_+'caucasian-male-young.target.gz',1),(F_+'averageweight.target.gz',1)])
fit(arm,o,JO);rest(arm)
# ---- the old pieces, in the same place
par={c:i for i,x in enumerate(j['nodes']) for c in x.get('children',[])}
imgs=[Image.open(io.BytesIO(raw[(v:=j['bufferViews'][im['bufferView']]).get('byteOffset',0):][:v['byteLength']])).convert('RGB') for im in j['images']]
def image(mi):return j['textures'][j['materials'][mi]['pbrMetallicRoughness']['baseColorTexture']['index']]['source']
mats={}
def material(im):
    if im in mats:return mats[im]
    t=tempfile.mktemp('.png');imgs[im].save(t);m=bpy.data.materials.new(f'im{im}');m.use_nodes=True;n=m.node_tree.nodes.new('ShaderNodeTexImage');n.image=bpy.data.images.load(t)
    q=next(x for x in m.node_tree.nodes if x.type=='BSDF_PRINCIPLED');m.node_tree.links.new(n.outputs[0],q.inputs['Base Color']);q.inputs['Roughness'].default_value=.9;q.inputs['Specular IOR Level'].default_value=0;mats[im]=m;return m
old=[]
for i,x in enumerate(j['nodes']):
    if 'mesh' not in x:continue
    for p in j['meshes'][x['mesh']]['primitives']:
        a=p['attributes'];P=acc(j,raw,a['POSITION']);uv=acc(j,raw,a['TEXCOORD_0']);t=acc(j,raw,p['indices']).reshape(-1,3).astype(int);im=image(p['material'])
        me=bpy.data.meshes.new(x['name']);me.from_pydata([b3(q) for q in P],[],t.tolist());l=me.uv_layers.new(name='UVMap').data
        for f in me.polygons:
            f.use_smooth=True
            for li in f.loop_indices:q=uv[me.loops[li].vertex_index];l[li].uv=(q[0],1-q[1])
        me.materials.append(material(im));n=bpy.data.objects.new(x['name'],me);sc.collection.objects.link(n)
        if 'NORMAL' in a:me.normals_split_custom_set_from_vertices([Vector((q[0],-q[2],q[1])).normalized() for q in acc(j,raw,a['NORMAL'])])
        if 'skin' in x:
            J,W=acc(j,raw,a['JOINTS_0']).astype(int),acc(j,raw,a['WEIGHTS_0'])
            for v in range(len(P)):
                for a_,w in zip(J[v],W[v]):
                    if w>0:(n.vertex_groups.get(jn[a_]) or n.vertex_groups.new(name=jn[a_])).add([v],float(w),'ADD')
        else:
            bone=j['nodes'][par[i]]['name'].split(':')[-1];g=n.vertex_groups.new(name=bone);toe=n.vertex_groups.new(name=bone.replace('Foot','ToeBase')) if 'Foot' in bone else None
            for v in me.vertices:
                k=max(0,min(1,(JO[bone.replace('Foot','ToeBase')].y+.02-v.co.y)/.04)) if toe else 0
                g.add([v.index],1-k,'REPLACE')
                if k:toe.add([v.index],k,'REPLACE')
        old.append((x['name'],im,n))
of=lambda f:[n for name,im,n in old if f(name,im)]
headim=next(im for name,im,_ in old if name.startswith('head'))
# ---- the new clothes, from MakeHuman's own suit
for g in list(o.vertex_groups):g.name=g.name.split(':')[-1]
for d in('Left','Right'):      # the hand is one bone here
    to=o.vertex_groups[d+'Hand']
    for g in [g for g in o.vertex_groups if g.name.startswith(d+'Hand') and g.name!=d+'Hand']:
        for v in o.data.vertices:
            for x in v.groups:
                if x.group==g.index and x.weight>0:to.add([v.index],x.weight,'ADD')
        o.vertex_groups.remove(g)
neck,hip,foot=JO['Neck'].z,JO['Hips'].z,JO['LeftFoot'].z
top=max(v.co.z for n in of(lambda n,i:n.startswith('foot')) for v in n.data.vertices)
def cloth(name,lowest,highest,keep,out,smooth):
    n=o.copy();n.data=o.data.copy();n.name=name;n.modifiers.clear();n.parent=None;sc.collection.objects.link(n);b=bmesh.new();b.from_mesh(n.data)
    bmesh.ops.delete(b,geom=[f for f in b.faces if f.material_index!=1 or not keep(f.calc_center_median())],context='FACES');bmesh.ops.delete(b,geom=[v for v in b.verts if not v.link_faces],context='VERTS')
    for z,up in((lowest,1),(highest,-1)):bmesh.ops.bisect_plane(b,geom=b.verts[:]+b.edges[:]+b.faces[:],plane_co=(0,0,z),plane_no=(0,0,up),clear_inner=True)      # straight hems
    for _ in range(smooth):bmesh.ops.smooth_vert(b,verts=[v for v in b.verts if not v.is_boundary],factor=.5,use_axis_x=True,use_axis_y=True,use_axis_z=True)     # cloth, not skin
    b.normal_update()
    for v in b.verts:v.co+=v.normal*out(v.co)
    b.to_mesh(n.data);b.free();return n
wr=JO['LeftHand'];far=lambda c:(Vector((abs(c.x),c.y,c.z))-wr).dot((wr-JO['LeftForeArm']).normalized())<.05
hi={'jacket':cloth('hi_jacket',hip,neck+.05,far,lambda c:(.022 if abs(c.x)<.2 else .014) if c.z<neck else .008,10),'pants':cloth('hi_pants',top-.05,hip+.07,lambda c:abs(c.x)<.3,lambda c:.013,4)}
low={}
for k,n in(('jacket',JACKET),('pants',PANTS)):
    c=hi[k].copy();c.data=hi[k].data.copy();c.name='lo_'+k;sc.collection.objects.link(c);mirrored(c,n,hi[k]);soften(c,hi[k]);low[k]=c;print(k,tris(c))
# the neck goes on down into the collar
for name,im,n in old:
    if im!=headim or not name.startswith('body'):continue
    ring=sorted(n.data.vertices,key=lambda v:v.co.z)[:8];mid=sum((v.co for v in ring),Vector())/8
    top_=np.array([v.co for v in low['jacket'].data.vertices if v.co.z>neck+.04]);c=(top_.min(0)+top_.max(0))/2;k=.75*(np.ptp(top_[:,:2],0)/np.ptp([v.co.xy for v in ring],0));c[1]+=.004
    for v in ring:v.co=Vector((c[0]+(v.co.x-mid.x)*min(1,k[0]),c[1]+(v.co.y-mid.y)*min(1,k[1]),neck+.01))
paint={'jacket':of(lambda n,i:n.startswith('arm') or n=='body_Cube' and i!=headim),'pants':of(lambda n,i:n.startswith(('hips','leg')))}
# ---- paint
q=sc.world.node_tree.nodes['Background'];q.inputs[0].default_value=(1,1,1,1);q.inputs[1].default_value=1.
for x in bpy.data.objects:
    if x.type=='LIGHT':x.hide_render=True
sc.cycles.samples=48;sc.render.film_transparent=True;sc.view_settings.view_transform='Standard';sc.render.image_settings.file_format='PNG';sc.render.image_settings.color_mode='RGBA'
cam=sc.camera;cam.data.clip_end=100;sheet=np.zeros((SIZE,SIZE,3));tmp=tempfile.mkdtemp();y=0;cells={}
for k in('jacket','pants'):
    vs=np.array([v.co for v in low[k].data.vertices]);lo_,hi_=vs.min(0),vs.max(0);s=min(256/(hi_[0]-lo_[0]+.01),256/(hi_[2]-lo_[2]+.01));h=256
    for side in(0,1):
        for x in bpy.data.objects:
            if x.type=='MESH':x.hide_render=x not in paint[k]
        c=(lo_+hi_)/2;d=-1 if side==0 else 1;cam.location=(c[0],d*20,c[2]);cam.rotation_euler=Vector((0,-d,0)).to_track_quat('-Z','Y').to_euler();cam.data.ortho_scale=256/s
        sc.render.resolution_x=sc.render.resolution_y=256;f=f'{tmp}/{k}{side}.png';sc.render.filepath=f;bpy.ops.render.render(write_still=True)
        im=np.asarray(Image.open(f).convert('RGBA')).astype(float)/255;sheet[y:y+256,side*256:side*256+256]=spread(im[...,:3].copy(),im[...,3]>.9);cells[k,side]=(side*256,y,c,s)
    me=low[k].data
    for u in list(me.uv_layers):me.uv_layers.remove(u)
    uv=me.uv_layers.new(name='UVMap').data
    for p in me.polygons:
        side=0 if p.normal.y<0 else 1;X,Y,c,s=cells[k,side]
        for li in p.loop_indices:
            v=me.vertices[me.loops[li].vertex_index].co;uv[li].uv=((X+128+(v.x-c[0])*s*(1 if side==0 else -1))/SIZE,1-(Y+128-(v.z-c[2])*s)/SIZE)
    y+=256
imgs.append(Image.fromarray((np.clip(sheet,0,1)*255).astype('u1')));cloth_im=len(imgs)-1
for k in low:low[k].data.materials.clear();low[k].data.materials.append(material(cloth_im));[setattr(p,'material_index',0) for p in low[k].data.polygons]
# ---- write: the names are what the game dyes and lights the parts by
parts=[('body_Cube','Body_Material',cloth_im,[low['jacket']]),('leg.hi.l_Cube','Body_Material',cloth_im,[low['pants']]),
    ('head_Cube','Head_Material',headim,of(lambda n,i:i==headim)),('hand_Cube','BootAndSkin_Material',None,of(lambda n,i:n.startswith('hand'))),('foot.l_Cube','BootAndSkin_Material',None,of(lambda n,i:n.startswith('foot')))]
buf=bytearray();views=[];accs=[]
def put(b,target=None):
    while len(buf)%4:buf.append(0)
    v={'buffer':0,'byteOffset':len(buf),'byteLength':len(b)}
    if target:v['target']=target
    buf.extend(b);views.append(v);return len(views)-1
kept={}
def keep(i):
    if i in kept:return kept[i]
    a=dict(j['accessors'][i]);v=j['bufferViews'][a['bufferView']];assert 'byteStride' not in v
    n={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}[a['type']]*{5120:1,5121:1,5122:2,5123:2,5125:4,5126:4}[a['componentType']]*a['count'];at=v.get('byteOffset',0)+a.pop('byteOffset',0)
    a['bufferView']=put(bytes(raw[at:at+n]));accs.append(a);kept[i]=len(accs)-1;return kept[i]
for an in j['animations']:
    for s in an['samplers']:s['input']=keep(s['input']);s['output']=keep(s['output'])
skin['inverseBindMatrices']=keep(skin['inverseBindMatrices'])
def new(a,ct,ty,target,mm=False):
    d={'bufferView':put(a.tobytes(),target),'componentType':ct,'count':len(a),'type':ty}
    if mm:d['min'],d['max']=a.min(0).tolist(),a.max(0).tolist()
    accs.append(d);return len(accs)-1
where={};images=[]
def use(im):
    if im not in where:f=io.BytesIO();imgs[im].save(f,'PNG',optimize=True);images.append({'bufferView':put(f.getvalue()),'mimeType':'image/png','name':{cloth_im:'BodyTexture',headim:'HeadTexture'}.get(im,'BootsAndSkinTexture')});where[im]=len(images)-1
    return where[im]
meshes=[];materials=[];nodes=[];total=0
bpy.context.view_layer.update()
for name,mname,im,obs in parts:
    rows=[]
    for n in obs:
        me=n.data;me.calc_loop_triangles();uv=me.uv_layers.active.data;cn=me.corner_normals;gn={g.index:g.name for g in n.vertex_groups}
        for t in me.loop_triangles:
            for li,vi in zip(t.loops,t.vertices):
                v=me.vertices[vi];w=sorted(((g.weight,idx[gn[g.group]]) for g in v.groups if gn[g.group] in idx and g.weight>.01),reverse=True)[:4];s=sum(a for a,_ in w);w=[(a/s,b) for a,b in w]+[(0,0)]*(4-len(w));q=cn[li].vector
                rows.append([v.co.x/K,v.co.z/K,-v.co.y/K,round(q.x,2),round(q.z,2),round(-q.y,2),uv[li].uv[0],1-uv[li].uv[1],*[b for _,b in w],*[a for a,_ in w]])
        if im is None:im=next(i for _,i,x in old if x is n)
    R,inv=np.unique(np.round(np.array(rows),7),axis=0,return_inverse=True);inv=inv.ravel();N=R[:,3:6]/np.linalg.norm(R[:,3:6],axis=1)[:,None];total+=len(rows)//3
    mi=next((i for i,m in enumerate(materials) if m['name']==mname),None)
    if mi is None:materials.append({'name':mname,'pbrMetallicRoughness':{'baseColorTexture':{'index':use(im)},'metallicFactor':0,'roughnessFactor':.9}});mi=len(materials)-1
    at={'POSITION':new(R[:,:3].astype('<f4'),5126,'VEC3',34962,True),'NORMAL':new(N.astype('<f4'),5126,'VEC3',34962),'TEXCOORD_0':new(R[:,6:8].astype('<f4'),5126,'VEC2',34962),'JOINTS_0':new(R[:,8:12].astype('u1'),5121,'VEC4',34962),'WEIGHTS_0':new(R[:,12:].astype('<f4'),5126,'VEC4',34962)}
    meshes.append({'name':name,'primitives':[{'attributes':at,'indices':new(inv.reshape(-1,1).astype('<u2'),5123,'SCALAR',34963),'material':mi}]});nodes.append({'name':name,'mesh':len(meshes)-1,'skin':0});print(name,len(rows)//3)
print('total',total);assert total<=1000
# the old pieces become empty places in the node list, so that no clip or joint has to be renumbered
home=par[next(i for i,x in enumerate(j['nodes']) if x['name']=='body_Cube')];first=[i for i,x in enumerate(j['nodes']) if 'mesh' in x]
for i in first:j['nodes'][par[i]]['children'].remove(i)
for x in j['nodes']:
    if x.get('children')==[]:del x['children']
for i,n in zip(first,nodes):
    j['nodes'][i]=n;j['nodes'][home].setdefault('children',[]).append(i)
spare=set(first[len(nodes):]);new_at={};out=[]
for i,x in enumerate(j['nodes']):
    if i not in spare:new_at[i]=len(out);out.append(x)
for x in out:
    if 'children' in x:x['children']=[new_at[c] for c in x['children']]
skin['joints']=[new_at[n] for n in skin['joints']]
if 'skeleton' in skin:skin['skeleton']=new_at[skin['skeleton']]
for an in j['animations']:
    an['channels']=[c for c in an['channels'] if c['target'].get('node') in new_at]
    for c in an['channels']:c['target']['node']=new_at[c['target']['node']]
for s in j['scenes']:s['nodes']=[new_at[n] for n in s['nodes']]
j['nodes']=out;j['skins']=[skin];j.update(meshes=meshes,materials=materials,images=images,textures=[{'sampler':0,'source':i} for i in range(len(images))],samplers=[{'magFilter':9729,'minFilter':9987}],accessors=accs,bufferViews=views)
while len(buf)%4:buf.append(0)
j['buffers']=[{'byteLength':len(buf)}];s=json.dumps(j,separators=(',',':')).encode();s+=b' '*(-len(s)%4)
open(OUT,'wb').write(struct.pack('<4sII',b'glTF',2,28+len(s)+len(buf))+struct.pack('<I4s',len(s),b'JSON')+s+struct.pack('<I4s',len(buf),b'BIN\0')+bytes(buf));print('bytes',28+len(s)+len(buf),'joints',len(jn),'anims',len(j['animations']))
