from body import *
HIP=30.5
# spear axis in WORLD space (screen right, toward viewer, up): matches each idle direction
EL=math.radians
def carry(d,cam,bob=0,sway=0):
    S={'S':((-1,.05,.5),(0,11,35)),'SW':((-1,0,.54),(0,11,34.5)),'W':((-.62,-.70,.42),(-6,7,34)),'NW':((1,0,.52),(0,-10,32.5)),
       'N':((1,0,.5),(1,-10.5,32.5)),'NE':((1,0,.52),(1,-10.5,32.5)),'E':((-.62,-.15,.85),(5,9.5,34)),'SE':((-1,0,.56),(0,11,36))}[d]
    ax=V(*S[0]);ax/=np.linalg.norm(ax);a=ax.copy()
    ax=V(ax[0],ax[1],ax[2]+sway);ax/=np.linalg.norm(ax)
    return cam.toChar(V(*S[1]))+V(0,0,bob),cam.toChar(ax)
def cyc(u,ks):  # periodic Catmull-Rom through (t,vals)
    u%=1;n=len(ks);T=[k[0] for k in ks];X=[np.array(k[1],float) for k in ks]
    i=max(j for j in range(n) if T[j]<=u+1e-9);g=lambda j:(T[j%n]+(j//n),X[j%n])
    (t0,a),(t1,b),(t2,c),(t3,e)=g(i-1),g(i),g(i+1),g(i+2);h=t2-t1;s=(u-t1)/h
    m1=(c-a)/(t2-t0)*h;m2=(e-b)/(t3-t1)*h
    return (2*s**3-3*s**2+1)*b+(s**3-2*s*s+s)*m1+(-2*s**3+3*s*s)*c+(s**3-s*s)*m2
# foot keys: y (forward), z ankle, pitch (toe up +)
WALK=[(0,(8.5,3.6,.30)),(.12,(5.5,3,0)),(.3,(0,3,0)),(.5,(-7.5,4.2,-.45)),(.62,(-8,7.5,-.8)),(.78,(0,9.3,-.3)),(.92,(8,6,.25))]
RUN=[(0,(10,4.0,.15)),(.16,(1,3,0)),(.33,(-12,6,-.8)),(.5,(-15,14.5,-1.45)),(.67,(-2,15,-.9)),(.84,(12,10,.1))]
def foot(keys,u,sgn,w): y,z,p=cyc(u,keys);return V(w*sgn,y,z),p
def stand(d):
    cam=Cam(d);c,ax=carry(d,cam);return dict(hip=HIP,footR=(V(6.6,0,3),0),footL=(V(-6.6,0,3),0),spear=(c,ax,36,27),handR=c+ax*(6 if d=='E' else 14),handL=c-ax*15,follow=0)
def walk(d,u):
    cam=Cam(d);b=-1.0*math.cos(4*math.pi*(u-.04));s=math.sin(2*math.pi*(u+.25))
    dy=int(round(-b*.95));sw=.7*math.sin(2*math.pi*(u+.02))
    dx=0
    return dict(hip=HIP+b,sway=sw*.5,footR=foot(WALK,u,1,5),footL=foot(WALK,u+.5,-1,5),follow=.62,lower=1,shift=(dx,dy))
def run(d,u):
    cam=Cam(d);b=2.0*math.sin(4*math.pi*(u-.21));s=math.cos(2*math.pi*u)   # s=+1: right foot in front
    lean=.30;tw=.22*s;hz=HIP-1+b
    az=dict(NW=-.2,SE=-.05,SW=.35,N=.45).get(d,.42);ax=V(math.sin(az),math.cos(az),.10+.04*math.sin(4*math.pi*(u-.3)));ax/=np.linalg.norm(ax)
    hR=V(13.5,3-3.0*s,hz+1.5);hL=V(-10.5+2.5*max(s,0),6+8.5*s,hz+7+2.5*s)
    return dict(hip=hz,hip0=HIP,lean=lean,twist=tw,footR=foot(RUN,u,1,3.8),footL=foot(RUN,u+.5,-1,3.8),spear=(hR,ax,32,30),handR=hR,handL=hL,follow=.75,sweep=-2.5,hemup=2.0,flare=.6)
