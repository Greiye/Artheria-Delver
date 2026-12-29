# Shared by the scripts that make a game model out of a detailed one: fewer triangles, weights, shading and painting
from scene import *
import bmesh
from mathutils.kdtree import KDTree
def apply(o,**kw):
    m=o.modifiers.new('m',kw.pop('type'))
    for k,v in kw.items():setattr(m,k,v)
    bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=m.name)
def tris(o):return sum(len(p.vertices)-2 for p in o.data.polygons)
def weld(o,d=1e-4):
    b=bmesh.new();b.from_mesh(o.data);bmesh.ops.remove_doubles(b,verts=b.verts,dist=d);bmesh.ops.triangulate(b,faces=b.faces);b.to_mesh(o.data);b.free()
def reduce(o,n,sym=False):
    weld(o)
    for _ in range(6):
        t=tris(o)
        if t<=n:break
        apply(o,type='DECIMATE',ratio=n/t*.995,use_collapse_triangulate=True,use_symmetry=sym,symmetry_axis='X')
def mirrored(o,n,src):   # one half is reduced and the other is its mirror image
    weld(o);b=bmesh.new();b.from_mesh(o.data);bmesh.ops.bisect_plane(b,geom=b.verts[:]+b.edges[:]+b.faces[:],plane_co=(0,0,0),plane_no=(1,0,0),clear_inner=True);b.to_mesh(o.data);b.free()
    for _ in range(8):
        t=tris(o)
        if t<=n//2:break
        apply(o,type='DECIMATE',ratio=n/2/t*.99,use_collapse_triangulate=True)
    b=bmesh.new();b.from_mesh(o.data)
    for v in b.verts:
        if v.co.x<.022 and v.is_boundary:v.co.x=0
    b.to_mesh(o.data);b.free();o.vertex_groups.clear()
    apply(o,type='MIRROR',use_mirror_merge=True,merge_threshold=.002);weld(o);near_weights(o,src)
def near_weights(o,src):    # each point takes the bones of the closest point of the detailed part
    for g in src.vertex_groups:
        if g.name not in o.vertex_groups:o.vertex_groups.new(name=g.name)
    kd=KDTree(len(src.data.vertices));[kd.insert(v.co,v.index) for v in src.data.vertices];kd.balance()
    for v in o.data.vertices:
        acc={}
        for _,i,d in kd.find_n(v.co,6):
            for g in src.data.vertices[i].groups:n=src.vertex_groups[g.group].name;acc[n]=acc.get(n,0)+g.weight/(d+1e-3)
        t=sum(acc.values()) or 1
        for n,w in acc.items():o.vertex_groups[n].add([v.index],w/t,'REPLACE')
def soften(o,src):
    kd=KDTree(len(src.data.vertices));[kd.insert(v.co,v.index) for v in src.data.vertices];kd.balance();o.data.update();N=[]
    for v in o.data.vertices:
        n=Vector()
        for _,i,d in kd.find_n(v.co,12):
            m=src.data.vertices[i].normal
            if m.dot(v.normal)>.2:n+=m
        N.append((n if n.length>.01 else v.normal).normalized())
    for p in o.data.polygons:p.use_smooth=True
    o.data.normals_split_custom_set_from_vertices(N)
def spread(a,m):   # colours run on past the edge, so that no background is picked up
    for _ in range(24):
        if m.all():break
        s=np.zeros_like(a);c=np.zeros(m.shape)
        for dy,dx in((0,1),(0,-1),(1,0),(-1,0)):
            r=np.roll(m,(dy,dx),(0,1));s+=np.roll(a,(dy,dx),(0,1))*r[...,None];c+=r
        n=~m&(c>0);a[n]=s[n]/c[n][:,None];m=m|n
    a[~m]=a[m].mean(0);return a
def join(objs,name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:o.select_set(True)
    bpy.context.view_layer.objects.active=objs[0];bpy.ops.object.join();objs[0].name=name;return objs[0]
