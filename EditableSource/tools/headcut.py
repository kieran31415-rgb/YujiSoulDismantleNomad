import pickle,numpy as np,sys
sys.path.insert(0,'.');from qemuv import decimate
H=pickle.load(open('x/head_neutral.pkl','rb'));S=H['skin'];P,T=S['P'],S['T']
def ycut(d):t=np.clip((-0.08-d)/0.16,0,1);return -0.15+0.05*t      # under the jaw at the front, up to the nape at the back
c=P[T];keep=(c[:,:,1]>ycut(c[:,:,2])).all(1)&(np.abs(c[:,:,0])<0.12).all(1)
T=T[keep];used=np.unique(T);r=-np.ones(len(P),int);r[used]=np.arange(len(used))
P=P[used];N=S['N'][used];UV=S['UV'][used];T=r[T]
# keep only the main connected piece (drop stray islands left by the cut) -- by position-welded connectivity
import scipy.sparse as sp,scipy.sparse.csgraph as cg
key=np.round(P,6);_,inv=np.unique(key,axis=0,return_inverse=True);inv=inv.reshape(-1)
e=np.r_[T[:,[0,1]],T[:,[1,2]]];m=sp.coo_matrix((np.ones(len(e)),(inv[e[:,0]],inv[e[:,1]])),shape=(inv.max()+1,)*2)
k,lab=cg.connected_components(m,directed=False);lab=lab[inv];big=np.bincount(lab).argmax()
T=T[lab[T[:,0]]==big]
print('skin after cut',len(T))
# locked: texture seams (position duplicates) and open edges
cnt=np.bincount(inv);locked=cnt[inv]>1
E=np.sort(np.r_[inv[T[:,[0,1]]],inv[T[:,[1,2]]],inv[T[:,[2,0]]]],1);u,cc=np.unique(E,axis=0,return_counts=True)
bw=np.zeros(inv.max()+1,bool);bw[u[cc==1].ravel()]=True;locked|=bw[inv]
print('locked',locked.sum(),'of',len(P))
tgt=int(sys.argv[1]) if len(sys.argv)>1 else 14000
used,T2=decimate(P,T,tgt,locked)
out=dict(H);out['skin']=dict(P=P[used],N=N[used],UV=UV[used],T=T2,ring=bw[inv][used])
pickle.dump(out,open('x/head_final.pkl','wb'))
