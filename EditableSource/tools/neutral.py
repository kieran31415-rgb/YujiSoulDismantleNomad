import pickle,numpy as np,scipy.sparse as sp,scipy.sparse.linalg as sla,sys
from scipy.spatial import cKDTree
H=pickle.load(open('x/head.pkl','rb'));lab=pickle.load(open('x/skin_islands.pkl','rb'))
S=H['skin'];P=S['P'].copy();T=S['T'];UV=S['UV']
bag=np.isin(lab,[0,2,223])
keepT=~bag[T].any(1);T=T[keepT]
# weld by position
key=np.round(P,6);_,wid,inv=np.unique(key,axis=0,return_index=True,return_inverse=True);inv=inv.reshape(-1)
W=P[wid];TW=inv[T];nW=len(W)
# boundary edges of the welded mesh near the mouth
E=np.sort(np.r_[TW[:,[0,1]],TW[:,[1,2]],TW[:,[2,0]]],axis=1)
u,c=np.unique(E,axis=0,return_counts=True);B=u[c==1]
mid=(W[B[:,0]]+W[B[:,1]])/2
mouth=(np.abs(mid[:,0])<0.08)&(mid[:,1]<-0.03)&(mid[:,1]>-0.14)&(mid[:,2]>-0.12)
B=B[mouth];print('mouth boundary edges',len(B))
# order the loop
adj={}
for a,b in B:adj.setdefault(a,[]).append(b);adj.setdefault(b,[]).append(a)
start=B[0,0];loop=[start];prev=None;cur=start
while True:
    nx=[n for n in adj[cur] if n!=prev]
    if not nx:break
    prev,cur=cur,nx[0]
    if cur==start:break
    loop.append(cur)
loop=np.array(loop);print('loop',len(loop),'closed',cur==start)
L=W[loop];print('x',L[:,0].min().round(3),L[:,0].max().round(3),'y',L[:,1].min().round(3),L[:,1].max().round(3),'d',L[:,2].min().round(3),L[:,2].max().round(3))
pickle.dump(dict(W=W,TW=TW,inv=inv,T=T,loop=loop),open('x/mouthloop.pkl','wb'))
