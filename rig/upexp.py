from getup import *
import sys,subprocess,json,os
OUT=sys.argv[1];ASE='/Applications/Aseprite.app/Contents/MacOS/aseprite';DUR=[500,220,600,220,300]
lua=open('atk/app.lua').read().replace("n==3 and {0.18,0.05,0.22} or {0.1}","{0.5,0.22,0.6,0.22,0.3}").replace('"attack_"','"getup_"').replace('r=226,g=70,b=80','r=120,g=200,b=110');open('up/app.lua','w').write(lua)
def main():
    F=allframes() if '--cached' not in sys.argv else np.load('up/F.npy',allow_pickle=True).item();np.save('up/F.npy',F,allow_pickle=True);L=[a for d in DIRS for a in F[d]]
    for n,D in((1,DIRS[:4]),(2,DIRS[4:])): grid([a for d in D for a in F[d]],f'up/r{n}.png',4,(14,18,114,112),cols=5)
    for i,a in enumerate(L):
        ys,xs=np.where(a>=0);assert xs.min()>0 and xs.max()<127 and ys.min()>0 and ys.max()<127,(DIRS[i//5],i%5,xs.min(),xs.max(),ys.min(),ys.max())
        assert a.max()<=12
    o=Image.new('RGBA',(640,1024));[o.paste(img(a),(i%5*128,i//5*128)) for i,a in enumerate(L)];p=OUT+'/soldier_getup.png';o.save(p)
    q=subprocess.run([ASE,'-b']+sum([['--script-param',x] for x in('src='+os.getcwd()+'/up/base.aseprite','sheet='+p,'n=5',f'out={OUT}/soldier.aseprite')],[])+['--script','up/app.lua'],capture_output=True,timeout=30,text=True)
    def rt(f):
        subprocess.run([ASE,'-b',f,'--sheet','up/rt.png','--sheet-type','rows','--sheet-columns','7','--data','up/rt.json','--list-tags','--format','json-array'],capture_output=True,timeout=30)
        J=json.load(open('up/rt.json'));return [np.array(x) for x in frames('up/rt.png')][:len(J['frames'])],J
    eq=lambda a,b:((a[...,3]==b[...,3])&((a==b).all(-1)|(a[...,3]==0))).all()
    old,_=rt('up/base.aseprite');new,J=rt(OUT+'/soldier.aseprite');T=J['meta']['frameTags']
    print(q.returncode,'old',len(old),'kept',sum(eq(a,b) for a,b in zip(old,new)),'new ok',sum(eq(np.array(img(a)),b) for a,b in zip(L,new[len(old):])),len(L),'tags',len(T),[(t['name'],t['from'],t['to']) for t in T[-2:]],[x['duration'] for x in J['frames'][len(old):len(old)+5]])
    print('idle identical',all((F[d][4]==IDL[i*5]).all() for i,d in enumerate(DIRS)))
    g=[]
    for t in range(5):
        w=126;o=Image.new('RGBA',(4*w,2*w+24),(96,112,98,255));dr=ImageDraw.Draw(o)
        for i,d in enumerate(DIRS):
            X,Y=i%4*w,i//4*(w+12);dr.text((X+w//2-5,Y+1),d,fill='white');m=img(F[d][t]);o.paste(m,(X-1,Y+6),m)
        g.append(o.convert('RGB').resize((o.width*2,o.height*2),0))
    a=Image.new('RGB',(g[0].width,g[0].height*5));[a.paste(x,(0,i*g[0].height)) for i,x in enumerate(g)];pal=a.quantize(48)
    g=[x.quantize(palette=pal,dither=0) for x in g];g[0].save(OUT+'/preview_getup.gif',save_all=True,append_images=g[1:],duration=DUR[:4]+[900],loop=0)
if __name__=='__main__': main()
