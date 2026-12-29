from rig import *
from rig import head as head_
HEADS={}
def head(d):
    if d not in HEADS:
        o=head_(d)
        if d=='SW': o[48:,:55][o[48:,:55]<5]=-1
        if d=='SE': o[48:,:55][o[48:,:55]<5]=-1
        HEADS[d]=o
    return HEADS[d]
def rx(p,a):  # pitch: positive leans forward (+y)
    c,s=math.cos(a),math.sin(a);p=np.asarray(p,float);o=p.copy();o[...,1]=p[...,1]*c+p[...,2]*s;o[...,2]=-p[...,1]*s+p[...,2]*c;return o
def rz(p,a):
    c,s=math.cos(a),math.sin(a);p=np.asarray(p,float);o=p.copy();o[...,0]=p[...,0]*c-p[...,1]*s;o[...,1]=p[...,0]*s+p[...,1]*c;return o
def ik(a,b,l1,l2,pole):
    v=b-a;L=np.linalg.norm(v);L2=min(L,l1+l2-.05);u=v/max(L,1e-6);b=a+u*L2
    x=(l1*l1-l2*l2+L2*L2)/(2*L2);h=math.sqrt(max(l1*l1-x*x,0));w=pole-(pole@u)*u;w/=np.linalg.norm(w)+1e-9
    return a+u*x+w*h,b
def ell(p,c,r):
    k=(p-c)/r;n=np.linalg.norm(k,axis=1);return (n-1)*min(r)
# original upper body: cut row, spear butt line, hand circle(s) hanging below the belt
UP=dict(S=(67,(60,63),(95,79),[(77.5,68,5)]),SW=(67,(58,65),(93,84),[(71,71,5.5),(77,66,5)]),W=(68,(58,69),(81,89),[(63,72,5),(69,67,5)]),
 NW=(69,(52,69.5),(32,79.5),[(52,68,5)]),N=(68,(53,72),(37,80),[(53,66,4.5)]),NE=(69,(51,75.2),(37,82),[(53,66,4)]),
 E=(67,(71,63),(84,81),[(73.6,67.6,4.5)]),SE=(68,(74,65),(95,77.5),[(78,67.6,5)]))
def upper(d):
    a=idx(IDLE[d]);cut,p,b,hs=UP[d];yy,xx=np.mgrid[0:128,0:128].astype(float)
    top=yy<=cut;p=V(*p);b=V(*b);v=b-p;t=((xx-p[0])*v[0]+(yy-p[1])*v[1])/(v@v);dist=np.hypot(xx-p[0]-t*v[0],yy-p[1]-t*v[1])
    sp=(t>-.1)&(t<1.12)&(dist<2.3)&~top;hm=np.zeros_like(top)
    for x,y,rr in hs: hm|=np.hypot(xx-x,yy-y)<rr
    grey=(a<5)&(a>=0)
    front=top|(hm&~((a>=5)&(a<=8)))
    sp=sp&grey&~hm
    if d in('NW','N','NE'):   # continue the shaft inwards so it always reaches the moving tunic
        base=sp&(t>.35);sp=base.copy();a=a.copy();src=a.copy()
        for k in(1,2):
            m=np.roll(base,(-3*k,6*k),(0,1))&~sp&~front;a[m]=np.roll(src,(-3*k,6*k),(0,1))[m];sp|=m
    return a,front&(a>=0),sp
def lower(cv,d,P):
    cv.finish();c,pi,z=cv.c,cv.p,cv.z;out=c.copy();f=c>=0
    for ddy,ddx in((0,1),(0,-1),(1,0),(-1,0)):
        nf=np.roll(f,(ddy,ddx),(0,1));np_=np.roll(pi,(ddy,ddx),(0,1));nz=np.roll(z,(ddy,ddx),(0,1))
        out[~f&nf]=0;out[f&nf&(np_!=pi)&(nz>z+1.3)]=0
    if P['lower']==2:return out
    a,fr,sp=upper(d);dx,dy=P['shift'];sh=lambda m:np.roll(m,(dy,dx),(0,1));a,fr,sp=sh(a),sh(fr),sh(sp)
    cut=UP[d][0]+dy;out[:cut-1]=-1
    if d in('NW','N','NE'): sp&=out<0
    out[sp]=a[sp];out[fr]=a[fr]
    im=np.zeros((128,128,4),np.uint8);m=out>=0;im[m,:3]=PAL[out[m]];im[m,3]=255
    return Image.fromarray(im)
