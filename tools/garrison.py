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
def roof(w,d,z,c):
 for s in sides:
  box(c,s*w/4,0,z+.125*w,.566*w,d,.085,b=s*.464)
  box(V,s*w/2,0,z,.1,d,.12)
  for y in sides:box(V,s*w/4,y*d/2,z+.125*w,.58*w,.085,.12,b=s*.464)
 box(V,0,0,z+.25*w,.13,d+.15,.14)
def legs(w,d,h,c=V):
 for x,y in product(sides,repeat=2):box(c,x*w/2,y*d/2,h/2,.095,.095,h)
def boards(w,d,z,n=5):
 for j in range(n):box(W,0,(j-(n-1)/2)*d/n,z,w,d/n-.009,.09)
def table(w=2,d=1,h=.85):
 legs(w-.22,d-.18,h-.04);boards(w,d,h-.045)
 for s in sides:box(V,0,s*(d/2-.095),h-.15,w-.15,.09,.16)
def shell(x,y,z):
 post(G,x,y,z,.04,.098);post(M,x,y,z+.04,.41,.09);post(T,x,y,z+.45,.15,.09,.027);post(R,x,y,z+.6,.04,.028,.01)
def lantern(x,y,z):
 post(L,x,y,z+.06,.32,.115,n=8)
 for k in (0,.37):post(D,x,y,z+k,.065,.16,n=8)
 post(D,x,y,z+.43,.11,.16,.04,n=8)
 for s in sides:post(D,x+s*.115,y,z,.42,.015,n=5)
 bar(G,x-.023,y,z+.595,.046,.078,hole=.054)
def rack(w,h,levels):
 legs(w,.55,h)
 for z in levels:boards(w+.14,.7,z,3)
 for s in sides:tube(V,(s*w/2,.29,.12),(-s*w/2,.29,h-.1),.035,n=5)
def cart(broken):
 boards(1.34,2,.63);legs(1.24,1.9,1.16)
 for s in sides:
  for j in range(3):
   if broken and s==1 and j>0:continue
   box(W,s*.65,0,.76+j*.16,.07,2,.145)
  box(V,s*.48,-1.47,.54,.11,1.87,.11,a=.23)
  for y in [-.63,.63]:
   if broken and s==1 and y<0:continue
   x=s*.789
   bar(D,x-.065,y,.535,.13,.535,n=20,hole=.456);bar(W,x-.05,y,.535,.1,.46,n=20,hole=.41)
   for k in range(5):box(V,x,y,.535,.06,.86,.055,a=k*pi/5,r=0)
   bar(G,x-.09,y,.535,.18,.094)
  bar(D,-.88,s*.63,.535,1.76,.054)
 if broken:
  for j in range(3):box(W,.82+j*.12,-.35,.35,.08,1.5,.12,a=.4,t=.22*j)
 else:
  for x,y in product(range(-2,3),range(-3,4)):shell(x*.224,y*.225,.676)
legs(3,2,2.4);roof(3.55,2.6,2.36,W)
for j in range(5):box(W,0,1,j*.22+.26,3,.09,.21)
for x in sides:
 for z in [.26,.62]:box(M,x*.95,.48,z,.94,.64,.34)
 for y in sides:tube(V,(x*1.5,y,1.62),(x*.67,y,2.69),.078,n=6)
save('ammo_shed')
roof(4.4,3.8,1.67,U)
for s in sides:
 box(U,2*s,0,.84,.065,3.76,1.68);box(U,s*1.37,-1.83,.84,1.26,.06,1.68)
 for j in range(8):box(U,s*(.13+.25*j),1.82,1.68+(7-j)*.062,.254,.065,.12+(7-j)*.125,r=0)
 for y in [-1.77,0,1.77]:
  tube(H,(s*2,y,1.79),(s*2.56,y,.03),.02,n=5);post(V,s*2.56,y,0,.25,.043)
 box(H,s*.73,-1.9,.86,.09,.1,1.74)
box(U,0,1.83,.84,4,.06,1.68);save('field_tent')
legs(1.44,.76,.32,D);box(M,0,0,.61,1.6,.9,.68,r=.08)
for x in [-.39,.39]:
 post(D,x,0,.93,.28,.28,.355);post(S,x,0,1.21,.04,.37);post(D,x,0,1.25,.1,.34,.06)
 box(D,x,-.463,.59,.56,.05,.38);box(G,x,-.507,.6,.23,.05,.047)
