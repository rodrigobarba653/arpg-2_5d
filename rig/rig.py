from lib import *
import math
E_=math.radians(25);CE,SE=math.cos(E_),math.sin(E_);Y0=91.5;SS=3
STEEL=[(29,30,24),(57,61,66),(84,91,109),(132,140,156)]
RED=[(69,12,35),(128,16,44),(198,21,51),(237,84,73)]
GOLD=[(82,46,17),(134,86,35),(210,143,44),(250,231,124)]
PAL=np.array([(0,0,0)]+STEEL+RED+GOLD,np.uint8)  # 0 black,1-4 steel,5-8 red,9-12 gold
DIRS=['S','SW','W','NW','N','NE','E','SE'];q=math.sqrt(.5)
FWD=dict(S=(0,1),SW=(-q,q),W=(-1,0),NW=(-q,-q),N=(0,-1),NE=(q,-q),E=(1,0),SE=(q,q))
V=lambda *a:np.array(a,float)
# ---- sprite heads (original pixels) ----
IDLE={d:np.array(f) for d,f in zip(DIRS,[frames('2.png')[i*5] for i in range(8)])}
def idx(a):
    d=np.abs(a[...,None,:3].astype(int)-PAL[None,None].astype(int)).sum(-1);r=d.argmin(-1);r[a[...,3]==0]=-1;return r
HB=dict(S=(54,73,50),SW=(54,74,50),W=(54,75,49),NW=(54,74,49),N=(54,73,48),NE=(54,74,48),SE=(54,73,50))
SC=dict(S=(51,77),SW=(50,77),W=(51,77),NW=(51,76),N=(51,76),NE=(51,76),SE=(52,76))
def head(d):
    if d=='E': return head('W')[:,::-1].copy()   # original E head is covered by the spear
    a=idx(IDLE[d]);x0,x1,yb=HB[d];s0,s1=SC[d];o=np.full((128,128),-1)
    o[:yb+1,x0:x1+1]=a[:yb+1,x0:x1+1]
    red=np.zeros((128,128),bool);red[44:57,s0:s1+1]=((a>=5)&(a<=8))[44:57,s0:s1+1]
    # keep only the red blob connected to the scarf, not the tabard stripes
    seed=np.zeros_like(red);seed[46:53]=red[46:53];red&=seed|np.roll(seed,1,0)|np.roll(seed,2,0)
    o[red]=a[red]
    n=red|0
    ring=(np.roll(red,1,0)|np.roll(red,1,1)|np.roll(red,-1,1)|np.roll(red,-1,0))&~red&(o<0)
    o[ring]=0
    return o
# ---- geometry ----
def marcher(sd,lo,hi,frame):
    """lo/hi: char-space bounding sphere centre, radius"""
    pass
class Cam:
    def __init__(s,d):
        f=FWD[d];s.f=V(f[0],f[1],0);s.r=V(-f[1],f[0],0)  # char right
        s.B=np.stack([s.r,s.f,V(0,0,1)])                  # char->world rows
        s.R=s.B@V(1,0,0);s.U=s.B@V(0,-SE,CE);s.C=s.B@V(0,CE,SE)
    def proj(s,p):  # char -> screen x,y,depth
        p=np.asarray(p,float);return V(64+p@s.R,Y0-p@s.U,p@s.C)
    def toChar(s,w): return s.B@np.asarray(w,float)
def cap(p,a,b,r0,r1):
    ab=b-a;h=np.clip(((p-a)@ab)/max(ab@ab,1e-6),0,1);return np.linalg.norm(p-a-h[:,None]*ab,axis=1)-(r0+(r1-r0)*h),h
class Canvas:
    def __init__(s,d):
        n=128*SS;s.cam=Cam(d);s.d=d;s.col=np.full((n,n),-1,np.int8);s.dep=np.full((n,n),-999.);s.pid=np.full((n,n),-1,np.int8)
    def part(s,sdf,c,rad,mat,pid,bias=0,dark=0,lip=.8):
        cam=s.cam;x,y,z=cam.proj(c);n=128*SS
        x0,x1=[int(max(0,min(n,v*SS))) for v in(x-rad,x+rad)];y0,y1=[int(max(0,min(n,v*SS))) for v in(y-rad,y+rad)]
        yy,xx=np.mgrid[y0:y1,x0:x1];sx=((xx+.5)/SS-64).ravel();sy=(Y0-(yy+.5)/SS).ravel()
        base=sx[:,None]*cam.R+sy[:,None]*cam.U
        t=np.full(len(sx),z+rad);act=np.arange(len(sx));hit=np.zeros(len(sx),bool)
        for _ in range(60):
            dd=sdf(base[act]+t[act,None]*cam.C);h=dd<.06;hit[act[h]]=True
            t[act]-=np.where(h,0,dd*lip);act=act[~h&(t[act]>z-rad)]
            if not len(act):break
        k=np.where(hit)[0]
        if not len(k):return
        P=base[k]+t[k,None]*cam.C;e=.15
        N=np.stack([sdf(P+e*v)-sdf(P-e*v) for v in np.eye(3)],1);N/=np.linalg.norm(N,axis=1)[:,None]+1e-9
        nx,nu,nc=N@cam.R,N@cam.U,N@cam.C
        L=.45*nu+.80*nc-.12*nx
        col=mat(P,N,L-dark)
        Y,X=yy.ravel()[k],xx.ravel()[k];D=t[k]+bias
        w=D>s.dep[Y,X];Y,X=Y[w],X[w];s.dep[Y,X]=D[w];s.col[Y,X]=col[w];s.pid[Y,X]=pid
    def finish(s):
        n=128;c=s.col.reshape(n,SS,n,SS).transpose(0,2,1,3).reshape(n,n,-1);p=s.pid.reshape(n,SS,n,SS).transpose(0,2,1,3).reshape(n,n,-1);d=s.dep.reshape(n,SS,n,SS).transpose(0,2,1,3).reshape(n,n,-1)
        s.c=np.full((n,n),-1);s.p=np.full((n,n),-1);s.z=np.full((n,n),-999.)
        for y,x in zip(*np.where((p>=0).sum(-1)>=5)):
            v=p[y,x];v=v[v>=0];g=np.bincount(v).argmax();m=p[y,x]==g
            s.c[y,x]=np.bincount(c[y,x][m]).argmax();s.p[y,x]=g;s.z[y,x]=d[y,x][m].mean()
        f=s.c>=0;k=sum(np.roll(f,v,a).astype(int) for v in(1,-1) for a in(0,1));o=f&(k<=1);s.c[o]=-1;s.p[o]=-1;s.z[o]=-999
def ramp(L,b,th=(.34,.60,.93)):
    return b+(L>th[0]).astype(int)+(L>th[1])+(L>th[2])
