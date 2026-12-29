from base import *
from atkm import poly,spearS,YY,XX
HEAD,BODY,LEGS,AL,AR,WPN,SHD,SWO=range(8)     # AL/AR: the soldier's own left/right arm
def acc(a): return (a>=5)&(a<=8)|(a>=13)
def nb(m):
    o=m.copy()
    for ax in(0,1):
        for v in(1,-1): o|=np.roll(m,v,ax)
    return o
def comps(m):
    L=np.zeros(m.shape,int);n=0
    for y,x in zip(*np.where(m)):
        if L[y,x]:continue
        n+=1;st=[(y,x)];L[y,x]=n
        while st:
            a,b=st.pop()
            for p in((a+1,b),(a-1,b),(a,b+1),(a,b-1)):
                if 0<=p[0]<128 and 0<=p[1]<128 and m[p] and not L[p]:L[p]=n;st.append(p)
    return L,n
def top(a,x0=56,x1=71):  # helmet top: first row wide enough to be the crown, not a spear
    for y in range(128):
        if (a[y,x0:x1+1]>=0).sum()>=7:return y
fl=lambda P:[(127-x,y) for x,y in P]
def seg(a,arms,weapon=None,head=None,hem=True,snap=True,skirtbox=(74,92)):
    """arms: {AL:[polys],AR:[polys]}, weapon: mask, head: mask -> label map"""
    f=a>=0;L=np.full((128,128),-1);L[f]=BODY
    w=weapon if weapon is not None else np.zeros_like(f)
    # legs: under the last trimmed pixel of the skirt, column by column
    if hem:
        t=acc(a)&~w&(YY>=skirtbox[0])&(YY<=skirtbox[1])&(XX>40)&(XX<90);xs=np.where(t.any(0))[0]
        h=np.array([np.where(t[:,x])[0].max() for x in xs]);H=np.interp(np.arange(128),xs,h,left=79,right=79);L[f&(YY>H[None]+1)]=LEGS
    if head is not None: L[f&head]=HEAD
    M=L.copy()
    for k,P in arms.items():
        for p in P: M[f&poly(p)]=k
    M[f&w]=WPN
    if snap:           # a colour area closed by black contour belongs to one part only
        for K in((a>0)&~w&~acc(a),acc(a)&~w):
          C,n=comps(K)
          for c in range(1,n+1):
            m=C==c;s=m.sum()
            if 3<=s<140:
                b=np.bincount(M[m],minlength=8);k=b.argmax()
                if b[k]>.72*s: M[m]=k
    # black contour follows the coloured pixels around it, arms first
    blk=(a==0)&~w;src=np.where(a>0,M,-1);src[w]=-1
    cnt=np.zeros((8,128,128))
    for dy in(-1,0,1):
        for dx in(-1,0,1):
            s=np.roll(src,(dy,dx),(0,1))
            for k in range(6): cnt[k]+=(s==k)*(1.0 if dx*dy==0 else .6)*(1.35 if k in(AL,AR) else 1)
    for y,x in zip(*np.where(blk)):
        if cnt[:,y,x].max()>0 and M[y,x]!=HEAD: M[y,x]=cnt[:,y,x].argmax()
    # flat dark torso next to an arm is not the arm (its outline is one pixel wide)
    for k in(AL,AR):
        m=M==k;far=m&(a<=1)&~nb8(m&(a>=2));C,n=comps(far)
        for c in range(1,n+1):
            if (C==c).sum()>=6: M[C==c]=BODY
    return M
def nb8(m):
    o=m.copy()
    for dy in(-1,0,1):
        for dx in(-1,0,1): o|=np.roll(m,(dy,dx),(0,1))
    return o
def clean(a,L):
    """1-2 px islands, and body crumbs cut off from the body, join the part around them"""
    L=L.copy()
    for k in range(8):
        C,n=comps(L==k)
        if n<2: continue
        big=max((C==c).sum() for c in range(1,n+1))
        for c in range(1,n+1):
            m=C==c;s=m.sum()
            r=nb8(m)&~m&(L>=0);b=np.bincount(L[r],minlength=8)
            if s==big or s>(9 if k==BODY else 2) and not(k in(BODY,LEGS) and s<40 and b[WPN]>.8*b.sum()): continue
            if b.sum() and k!=SWO: L[m]=b.argmax()
    return L
def runs(a):
    op=a>=0;run=np.zeros(a.shape,int)
    for x in range(128):
        y=0
        while y<128:
            if op[y,x]:
                y2=y
                while y2<128 and op[y2,x]:y2+=1
                run[y:y2,x]=y2-y;y=y2
            else:y+=1
    return run