post(D,.65,.34,.92,1.32,.081);post(S,.65,.34,2.24,.088,.15,.063);save('kitchen')
for j in range(4):
 for k in range(16):
  a=(k+.5*(j%2))*pi/8;box(C,.985*sin(a),-.985*cos(a),.13+j*.26,.377,.32,.255,t=a,r=.026)
for s in sides:box(V,s*1.02,0,1.85,.16,.18,1.82)
roof(2.68,2,2.63,W);bar(V,-1.25,0,2.15,2.63,.091);box(D,1.37,0,1.98,.065,.07,.45);bar(W,1.37,0,1.8,.22,.046)
for j in range(9):bar(H,-.2+j*.045,0,2.15,.043,.122)
post(H,0,0,1.42,.73,.02);post(W,0,0,1.09,.34,.16,.213,hole=.135);post(D,0,0,1.36,.045,.214,hole=.18);post(N,0,0,.45,.04,.9,n=18);save('well')
box(V,0,0,1.93,.32,.32,3.86);box(W,.79,0,3.62,3.42,.23,.25)
for s in sides:
 box(V,0,s*.65,.12,.32,1.46,.24);tube(W,(0,s*1.29,.21),(0,0,1.83),.124,n=5)
tube(W,(0,0,1.62),(1.86,0,3.61),.129,n=6)
for i in range(17):
 z=3.48-i*.112
 if i%2:bar(D,2.17,0,z,.034,.081,hole=.049,n=8)
 else:front(D,2.19,-.02,z,.04,.081,hole=.049,n=8)
