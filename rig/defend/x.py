from g import *
from seg import seg,headm,scarfcut,HEAD,BODY,LEGS,AL,AR
import os,json,shutil,subprocess
OUT=os.environ['OUT'];H=os.getcwd();ASE='/Applications/Aseprite.app/Contents/MacOS/aseprite'
O=['Swoosh','Shield','Weapon','Head','ArmF','Body','ArmB','SwooshBack','WeaponBack','ShieldBack','Legs','BG']
PT=build();R=comp(PT);LB={}
ARM=dict(S=[(75,50),(82,50),(82,68),(75,68)],NW=[(46,56),(56,56),(65,55),(66,66),(56,73),(47,72)],N=[(49,57),(58,55),(61,58),(59,68),(50,74)])
HX=dict(S=(55,75),SW=(51,70),W=(53,73),NW=(56,75),N=(57,76))
for d,(b,s,a,h,sp,k) in PT.items():
    r=R[d];L=np.full((128,128),'',object);f=r>=0
    if k=='back': bb=crouch(b,67,3,-1 if d=='NW' else 0)
    else: bb=b
    n5=np.where(bb>=13,bb-8,bb);hd=scarfcut(n5,headm(n5,np.zeros_like(f),*HX[d]))
    l=seg(n5,{AL:[ARM[d]]} if d in ARM else {},None,hd)
    left=d in('S','SW','W','NW')      # which anatomical arm lies in front
    new,oth=dict(S=('ArmB','ArmF'),SW=('ArmF','ArmB'),W=('ArmF','ArmB'),NW=('ArmB','ArmF'),N=('ArmF','ArmB'))[d]
    for v,nm in((HEAD,'Head'),(BODY,'Body'),(LEGS,'Legs'),(AL,oth)): L[(l==v)]=nm
    q=sp.copy();q[(YY>84)&(b>=0)]=-1
    if k=='front':
        L[a>=0]=new;L[q>=0]='Weapon';L[h&(a>=0)]=new;L[s>=0]='Shield'
    else:
        L[(bb<0)&(s>=0)]='ShieldBack';L[(bb<0)&(a>=0)]=new;L[(bb<0)&(sp>=0)]='WeaponBack';L[h]=new
    L[~f]='';e=f&(L=='')
    L[e]='Shield' if k=='front' else 'ShieldBack';LB[d]=L
SW={'ArmF':'ArmF','ArmB':'ArmB'}
for x,y in(('NE','NW'),('E','W'),('SE','SW')): LB[x]=LB[y][:,::-1]
# NW->NE: the drawn arm changes side of the body but keeps being the far one, so the names stay
dr='def/x';os.makedirs(dr,exist_ok=True);S={o:np.zeros((128,1024,4),np.uint8) for o in O}
sheet_=Image.new('RGBA',(384,384))
for i,d in enumerate(DIRS):
    im=np.array(img(R[d]).convert('RGBA'));sheet_.paste(Image.fromarray(im),(i%3*128,i//3*128))
    ys,xs=np.where(R[d]>=0);assert xs.min()>0 and xs.max()<127 and ys.min()>0 and ys.max()<127
    for o in O: z=LB[d]==o;S[o][:,i*128:i*128+128][z]=im[z]
for o in O: Image.fromarray(S[o]).save(f'{dr}/{o}.png')
sheet_.save(OUT+'/defender_defend.png');out=OUT+'/defender_defend.aseprite'
q=subprocess.run([ASE,'-b','--script-param',f'dir={H}/{dr}','--script-param','names='+','.join(O[::-1]),'--script-param','out='+out,'--script','def/exp.lua'],capture_output=True,text=True,timeout=40)
subprocess.run([ASE,'-b',out,'--sheet','def/rt.png','--sheet-type','rows','--sheet-columns','3','--data','def/rt.json','--list-tags','--list-layers','--format','json-array'],capture_output=True,timeout=40)
J=json.load(open('def/rt.json'));w=[np.array(x) for x in frames('def/rt.png')]
print('frames',len(J['frames']),'equal',sum(bool((x==np.array(img(R[d]).convert('RGBA'))).all()) or bool((((x==np.array(img(R[d]).convert('RGBA'))).all(-1))|(x[...,3]==0)&(np.array(img(R[d]).convert('RGBA'))[...,3]==0)).all()) for x,d in zip(w,DIRS)),[(t['name'],t['from'],t['to']) for t in J['meta']['frameTags']],[l['name'] for l in J['meta']['layers']][::-1]==O)
print({o:int((S[o][...,3]>0).sum()) for o in O});up=set(map(tuple,np.array(Image.open('def/user.png')).reshape(-1,4)[lambda *_:slice(None)] if False else np.array(Image.open('def/user.png')).reshape(-1,4)));mp=set(map(tuple,np.array(sheet_).reshape(-1,4)));print('colours not in your sheet',{c for c in mp if c[3]}-{c for c in up if c[3]})
C=dict(Head=(80,160,255),ArmF=(255,170,40),ArmB=(70,210,90),Body=(170,170,170),Legs=(130,90,50),Weapon=(230,60,60),WeaponBack=(230,60,60),Shield=(230,220,60),ShieldBack=(180,170,50))
v=Image.new('RGBA',(8*88*3,2*92*3),(150,150,150,255))
for i,d in enumerate(DIRS):
    im=np.array(img(R[d]).convert('RGBA'));t=im.copy().astype(float);g=t[...,:3].mean(-1,keepdims=True)/160*.8+.35
    for o,c in C.items(): z=LB[d]==o;t[z,:3]=np.clip(np.array(c)*g[z],0,255)
    for k,x in enumerate((im,t.astype(np.uint8))): v.alpha_composite(Image.fromarray(x).crop((20,14,108,106)).resize((264,276),0),(i*264,k*276))
v.save('def/r3.png');os.makedirs(OUT+'/rig/defend',exist_ok=True)
for f in('a.py','g.py','x.py','exp.lua'): shutil.copy('def/'+f,OUT+'/rig/defend/'+f)
