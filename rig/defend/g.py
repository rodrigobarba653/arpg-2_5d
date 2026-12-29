from a import *
import rig, getup
from seg import comps
from getup import Canvas,cap,ramp
B=[recol(AT[2*i],8) for i in range(8)];B[0]=recol(AT[1],8)
by=lambda m:np.roll(m,1,0)|np.roll(m,-1,0)|np.roll(m,1,1)|np.roll(m,-1,1)
P=lambda *p:poly(list(p))
def ov(b,t): return np.where(t>=0,t,b)
def arm(sh,el,ha,dark=0,pad=True):
    """bent arm in the sprite plane, same pieces as the rest: pad with golden edge, arm, purple cuff, golden wrist, hand"""
    cv=Canvas('S');cam=cv.cam;T=lambda q:(q[0]+.5-64)*cam.R+(rig.Y0-q[1]-.5)*cam.U+(q[2] if len(q)>2 else 0)*cam.C
    s,e,h=T(sh),T(el),T(ha)
    cv.part(lambda p:cap(p,s,e,3.0,2.7)[0],(s+e)/2,12,lambda p,n,L:ramp(L,1,(.50,.72,9)),30,dark=dark)
    if pad:
        pa=(e-s)/np.linalg.norm(e-s);pc=s+pa*.4
        def pd(p):
            q=p-pc;t=q@pa;rr=np.linalg.norm(q-t[:,None]*pa,axis=1);return np.maximum(np.hypot(rr,np.where(t<0,t,t*.55))-4.2,t-3.9)
        cv.part(pd,pc,6.5,lambda p,n,L:np.where((p-pc)@pa>2.55,np.where(L>.8,12,np.where(L>.52,11,10)),ramp(L,1,(.50,.72,.90))),32,dark=dark)
    def fo(p,n,L):
        t=((p-e)@(h-e))/((h-e)@(h-e));c=ramp(L,1);c=np.where((t>.36)&(t<.58),np.where(L>.78,15,np.where(L>.5,14,13)),c)
        return np.where((t>=.58)&(t<.76),np.where(L>.8,12,np.where(L>.6,11,10)),c)
    cv.part(lambda p:cap(p,e,h,2.8,2.4)[0],(e+h)/2,12,fo,30,dark=dark)
    cv.part(lambda p:np.linalg.norm(p-h,axis=1)-2.9,h,4,lambda p,n,L:ramp(L,1,(.45,.70,.90)),31,bias=1.2)
    cv.finish();c,pi=cv.c.copy(),cv.p;f=c>=0
    c[(pi==30)&by((pi==32)&(c>=9))]=0;c[(pi==30)&by(pi==31)&(c<9)]=0
    c[~f&by(f)]=0;return c,(pi==31)