front(G,2.19,-.053,1.48,.106,.183,hole=.12);save('hoist')
cart(True);save('wreck')
def debris(n,w):
 for j in range(n):
  x=random.uniform(-w,w);y=random.uniform(-.52,.52)
  box(C,x,y,.105+.06*(j//8),random.uniform(.26,.64),.33,.24,.14,.12,j,r=.055)
debris(24,1);save('stone_heap')
legs(3,1.4,4.2)
for z in [1.85,3.65]:
 boards(3.28,1.58,z,6)
 for s in sides:tube(V,(s*1.5,.7,z-1.8),(-s*1.5,.7,z),.066,n=5)
for x in [-1.25,-.63]:box(V,x,-.79,1.97,.066,.09,3.94)
for j in range(12):box(W,-.94,-.79,.24+j*.31,.68,.069,.069)
save('scaffold')
legs(1.65,.42,1.83)
for z in [.38,1.28,1.68]:box(W,0,0,z,1.73,.14,.18)
for j in range(5):
 x=(j-2)*.31;post(V,x,-.13,.13,1.23,.04);box(S,x,-.13,1.44,.29,.107,.145 if j%2 else .26,b=.16)
save('tool_stand')
cart(False);save('shell_cart')
def chart(y,z,vertical):
 def patch(c,x,v,w,h,l,a=0):
  if vertical:box(c,x,y-l,z+v,w,.008,h,b=-a,r=0)
  else:box(c,x,y+v,z+l,w,h,.008,t=a,r=0)
 patch(P,0,0,1.3,.77,.006)
 for j in range(7):patch(H,(j-3)*.17,0,.006,.76,.011)
 for j in range(5):patch(H,0,(j-2)*.14,1.28,.006,.012)
 for j in range(8):
  patch(U,(j-3.5)*.135,.19*sin(j),.13,.062,.015,j)
  patch(R,(j-3.5)*.135,.12*cos(j),.034,.034,.021,.78)
table();chart(0,.85,False);lantern(.8,.19,.85);save('map_table')
box(M,0,0,.225,.69,.34,.45,r=.039);box(D,0,-.179,.227,.612,.036,.36)
for j in range(7):box(S,-.145,-.201,.11+.036*j,.202,.012,.014)
for x in [.061,.205]:front(G,x,-.246,.155,.066,.059)
box(L,.138,-.204,.309,.218,.019,.066)
post(D,-.26,.092,.45,1.13,.013,.006);box(V,0,0,.505,.36,.069,.073);save('radio')
for x in sides:
 for y in sides:post(D,.65*x,.39*y,0,.92,.034)
 for z in [.07,.9]:
  bar(D,-.65,x*.39,z,1.3,.04);front(D,.65*x,-.39,z,.78,.04)
box(M,0,0,.48,1.23,.69,.74,r=.08)
for j in range(9):box(D,-.237,-.36,.259+.055*j,.578,.045,.023)
box(T,.36,-.361,.51,.36,.06,.47)
for x in [.281,.44]:front(K,x,-.41,.4,.06,.061)
front(I,.36,-.411,.61,.06,.09);post(D,.43,.168,.82,.39,.066);save('generator')
def tripod(z):
 for j in range(3):tube(M,(.69*sin(j*2.094),.69*cos(j*2.094),.026),(0,0,z),.045)
 post(D,0,0,z-.2,.41,.09)
tripod(1.38)
for s in sides:box(M,s*.458,0,1.742,.074,.11,.603)
bar(M,-.47,0,1.5,.94,.068);front(M,0,-.27,1.99,.64,.452,.3,n=20)
front(D,0,-.34,1.99,.091,.475,n=20,hole=.405);front(L,0,-.313,1.99,.05,.418,n=20)
for j in [-1,0,1]:box(D,0,-.352,1.99+j*.19,.92 if not j else .81,.025,.02)
save('searchlight')
tripod(1.45)
for s in sides:
 front(T,s*.113,-.41,1.67,.88,.089,.129);front(D,s*.113,-.53,1.67,.15,.062);front(G,s*.113,.411,1.67,.08,.137,hole=.111)
bar(D,-.213,0,1.67,.426,.07);save('scope')
rack(1.55,1.74,[.15,.94])
for j in range(6):
 for z in [.197,.987]:shell((j-2.5)*.231,0,z)
save('shell_shelf')
box(M,0,0,.045,1.23,.68,.09)
for s in sides:
 box(M,0,s*.326,.17,1.24,.05,.33);box(M,s*.595,0,.17,.05,.658,.33)
box(T,0,.428,.604,1.22,.07,.63,a=-.29)
for j in range(3):
 x=(j-1)*.377;post(U,x,0,.09,.248,.18);post(D,x,0,.338,.046,.128);post(R,x,0,.384,.02,.048)
save('mine_case')
box(D,0,0,1,1.04,.59,2,r=.035)
for s in sides:
 box(M,s*.25,-.312,1,.48,.054,1.93)
 for j in range(5):box(D,s*.25,-.345,1.58+.053*j,.31,.025,.016)
 box(G,s*.076,-.36,1,.04,.063,.22)
save('locker')
table(2.12,.85,.66);box(I,0,0,.74,2,.81,.16,r=.05);box(H,.71,0,.893,.46,.74,.16,r=.052)
post(M,.86,.37,.66,1.64,.027);box(I,.29,.376,1.68,1.16,.061,.752)
for w,h in [(.15,.55),(.55,.15)]:box(R,.29,.332,1.68,w,.042,h)
save('aid_post')
for s in sides:
 bar(W,s*.345-.042,0,.474,.084,.474,n=18)
 bar(D,s*.387-.025,0,.474,.05,.124,hole=.053)
for j in range(12):bar(K,-.318+j*.053,0,.474,.051,.34,n=16)
save('reel')
legs(2,.92,2.1,D)
for z in [.4,1.46]:
 box(V,0,0,z,2.11,1.04,.124);box(H,0,0,z+.147,2,.949,.17,r=.05);box(U,-.355,0,z+.243,1.34,.957,.061);box(I,.714,0,z+.309,.42,.8,.163,r=.052)
for x in [-.84,-.38]:post(D,x,-.55,0,2,.028)
for j in range(6):bar(D,-.84,-.55,.29+j*.303,.46,.027)
save('bunk')
table(2.55,1.08)
for x,y in product([-.8,0,.8],[-.29,.29]):
 post(I,x,y,.851,.028,.123,.158);post(S,x+.222,y,.851,.141,.054,hole=.041)
save('mess_table')
table(2.22,.44,.49);box(V,0,0,.219,2.07,.084,.085);save('bench')
box(W,0,0,.344,1.24,.685,.654,r=.073)
for x in [-.5,.5]:box(D,x,0,.34,.103,.701,.679)
box(V,0,0,.47,1.266,.72,.045);box(G,0,-.37,.464,.161,.045,.196);front(D,0,-.398,.46,.031,.034);save('chest')
rack(1.83,2,[.13,.72,1.31,1.92])
for j in range(3):
 for k in range(3):
  x=(k-1)*.572;z=.39+j*.59;box([H,U,W][(j+k)%3],x,0,z,.532,.54,.42,r=.043)
  box(V,x,0,z,.078,.561,.432)
save('supplies')
box(N,0,.304,.63,1.8,.15,1.26)
for s in sides:
 for j in range(5):box(C,s*.843,0,.146+j*.292,.377,.786,.282,r=.028)
for j in range(5):box(C,(j-2)*.419,0,1.595,.409,.79,.27)
box(V,0,0,1.8,2.29,.95,.13)
for j in range(7):post(F,(j-3)*.16,0,.13,.43+.23*sin(j),.133,.008,n=6)
for s in sides:bar(V,-.68,s*.14,.12,1.36,.108)
save('hearth')
box(V,0,0,1.075,1.48,.65,2.15)
for j in range(8):box(W,(j-3.5)*.17,-.34,1.075,.164,.085,1.97)
for s in sides:
 for z in [.38,1.78]:box(D,s*.41,-.398,z,.655,.052,.082)
 front(G,s*.105,-.466,1.05,.081,.042)
box(W,0,0,2.18,1.645,.78,.131);save('wardrobe')
for j in range(3):box([H,U,I][j],0,0,.095+j*.178,.9,.57,.181,r=.059)
bar(U,-.41,0,.746,.82,.218)
for s in sides:bar(V,s*.24,0,.746,.051,.225)
box(U,.71,0,.351,.49,.48,.702,r=.077);box(H,.71,-.262,.31,.366,.136,.383,r=.034);save('packs')
box(V,0,0,.467,1.52,.089,.934);chart(-.045,.467,True);save('wall_chart')
table(2.29,1);box(V,.698,0,.402,.733,.826,.803)
for j in range(3):
 z=.166+.251*j;box(W,.698,-.43,z,.681,.083,.233);box(G,.698,-.49,z,.22,.076,.033)
for j in range(5):box(P,-.213,0,.859+j*.016,.531,.39,.013,t=.16*j)
lantern(-.87,.218,.85);save('desk')
lantern(0,0,0);post(D,0,0,.66,.23,.023);save('lantern')
box(D,0,.186,.24,.14,.08,.48);front(D,0,-.196,.148,.39,.036);post(V,0,-.184,0,.81,.053,.085)
post(D,0,-.184,.64,.242,.085,.157)
for j in range(5):post(F,.066*sin(j*1.257),-.184+.058*cos(j*1.257),.87,.369+.16*cos(j),.074,.004,n=5)
save('torch')
legs(.56,.56,.63,D);post(D,0,0,.52,.45,.308,.59,n=16);post(G,0,0,.93,.062,.6,n=16,hole=.51)
for j in range(11):post(F,.31*sin(j*2.4),.31*cos(j*2.4),.965,.419+.23*cos(j),.17,.008,n=6)
save('brazier')
post(D,0,0,0,3.54,.044);post(G,0,0,3.54,.24,.082,.002);bar(G,-.69,0,3.4,1.38,.034)
for s in sides:
 box(A,s*.284,-.055,2.48,.568,.053,1.81)
 box(E,s*.506,-.09,2.48,.042,.024,1.79)
 box(E,s*.158,-.093,2.38,.373,.027,.077,b=-.49*s)
box(E,0,-.09,2.86,.284,.032,.284,b=.785);save('standard')
bar(G,-1.15,0,2.53,2.3,.044)
for j in range(22):
 h=2.16+.31*sin(j*5.7);box(A if j not in [1,20] else G,(j-10.5)*.09,.038*sin(j),2.52-h/2,.095,.061,h,r=.007)
for j in range(3):box(G,0,-.112,1.05+j*.44,.347,.031,.347,b=.785)
save('tapestry')
for j in range(9):box(M,(j-4)*.188,0,1.26,.185,.132,2.52)
for z in [.26,1.27,2.26]:
 box(D,0,-.082,z,1.74,.073,.131)
 for j in range(9):front(S,(j-4)*.189,-.134,z,.031,.024,n=6)
front(G,.46,-.194,1.066,.093,.13,hole=.089);save('iron_door')
debris(12,.63);save('rubble')
for j in range(5):box(V,0,.186*j-.4,.129+j*.062,2.26-j*.179,.188,.18,b=.092,t=.38*sin(4*j))
save('broken_beams')
for j in range(9):
 x=random.uniform(-.7,.7);y=random.uniform(-.48,.48);a=j*2.4;q=(x+.39*cos(a),y+.39*sin(a),.068)
 tube(G,(x,y,.068),q,.067,.058,hole=.047);tube(G,(x,y,.068),(x-.026*cos(a),y-.026*sin(a),.068),.076)
save('casings')
for j in range(4):
 for k in range(4-j%2):box(H,(k-1.5+.5*(j%2))*.632,.041*cos(k),.111+j*.206,.647,.49,.223,t=.071*sin(j+k),r=.073)
save('sandwall')
# Weapon parts remain in the local coordinates used by WeaponRig.
def bolts(axis,p,r,count,size):
 for j in range(count):
  a=j*2*pi/count;x,y,z=p
  if axis=='x':bar(S,x-size/2,y+r*cos(a),z+r*sin(a),size,size,n=6)
  else:post(S,x+r*cos(a),y+r*sin(a),z,size,size,n=6)
for heavy in [False,True]:
 radius=.096 if heavy else .073
 n=8 if heavy else 16
 post(D,0,0,.002,.048,.53 if heavy else .457,n=n)
 post(M,0,0,.049,.043,.517 if heavy else .446,.445 if heavy else .395,n=n)
 post(D,0,0,.088,.048,.168,.135)
 for j in range(n//2):
  a=j*4*pi/n
  box(T if heavy else M,.266*cos(a),.266*sin(a),.1,.254,.059,.046,t=a)
  post(S,.368*cos(a),.368*sin(a),.121,.017,.019,n=6)
 for s in sides:
  x=s*.367
  front(D,x,-.105,.151,.21,.019);post(D,x,-.105,.079,.075,.018);post(D,x,.105,.079,.075,.018)
  if heavy:box(M,0,x,.101,.34,.094,.069)
 part('Baseplate')
 front(M,0,0,0,1.35,radius,n=24,hole=.69*radius)
 front(N,0,1.105,0,.013,.72*radius)
 for y,length,scale,c in [(0,.18,1.33,D),(.172,.033,1.41,S),(.253,.19,1.12,T),(.839,.101,1.28,D),(1.261,.089,1.19,D),(1.328,.022,1.24,S)]:
  front(c,0,y,0,length,scale*radius,n=20,hole=.71*radius)
 if heavy:
  for j in range(10):front(D,0,.47+j*.031,0,.016,.112,n=16,hole=.087)
  for s in sides:box(T,.105*s,.353,0,.025,.395,.055)
 else:
  for j in range(3):front(G,0,.5+j*.032,0,.009,.076,hole=.063)
 bar(M,-.186,.88,0,.374,.043)
 box(D,-.171,.883,.063,.078,.115,.15);front(T,-.17,.791,.141,.182,.047)
 front(K,-.17,.768,.141,.044,.039);front(G,-.17,.969,.141,.018,.046,hole=.034)
 part('Tube');save('mortar120' if heavy else 'mortar',True)
def wheels(y,r,x):
 bar(D,-x,y,r,x*2,.16*r)
 for s in sides:
  xx=x*s
  bar(K,xx-.24*r,y,r,.48*r,.95*r,n=24,hole=.51*r)
  for j in range(24):
   a=j*pi/12;box(K,xx,y+.95*r*cos(a),r+.95*r*sin(a),.534*r,.103*r,.186*r,a=a,b=(-1)**j*.16,r=.012)
  bar(M,xx-.255*r,y,r,.51*r,.555*r,n=20)
  bar(T,xx-.285*r,y,r,.57*r,.425*r,n=16)
  bar(D,xx-.34*r,y,r,.68*r,.213*r)
  bolts('x',(xx+s*.298*r,y,r),.331*r,8,.046*r)
wheels(0,.75,1.16)
box(M,0,0,.88,1.86,.78,.45,r=.085)
for s in sides:
 tube(M,(s*.494,-.19,.875),(s*1.41,-3.69,.176),.181,.119,n=8)
 tube(D,(s*.49,-.13,.91),(s*.9,-1.69,.591),.121)
 box(T,s*1.413,-3.69,.14,.59,.56,.236,a=.18)
 box(M,s*.397,0,1.252,.163,.72,.825,r=.044)
 bar(D,s*.481-.12,0,1.5,.24,.207,n=20);bolts('x',(s*.608,0,1.5),.153,8,.027)
 box(M,s*.886,.48,1.528,.911,.112,1.326,a=-.18,r=.035)
 box(T,s*.891,.369,2.139,.922,.156,.085)
 for z in [1.046,1.947]:
  for x in [.536,.871,1.21]:front(S,s*x,.326-(z-1.5)*.182,z,.072,.032,n=6)
 box(D,s*.804,-.295,1.17,.271,.42,.285)
part('Carriage')
front(M,0,-.674,0,2.38,.26,.195,n=24)
box(D,0,-.718,0,.564,.622,.565,r=.071)
box(T,0,-1.038,0,.43,.115,.452,r=.052)
front(N,0,-1.102,0,.025,.154)
front(M,0,1.62,0,3.98,.183,.124,n=24,hole=.097)
for y,l,r,c in [(-.52,.118,.292,S),(.35,.168,.275,D),(1.52,.22,.236,T),(1.74,.61,.189,S),(2.32,.132,.209,D),(4.71,.105,.155,D),(4.93,.041,.149,G),(5.09,.51,.195,D),(5.55,.05,.208,S)]:
 front(c,0,y,0,l,r,n=20,hole=.098)
for s in sides:
 front(D,.132*s,-.36,.271,2.12,.111)
 front(S,.132*s,1.76,.271,.436,.057)
 for j in range(3):box(N,.187*s,5.183+j*.124,0,.035,.077,.136)
box(M,0,2.166,.149,.397,.12,.424,r=.039)
front(N,0,5.03,0,.02,.109)
part('Barrel');save('howitzer',True)
for y in [-1.4,1.1]:wheels(y,.5,1.133)
box(D,0,-.2,.683,1.696,3.894,.28)
box(M,0,-.2,.903,2,4.2,.214,r=.042)
for s in sides:
 box(T,s*1.09,-.17,.966,.485,3.451,.089)
 for y in [-1.96,1.56]:
  box(M,s*1.113,y,.719,.691,.274,.251);post(D,s*1.367,y,.128,.788,.094)
  post(S,s*1.367,y,.054,.299,.058);post(M,s*1.367,y,0,.089,.215)
 box(D,s*.693,-2.324,.846,.425,.092,.225);box(R,s*.693,-2.38,.846,.33,.041,.12)
box(T,.49,-1.711,1.216,.826,.894,.416)
for j in range(7):box(D,.49,-2.164,1.082+j*.041,.612,.028,.018)
part('Trailer')
post(D,0,0,1.012,.143,.895,n=24);post(M,0,0,1.155,.176,.826,n=24)
bolts('z',(0,0,1.33),.747,16,.035)
for s in sides:
 box(M,s*.7,-.268,1.727,.152,.606,.946,a=.211)
 bar(T,s*.726-.151,-.4,2.1,.302,.227)
 bolts('x',(s*.895,-.4,2.1),.164,8,.032)
part('Turntable')
for x in [-.36,0,.36]:
 for z in [.1,.44]:
  front(M,x,-1.1,z,3.4,.167,n=16,hole=.137)
  for y in [-1.1,2.206]:front(D,x,y,z,.094,.174,n=16,hole=.136)
  front(N,x,1.964,z,.024,.141);front(R,x,1.978,z,.307,.124,.021)
  front(D,x,-1.04,z,.044,.14);front(G,x,-1.067,z,.031,.083,hole=.048)
for y in [-.928,.078,1.141,2.044]:
 for s in sides:
  box(T,0,y,.27+s*.383,1.26,.105,.078)
  box(T,s*.586,y,.27,.078,.105,.764)
  for z in [.01,.54]:bar(S,s*.625-.018,y,z,.036,.027,n=6)
for s in sides:box(D,s*.565,.552,.267,.083,3.262,.094)
part('Pod');save('rockets',True)
