import json,struct,sys,numpy as np
def load(p):
    b=open(p,'rb').read();n=struct.unpack('<I',b[12:16])[0];j=json.loads(b[20:20+n]);return j,b[28+n:]
CT={5120:'i1',5121:'u1',5122:'<i2',5123:'<u2',5125:'<u4',5126:'<f4'};NC={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}
def acc(j,d,i):
    a=j['accessors'][i];v=j['bufferViews'][a['bufferView']];t=np.dtype(CT[a['componentType']]);c=NC[a['type']]
    o=v.get('byteOffset',0)+a.get('byteOffset',0);s=v.get('byteStride') or t.itemsize*c
    r=np.lib.stride_tricks.as_strided(np.frombuffer(d,t,offset=o,count=((a['count']-1)*s+t.itemsize*c)//t.itemsize) if s%t.itemsize==0 else None,(a['count'],c),(s,t.itemsize)).copy()
    if a.get('normalized'): r=r/np.iinfo(t).max
    return r

# KORI's proportions on the shared skeleton: longer legs, a shorter torso and narrower shoulders. Every bone keeps its
# direction, and the neck, arms and feet their height, so clips, eyes and hands still fit. Done once: the file remembers it.
LEGS,SHOULDERS=1.085,.9
def styled(j):return j.get('asset',{}).get('extras',{}).get('kori_proportions',False)
def restyle(J,up):     # J: joint -> rest place, up: the axis that points up
    N={k:np.array(p,float) for k,p in J.items()};O={k:np.array(p,float) for k,p in J.items()}
    rise=(O['LeftUpLeg'][up]-O['LeftFoot'][up])*(LEGS-1);squash=(O['Neck'][up]-O['Hips'][up]-rise)/(O['Neck'][up]-O['Hips'][up])
    N['Hips'][up]+=rise
    for a,b in(('Hips','Spine'),('Spine','Spine1'),('Spine1','Spine2'),('Spine2','Neck')):N[b]=N[a]+(O[b]-O[a])*squash
    for d in('Left','Right'):
        c=(O[d+'Shoulder']-O['Spine2'])*squash;c[0]*=SHOULDERS/squash;N[d+'Shoulder']=N['Spine2']+c
        N[d+'Shoulder'][up]=O[d+'Shoulder'][up]
        N[d+'Arm']=N[d+'Shoulder']+(O[d+'Arm']-O[d+'Shoulder'])*[SHOULDERS if i==0 else 1 for i in range(3)]
        for a,b in(('Arm','ForeArm'),('ForeArm','Hand')):N[d+b]=N[d+a]+O[d+b]-O[d+a]
        N[d+'UpLeg']=N['Hips']+O[d+'UpLeg']-O['Hips']
        for a,b in(('UpLeg','Leg'),('Leg','Foot')):N[d+b]=N[d+a]+(O[d+b]-O[d+a])*LEGS
        for a,b in(('Foot','ToeBase'),('ToeBase','Toe_End')):N[d+b]=N[d+a]+O[d+b]-O[d+a]
    shift=N['Neck']-O['Neck']
    for k in('Head','HeadTop_End'):N[k]=O[k]+shift
    return N,N['Hips'][up]/O['Hips'][up]
