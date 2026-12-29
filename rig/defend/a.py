import sys;sys.path.insert(0,'.');sys.path.insert(0,'lay')
from atkm import *
from cmp import sheet
U=[idx16(f) for f in frames('def/user.png')][:8]
if __name__=='__main__':
    print(len(AT),len(AD))
    for i in range(8):
        m=[(int((U[i]!=a).sum()),k) for k,a in enumerate(AD)];n=[(int((U[i]!=recol(a,8)).sum()),k) for k,a in enumerate(AT)]
        print(DIRS[i],min(m),min(n))
