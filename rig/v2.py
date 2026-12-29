from pose import *
from multiprocessing import Pool
RAW=[idx(np.array(f)) for f in frames('1.png')]
def sh(a,dx,dy,fill=-1):
    o=np.full_like(a,fill);H,W=a.shape
    o[max(0,dy):H+min(0,dy),max(0,dx):W+min(0,dx)]=a[max(0,-dy):H-max(0,dy),max(0,-dx):W-max(0,dx)];return o
def toimg(o):
    im=np.zeros((128,128,4),np.uint8);m=o>=0;im[m,:3]=PAL[o[m]];im[m,3]=255;return Image.fromarray(im)
# ---------- WALK: original frames, corrected ----------
def walkframes():
    F={d:[RAW[i*6+f].copy() for f in range(6)] for i,d in enumerate(DIRS)}
    # N: spear swung 16px; reuse the milder original upper bodies over the original legs
    n=F['N'];src=[0,1,1,3,4,4];off=[0,0,1,0,0,1];new=[]
    yy,xx=np.mgrid[0:128,0:128]
    for f in range(6):
        def up(k):   # everything above belt + what hangs left of the tunic
            a=n[k];left=np.array([next((x for x in range(50,64) if a[y,x]==0 and a[y,x+1]>=1 and x>=52),53) for y in range(128)])
            return (yy<=68)|(xx<52)
        leg=n[f].copy();leg[up(f)]=-1;u=n[src[f]].copy();u[~up(src[f])]=-1
        u=sh(u,0,off[f]);o=leg;o[u>=0]=u[u>=0];new.append(o)
    F['N']=new
    a=F['NE'][3];_,b=spearline(a,'NE');v=V(1,-.36);v/=np.hypot(*v);u=a.copy();shaft(u,b+v*14,v,8);m=(a<0)&(u>=0);a[m]=u[m]
    # same foot leads in every direction
    for d in('N','NE','E','SE'): F[d]=F[d][3:]+F[d][:3]
    return F
CUT=dict(S=68,SW=67,W=69,NW=69,N=68,NE=69,E=69,SE=67)
BOX=dict(S=(75,84,74),SW=(66,79,75),W=(42,53,71),NW=(46,54,73),N=(47,53,71),NE=(48,54,70),E=(74,85,71),SE=(74,83,74))
def spearline(a,d):
    red=(a>=5)&(a<=8);ys,xs=np.where(red);left=d in('S','SW','E','SE')
    x=xs.min() if left else xs.max();tip=V(x,ys[xs==x].min())
    ys,xs=np.where(a>=0);x=xs.max() if left else xs.min();b=V(x,ys[xs==x].mean());return tip,b
def split(a,d):
    """original frame -> (upper body incl. hands, spear part below the belt)"""
    cut=CUT[d];tip,b=spearline(a,d);yy,xx=np.mgrid[0:128,0:128].astype(float);v=tip-b;L=np.hypot(*v);v/=L
    t=(xx-b[0])*v[0]+(yy-b[1])*v[1];ds=np.abs((xx-b[0])*v[1]-(yy-b[1])*v[0])
    x0,x1,y1=BOX[d];u=(yy<=cut)|((xx>=x0)&(xx<=x1)&(yy<=y1)&~((a>=5)&(a<=8)&(yy>cut+3)))
    s=(yy>cut)&~u&(ds<2.2)&(t>-2)&(t<L)&(a<5)
    up=np.where(u,a,-1);sp=np.where(s,a,-1);return up,sp,(tip,b,v)
