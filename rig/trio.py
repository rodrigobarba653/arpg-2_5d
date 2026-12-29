import v2
from v2 import *
PURP=[(12,22,69),(50,37,121),(75,50,164),(118,110,207)]
P16=np.vstack([PAL,np.array(PURP,np.uint8)])
def img(o):
    im=np.zeros((128,128,4),np.uint8);m=o>=0;im[m,:3]=P16[o[m]];im[m,3]=255;return Image.fromarray(im)
def idx16(f):
    a=np.array(f);d=np.abs(a[...,None,:3].astype(int)-P16[None,None].astype(int)).sum(-1);r=d.argmin(-1);r[a[...,3]==0]=-1;return r
def recol(o,add): o=o.copy();m=(o>=5)&(o<=8);o[m]+=add;return o
SH=[idx16(f) for f in frames('3.png')];SHI=[idx16(f) for f in frames('4.png')]
DF=[idx16(f) for f in frames('5.png')];DFI=[idx16(f) for f in frames('6.png')]
BI=[idx16(f) for f in frames('2.png')]
ROT={'N','NE','E','SE'}
def order(L,d): return L[3:]+L[:3] if d in ROT else L
def over(b,t): b=b.copy();b[t>=0]=t[t>=0];return b
def fillrows(m):
    o=m.copy()
    for y in np.where(m.any(1))[0]:
        x=np.where(m[y])[0];o[y,x.min():x.max()+1]=True
    return o
def biggest(m):
    seen=np.zeros_like(m);best=np.zeros_like(m)
    for y,x in zip(*np.where(m)):
        if seen[y,x]:continue
        st=[(y,x)];seen[y,x]=1;c=[]
        while st:
            a,b=st.pop();c.append((a,b))
            for p in((a+1,b),(a-1,b),(a,b+1),(a,b-1)):
                if m[p] and not seen[p]:seen[p]=1;st.append(p)
        if len(c)>best.sum():
            best[:]=False
            for p in c:best[p]=True
    return best
# ---------------- defender ----------------
FRONT={'S','SW','W','NW','SE'}
def shield(full,base):
    m=biggest(full!=recol(base,8));return m
def face(d):
    se=np.where(fillrows(shield(DFI[35],BI[35])),DFI[35],-1)
    if d=='SE':return se
    nw=DFI[15];m=se[:,::-1];ys,xs=np.where(m>=0)   # NW face is the mirrored SE one, minus the hidden rim
    b=max(((nw[ys+dy,xs+dx]==m[ys,xs]).mean(),dx,dy) for dy in range(-10,11) for dx in range(-12,13))
    if __name__=='__main__':print('NW/SE shield match',b)
    return sh(m,b[1],b[2])
SHL={}
for i,d in enumerate(DIRS):
    L=[]
    for f in range(6):
        if d in('NW','SE'):   # use the painted face from the idle, so walk and idle agree
            k=face(d);k=sh(k,0,{'NW':[1,0,0],'SE':[0,0,-1]}[d][f%3])
        else:
            a=DF[i*6+f];m=shield(a,RAW[i*6+f]) if d in FRONT else a!=recol(RAW[i*6+f],8)
            if d in FRONT:m=fillrows(m)
            if d=='E':m[:,:68]=False
            if d in('N','NE'):m[:,58:]=False
            k=np.where(m,a,-1)
        L.append(k)
    if d=='N': L=[sh(L[s],0,o) for s,o in zip([0,1,1,3,4,4],[0,0,1,0,0,1])]
    SHL[d]=order(L,d)
def inward(k,d,n=9):  # continue the hidden side of the shield behind the body
    o=k.copy();s=-1 if d=='E' else 1
    for y in np.where((k>=0).any(1))[0]:
        x=np.where(k[y]>=0)[0];e=x.min() if s<0 else x.max()
        ins=k[y,e-s*2] if 0<=e-s*2<128 and k[y,e-s*2]>0 else 1
        top=y<=np.where((k>=0).any(1))[0].min()+1
        for j in range(0,n):
            if not top and (64<=e-j if s<0 else e+j<=62): o[y,e+s*j]=min(ins,2) if ins<9 else 1
    return o
def defwalk(d,i):
    if d not in('N','NW','SE'):
        a=order([DF[DIRS.index(d)*6+f] for f in range(6)],d)[i]
        if d=='NE' and i==0: a=over(recol(WF[d][i],8),a)   # same shaft gap as the soldier
        return a
    b=recol(WF[d][i],8);k=SHL[d][i]
    return over(b,k) if d in FRONT else over(inward(k,d,3) if False else k,b)
def rundy(i,n=6): b=2.0*math.sin(4*math.pi*(i/n-.21));return int(round(-(b-1)*CE))
def defrun(d,i):
    b=recol(run2(d,i),8);k=SHL[d][i];dx=int(round(LEAN[d]*.5));dy=rundy(i)+(1 if i%3==0 else 0)
    if d in FRONT:return over(b,sh(k,dx,dy))
    return over(sh(inward(k,d),dx,dy),b)
def defidle(i,f):
    a=DFI[i*5+f]
    if DIRS[i]!='W':return a
    k=np.where(fillrows(shield(a,BI[10+f])),a,-1);return over(recol(BI[30+f][:,::-1],8),k)
