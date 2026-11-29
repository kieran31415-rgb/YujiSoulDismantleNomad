"""Collect Sukuna's head (model metres; x lateral, y from the eyes, d from the nose bridge, forward +)."""
from glbload import GLB;import numpy as np,pickle
g=GLB('out/sukuna_no_wheel_no_weapons.glb')
def U(P):return np.c_[P[:,0],P[:,1]-0.232,-P[:,2]-0.1039]
def UN(N):n=np.c_[N[:,0],N[:,1],-N[:,2]];return n/(np.linalg.norm(n,axis=1,keepdims=True)+1e-12)
H={}
def take(nm,cut=None,key=None):
    Ps=[];Ns=[];UVs=[];Ts=[];o=0
    for P,N,uv,idx,mt in g.prims(nm):
        Q=U(P);keep=np.ones(len(idx),bool)
        if cut is not None:keep=(Q[idx][:,:,1]>cut).all(1)
        Ps.append(Q);Ns.append(UN(N));UVs.append(uv if uv is not None else np.zeros((len(P),2)));Ts.append(idx[keep][:,[0,2,1]]+o);o+=len(Q)   # z flip -> flip winding
    P=np.concatenate(Ps);T=np.concatenate(Ts);used=np.unique(T);r=-np.ones(len(P),int);r[used]=np.arange(len(used))
    H[key or nm]=dict(P=P[used],N=np.concatenate(Ns)[used],UV=np.concatenate(UVs)[used],T=r[T])
    print(key or nm,len(used),len(T))
take('Body_Body1_0',-0.20,'skin');take('Mask_Mask1_0',key='mask');take('Eyes_Eyes1_0',key='eyes')
take('Eyes_Brown_aiStandardHair5_0',key='brows');take('Ear_Ring_Nails1_0',key='ring')
take('Teeth_Teeth1_0',-0.20,'teeth');take('Tongue_tongue_0',-0.20,'tongue')
pickle.dump(H,open('x/head.pkl','wb'))
