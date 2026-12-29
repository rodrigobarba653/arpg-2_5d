from atkview import *
E_=-1
YY,XX=np.mgrid[0:128,0:128]
def keep(a,m): return np.where(m,a,-1)
def rect(x0,x1,y0,y1): return (XX>=x0)&(XX<=x1)&(YY>=y0)&(YY<=y1)
def poly(P,ss=6):
    from PIL import Image as I
    im=I.new('L',(128*ss,128*ss));ImageDraw.Draw(im).polygon([((x+.5)*ss,(y+.5)*ss) for x,y in P],fill=1)
    return np.array(im).reshape(128,ss,128,ss).mean((1,3))>=.5
def rot(a,c,ang,to):
    """rotate an index layer about c (deg, ccw on screen), c lands on to; majority vote keeps clean pixels"""
    t=math.radians(ang);ss=5;off=(np.arange(ss)+.5)/ss-.5;V=[]
    for oy in off:
        for ox in off:
            x=XX+ox-to[0];y=YY+oy-to[1];sx=x*math.cos(t)-y*math.sin(t)+c[0];sy=x*math.sin(t)+y*math.cos(t)+c[1]
            V.append(a[np.clip(np.rint(sy).astype(int),0,127),np.clip(np.rint(sx).astype(int),0,127)])
    V=np.array(V);cnt=np.array([(V==k).sum(0)+(0.5 if k==0 else 0) for k in range(-1,17)]);return cnt.argmax(0)-1
def outline(o):
    m=o>=0;g=np.zeros_like(m)
    for ax in(0,1):
        for v in(1,-1): g|=np.roll(m,v,ax)
    r=o.copy();r[g&~m]=0;return r
