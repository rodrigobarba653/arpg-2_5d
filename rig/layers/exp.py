import os,sys,json
from sho import *
from multiprocessing import Pool
OUT=os.environ['OUT'];H=os.getcwd()
USER=['Swoosh','Weapon','Head','ArmF','Body','ArmB','SwooshBack','WeaponBack','Legs','BG']
def info(n,j):
    o=0
    for k,l in(('walk',6),('run',6),('attack',1 if n=='shooter' else 3),('getup',5 if n=='soldier' else 0),('idle',5)):
        if j<o+8*l: return k,DIRS[(j-o)//l],(j-o)%l
        o+=8*l
def names(n,j):
    k,d,f=info(n,j);left=d in('S','SW','W','NW')
    back=d in('NW','N','NE')
    if k=='attack' and n!='shooter': back=d in('NE','NW') or (d in('SW','SE') and f==0)
    if k=='getup': back=d in('SW','W','NW','N') and f<4 or f==4 and d in('NW','N','NE')
    sb=d in('NE','N','E') or (k=='attack' and d=='NW')
    if k=='attack' and d=='E': sb=False
    return {HEAD:'Head',BODY:'Body',LEGS:'Legs',AL:'ArmF' if left else 'ArmB',AR:'ArmB' if left else 'ArmF',WPN:'WeaponBack' if back else 'Weapon',SHD:'ShieldBack' if sb else 'Shield',SWO:'Swoosh' if d in('S','NE','NW') else 'SwooshBack'}
def rgba(sheet): return [np.array(x.convert('RGBA')) for x in frames(sheet)]
def one(a):
    n,X,L=a;N=len(X);order=USER[:]
    if n=='defender': order.insert(1,'Shield');order.insert(order.index('WeaponBack')+1,'ShieldBack')
    dr=f'lay/x_{n}';os.makedirs(dr,exist_ok=True)
    src=rgba(f'lay/{n}.png')[:N];S={o:np.zeros((128*-(-N//20),2560,4),np.uint8) for o in order}
    for j in range(N):
        m=names(n,j);assert ((X[j]>=0)==(L[j]>=0)).all()==True and ((L[j]>=0)==(src[j][...,3]>0)).all(),(n,j)
        y,x=j//20*128,j%20*128
        for k,o in m.items():
            z=L[j]==k
            if z.any(): S[o][y:y+128,x:x+128][z]=src[j][z]
    for o in order: Image.fromarray(S[o]).save(f'{dr}/{o}.png')
    out=f'{OUT}/{n}_layers.aseprite'
    q=subprocess.run([ASE,'-b']+sum([['--script-param',v] for v in(f'src={H}/lay/{n}.src.aseprite',f'dir={H}/{dr}','names='+','.join(order[::-1]),'out='+out)],[])+['--script','lay/exp.lua'],capture_output=True,text=True,timeout=80)
    r=[n,q.returncode,q.stdout[-200:]+q.stderr[-200:]]
    def rt(f,k,*e):
        subprocess.run([ASE,'-b',*e,f,'--sheet',f'{dr}/{k}.png','--sheet-type','rows','--sheet-columns','7','--data',f'{dr}/{k}.json','--list-tags','--list-layers','--format','json-array'],capture_output=True,timeout=30)
        J=json.load(open(f'{dr}/{k}.json'));return rgba(f'{dr}/{k}.png')[:len(J['frames'])],J
    w,J=rt(out,'rt');s,K=rt(f'lay/{n}.src.aseprite','rs')
    eq=lambda a,b:((a==b).all(-1)|((a[...,3]==0)&(b[...,3]==0))).all()
    r+=['frames',len(w),'identical',sum(bool(eq(a,b)) for a,b in zip(w,s)),
      'tags ok',J['meta']['frameTags']==K['meta']['frameTags'],'timing ok',[f['duration'] for f in J['frames']]==[f['duration'] for f in K['frames']],
      'layers top-down ok',[l['name'] for l in J['meta']['layers']][::-1]==order]
    # each layer read back alone equals its mask; count overlaps
    r+=['px per layer',{o:int((S[o][...,3]>0).sum()) for o in order}]
    tot=sum((S[o][...,3]>0).astype(int) for o in order);r+=['max layers per px',int(tot.max())]
    q=subprocess.run([ASE,'-b','--script-param','src='+out,'--script-param',f'dir={H}/{dr}','--script','lay/dump.lua'],capture_output=True,text=True,timeout=40)
    r+=['each layer read back ok',[o for o in order if not eq(np.array(Image.open(f'{dr}/chk_{o}.png').convert('RGBA')),S[o])] or 'all',q.stdout.replace('\n',' | ')]
    return r
if __name__=='__main__':
    X,L=soldier();D,LD=defender(X,L);G,LG=shooter()
    with Pool(3) as p:
        for r in p.imap(one,[('soldier',X,L),('shooter',G,LG),('defender',D,LD)]): print(*r)
