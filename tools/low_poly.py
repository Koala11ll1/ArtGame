"""Run from repository root with Python 3, numpy and scipy. Local axes: right, forward, up."""
import json,struct,random
from pathlib import Path
from math import sin,cos,pi
from itertools import product
from collections import defaultdict
import numpy as np
from scipy.spatial import ConvexHull
from scipy.spatial.transform import Rotation
random.seed(26)
W,V,D,M,S,K,G,T,C,R,H,A,L,F,U,E,N,P,I='wood wood_dark metal_dark metal steel rubber brass metal_tan stone rocket_tip sandbag cloth window flame uniform cloth2 dark parchment enamel'.split()
colors='925e39 503425 292f33 566242 929998 16191b d9a347 897347 78716b 962d24 92805b 345c8c ffb242 ff7722 445238 e4dabf 08090c dbc48e c8c5ae'.split()
pal=dict(zip([W,V,D,M,S,K,G,T,C,R,H,A,L,F,U,E,N,P,I],colors))
parts={};data=defaultdict(list); sides=(-1,1)
def part(name):
 parts[name]=dict(data);data.clear()
def save(name,gun=False):
 if data:part(name)
 out=Path('game/assets')/('weapons' if gun else 'props/garrison')
 out.mkdir(exist_ok=True)
 doc=dict(asset={'version':'2.0'},scene=0,scenes=[{'nodes':list(range(len(parts)))}],nodes=[],meshes=[],materials=[],accessors=[],bufferViews=[])
 buf=bytearray();used=[]
 def acc(v):
  a=np.asarray(v,dtype='<f4');j=len(doc['accessors'])
  doc['bufferViews'].append(dict(buffer=0,byteOffset=len(buf),byteLength=a.nbytes))
  doc['accessors'].append(dict(bufferView=j,componentType=5126,count=len(a),type='VEC'+str(a.shape[1]),min=a.min(0).tolist(),max=a.max(0).tolist()))
  buf.extend(a.tobytes());return j
 for key,group in parts.items():
  prim=[]
  for c,arrays in group.items():
   if c not in used:
    used.append(c);rgb=[(v/255)**2.2 for v in bytes.fromhex(pal[c])]
    doc['materials'].append(dict(name=c,pbrMetallicRoughness=dict(baseColorFactor=rgb+[1],metallicFactor=.65 if c in [D,S,G] else .15 if c in [M,T] else 0,roughnessFactor=.42 if c in [D,S,G] else .79),emissiveFactor=rgb if c in [F,L] else [0]*3))
   v=np.concatenate(arrays)[:,:,[0,2,1]]*[1,1,-1]
   n=np.cross(v[:,1]-v[:,0],v[:,2]-v[:,0]);mag=np.linalg.norm(n,axis=1);ok=mag>1e-10
   v=v[ok];n=n[ok]/mag[ok,None];axis=np.abs(n).argmax(1)
   uv=np.stack([np.where((axis==0)[:,None],v[:,:,2],v[:,:,0]),np.where((axis==1)[:,None],v[:,:,2],v[:,:,1])],2)
   prim.append(dict(material=used.index(c),attributes=dict(POSITION=acc(v.reshape(-1,3)),NORMAL=acc(n.repeat(3,0)),TEXCOORD_0=acc(uv.reshape(-1,2)))))
  doc['nodes'].append(dict(name=key,mesh=len(doc['meshes'])));doc['meshes'].append(dict(name=key,primitives=prim))
 doc['buffers']=[dict(byteLength=len(buf))];j=json.dumps(doc,separators=(',',':')).encode();j+=b' '*(-len(j)%4)
 (out/(name+'.glb')).write_bytes(struct.pack('<4s4I',b'glTF',2,28+len(buf)+len(j),len(j),0x4e4f534a)+j+struct.pack('<2I',len(buf),0x004e4942)+buf)
 parts.clear()
def box(c,x,y,z,w,d,h,a=0,b=0,t=0,r=.014):
 size=np.array([w,d,h])/2;r=min(r,min(size)*.67)
 v=np.array(list(product(sides,repeat=3)))
 v=(v[:,None,:]*(size-r+np.eye(3)*r)).reshape(-1,3) if r else v*size
 hull=ConvexHull(v);f=v[hull.simplices]
 flip=(np.cross(f[:,1]-f[:,0],f[:,2]-f[:,0])*hull.equations[:,:3]).sum(1)<0
 f[flip]=f[flip,::-1]
 data[c].append(f@Rotation.from_euler('xyz',[a,b,t]).as_matrix().T+[x,y,z])
def tube(c,p,q,r,end=None,n=12,hole=0):
 u=np.subtract(q,p);u=u/np.linalg.norm(u);v=np.cross(u,[0,0,1] if abs(u[2])<.9 else [1,0,0]);v/=np.linalg.norm(v)
 angles=np.arange(n)[:,None]*2*pi/n;circle=np.cos(angles)*v+np.sin(angles)*np.cross(u,v)
 loops=[p+circle*r,q+circle*(r if end==None else end),q+circle*hole,p+circle*hole]
 for i in range(4):
  if i==2 and not hole:continue
  l,m=loops[i],loops[(i+1)%4]
  for tri in [(l,np.roll(l,-1,0),m),(np.roll(l,-1,0),np.roll(m,-1,0),m)]:data[c].append(np.stack(tri,1))
def post(c,x,y,z,h,r,*args,**kw):tube(c,(x,y,z),(x,y,z+h),r,*args,**kw)
def bar(c,x,y,z,l,r,*args,**kw):tube(c,(x,y,z),(x+l,y,z),r,*args,**kw)
def front(c,x,y,z,l,r,*args,**kw):tube(c,(x,y,z),(x,y+l,z),r,*args,**kw)
