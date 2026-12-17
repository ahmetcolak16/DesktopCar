import numpy as np, json, struct, math, pathlib
from scipy.spatial import ConvexHull
from math import sin,cos,pi
def make(S):
 name='Kivilcim' if S else 'Misket'
 colors=dict(ink='101729',rubber='202638',slate='36435B',steel='8194A9',bright='DFE7EB',white='FFF5CF',amber='FFB635',red='FF2746',glass='163148',sky='346484',glint='75BAD0',body='FF4936' if S else '16B9AC',light='FF7850' if S else '52DFBF',dark='AC203C' if S else '09777E',roof='171E34' if S else 'FFE3A0',accent='FFCC40' if S else 'FF973C')
 parts=[]
 def mesh(n,c,v,faces):
  parts.append((n,c,np.array(v),faces))
 def hull(n,c,v):
  v=np.array(v); h=ConvexHull(v); f=[]
  for (a,b,d),e in zip(h.simplices,h.equations):
   if np.dot(np.cross(v[b]-v[a],v[d]-v[a]),e[:3])<0:b,d=d,b
   f.append((a,b,d))
  mesh(n,c,v,f)
 def box(n,c,x,y,z,w,h,l):
  hull(n,c,[(x+i*w/2,y+j*h/2,z+k*l/2) for i in [-1,1] for j in [-1,1] for k in [-1,1]])
 def rod(n,c,a,b,r,steps=8):
  a,b=map(np.array,(a,b)); ax=b-a; ax=ax/np.linalg.norm(ax)
  u=np.cross(ax,[0,1,0] if abs(ax[1])<.95 else [1,0,0]);u/=np.linalg.norm(u);v=np.cross(ax,u)
  hull(n,c,[p+r*(cos(t)*u+sin(t)*v) for p in (a,b) for t in np.arange(steps)*2*pi/steps])
 def shell(n,c,rows):
  # longitudinal stations: z, half width, sill, upper height
  V=[];F=[]
  for z,w,b,t in rows:
   q=min(.105,(t-b)*.26)
   V.extend([(x,y,z) for x,y in [(-w*.85,b),(w*.85,b),(w,b+q),(w,t-q),(w*.86,t),(-w*.86,t),(-w,t-q),(-w,b+q)]])
  for j in range(8,len(V),8):
   for i in range(8):
    a=j-8+i;b=j-8+(i+1)%8;F.extend([(a,b,b+8),(a,b+8,a+8)])
  for i in range(1,7):F.extend([(0,i+1,i),(len(V)-8,len(V)-8+i,len(V)-7+i)])
  mesh(n,c,V,F)
 if S:
  body=[(-2.19,.81,.22,.77),(-1.94,.99,.19,.91),(-1.34,1.01,.18,.93),(-.54,.92,.18,.79),(.55,.91,.18,.74),(1.32,1,.17,.81),(1.89,.94,.16,.61),(2.23,.62,.18,.48)]
  wheels=[-1.38,1.35];R=.375;W=1.01
  canopy=[(-1.48,.68,.65,.89),(-.78,.77,.66,1.195),(-.5,.76,.66,1.27),(.20,.72,.65,1.24),(1.14,.82,.63,.764)]
  roof=[(-.79,.64,1.15,1.224),(-.49,.654,1.19,1.303),(.19,.608,1.17,1.27),(.31,.595,1.14,1.213)]
 else:
  body=[(-1.83,.70,.26,.97),(-1.61,.864,.22,1.07),(-1.10,.89,.21,1.07),(.81,.88,.21,1.02),(1.44,.862,.22,.968),(1.81,.715,.24,.842)]
  wheels=[-1.15,1.15];R=.342;W=.89
  canopy=[(-1.65,.77,.89,1.07),(-1.32,.764,.89,1.531),(-.96,.762,.88,1.581),(.30,.731,.86,1.55),(.93,.796,.84,1.007)]
  roof=[(-1.44,.68,1.443,1.54),(-1.22,.711,1.49,1.607),(-.82,.713,1.52,1.626),(.25,.663,1.49,1.594),(.39,.65,1.44,1.53)]
 shell('Body','body',body);shell('Greenhouse','glass',canopy);shell('Roof','roof',roof)
 box('Floor','ink',0,.21,0,1.57,.14,3.39 if S else 3.15)
 for s in (-1,1):
  for z in wheels:
   x=s*(W-.064);y=R
   def disc(n,c,o,r,depth):rod(n,c,(x+s*(o-depth),y,z),(x+s*o,y,z),r,16)
   disc('Tyre','rubber',.159,R,.307);disc('Rim','steel' if S else 'roof',.166,R*.735,.025)
   disc('Well','ink' if S else 'slate',.17,R*.587,.012)
   for k in range(5):
    t=k*2*pi/5
    rod('Spoke','bright' if S else 'roof',(x+s*.178,y,z),(x+s*.178,y+R*.62*cos(t),z+R*.62*sin(t)),.026 if S else .036,5)
   disc('Hub','accent',.195,.077,.025)
   for j in range(8):
    a=j*pi/8;b=a+pi/8
    rod('Arch','dark' if S else 'ink',*[ (s*(W+.002),y+(R+.045)*sin(t),z+(R+.045)*cos(t)) for t in [a,b]],.038,6)
  box('Side skirt','ink',s*(W-.051),.215,0,.122,.145,1.88 if S else 1.405)
  box('Sill accent','accent',s*(W+.013),.241,0,.02,.043,1.72 if S else 1.34)
  y,z=(.911,.61) if S else (1.163,.556)
  rod('Stalk','ink',(s*.71,y-.085,z),(s*(W+.087),y,z),.036)
  box('Mirror','accent',s*(W+.097),y+.034,z,.191,.119,.143)
  box('Mirror glass','sky',s*(W+.097),y+.036,z-.074,.146,.078,.012)
  if S:
   rod('A pillar','body',(s*.612,1.23,.25),(s*.774,.751,1.146),.039)
   rod('Flying buttress','body',(s*.624,1.208,-.76),(s*.815,.888,-1.61),.084)
   hull('Side intake','ink',[(s*x,y,z) for x,y,z in [(.965,.337,-.91),(1.008,.839,-1.12),(.926,.68,-.21),(.937,.315,-.64),(.895,.5,-.66)]])
   rod('Door crease','light',(s*.936,.68,-.21),(s*.973,.723,.98),.023)
   hull('Front wing','body',[(s*x,y,z) for x,y,z in [(.65,.76,.93),(.92,.74,1.06),(.99,.78,1.32),(.842,.879,1.29),(.84,.613,1.927),(.527,.56,2.05)]])
   for j in range(3):
    rod('Blade LED','white',(s*(.51+j*.093),.587+.024*j,2.048-.058*j),(s*(.576+j*.093),.652+.025*j,1.887-.05*j),.032,5)
   rod('Tail LED','red',(s*.103,.671,-2.211),(s*.769,.671,-2.211),.038)
   box('Wing post','ink',s*.54,.967,-1.906,.058,.255,.135)
   box('Endplate','dark',s*.954,1.087,-1.929,.047,.149,.299)
   rod('Exhaust','steel',(s*.515,.354,-2.16),(s*.515,.354,-2.25),.095)
   rod('Exhaust bore','ink',(s*.515,.354,-2.25),(s*.515,.354,-2.26),.068)
  else:
   rod('A pillar','roof',(s*.620,1.531,.31),(s*.76,1.014,.926),.044)
   rod('C pillar','body',(s*.66,1.495,-1.327),(s*.755,1.018,-1.564),.082)
   rod('B pillar','ink',(s*.771,1.011,-.445),(s*.754,1.51,-.445),.048)
   rod('Beltline','light',(s*.865,.981,-1.34),(s*.872,.943,.906),.031)
   box('Handle','ink',s*.888,.875,-.259,.033,.051,.2)
   rod('Lamp surround','ink',(s*.492,.668,1.79),(s*.492,.668,1.84),.166,8)
   rod('Lamp','white',(s*.492,.668,1.84),(s*.492,.668,1.852),.121,8)
   box('Turn light','amber',s*.678,.508,1.813,.108,.07,.057)
   box('Rear stack','ink',s*.582,.704,-1.84,.188,.407,.047)
   for h in [.607,.782]:box('Rear lamp','red' if h<.7 else 'amber',s*.582,h,-1.87,.138,.127,.026)
   rod('Roof rail','slate',(s*.523,1.628,-1.174),(s*.523,1.612,.119),.032)
 if S:
  shell('Splitter','ink',[(1.68,.98,.13,.21),(1.98,.94,.122,.195),(2.29,.645,.133,.212)])
  box('Grille','ink',0,.324,2.227,1.064,.195,.029)
  box('Lip','accent',0,.17,2.294,.82,.04,.02)
  box('Rear grille','ink',0,.588,-2.196,1.55,.284,.026)
  box('Wing','ink',0,1.073,-1.923,1.916,.071,.243)
  box('Trailing edge','accent',0,1.108,-2.027,1.877,.021,.044)
  for j in range(5):box('Engine louvre','slate',0,1.147-j*.052,-.931-j*.119,1.047,.062,.079)
  for x in [-.14,.14]:rod('Bonnet vent','ink',(x,.819,1.32),(x,.685,1.72),.054,5)
  for x in [-.3,0,.3]:box('Diffuser','ink',x,.247,-2.196,.051,.21,.161)
 else:
  box('Bumper','ink',0,.353,1.793,1.41,.172,.107)
  box('Grille','ink',0,.624,1.816,.531,.159,.038)
  box('Badge','accent',0,.633,1.849,.109,.079,.038)
  box('Rear bumper','ink',0,.351,-1.819,1.437,.16,.109)
  box('Rear plate','roof',0,.533,-1.838,.403,.138,.037)
  box('Roof lip','roof',0,1.519,-1.445,1.355,.085,.184)
  box('Brake lamp','red',0,1.507,-1.543,.461,.038,.022)
  rod('Aerial','ink',(0,1.594,-1.005),(0,1.806,-1.182),.021)
  for x in [-.193,.193]:rod('Hood crease','light',(x,.997,1.161),(x,.89,1.708),.024)
 data=bytearray();views=[];acc=[];mats=[];meshes=[];nodes=[dict(name=name,children=[],extras=dict(spriteSize=[100,100],orthographicWidth=5.35,front='+Z',up='+Y'))]
 def add(a):
  a=np.asarray(a,dtype='<f4');views.append(dict(buffer=0,byteOffset=len(data),byteLength=a.nbytes));data.extend(a.tobytes())
  acc.append(dict(bufferView=len(views)-1,componentType=5126,count=len(a),type='VEC3',min=a.min(0).tolist(),max=a.max(0).tolist()));return len(acc)-1
 for c,h in colors.items():
  rgb=[(int(h[j:j+2],16)/255)**2.2 for j in [0,2,4]]
  mats.append(dict(name=c,pbrMetallicRoughness=dict(baseColorFactor=rgb+[1],roughnessFactor=.85,metallicFactor=0)))
 groups={}
 for n,c,v,f in parts:
  a=v[np.array(f)];ns=np.cross(a[:,1]-a[:,0],a[:,2]-a[:,0]);assert (np.linalg.norm(ns,axis=1)>1e-10).all()
  assert (a[:,0]*ns).sum()>0
  groups.setdefault((n,c),[]).append(a)
 for (n,c),arr in groups.items():
  a=np.concatenate(arr);ns=np.cross(a[:,1]-a[:,0],a[:,2]-a[:,0]);ns/=np.linalg.norm(ns,axis=1)[:,None]
  meshes.append(dict(name=n,primitives=[dict(attributes=dict(POSITION=add(a.reshape(-1,3)),NORMAL=add(ns.repeat(3,0))),material=list(colors).index(c))]))
  nodes[0]['children'].append(len(nodes));nodes.append(dict(name=n,mesh=len(meshes)-1))
 pts=np.vstack([v for _,_,v,_ in parts]);radius=np.linalg.norm(pts,[2][0],axis=1).max();assert radius<5.35/2
 d=dict(asset=dict(version='2.0',generator='DesktopCar Studio'),scene=0,scenes=[dict(nodes=[0])],nodes=nodes,meshes=meshes,materials=mats,buffers=[dict(byteLength=len(data))],bufferViews=views,accessors=acc)
 j=json.dumps(d,separators=(',',':')).encode();j+=b' '*(-len(j)%4)
 out=pathlib.Path('outputs',name+'.glb');out.write_bytes(struct.pack('<4sIII4s',b'glTF',2,28+len(j)+len(data),len(j),b'JSON')+j+struct.pack('<I4s',len(data),b'BIN\0')+data)
 b=out.read_bytes();assert len(b)==struct.unpack_from('<I',b,8)[0];assert json.loads(b[20:20+len(j)])['buffers'][0]['byteLength']==len(data)
 print(name,len(meshes),len(data)//72,radius,out.stat().st_size)
make(False)
make(True)

