from atkm import *
import sys,subprocess,json,os
OUT=sys.argv[1];ASE='/Applications/Aseprite.app/Contents/MacOS/aseprite'
LUA='''
local p=app.params; local spr=app.open(p.src); local n=tonumber(p.n)
local sheet=Image{fromFile=p.sheet}; local cols=sheet.width//128
local dirs={"S","SW","W","NW","N","NE","E","SE"}; local layer=spr.layers[1]
local base=#spr.frames; local dur=n==3 and {0.18,0.05,0.22} or {0.1}
for k=0,8*n-1 do
  local f=base+k+1; spr:newEmptyFrame(f)
  local im=Image(128,128,ColorMode.RGB); im:drawImage(sheet,Point(-(k%cols)*128,-(k//cols)*128))
  if layer:cel(f) then spr:deleteCel(layer,f) end
  spr:newCel(layer,f,im,Point(0,0)); spr.frames[f].duration=dur[k%n+1]
end
for d=1,8 do local t=spr:newTag(base+(d-1)*n+1,base+d*n); t.name="attack_"..dirs[d]; t.color=Color{r=226,g=70,b=80} end
spr:saveAs(p.out)
'''
open('atk/app.lua','w').write(LUA)
F=soldier();D=defender(F);G=shooter()
U=dict(soldier=[F[d][f] for d in DIRS for f in range(3)],defender=[D[d][f] for d in DIRS for f in range(3)],shooter=[G[d] for d in DIRS])
ok=dict(soldier=set(range(13)),defender={0,1,2,3,4,9,10,11,12,13,14,15,16},shooter={0,1,2,3,4,9,10,11,12})
def rt(f):
    subprocess.run([ASE,'-b',f,'--sheet','atk/rt.png','--sheet-type','rows','--sheet-columns','7','--data','atk/rt.json','--list-tags','--format','json-array'],capture_output=True)
    J=json.load(open('atk/rt.json'));return [np.array(x) for x in frames('atk/rt.png')][:len(J['frames'])],J
eq=lambda a,b:((a[...,3]==b[...,3])&((a==b).all(-1)|(a[...,3]==0))).all()
for n,L in U.items():
    for i,a in enumerate(L):
        ys,xs=np.where(a>=0);assert xs.min()>0 and xs.max()<127 and ys.min()>0 and ys.max()<127,(n,i,xs.min(),xs.max(),ys.min(),ys.max())
        assert set(np.unique(a[a>=0]))<=ok[n],(n,i,np.unique(a))
    k=3;o=Image.new('RGBA',(384,128*math.ceil(len(L)/3)));[o.paste(img(a),(i%k*128,i//k*128)) for i,a in enumerate(L)];p=f'{OUT}/{n}_attack.png';o.save(p)
    q=subprocess.run([ASE,'-b']+sum([['--script-param',x] for x in(f'src=atk/orig/{n}.aseprite'.replace('src=','src='+os.getcwd()+'/'),'sheet='+p,f'n={len(L)//8}',f'out={OUT}/{n}.aseprite')],[])+['--script','atk/app.lua'],capture_output=True,text=True)
    old,_=rt(f'atk/orig/{n}.aseprite');new,J=rt(f'{OUT}/{n}.aseprite');T=J['meta']['frameTags']
    print(n,q.returncode,'old',len(old),'kept',sum(eq(a,b) for a,b in zip(old,new)),'new ok',sum(eq(np.array(img(a)),b) for a,b in zip(L,new[len(old):])),len(L),len(T),[(t['name'],t['from'],t['to']) for t in T[-2:]],[x['duration'] for x in J['frames'][96:99]])
sc=2;w=126
def fr(t):
    o=Image.new('RGBA',(8*w+60,3*w+16),(96,112,98,255));dr=ImageDraw.Draw(o)
    for c,d in enumerate(DIRS): dr.text((60+c*w+w//2-6,3),d,fill='white')
    for r,n in enumerate(('soldier','defender','shooter')):
        dr.text((4,16+r*w+w//2),n,fill='white')
        for c in range(8):
            a=U[n][c*3+t] if n!='shooter' else U[n][c]
            q=img(a);o.paste(q,(60+c*w-1,16+r*w-1),q)
    return o.convert('RGB').resize((o.width*sc,o.height*sc),0)
g=[fr(t) for t in range(3)];g[1].save('atk/p1.png');g[0].save('atk/p0.png');g[2].save('atk/p2.png')
all_=Image.new('RGB',(g[0].width,g[0].height*3));[all_.paste(x,(0,i*g[0].height)) for i,x in enumerate(g)];pal=all_.quantize(64)
g=[x.quantize(palette=pal,dither=0) for x in g];g[0].save(f'{OUT}/preview_attack.gif',save_all=True,append_images=g[1:],duration=[400,50,350],loop=0)