def spear(bt,tp,bl=14):
    """vertical spear: 3px shaft with dark edges, blade with rim; bt butt, tp tip (screen)"""
    o=np.full((128,128),-1);A,Z=V(*bt),V(*tp);v=Z-A;Ln=np.hypot(*v);u=v/Ln;S_=Z-u*bl
    cx=np.floor(A[0]+(YY-A[1])*u[0]/u[1]).astype(int);t=(YY-A[1])*u[1]+(XX-A[0])*u[0];k=(t>=0)&(t<=Ln-bl+2)
    o[k&(np.abs(XX-cx)==1)]=1;m=k&(XX==cx);o[m]=np.where((t//2.5).astype(int)%2==0,3,2)[m];o[m&(t<1)]=1
    pr=V(-u[1],u[0]);
    if pr[0]<0: pr=-pr
    Q=lambda s,w:tuple(S_+u*bl*s+pr*w)
    fl_=poly([Q(-.30,4.2),Q(.35,2.5),Q(1.02,.4),Q(1.02,-.4),Q(.35,-2.5),Q(-.30,-4.2),Q(.08,0)]);inn=fl_&np.roll(fl_,1,0)&np.roll(fl_,-1,0)&np.roll(fl_,1,1)&np.roll(fl_,-1,1)
    w=(XX+.0-S_[0])*pr[0]+(YY-S_[1])*pr[1];o[fl_]=np.where(~inn,13,np.where(w>.6,16,np.where(w>-.5,15,14)))[fl_];return o
def crouch(a,y,dy,dx=0,b0=None):
    """drop everything above row y by dy (the rows at the waist are covered)"""
    up=np.where(YY<y,a,-1);lo=np.where(YY>=y,a,-1);return ov(lo,sh(up,dx,dy))
def shield(i,pl):
    m=poly(pl)&(U[i]>=0);return keep(U[i],m)
SHP=dict(S=[(56,54),(79,54),(79,77),(74,84),(69,88),(66,88),(61,84),(56,76)],SW=[(44,51),(67,51),(67,73),(60,82),(56,85),(53,83),(46,75),(44,62)],W=[(41,47),(55,47),(58,51),(57,72),(50,81),(47,79),(42,70)])
def rim(a): # close the outline where something was erased
    f=a>=0;o=a.copy();o[~f&by(f&(a>0))]=0;return o
def build():
    R={};PT={}
    # ---- S
    b=ov(B[0],keep(U[0],~poly(SHP['S'])&~((U[0]==B[0]))&(YY>70)&(XX>52)));b=np.where((YY>=78)&(XX<=63)&(U[0]>=0)&~poly(SHP['S']),U[0],b)
    b[(YY>=78)&(XX<=64)&(U[0]<0)]=-1;b[(YY>=87)&(XX<=67)&(XX>=62)]=-1
    b[(XX<=56)&(YY<72)]=-1;b[(XX<=60)&(YY>=60)&(YY<74)&(XX<=57)]=-1
    b=rim(b);b=crouch(b,70,3);s=sh(shield(0,SHP['S']),-2,-1);a,h=arm((54,57),(48,66),(49,74));sp=spear((47,97),(50,24))
    PT['S']=(b,s,a,h,sp,'front')
    # ---- SW
    b=B[1].copy();b[(XX<40)]=-1;b[P((26,45),(55,45),(56,50),(54,54),(57,58),(56,70),(26,75))]=-1
    b[(XX>=70)&(YY<=48)]=-1;b[(XX>=74)&(YY<=52)]=-1;b[(XX>=76)&(YY<58)]=-1;b[P((70,46),(77,46),(77,54),(72,51),(70,49))]=-1;b=rim(b)
    for y in range(38,45):       # helmet edge that the raised hand was covering: mirror of the other side
        l_=np.where(b[y]>=0)[0];l_=l_[l_>=50].min();b[y,125-l_+1:74]=-1;b[y,125-l_]=0
    b=crouch(b,70,3,-2);s=sh(shield(1,SHP['SW']),0,2);a,h=arm((73,61),(80,69),(80,77));sp=spear((79,95),(83,26))
    PT['SW']=(b,s,a,h,sp,'front')
    # ---- W
    b=B[2].copy();b[P((30,50),(56,48),(57,56),(57,68),(30,75))]=-1;b[(XX>=74)&(YY<61)]=-1
    hd=recol(rig.head('W'),8);ha_=np.where((hd>=0).any(1))[0][0];hx=np.where(hd[ha_+4]>=0)[0];bx=np.where(b[37+4]>=0)[0]
    t62=b[62].copy();b[(YY<59)]=-1
    for y in(58,59,60,61): b[y]=t62
    b=ov(b,sh(hd,bx.min()-hx.min(),37-ha_));b=rim(b);b=crouch(b,68,3,-2);s=sh(shield(2,SHP['W']),2,1);a,h=arm((73,63),(81,70),(82,78));sp=spear((82,92),(85,25))
    PT['W']=(b,s,a,h,sp,'front')
    # ---- NW / N : the shield is on the far side, body already covers it
    for i,d,pol,ar,spp in((3,'NW',[(76,20),(110,20),(110,64),(78,64),(77,58),(77,50)],((78,61),(85,68),(84,76)),((84,94),(87,22))),
                          (4,'N',[(75,20),(110,20),(110,64),(77,64),(77,52),(75,49)],((78,61),(85,68),(84,76)),((84,95),(87,23)))):
        full=U[i].copy();full[poly(pol)]=-1;full[(XX>=76)&(YY<50)]=-1
        bd=B[i].copy();bd[poly(pol)]=-1;bd[(XX>=76)&(YY<50)]=-1
        tip=P((24,60),(39,60),(41,66),(41,76),(24,76)) if d=='NW' else P((30,62),(47,62),(52,68),(52,76),(30,76))
        full[tip]=-1;bd[P((24,56),(48,56),(48,76),(24,76)) if d=='NW' else tip]=-1
        m=(full>=0)&(bd<0);s=keep(full,m);s[s>=13]=1;b2=crouch(rim(bd),67,3,-1 if d=='NW' else 0)
        for y in range(128):              # inside of the shield continues behind the body
            q=np.where(s[y]>=0)[0]
            if len(q)==0 or y>78: continue
            w_=np.where((b2[y]>=0)&(np.arange(128)>q.min()))[0]
            if len(w_)==0: continue
            g=(s[y]<0)&(np.arange(128)>q.min())&(np.arange(128)<=w_.min()+3);top_=(s[y-1][q.max()] if False else None);s[y][g]=2 if y>np.where((s>=0).any(1))[0][0]+3 else s[y][q.max()]
        PT[d]=(rim(bd),s,*arm(*[(x_-(d=='NW')*(j_==0),y_+1) for j_,(x_,y_) in enumerate(ar)]),spear(*spp),'back')
    return PT
def comp(PT):
    R={}
    for d,(b,s,a,h,sp,k) in PT.items():
        if k=='front': q_=sp.copy();q_[(YY>84)&(b>=0)]=-1;r=ov(ov(b,a),q_);r=np.where(h&(a>=0),a,r);r=ov(r,s);r[(r<0)&by(s>0)]=0
        else:
            b2=crouch(b,67,3,-1 if d=='NW' else 0);r=ov(s,ov(a,b2));r=ov(r,np.where((b2<0),sp,-1));r=np.where(h,a,r)
        C,n=comps(r>=0)          # nothing floating around the figure
        if n>1:
            z=[(C==c).sum() for c in range(1,n+1)];r[(C>0)&(C!=1+int(np.argmax(z)))]=-1
        R[d]=r
    for x,y in(('NE','NW'),('E','W'),('SE','SW')): R[x]=R[y][:,::-1].copy()
    return R
if __name__=='__main__':
    R=comp(build());grid([R[d] for d in('S','SW','W','NW','N')]+[R['SE']],'def/r1.png',8,(26,18,106,106),cols=3)
    b=(20,14,108,106);w,h_=88*3,92*3;o=Image.new('RGBA',(8*w,2*h_),(150,150,150,255))
    for i,d in enumerate(DIRS):
        for k,a_ in enumerate((U[i],R[d])): im=img(a_).convert('RGBA').crop(b).resize((w,h_),0);o.alpha_composite(im,(i*w,k*h_))
    o.save('def/r2.png');np.save('def/R.npy',R,allow_pickle=True)
