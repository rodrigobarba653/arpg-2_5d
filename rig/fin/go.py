import sys,subprocess,json,os;sys.path.insert(0,'.')
from lib import *
OUT=sys.argv[1];ASE='/Applications/Aseprite.app/Contents/MacOS/aseprite';H=os.getcwd()
def rt(f,k):
    subprocess.run([ASE,'-b',f,'--sheet',f'fin/{k}.png','--sheet-type','rows','--sheet-columns','7','--data',f'fin/{k}.json','--list-tags','--format','json-array'],capture_output=True,timeout=30)
    J=json.load(open(f'fin/{k}.json'));return [np.array(x) for x in frames(f'fin/{k}.png')][:len(J['frames'])],J
eq=lambda a,b:bool(((a[...,3]==b[...,3])&((a==b).all(-1)|(a[...,3]==0))).all())
for n,s in(('soldier',OUT+'/soldier_idle.png'),('shooter',H+'/fin/shooter_idle.png'),('defender',OUT+'/defender_idle.png')):
    q=subprocess.run([ASE,'-b']+sum([['--script-param',x] for x in(f'src={H}/fin/{n}.aseprite','sheet='+s,f'out={OUT}/{n}.aseprite','atk='+('1' if n=='shooter' else '3'))],[])+['--script','fin/app.lua'],capture_output=True,timeout=30)
    o,_=rt(f'fin/{n}.aseprite','o');w,J=rt(f'{OUT}/{n}.aseprite','w');I=[np.array(x) for x in frames(s)][:40]
    T=J['meta']['frameTags'];g={}
    for t in T: g.setdefault(t['name'].split('_')[0],[]).append((t['to']-t['from']+1,tuple(J['frames'][i]['duration'] for i in range(t['from'],t['to']+1))))
    print(n,q.returncode,len(o),'->',len(w),'changed old frames',[i for i,(a,b) in enumerate(zip(o,w)) if not eq(a,b)],'idle ok',sum(eq(a,b) for a,b in zip(I,w[len(o):])),'layers',J['meta'].get('layers',''))
    print('   ',{k:(len(v),v[0]) for k,v in g.items()},'covered',sum(t['to']-t['from']+1 for t in T))
    LEN=dict(walk=6,run=6,attack=1 if n=='shooter' else 3,getup=5,idle=5);DUR=dict(walk=(120,)*6,run=(80,)*6,attack=(100,) if n=='shooter' else (180,50,220),getup=(500,220,600,220,300),idle=(150,)*5)
    D=['S','SW','W','NW','N','NE','E','SE'];exp=[];p=0
    for k in ('walk','run','attack')+(('getup',) if n=='soldier' else ())+('idle',):
        for d in D: exp.append((f'{k}_{d}',p,p+LEN[k]-1));p+=LEN[k]
    ok=[(t['name'],t['from'],t['to']) for t in T]==exp and p==len(w) and all(v==DUR[k] for k,L in g.items() for _,v in L)
    print('    all tag names/ranges/timings correct:',ok);assert ok
    if n=='soldier': i=[t for t in T if t['name']=='getup_W'][0]['to'];print('    getup_W end == idle_W:',eq(w[i],I[10]),i)
