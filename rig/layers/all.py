from seg import *
import trio,v2,body,getup
from trio import *
from v2 import run2,RAW
nearest=None
def spread(a,L):
    """give every visible pixel without label the label of its nearest neighbours"""
    L=np.where(a>=0,L,-1)
    for _ in range(12):
        u=(a>=0)&(L<0)
        if not u.any():break
        c=np.zeros((8,128,128))
        for ax in(0,1):
            for v in(1,-1):
                s=np.roll(L,v,ax)
                for k in range(8): c[k]+=(s==k)*(1.2 if k in(AL,AR,HEAD) else 1)
        z=u&(c.max(0)>0);L[z]=c.argmax(0)[z]
    L[(a>=0)&(L<0)]=BODY
    return L
# ---- the run keeps the walk's upper half: move the walk labels with the same shifts
def lowpid(d,i):
    stash={};o=body.lower
    def lw(cv,d_,P):
        r=o(cv,d_,P);stash['p']=cv.p.copy();return r
    body.lower=lw
    try: low=runlow(d,i)
    finally: body.lower=o
    p=stash['p'];return low,np.where(p==10,BODY,np.where(p>=20,LEGS,-1))
def runlab(d,i,a,Lw,UPm):
    """Lw: labels of walk frame i; UPm: (upper mask, below-belt weapon mask) of that walk frame"""
    low,pl=lowpid(d,i);dy=rundy(i);cut,sc,Ln=CUT[d],SCB[d],LEAN[d]
    up=np.where(UPm[0],Lw,-1);sp=np.where(UPm[1],Lw,-1)
    o=np.full((128,128),-1)
    for y in range(128):
        k=min(1,max(0,(cut-y)/(cut-sc+3)));o[y]=np.roll(up[y],int(round(Ln*k)) if y<=cut else 0)
    if i%3==0 and d not in('W','E'): o=nodhead(o,d)
    U=sh(o,0,dy);S=sh(sp,0,dy);R=pl.copy();R[:cut+dy-1]=-1
    back=d in('NW','N','NE')
    if back: R=np.where((R<0)&(S>=0),S,R)
    else: R=np.where(S>=0,S,R)
    R=np.where(U>=0,U,R)
    # free shaft added under the skirt in the back views
    if back: R=np.where((R<0)&(a>=0)&(runs(a)<=6)&(YY>60)&(YY<100)&(XX<56),WPN,R)
    return spread(a,R)
def soldier():
    X=load('soldier');L=[None]*200
    for i,d in enumerate(DIRS):
        for k in range(6): L[i*6+k]=stand_labels(X[i*6+k],d,0)
        for k in range(5): L[160+i*5+k]=stand_labels(X[160+i*5+k],d,1)
        for k in range(6):
            up,sp,_=v2.split(WF[d][k],d);assert (WF[d][k]==X[i*6+k]).all()
            L[48+i*6+k]=runlab(d,k,X[48+i*6+k],L[i*6+k],(up>=0,sp>=0))
    A=attack_labels(X[96:120])
    for i,k in((1,AL),(7,AR)):
        for f in(1,2):
            x=X[96+i*3+f];l=A[i*3+f];C,n=comps((l==k)&(x>=5)&(x<=8)&(YY<72))
            for c in range(1,n+1):
                if (C==c).sum()>=5: l[C==c]=BODY
            e=(l==k)&(x==0)&nb8((l==BODY)&(x>=5)&(x<=8)&(YY<72))&~nb8((l==k)&(x>=1));l[e]=BODY
    L[96:120]=A
    pm=lambda p:np.select([(p>=50)&(p<=52),p==45,(p==10)|(p==11),(p==20)|(p==21),(p>=30)&(p<=32),(p>=33)&(p<=35)],[HEAD,BODY,BODY,LEGS,AR,AL],-1)
    for i,d in enumerate(DIRS):
        for k in range(4):
            a=getup.render2(d,getup.poses(d)[k]);assert (a==X[120+i*5+k]).all(),(d,k)
            R=pm(getup.LAST['pid']);R[getup.LAST['sp']]=WPN;L[120+i*5+k]=spread(a,R)
        L[120+i*5+4]=stand_labels(X[120+i*5+4],d,1)
    return X,[l if 120<=j<160 and j%5<4 else clean(x,l) for j,(x,l) in enumerate(zip(X,L))]   # getup labels come exact from the rig
def defender(S,LS):
    X=load('defender');m0=list(range(0,120))+list(range(160,200));L=[]
    for j,sj in enumerate(m0):
        a=X[j];b=recol(S[sj],8);df=a!=b
        d=DIRS[(j%48)//6 if j<96 else (j-96)//3 if j<120 else (j-120)//5]
        front=d in FRONT or d=='E'
        big=biggest(nb(df)&(a>=0)) if df.any() else df
        m=df&big
        if front: m=fillrows(biggest(df))&(a>=0)
        else:
            c=sum(np.roll(m,v,ax).astype(int) for ax in(0,1) for v in(1,-1));m|=(c>=3)&(a>=0)
        R=np.where(a>=0,LS[sj],-1);R[(a>=0)&(b<0)]=SHD;R[m]=SHD;L.append(spread(a,R))
    return X,[clean(x,l) for x,l in zip(X,L)]
if __name__=='__main__':
    import time;t=time.time();X,L=soldier();D,LD=defender(X,L);print('t',round(time.time()-t,1))
    np.save('lay/S.npy',np.array([X,L]));np.save('lay/D.npy',np.array([D,LD]))
    g=lambda X,L,o,n,ks:[(X[o+d*n+k],L[o+d*n+k]) for k in ks for d in range(8)]
    b=(4,14,124,112)
    show(g(X,L,0,6,(0,2))+g(X,L,96,3,(0,2)),'lay/o1.png',4,b,8)
    show(g(X,L,48,6,(0,3)),'lay/o2.png',5,(16,20,112,104),8)
    show(g(X,L,120,5,(0,1,2,3)),'lay/o3.png',4,b,8)
    show(g(D,LD,0,6,(1,))+g(D,LD,48,6,(1,))+g(D,LD,96,3,(0,1))+g(D,LD,120,5,(0,)),'lay/o4.png',4,b,8)