def fillblade(a,m,z):
    red=(a>=5)&(a<=8)&m
    for _ in range(4):
        c=sum(np.roll(m,v,ax).astype(int) for ax in(0,1) for v in(1,-1));m=m|(a>=0)&z&(c>=2)&(nb(nb(red)))
    return m
def spear(a,d,back=False,armz=None):
    red=(a>=5)&(a<=8);left=d in LEFT
    ys,xs=np.where(a>=0)
    X=np.where(red.any(0))[0];x=X.min() if left else X.max();tip=V(x,np.where(red[:,x])[0].mean())
    x=xs.max() if left else xs.min();b=V(x,ys[xs==x].mean())
    v=tip-b;Ln=np.hypot(*v);v/=Ln;t=(XX-b[0])*v[0]+(YY-b[1])*v[1];ds=np.abs((XX-b[0])*v[1]-(YY-b[1])*v[0])
    rn=runs(a);free=rn<=(9 if d in('W','E') else 6)
    m=(a>=0)&(t>-3)&(t<Ln-8)&(a<5)&((ds<2.0)|(ds<4)&free&(True if armz is None else ~armz))
    m|=(a>=0)&(t>Ln-20)&(ds<8)&(red|(ds<3)&free)
    if back: m&=free|((t>Ln-20)&red)
    m=fillblade(a,m,(t>Ln-20)&(ds<5))
    if armz is not None:             # inside an arm: if the shaft's dark edges are missing a closed hand covers it
        e=m&(np.abs(ds)>.75)&(ds<2)&(t<Ln-18);tb=np.floor(t).astype(int);cut=np.zeros_like(m)
        for k in range(0,int(Ln)-18):
            z=e&(np.abs(tb-k)<=1)
            if z.sum() and (a[z]>1).mean()>.42: cut|=(tb==k)
        m&=~(cut&armz)
    return m
