"""Edge-collapse decimation that keeps texture seams and open edges intact (collapses only onto an existing vertex)."""
import numpy as np,heapq,time
def decimate(V,F,target,locked):
    V=V.astype(np.float64);n=len(V);F=F.copy()
    A,B,C=V[F[:,0]],V[F[:,1]],V[F[:,2]];nr=np.cross(B-A,C-A);ar=np.linalg.norm(nr,axis=1);nn=nr/(ar[:,None]+1e-20)
    p=np.c_[nn,-(nn*A).sum(1)];K=np.einsum('fi,fj->fij',p,p)*ar[:,None,None]
    Q=np.zeros((n,4,4))
    for i in range(3):np.add.at(Q,F[:,i],K)
    vf=[set() for _ in range(n)]
    for fi,(a,b,c) in enumerate(F):vf[a].add(fi);vf[b].add(fi);vf[c].add(fi)
    alive=np.ones(len(F),bool);valive=np.ones(n,bool);ver=np.zeros(n,int)
    def cost(a,b):   # move b onto a
        if locked[b]:return None
        h=np.r_[V[a],1];return h@(Q[a]+Q[b])@h
    heap=[]
    E=np.unique(np.sort(np.r_[F[:,[0,1]],F[:,[1,2]],F[:,[2,0]]],1),axis=0)
    for a,b in E:
        for x,y in ((a,b),(b,a)):
            c=cost(x,y)
            if c is not None:heap.append((c,x,y,0,0))
    heapq.heapify(heap);faces=len(F);t0=time.time()
    while faces>target and heap:
        c,a,b,va,vb=heapq.heappop(heap)
        if not(valive[a] and valive[b]) or ver[a]!=va or ver[b]!=vb:continue
        bad=False
        for fi in vf[b]:
            tri=F[fi]
            if a in tri:continue
            P0=V[tri].copy();n0=np.cross(P0[1]-P0[0],P0[2]-P0[0]);P0[list(tri).index(b)]=V[a];n1=np.cross(P0[1]-P0[0],P0[2]-P0[0])
            if n0@n1<=0.3*np.linalg.norm(n0)*np.linalg.norm(n1):bad=True;break
        if bad:continue
        Q[a]+=Q[b];valive[b]=False;ver[a]+=1
        for fi in list(vf[b]):
            tri=F[fi]
            if a in tri:
                alive[fi]=False;faces-=1
                for v_ in tri:vf[v_].discard(fi)
            else:tri[tri==b]=a;vf[a].add(fi)
        vf[b]=set();nb=set()
        for fi in vf[a]:nb.update(F[fi])
        nb.discard(a)
        for o in nb:
            for x,y in ((a,o),(o,a)):
                c=cost(x,y)
                if c is not None:heapq.heappush(heap,(c,x,y,ver[x],ver[y]))
    F=F[alive];used=np.unique(F);r=-np.ones(n,int);r[used]=np.arange(len(used))
    print('decimated',len(F),'faces in',round(time.time()-t0),'s')
    return used,r[F]
