from atkview import *
from body import *
from body import rx,rz,ik,cap
from atkm import poly
import trio
import rig
def ramp(L,b,th=(.50,.72,9)):
    return b+(L>th[0]).astype(int)+(L>th[1])+(L>th[2])
class Canvas(rig.Canvas):
    def part(s,sdf,c,rad,mat,pid,bias=0,dark=0,lip=.8):
        U,C,R=s.cam.U,s.cam.C,s.cam.R
        def m2(p,n,L): return mat(p,n,.30*(n@U)+.88*(n@C)-dark)
        super().part(sdf,c,rad,m2,pid,bias,0,lip)

LAST={}
def render2(d,P):
    cv=Canvas(d);cam=cv.cam
    H=V(P.get('hx',0),P.get('hy',0),P['hip']);lean=P['lean'];tw=P.get('twist',0);roll=0
    lp=P.get('pelvis',lean*.5)
    up=lambda p:H+rx(rz(np.asarray(p,float),tw),lean)
    dn=lambda q:rz(rx(q-H,-lean),-tw)
    gnd=lambda p,s:np.maximum(s,.0-p[:,2])
    knees={}
    BK=d in('N','NE','NW');SD=d in('W','E')
    def smooth(nx,ny,tilt):            # nx,ny: position around the body, tilt: rotation of that ring to the world
        v=nx[:,None]*tilt(V(1,0,0))+ny[:,None]*tilt(V(0,1,0));u=v@cam.U
        if d in('NE','E'): u=-u
        if d=='N': return 1+(np.abs(u)<.90).astype(int)+(np.abs(u)<.70)
        if BK: return 1+(u>-.62).astype(int)+((u>-.30)&(u<.86))
        return 1+(u<.80).astype(int)+((u<.50)&(u>-.90))
    for sgn,k in((1,'R'),(-1,'L')):
        F=P['foot'+k];ank,pit=F[0],F[1];pole=F[2] if len(F)>2 else V(sgn*.12,1,.1);yaw=F[3] if len(F)>3 else -sgn*.16
        h=H+rx(V(4.6*sgn,0,-3),lp);kn,an=ik(h,ank,12,12.2,pole);knees[k]=kn
        far=.10 if (cam.C@V(sgn,0,0))<-.3 else 0;pd=20 if sgn>0 else 21
        cv.part(lambda p,a=h,b=kn:cap(p,a,b,4,3.6)[0],(h+kn)/2,14,(lambda p,n,L:ramp(L,1,(.30,.54,9))) if lean<.9 else (lambda p,n,L:np.minimum(ramp(L,1),2)),10 if lean<.9 else pd,dark=.0 if lean<.9 else .15+far)
        def shin(p,n,L,a=kn,b=an):
            t=((p-a)@(b-a))/((b-a)@(b-a));c=np.minimum(ramp(L,1,(.50,.80,9)),3);c=np.where((t>.60)&(t<.74)&(L>.3),4,c);return np.where((t>.50)&(t<=.60)|(t>=.74)&(t<.84),1,c)
        cv.part(lambda p,a=kn,b=an:cap(p,a,b,3.4,2.5)[0],(kn+an)/2,12,shin,pd,dark=far)
        f=rz(rx(V(0,1,0),-pit),yaw);uu=rz(rx(V(0,0,1),-pit),yaw);he=an+f*-1.2-uu*.3;to=an+f*4.4-uu*1.0
        def boot(p,a=he,b=to,c=an,uu=uu): return np.maximum(cap(p,a,b,2.9,2.1)[0],-((p-c)@uu)-2.5)
        def bootc(p,n,L,c=an,f=f,uu=uu):
            k=(p-c)@f;col=ramp(L,1,(.52,.80,9));col=np.where(k<-1.2,np.minimum(col,1+(L>.8)),np.minimum(col,3))
            return np.where((n@uu)<-.8,np.where(np.abs(k-.5)<.8,1,2),col)
        cv.part(boot,(he+to)/2,9,bootc,pd,dark=far)
    # skirt in pelvis space, cut by the ground, plus cloth over the raised thigh(s)
    ztop,zbot=.6,-15.5+P.get('hemup',0);loc=lambda p:rx(p-H,-lp);kl={k:loc(knees[k]) for k in 'RL'}
    fo=P.get('follow',.62);kR,kL=[np.clip(kl[k][1],-6,9)*fo for k in 'RL'];wd=P.get('flare',0);thin=P.get('thin',1)
    def sk(p):
        q=loc(p).copy();k=np.clip((ztop-q[:,2])/(ztop-zbot),0,1.1);s=np.clip(q[:,0]/5,-1,1)*.5+.5
        off=(kR*s+kL*(1-s))*k**1.3;sp=abs(kR-kL)*.28;a=7.6+(3.3+wd)*k;b=(6.0+(2.2+sp+wd)*k)*thin;q[:,1]-=off;return q,k,a,b
    def skirt(p):
        q,k,a,b=sk(p);r=np.sqrt((q[:,0]/a)**2+(q[:,1]/b)**2);side=(r-1)*np.minimum(a,b)
        return gnd(p,np.maximum(side,np.maximum(q[:,2]-ztop,zbot-q[:,2])))
    def skc(p,n,L):
        q,k,a,b=sk(p);c=ramp(L,1,(.45,.66,9));x=np.abs(q[:,0]);fr=q[:,1]>0
        if BK or SD: c=smooth(q[:,0]/a,q[:,1]/b,lambda v:rx(v,lp))
        c=np.where(fr&(x<4.9)&(x>1.2)&(x<3.5),np.where(L<.35,6,np.where(q[:,2]>-2.5,6,np.where(q[:,2]>-7,7,8))),c);c=np.where(fr&(x>=4.7)&(x<5.6),0,c);c=np.where(fr&(x>=5.6)&(x<6.8)&(L>.3),np.where(q[:,2]<-10,7,np.where(q[:,2]<-5,6,5)),c)
        ax_=rx(V(0,0,1),lp);c=np.where((q[:,2]<zbot+1.3)|(p[:,2]<1.0)&(q[:,2]<-9),np.where(L>.84,8,np.where(L>.58,7,6)),c);return np.where((n@ax_)<-.75,0,c)
    cv.part(skirt,H+rx(V(0,0,-7),lp),23,skc,10,lip=.5)
    def clo(p,L):
        if not(BK or SD): return ramp(L,1,(.30,.54,9))
        q,k,a_,b_=sk(p);return smooth(np.clip(q[:,0]/a_,-1,1),np.clip(q[:,1]/b_,-1,1),lambda v:rx(v,lp))
    for k in P.get('cloth',''):
        sg=1 if k=='R' else -1;a=H+rx(V(4.0*sg,0,-2),lp);b=a+(knees[k]-a)*.86
        cv.part(lambda p:np.maximum(cap(p,a,b,5.4,5.2)[0],((p-b)@((b-a)/np.linalg.norm(b-a)))-1),(a+b)/2,17,
            lambda p,n,L:np.where(((p-b)@((b-a)/np.linalg.norm(b-a)))>-.5,np.where(L>.7,7,6),clo(p,L)),10)
    def torso(p):
        q=dn(p);k=np.clip((q[:,2])/15,0,1);a=7.4+1.2*k;b=5.7+.4*k
        r=np.sqrt((q[:,0]/a)**2+(q[:,1]/b)**2);s=(r-1)*b;v=np.abs(q[:,2]-8)-8.5
        return gnd(p,np.where((s>0)&(v>0),np.hypot(s,v),np.maximum(s,v)))
    def toc(p,n,L):
        q=dn(p);c=ramp(L,1,(.52,.70,9));x=np.abs(q[:,0]);fr=q[:,1]>0
        c=np.where(fr&(x>1.2)&(x<3.5),np.where(q[:,2]>9,7,8)-(L<.5),c);z=q[:,2]
        if BK or SD: c=np.where(fr&(x<3.5),c,smooth(q[:,0]/8,q[:,1]/6,lambda v:rx(rz(v,tw),lean)))
        c=np.where(fr&(x>5.4)&(x<6.3),1,c);c=np.where(~fr&(z>12.2),np.minimum(c,2),c)
        c=np.where((z<3.3)&(z>1.2),22,c);c=np.where((z<=1.2),0,c);c=np.where((z>=3.3)&(z<4.4),0,c)
        return np.where(fr&(x<1.7)&(z<3.4)&(z>1.2),12-(x>.9),c)
    cv.part(torso,up((0,0,8)),15,toc,11,lip=.7,dark=-.12*max(0,cam.C[1])*(lean>.1))
    c0,ax,L0,L1=P['spear'];ax=ax/np.linalg.norm(ax)
    for sgn,k in((1,'R'),(-1,'L')):
        sh=up((9.6*sgn,0,13.0));hd=P['hand'+k];pole=P.get('pole'+k,V(sgn*.7,-.7,-.8));el,ha=ik(sh,hd,9.2,9.6,pole);pd=30 if sgn>0 else 33
        far=.08 if (cam.C@V(sgn,0,0))<-.3 else 0
        cv.part(lambda p:cap(p,sh,el,3.0,2.7)[0],(sh+el)/2,11,lambda p,n,L:ramp(L,1,(.50,.72,9)),pd,dark=far)
        pa=(el-sh)/np.linalg.norm(el-sh);pc=sh+pa*.6+V(sgn*.3,0,.2)
        def pad(p):
            q=p-pc;t=q@pa;rr=np.linalg.norm(q-t[:,None]*pa,axis=1);tt=np.where(t<0,t,t*.55)
            return np.maximum(np.hypot(rr,tt)-4.35,t-3.9)
        def padc(p,n,L):
            t=(p-pc)@pa;c=ramp(L,1,(.50,.72,.90));return np.where(t>2.55,np.where(L>.80,12,np.where(L>.52,11,10)),c)
        cv.part(pad,pc,6.5,padc,pd+2,dark=far)
        cv.part(lambda p:cap(p,el,ha,2.9,2.5)[0],(el+ha)/2,10,
          lambda p,n,L:(lambda t,c:np.where((t>.5)&(t<.70),np.where(L>.78,7,np.where(L>.5,6,5)),np.where((t>=.70)&(t<.82),np.where(L>.8,12,np.where(L>.6,11,10)),c)))(((p-el)@(ha-el))/((ha-el)@(ha-el)),ramp(L,1)),pd,dark=far)
        cv.part(lambda p:np.linalg.norm(p-ha,axis=1)-3.0,ha,4,lambda p,n,L:ramp(L,1,(.45,.70,.90)),pd+1,bias=1.2)
    a=c0-ax*L0;b=c0+ax*L1
    # scarf + helmet
    nk=up((0,0,14.6));hp=lean+P.get('nod',0);yw=P.get('yaw',0);hup=lambda p:nk+rx(rz(np.asarray(p,float),yw),hp);hdn=lambda p:rz(rx(p-nk,-hp),-yw)/V(.93,.93,.90)
    def scf(p):
        q=dn(p);q=q-V(0,0,15.3);r=np.sqrt((q[:,0]/1.12)**2+(q[:,1])**2);return np.hypot(np.maximum(np.abs(r-5.2)-2.6,0),q[:,2]-.12*q[:,1]*-1)-2.7
    def scc(p,n,L):
        q=dn(p);a_=np.abs(np.arctan2(q[:,0],q[:,1]));w=np.sin(q[:,2]*2.1+np.cos(a_)*2.4);th=(.22,.45,.86) if BK else (.42,.62,.80);c=5+(L>th[0])+(L>th[1])+(L>th[2]);return np.where(w<-.62,np.maximum(c-2,5),np.where(w<.1,np.maximum(c-1,5),c))
    cv.part(scf,up((0,0,15.3)),14,scc,45,lip=.75)
    def helm(p):
        q=hdn(p);rr=np.hypot(q[:,0],q[:,1]*.98);cyl=np.maximum(rr-8.5,np.maximum(q[:,2]-11,-q[:,2]+0.5));dm=(((np.hypot(q[:,0]/9.1,q[:,1]/9.2)**2.7+np.abs(np.maximum(q[:,2]-11,0)/7.6)**2.7)**(1/2.7))-1)*7.6
        return .9*np.minimum(cyl,np.where(q[:,2]>10.5,dm,np.maximum(dm,1)))
    def helc(p,n,L):
        q=hdn(p);z=q[:,2];an=np.abs(np.arctan2(q[:,0],q[:,1]));fr=an<1.05
        c=np.where(z>11.6,ramp(L,1,(.42,.66,.895)),ramp(L,1,(.48,.74,9)))
        c=np.where(fr&(z>4.6)&(z<=9),0,c)
        return c
    def band(p):
        q=hdn(p);return np.maximum(np.hypot(q[:,0],q[:,1]*.98)-9.0,np.abs(q[:,2]-10.2)-1.05)
    def bandc(p,n,L):
        q=hdn(p);an=np.abs(np.arctan2(q[:,0],q[:,1]));return np.where((an<.5)|(an>2.8),12,np.where((an<1.0)|(an>2.3),11,10))
    for sg in(1,-1):
        def hub(p): q=hdn(p);return np.maximum(np.hypot(q[:,1],q[:,2]-10.2)-2.35,np.abs(q[:,0]-sg*9.0)-1.3)
        def hubc(p,n,L):
            q=hdn(p);r_=np.hypot(q[:,1],q[:,2]-10.2);u=(p-hup((sg*9.0*.93,0,10.2*.9)))@cam.U-.35*((p-hup((sg*9.0*.93,0,10.2*.9)))@cam.R);return np.where(r_<1.0,9,np.where(u>1.15,12,np.where(u>-.5,11,10)))
        cv.part(hub,hup((sg*9.0*.93,0,10.2*.9)),4,hubc,52)
    cv.part(band,hup((0,0,9)),13,bandc,51)
    cv.part(helm,hup((0,0,9)),15,helc,50,lip=.75)
    cv.finish();c,pi,z=cv.c,cv.p,cv.z
    hm=pi==50                              # helmet slivers poking out through the back belong to the tunic
    if hm.any() and BK:
        g_=np.zeros_like(hm);y0_=np.where((pi>=50).any(1))[0][0];g_[y0_]=(pi>=50)[y0_]
        for _ in range(60):
            for q_ in((0,1),(0,-1),(1,0),(-1,0)): g_|=np.roll(g_,q_,(0,1))&(pi>=50)
        sl=hm&~g_;c[sl]=3;pi[sl]=11;z[sl]+=0
    belt=c==22;c[belt]=3
    if (BK or SD) and lean<.9:            # the tunic is one smooth piece: shade it across each row like the original
        for pd_ in(10,11):
            for y in range(128):
                xs_=np.where((pi[y]==pd_)&~belt[y])[0]
                if len(xs_)<4: continue
                x0,x1=xs_.min(),xs_.max();n_=x1-x0
                for x in xs_:
                    if not 1<=c[y,x]<=3: continue
                    e=x-x0;g=x1-x
                    if d in('NE','E'): e,g=g,e
                    if d=='N': k_=min(e,g);v_=1 if k_<2 else 2 if k_<4 else 3
                    elif BK: v_=1 if e<.16*n_ else 2 if e<.32*n_ or g<2 else 3
                    else: v_=1 if g<.16*n_ else 2 if g<.32*n_ or e<2 else 3
                    c[y,x]=v_
        if BK:                             # soft shadow of the scarf on the back
            sc_=pi==45;a1=np.roll(sc_,1,0)|np.roll(sc_,2,0);a2=np.roll(sc_,3,0);t_=(pi==11)&~belt&(c>=1)&(c<=3)
            c[t_&a1]=1;c[t_&a2&~a1]=np.minimum(c,2)[t_&a2&~a1]
        c[belt&(c>=1)]=3
        for y in range(128):
            xs_=np.where(belt[y])[0]
            if len(xs_)>5: c[y,xs_[[0,1,-1,-2]]]=2
    out=c.copy();f=c>=0;LAST['pid']=pi.copy();LAST['sp']=np.zeros((128,128),bool)
    for ddy,ddx in((0,1),(0,-1),(1,0),(-1,0)):
        nf=np.roll(f,(ddy,ddx),(0,1));np_=np.roll(pi,(ddy,ddx),(0,1));nz=np.roll(z,(ddy,ddx),(0,1))
        out[~f&nf&(np_>=0)]=0;out[f&nf&(np_!=pi)&(nz>z+1.3)]=0
    def by(m): return np.roll(m,1,0)|np.roll(m,-1,0)|np.roll(m,1,1)|np.roll(m,-1,1)
    bn,hb=pi==51,pi==52;hc=(pi==50)&f
    front=np.zeros_like(bn)
    out[hc&(by(bn)|by(hb))]=np.where(d in('S','SW','SE','W','E'),0,1)
    out[bn|hb]=c[bn|hb]                    # the dome never paints its contour over the golden band
    out[bn&by(hb)]=0
    if d in('S','SW','SE') and .9<lean<1.4: # head bowed to the viewer: the rim of the dome hides the band, keep it as a 1px line
        q3=[cam.proj(hup((9.5*.93*np.sin(t),9.5*.93*np.cos(t),10.0*.9))) for t in np.linspace(-1.35,1.35,200)]
        ln=np.zeros_like(bn)
        for i_,p3 in enumerate(q3):
            x_=int(p3[0]);col=np.where((pi[:,x_]==50)|bn[:,x_])[0]
            if len(col)==0: continue
            y_=int(p3[1])
            if (pi[y_,x_]==50 or bn[y_,x_]) and not hb[y_,x_]: ln[y_,x_]=True
        if bn.sum()<14:
            out[bn]=0;out[ln]=11;out[by(ln)&~ln&((pi==50)|bn)]=0
            xs_=np.where(ln.any(0))[0];m_=xs_.mean();out[ln&(np.abs(np.arange(128)[None]-m_)<2.6)]=12
    lone=(out==0)&((pi==10)|(pi==11))&f;nz_=sum(np.roll(out==0,v,a_).astype(int) for v in(1,-1) for a_ in(0,1));lone&=(nz_==0)
    for y,x in zip(*np.where(lone)): out[y,x]=np.median([out[y-1,x],out[y+1,x],out[y,x-1],out[y,x+1]])
    for q_ in(32,35):                     # dark line under the golden edge of the pad
        out[(pi==q_-2)&by((pi==q_)&(c>=9))]=0
    yy,xx=np.mgrid[0:128,0:128];A=cam.proj(a);B=cam.proj(b);T=cam.proj(b+ax*15)
    body=z.copy();body[c<0]=-999
    for _ in range(1):                       # the black contour belongs to its body part
        g=body.copy()
        for q_ in((0,1),(0,-1),(1,0),(-1,0)): g=np.maximum(g,np.where(body<-900,np.roll(body,q_,(0,1)),-999))
        body=g
    v=(B-A)[:2];Ln=np.hypot(*v);u=v/max(Ln,1e-6);X=xx+.5-A[0];Y=yy+.5-A[1];t=X*u[0]+Y*u[1]
    maj=np.abs(u[0])>=np.abs(u[1])           # distance along the minor axis keeps the line exactly 3px
    if maj: ds=np.abs(yy-np.floor(A[1]+(xx+.5-A[0])*u[1]/u[0]))
    else:   ds=np.abs(xx-np.floor(A[0]+(yy+.5-A[1])*u[0]/u[1]))
    dz=A[2]+(B[2]-A[2])*np.clip(t/max(Ln,1e-6),0,1);k=(t>=-.5)&(t<=Ln+2)&(ds<=1)&(dz+1.2>body)
    core=(ds==0)&(t>.8);out[k]=np.where(core,np.where((t//2.5).astype(int)%2==0,3,2),1)[k];LAST['sp']|=k
    dv=(T-B)[:2];l=np.hypot(*dv);dr=dv/max(l,1e-6);l=max(l,12.5);pr=V(-dr[1],dr[0])
    if (pr[0]<0 if abs(dr[0])<.4 else pr[1]>0): pr=-pr      # light on the upper / right side
    P_=lambda s_,w_:tuple(B[:2]-.5+dr*l*s_+pr*w_)
    full=poly([P_(-.30,4.2),P_(.35,2.5),P_(1.02,.4),P_(1.02,-.4),P_(.35,-2.5),P_(-.30,-4.2),P_(.08,0)])
    inn=full.copy()
    for q_ in((0,1),(0,-1),(1,0),(-1,0)): inn&=np.roll(full,q_,(0,1))
    rel=np.stack([xx+.5-B[0],yy+.5-B[1]],-1);w=rel@pr;s_=(rel@dr)/l
    bl=np.where(w>.6,8,np.where(w>-.5,7,6));bl=np.where(~inn,5,bl)
    hz_=B[2]+(T[2]-B[2])*np.clip(s_,0,1);k=full&(hz_+1.5>body);out[k]=bl[k];LAST['sp']|=k
    return out
SIDE=dict(S=-1,SW=1,W=1,NW=1,N=-1,NE=-1,E=-1,SE=-1)
PLANT=dict(S=(14,15),SW=(14,15),W=(13,18),NW=(20,9),N=(15,14),NE=(15,15),E=(13,19),SE=(18,4))
HG=dict(S=34,SW=34,W=32,NW=36,N=34,NE=34,E=32,SE=38)
def poses(d):
    s=SIDE[d]
    gs=V(14,4,1.4);ga=V(.10,1,0)
    p0=dict(hip=5.5,hy=-5,lean=1.5,pelvis=1.52,twist=0,follow=.2,thin=.8,nod=-.3 if d in('N','NE','NW') else 0,yaw=1.15*s,
        footR=(V(8.5,-31,4),-1.9,V(1,0,-.1),-.5),footL=(V(-7,-32,4),-1.9,V(-1,.0,.0),.5),
        handR=V(14.5,22,2.6),handL=V(-13,22,2.6),poleR=V(1,-.2,.1),poleL=V(-1,-.2,.1),spear=(gs+ga*12,ga,38,20))
    p1=dict(hip=13,hy=-11,lean=1.08,pelvis=.62,follow=.5,nod=-.5 if d in('S','SW','SE') else -.15,yaw=.25*s,hemup=1,
        footR=(V(6,-23,3.6),-1.7,V(.1,.4,-1)),footL=(V(-6,-22,3.6),-1.7,V(-.1,.4,-1)),
        handR=V(12.5,10,3),handL=V(-10.5,9.5,2.6),poleR=V(.5,-1,.2),poleL=V(-.5,-1,.2),spear=(V(12.5,10,1.6),ga,35,20))
    ax=V(-.10,-.06,1);ax/=np.linalg.norm(ax);bs=V(*PLANT[d],0)
    p2=dict(hip=15.5,hy=-3,lean=.42,pelvis=.1,follow=.7,nod=-.10,hemup=1.5,cloth='L',flare=.5,
        footR=(V(6,-13.5,3.8),-1.5,V(.1,.5,-1)),footL=(V(-6.5,9,3),0,V(-.15,.8,1)),
        handR=bs+ax*HG[d],handL=V(-6.8,13.5,15.5),poleR=V(.35,-.4,-1),poleL=V(-.3,-.2,-1),spear=(bs,ax,0,61))
    p3=dict(hip=24.5,hy=-2,lean=.36,pelvis=.12,follow=.75,nod=-.12,flare=.3,
        footR=(V(6.5,-8,4),-.35),footL=(V(-6.5,7.5,3),0),
        handR=bs+ax*(HG[d]+7),handL=V(-7.5,13,22.5),poleR=V(.35,-.4,-1),poleL=V(-.3,-.2,-1),spear=(bs,ax,0,61))
    return p0,p1,p2,p3
IDL=[idx16(f) for f in frames('up/11.png')]
def job2(a): return render2(a[0],poses(a[0])[a[1]])
def allframes():
    with Pool() as p:R=p.map(job2,[(d,k) for d in DIRS for k in range(4)])
    return {d:R[i*4:i*4+4]+[IDL[i*5]] for i,d in enumerate(DIRS)}
if __name__=='__main__':
    F=allframes()
    for n,D in((1,DIRS[:4]),(2,DIRS[4:])): grid([a for d in D for a in F[d]],f'up/r{n}.png',4,(14,18,114,112),cols=5)
