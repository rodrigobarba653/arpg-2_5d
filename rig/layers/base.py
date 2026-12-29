import sys;sys.path.insert(0,'.')
from atkview import *
import subprocess
ASE='/Applications/Aseprite.app/Contents/MacOS/aseprite'
CNT=dict(soldier=200,shooter=144,defender=160)
def load(n):
    import os
    p=f'lay/{n}.png'
    if not os.path.exists(p): subprocess.run([ASE,'-b',f'lay/{n}.src.aseprite','--sheet',p,'--sheet-type','rows','--sheet-columns','7'],capture_output=True,timeout=30)
    return [idx16(f) for f in frames(p)][:CNT[n]]
def off(n,k):
    o=0;at=1 if n=='shooter' else 3
    for kk,l in(('walk',6),('run',6),('attack',at),('getup',5 if n=='soldier' else 0),('idle',5)):
        if kk==k:return o,l
        o+=8*l
