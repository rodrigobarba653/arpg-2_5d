from trio import *
from PIL import ImageDraw
AT=[idx16(f) for f in frames('atk/7.png')];AD=[idx16(f) for f in frames('atk/8.png')];AG=[idx16(f) for f in frames('atk/9.png')][:8]
def grid(items,name,s=8,box=(24,14,104,112),bg=(120,130,120,255),cols=4):
    w,h=box[2]-box[0],box[3]-box[1];n=len(items);R=(n+cols-1)//cols
    o=Image.new('RGBA',(cols*w*s,R*h*s),bg);dr=ImageDraw.Draw(o)
    for k,a in enumerate(items):
        q=img(a).crop(box).resize((w*s,h*s),0);X,Y=k%cols*w*s,k//cols*h*s;o.paste(q,(X,Y),q)
        for x in range(box[0]-box[0]%10+10,box[2],10):
            dr.line((X+(x-box[0])*s,Y,X+(x-box[0])*s,Y+h*s),fill=(100,110,100));dr.text((X+(x-box[0])*s+1,Y+1),str(x),fill='white')
        for y in range(box[1]-box[1]%10+10,box[3],10):
            dr.line((X,Y+(y-box[1])*s,X+w*s,Y+(y-box[1])*s),fill=(100,110,100));dr.text((X+1,Y+(y-box[1])*s+1),str(y),fill='white')
        o.paste(q,(X,Y),q)
        dr.line((X,Y,X,Y+h*s),fill='white')
    o.save(name)
