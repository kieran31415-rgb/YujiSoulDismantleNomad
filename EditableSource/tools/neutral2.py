import pickle,numpy as np,scipy.sparse as sp,scipy.sparse.linalg as sla,sys
WIDTH=float(sys.argv[1]) if len(sys.argv)>1 else 0.82;UPW=float(sys.argv[2]) if len(sys.argv)>2 else 0.6
CORNER=float(sys.argv[3]) if len(sys.argv)>3 else 0.0025;CHEEK=float(sys.argv[4]) if len(sys.argv)>4 else 0.0
M=pickle.load(open('x/mouthloop.pkl','rb'));W=M['W'];TW=M['TW'];loop=M['loop'];inv=M['inv']
L=W[loop];n=len(loop)
i0=np.argmin(L[:,0]);i1=np.argmax(L[:,0])
def chain(a,b,step):
    out=[a];i=a
    while i!=b:i=(i+step)%n;out.append(i)
    return np.array(out)
c1=chain(i0,i1,1);c2=chain(i0,i1,-1)
up,lo=(c1,c2) if L[c1,1].mean()>L[c2,1].mean() else (c2,c1)
def arc(c):
    p=L[c];s=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))];return s/s[-1]
xc=(L[i0,0]+L[i1,0])/2;half=(L[i1,0]-L[i0,0])/2*WIDTH
ymid_up=np.interp(0.5,arc(up),L[up,1]);ymid_lo=np.interp(0.5,arc(lo),L[lo,1])
yc=ymid_up*UPW+ymid_lo*(1-UPW)
print('corners y',L[i0,1].round(3),L[i1,1].round(3),'centre up/lo',round(ymid_up,3),round(ymid_lo,3),'-> line',round(yc,3))
tgt={}
for c in (up,lo):
    t=arc(c);other=lo if c is up else up;to=arc(other)
    for j,ti in zip(c,t):
        x=xc-half+2*half*ti
        dd=(L[j,2]+np.interp(ti,to,L[other,2]))/2
        y=yc+CORNER*((x-xc)/half)**2
        tgt[loop[j]]=np.array([x,y,dd])
# harmonic interpolation of the displacement
nW=len(W);E=np.r_[TW[:,[0,1]],TW[:,[1,2]],TW[:,[2,0]]];E=np.unique(np.sort(E,1),axis=0)
A=sp.coo_matrix((np.ones(2*len(E)),(np.r_[E[:,0],E[:,1]],np.r_[E[:,1],E[:,0]])),shape=(nW,nW)).tocsr();A.data[:]=1
deg=np.asarray(A.sum(1)).ravel()
mc=np.array([xc,yc,-0.04])
r=np.sqrt(((W[:,0]-xc)/0.085)**2+((W[:,1]-yc)/np.where(W[:,1]>yc,0.06,0.10))**2)
free=(r<1)&(deg>0)&~((np.abs(W[:,0])<0.028)&(W[:,1]>-0.052))&(W[:,2]>-0.13)
fixed_idx=np.array(list(tgt.keys()));free[fixed_idx]=False
D=np.zeros((nW,3))
for i,v in tgt.items():D[i]=v-W[i]
F=np.where(free)[0];C=np.where(~free)[0]
Lap=sp.diags(deg)-A
Aff=Lap[F][:,F]+sp.identity(len(F))*1e-6;Afc=Lap[F][:,C]
for k in range(3):D[F,k]=sla.spsolve(Aff.tocsc(),-Afc@D[C,k])
# relax the smile: cheeks (raised by the grin) settle down and slightly back
for sx in (-1,1):
    g=np.exp(-(((W[:,0]-sx*0.045)/0.022)**2+((W[:,1]+0.04)/0.02)**2))*(W[:,2]>-0.10)
    D[:,1]-=CHEEK*g;D[:,2]-=CHEEK*0.4*g
W2=W+D
print('max move cm',np.round(np.abs(D).max(0)*100,2))
pickle.dump(dict(W2=W2,D=D,inv=inv),open('x/neutral.pkl','wb'))
# write a head pickle for preview (skin without bag + mask/eyes/brows/ring moved by nearest-skin displacement)
from scipy.spatial import cKDTree
H=pickle.load(open('x/head.pkl','rb'));S=H['skin']
out={'skin':dict(P=W2[inv],N=S['N'],UV=S['UV'],T=M['T'])}
tree=cKDTree(W)
for nm in ['mask','eyes','brows','ring']:
    p=H[nm];d,j=tree.query(p['P'],k=6);w=1/(d+1e-4);w/=w.sum(1,keepdims=True)
    out[nm]=dict(p);out[nm]['P']=p['P']+(D[j]*w[:,:,None]).sum(1)
pickle.dump(out,open('x/head_neutral.pkl','wb'))
