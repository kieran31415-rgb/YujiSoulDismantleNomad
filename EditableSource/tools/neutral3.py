"""Neutral face, done anatomically: 1) close the jaw by rotating the mandible about the jaw hinge,
2) bring the lips together (small harmonic residual), 3) smooth out the grin's smile lines."""
import pickle,numpy as np,scipy.sparse as sp,scipy.sparse.linalg as sla,sys
from scipy.spatial import cKDTree
A=dict(a.split('=') for a in sys.argv[1:]);g=lambda k,d:float(A.get(k,d))
ANG=g('ang',12);HY=g('hy',-0.03);HD=g('hd',-0.11);SMOOTH=g('smooth',1.0);CORNER=g('corner',-0.002);WIDTH=g('width',0.9)
H=pickle.load(open('x/head.pkl','rb'));lab=pickle.load(open('x/skin_islands.pkl','rb'))
S=H['skin'];P0=S['P'].copy();T=S['T'][~np.isin(lab,[0,2,223])[S['T']].any(1)]
key=np.round(P0,6);_,wid,inv=np.unique(key,axis=0,return_index=True,return_inverse=True);inv=inv.reshape(-1)
W=P0[wid].copy();TW=inv[T];nW=len(W);W0=W.copy()
ss=lambda e0,e1,x:(lambda t:t*t*(3-2*t))(np.clip((x-e0)/(e1-e0),0,1))
# ---- 1) jaw rotation: the mandible turns rigidly about the hinge; the skin between it and the still neck/skull
#         stretches smoothly (harmonic), so nothing folds
y,d,x=W[:,1],W[:,2],W[:,0]
CD,CY=-0.045,-0.077                      # mouth corner (depth, height)
ysplit=np.where(d>CD,-0.079,np.interp(d,[HD,CD],[HY,CY]))
E0=np.unique(np.sort(np.r_[TW[:,[0,1]],TW[:,[1,2]],TW[:,[2,0]]],1),axis=0)
Adj0=sp.coo_matrix((np.ones(2*len(E0)),(np.r_[E0[:,0],E0[:,1]],np.r_[E0[:,1],E0[:,0]])),shape=(nW,nW)).tocsr();Adj0.data[:]=1
deg0=np.asarray(Adj0.sum(1)).ravel();Lap0=sp.diags(deg0)-Adj0
th=np.radians(ANG);ry,rd=y-HY,d-HD
R=np.c_[x,HY+ry*np.cos(th)+rd*np.sin(th),HD+rd*np.cos(th)-ry*np.sin(th)]-W
core=(ysplit-y>0.012)&(d>HD+0.005)&(y>-0.15)&(d>-0.10)          # jaw bone region (chin, lower lip, jaw line)
still=(ysplit-y<0)|(d<HD-0.03)|(y<-0.19)|(deg0==0)                # skull above the line, behind the ramus, neck
still&=~core
band=~core&~still
Dj=np.zeros((nW,3));Dj[core]=R[core]
F=np.where(band)[0];C=np.where(~band)[0]
Aff=(Lap0[F][:,F]+sp.identity(len(F))*1e-6).tocsc();Afc=Lap0[F][:,C]
for k in range(3):Dj[F,k]=sla.spsolve(Aff,-Afc@Dj[C,k])
W=W+Dj
print('jaw core',core.sum(),'band',band.sum(),'max jaw move cm',round(np.linalg.norm(Dj,axis=1).max()*100,2))
# ---- 2) lips: harmonic closure of the remaining gap
M=pickle.load(open('x/mouthloop.pkl','rb'));loopP=M['W'][M['loop']]
tree0=cKDTree(W0);_,li=tree0.query(loopP);loop=li;L=W[loop];n=len(loop)
i0=np.argmin(L[:,0]);i1=np.argmax(L[:,0])
def chain(a,b,step):
    out=[a];i=a
    while i!=b:i=(i+step)%n;out.append(i)
    return np.array(out)
