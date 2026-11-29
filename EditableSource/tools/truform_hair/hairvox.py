import numpy as np,pickle,time
from scipy import ndimage as nd
from skimage import measure
P,N,I,lab=pickle.load(open('x/hair.pkl','rb'))
def U(P):return np.c_[P[:,0],P[:,1],-P[:,2]]
Q=U(P);A,B,C=Q[I[:,0]],Q[I[:,1]],Q[I[:,2]]
S=[Q]
for a,b in [(1/3,1/3),(.5,.5),(.5,0),(0,.5),(.2,.6),(.6,.2),(.2,.2)]:S.append(A*(1-a-b)+B*a+C*b)
S=np.concatenate(S)
CELL=float(__import__('sys').argv[1]) if len(__import__('sys').argv)>1 else 0.002
lo=S.min(0)-0.01;hi=S.max(0)+0.01;dims=np.ceil((hi-lo)/CELL).astype(int)+1
G=np.zeros(dims,bool);ix=((S-lo)/CELL).astype(int);G[ix[:,0],ix[:,1],ix[:,2]]=True
print('dims',dims,'occ',G.sum())
G=nd.binary_dilation(G,iterations=1)
G=nd.binary_closing(G,iterations=2)
for z in range(G.shape[1]):G[:,z,:]=nd.binary_fill_holes(G[:,z,:])
F=nd.gaussian_filter(G.astype(np.float32),0.9)
v,f,n,_=measure.marching_cubes(F,0.5)
v=v*CELL+lo
print('mc verts',len(v),'tris',len(f))
pickle.dump((v,f,lo,CELL,G),open('hair/mc.pkl','wb'))