# ---------------- shooter ----------------
GUN=dict(S=((55,52),(90,76),5.5),SW=((55,51),(77,79),5),W=((55,46),(48.5,83),5),NW=((56,69),(37,73.5),6),N=((53,67),(39,73),6),NE=((55,66),(46,70),4),E=((65,54),(90,72),7),SE=((57,52),(94,75),6.5))
def band(d,pad=0):
    a,b,w=GUN[d];a=V(*a);v=V(*b)-a;L=np.hypot(*v);v/=L;yy,xx=np.mgrid[0:128,0:128];t=(xx-a[0])*v[0]+(yy-a[1])*v[1]
    return (np.abs((xx-a[0])*v[1]-(yy-a[1])*v[0])<w+pad)&(t>-3)&(t<L+3)
def shsplit(i,f):
    d=DIRS[i];a=SH[i*6+f];base=recol(RAW[i*6+f],4);yy,xx=np.mgrid[0:128,0:128];cut=CUT[d]
    u=yy<=cut;s=(yy>cut)&(a!=base)&band(d)
    out=dict(S=xx>=75,SW=xx>=79,W=xx<=51,NW=xx<=54,N=xx<=52,NE=xx<=52,E=xx>=75,SE=xx>=76)[d]
    s|=(yy>cut)&band(d,1)&out&(a>=0)
    g=s.copy()                       # close pinholes along the weapon
    for ax in(0,1): g|=(np.roll(s,1,ax)|np.roll(s,2,ax))&(np.roll(s,-1,ax)|np.roll(s,-2,ax))
    s=(g&(yy>cut)&(a>=0))
    if d=='NE': s|=(yy>cut)&(xx>=70)&(xx<=80)&(yy<=76)&(a!=base)
    if d in('NW',): s|=(yy>cut)&(xx<=55)&(yy<=75)&(a!=base)
    return np.where(u,a,-1),np.where(s,a,-1)
SW_={d:order([SH[i*6+f] for f in range(6)],d) for i,d in enumerate(DIRS)}
SP_={d:order([shsplit(i,f) for f in range(6)],d) for i,d in enumerate(DIRS)}
def shrun(d,i):
    low=runlow(d,i);low=recol(low,4);dy=rundy(i);cut,sc,Ln=CUT[d],SCB[d],LEAN[d]
    out=low;out[:cut+dy-1]=-1;up,sp=SP_[d][i]
    def lean(l):
        o=np.full((128,128),-1)
        for y in range(128):
            k=min(1,max(0,(cut-y)/(cut-sc+3)));o[y]=np.roll(l[y],int(round(Ln*k)) if y<=cut else 0)
        return o
    U=up.copy();U=lean(U)
    # scarf() works on indices 5-8: remap the neck golds temporarily
    y0=sc-12;yy,xx=np.mgrid[0:128,0:128];g=(U>=9)&(yy>=sc-11)&(yy<=sc)&~(lean(np.where(band(d),1,-1))>0)&(np.abs(xx-63.5-Ln)<13)
    T=U.copy();T[g]-=4;T=scarf(T,d,i,lean(np.where(band(d,1),1,-1))>0);U=recol(T,4)
    if i%3==0 and d not in('W','E'):U=nodhead(U,d)
    U=sh(U,0,dy);S=sh(sp,0,dy)
    if d in('N','NE'): 
        arm=S.copy();arm[:,:64]=-1;gun=S.copy();gun[:,64:]=-1;out=over(over(gun,out),arm)
    else: out=over(out,S)
    return over(out,U)
def runlow(d,i,n=6):
    u=i/n;b=2.0*math.sin(4*math.pi*(u-.21));hz=HIP-1+b
    return render(d,dict(hip=hz,footR=foot(RUNK,u,1,3.8),footL=foot(RUNK,u+.5,-1,3.8),follow=.75,sweep=-2.5,hemup=1.5,flare=.5,lower=2))
def job(a):
    k,d,i=a
    return img({'sr':run2,'dr':defrun,'gr':shrun}[k](d,i))
ALL=[(d,i) for d in DIRS for i in range(6)]
def build():
    with Pool() as p:R=p.map(job,[(k,d,i) for k in('sr','gr','dr') for d,i in ALL])
    return dict(soldier=([img(WF[d][i]) for d,i in ALL],R[:48]),shooter=([img(SW_[d][i]) for d,i in ALL],R[48:96]),defender=([img(defwalk(d,i)) for d,i in ALL],R[96:]))
if __name__=='__main__':
    # sanity: body identical to recoloured base outside the shield
    for i,d in enumerate(DIRS):
        print(d,[int(((DF[i*6+f]!=recol(RAW[i*6+f],8))&~shield(DF[i*6+f],RAW[i*6+f])).sum()) for f in range(6)],end=' ')
    B=build();b=(14,18,114,104)
    for n in('shooter','defender'):
        W,R=B[n];sheet([R[k*6:k*6+6] for k in range(4)],4,b).save(n+'_r1.png');sheet([R[k*6:k*6+6] for k in range(4,8)],4,b).save(n+'_r2.png')
        sheet([W[k*6:k*6+6] for k in(3,4,7)],4,b).save(n+'_w.png')
