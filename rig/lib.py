from PIL import Image
import numpy as np
def frames(f):
    i=Image.open(f).convert('RGBA');W,H=i.size
    return [i.crop((c*128,r*128,c*128+128,r*128+128)) for r in range(H//128) for c in range(W//128)]
def sheet(rows,scale=4,box=(20,26,108,102),bg=(150,160,150,255)):
    w,h=box[2]-box[0],box[3]-box[1];n=max(map(len,rows))
    o=Image.new('RGBA',(n*w,len(rows)*h),bg)
    for r,R in enumerate(rows):
        for c,f in enumerate(R): 
            q=f.crop(box);o.paste(q,(c*w,r*h),q)
    return o.resize((o.width*scale,o.height*scale),0)