def shaft(o,b,v,n):
    for k in range(int(n*2)):
        p=b+v*k/2;x,y=int(round(p[0])),int(round(p[1]))
        c=3 if (k//4)%2==0 else 2
        for dy,cc in((0,c),(1,1)):
            if o[y+dy,x]<0:o[y+dy,x]=cc
WF=walkframes()
# ---------- RUN ----------
LEAN=dict(S=0,SW=-3,W=-5,NW=-3,N=0,NE=3,E=5,SE=3)
SCB=dict(S=57,SW=57,W=55,NW=56,N=55,NE=56,E=55,SE=57)
RUNK=[(0,(10,4.0,.30)),(.16,(1,3,0)),(.33,(-12,6,-.75)),(.5,(-15,14.5,-1.35)),(.67,(-2,14.5,-.8)),(.84,(12,9.5,.25))]
def scarf(U,d,i,guard):
    """let the original scarf bounce and trail one beat behind the body"""
    y0=SCB[d]-12;red=(U>=5)&(U<=8);yy,xx=np.mgrid[0:128,0:128];Ln=LEAN[d]
    red&=(yy>=y0-3)&(yy<=SCB[d])&(np.abs(xx-63.5-Ln)<13)
    # keep the blob touching the neck
    seed=red&(np.abs(yy-(SCB[d]-5))<=2)
    for _ in range(12):
        g=seed.copy()
        for a in(0,1):
            for v in(1,-1): g|=np.roll(seed,v,a)
        g&=red
        if (g==seed).all():break
        seed=g
    if d in('S','SW','SE'): seed&=~((yy>SCB[d]-2)&(np.abs(xx-63.5-Ln)<4))
    ring=np.zeros_like(seed)
    for a in(0,1):
        for v in(1,-1): ring|=np.roll(seed,v,a)
    ring&=~seed
    back=-int(np.sign(Ln));mv=[(back,1),(back,1),(2*back,0)][i%3]
    o=U.copy();lay=np.full((128,128),-1);lay[ring&(yy>y0+2)]=0;lay[seed]=U[seed]
    for k in range(1,max(abs(mv[0]),mv[1])+1):
        L=sh(lay,min(abs(mv[0]),k)*back,min(mv[1],k));m=(L>=0)&~seed&((U<0)|(U>0)|(L>0))&~((yy<y0+3)&(U>=0))&~guard;o[m]=L[m]
    o[seed]=U[seed];return o
def nodhead(U,d):
    o=U.copy();y1=48;x0,x1=53,75;x0+=LEAN[d];x1+=LEAN[d]
    reg=U[:y1,x0:x1].copy();o[:y1,x0:x1]=-1;t=o[1:y1+1,x0:x1];t[reg>=0]=reg[reg>=0];return o
def run2(d,i,n=6):
    u=i/n;b=2.0*math.sin(4*math.pi*(u-.21));hz=HIP-1+b
    P=dict(hip=hz,footR=foot(RUNK,u,1,3.8),footL=foot(RUNK,u+.5,-1,3.8),follow=.75,sweep=-2.5,hemup=1.5,flare=.5,lower=2)
    low=render(d,P)
    dy=int(round(-(b-1)*CE))
    a=WF[d][i%6];up,sp,(tip,bt,v)=split(a,d)
    # normalise the bob already present in the original frame
    top=np.where((a[:,54:74]>=0).any(1))[0]
    hy=[1,0,0][i%3] if d in('S','SW','SE') else 0
    cut,sc,Ln=CUT[d],SCB[d],LEAN[d]
    out=low.copy();out[:cut+dy-1]=np.where(np.arange(128)[None]<0,0,-1)
    # leaning: torso rows shear, head + scarf stay rigid
    def lean(l):
        o=np.full((128,128),-1)
        for y in range(128):
            k=min(1,max(0,(cut-y)/(cut-sc+3)));dx=int(round(Ln*k)) if y<=cut else 0
            r=np.roll(l[y],dx);o[y]=r
        return o
    yy,xx=np.mgrid[0:128,0:128];band=np.abs((xx-bt[0])*v[1]-(yy-bt[1])*v[0])<2.6
    if d in('NW','N','NE'): band[:]=False
    U=scarf(lean(up),d,i,lean(np.where(band,1,-1))>0)
    if i%3==0 and d not in('W','E'): U=nodhead(U,d)
    U=sh(U,0,dy);S=sh(sp,0,dy)
    if d in('NW','N','NE'):
        under=S.copy();shaft(under,bt+v*3+V(0,dy),v,22);m=(out<0)&(under>=0);out[m]=under[m]
    else: out[S>=0]=S[S>=0]
    out[U>=0]=U[U>=0];return out
