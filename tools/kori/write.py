# Run: python3 tools/kori/write.py demo/models/kori.glb low.blend demo/models/kori.glb
# Writes the game's kori.glb: the old file's skeleton and clips, untouched, with the new mesh and extra bones.
import sys,os;sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from scene import *
from glb import load as gl,acc,styled,restyle
import json,struct,io
from PIL import Image,ImageFilter
OLD,BLEND,OUT=sys.argv[1:4];FITTED='fitted' in sys.argv[4:]     # fitted: an outfit to put on the same skeleton (Outfits.cs), so without the clips
U=.62
bpy.ops.wm.open_mainfile(filepath=os.path.abspath(BLEND));arm=bpy.data.objects['KORI']
g3=lambda v:np.array([v[0],v[2],-v[1]])
j,raw=gl(OLD);raw=bytes(raw)
if FITTED:j['animations']=[]
skin=j['skins'][0];jn=[j['nodes'][n]['name'].split(':')[-1] for n in skin['joints']]
ib=acc(j,raw,skin['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1).astype(float);W0={n:np.linalg.inv(m) for n,m in zip(jn,ib)}
idx={n:k for k,n in enumerate(jn)};nodeof={n:i for n,i in zip(jn,skin['joints'])}
hips=1.
if not styled(j):
    N,hips=restyle({n:m[:3,3] for n,m in W0.items()},1);par={c:i for i,x in enumerate(j['nodes']) for c in x.get('children',[])};of={i:n for n,i in nodeof.items()}
    for n in jn:W0[n][:3,3]=N[n]
    for n in jn:
        p=of.get(par.get(nodeof[n]));M=(np.linalg.inv(W0[p]) if p else np.eye(4))@W0[n];j['nodes'][nodeof[n]]['translation']=M[:3,3].tolist()
    j.setdefault('asset',{}).setdefault('extras',{})['kori_proportions']=True
# drop the old mesh, material and image; keep only what clips and bind matrices use
from collections import OrderedDict
buf=bytearray();views=[];accs=[]
def put(b,target=None):
    while len(buf)%4:buf.append(0)
    v={'buffer':0,'byteOffset':len(buf),'byteLength':len(b)}
    if target:v['target']=target
    buf.extend(b);views.append(v);return len(views)-1
remap={}
def keep(i,rise=1.):   # rise: the hips of a clip go up with the longer legs
    if (i,rise) in remap:return remap[i,rise]
    a=dict(j['accessors'][i]);data=acc(j,raw,i)
    if rise!=1.:
        data=data*np.array([1,rise,1],'f4')
        for k in('min','max'):
            if k in a:a[k]=getattr(data,k)(0).tolist()
    if a.get('normalized'):data=np.round(data*np.iinfo({5120:'i1',5121:'u1',5122:'i2',5123:'u2'}[a['componentType']]).max)
    data=data.astype({5120:'i1',5121:'u1',5122:'<i2',5123:'<u2',5125:'<u4',5126:'<f4'}[a['componentType']])
    a['bufferView']=put(data.tobytes());a.pop('byteOffset',None);accs.append(a);remap[i,rise]=len(accs)-1;return remap[i,rise]
for an in j['animations']:
    moves={c['sampler'] for c in an['channels'] if c['target']['path']=='translation'}
    for k,s in enumerate(an['samplers']):s['input']=keep(s['input']);s['output']=keep(s['output'],hips if k in moves else 1.)
def newacc(arr,ct,ty,target=None,mm=False,norm=False):
    a={'bufferView':put(arr.tobytes(),target),'componentType':ct,'count':len(arr),'type':ty}
    if mm:a['min']=arr.min(0).tolist();a['max']=arr.max(0).tolist()
    if norm:a['normalized']=True
    accs.append(a);return len(accs)-1
# extra bones: world axes at rest, so springs and finger poses are easy to reason about
for b in arm.data.bones:
    n=b.name.split(':')[-1]
    if n in idx:continue
    M=np.eye(4);M[:3,3]=g3(b.head_local)/U;p=b.parent.name.split(':')[-1];L=np.linalg.inv(W0[p])@M
    R=Matrix([list(r) for r in L[:3,:3]]);sc=np.linalg.norm(L[:3,:3],axis=0);R=Matrix([[L[r][c]/sc[c] for c in range(3)] for r in range(3)]);q=R.to_quaternion()
    nd={'name':b.name if ':' in b.name else b.name,'translation':L[:3,3].tolist(),'rotation':[q.x,q.y,q.z,q.w]}
    if abs(sc-1).max()>1e-4:nd['scale']=sc.tolist()
    j['nodes'].append(nd);k=len(j['nodes'])-1;j['nodes'][nodeof[p]].setdefault('children',[]).append(k)
    nodeof[n]=k;W0[n]=M;idx[n]=len(jn);jn.append(n);skin['joints'].append(k)
skin['inverseBindMatrices']=newacc(np.array([np.linalg.inv(W0[n]).T for n in jn],'<f4').reshape(-1,16),5126,'MAT4')
# clothes texture, in the cells that CombatDummy dyes by class
CELL={'coat':(0,0,576,512),'sleeve':(0,512,256,288),'leg':(256,512,256,512),'shirt':(512,512,192,256),'boot':(704,448,320,256),'skin':(896,704,128,128),'lapel':(0,960,256,64)}
rng=np.random.default_rng(4);img=np.zeros((1024,1024,3))+.5
def fill(c,col,noise,weave=0):
    x,y,w,h=CELL[c];n=rng.random((h,w));a=1+(n-.5)*noise
    big=np.asarray(Image.fromarray((rng.random((h//32+2,w//32+2))*255).astype('u1')).resize((w,h),Image.BICUBIC))/255-.5;a=a+big*noise*1.4
    if weave:yy,xx=np.mgrid[0:h,0:w];a+=weave*(((xx+yy)%4<2)-.5)
    img[y:y+h,x:x+w]=np.array(col)*a[...,None]
fill('coat',(.78,.785,.78),.05,.012);fill('sleeve',(.78,.785,.78),.05);fill('lapel',(.68,.69,.69),.05);fill('shirt',(.36,.39,.45),.10,.05);fill('leg',(.17,.175,.20),.16,.05);fill('boot',(.12,.115,.115),.18);fill('skin',(.945,.835,.775),.02)
x,y,w,h=CELL['coat']
for yy in(int(h*.49),):img[yy:yy+2,x:x+w]*=.93          # waist seam
img[h-10:h-8,x:x+w]*=.9                                 # hem stitch
for xx in(int(w*.25),int(w*.75)):img[y:y+h,xx:xx+2]*=.94  # side seams
def png(a):f=io.BytesIO();a.save(f,'PNG',optimize=True);return f.getvalue()
images=[];textures=[];mats=[]
def tex(b,mime):images.append({'bufferView':put(b),'mimeType':mime});textures.append({'sampler':0,'source':len(images)-1});return len(textures)-1
def cloth():mats.append({'name':'KORICloth','pbrMetallicRoughness':{'baseColorTexture':{'index':tex(png(Image.fromarray((np.clip(img,0,1)*255).astype('u1'))),'image/png')},'metallicFactor':0,'roughnessFactor':.85}})
prims={}
def add(key,P,N,T,J,W):
    q=prims.setdefault(key,[[],[],[],[],[]]);[a.append(b) for a,b in zip(q,(P,N,T,J,W))]
dg=bpy.context.evaluated_depsgraph_get()
rest(arm)
def cellof(o,mn):
    return {'Skin':'skin','Shirt':'shirt','Pants':'leg','Boot':'boot','Coat':'coat','Trim':'lapel'}.get(mn.split('.')[0])
imgs={}
for o in arm.children_recursive:
    if o.type!='MESH':continue
    for m in o.modifiers:
        if m.type=='ARMATURE':m.show_viewport=False
    bpy.context.view_layer.update();e=o.evaluated_get(bpy.context.evaluated_depsgraph_get());me=e.data;me.calc_loop_triangles()
    names={g.index:g.name.split(':')[-1] for g in o.vertex_groups};MW=o.matrix_world;NM=MW.to_3x3().inverted().transposed()
    VJ=np.zeros((len(me.vertices),4),int);VW=np.zeros((len(me.vertices),4))
    for v in me.vertices:
        l=sorted(((g.weight,idx[names[g.group]]) for g in v.groups if g.group in names and g.weight>0),reverse=True)[:4]
        t=sum(a for a,_ in l) or 1
        if not l:l=[(1,idx['Hips'])];t=1
        for k,(a,b) in enumerate(l):VJ[v.index,k]=b;VW[v.index,k]=a/t
    uvl=me.uv_layers.active.data if me.uv_layers.active else None;cn=me.corner_normals
    for tr in me.loop_triangles:
        mt=me.materials[tr.material_index] if me.materials else None;c=cellof(o,mt.name);key='cloth' if c else mt.name
        if key!='cloth':imgs.setdefault(key,mt)
        for li,vi in zip(tr.loops,tr.vertices):
            p=MW@me.vertices[vi].co;n=(NM@cn[li].vector).normalized()
            if c:
                X,Y,WW,HH=CELL[c]
                if c=='coat':u=(math.atan2(p.x,p.y-.03)/(2*math.pi)+.5);vv=(1.5-p.z)/1.1
                else:u=(p.x*1.3+p.y*.9)%1 if c!='skin' else .5+p.x*.3;vv=(1.6-p.z)*.62
                uv=((X+3+np.clip(u,0,1)*(WW-6))/1024,(Y+3+np.clip(vv,0,1)*(HH-6))/1024)
            else:uv=(uvl[li].uv[0],1-uvl[li].uv[1])
            add(key,g3(p)/U,g3(n),uv,VJ[vi],VW[vi])
P=[]
if 'cloth' in prims:cloth()       # the low model has one painted texture for everything instead
order=sorted(prims,key=lambda k:(k!='cloth',k))
for key in order:
    A=[np.array(a) for a in prims[key]];T=np.concatenate([np.round(A[0],5),np.round(A[1],2),np.round(A[2],5)],1);_,fi,inv=np.unique(T,axis=0,return_index=True,return_inverse=True);inv=inv.ravel()
    Q=[a[fi] for a in A];tri=inv.reshape(-1,3);tri=tri[(tri[:,0]!=tri[:,1])&(tri[:,1]!=tri[:,2])&(tri[:,0]!=tri[:,2])]
    if key!='cloth':
        mt=imgs[key];t=None
        for nd in mt.node_tree.nodes:
            if nd.type=='TEX_IMAGE' and nd.image:t=nd.image;break
        im=Image.fromarray((np.clip(np.array(t.pixels[:]).reshape(t.size[1],t.size[0],4)[::-1],0,1)*255).astype('u1'));im.thumbnail((1024,1024) if 'Hair' in key or 'Face_00_SKIN' in key or 'low' in key else (512,512));al=np.asarray(im)[...,3].min()<250
        md={'name':'KORICloth' if 'low' in key else 'KORI'+key.split('_')[-1]+str(len(mats)),'pbrMetallicRoughness':{'baseColorTexture':{'index':tex(png(im if al else im.convert('RGB')),'image/png')},'metallicFactor':0,'roughnessFactor':.8},'doubleSided':'HAIR' in key or 'low' in key}
        if al:md['alphaMode']='MASK' if 'HAIR' in key or 'SKIN' in key else 'BLEND'
        mats.append(md);mi=len(mats)-1
    else:mi=0
    ct=('<u2',5123) if len(fi)<65535 else ('<u4',5125)
    P.append({'attributes':{'POSITION':newacc(Q[0].astype('<f4'),5126,'VEC3',34962,True),'NORMAL':newacc(Q[1].astype('<f4'),5126,'VEC3',34962),'TEXCOORD_0':newacc(Q[2].astype('<f4'),5126,'VEC2',34962),'JOINTS_0':newacc(Q[3].astype('u1'),5121,'VEC4',34962),'WEIGHTS_0':newacc(Q[4].astype('<f4'),5126,'VEC4',34962)},'indices':newacc(tri.reshape(-1,1).astype(ct[0]),ct[1],'SCALAR',34963),'material':mi})
    print(key,mats[mi].get('alphaMode'),'verts',len(fi),'tris',len(tri))
mn=next(n for n in j['nodes'] if 'mesh' in n);j['meshes']=[{'name':'KORI','primitives':P}];mn['mesh']=0
j['materials']=mats;j['images']=images;j['textures']=textures;j['samplers']=[{'magFilter':9729,'minFilter':9987}];j['accessors']=accs;j['bufferViews']=views
while len(buf)%4:buf.append(0)
j['buffers']=[{'byteLength':len(buf)}]
if not j['animations']:del j['animations']
s=json.dumps(j,separators=(',',':')).encode();s+=b' '*(-len(s)%4)
open(OUT,'wb').write(struct.pack('<4sII',b'glTF',2,28+len(s)+len(buf))+struct.pack('<I4s',len(s),b'JSON')+s+struct.pack('<I4s',len(buf),b'BIN\0')+bytes(buf))
print('joints',len(jn),'anims',len(j.get('animations',[])),'bytes',28+len(s)+len(buf),mn)