#R
def render(d,P):
    """P: dict hip(z), hx,hy offsets, lean, twist, footR/L=(pos ankle, pitch), spear=(centre,axis world or char), hands, skirt sweep"""
    cv=Canvas(d);cam=cv.cam
    hip=V(P.get('sway',0),P.get('hy',0),P['hip']);lean=P.get('lean',0);tw=P.get('twist',0)
    up=lambda p:hip+rx(rz(np.asarray(p,float),tw),lean)            # torso space -> char
    dn=lambda q:rz(rx(q-hip,-lean),-tw)
    # legs
    knees={}
    for sgn,k in((1,'R'),(-1,'L')):
        ank,pit=P['foot'+k];h=hip+V(4.6*sgn,0,-3)
        kn,an=ik(h,ank,12,12.2,V(sgn*.12,1,.1));knees[k]=(kn-h)
        far=.10 if (cam.C@V(sgn,0,0))<-.3 else 0
        cv.part(lambda p,a=h,b=kn:cap(p,a,b,4,3.4)[0],(h+kn)/2,14,lambda p,n,L:np.minimum(ramp(L,1),2),20 if sgn>0 else 21,dark=.15+far,bias=-9 if P.get('lower') else 0)
        def shin(p,n,L,a=kn,b=an):
            t=((p-a)@(b-a))/((b-a)@(b-a));c=np.minimum(ramp(L,1,(.35,.70,9)),3);c=np.where((t>.60)&(t<.74)&(L>.3),4,c);return np.where((t>.50)&(t<=.60)|(t>=.74)&(t<.84),1,c)
        cv.part(lambda p,a=kn,b=an:cap(p,a,b,3.2,2.5)[0],(kn+an)/2,12,shin,20 if sgn>0 else 21,dark=far,bias=-3 if P.get('lower') else 0)
        yaw=-sgn*.16;f=rz(rx(V(0,1,0),-pit),yaw);uu=rz(rx(V(0,0,1),-pit),yaw)
        he=an+f*-1.2-uu*.3;to=an+f*4.4-uu*1.0
        # wedge boot: heel block + low toe, cut flat by the sole
        def boot(p,a=he,b=to,c=an,uu=uu): return np.maximum(cap(p,a,b,2.9,2.1)[0],-((p-c)@uu)-2.5)
        def bootc(p,n,L,c=an,f=f,uu=uu):
            k=(p-c)@f;col=ramp(L,1,(.42,.74,9));col=np.where(k<-1.2,np.minimum(col,1+(L>.8)),np.minimum(col,3))
            return np.where((n@uu)<-.8,np.where(np.abs(k-.5)<.8,1,2),col)
        cv.part(boot,(he+to)/2,9,bootc,20 if sgn>0 else 21,dark=far)
    # skirt: each side follows its knee
    ztop,zbot=.6,-15.5+P.get('hemup',0);sw=P.get('sweep',0);wd=P.get('flare',0)
    kR,kL=[np.clip(knees[k][1],-6,10)*P.get('follow',.62) for k in 'RL']
    def sk(p):
        q=p-hip;q=q.copy();k=np.clip((ztop-q[:,2])/(ztop-zbot),0,1.1)
        s=np.clip(q[:,0]/5,-1,1)*.5+.5;off=(kR*s+kL*(1-s))*k**1.3+sw*k**1.5
        sp=abs(kR-kL)*.28
        a=7.6+(3.3+wd)*k;b=6.0+(2.2+sp+wd)*k
        q[:,1]-=off;return q,k,a,b
    def skirt(p):
        q,k,a,b=sk(p);r=np.sqrt((q[:,0]/a)**2+(q[:,1]/b)**2);side=(r-1)*np.minimum(a,b)
        return np.maximum(side,np.maximum(q[:,2]-ztop,zbot-q[:,2]))
    def skc(p,n,L):
        q,k,a,b=sk(p);c=ramp(L,1,(.2,.36,1.1));x=np.abs(q[:,0]);fr=q[:,1]>0
        pan=fr&(x<4.9);c=np.where(pan&(x>1.2)&(x<3.5),np.where(L>.5,8,7),c);c=np.where(fr&(x>=4.7)&(x<5.6),0,c)
        c=np.where(fr&(x>=5.6)&(x<6.8)&(L>.42),7,c)
        hem=q[:,2]<zbot+1.3;c=np.where(hem,np.where(L>.62,7,6),c);return c
    cv.part(skirt,hip+V(0,sw*.5,-7),21,skc,10,lip=.55)
    if P.get('lower'): return lower(cv,d,P)
    # torso
    def torso(p):
        q=dn(p);k=np.clip((q[:,2])/15,0,1);a=7.4+1.2*k;b=5.7+.4*k
        r=np.sqrt((q[:,0]/a)**2+(q[:,1]/b)**2);s=(r-1)*b;v=np.abs(q[:,2]-8)-8.5
        return np.where((s>0)&(v>0),np.hypot(s,v),np.maximum(s,v))
    def toc(p,n,L):
        q=dn(p);c=ramp(L,1,(.30,.54,1.1));x=np.abs(q[:,0]);fr=q[:,1]>0
        c=np.where(fr&(x>1.2)&(x<3.5),np.where(L>.6,8,7),c);c=np.where((x>5.4)&(x<6.3),1,c)
        z=q[:,2];c=np.where((z<3.2)&(z>1.5),np.where(L>.6,4,2),c);c=np.where((z<=1.5),0,c);c=np.where((z>=3.2)&(z<4.2),0,c)
        c=np.where(fr&(x<1.7)&(z<3.4)&(z>1.2),12-(x>.9),c);return c
    cv.part(torso,up((0,0,8)),14,toc,11,lip=.7,dark=-.22*max(0,cam.C[1])*(lean>.1))
    # spear
    c0,ax,L0,L1=P['spear'];ax=ax/np.linalg.norm(ax)
    # arms
    for sgn,k in((1,'R'),(-1,'L')):
        sh=up((9.6*sgn,0,13.0));hd=P['hand'+k]
        pole=V(sgn*.7,-.7,-.8);el,ha=ik(sh,hd,9.2,9.6,pole);pd=30 if sgn>0 else 33
        far=.08 if (cam.C@V(sgn,0,0))<-.3 else 0
        cv.part(lambda p:np.minimum(cap(p,sh,el,3.5,2.9)[0],np.linalg.norm(p-sh-V(sgn*.2,0,.2),axis=1)-4.0),(sh+el)/2,11,
          lambda p,n,L:(lambda t,c:np.where((t>.76)&(t<.92),np.where(L>.75,12,np.where(L>.4,11,10)),c))(((p-sh)@(el-sh))/((el-sh)@(el-sh)),ramp(L,1)),pd,dark=far)
        cv.part(lambda p:cap(p,el,ha,2.9,2.5)[0],(el+ha)/2,10,
          lambda p,n,L:(lambda t,c:np.where((t>.5)&(t<.70),np.where(L>.5,7,6),np.where((t>=.70)&(t<.82),np.where(L>.5,11,10),c)))(((p-el)@(ha-el))/((ha-el)@(ha-el)),ramp(L,1)),pd,dark=far)
        cv.part(lambda p:np.linalg.norm(p-ha,axis=1)-3.0,ha,4,lambda p,n,L:ramp(L,1,(.2,.45,.85)),pd+1,bias=1.2)
    a=c0-ax*L0;b=c0+ax*L1
    def shc(p,n,L):
        t=(p-a)@ax;return np.where(L>.45,np.where((t//2.4)%2==0,3,2),1)
    cv.part(lambda p:cap(p,a,b,1.2,1.2)[0],(a+b)/2,(L0+L1)/2+3,shc,40,lip=1)
    cv.finish();c,pi,z=cv.c,cv.p,cv.z
    # spear head, drawn flat to camera
    A=cam.proj(b);T=cam.proj(b+ax*13);dv=(T-A)[:2];l=np.hypot(*dv);dr=dv/max(l,1e-6);l=max(l,8.5);pr=V(-dr[1],dr[0]);pr=pr if pr[1]<0 else -pr
    yy,xx=np.mgrid[0:128,0:128];rel=np.stack([xx+.5-A[0],yy+.5-A[1]],-1);s=(rel@dr)/l;w=rel@pr
    hw=3.3*(1-s);m=(s>-.22)&(s<1.02)&(np.abs(w)<np.maximum(hw,.6))&~((s<.12)&(np.abs(w)<2.0*np.clip((.12-s)/.34,0,1)+.6))
    zz=A[2]+(T[2]-A[2])*s;m&=zz>z-.5
    c[m]=np.where(w>.7,8,np.where(w>-.8,7,6))[m];c[m&(s>.85)]=6;c[m&(s<-.05)]=6;pi[m]=41;z[m]=zz[m]
    # head sprite
    H=head(d);nk=cam.proj(up((0,0,17)));rest=cam.proj(V(0,0,P.get('hip0',30.5)+17));dx,dy=np.round((nk-rest)[:2]+P.get('hoff',V(0,0))).astype(int)
    Hs=np.full((128,128),-1);ys,xs=np.where(H>=0);ok=(ys+dy>=0);Hs[ys[ok]+dy,xs[ok]+dx]=H[ys[ok],xs[ok]]
    m=(Hs>=0)&(z<nk[2]+5.5);
    pi[m]=50;c[m]=Hs[m];z[m]=nk[2]+5
    # outlines
    out=c.copy();f=c>=0
    for ddy,ddx in((0,1),(0,-1),(1,0),(-1,0)):
        nf=np.roll(f,(ddy,ddx),(0,1));np_=np.roll(pi,(ddy,ddx),(0,1));nz=np.roll(z,(ddy,ddx),(0,1))
        out[~f&nf&(np_!=50)&(np_!=40)]=0
        out[f&nf&(np_!=pi)&(nz>z+1.3)&(pi!=50)&(np_!=50)&(pi!=41)]=0
    out[(out<0)&(np.roll(pi,1,0)==40)]=0
    im=np.zeros((128,128,4),np.uint8);m=out>=0;im[m,:3]=PAL[out[m]];im[m,3]=255
    return Image.fromarray(im)
