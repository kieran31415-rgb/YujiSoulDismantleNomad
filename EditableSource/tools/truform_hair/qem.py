import numpy as np,heapq,pickle,sys,time
def decimate(V,F,target):
    V=V.astype(np.float64).copy();F=F.copy();n=len(V)
    A,B,C=V[F[:,0]],V[F[:,1]],V[F[:,2]];nr=np.cross(B-A,C-A);ar=np.linalg.norm(nr,axis=1);nn=nr/(ar[:,None]+1e-20)
    d=-(nn*A).sum(1);p=np.c_[nn,d];K=np.einsum('fi,fj->fij',p,p)*ar[:,None,None]
    Q=np.zeros((n,4,4))
    for i in range(3):np.add.at(Q,F[:,i],K)
    vf=[set() for _ in range(n)]
    for fi,(a,b,c) in enumerate(F):vf[a].add(fi);vf[b].add(fi);vf[c].add(fi)
    alive=np.ones(len(F),bool);valive=np.ones(n,bool);ver=np.zeros(n,int)
    def opt(a,b):
        q=Q[a]+Q[b];M=q.copy();M[3]=[0,0,0,1]
        try:
            if abs(np.linalg.det(M))>1e-12:
                x=np.linalg.solve(M,[0,0,0,1.]);
                if np.linalg.norm(x[:3]-(V[a]+V[b])/2)<np.linalg.norm(V[a]-V[b])*2:return x[:3],x@q@x
        except np.linalg.LinAlgError:pass
        best=None
        for x in (V[a],V[b],(V[a]+V[b])/2):
            h=np.r_[x,1];c=h@q@h
            if best is None or c<best[1]:best=(x.copy(),c)
        return best
    heap=[]
    E=np.sort(np.r_[F[:,[0,1]],F[:,[1,2]],F[:,[2,0]]],axis=1);E=np.unique(E,axis=0)
    for a,b in E:
        x,c=opt(a,b);heap.append((c,a,b,0,0))
    heapq.heapify(heap);faces=len(F);t0=time.time()
    while faces>target and heap:
        c,a,b,va,vb=heapq.heappop(heap)
        if not(valive[a] and valive[b]) or ver[a]!=va or ver[b]!=vb:continue
        x,c2=opt(a,b)
        # reject collapses that flip a face
        bad=False
        for v_,o in ((a,b),(b,a)):
            for fi in vf[v_]:
                if o in F[fi]:continue
                tri=F[fi];P0=V[tri].copy();n0=np.cross(P0[1]-P0[0],P0[2]-P0[0])
                P0[list(tri).index(v_)]=x;n1=np.cross(P0[1]-P0[0],P0[2]-P0[0])
                if n0@n1<=1e-12*0+0.2*np.linalg.norm(n0)*np.linalg.norm(n1):bad=True;break
            if bad:break
        if bad:continue
        V[a]=x;Q[a]+=Q[b];valive[b]=False;ver[a]+=1
        for fi in list(vf[b]):
            tri=F[fi]
            if a in tri:
                alive[fi]=False;faces-=1
                for v_ in tri:vf[v_].discard(fi)
            else:
                tri[tri==b]=a;vf[a].add(fi)
        vf[b]=set()
        nb=set()
        for fi in vf[a]:nb.update(F[fi])
        nb.discard(a)
        for o in nb:
            x,c=opt(a,o);heapq.heappush(heap,(c,a,o,ver[a],ver[o]))
    F=F[alive];used=np.unique(F);remap=-np.ones(n,int);remap[used]=np.arange(len(used))
    print('decimated to',len(F),'in',round(time.time()-t0),'s')
    return V[used],remap[F]
if __name__=='__main__':
    v,f,lo,cell,G=pickle.load(open('hair/mc.pkl','rb'))
    tgt=int(sys.argv[1])
    v2,f2=decimate(v,f,tgt)
    pickle.dump((v2,f2,None,lo,cell),open(f'hair/dec{tgt}.pkl','wb'))
