import pickle,numpy as np,scipy.sparse as sp,scipy.sparse.csgraph as cg,sys,io,contextlib
sys.path.insert(0,'.');import qem,qemuv
H=pickle.load(open('x/head_final.pkl','rb'))
B=H['brows'];P,T=B['P'],B['T']
m=sp.coo_matrix((np.ones(2*len(T)),(np.r_[T[:,0],T[:,1]],np.r_[T[:,1],T[:,2]])),shape=(len(P),)*2)
k,lab=cg.connected_components(m,directed=False)
Ps=[];Ts=[];o=0
for c in range(k):
    t=T[lab[T[:,0]]==c]
    if len(t)==0:continue
    u=np.unique(t);r=-np.ones(len(P),int);r[u]=np.arange(len(u))
    with contextlib.redirect_stdout(io.StringIO()):v2,f2=qem.decimate(P[u],r[t],10)
    Ps.append(v2);Ts.append(f2+o);o+=len(v2)
P2=np.concatenate(Ps);T2=np.concatenate(Ts)
H['brows']=dict(P=P2,N=np.zeros_like(P2),UV=np.zeros((len(P2),2)),T=T2);print('brows',len(T2))
R=H['ring'];key=np.round(R['P'],6);_,inv=np.unique(key,axis=0,return_inverse=True);inv=inv.reshape(-1)
used,T3=qemuv.decimate(R['P'],R['T'],500,np.bincount(inv)[inv]>1)
H['ring']=dict(P=R['P'][used],N=R['N'][used],UV=R['UV'][used],T=T3)
for nm in ['teeth','tongue']:H.pop(nm,None)
pickle.dump(H,open('x/head_final2.pkl','wb'))
print({k:len(v['T']) for k,v in H.items()})
