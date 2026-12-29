from trio import *
from PIL import ImageDraw
import sys,subprocess,json
OUT=sys.argv[1];ASE='/Applications/Aseprite.app/Contents/MacOS/aseprite'
LUA='''
local dir,name=app.params.dir,app.params.name
local pal={%s}
local dirs={"S","SW","W","NW","N","NE","E","SE"}
local spr=Sprite(128,128,ColorMode.RGB)
local p=Palette(#pal+1); p:setColor(0,Color{r=0,g=0,b=0,a=0})
for i,c in ipairs(pal) do p:setColor(i,Color{r=c[1],g=c[2],b=c[3],a=255}) end
spr:setPalette(p)
local layer=spr.layers[1]; layer.name=name
for i=2,96 do spr:newEmptyFrame(i) end
local f=0
for a,an in ipairs{"walk","run"} do
  local sheet=Image{fromFile=dir.."/"..name.."_"..an..".png"}
  for k=0,47 do
    f=f+1
    local im=Image(128,128,ColorMode.RGB)
    im:drawImage(sheet,Point(-(k%%7)*128,-(k//7)*128))
    if layer:cel(f) then spr:deleteCel(layer,f) end
    spr:newCel(layer,f,im,Point(0,0))
    spr.frames[f].duration=(an=="walk") and 0.12 or 0.08
  end
  for d=1,8 do
    local t=spr:newTag((a-1)*48+(d-1)*6+1,(a-1)*48+d*6)
    t.name=an.."_"..dirs[d]
    t.color=(an=="walk") and Color{r=87,g=185,b=242} or Color{r=247,g=136,b=62}
  end
end
spr:saveAs(dir.."/"..name..".aseprite")
'''
def grid(rows,names,i,s=2,box=(14,20,114,104)):
    w,h=box[2]-box[0],box[3]-box[1];W=100;im=Image.new('RGBA',(8*w*s+W,len(rows)*h*s+16),(96,112,98,255));dr=ImageDraw.Draw(im)
    for c,d in enumerate(DIRS): dr.text((W+c*w*s+w*s//2-6,3),d,fill='white')
    for r,F in enumerate(rows):
        dr.text((6,16+r*h*s+h*s//2-5),names[r],fill='white')
        for c in range(8):
            q=F[c*6+i[r]%6].crop(box).resize((w*s,h*s),0);im.paste(q,(W+c*w*s,16+r*h*s),q)
    return im.convert('RGB')
def sheet7(F):
    o=Image.new('RGBA',(896,128*math.ceil(len(F)/7)));[o.paste(f,(i%7*128,i//7*128)) for i,f in enumerate(F)];return o
if __name__=='__main__':
    B=build();rows=[];names=[];pals={'soldier':PAL,'shooter':PAL[[0,1,2,3,4,9,10,11,12]],'defender':P16[[0,1,2,3,4,13,14,15,16,9,10,11,12]]}
    for n,(W,R) in B.items():
        ok={tuple(map(int,c)) for c in pals[n]}
        for k,F in(('walk',W),('run',R)):
            for i,f in enumerate(F):
                a=np.array(f);m=a[...,3]>0;ys,xs=np.where(m)
                assert xs.min()>0 and xs.max()<127 and ys.min()>0 and ys.max()<127,(n,k,i)
                extra={tuple(map(int,c)) for c in a[m][:,:3]}-ok
                assert not extra,(n,k,i,extra)
            sheet7(F).save(f'{OUT}/{n}_{k}.png');rows.append(F);names.append(f'{n} {k}')
        open('mk.lua','w').write(LUA%','.join('{%d,%d,%d}'%tuple(c) for c in pals[n]))
        q=subprocess.run([ASE,'-b','--script-param','dir='+OUT,'--script-param','name='+n,'--script','mk.lua'],capture_output=True,text=True);print(n,q.returncode,q.stdout[-500:],q.stderr[-500:])
        # round-trip check: export every frame from the .aseprite and compare
        subprocess.run([ASE,'-b',f'{OUT}/{n}.aseprite','--sheet','rt.png','--sheet-type','rows','--sheet-columns','7','--data','rt.json','--list-tags','--format','json-array'],capture_output=True)
        rt=frames('rt.png');J=json.load(open('rt.json'));same=0
        for f,g in zip(W+R,rt):
            a,b=np.array(f),np.array(g);a[a[...,3]==0]=0;b[b[...,3]==0]=0;same+=(a==b).all()
        T=J['meta']['frameTags'];print(n,'frames',len(J['frames']),'identical',same,'tags',[(t['name'],t['from'],t['to']) for t in T][:2],len(T),{x['duration'] for x in J['frames']})
    sheet7([img(defidle(i,f)) for i in range(8) for f in range(5)]).save(f'{OUT}/defender_idle.png')
    G=[grid(rows,names,[t//3,t//2]*3,s=1) for t in range(36)]
    big=[g.resize((g.width*2,g.height*2),0) for g in G];pim=big[0].quantize(40)
    big=[g.quantize(palette=pim,dither=0) for g in big];big[0].save(f'{OUT}/preview.gif',save_all=True,append_images=big[1:],duration=40,loop=0,optimize=False)
    b=(14,18,114,104)
    sheet([B['defender'][0][36:42],B['defender'][0][18:24],B['defender'][1][36:42],B['defender'][1][18:24]],4,b).save('q1.png')
    sheet([B['shooter'][1][6:12],B['shooter'][1][12:18],B['shooter'][1][30:36],B['soldier'][1][12:18],B['soldier'][1][30:36]],4,b).save('q2.png')