c1=chain(i0,i1,1);c2=chain(i0,i1,-1);up,lo=(c1,c2) if L[c1,1].mean()>L[c2,1].mean() else (c2,c1)
arc=lambda c:(lambda s:s/s[-1])(np.r_[0,np.cumsum(np.linalg.norm(np.diff(L[c],axis=0),axis=1))])
xc=(L[i0,0]+L[i1,0])/2;half=(L[i1,0]-L[i0,0])/2*WIDTH
yu=np.interp(.5,arc(up),L[up,1]);yl=np.interp(.5,arc(lo),L[lo,1]);yc=(yu+yl)/2
print(f'after jaw: upper {yu:.3f} lower {yl:.3f} gap {100*(yu-yl):.2f}cm')
tgt={}
for c,o in ((up,lo),(lo,up)):
    t=arc(c);to=arc(o)
    for j,ti in zip(c,t):
        xx=xc-half+2*half*ti
        edge=4*ti*(1-ti)                                      # 0 at the corners, 1 mid-mouth
        lap=0.0015*edge*(-1 if c is up else 1)                # upper lip tucks just over the lower one
        tgt[loop[j]]=np.array([xx,yc+CORNER*((xx-xc)/half)**2+lap,(L[j,2]+np.interp(ti,to,L[o,2]))/2-0.004*edge])
E=np.unique(np.sort(np.r_[TW[:,[0,1]],TW[:,[1,2]],TW[:,[2,0]]],1),axis=0)
Adj=sp.coo_matrix((np.ones(2*len(E)),(np.r_[E[:,0],E[:,1]],np.r_[E[:,1],E[:,0]])),shape=(nW,nW)).tocsr();Adj.data[:]=1
deg=np.asarray(Adj.sum(1)).ravel();Lap=sp.diags(deg)-Adj
r=np.sqrt(((W[:,0]-xc)/0.07)**2+((W[:,1]-yc)/0.05)**2)
free=(r<1)&(deg>0)&(W[:,2]>-0.12)&~((np.abs(W[:,0])<0.028)&(W[:,1]>-0.052))
fixed=np.array(list(tgt.keys()));free[fixed]=False
D=np.zeros((nW,3))
for i,v in tgt.items():D[i]=v-W[i]
F=np.where(free)[0];C=np.where(~free)[0]
Aff=(Lap[F][:,F]+sp.identity(len(F))*1e-6).tocsc();Afc=Lap[F][:,C]
for k in range(3):D[F,k]=sla.spsolve(Aff,-Afc@D[C,k])
W=W+D
# ---- 3) smile lines: smooth the nose-to-mouth folds and the raised cheek, keep the lips and nose
def fold_mask(P):
    m=np.zeros(len(P))
    for sx in (-1,1):
        # the whole smile zone beside the mouth: nose wing -> past the mouth corner -> cheek apple
        e=np.sqrt(((P[:,0]-sx*0.047)/0.032)**2+((P[:,1]+0.068)/0.045)**2)
        m=np.maximum(m,1-np.clip((e-0.55)/0.45,0,1))
    m=m*m*(3-2*m)
    m*=np.clip((P[:,2]+0.11)/0.03,0,1)                                   # front of the face only
    nose=(np.abs(P[:,0])<0.026)&(P[:,1]>-0.062);m[nose]=0
    lips=np.sqrt(((P[:,0]-xc)/(half+0.004))**2+((P[:,1]-yc)/0.014)**2);m*=np.clip((lips-1)/0.5,0,1)
    return m
mask=fold_mask(W)*SMOOTH
for it in range(int(g('iters',80))):
    nb=(Adj@W)/np.maximum(deg,1)[:,None]
    W=W+(nb-W)*(0.5*mask)[:,None]
    nb=(Adj@W)/np.maximum(deg,1)[:,None]
    W=W-(nb-W)*(0.53*mask)[:,None]*0.0   # (plain smoothing; shrink is small over this patch)
Dall=W-W0
print('max move cm',np.round(np.abs(Dall).max(0)*100,2))
pickle.dump(dict(xc=xc,half=half,yc=yc),open('x/foldparams.pkl','wb'))
out={'skin':dict(P=W[inv],N=S['N'],UV=S['UV'],T=T)}
live=np.where(deg>0)[0];tr=cKDTree(W0[live])     # only skin that is still part of the face (not the removed mouth interior)
for nm in ['mask','eyes','brows','ring']:
    p=H[nm];dd,j=tr.query(p['P'],k=6);ww=1/(dd+1e-4);ww/=ww.sum(1,keepdims=True)
    out[nm]=dict(p);out[nm]['P']=p['P']+(Dall[live][j]*ww[:,:,None]).sum(1)
pickle.dump(out,open('x/head_neutral.pkl','wb'))
