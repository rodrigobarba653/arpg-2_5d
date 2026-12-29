from exp import *
import getup
if __name__=='__main__':
    F=np.load('up/F.npy',allow_pickle=True).item();old=load('soldier')
    for i,d in enumerate(DIRS): F[d][4]=old[120+i*5+4]
    Lf=[a for d in DIRS for a in F[d]]
    for i,a in enumerate(Lf):
        ys,xs=np.where(a>=0);assert xs.min()>0 and xs.max()<127 and ys.min()>0 and ys.max()<127 and a.max()<=12,(i,)
    print('last frame untouched',all((old[120+i*5+4]==F[d][4]).all() for i,d in enumerate(DIRS)))
    o=Image.new('RGBA',(640,1024));[o.paste(img(a),(i%5*128,i//5*128)) for i,a in enumerate(Lf)];sh=OUT+'/soldier_getup.png';o.save(sh)
    q=subprocess.run([ASE,'-b','--script-param',f'src={H}/usr/soldier.src.v2.aseprite','--script-param','sheet='+sh,'--script-param',f'out={H}/lay/soldier.src.aseprite','--script','lay/rep.lua'],capture_output=True,timeout=40)
    os.remove('lay/soldier.png')
    X,L=soldier();ref=[idx16(f) for f in frames('usr/soldier.v2.png')][:200];ch=[j for j in range(200) if not (X[j]==ref[j]).all()]
    print('changed frames',ch,'as rendered',all((X[120+i]==a).all() for i,a in enumerate(Lf)))
    print(*[str(v)[:400] for v in one(('soldier',X,L))])
    import shutil;shutil.copy('lay/soldier.src.aseprite',OUT+'/soldier.aseprite')
    show([(X[120+d*5+k],L[120+d*5+k]) for k in range(4) for d in range(8)],'lay/o3.png',4,(4,14,124,112),8)
    g=[]
    for t in range(5):
        w=126;o=Image.new('RGBA',(4*w,2*w+24),(96,112,98,255));dr=ImageDraw.Draw(o)
        for i,d in enumerate(DIRS):
            x,y=i%4*w,i//4*(w+12);dr.text((x+w//2-5,y+1),d,fill='white');m=img(F[d][t]);o.paste(m,(x-1,y+6),m)
        g.append(o.convert('RGB').resize((o.width*2,o.height*2),0))
    a=Image.new('RGB',(g[0].width,g[0].height*5));[a.paste(x,(0,i*g[0].height)) for i,x in enumerate(g)];pal=a.quantize(48)
    g=[x.quantize(palette=pal,dither=0) for x in g];g[0].save(OUT+'/preview_getup.gif',save_all=True,append_images=g[1:],duration=[500,220,600,220,900],loop=0)
    for f in('getup.py',): shutil.copy(f,OUT+'/rig/'+f)
    for f in('all.py','up3.py','rep.lua'): shutil.copy('lay/'+f,OUT+'/rig/layers/'+f)