SL=.25
HEADS=keep(AT[1],(AT[1]>=5)&(AT[1]<=8)&(YY>=88))
def spearS(tip,L=61,N=False,SL=SL):
    """near-vertical spear, tip = tip pixel; N -> pointing up"""
    o=np.full((128,128),-1);s=-1 if N else 1
    for k in range(10,L):
        x=int(round(tip[0]-s*SL*k));y=tip[1]-s*k
        c=3 if (k//3)%3 else 2
        o[y,x-1]=0;o[y,x]=c;o[y,x+1]=1
    y=tip[1]-s*L;x=int(round(tip[0]-s*SL*L));o[y,x-1:x+2]=0
    h=HEADS if not N else HEADS[::-1,::-1]
    ys,xs=np.where(h>=0);ty=ys.min() if N else ys.max();tx=int(np.round(xs[ys==ty].mean()))
    return over(o,sh(h,tip[0]-tx,tip[1]-ty))
def south(sp_=True):
    a,b,c=AT[0],AT[1],AT[12]
    # torso, head, scarf and crossing arm of the original S thrust, without the far arm and the spear
    up=keep(b,(YY<=70)&~((XX<=55)&(YY<=63))&~((XX<=51)))
    hand=keep(b,rect(52,61,63,71)&(b>=0)); 
    arm=keep(c,poly([(39,36),(48,36),(49,43),(50,49),(55,50),(55,58),(46,59),(41,50)]))
    fist=keep(arm,rect(39,48,37,46))
    low=keep(c,(YY>=69)&(XX<=80)&(XX>=40))
    W=np.full((128,128),-1)
    W=over(W,sh(low,1,1));sho=keep(b,rect(49,56,44,56)&(b>=0));W=over(W,sh(sho,1,4));W=over(W,sh(arm,6,3));W=over(W,sh(up,0,2))
    sp=spearS((64,95),63);W=over(W,outline(keep(sp,YY>78)));W=over(W,sp);W=over(W,sh(fist,6,3));W=over(W,sh(hand,0,2))
    # thrust: lunging legs of S windup, body dropped, spear fully out
    low=keep(a,(YY>=71)&(XX<=84)&~((a>=5)&(XX>82)));la=keep(b,(YY<=66)&(XX<=57)&(XX>=49)&(YY>=45))
    T=over(np.full((128,128),-1),sh(low,0,1));T=over(T,sh(la,0,5));T=over(T,sh(up,0,5))
    sp=spearS((66,117),58);sp=sp if sp_ else keep(sp,YY<84);T=over(T,sp);T=over(T,sh(hand,0,5));T=over(T,sh(keep(b,rect(48,54,59,64)&(b>=0)),0,5))
    return W,T
def north(sp_=True):
    a,b,ne=AT[8],AT[9],AT[11]
    larm=keep(b,rect(50,58,50,65))
    body=keep(a,~((YY<=50)&(XX>=75))&~((XX<=58)&(YY>=53)&(YY<=72)&(XX<59))&(XX>=45)&(XX<=84))
    body[rect(45,52,60,75)]=-1
    arm=keep(a,poly([(75,42),(80,42),(86,48),(86,56),(80,62),(75,60)]));fist=keep(a,rect(75,81,42,47))
    W=over(body,sh(larm,0,2));W=over(W,arm)
    W=over(W,spearS((77,24),60,True,.08));W=over(W,fist)
    body=keep(b,(YY>=34)&~((XX>=73)&(YY>=50)&(YY<=69)))
    ex=keep(ne,poly([(68,56),(77,55),(83,47),(88,48),(87,56),(80,63),(72,66),(68,62)]))
    r=rot(ex,(71,60),45,(73,57))
    T=over(body,r);sp=spearS((75,8),60,True,.12);T=over(T,sp if sp_ else keep(sp,YY>36));T=over(T,keep(r,YY<=46))
    return W,T

def usersmear():
    u=np.load('atk/u.npy').astype(int);r,g,b=u[...,0],u[...,1],u[...,2];o=np.full((128,128),-1)
    m=(r-np.maximum(g,b)>25)&(XX>=73)&(YY<=58)&~((XX<77)&(YY>49))&~((XX<=86)&(YY>=51))
    lv=np.array([PAL[k][0] for k in(5,6,7,8)])
    cols=sorted({tuple(c) for c in u[m]});print('smear colours',len(cols))
    o[m]=5+np.abs(r[m][:,None]-lv[None]).argmin(1)
    return o
# hand anchor, tip of the smear, measured from the thrust frames
def smear(H,T,flip=1,w=1.0):
    """the user's cone in spear axes: long light blade, darker lower blade, notch at the hand, dark rim and dark tip"""
    H=V(*H);T=V(*T);u=T-H;L=np.hypot(*u);u/=L;n=V(-u[1],u[0])*flip
    p=lambda t,s:tuple(H+u*t*L+n*s*w)
    A,B,C=p(-.15,-8),p(0,8),p(.06,-.5)
    full=poly([A,p(.8,-2.6),p(.99,-1.2),p(1.0,1),p(.8,2.6),B,C])
    light=poly([p(-.09,-7),p(.8,-1.6),p(.86,-.4),p(.12,-2.6)])
    o=np.where(full,6,-1);o[light&full]=8
    inn=full.copy()
    for ax in(0,1):
        for v in(1,-1): inn&=np.roll(full,v,ax)
    o[full&~inn]=5
    t=((XX-H[0])*u[0]+(YY-H[1])*u[1])/L;o[full&(t>.86)]=5
    return o


def unspear(a,H,T,w=8):
    H=V(*H);T=V(*T);u=T-H;L=np.hypot(*u);u/=L
    t=(XX-H[0])*u[0]+(YY-H[1])*u[1];d=np.abs((XX-H[0])*u[1]-(YY-H[1])*u[0]);o=a.copy()
    o[(t>0)&(d<w)]=-1;return o
MIR={'W':'E','SW':'SE','NW':'NE'}
mx=lambda p:(127-p[0],p[1])
# clear-from point, spear tip, smear anchor, smear tip
GEO=dict(E=((98,58),(122,58),(93,58),(125,58)),SE=((88,79),(115,101),(85,77),(122,106)))
def soldier():
    F={}
    for i,d in enumerate(DIRS): F[d]=[AT[2*i],None,AT[2*i+1]]
    s=south();F['S']=[s[0],None,s[1]];n=north();F['N']=[n[0],None,n[1]]
    us=usersmear()
    for d in DIRS:
        T=F[d][2]
        if d in('NE','NW'):
            b=unspear(T if d=='NE' else T[:,::-1],(89,48),(114,33));r=over(us,b) if False else over(b,us)
            F[d][1]=r if d=='NE' else r[:,::-1]
        elif d in('E','W','SE','SW'):
            k=MIR.get(d,d);g=GEO[k] if d==k else tuple(mx(p) for p in GEO[k])
            b=unspear(T,g[0],g[1]);sm=smear(g[2],g[3],1 if d==k else -1,.95)
            F[d][1]=over(sm,b)
        elif d=='S':
            b=south(False)[1];sm=smear((59,80),(68,125),1);r=over(b,sm);F[d][1]=r
        else:
            b=north(False)[1];sm=smear((79,38),(75,2),1);F[d][1]=over(sm,b)
    return F
def shp(k):  # shield pixels of an original defender attack frame
    a,b=AD[k],recol(AT[k],8);return a!=b
def defender(F):
    G={}
    for i,d in enumerate(DIRS):
        L=[]
        for f in range(3):
            k=2*i+(0 if f==0 else 1);b=recol(F[d][f],8)
            if d=='S':
                m=fillrows(biggest(shp(1)));L.append(over(b,sh(keep(AD[1],m),4 if f==0 else 0,1 if f==0 else 5)))
            elif d=='N':
                m=biggest(shp(9)&(XX>=70));s=keep(AD[9],m);s=inward(s,'N',8);s=sh(s[:,::-1],4,2 if f==0 else 0);r=over(s,b)
                for y in np.where((s>=0).any(1))[0]:
                    x0=np.where(s[y]>=0)[0].min();q=(r[y]<0)&(np.arange(128)>x0)&(np.arange(128)<62);r[y,q]=1
                L.append(r)
            else: L.append(over(b,keep(AD[k],shp(k))))
        G[d]=L
    return G
def shooter():
    G={d:AG[i].copy() for i,d in enumerate(DIRS)}
    w,q=AG[2],AG[1]
    gun=keep(w,rect(33,81,47,69)&((YY>=50)|(XX<=52))&~((XX>=57)&(YY>=62)&(XX<=71))&~((XX>66)&(YY<51)))
    G['_gun']=gun
    for d in('SW','SE'):
        src=q if d=='SW' else AG[7][:,::-1]
        g=np.full((128,128),-1)
        for x in range(28,84):
            nx=x if x>=62 else 62-int(round((62-x)*.9))
            g[:,nx]=np.where(sh(gun,0,int(round(max(0,72-x)*.4)))[:,x]>=0,sh(gun,0,int(round(max(0,72-x)*.4)))[:,x],g[:,nx])
        body=keep(w,(YY>=60)&~(gun>=0));body=over(body,keep(src,YY<=57))
        body[(XX<=52)&(YY<72)&(gun>=0)]=-1
        r=over(body,g);G[d]=r if d=='SW' else r[:,::-1]
    n=AG[4];gm=(YY<=36)&(XX>=56)&(XX<=67)
    gun=keep(n,rect(58,67,20,35)&(n>=0));gun=over(gun,sh(keep(gun,YY>=30),0,6))
    b=n.copy();b[rect(56,67,0,35)&(YY<36)]=-1;b[(XX<57)&(YY<=48)]=-1;b[(YY==36)&(b>=0)]=0
    hel=AG[4];b=over(b,keep(sh(AG[3],0,0),rect(200,201,0,1)))
    c=[x for x in range(128) if n[36,x]>=0]
    r=over(sh(gun,15,8),b);G['N']=r
    return G
if __name__=='__main__':
    F=soldier();D=defender(F);b=(2,1,126,127)
    for n,X in(('s',F),('d',D)):
        grid([X[d][f] for d in('S','SW','W') for f in range(3)],f'atk/{n}1.png',4,b,cols=3)
        grid([X[d][f] for d in('N','NE','E','SE') for f in range(3)],f'atk/{n}2.png',4,b,cols=3)
    print([(d,sum((F[d][f][:,::-1]!=F[MIR[d]][f]).sum() for f in range(3))) for d in MIR])
    G=shooter();grid([G['S'],G['SE'],G['N'],AG[4]],'atk/g1.png',6,(28,16,100,100))