LEFT=set();MIR={'W':'E','SW':'SE','NW':'NE'}
COL=np.array([(90,170,255),(170,170,170),(120,90,60),(255,170,40),(80,220,90),(230,60,60),(240,230,70),(240,90,220)])
def show(items,name,s=5,box=(20,24,108,102),cols=8):
    w,h=box[2]-box[0],box[3]-box[1];n=len(items);R=(n+cols-1)//cols;o=np.zeros((R*h,cols*w,3),np.uint8);o[:]=(40,45,40)
    for i,(a,L) in enumerate(items):
        sh_=np.array([.35,.6,.8,1,1.1,.45,.65,.85,1.05,.6,.75,.95,1.1,.45,.65,.85,1.05])[np.maximum(a,0)]
        c=np.clip(COL[np.maximum(L,0)]*sh_[...,None],0,255);c[a<0]=(40,45,40)
        o[i//cols*h:i//cols*h+h,i%cols*w:i%cols*w+w]=c[box[1]:box[3],box[0]:box[2]]
    im=Image.fromarray(o).resize((cols*w*s,R*h*s),0);im.save(name)
# ---------- soldier arms, hand circles ----------
WR=dict(S=[[(44,46),(55,47),(55,53),(53,58),(52,62),(43,62)]],SW=[[(43,50),(54,48),(56,52),(56,61),(43,63)]],
  W=[[(58,53),(66,53),(65,60),(62,63),(58,62)],[(46,58),(56,58),(56,71),(46,71)]],NW=[[(74,48),(81,48),(81,66),(74,66)]],
  N=[[(73,47),(87,47),(87,66),(73,66)]],NE=[[(70,50),(80,50),(87,55),(87,66),(76,69),(73,66),(70,61)]])
WL=dict(S=[[(72,48),(85,48),(88,74),(74,74),(73,66),(72,60)]],SW=[[(70,49),(81,49),(81,66),(76,75),(68,75),(66,70),(70,64),(71,56)]],
  W=[[(66,51),(76,51),(76,60),(71,61),(71,66),(66,68),(63,67),(63,62),(66,59)]],NW=[[(48,50),(55,50),(57,54),(57,61),(55,66),(55,73),(47,73)]],
  N=[[(48,47),(54,47),(55,50),(55,67),(54,73),(48,73)]],NE=[[(47,48),(54,48),(54,68),(47,68)]])
WR['E']=[fl(p) for p in WL['W']];WL['E']=[fl(p) for p in WR['W']]
WR['SE']=[[(50,48),(57,48),(59,53),(64,53),(64,60),(59,62),(56,65),(50,65)]];WL['SE']=[[(72,48),(80,48),(80,60),(84,72),(74,72),(72,65),(70,62),(70,57),(72,55)]]
sft=lambda A,dy:{k:[[(x,y+dy) for x,y in p] for p in P] for k,P in A.items()}
YB=dict(S=20,SW=20,W=19,NW=19,N=18,NE=18,E=19,SE=20)
def headm(a,w=None,x0=53,x1=75,h=20,t=None):
    t=top(a) if t is None else t
    m=(YY>=t-2)&(YY<=t+22)&(XX>=x0)&(XX<=x1)&(a>=0)&~(acc(a))&((YY<=t+15)|(XX>=x0+3)&(XX<=x1-3))
    q=acc(a)&(YY>t+12)&(YY<t+30);fy=np.where(q.any(0),q.argmax(0),t+17);fy=np.minimum(fy,t+22);m&=(YY<fy[None])|(YY<=t+13)
    return m if w is None else m&~w
def scarfcut(a,m):  # contour pixels hugging the scarf stay with the scarf
    return m&~((a==0)&nb(acc(a))&(YY>top(a)+14))
def stand_labels(a,d,idle):
    LEFT.clear()
    red=(a>=5)&(a<=8);x=np.where(red.any(0))[0]
    if (63-x.min())>(x.max()-63): LEFT.add(d)
    ref=31 if d not in('N','S') or idle else 31
    dy=top(a)-(30 if idle else 30)
    A={AR:WR[d],AL:WL[d]};A=sft(A,dy)
    z=np.zeros((128,128),bool)
    for P in A.values():
        for p in P: z|=poly(p)
    w=spear(a,d,d in('NW','N','NE'),z);
    # hands close over the shaft: light steel (3,4) blobs wider than the shaft
    return seg(a,A,w,scarfcut(a,headm(a,w,h=YB[d])))

# ---------- attack ----------
def atk_arms():
    G={}
    G['SE',0]={AR:[[(49,38),(60,38),(60,42),(56,50),(56,55),(49,55)]],AL:[[(60,56),(72,56),(74,51),(84,51),(84,62),(80,69),(72,68),(62,68)]]}
    G['SE',2]={AR:[[(62,61),(73,61),(73,69),(80,72),(89,72),(89,80),(74,82),(68,74),(62,74)]]}
    G['E',0]={AR:[[(40,36),(50,36),(50,46),(55,50),(55,58),(44,59),(40,50)]],AL:[[(72,50),(82,53),(82,66),(74,66),(71,58)]]}
    G['E',2]={AR:[[(45,48),(59,48),(59,52),(56,55),(58,63),(50,63),(45,56)]],AL:[[(78,51),(84,57),(98,54),(98,64),(80,65),(76,60)]]}
    G['NE',0]={AL:[[(39,36),(50,36),(52,45),(51,58),(46,58),(39,50)]],AR:[[(63,53),(72,52),(83,54),(84,60),(78,71),(68,68),(63,62)]]}
    G['NE',2]={AR:[[(68,56),(77,55),(83,46),(89,46),(89,54),(80,64),(72,67),(67,62)]],AL:[[(45,53),(52,52),(51,60),(52,70),(45,68)]]}
    for a,b in(('SE','SW'),('E','W'),('NE','NW')):
        for f in(0,2): G[b,f]={(AL if k==AR else AR):[fl(p) for p in P] for k,P in G[a,f].items()}
    G['S',0]={AR:[[(44,38),(54,38),(55,47),(55,62),(52,64),(47,60),(44,50)]],AL:[[(73,50),(81,52),(81,64),(74,70),(60,74),(48,74),(48,66),(60,63),(70,60)]]}
    G['S',2]={AR:[[(48,48),(56,49),(56,60),(55,70),(48,71)]],AL:[[(73,53),(81,55),(81,67),(74,73),(60,77),(51,77),(51,70),(56,68),(70,63)]]}
    G['N',0]={AR:[[(75,41),(86,41),(87,62),(76,62)]],AL:[[(50,52),(58,52),(59,58),(58,67),(50,67)]]}
    G['N',2]={AR:[[(74,36),(84,36),(84,62),(74,62)]],AL:[[(50,50),(57,50),(57,66),(50,66)]]}
    for d in DIRS: G[d,1]=G[d,2]
    return G
GA=atk_arms()
LINE=dict(SE0=((38,27),(108,72)),SE2=((83,74),(115,101)),E0=((25,33),(95,71)),E2=((40,58.5),(122,58.5)),NE0=((26,26),(100,71)),NE2=((39,77),(114,33)))
def line(a,A,B,blade=20,front=True):
    A,B=V(*A),V(*B);v=B-A;Ln=np.hypot(*v);v/=Ln;t=(XX-A[0])*v[0]+(YY-A[1])*v[1];ds=np.abs((XX-A[0])*v[1]-(YY-A[1])*v[0])
    m=(a>=0)&(t>-3)&(t<Ln+3)&((ds<2.3)&(a<5)|(t>Ln-blade)&(ds<7)&((a>=5)&(a<=8)|(ds<2)))
    return fillblade(a,m,(t>Ln-blade-3)&(ds<6))
def attack_labels(X):
    """X: the 24 attack frames"""
    R=[]
    for i,d in enumerate(DIRS):
        T=X[i*3+2]
        for f in range(3):
            a=X[i*3+f];swo=np.zeros_like(a>=0);g=2 if f==1 else f
            if d in('S','N'):
                sp={('S',0):lambda:spearS((64,95),63),('S',2):lambda:spearS((66,117),58),('N',0):lambda:spearS((77,24),60,True,.08),('N',2):lambda:spearS((75,8),60,True,.12)}[d,g]()
                w=(sp>=0)&(a==sp)
                if d=='S' and f==0: w|=(a>=0)&(a==0)&nb(w)&(YY>80)&(YY<98)&(XX>54)&(XX<72)
            else:
                m=d in MIR;k=MIR.get(d,d)+str(g);A,B=LINE[k]
                if m:A,B=fl([A,B])
                if d=='SW' and g==2:A,B=(A[0],A[1]+1),(B[0],B[1]+2)
                w=line(a,A,B)
                if d in('SE','SW') and g==2:
                    P,Q=((74,62),(82,72)) if d=='SE' else fl([(74,62),(82,72)]);w|=line(a,P,Q,0)&(a<4)
                if d in('E','W') and g==2:
                    for hx in(53,93.5): w&=~(np.abs(XX-(hx if d=='E' else 127-hx))<3.6)
                if d in('NE','NW') or g==0 or d in('SE','SW'):      # partly hidden: only the dark-edged free shaft
                    op=(a>=0);run=np.zeros(a.shape,int)
                    for x in range(128):
                        y=0
                        while y<128:
                            if op[y,x]:
                                y2=y
                                while y2<128 and op[y2,x]:y2+=1
                                run[y:y2,x]=y2-y;y=y2
                            else:y+=1
                    red=(a>=5)&(a<=8);free=(run<=8)
                    if d in('E','W'): free|=True
                    w&=free|red&(np.hypot(XX-B[0],YY-B[1])<22)
            if f==1:
                ch=(a!=T)&(a>=5)&(a<=8);swo=ch|(a>=5)&(a<=8)&nb(nb(ch))&(T!=a);
                # blade pixels that happen to match the thrust frame underneath
                C,n=comps((a>=5)&(a<=8)&(nb(ch)|ch));
                near=np.zeros_like(swo)
                for c in range(1,n+1):
                    if (ch&(C==c)).sum()>12: near|=C==c
                swo|=near;w&=~swo;w&=(a==T)
            t=top(a) if d!='N' or True else 0
            L=seg(np.where(swo,-1,a),GA[d,g],w&~swo,scarfcut(np.where(swo,-1,a),headm(np.where(swo,-1,a),w,*HX[d,g])))
            L[swo]=SWO;R.append(L)
    return R
HX={}
for d in DIRS:
    for g in(0,2): HX[d,g]=(53,75)
HX['SE',0]=(56,75);HX['SW',0]=(52,71);HX['SE',2]=(61,79);HX['SW',2]=(48,66);HX['E',0]=(54,73);HX['W',0]=(54,73);HX['E',2]=(60,79);HX['W',2]=(48,67)
HX['NE',0]=(51,70);HX['NW',0]=(57,76);HX['NE',2]=(55,73);HX['NW',2]=(54,72);HX['S',0]=(56,73);HX['S',2]=(56,74);HX['N',0]=(57,75);HX['N',2]=(56,74)
_top=top
def top(a,x0=50,x1=77):
    for y in range(128):
        r=(a[y,x0:x1+1]>=0)&~acc(a[y,x0:x1+1])
        # longest run
        b=c=0
        for v in r:
            c=c+1 if v else 0;b=max(b,c)
        if b>=7:return y
