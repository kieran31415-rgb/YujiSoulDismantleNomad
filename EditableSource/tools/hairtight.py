"""Uniform tightening of the model's hair: every vertex keeps its direction from the skull, distance x S."""
import numpy as np,pickle,sys
from scipy.spatial import cKDTree
from glbload import GLB
S=float(sys.argv[1])
v,f,uv=pickle.load(open('hair/final.pkl','rb'))
g=GLB('out/sukuna_no_wheel_no_weapons.glb')
BP=np.concatenate([np.c_[P[:,0],P[:,1],-P[:,2]] for P,N,u,idx,mt in g.prims('Body_Body1_0')])
BP=BP[BP[:,1]>0.232-0.10]
# dense skull samples so the nearest point is smooth
tree=cKDTree(BP)
dist,j=tree.query(v,k=8);w=1/(dist+1e-4);w/=w.sum(1,keepdims=True)
foot=(BP[j]*w[:,:,None]).sum(1)                 # smoothed nearest skull point
v2=foot+(v-foot)*S
pickle.dump((v2,f,uv),open('hair/tight.pkl','wb'))
def stats(V):
    y=V[:,1]-0.232;return round((y.max()-0.1365)*100,1),round(np.abs(V[y>0,0]).max()*100,1)
print('above skull / half-width cm  original',stats(v),' tightened',stats(v2))
